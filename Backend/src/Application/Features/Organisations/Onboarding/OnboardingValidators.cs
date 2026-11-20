using FluentValidation;
using PermissionApp.Application.Features.Users;

namespace PermissionApp.Application.Features.Organisations;

// Same rules as the dashboard's onboarding forms (Frontend/src/features/merchants/onboarding.ts).

internal static class OnboardingRules
{
    public const int MaxShareholders = 20;
    public const int MaxBranches = 50;
    public const int MaxOutletsPerBranch = 50;
    public const int MaxTerminalsPerOutlet = 10;
    public const long MaxDocumentBytes = 5 * 1024 * 1024;

    public static readonly string[] DocumentTypes = ["application/pdf", "image/jpeg", "image/png"];

    /// <summary>Mobile or landline, e.g. 9801234567 or 01-4412345</summary>
    public const string ContactNumberPattern = @"^[0-9+][0-9 -]{5,19}$";

    public const string TidPattern = "^[A-Z0-9-]{1,50}$";

    public static bool IsValidDocument(DocumentInput? d) =>
        d is not null
        && !string.IsNullOrWhiteSpace(d.FileName) && d.FileName.Length <= 255
        && DocumentTypes.Contains(d.ContentType)
        && d.SizeBytes is > 0 and <= MaxDocumentBytes;

    /// <summary>Nepal is up to 5h45 ahead of UTC, so "today" there may already be tomorrow in UTC.</summary>
    public static DateOnly NepalToday => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5.75));
}

public sealed class MerchantCompanyRequestValidator : AbstractValidator<MerchantCompanyRequest>
{
    public MerchantCompanyRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Company name is required").Length(2, 100);
        RuleFor(x => x.MerchantCode).NotEmpty().Matches(MerchantCodeRule.Pattern).WithMessage(MerchantCodeRule.Message);
        RuleFor(x => x.PanNumber).NotEmpty().Matches(@"^\d{9}$").WithMessage("PAN/VAT number must be 9 digits");
        RuleFor(x => x.RegistrationNumber).NotEmpty().WithMessage("Registration number is required")
            .MaximumLength(50)
            .Matches(@"^[A-Za-z0-9][A-Za-z0-9 ./-]*$").WithMessage("Use letters, numbers, spaces, dots, slashes or hyphens");
        RuleFor(x => x.RegistrationDate).NotNull().WithMessage("Registration date is required")
            .Must(d => d is null || d <= OnboardingRules.NepalToday).WithMessage("Registration date can't be in the future")
            .Must(d => d is null || d >= new DateOnly(1900, 1, 1)).WithMessage("Enter a real registration date");
        RuleFor(x => x.PhoneNumber).NotEmpty().Matches(UserFieldRules.PhonePattern).WithMessage(UserFieldRules.PhoneMessage);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
    }
}

public sealed class ShareholdersRequestValidator : AbstractValidator<ShareholdersRequest>
{
    public ShareholdersRequestValidator()
    {
        RuleFor(x => x.Shareholders)
            .Must(s => s is { Count: > 0 and <= OnboardingRules.MaxShareholders })
            .WithMessage($"Add between 1 and {OnboardingRules.MaxShareholders} shareholders")
            .Must(s => s is null || s.Count == 0 || s.Any(h => h.SharePercent is null)
                       || s.Sum(h => h.SharePercent!.Value) == 100m)
            .WithMessage("Shares must add up to exactly 100%");

        RuleForEach(x => x.Shareholders).ChildRules(h =>
        {
            h.RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required").Length(2, 100);
            h.RuleFor(x => x.SharePercent).NotNull().WithMessage("Share is required")
                .GreaterThan(0).WithMessage("Share must be more than 0%")
                .LessThanOrEqualTo(100).WithMessage("Share can't be more than 100%")
                .Must(p => p is null || decimal.Round(p.Value, 2) == p.Value).WithMessage("Use at most 2 decimal places");
            h.RuleFor(x => x.PhoneNumber).NotEmpty().Matches(UserFieldRules.PhonePattern).WithMessage(UserFieldRules.PhoneMessage);
            h.RuleFor(x => x.Email).NotEmpty().EmailAddress().WithMessage("Enter a valid email").MaximumLength(254);
        });

        RuleFor(x => x.RegistrationCertificate).Must(OnboardingRules.IsValidDocument)
            .WithMessage("Attach the company registration certificate (PDF, JPG or PNG, up to 5 MB)");
        RuleFor(x => x.PanVatCertificate).Must(OnboardingRules.IsValidDocument)
            .WithMessage("Attach the PAN/VAT certificate (PDF, JPG or PNG, up to 5 MB)");
    }
}

public sealed class ContactsRequestValidator : AbstractValidator<ContactsRequest>
{
    public ContactsRequestValidator()
    {
        RuleFor(x => x.Sales).NotNull().SetValidator(new ContactInputValidator()!);
        RuleFor(x => x.Operations).NotNull().SetValidator(new ContactInputValidator()!);
        RuleFor(x => x.Finance).NotNull().SetValidator(new ContactInputValidator()!);
    }

    private sealed class ContactInputValidator : AbstractValidator<ContactInput>
    {
        public ContactInputValidator()
        {
            RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required").Length(2, 100);
            RuleFor(x => x.PhoneNumber).NotEmpty().Matches(UserFieldRules.PhonePattern).WithMessage(UserFieldRules.PhoneMessage);
            RuleFor(x => x.Email).NotEmpty().EmailAddress().WithMessage("Enter a valid email").MaximumLength(254);
        }
    }
}

public sealed class OutletsRequestValidator : AbstractValidator<OutletsRequest>
{
    public OutletsRequestValidator()
    {
        RuleFor(x => x.Branches)
            .Must(b => b is { Count: > 0 and <= OnboardingRules.MaxBranches })
            .WithMessage($"Add between 1 and {OnboardingRules.MaxBranches} branches")
            .Must(b => b is null || DuplicateTid(b) is null)
            .WithMessage(x => $"Terminal {DuplicateTid(x.Branches!)} is entered more than once");

        RuleForEach(x => x.Branches).ChildRules(branch =>
        {
            branch.RuleFor(b => b.Name).NotEmpty().WithMessage("Branch name is required").Length(2, 100);
            branch.RuleFor(b => b.ContactNumber).NotEmpty().WithMessage("Contact number is required")
                .Matches(OnboardingRules.ContactNumberPattern).WithMessage("Enter a phone number, e.g. 9801234567 or 01-4412345");
            branch.RuleFor(b => b.Outlets)
                .Must(o => o is null || o.Count <= OnboardingRules.MaxOutletsPerBranch)
                .WithMessage($"A branch can have at most {OnboardingRules.MaxOutletsPerBranch} outlets");
            branch.RuleForEach(b => b.Outlets).ChildRules(outlet =>
            {
                outlet.RuleFor(o => o.Name).NotEmpty().WithMessage("Outlet name is required").Length(2, 100);
                outlet.RuleFor(o => o.ContactNumber).NotEmpty().WithMessage("Contact number is required")
                    .Matches(OnboardingRules.ContactNumberPattern).WithMessage("Enter a phone number, e.g. 9801234567 or 01-4412345");
                outlet.RuleFor(o => o.Terminals)
                    .Must(t => t is null || t.Count <= OnboardingRules.MaxTerminalsPerOutlet)
                    .WithMessage($"An outlet can have at most {OnboardingRules.MaxTerminalsPerOutlet} terminals")
                    .Must(t => t is null || t.All(id => System.Text.RegularExpressions.Regex.IsMatch(id ?? "", OnboardingRules.TidPattern)))
                    .WithMessage("Terminal IDs use capital letters, numbers or hyphens, up to 50 characters");
            });
        });
    }

    /// <summary>A TID entered twice anywhere in the request, or null.</summary>
    private static string? DuplicateTid(IReadOnlyList<BranchInput> branches) =>
        branches.SelectMany(b => b.Outlets ?? []).SelectMany(o => o.Terminals ?? [])
            .GroupBy(t => t).FirstOrDefault(g => g.Count() > 1)?.Key;
}

public sealed class BusinessRequestValidator : AbstractValidator<BusinessRequest>
{
    public BusinessRequestValidator()
    {
        RuleFor(x => x.BusinessType).Must(t => BusinessOptions.Types.Contains(t)).WithMessage("Select the type of business");
        RuleFor(x => x.BusinessNature).Must(n => BusinessOptions.Natures.Contains(n)).WithMessage("Select the nature of business");
    }
}

public sealed class SettlementRequestValidator : AbstractValidator<SettlementRequest>
{
    public SettlementRequestValidator()
    {
        RuleFor(x => x.Company).NotNull().WithMessage("The company account is required").SetValidator(new AccountInputValidator()!);
        RuleFor(x => x.OutletAccounts)
            .Must(a => a is null || a.All(x => x.OutletId is not null)).WithMessage("Select the outlet for each outlet account")
            .Must(a => a is null || a.Select(x => x.OutletId).Distinct().Count() == a.Count)
            .WithMessage("Each outlet can have only one account");
        RuleForEach(x => x.OutletAccounts).SetValidator(new AccountInputValidator());
    }

    private sealed class AccountInputValidator : AbstractValidator<AccountInput>
    {
        public AccountInputValidator()
        {
            RuleFor(x => x.BankName).NotEmpty().WithMessage("Bank name is required").Length(2, 100);
            RuleFor(x => x.AccountName).NotEmpty().WithMessage("Account name is required").Length(2, 100);
            RuleFor(x => x.AccountNumber).NotEmpty().WithMessage("Account number is required")
                .Matches("^[A-Za-z0-9]{5,30}$").WithMessage("Use 5–30 letters or numbers, without spaces");
            RuleFor(x => x.BankBranch).NotEmpty().WithMessage("Bank branch is required").Length(2, 100);
            RuleFor(x => x.Cheque).Must(OnboardingRules.IsValidDocument)
                .WithMessage("Attach a copy of a cheque (PDF, JPG or PNG, up to 5 MB)");
        }
    }
}
