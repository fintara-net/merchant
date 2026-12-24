using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Lending.Applications;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfLoanStore(AppDbContext db) : ILoanStore
{
    public async Task AddAsync(LoanApplication application, CancellationToken cancellationToken = default) =>
        await db.LoanApplications.AddAsync(application, cancellationToken);

    public Task<LoanApplication?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.LoanApplications.Include(a => a.Instalments).FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<LoanApplication>> ListAsync(LoanFilter f, CancellationToken cancellationToken = default)
    {
        var query = Scoped(f.Scope).AsNoTracking();
        if (f.CategorySlug is { Length: > 0 } category) query = query.Where(a => a.CategorySlug == category);
        if (f.Brand is { Length: > 0 } brand) query = query.Where(a => a.Brand == brand);
        if (f.ProductId is { } productId) query = query.Where(a => a.ProductId == productId);
        if (f.Tenure is { } tenure) query = query.Where(a => a.Tenure == tenure);
        if (f.BankId is { Length: > 0 } bankId) query = query.Where(a => a.BankId == bankId);
        if (f.BankCode is { Length: > 0 } bankCode) query = query.Where(a => a.BankCode == bankCode);
        if (f.CreatedFrom is { } from) query = query.Where(a => a.CreatedAt >= from);
        if (f.CreatedBefore is { } before) query = query.Where(a => a.CreatedAt < before);
        if (f.WithoutImei) query = query.Where(a => a.WaiverAgreedAt != null);
        if (f.Method is { } method) query = query.Where(a => a.PaymentMethod == method);
        if (f.BookedOnly) query = query.Where(a => a.Stage == LoanStage.Booked && a.BookedAt != null);
        if (f.BookedFrom is { } bookedFrom) query = query.Where(a => a.BookedAt >= bookedFrom);
        if (f.BookedBefore is { } bookedBefore) query = query.Where(a => a.BookedAt < bookedBefore);
        if (f.Text is { Length: > 0 } text)
        {
            var q = text.ToLower();
            query = query.Where(a =>
                a.Reference.ToLower().Contains(q) ||
                (a.EligibilityNo != null && a.EligibilityNo.ToLower().Contains(q)) ||
                (a.PreApprovalNo != null && a.PreApprovalNo.ToLower().Contains(q)) ||
                (a.DeliveryInvoiceNo != null && a.DeliveryInvoiceNo.ToLower().Contains(q)) ||
                (a.LoanAccountNo != null && a.LoanAccountNo.ToLower().Contains(q)) ||
                a.ProductName.ToLower().Contains(q) ||
                a.AccountName.ToLower().Contains(q) ||
                a.BankName.ToLower().Contains(q) ||
                a.BankCode.ToLower().Contains(q));
        }
        return await query.ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AwaitingPayment>> AwaitingPaymentAsync(
        LoanScope scope, DateTime qrExpiresFrom, CancellationToken cancellationToken = default) =>
        await Scoped(scope)
            .Where(a => a.Stage == LoanStage.DownPaymentPending && a.GatewayReference != null && a.QrRef != null
                && a.QrExpiresAt >= qrExpiresFrom)
            .Select(a => new AwaitingPayment(a.Id, a.QrExpiresAt!.Value))
            .ToListAsync(cancellationToken);

    public async Task<long> NextNumberAsync(string name, CancellationToken cancellationToken = default)
    {
        // One statement, so two stores never get the same number
        var values = await db.Database
            .SqlQueryRaw<long>("UPDATE \"LoanNumberCounters\" SET \"Value\" = \"Value\" + 1 WHERE \"Name\" = {0} RETURNING \"Value\"", name)
            .ToListAsync(cancellationToken);
        return values.Count == 1 ? values[0] : throw new InvalidOperationException($"No loan number counter \"{name}\".");
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("Someone else changed this application just now. The screen has been refreshed.");
        }
    }

    /// <summary>Every query on applications starts here, so none can skip the caller's merchant and outlets.</summary>
    private IQueryable<LoanApplication> Scoped(LoanScope scope)
    {
        var query = scope.All ? db.LoanApplications : db.LoanApplications.Where(a => a.MerchantId == scope.MerchantId);
        if (scope.OutletIds is { } outlets)
        {
            var ids = outlets.ToList();
            query = query.Where(a => a.OutletId != null && ids.Contains(a.OutletId.Value));
        }
        return query;
    }
}
