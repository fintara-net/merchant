using FluentValidation;

namespace PermissionApp.Application.Features.Tenants;

public sealed class CreateTenantRequestValidator : AbstractValidator<CreateTenantRequestDto>
{
    public CreateTenantRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(200);

        RuleFor(x => x.Code)
            .NotEmpty()
            .MaximumLength(20);

        RuleFor(x => x.Description)
            .MaximumLength(1000);
    }
}
