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
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.Status).Must(StatusValues.IsValid).WithMessage("Status must be active or inactive");
    }
}

public sealed class CreateDashboardUserRequestValidator : AbstractValidator<CreateDashboardUserRequest>
{
    public CreateDashboardUserRequestValidator()
    {
        Include(new UserDetailFieldsValidator());
        RuleFor(x => x.UserType).Equal(UserTypeNames.Bank)
            .WithMessage("Only bank users can be created here. Merchant logins are created with their merchant.");
        RuleFor(x => x.BankId).NotEmpty().WithMessage("Select the user's bank");
    }
}

public sealed class UpdateDashboardUserRequestValidator : AbstractValidator<UpdateDashboardUserRequest>
{
    public UpdateDashboardUserRequestValidator() => Include(new UserDetailFieldsValidator());
}
