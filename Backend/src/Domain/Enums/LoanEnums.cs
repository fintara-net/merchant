namespace PermissionApp.Domain.Enums;

/// <summary>Where a loan application is, from the customer's code to the booked loan.</summary>
public enum LoanStage
{
    OtpSent = 0,
    BankReview = 1,
    PreApproved = 2,
    DownPaymentPending = 3,
    CashPending = 4,
    Booked = 5,
    Rejected = 6,
    Cancelled = 7
}

/// <summary>How the down payment is paid. Every way includes a QR payment.</summary>
public enum LoanPaymentMode
{
    /// <summary>All of it from the customer's mobile banking app.</summary>
    Qr = 0,
    /// <summary>Part in cash at the counter, the rest by QR.</summary>
    CashAndQr = 1,
    /// <summary>In cash, except a small QR payment that verifies the customer's account.</summary>
    Cash = 2
}

public enum LoanCloseReason
{
    BankRejected = 0,
    CancelledByStore = 1,
    /// <summary>Closed to start again, e.g. to try another bank.</summary>
    EditedByStore = 2
}

/// <summary>How the customer pays for the item: an EMI loan through a bank, or in full by VCC.</summary>
public enum LoanPaymentMethod
{
    Loan = 0,
    /// <summary>The full price by one QR, paid from the customer's virtual credit card. No loan.</summary>
    Vcc = 1
}
