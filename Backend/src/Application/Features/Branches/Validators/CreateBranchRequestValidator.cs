using FluentValidation;

namespace PermissionApp.Application.Features.Branches;

public sealed class CreateBranchRequestValidator : AbstractValidator<CreateBranchRequestDto>
{
    public CreateBranchRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20);
    }
}
