using PermissionApp.Domain.Common;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Domain.Entities;

/// <summary>The plan a loan is made on: what the customer pays, borrows and repays each month. Paisa.</summary>
public sealed record LoanPlan(
    long MrpPaisa,
    long DiscountPaisa,
    int Tenure,
    int FinanceBps,
    long LoanPaisa,
    long DownPaymentPaisa,
    long EmiPaisa,
    long LastEmiPaisa)
{
    /// <summary>What the customer pays for the item: the MRP less any discount.</summary>
    public long PricePaisa => MrpPaisa - DiscountPaisa;
}

/// <summary>
/// One EMI loan application, from the store sending it to the bank booking the loan. Rows are
/// never deleted: a cancelled or rejected application is closed and kept. Each step is a method
/// that refuses to run at the wrong stage, so the stages can't be skipped or repeated.
/// </summary>
public sealed class LoanApplication : BaseEntity
{
    private readonly List<LoanInstalment> _instalments = [];

    private LoanApplication() { }

    public LoanApplication(
        string reference,
        Guid? merchantId,
        Guid createdByUserId,
        Guid productId,
        string productName,
        string sku,
        string brand,
        string categorySlug,
        string categoryName,
        string deviceLabel,
        bool deviceLockEnabled,
        LoanPlan plan,
        string bankId,
        string bankCode,
        string bankName,
        string accountName,
        string accountNumberMasked,
        string mobileMasked,
        string consentText)
    {
        Reference = reference;
        MerchantId = merchantId;
        CreatedByUserId = createdByUserId;
        ProductId = productId;
        ProductName = productName;
        Sku = sku;
        Brand = brand;
        CategorySlug = categorySlug;
        CategoryName = categoryName;
        DeviceLabel = deviceLabel;
        DeviceLockEnabled = deviceLockEnabled;
        SetPlan(plan);
        RequestedLoanPaisa = plan.LoanPaisa;
        BankId = bankId;
        BankCode = bankCode;
        BankName = bankName;
        AccountName = accountName;
        AccountNumberMasked = accountNumberMasked;
        MobileMasked = mobileMasked;
        ConsentText = consentText;
        Stage = LoanStage.OtpSent;
    }

    /// <summary>
    /// A sale paid by VCC: the customer picks a bank and a plan, pays the down payment by QR and the
    /// VCC pays the loan over the EMIs. No account, mobile, code or credit check; booked with a DOI
    /// only. Our own reference is the gateway's reference number.
    /// </summary>
    public static LoanApplication StartVcc(
        string reference,
        Guid? merchantId,
        Guid createdByUserId,
        Guid productId,
        string productName,
        string sku,
        string brand,
        string categorySlug,
        string categoryName,
        string deviceLabel,
        LoanPlan plan,
        string bankId,
        string bankCode,
        string bankName)
    {
        var sale = new LoanApplication(
            reference, merchantId, createdByUserId, productId, productName, sku, brand, categorySlug, categoryName,
            deviceLabel, false, plan, bankId, bankCode, bankName, "", "", "", "")
        {
            PaymentMethod = LoanPaymentMethod.Vcc,
            GatewayReference = reference,
            PaymentMode = LoanPaymentMode.Qr,
            QrPaisa = plan.DownPaymentPaisa,
            Stage = LoanStage.DownPaymentPending
        };
        sale.SetCustomerContact("", "");
        return sale;
    }

    /// <summary>Application No., e.g. AP-261205-0001.</summary>
    public string Reference { get; private set; } = null!;

    /// <summary>The store's merchant; null when Fintara staff made it.</summary>
    public Guid? MerchantId { get; private set; }

    /// <summary>
    /// The merchant's outlet it was sold at (a Branch row with a parent branch); null for a
    /// merchant without outlets, and for older applications. Decides who sees it.
    /// </summary>
    public Guid? OutletId { get; private set; }
    public Guid CreatedByUserId { get; private set; }

    public LoanPaymentMethod PaymentMethod { get; private set; }
    public bool IsVcc => PaymentMethod == LoanPaymentMethod.Vcc;

    // The product as it was when sold
    public Guid ProductId { get; private set; }
    public string ProductName { get; private set; } = null!;
    public string Sku { get; private set; } = null!;
    public string Brand { get; private set; } = null!;
    public string CategorySlug { get; private set; } = null!;
    public string CategoryName { get; private set; } = null!;
    /// <summary>"IMEI Number" or "Serial Number".</summary>
    public string DeviceLabel { get; private set; } = null!;
    public bool DeviceLockEnabled { get; private set; }

    // The plan
    public long MrpPaisa { get; private set; }
    public long DiscountPaisa { get; private set; }
    public int Tenure { get; private set; }
    public int FinanceBps { get; private set; }
    public long LoanPaisa { get; private set; }
    public long DownPaymentPaisa { get; private set; }
    public long EmiPaisa { get; private set; }
    public long LastEmiPaisa { get; private set; }
    /// <summary>The loan first asked for; kept when a revised (partial) offer is accepted.</summary>
    public long RequestedLoanPaisa { get; private set; }

    // The bank
    public string BankId { get; private set; } = null!;
    public string BankCode { get; private set; } = null!;
    public string BankName { get; private set; } = null!;

    // The customer: the account number and mobile are stored encrypted, with a masked copy to show
    public string AccountName { get; private set; } = null!;
    public string AccountNumberEnc { get; private set; } = null!;
    public string AccountNumberMasked { get; private set; } = null!;
    public string MobileEnc { get; private set; } = null!;
    public string MobileMasked { get; private set; } = null!;
    public string ConsentText { get; private set; } = null!;
    public DateTime? ConsentGivenAt { get; private set; }

    public LoanStage Stage { get; private set; }
    public LoanCloseReason? CloseReason { get; private set; }
    public string? CloseMessage { get; private set; }

    // The customer's code, sent by the bank through the Plus Gateway
    public string? GatewayReference { get; private set; }
    public string? GatewayMaskedMobile { get; private set; }
    public DateTime? OtpExpiresAt { get; private set; }

    /// <summary>Only on applications made with the simulated gateway; kept, never written.</summary>
    public string? OtpDemoCode { get; private set; }

    // The bank's decision
    public DateTime? BankReviewStartedAt { get; private set; }
    public string? EligibilityNo { get; private set; }
    public string? PreApprovalNo { get; private set; }
    public string? LoanOfferRef { get; private set; }
    public DateTime? DecidedAt { get; private set; }
    public DateTime? OfferExpiresAt { get; private set; }
    /// <summary>A partial approval: the loan the bank approved instead of the one asked for.</summary>
    public long? EligibleLoanPaisa { get; private set; }
    public DateTime? RevisedAcceptedAt { get; private set; }
    public bool PartialApproval => EligibleLoanPaisa is { } eligible && eligible < RequestedLoanPaisa;
    public bool HasPendingRevisedOffer =>
        Stage == LoanStage.PreApproved && EligibleLoanPaisa is { } e && e < LoanPaisa && RevisedAcceptedAt is null;

    // The down payment
    public LoanPaymentMode? PaymentMode { get; private set; }
    public long CashPaisa { get; private set; }
    public long QrPaisa { get; private set; }
    public string? QrRef { get; private set; }
    public string? QrString { get; private set; }
    public DateTime? QrExpiresAt { get; private set; }
    public DateTime? QrPaidAt { get; private set; }
    public string? CashReceiptNo { get; private set; }
    public DateTime? CashConfirmedAt { get; private set; }

    // The item sold: its IMEI or serial number, or the store's agreement to sell without one
    public string? DeviceIdentifier { get; private set; }
    public string? WaiverAgreedBy { get; private set; }
    public DateTime? WaiverAgreedAt { get; private set; }
    public string? WaiverText { get; private set; }

    // The booked loan
    public string? LoanAccountNo { get; private set; }
    public DateTime? BookedAt { get; private set; }
    public string? DeliveryInvoiceNo { get; private set; }

    // Settled: the store uploaded the signed Delivery Order Invoice and the VAT bill
    public DateTime? SettledAt { get; private set; }
    public Guid? SettledByUserId { get; private set; }
    public string? SettledBy { get; private set; }
    public string? DoiFileKey { get; private set; }
    public string? DoiFileName { get; private set; }
    public string? VatBillFileKey { get; private set; }
    public string? VatBillFileName { get; private set; }

    /// <summary>Bumped on every change, so two people can't move the same application at once.</summary>
    public int Version { get; private set; }

    public IReadOnlyList<LoanInstalment> Instalments => _instalments;

    /// <summary>The bank texted the customer a code: the gateway's reference and the number it went to.</summary>
    public void SetOtp(string gatewayReference, string gatewayMaskedMobile, DateTime expiresAt)
    {
        GatewayReference = gatewayReference;
        GatewayMaskedMobile = gatewayMaskedMobile;
        OtpExpiresAt = expiresAt;
    }

    /// <summary>Where it was sold; set once, when it's made.</summary>
    public void AtOutlet(Guid? outletId) => OutletId = outletId;

    /// <summary>The account number and mobile, encrypted against this application's id.</summary>
    public void SetCustomerContact(string accountNumberEnc, string mobileEnc)
    {
        AccountNumberEnc = accountNumberEnc;
        MobileEnc = mobileEnc;
    }

    // ── Steps ──────────────────────────────────────────────────

    /// <summary>The customer read out the code: their consent is given and the bank reviews.</summary>
    public void VerifyOtp(string eligibilityNo, DateTime now)
    {
        Expect(LoanStage.OtpSent);
        ConsentGivenAt = now;
        EligibilityNo = eligibilityNo;
        BankReviewStartedAt = now;
        Move(LoanStage.BankReview);
    }

    /// <summary>The bank approved, in full or (with a lower eligible loan) in part.</summary>
    public void Approve(string preApprovalNo, string loanOfferRef, long? eligibleLoanPaisa, DateTime now, DateTime offerExpiresAt)
    {
        Expect(LoanStage.BankReview);
        PreApprovalNo = preApprovalNo;
        LoanOfferRef = loanOfferRef;
        DecidedAt = now;
        OfferExpiresAt = offerExpiresAt;
        EligibleLoanPaisa = eligibleLoanPaisa is { } e && e < LoanPaisa ? e : null;
        Move(LoanStage.PreApproved);
    }

    public void Reject(string message, DateTime now)
    {
        Expect(LoanStage.BankReview);
        DecidedAt = now;
        Close(LoanStage.Rejected, LoanCloseReason.BankRejected, message);
    }

    /// <summary>The store takes the lower loan: the down payment grows by the difference.</summary>
    public void AcceptRevisedOffer(LoanPlan revised, DateTime now)
    {
        Expect(LoanStage.PreApproved);
        if (!HasPendingRevisedOffer) throw new InvalidOperationException("There's no revised offer to accept.");
        SetPlan(revised);
        RevisedAcceptedAt = now;
        Touch();
    }

    /// <summary>
    /// How the down payment is paid, with the item's IMEI or serial number (or the agreement to sell
    /// without the IMEI), and the QR to pay.
    /// </summary>
    public void ChooseDownPayment(
        LoanPaymentMode mode, long cashPaisa, string? deviceIdentifier,
        (string AgreedBy, DateTime AgreedAt, string Text)? waiver,
        string qrRef, string qrString, DateTime qrExpiresAt)
    {
        Expect(LoanStage.PreApproved);
        if (HasPendingRevisedOffer) throw new InvalidOperationException("Accept the revised offer first.");
        PaymentMode = mode;
        CashPaisa = cashPaisa;
        QrPaisa = DownPaymentPaisa - cashPaisa;
        DeviceIdentifier = deviceIdentifier;
        if (deviceIdentifier is null && waiver is { } w)
        {
            WaiverAgreedBy = w.AgreedBy;
            WaiverAgreedAt = w.AgreedAt;
            WaiverText = w.Text;
        }
        QrRef = qrRef;
        QrString = qrString;
        QrExpiresAt = qrExpiresAt;
        Move(LoanStage.DownPaymentPending);
    }

    /// <summary>The QR was paid. With cash still to take the store confirms it next; otherwise the loan is booked.</summary>
    public bool PayQr(DateTime now)
    {
        Expect(LoanStage.DownPaymentPending);
        QrPaidAt = now;
        if (CashPaisa > 0)
        {
            Move(LoanStage.CashPending);
            return false;
        }
        return true;
    }

    public void ConfirmCash(string receiptNo, DateTime now)
    {
        Expect(LoanStage.CashPending);
        CashReceiptNo = receiptNo;
        CashConfirmedAt = now;
        Touch();
    }

    /// <summary>The bank booked the loan: its account, the Delivery Order No. and the EMI schedule.</summary>
    public void Book(string loanAccountNo, string deliveryInvoiceNo, DateTime now, IEnumerable<LoanInstalment> schedule)
    {
        if (IsVcc) throw new InvalidOperationException("A VCC sale has no loan to book.");
        if (Stage is not (LoanStage.DownPaymentPending or LoanStage.CashPending))
        {
            throw new InvalidOperationException("Only a paid down payment can be booked.");
        }
        LoanAccountNo = loanAccountNo;
        DeliveryInvoiceNo = deliveryInvoiceNo;
        BookedAt = now;
        _instalments.Clear();
        _instalments.AddRange(schedule);
        Move(LoanStage.Booked);
    }

    /// <summary>The VCC QR the customer scans, for the down payment.</summary>
    public void ShowVccQr(string qrRef, string qrString, DateTime qrExpiresAt)
    {
        if (!IsVcc) throw new InvalidOperationException("Only a VCC sale shows its QR straight away.");
        Expect(LoanStage.DownPaymentPending);
        QrRef = qrRef;
        QrString = qrString;
        QrExpiresAt = qrExpiresAt;
        Touch();
    }

    /// <summary>A VCC sale whose down payment is paid: the Delivery Order No. and the EMI schedule; no loan account.</summary>
    public void BookPaid(string deliveryInvoiceNo, DateTime now, IEnumerable<LoanInstalment> schedule)
    {
        if (!IsVcc) throw new InvalidOperationException("Only a VCC sale is booked without a loan.");
        Expect(LoanStage.DownPaymentPending);
        if (QrPaidAt is null) throw new InvalidOperationException("The QR isn't paid yet.");
        DeliveryInvoiceNo = deliveryInvoiceNo;
        BookedAt = now;
        _instalments.Clear();
        _instalments.AddRange(schedule);
        Move(LoanStage.Booked);
    }

    /// <summary>Closed by the store; the row is kept.</summary>
    public void Cancel(LoanCloseReason reason, string message)
    {
        if (Stage is LoanStage.Booked or LoanStage.Rejected or LoanStage.Cancelled)
        {
            throw new InvalidOperationException("This application can no longer be cancelled.");
        }
        Close(LoanStage.Cancelled, reason, message);
    }

    /// <summary>A booked loan is settled once, with the signed Delivery Order Invoice and the VAT bill.</summary>
    public void Settle(LoanDocument doi, LoanDocument vatBill, Guid userId, string userName, DateTime now)
    {
        if (Stage != LoanStage.Booked) throw new InvalidOperationException("Only a booked loan can be settled.");
        if (SettledAt is not null) throw new InvalidOperationException("This loan is already settled.");
        (DoiFileKey, DoiFileName) = (doi.Key, doi.FileName);
        (VatBillFileKey, VatBillFileName) = (vatBill.Key, vatBill.FileName);
        (SettledByUserId, SettledBy, SettledAt) = (userId, userName, now);
        Touch();
    }

    // ── Helpers ────────────────────────────────────────────────

    private void SetPlan(LoanPlan plan)
    {
        MrpPaisa = plan.MrpPaisa;
        DiscountPaisa = plan.DiscountPaisa;
        Tenure = plan.Tenure;
        FinanceBps = plan.FinanceBps;
        LoanPaisa = plan.LoanPaisa;
        DownPaymentPaisa = plan.DownPaymentPaisa;
        EmiPaisa = plan.EmiPaisa;
        LastEmiPaisa = plan.LastEmiPaisa;
    }

    public LoanPlan Plan => new(MrpPaisa, DiscountPaisa, Tenure, FinanceBps, LoanPaisa, DownPaymentPaisa, EmiPaisa, LastEmiPaisa);

    private void Close(LoanStage stage, LoanCloseReason reason, string message)
    {
        CloseReason = reason;
        CloseMessage = message;
        Move(stage);
    }

    private void Expect(LoanStage stage)
    {
        if (Stage != stage) throw new InvalidOperationException($"This application is at {Stage}, not {stage}.");
    }

    private void Move(LoanStage stage)
    {
        Stage = stage;
        Touch();
    }

    private void Touch() => Version++;
}

/// <summary>One EMI of a booked loan.</summary>
public sealed class LoanInstalment
{
    private LoanInstalment() { }

    public LoanInstalment(int seq, DateOnly dueDate, long amountPaisa)
    {
        Seq = seq;
        DueDate = dueDate;
        AmountPaisa = amountPaisa;
    }

    public Guid ApplicationId { get; private set; }
    public int Seq { get; private set; }
    public DateOnly DueDate { get; private set; }
    public long AmountPaisa { get; private set; }
}

/// <summary>A running number, e.g. the last Application No. given out. One row per kind of number.</summary>
public sealed class LoanNumberCounter
{
    private LoanNumberCounter() { }

    public LoanNumberCounter(string name, long value)
    {
        Name = name;
        Value = value;
    }

    public string Name { get; private set; } = null!;
    public long Value { get; private set; }
}

/// <summary>An uploaded document: where it is stored, and the name it was uploaded with.</summary>
public sealed record LoanDocument(string Key, string FileName);
