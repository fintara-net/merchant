using FluentValidation;

namespace PermissionApp.Application.Features.Lending;

public sealed class LoanConfirmationValidator : AbstractValidator<LoanConfirmationRequest>
{
    public LoanConfirmationValidator()
    {
        RuleFor(x => x.Code).NotEmpty().WithMessage("Enter the 6-digit code.")
            .Matches(@"^\d{6}$").WithMessage("Enter the 6-digit code.");
    }
}
