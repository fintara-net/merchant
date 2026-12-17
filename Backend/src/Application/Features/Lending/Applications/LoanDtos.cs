namespace PermissionApp.Application.Features.Lending.Applications;

// The shapes the dashboard reads and sends (Frontend/src/features/loans/types.ts). Money is paisa;
// stages and modes use the dashboard's names (OTP_SENT, CASH_AND_QR…). The dashboard adds the
// stage labels and statuses itself.

// ── Requests ─────────────────────────────────────────────────

/// <param name="OutletId">The outlet it's sold at; an outlet manager's own is used when left out.</param>
public sealed record NewLoanApplicationRequest(
    Guid? ProductId, int Tenure, string BankId, string AccountNumber, string AccountName, string Mobile, long? DiscountPaisa,
    Guid? OutletId = null);

/// <summary>A sale paid by VCC: a bank and a plan, but no account number or mobile.</summary>
public sealed record NewVccSaleRequest(Guid? ProductId, int Tenure, string? BankId, long? DiscountPaisa, Guid? OutletId = null);

public sealed record VerifyOtpRequest(string Code);

public sealed record DeviceInput(string Value);

/// <summary>The words the store agreed to; who agreed and when are taken from the signed-in user.</summary>
public sealed record WaiverInput(string Text);

public sealed record DownPaymentRequest(string Mode, long? CashPaisa, DeviceInput? Device, WaiverInput? Waiver);

/// <summary>The dummy payment: no receipt pays the QR; a receipt confirms the cash taken.</summary>
public sealed record CompletePaymentRequest(string? CashReceiptNo);

public sealed record CancelLoanRequest(string? Reason);

/// <param name="BranchId">Only this branch's outlets (within what the caller may see).</param>
/// <param name="OutletId">Only this outlet (within what the caller may see).</param>
public sealed record LoanListQuery(
    string? Q, string? Status, string? Category, string? Brand, Guid? ProductId, int? Tenure, string? BankId,
    DateOnly? From, DateOnly? To, bool? WithoutImei, int? Page, int? PageSize, Guid? BranchId = null, Guid? OutletId = null,
    string? Method = null);

public sealed record LoanSettlementQuery(
    string? Range, string? Bank, string? State, int? Page, int? PageSize, Guid? BranchId = null, Guid? OutletId = null,
    string? Method = null);

/// <summary>Narrows the summary to one branch or outlet.</summary>
/// <param name="Method">LOAN or VCC; both when left out.</param>
public sealed record LoanPlaceQuery(Guid? BranchId, Guid? OutletId, string? Method = null);

/// <summary>The outlet a loan was sold at, and its branch.</summary>
public sealed record LoanOutletRef(Guid Id, string Name, Guid? BranchId, string? BranchName);

// ── One application ─────────────────────────────────────────

public sealed record LoanStoreRef(string Id, string Code, string Name);
public sealed record LoanProductRef(Guid Id, string Name, string DeviceLabel, bool DeviceLockEnabled);
public sealed record LoanBankRef(string Id, string Code, string Name, string ShortName);
public sealed record LoanCustomerRef(string AccountName, string AccountNoMasked, string MobileMasked);

public sealed record LoanPlanResponse(
    int Tenure, long LoanPaisa, long DownPaymentPaisa, long EmiPaisa, long LastEmiPaisa,
    long DiscountPaisa, long MrpPaisa, int FinanceBps);

public sealed record LoanInstalmentResponse(int Seq, string DueDate, long AmountPaisa);

public sealed record LoanOtpResponse(
    int Length, DateTime SentAt, DateTime ResendAvailableAt, int ResendsLeft, int AttemptsLeft, DateTime ExpiresAt, string SentTo);

public sealed record LoanConsentResponse(string Text, DateTime? GivenAt);

public sealed record LoanOfferResponse(
    string LoanOfferRef, string? PreApprovalNo, DateTime? ExpiresAt, DateTime? DecidedAt, long? EligibleLoanPaisa, DateTime? RevisedAcceptedAt);

public sealed record LoanDownPaymentResponse(
    string Mode, long CashPaisa, long QrPaisa, DateTime? QrPaidAt, string? CashReceiptNo, DateTime? CashConfirmedAt);

public sealed record LoanQrResponse(
    string QrRef, string Payload, string Purpose, long AmountPaisa, string Status, DateTime ExpiresAt, DateTime? PaidAt);

public sealed record LoanBookingResponse(string? LoanAccountNo, DateTime? BookedAt, string? DeliveryInvoiceNo);
public sealed record LoanDeviceResponse(string Imei, string Label);
public sealed record LoanWaiverResponse(DateTime AgreedAt, string AgreedBy, string Text);

public sealed record LoanRulesResponse(long MinQrPaisa, long VerifyPaisa, int QrExpirySec, int OtpLength);

public sealed record LoanApplicationResponse(
    Guid Id,
    string Reference,
    string Stage,
    string? CloseReason,
    string? CloseReasonText,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime ServerTime,
    string? EligibilityNo,
    LoanStoreRef Store,
    LoanProductRef Product,
    LoanBankRef Bank,
    LoanCustomerRef Customer,
    LoanPlanResponse Plan,
    IReadOnlyList<LoanInstalmentResponse> Instalments,
    LoanOtpResponse? Otp,
    LoanConsentResponse Consent,
    LoanOfferResponse? Offer,
    LoanDownPaymentResponse? DownPayment,
    LoanQrResponse? Qr,
    LoanBookingResponse? Booking,
    LoanDeviceResponse? Device,
    LoanWaiverResponse? DeviceWaiver,
    LoanSettledResponse? Settlement,
    LoanRulesResponse Rules,
    LoanOutletRef? Outlet = null,
    string PaymentMethod = "LOAN");

/// <summary>Settled by the store with the signed Delivery Order Invoice and the VAT bill.</summary>
public sealed record LoanSettledResponse(DateTime SettledAt, string SettledBy, string DoiFileName, string BillFileName);

public sealed record LoanDocumentUpload(Stream Content, long Length, string FileName);

public sealed record LoanDocumentFile(Stream Content, string ContentType, string FileName);

// ── Lists, settlements and reports ──────────────────────────

public sealed record LoanListItemResponse(
    Guid Id,
    string Reference,
    DateTime CreatedAt,
    string Stage,
    bool RevisedOfferPending,
    string StoreName,
    string ProductName,
    LoanBankRef Bank,
    string AccountName,
    string MobileMasked,
    bool SoldWithoutImei,
    int Tenure,
    long EmiPaisa,
    long LoanPaisa,
    long MrpPaisa,
    string? LoanOfferRef,
    Guid ProductId,
    string CategoryName,
    string Brand,
    string? EligibilityNo,
    string? PreApprovalNo,
    string? DeliveryInvoiceNo,
    DateTime? SettledAt,
    LoanOutletRef? Outlet = null,
    string PaymentMethod = "LOAN");

public sealed record LoanStatusCounts(int All, int Draft, int PreApproved, int Approved);

public sealed record LoanListResponse(
    IReadOnlyList<LoanListItemResponse> Items, int Total, LoanStatusCounts Counts, int Page, int PageSize);

public sealed record LoanSettlementResponse(
    LoanListItemResponse Loan,
    DateTime ApprovedAt,
    string? LoanAccountNo,
    long DownPaymentPaisa,
    long QrPaisa,
    long ServiceFeePaisa,
    long VatPaisa,
    long SettlementPaisa,
    string SettlementState,
    string? DoiFileName,
    string? BillFileName);

public sealed record LoanSettlementListResponse(
    IReadOnlyList<LoanSettlementResponse> Items, int Total, long TotalLoanPaisa, long TotalSettlementPaisa, int Page, int PageSize);

public sealed record LoanStatsResponse(
    int Started, int InProgress, int Booked, int Rejected, int Cancelled, long BookedLoanPaisa, long BookedSalesPaisa);

public sealed record LoanSettlementDueResponse(int Count, long LoanPaisa, long SettlementPaisa, DateTime? OldestBookedAt);

public sealed record LoanEmiSalesResponse(string Range, int Count, long SalesPaisa);

public sealed record LoanSummaryResponse(
    LoanStatsResponse Today,
    LoanSettlementDueResponse SettlementDue,
    IReadOnlyList<LoanListItemResponse> Recent,
    IReadOnlyList<LoanEmiSalesResponse> EmiSales);
