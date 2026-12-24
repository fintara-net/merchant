using PermissionApp.Application.Features.Organisations.Places;
using System.Text;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common;
using PermissionApp.Application.Common.Storage;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Application.Features.Products;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Lending.Applications;

/// <summary>What asking the bank about a sale's QR led to.</summary>
public enum PaymentOutcome
{
    /// <summary>Not at the QR step (any more), or made before the bank connection.</summary>
    NotWaiting,
    Pending,
    Failed,
    /// <summary>Paid and saved: the sale is booked, or waits for its cash receipt.</summary>
    Recorded,
    /// <summary>Paid, but someone else changed the sale first; nothing was saved.</summary>
    ChangedMeanwhile
}

/// <summary>
/// EMI loan applications, saved for good. The steps that belong to the bank (the code, its
/// decision, the QR and its payment) go through <see cref="IPlusGatewayClient"/>; booking is ours.
/// A gateway failure changes nothing here, so the step can be tried again. Fintara sees every
/// application; a merchant only its own (others are not found). Applications are never deleted.
/// </summary>
public sealed class LoanApplicationService(
    ILoanStore store,
    IPlusGatewayClient gateway,
    SaleMerchant merchants,
    IProductStore products,
    IUserRepository users,
    ITenantRepository tenants,
    ISecretProtector protector,
    IAuditLog audit,
    ITransactionRunner transaction,
    IFileStorage files,
    TimeProvider time,
    OrgScopeService scopes,
    IOptions<VccSettings> vccOptions)
{
    private readonly VccSettings _vcc = vccOptions.Value;

    private const int MaxPageSize = 100;
    private static readonly Guid SystemActor = Guid.Empty;

    // ── Create and read ────────────────────────────────────────

    public async Task<LoanApplicationResponse> CreateAsync(Guid callerId, NewLoanApplicationRequest request, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        var merchantId = caller.Type == UserType.Merchant ? caller.OrganisationId : null;
        var now = Now();
        var (outletId, outletError) = await scopes.OutletForSaleAsync(await scopes.OfAsync(caller, cancellationToken), request.OutletId, cancellationToken);
        if (outletError is not null) throw Field("outletId", outletError);

        var (product, category, mrpPaisa, discountPaisa) =
            await ProductForSaleAsync(caller, merchantId, request.ProductId, request.DiscountPaisa, cancellationToken);

        var bank = (await gateway.GetBanksAsync(cancellationToken)).FirstOrDefault(b => b.Id == request.BankId.Trim())
            ?? throw Field("bankId", "This bank isn't available for loans right now. Choose another.");

        var reference = $"AP-{LoanRules.NepalYmd(now)}-{await store.NextNumberAsync("application", cancellationToken):D4}";
        var accountNumber = request.AccountNumber.Trim();
        var mobile = request.Mobile.Trim();
        var application = new LoanApplication(
            reference, merchantId, caller.Id,
            product.Id, product.Name, product.Sku, product.Brand,
            category?.Slug ?? "", category?.Name ?? "",
            category?.NeedsImei == false ? "Serial Number" : "IMEI Number",
            product.DeviceLockEnabled,
            LoanRules.PlanFor(mrpPaisa, discountPaisa, request.Tenure),
            bank.Id, bank.Code, bank.Name,
            request.AccountName.Trim(), LoanRules.MaskAccount(accountNumber), LoanRules.MaskMobile(mobile),
            LoanRules.Consent);
        application.AtOutlet(outletId);
        // Encrypted against the application's own id
        application.SetCustomerContact(Protect(accountNumber, application.Id), Protect(mobile, application.Id));
        // Saved only once the bank has texted the code
        var otp = await gateway.SendOtpAsync(
            application, await merchants.OfAsync(application, cancellationToken), accountNumber, mobile, now, cancellationToken);
        application.SetOtp(otp.GatewayReference, otp.MaskedMobile, otp.ExpiresAt);

        await store.AddAsync(application, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(callerId, "loan.created", "LoanApplication", application.Id,
            new { application.Reference, application.ProductName, application.BankCode, application.LoanPaisa }, cancellationToken);
        return await RespondAsync(application, cancellationToken);
    }

    /// <summary>
    /// A sale paid by VCC: the customer picks a bank and a plan, and the gateway makes the down
    /// payment QR at that bank under our own reference. Saved only once the QR is made.
    /// </summary>
    public async Task<LoanApplicationResponse> StartVccAsync(Guid callerId, NewVccSaleRequest request, CancellationToken cancellationToken)
    {
        if (!LoanRules.Tenures.Contains(request.Tenure)) throw Field("tenure", "Choose a payment plan.");
        if (string.IsNullOrWhiteSpace(request.BankId)) throw Field("bankId", "Choose a bank.");

        var caller = await GetCallerAsync(callerId, cancellationToken);
        var merchantId = caller.Type == UserType.Merchant ? caller.OrganisationId : null;
        var now = Now();
        var (outletId, outletError) = await scopes.OutletForSaleAsync(await scopes.OfAsync(caller, cancellationToken), request.OutletId, cancellationToken);
        if (outletError is not null) throw Field("outletId", outletError);

        var (product, category, mrpPaisa, discountPaisa) =
            await ProductForSaleAsync(caller, merchantId, request.ProductId, request.DiscountPaisa, cancellationToken);

        var bank = (await gateway.GetBanksAsync(cancellationToken)).FirstOrDefault(b => b.Id == request.BankId.Trim())
            ?? throw Field("bankId", "This bank isn't available right now. Choose another.");

        var reference = $"AP-{LoanRules.NepalYmd(now)}-{await store.NextNumberAsync("application", cancellationToken):D4}";
        var sale = LoanApplication.StartVcc(
            reference, merchantId, caller.Id,
            product.Id, product.Name, product.Sku, product.Brand,
            category?.Slug ?? "", category?.Name ?? "",
            category?.NeedsImei == false ? "Serial Number" : "IMEI Number",
            LoanRules.PlanFor(mrpPaisa, discountPaisa, request.Tenure),
            bank.Id, bank.Code, bank.Name);
        sale.AtOutlet(outletId);
        var qr = await gateway.CreateQrAsync(
            sale, await merchants.OfAsync(sale, cancellationToken), sale.QrPaisa, now, cancellationToken);
        sale.ShowVccQr(qr.Ref, qr.Payload, qr.ExpiresAt);

        await store.AddAsync(sale, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(callerId, "loan.vcc_started", "LoanApplication", sale.Id,
            new { sale.Reference, sale.ProductName, sale.BankCode, sale.QrPaisa }, cancellationToken);
        return await RespondAsync(sale, cancellationToken);
    }

    public async Task<LoanApplicationResponse> GetAsync(Guid callerId, Guid id, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        var application = await GetScopedAsync(caller, id, cancellationToken);
        if (await BookIfPaidAsync(application, cancellationToken) == PaymentOutcome.ChangedMeanwhile)
        {
            // The background check, or another screen, was first: show what it saved
            application = await GetScopedAsync(caller, id, cancellationToken);
        }
        return await RespondAsync(application, cancellationToken);
    }

    /// <summary>
    /// The background check of one sale, with nobody signed in: asks the bank whether its QR was paid
    /// and books it if so. Never call it for a user; they go through <see cref="GetAsync"/>, which
    /// checks what they may see. The gateway's exceptions are the caller's to handle.
    /// </summary>
    public async Task<PaymentOutcome> CheckPaymentAsync(Guid id, CancellationToken cancellationToken) =>
        await CheckAndBookAsync(await GetScopedAsync(LoanScope.Everything, id, cancellationToken), cancellationToken);

    // ── Steps ──────────────────────────────────────────────────

    /// <summary>The customer read out the code: the bank answers at once, approving in full, in part, or not.</summary>
    public async Task<LoanApplicationResponse> VerifyOtpAsync(Guid callerId, Guid id, VerifyOtpRequest request, CancellationToken cancellationToken)
    {
        var (caller, application) = await LoadAsync(callerId, id, LoanStage.OtpSent, cancellationToken);
        RequireGateway(application);
        var decision = await gateway.VerifyOtpAsync(application, request.Code.Trim(), cancellationToken);

        var now = Now();
        var eligibility = await store.NextNumberAsync("eligibility", cancellationToken);
        Step(() => application.VerifyOtp($"LA-{eligibility}", now));
        if (decision.Approved)
        {
            var number = await store.NextNumberAsync("pre_approval", cancellationToken);
            Step(() => application.Approve(
                $"PA-{LoanRules.NepalYmd(now)}-{number:D4}",
                $"LO-{application.BankCode}-{application.Reference[3..]}",
                decision.EligibleLoanPaisa, now, now + LoanRules.OfferValidFor));
        }
        else
        {
            Step(() => application.Reject(LoanRules.DeclineMessage(decision.Message), now));
        }
        await SaveAsync(caller, application, "loan.otp_verified", cancellationToken);
        return await RespondAsync(application, cancellationToken);
    }

    /// <summary>A partial approval: the store takes the lower loan, and the down payment grows by the difference.</summary>
    public async Task<LoanApplicationResponse> AcceptRevisedOfferAsync(Guid callerId, Guid id, CancellationToken cancellationToken)
    {
        var (caller, application) = await LoadAsync(callerId, id, LoanStage.PreApproved, cancellationToken);
        if (!application.HasPendingRevisedOffer || application.EligibleLoanPaisa is not { } eligible)
        {
            throw new ConflictException("There’s no revised offer to accept.");
        }
        if (application.OfferExpiresAt is { } expires && Now() >= expires)
        {
            throw new ConflictException("This offer has expired. Start a new application.");
        }
        var revised = LoanRules.WithLoan(application.MrpPaisa, application.DiscountPaisa, application.Tenure, eligible);
        Step(() => application.AcceptRevisedOffer(revised, Now()));
        await SaveAsync(caller, application, "loan.revised_offer_accepted", cancellationToken);
        return await RespondAsync(application, cancellationToken);
    }

    /// <summary>How the down payment is paid, with the item's IMEI or serial number (or the agreement to go without one).</summary>
    public async Task<LoanApplicationResponse> ChooseDownPaymentAsync(Guid callerId, Guid id, DownPaymentRequest request, CancellationToken cancellationToken)
    {
        var (caller, application) = await LoadAsync(callerId, id, LoanStage.PreApproved, cancellationToken);
        if (application.HasPendingRevisedOffer) throw new ConflictException("Accept the revised offer first.");

        var mode = LoanRules.ParseMode(request.Mode) ?? throw Field("mode", "Choose a down payment option.");
        var downPayment = application.DownPaymentPaisa;
        var cash = mode switch
        {
            LoanPaymentMode.Cash => downPayment - LoanRules.VerifyPaisa,
            LoanPaymentMode.CashAndQr => request.CashPaisa ?? 0,
            _ => 0
        };
        if (mode == LoanPaymentMode.CashAndQr && cash < 100) throw Field("cash", "Enter at least Rs. 1.00 in cash.");
        if (mode == LoanPaymentMode.CashAndQr && cash > downPayment - LoanRules.MinQrPaisa)
        {
            throw Field("cash", "Leave at least Rs. 1.00 to pay from the mobile app.");
        }
        if (mode == LoanPaymentMode.Cash && cash <= 0) throw Field("mode", "This down payment is too small to pay in cash.");

        var device = request.Device?.Value.Trim();
        var isImei = application.DeviceLabel == "IMEI Number";
        if (!string.IsNullOrEmpty(device))
        {
            var valid = isImei ? device.Length == 15 && device.All(char.IsAsciiDigit) : device.Length is >= 6 and <= 20;
            if (!valid) throw Field("imei", isImei ? "Enter the 15-digit IMEI number." : "Enter the serial number from the product label.");
        }
        (string, DateTime, string)? waiver = null;
        if (string.IsNullOrEmpty(device) && request.Waiver is { } agreed)
        {
            var text = agreed.Text.Trim();
            if (!isImei || text.Length is 0 or > 1000) throw Field("imei", "Agree to sell without the IMEI first.");
            waiver = (LoanRules.PersonLabel(caller), Now(), text);
        }
        if (isImei && string.IsNullOrEmpty(device) && waiver is null)
        {
            throw Field("imei", "Verify the IMEI number, or continue without it.");
        }

        RequireGateway(application);
        var qr = await gateway.CreateQrAsync(
            application, await merchants.OfAsync(application, cancellationToken), downPayment - cash, Now(), cancellationToken);
        Step(() => application.ChooseDownPayment(mode, cash, string.IsNullOrEmpty(device) ? null : device, waiver, qr.Ref, qr.Payload, qr.ExpiresAt));
        await SaveAsync(caller, application, "loan.down_payment_chosen", cancellationToken);
        return await RespondAsync(application, cancellationToken);
    }

    /// <summary>
    /// At the QR step it asks the bank whether the customer paid; at the cash step it confirms the
    /// receipt. Once everything is paid the loan is booked.
    /// </summary>
    public async Task<LoanApplicationResponse> CompletePaymentAsync(Guid callerId, Guid id, CompletePaymentRequest request, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        var application = await GetScopedAsync(caller, id, cancellationToken);
        var now = Now();
        Func<bool> pay;
        if (application.Stage == LoanStage.DownPaymentPending)
        {
            RequireGateway(application);
            var check = await gateway.CheckPaymentAsync(application, cancellationToken);
            if (check.State == PaymentState.Pending) throw new ConflictException(LoanRules.NotPaidYet);
            if (check.State == PaymentState.Failed) throw new ConflictException(LoanRules.PaymentFailed);
            pay = () => application.PayQr(now);
        }
        else if (application.Stage == LoanStage.CashPending)
        {
            var receipt = request.CashReceiptNo?.Trim();
            if (string.IsNullOrEmpty(receipt) || receipt.Length > 60) throw Field("receiptNo", "Enter the cash receipt number.");
            pay = () =>
            {
                application.ConfirmCash(receipt, now);
                return true;
            };
        }
        else
        {
            throw MovedOn(application);
        }

        await RecordPaymentAsync(caller.Id, application, pay, now, cancellationToken);
        return await RespondAsync(application, cancellationToken);
    }

    /// <summary>Closed by the store (or to try another bank); the application is kept.</summary>
    public async Task<LoanApplicationResponse> CancelAsync(Guid callerId, Guid id, CancelLoanRequest request, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        var application = await GetScopedAsync(caller, id, cancellationToken);
        var edited = request.Reason == "EDITED_BY_STORE";
        if (application.Stage is LoanStage.Booked or LoanStage.Rejected or LoanStage.Cancelled) throw MovedOn(application);
        Step(() => application.Cancel(
            edited ? LoanCloseReason.EditedByStore : LoanCloseReason.CancelledByStore,
            edited ? "The store changed the details and started again." : "The store cancelled the application."));
        await SaveAsync(caller, application, "loan.cancelled", cancellationToken);
        return await RespondAsync(application, cancellationToken);
    }

    /// <summary>
    /// The store settles a booked loan with the signed Delivery Order Invoice and the VAT bill
    /// (PDF, JPG or PNG, up to 5 MB each). Kept private: only signed-in users in scope can open them.
    /// </summary>
    public async Task<LoanApplicationResponse> SettleAsync(
        Guid callerId, Guid id, LoanDocumentUpload? doi, LoanDocumentUpload? bill, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        var application = await GetScopedAsync(caller, id, cancellationToken);
        if (application.SettledAt is not null) throw new ConflictException("This loan is already settled.");
        if (application.Stage != LoanStage.Booked) throw new ConflictException("Only a booked loan can be settled.");
        if (application.IsVcc && !_vcc.InSettlements) throw new ConflictException("VCC sales aren't settled here.");

        var doiFile = await ReadDocumentAsync(doi, "doi", "the signed delivery order invoice", cancellationToken);
        var billFile = await ReadDocumentAsync(bill, "bill", "the VAT bill", cancellationToken);

        var saved = new List<string>();
        try
        {
            var doiDoc = await SaveDocumentAsync(application.Id, "doi", doiFile, saved, cancellationToken);
            var billDoc = await SaveDocumentAsync(application.Id, "vat-bill", billFile, saved, cancellationToken);
            Step(() => application.Settle(doiDoc, billDoc, caller.Id, LoanRules.PersonLabel(caller), Now()));
            await store.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Nothing half-done: a settle that wasn't saved leaves no stray files
            foreach (var key in saved) await files.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        // Saved: the files now belong to a settled loan and must stay, even if the audit row fails
        await WriteAuditAsync(caller.Id, application, "loan.settled", cancellationToken);
        return await RespondAsync(application, cancellationToken);
    }

    /// <summary>A settled loan's document ("doi" or "vat-bill"), for signed-in users who can see the loan.</summary>
    public async Task<LoanDocumentFile> DocumentAsync(Guid callerId, Guid id, string kind, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        var application = await GetScopedAsync(caller, id, cancellationToken);
        var (key, name) = kind switch
        {
            "doi" => (application.DoiFileKey, application.DoiFileName),
            "vat-bill" => (application.VatBillFileKey, application.VatBillFileName),
            _ => (null, null)
        };
        if (key is null) throw new NotFoundException("This document doesn’t exist.");
        var content = await files.OpenReadAsync(key, cancellationToken)
            ?? throw new NotFoundException("This document’s file is missing. Contact Fintara.");
        var contentType = Path.GetExtension(key) switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            _ => "image/jpeg"
        };
        return new LoanDocumentFile(content, contentType, name ?? Path.GetFileName(key));
    }

    private static async Task<(byte[] Bytes, ImageFormat Format, string Name)> ReadDocumentAsync(
        LoanDocumentUpload? upload, string field, string what, CancellationToken cancellationToken)
    {
        if (upload is null || upload.Length <= 0) throw Field(field, $"Upload {what}.");
        if (upload.Length > LoanRules.MaxDocumentBytes) throw Field(field, "Choose a file under 5 MB.");
        using var buffer = new MemoryStream();
        await upload.Content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length == 0) throw Field(field, $"Upload {what}.");
        if (buffer.Length > LoanRules.MaxDocumentBytes) throw Field(field, "Choose a file under 5 MB.");
        var bytes = buffer.ToArray();
        var format = DocumentFormat.Detect(bytes.AsSpan(0, Math.Min(bytes.Length, 16)))
            ?? throw Field(field, "Upload a PDF, JPG or PNG file.");
        var name = Path.GetFileName(upload.FileName.Replace('\\', '/')).Trim();
        if (name.Length == 0) name = $"{field}.{format.Extension}";
        if (name.Length > 255)
        {
            // Keep the end (the extension), without starting on the second half of an emoji
            var start = name.Length - 255;
            if (char.IsLowSurrogate(name[start])) start++;
            name = name[start..];
        }
        return (bytes, format, name);
    }

    private async Task<LoanDocument> SaveDocumentAsync(
        Guid applicationId, string kind, (byte[] Bytes, ImageFormat Format, string Name) file, List<string> saved, CancellationToken cancellationToken)
    {
        var key = StorageKeys.LoanDocument(applicationId, kind, file.Format.Extension);
        using var content = new MemoryStream(file.Bytes);
        await files.SaveAsync(key, content, file.Format.ContentType, cancellationToken);
        saved.Add(key);
        return new LoanDocument(key, file.Name);
    }

    // ── Lists, settlements and the summary ─────────────────────

    /// <summary>Applications in progress or approved (not rejected or cancelled), newest first.</summary>
    public async Task<LoanListResponse> ListAsync(Guid callerId, LoanListQuery query, CancellationToken cancellationToken)
    {
        var scope = await ScopeOfAsync(await GetCallerAsync(callerId, cancellationToken), query.BranchId, query.OutletId, cancellationToken);
        var rows = (await store.ListAsync(new LoanFilter(
                scope,
                Text: string.IsNullOrWhiteSpace(query.Q) ? null : query.Q.Trim(),
                CategorySlug: query.Category,
                Brand: query.Brand,
                ProductId: query.ProductId,
                Tenure: query.Tenure,
                BankId: query.BankId,
                CreatedFrom: query.From is { } from ? LoanRules.NepalDayStart(from) : null,
                CreatedBefore: query.To is { } to ? LoanRules.NepalDayStart(to).AddDays(1) : null,
                WithoutImei: query.WithoutImei == true,
                Method: LoanRules.ParseMethod(query.Method)), cancellationToken))
            .Where(LoanRules.IsListed)
            .ToList();
        var counts = new LoanStatusCounts(
            rows.Count,
            rows.Count(a => LoanRules.HasStatus(a, "DRAFT")),
            rows.Count(a => LoanRules.HasStatus(a, "PRE_APPROVED")),
            rows.Count(a => LoanRules.HasStatus(a, "APPROVED")));
        var matching = rows
            .Where(a => string.IsNullOrEmpty(query.Status) || LoanRules.HasStatus(a, query.Status))
            .OrderByDescending(a => a.CreatedAt)
            .ToList();
        var (page, pageSize) = Paging(query.Page, query.PageSize, 20);
        var shown = matching.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        var names = await NamesAsync(shown, cancellationToken);
        return new LoanListResponse(
            shown.Select(a => ListItem(a, names)).ToList(),
            matching.Count, counts, page, pageSize);
    }

    /// <summary>Booked loans in a period, newest first, with what the bank pays the store.</summary>
    public async Task<LoanSettlementListResponse> SettlementsAsync(Guid callerId, LoanSettlementQuery query, CancellationToken cancellationToken)
    {
        var scope = await ScopeOfAsync(await GetCallerAsync(callerId, cancellationToken), query.BranchId, query.OutletId, cancellationToken);
        var (from, to) = LoanRules.Period(query.Range ?? "30d", Now());
        var rows = (await store.ListAsync(new LoanFilter(scope, BankCode: query.Bank, BookedOnly: true,
                Method: LoanRules.ParseMethod(query.Method),
                BookedFrom: from, BookedBefore: to == DateTime.MaxValue ? null : to), cancellationToken))
            .Where(InSettlements)
            .Where(a => query.State switch
            {
                "SETTLED" => a.SettledAt is not null,
                "PENDING" => a.SettledAt is null,
                _ => true
            })
            .OrderByDescending(a => a.BookedAt)
            .ToList();
        var (page, pageSize) = Paging(query.Page, query.PageSize, 10);
        var shown = rows.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        var names = await NamesAsync(shown, cancellationToken);
        return new LoanSettlementListResponse(
            shown.Select(a => SettlementOf(a, names)).ToList(),
            rows.Count,
            rows.Sum(a => a.LoanPaisa),
            rows.Sum(a => LoanRules.Settlement(a.LoanPaisa, a.QrPaisa).Settlement),
            page, pageSize);
    }

    /// <summary>Today's figures, the loans still to settle, the latest applications and EMI sales by period.</summary>
    public Task<LoanSummaryResponse> SummaryAsync(Guid callerId, CancellationToken cancellationToken) =>
        SummaryAsync(callerId, new LoanPlaceQuery(null, null), cancellationToken);

    /// <summary>The summary of one branch or outlet (within what the caller may see).</summary>
    public async Task<LoanSummaryResponse> SummaryAsync(Guid callerId, LoanPlaceQuery place, CancellationToken cancellationToken)
    {
        var scope = await ScopeOfAsync(await GetCallerAsync(callerId, cancellationToken), place.BranchId, place.OutletId, cancellationToken);
        var now = Now();
        var all = await store.ListAsync(new LoanFilter(scope, Method: LoanRules.ParseMethod(place.Method)), cancellationToken);
        var today = all.Where(a => a.CreatedAt >= LoanRules.StartOfNepalDay(now)).ToList();
        var booked = all.Where(a => a.Stage == LoanStage.Booked).ToList();
        var toSettle = all.Where(a => a.Stage == LoanStage.Booked && a.SettledAt is null).Where(InSettlements).ToList();
        var recent = all.Where(LoanRules.IsListed).OrderByDescending(a => a.CreatedAt).Take(5).ToList();
        var names = await NamesAsync(recent, cancellationToken);

        return new LoanSummaryResponse(
            new LoanStatsResponse(
                today.Count,
                today.Count(a => LoanRules.StatusOf(a) is "DRAFT" or "PRE_APPROVED"),
                today.Count(a => a.Stage == LoanStage.Booked),
                today.Count(a => a.Stage == LoanStage.Rejected),
                today.Count(a => a.Stage == LoanStage.Cancelled),
                today.Where(a => a.Stage == LoanStage.Booked).Sum(a => a.LoanPaisa),
                today.Where(a => a.Stage == LoanStage.Booked).Sum(a => a.Plan.PricePaisa)),
            new LoanSettlementDueResponse(
                toSettle.Count,
                toSettle.Sum(a => a.LoanPaisa),
                toSettle.Sum(a => LoanRules.Settlement(a.LoanPaisa, a.QrPaisa).Settlement),
                toSettle.Min(a => a.BookedAt)),
            recent.Select(a => ListItem(a, names)).ToList(),
            LoanRules.Ranges.Select(range =>
            {
                var (from, to) = LoanRules.Period(range, now);
                var inPeriod = booked.Where(a => a.BookedAt >= from && a.BookedAt < to).ToList();
                return new LoanEmiSalesResponse(range, inPeriod.Count, inPeriod.Sum(a => a.Plan.PricePaisa));
            }).ToList());
    }

    // ── Payment and booking ────────────────────────────────────

    /// <summary>The loan's account number and Delivery Order No. are ours, from the running numbers.</summary>
    private async Task BookAsync(LoanApplication application, DateTime now, CancellationToken cancellationToken)
    {
        if (application.IsVcc)
        {
            var doi = await store.NextNumberAsync("delivery_invoice", cancellationToken);
            Step(() => application.BookPaid($"DOI-{LoanRules.NepalYmd(now)}-{doi:D4}", now, LoanRules.Schedule(application.Plan, now)));
            return;
        }
        var account = await store.NextNumberAsync("loan_account", cancellationToken);
        var invoice = await store.NextNumberAsync("delivery_invoice", cancellationToken);
        Step(() => application.Book(
            LoanRules.LoanAccountNo(now, account), $"DOI-{LoanRules.NepalYmd(now)}-{invoice:D4}", now, LoanRules.Schedule(application.Plan, now)));
    }

    /// <summary>
    /// Saves a payment and, once everything is paid, books the sale: all of it with its audit row, or
    /// none of it. The payment is saved first, so when two do this at once the second stops there
    /// (a ConflictException) before it takes a number or writes an EMI.
    /// </summary>
    private Task<bool> RecordPaymentAsync(
        Guid actorId, LoanApplication application, Func<bool> pay, DateTime now, CancellationToken cancellationToken) =>
        transaction.RunAsync(async () =>
        {
            var paid = Step(pay);
            await store.SaveChangesAsync(cancellationToken);
            if (paid)
            {
                await BookAsync(application, now, cancellationToken);
                await store.SaveChangesAsync(cancellationToken);
            }
            await WriteAuditAsync(actorId, application, paid ? "loan.booked" : "loan.qr_paid", cancellationToken);
            return paid;
        }, cancellationToken);

    /// <summary>At the QR step, asks the bank whether it was paid and books the sale if so, as the system.</summary>
    private async Task<PaymentOutcome> CheckAndBookAsync(LoanApplication application, CancellationToken cancellationToken)
    {
        if (application.Stage != LoanStage.DownPaymentPending || application.GatewayReference is null) return PaymentOutcome.NotWaiting;
        var check = await gateway.CheckPaymentAsync(application, cancellationToken);
        if (check.State != PaymentState.Paid)
        {
            return check.State == PaymentState.Failed ? PaymentOutcome.Failed : PaymentOutcome.Pending;
        }

        var now = Now();
        try
        {
            await RecordPaymentAsync(SystemActor, application, () => application.PayQr(now), now, cancellationToken);
            return PaymentOutcome.Recorded;
        }
        catch (ConflictException)
        {
            return PaymentOutcome.ChangedMeanwhile;
        }
    }

    /// <summary>
    /// While the QR is shown, opening the application asks the bank whether it was paid, and books
    /// the loan if so. The page never fails because of the gateway: it keeps showing "waiting".
    /// </summary>
    private async Task<PaymentOutcome> BookIfPaidAsync(LoanApplication application, CancellationToken cancellationToken)
    {
        try
        {
            return await CheckAndBookAsync(application, cancellationToken);
        }
        catch (Exception e) when (e is PlusGatewayUnavailableException or PlusGatewayRejectedException)
        {
            return PaymentOutcome.Pending;
        }
    }

    // ── Responses ──────────────────────────────────────────────

    private async Task<LoanApplicationResponse> RespondAsync(LoanApplication a, CancellationToken cancellationToken)
    {
        var now = Now();
        var store = await StoreOfAsync(a.MerchantId, cancellationToken);
        var outlets = a.OutletId is { } outletId ? await scopes.OutletNamesAsync([outletId], cancellationToken) : null;
        var schedule = a.Stage == LoanStage.Booked ? a.Instalments.OrderBy(i => i.Seq).ToList() : LoanRules.Schedule(a.Plan, a.CreatedAt);
        return new LoanApplicationResponse(
            a.Id, a.Reference, LoanRules.StageName(a.Stage), LoanRules.CloseReasonName(a.CloseReason), a.CloseMessage,
            a.CreatedAt, a.UpdatedAt, now, a.EligibilityNo, store,
            new LoanProductRef(a.ProductId, a.ProductName, a.DeviceLabel, a.DeviceLockEnabled),
            BankRef(a),
            new LoanCustomerRef(a.AccountName, a.AccountNumberMasked, a.MobileMasked),
            new LoanPlanResponse(a.Tenure, a.LoanPaisa, a.DownPaymentPaisa, a.EmiPaisa, a.LastEmiPaisa, a.DiscountPaisa, a.MrpPaisa, a.FinanceBps),
            schedule.Select(i => new LoanInstalmentResponse(i.Seq, i.DueDate.ToString("yyyy-MM-dd"), i.AmountPaisa)).ToList(),
            a.Stage == LoanStage.OtpSent && a.OtpExpiresAt is { } expires
                // No resends yet
                ? new LoanOtpResponse(LoanRules.OtpLength, a.CreatedAt, a.CreatedAt, 0, 3, expires, a.GatewayMaskedMobile ?? a.MobileMasked)
                : null,
            new LoanConsentResponse(a.ConsentText, a.ConsentGivenAt),
            a.LoanOfferRef is null
                ? null
                : new LoanOfferResponse(a.LoanOfferRef, a.PreApprovalNo, a.OfferExpiresAt, a.DecidedAt, a.EligibleLoanPaisa, a.RevisedAcceptedAt),
            a.PaymentMode is { } mode
                ? new LoanDownPaymentResponse(LoanRules.ModeName(mode), a.CashPaisa, a.QrPaisa, a.QrPaidAt, a.CashReceiptNo, a.CashConfirmedAt)
                : null,
            a.QrRef is null || a.QrExpiresAt is not { } qrExpires
                ? null
                : new LoanQrResponse(
                    a.QrRef, a.QrString ?? "",
                    a.PaymentMode == LoanPaymentMode.Cash ? "ACCOUNT_VERIFICATION" : "DOWN_PAYMENT",
                    a.QrPaisa,
                    a.QrPaidAt is not null ? "PAID" : a.Stage is LoanStage.Cancelled ? "CANCELLED" : now >= qrExpires ? "EXPIRED" : "WAITING",
                    qrExpires, a.QrPaidAt),
            a.Stage == LoanStage.Booked ? new LoanBookingResponse(a.LoanAccountNo, a.BookedAt, a.DeliveryInvoiceNo) : null,
            a.DeviceIdentifier is { } device ? new LoanDeviceResponse(device, a.DeviceLabel) : null,
            a.WaiverAgreedAt is { } agreedAt ? new LoanWaiverResponse(agreedAt, a.WaiverAgreedBy ?? "", a.WaiverText ?? "") : null,
            a.SettledAt is { } settledAt
                ? new LoanSettledResponse(settledAt, a.SettledBy ?? "", a.DoiFileName ?? "", a.VatBillFileName ?? "")
                : null,
            new LoanRulesResponse(LoanRules.MinQrPaisa, LoanRules.VerifyPaisa, LoanRules.QrExpirySeconds, LoanRules.OtpLength),
            OutletRef(a, outlets),
            LoanRules.MethodName(a.PaymentMethod));
    }

    private static LoanOutletRef? OutletRef(LoanApplication a, IReadOnlyDictionary<Guid, OutletName>? outlets) =>
        a.OutletId is { } id && outlets?.GetValueOrDefault(id) is { } o ? new LoanOutletRef(o.Id, o.Name, o.BranchId, o.BranchName) : null;

    /// <summary>Store and outlet names for a page of applications.</summary>
    private sealed record ListNames(IReadOnlyDictionary<Guid, string> Stores, IReadOnlyDictionary<Guid, OutletName> Outlets);

    private async Task<ListNames> NamesAsync(IReadOnlyCollection<LoanApplication> rows, CancellationToken cancellationToken) =>
        new(await StoreNamesAsync(cancellationToken),
            await scopes.OutletNamesAsync(rows.Select(a => a.OutletId).OfType<Guid>(), cancellationToken));

    private static LoanBankRef BankRef(LoanApplication a) =>
        new(a.BankId, a.BankCode, a.BankName, LoanRules.ShortName(a.BankName));

    private static LoanListItemResponse ListItem(LoanApplication a, ListNames names) => new(
        a.Id, a.Reference, a.CreatedAt, LoanRules.StageName(a.Stage), a.HasPendingRevisedOffer,
        a.MerchantId is { } m ? names.Stores.GetValueOrDefault(m, "") : "Fintara",
        a.ProductName, BankRef(a), a.AccountName, a.MobileMasked, a.WaiverAgreedAt is not null,
        a.Tenure, a.EmiPaisa, a.LoanPaisa, a.MrpPaisa, a.LoanOfferRef, a.ProductId, a.CategoryName, a.Brand,
        a.EligibilityNo, a.PreApprovalNo, a.DeliveryInvoiceNo, a.SettledAt, OutletRef(a, names.Outlets),
        LoanRules.MethodName(a.PaymentMethod));

    private LoanSettlementResponse SettlementOf(LoanApplication a, ListNames names)
    {
        var (fee, vat, settlement) = LoanRules.Settlement(a.LoanPaisa, a.QrPaisa);
        return new LoanSettlementResponse(ListItem(a, names), a.BookedAt ?? a.CreatedAt, a.LoanAccountNo,
            a.DownPaymentPaisa, a.QrPaisa, fee, vat, settlement,
            a.SettledAt is null ? "PENDING" : "SETTLED", a.DoiFileName, a.VatBillFileName);
    }

    private async Task<LoanStoreRef> StoreOfAsync(Guid? merchantId, CancellationToken cancellationToken)
    {
        var merchant = merchantId is { } id ? await tenants.GetByIdAsync(id, cancellationToken) : null;
        return merchant is null
            ? new LoanStoreRef("fintara", "", "Fintara")
            : new LoanStoreRef(merchant.Id.ToString(), merchant.Code, merchant.Name);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> StoreNamesAsync(CancellationToken cancellationToken) =>
        (await tenants.GetByTypeAsync(TenantType.Merchant, cancellationToken)).ToDictionary(t => t.Id, t => t.Name);

    // ── Helpers ────────────────────────────────────────────────

    /// <summary>Settings "Vcc:InSettlements" off hides paid VCC sales from settlements (nothing is deleted).</summary>
    private bool InSettlements(LoanApplication application) => !application.IsVcc || _vcc.InSettlements;

    /// <summary>A product the caller may sell, its category, and the MRP and discount in paisa.</summary>
    private async Task<(Product Product, ProductCategory? Category, long MrpPaisa, long DiscountPaisa)> ProductForSaleAsync(
        User caller, Guid? merchantId, Guid? productId, long? discount, CancellationToken cancellationToken)
    {
        var product = productId is { } id ? await products.GetProductAsync(id, cancellationToken) : null;
        if (product is null || (!product.IsGlobal && product.OwnerMerchantId != merchantId && caller.Type != UserType.SuperAdmin))
        {
            throw Field("productId", "Choose a product.");
        }
        if (!product.IsActive) throw Field("productId", "This product is no longer sold.");
        var category = (await products.GetCategoriesAsync(includeArchived: true, cancellationToken))
            .FirstOrDefault(c => c.Id == product.CategoryId);

        var mrpPaisa = (long)(product.Mrp * 100);
        var discountPaisa = discount ?? 0;
        if (discountPaisa < 0 || discountPaisa >= mrpPaisa) throw Field("discount", "Enter a discount less than the MRP.");
        return (product, category, mrpPaisa, discountPaisa);
    }

    private async Task<(User Caller, LoanApplication Application)> LoadAsync(
        Guid callerId, Guid id, LoanStage expected, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        var application = await GetScopedAsync(caller, id, cancellationToken);
        if (application.Stage != expected) throw MovedOn(application);
        return (caller, application);
    }

    /// <summary>One the caller may see; another merchant's is reported as not found.</summary>
    private async Task<LoanApplication> GetScopedAsync(User caller, Guid id, CancellationToken cancellationToken) =>
        await GetScopedAsync(await ScopeOfAsync(caller, null, null, cancellationToken), id, cancellationToken);

    /// <summary>One within a scope; anything outside it is reported as not found.</summary>
    private async Task<LoanApplication> GetScopedAsync(LoanScope scope, Guid id, CancellationToken cancellationToken)
    {
        var application = await store.GetAsync(id, cancellationToken);
        if (application is null
            || (!scope.All && application.MerchantId != scope.MerchantId)
            || (scope.OutletIds is { } outlets && (application.OutletId is not { } outlet || !outlets.Contains(outlet))))
        {
            throw new NotFoundException("This application doesn’t exist.");
        }
        return application;
    }

    /// <summary>
    /// What the caller sees (OrgScopeService): every application for Fintara, the merchant's for a
    /// merchant-level role, a branch's or outlet's for a branch or outlet manager; narrowed by the
    /// branch or outlet they filter on.
    /// </summary>
    private async Task<LoanScope> ScopeOfAsync(User caller, Guid? branchId, Guid? outletId, CancellationToken cancellationToken)
    {
        if (caller.Type is not (UserType.SuperAdmin or UserType.Merchant) || (caller.Type == UserType.Merchant && caller.OrganisationId is null))
        {
            throw new ForbiddenAccessException("Only stores and Fintara can see loan applications.");
        }
        var org = await scopes.OfAsync(caller, cancellationToken);
        return new LoanScope(org.All, org.MerchantId, await scopes.OutletsForAsync(org, branchId, outletId, cancellationToken));
    }

    private async Task SaveAsync(User caller, LoanApplication application, string action, CancellationToken cancellationToken)
    {
        await store.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(caller.Id, application, action, cancellationToken);
    }

    private Task WriteAuditAsync(Guid actorId, LoanApplication application, string action, CancellationToken cancellationToken) =>
        audit.WriteAsync(actorId, action, "LoanApplication", application.Id,
            new { application.Reference, Stage = LoanRules.StageName(application.Stage) }, cancellationToken);

    /// <summary>A step the application refuses at its stage reads as "moved on", not as a server error.</summary>
    private static T Step<T>(Func<T> step)
    {
        try
        {
            return step();
        }
        catch (InvalidOperationException e)
        {
            throw new ConflictException(e.Message);
        }
    }

    private static void Step(Action step) => Step(() =>
    {
        step();
        return true;
    });

    /// <summary>Applications made before the gateway was connected have no reference the bank knows.</summary>
    private static void RequireGateway(LoanApplication application)
    {
        if (application.GatewayReference is null) throw new ConflictException(LoanRules.StartedBeforeGateway);
    }

    private static ConflictException MovedOn(LoanApplication application) =>
        new($"This application has moved on ({LoanRules.StageName(application.Stage).Replace('_', ' ').ToLowerInvariant()}). The screen has been refreshed.");

    private static ConflictException Field(string field, string message) =>
        new(new Dictionary<string, string> { [field] = message });

    private static (int Page, int PageSize) Paging(int? page, int? pageSize, int fallback) =>
        (Math.Max(1, page ?? 1), Math.Clamp(pageSize ?? fallback, 1, MaxPageSize));

    private string Protect(string value, Guid id) => protector.Protect(Encoding.UTF8.GetBytes(value), id);

    private string Unprotect(string value, Guid id) => Encoding.UTF8.GetString(protector.Unprotect(value, id));

    private DateTime Now() => time.GetUtcNow().UtcDateTime;

    private async Task<User> GetCallerAsync(Guid callerId, CancellationToken cancellationToken) =>
        await users.GetByIdAsync(callerId, cancellationToken) ?? throw new ForbiddenAccessException("Unknown user.");
}
