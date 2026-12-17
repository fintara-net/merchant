using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Lending.Applications;

/// <summary>The loan maths and fixed rules, the same as the dashboard's (Frontend/src/features/loans).</summary>
public static class LoanRules
{
    public static readonly int[] Tenures = [3, 6, 9, 12, 18];
    public const int FinanceBps = 8000;

    /// <summary>The largest settlement document (signed invoice or VAT bill) the store can upload</summary>
    public const long MaxDocumentBytes = 5 * 1024 * 1024;

    /// <summary>Cash + QR: at least Rs 1 must be paid by QR.</summary>
    public const long MinQrPaisa = 100;
    /// <summary>Full cash: Rs 100 is paid by QR from the customer's own account, to verify it.</summary>
    public const long VerifyPaisa = 10_000;
    public const int QrExpirySeconds = 300;
    public const int OtpLength = 6;
    public static readonly TimeSpan OfferValidFor = TimeSpan.FromDays(1);

    /// <summary>OneBNPL's service fee on the loan, and the VAT on that fee (basis points).</summary>
    public const int ServiceFeeBps = 1000;
    public const int VatBps = 1300;

    public const string Consent =
        "I apply for a 0% EMI loan from the bank named above for this purchase, agree to its terms, " +
        "and allow the monthly installments to be debited from my account.";
    public const string NotEligible = "The bank isn’t able to offer a loan at the moment.";
    public const string NotPaidYet = "The customer hasn’t paid yet. Check again once they have.";
    public const string PaymentFailed = "The payment didn’t go through. Cancel and start a new application.";
    public const string StartedBeforeGateway = "This application was started before the bank connection. Start a new application.";

    /// <summary>The bank's reason for declining, when it gives one that fits.</summary>
    public static string DeclineMessage(string? bankMessage) =>
        string.IsNullOrWhiteSpace(bankMessage) || bankMessage.Trim().Length > 300 ? NotEligible : bankMessage.Trim();

    /// <summary>Loan account No., e.g. LN-261205-0001.</summary>
    public static string LoanAccountNo(DateTime utc, long number) => $"LN-{NepalYmd(utc)}-{number:D4}";

    /// <summary>The bank finances a share of the price in whole rupees; installments are whole rupees too.</summary>
    public static LoanPlan PlanFor(long mrpPaisa, long discountPaisa, int tenure)
    {
        var price = mrpPaisa - discountPaisa;
        var loan = (long)Math.Round(price * (decimal)FinanceBps / 10_000 / 100, MidpointRounding.AwayFromZero) * 100;
        return WithLoan(mrpPaisa, discountPaisa, tenure, loan, FinanceBps);
    }

    /// <summary>The plan for a given loan, e.g. the lower one of a partial approval.</summary>
    public static LoanPlan WithLoan(long mrpPaisa, long discountPaisa, int tenure, long loanPaisa, int? financeBps = null)
    {
        var price = mrpPaisa - discountPaisa;
        var emi = loanPaisa / tenure / 100 * 100;
        var bps = financeBps ?? (int)Math.Round((decimal)loanPaisa / price * 10_000);
        return new LoanPlan(mrpPaisa, discountPaisa, tenure, bps, loanPaisa, price - loanPaisa, emi, loanPaisa - emi * (tenure - 1));
    }

    /// <summary>Due dates every 30 days from the start.</summary>
    public static List<LoanInstalment> Schedule(LoanPlan plan, DateTime start) =>
        Enumerable.Range(1, plan.Tenure)
            .Select(i => new LoanInstalment(i, DateOnly.FromDateTime(start.AddDays(30 * i)),
                i == plan.Tenure ? plan.LastEmiPaisa : plan.EmiPaisa))
            .ToList();

    public static (long ServiceFee, long Vat, long Settlement) Settlement(long loanPaisa, long qrPaisa)
    {
        var fee = (long)Math.Round(loanPaisa * (decimal)ServiceFeeBps / 10_000, MidpointRounding.AwayFromZero);
        var vat = (long)Math.Round(fee * (decimal)VatBps / 10_000, MidpointRounding.AwayFromZero);
        return (fee, vat, loanPaisa + qrPaisa - fee - vat);
    }

    public static string MaskAccount(string number) => $"•••• {number[^4..]}";
    public static string MaskMobile(string mobile) => $"{mobile[..2]}XXXXX{mobile[^3..]}";

    // ── Nepal days (UTC+5:45), as the reports count them ──────

    private static readonly TimeSpan NepalOffset = new(5, 45, 0);

    public static DateTime StartOfNepalDay(DateTime utc) =>
        DateTime.SpecifyKind((utc + NepalOffset).Date - NepalOffset, DateTimeKind.Utc);

    public static DateTime NepalDayStart(DateOnly day) =>
        DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue) - NepalOffset, DateTimeKind.Utc);

    /// <summary>yymmdd in Nepal Time, for the numbers (AP-251205-0001)</summary>
    public static string NepalYmd(DateTime utc) => (utc + NepalOffset).ToString("yyMMdd");

    /// <summary>A settlement period's start and end (end exclusive), counted in Nepal days.</summary>
    public static (DateTime From, DateTime To) Period(string range, DateTime now)
    {
        var today = StartOfNepalDay(now);
        return range switch
        {
            "yesterday" => (today.AddDays(-1), today),
            "7d" => (today.AddDays(-6), DateTime.MaxValue),
            "15d" => (today.AddDays(-14), DateTime.MaxValue),
            "30d" => (today.AddDays(-29), DateTime.MaxValue),
            _ => (today, DateTime.MaxValue)
        };
    }

    public static readonly string[] Ranges = ["today", "yesterday", "7d", "15d", "30d"];

    // ── The names the dashboard uses ───────────────────────────

    public static string StageName(LoanStage stage) => stage switch
    {
        LoanStage.OtpSent => "OTP_SENT",
        LoanStage.BankReview => "BANK_REVIEW",
        LoanStage.PreApproved => "PRE_APPROVED",
        LoanStage.DownPaymentPending => "DOWN_PAYMENT_PENDING",
        LoanStage.CashPending => "CASH_PENDING",
        LoanStage.Booked => "BOOKED",
        LoanStage.Rejected => "REJECTED",
        _ => "CANCELLED"
    };

    /// <summary>The longest "agreed by" / "settled by" text: its columns are varchar(200)</summary>
    public const int MaxPersonLabelLength = 200;

    /// <summary>Who did something, as stored on the application: "First Last (username)", cut to fit its column.</summary>
    public static string PersonLabel(User user)
    {
        var label = $"{user.FirstName} {user.LastName} ({user.Username})".Trim();
        if (label.Length <= MaxPersonLabelLength) return label;
        // Never keep half of a character that takes two UTF-16 units (an emoji, for example)
        var cut = char.IsHighSurrogate(label[MaxPersonLabelLength - 1]) ? MaxPersonLabelLength - 1 : MaxPersonLabelLength;
        return label[..cut];
    }

    /// <summary>
    /// Shown in Applications and Reports: a settled loan is still an approved one, so it stays
    /// listed and counts as Approved; the list only marks it settled.
    /// </summary>
    public static bool IsListed(LoanApplication application) =>
        StatusOf(application) is "DRAFT" or "PRE_APPROVED" or "APPROVED" or "SETTLED";

    /// <summary>Whether an application matches a status filter; "APPROVED" includes settled loans.</summary>
    public static bool HasStatus(LoanApplication application, string status) =>
        StatusOf(application) == status || (status == "APPROVED" && StatusOf(application) == "SETTLED");

    /// <summary>
    /// The status the lists show: Draft until the bank answers, Pre-Approved until booked, then
    /// Approved, and Settled once the store has uploaded the documents. A settled loan stays in
    /// Applications and Reports and counts as Approved there (IsListed, HasStatus).
    /// </summary>
    public static string StatusOf(LoanApplication application) => application.Stage switch
    {
        LoanStage.OtpSent or LoanStage.BankReview => "DRAFT",
        LoanStage.PreApproved or LoanStage.DownPaymentPending or LoanStage.CashPending => "PRE_APPROVED",
        LoanStage.Booked => application.SettledAt is null ? "APPROVED" : "SETTLED",
        LoanStage.Rejected => "REJECTED",
        _ => "CANCELLED"
    };

    public static string? CloseReasonName(LoanCloseReason? reason) => reason switch
    {
        LoanCloseReason.BankRejected => "BANK_REJECTED",
        LoanCloseReason.CancelledByStore => "CANCELLED_BY_STORE",
        LoanCloseReason.EditedByStore => "EDITED_BY_STORE",
        _ => null
    };

    public static string MethodName(LoanPaymentMethod method) => method == LoanPaymentMethod.Vcc ? "VCC" : "LOAN";

    /// <summary>"LOAN" or "VCC"; anything else (or nothing) is no filter.</summary>
    public static LoanPaymentMethod? ParseMethod(string? method) => method?.Trim().ToUpperInvariant() switch
    {
        "LOAN" => LoanPaymentMethod.Loan,
        "VCC" => LoanPaymentMethod.Vcc,
        _ => null
    };

    public static string ModeName(LoanPaymentMode mode) => mode switch
    {
        LoanPaymentMode.Qr => "QR",
        LoanPaymentMode.CashAndQr => "CASH_AND_QR",
        _ => "CASH"
    };

    public static LoanPaymentMode? ParseMode(string? mode) => mode switch
    {
        "QR" => LoanPaymentMode.Qr,
        "CASH_AND_QR" => LoanPaymentMode.CashAndQr,
        "CASH" => LoanPaymentMode.Cash,
        _ => null
    };

    /// <summary>"Siddhartha Bank" → "SB" (three letters at most)</summary>
    public static string ShortName(string bankName)
    {
        var initials = string.Concat(bankName.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpperInvariant(word[0])));
        return initials.Length > 3 ? initials[..3] : initials;
    }
}
