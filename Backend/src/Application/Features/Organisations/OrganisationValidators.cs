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
        RuleFor(x => x.MerchantCode).NotEmpty().Matches("^[A-Z0-9]{3,15}$").WithMessage("Use 3–15 letters or numbers");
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

public sealed class CreateMerchantRequestValidator : AbstractValidator<CreateMerchantRequest>
{
    public CreateMerchantRequestValidator()
    {
        Include(new MerchantFieldsValidator());
        RuleFor(x => x.Login).NotNull();
        RuleFor(x => x.Login.Username).NotEmpty().Length(3, 50).Matches(UserFieldRules.UsernamePattern)
            .WithMessage(UserFieldRules.UsernameMessage).When(x => x.Login is not null).OverridePropertyName("login.username");
        RuleFor(x => x.Login.FirstName).NotEmpty().MaximumLength(50).When(x => x.Login is not null).OverridePropertyName("login.firstName");
        RuleFor(x => x.Login.LastName).NotEmpty().MaximumLength(50).When(x => x.Login is not null).OverridePropertyName("login.lastName");
    }
}

public static class StatusValues
{
    public const string Active = "active";
    public const string Inactive = "inactive";

    public static bool IsValid(string? status) => status is Active or Inactive;
}
