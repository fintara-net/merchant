using FluentValidation;
using PermissionApp.Application.Features.Users;

namespace PermissionApp.Application.Features.Organisations;

// Same rules as the dashboard's forms (Frontend/src/features/*/schemas.ts).

public sealed class IssuingBankRequestValidator : AbstractValidator<IssuingBankRequest>
{
    public IssuingBankRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().Length(2, 100);
        RuleFor(x => x.SwiftCode).NotEmpty()
            .Matches("^[A-Z]{6}[A-Z0-9]{2}([A-Z0-9]{3})?$").WithMessage("Enter a valid 8 or 11 character SWIFT code");
        RuleFor(x => x.Status).Must(StatusValues.IsValid).WithMessage("Status must be active or inactive");
    }
}

public sealed class MerchantFieldsValidator : AbstractValidator<IMerchantFields>
{
    public MerchantFieldsValidator()
    {
        RuleFor(x => x.Name).NotEmpty().Length(2, 100);
        // The code is the merchantId that transactions carry, so it fits a real MID such as MER-0001
        RuleFor(x => x.MerchantCode).NotEmpty().Matches(MerchantCodeRule.Pattern).WithMessage(MerchantCodeRule.Message);
        RuleFor(x => x.PanNumber).NotEmpty().Matches(@"^\d{9}$").WithMessage("PAN number must be 9 digits");
        RuleFor(x => x.PhoneNumber).NotEmpty().Matches(UserFieldRules.PhonePattern).WithMessage(UserFieldRules.PhoneMessage);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.Status).Must(StatusValues.IsValid).WithMessage("Status must be active or inactive");
    }
}

public sealed class MerchantRequestValidator : AbstractValidator<MerchantRequest>
{
    public MerchantRequestValidator() => Include(new MerchantFieldsValidator());
}

/// <summary>3–20 capital letters, numbers or hyphens, starting and ending with a letter or number.</summary>
public static class MerchantCodeRule
{
    public const string Pattern = "^[A-Z0-9][A-Z0-9-]{1,18}[A-Z0-9]$";
    public const string Message = "Use 3–20 capital letters, numbers or hyphens";
}

public static class StatusValues
{
    public const string Active = "active";
    public const string Inactive = "inactive";

    public static bool IsValid(string? status) => status is Active or Inactive;
}
