using FluentValidation;

namespace PermissionApp.Application.Features.Permissions;

public sealed class CreatePermissionRequestValidator : AbstractValidator<CreatePermissionRequestDto>
{
    public CreatePermissionRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Module).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Description).MaximumLength(1000);
    }
}
