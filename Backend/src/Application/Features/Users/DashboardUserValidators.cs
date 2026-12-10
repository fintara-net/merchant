using FluentValidation;
using PermissionApp.Application.Features.Organisations;

namespace PermissionApp.Application.Features.Users;

public sealed class UserDetailFieldsValidator : AbstractValidator<IUserDetailFields>
{
    public UserDetailFieldsValidator()
    {
        RuleFor(x => x.Username).NotEmpty().Length(3, 50)
            .Matches(UserFieldRules.UsernamePattern).WithMessage(UserFieldRules.UsernameMessage);
        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(50);
        RuleFor(x => x.MiddleName).MaximumLength(50);
        RuleFor(x => x.LastName).NotEmpty().MaximumLength(50);
        RuleFor(x => x.PhoneNumber).NotEmpty()
            .Matches(UserFieldRules.PhonePattern).WithMessage(UserFieldRules.PhoneMessage);
        RuleFor(x => x.Email).NotEmpty().MaximumLength(254)
            .Must(UserFieldRules.IsEmailAddress).WithMessage(UserFieldRules.EmailMessage);
        RuleFor(x => x.Status).Must(StatusValues.IsValid).WithMessage("Status must be active or inactive");
    }
}

public sealed class CreateDashboardUserRequestValidator : AbstractValidator<CreateDashboardUserRequest>
{
    public CreateDashboardUserRequestValidator()
    {
        Include(new UserDetailFieldsValidator());
        RuleFor(x => x.UserType).Must(type => type is UserTypeNames.Bank or UserTypeNames.Merchant)
            .WithMessage("Only bank and merchant users can be created here.");
        RuleFor(x => x.BankId).NotEmpty().When(x => x.UserType == UserTypeNames.Bank)
            .WithMessage("Select the user's bank");
        RuleFor(x => x.RoleCode).NotEmpty().When(x => x.UserType == UserTypeNames.Merchant)
            .WithMessage("Select the user's role");
    }
}

public sealed class UpdateDashboardUserRequestValidator : AbstractValidator<UpdateDashboardUserRequest>
{
    public UpdateDashboardUserRequestValidator() => Include(new UserDetailFieldsValidator());
}
