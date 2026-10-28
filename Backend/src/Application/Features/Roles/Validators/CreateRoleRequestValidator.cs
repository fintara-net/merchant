using FluentValidation;

namespace PermissionApp.Application.Features.Roles;

public sealed class CreateRoleRequestValidator : AbstractValidator<CreateRoleRequestDto>
{
    public CreateRoleRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Code)
            .NotEmpty().MaximumLength(50)
            .Matches("^[a-z0-9]+(-[a-z0-9]+)*$")
            .WithMessage("Code must be lowercase kebab-case (e.g. 'tenant-admin').");
        RuleFor(x => x.Description).MaximumLength(1000);
    }
}
