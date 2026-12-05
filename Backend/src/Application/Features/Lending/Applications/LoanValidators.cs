using FluentValidation;

namespace PermissionApp.Application.Features.Lending.Applications;

// Same rules and messages as the new application form (Frontend/src/features/loans/validation.ts).

public sealed class NewLoanApplicationValidator : AbstractValidator<NewLoanApplicationRequest>
{
    public NewLoanApplicationValidator()
    {
        RuleFor(x => x.ProductId).NotNull().WithMessage("Choose a product.");
        RuleFor(x => x.Tenure).Must(t => LoanRules.Tenures.Contains(t)).WithMessage("Choose a payment plan.");
        RuleFor(x => x.BankId).NotEmpty().WithMessage("Choose a bank.");
        RuleFor(x => x.AccountNumber)
            .NotEmpty().WithMessage("Enter the account number.")
            .Matches(@"^\d{8,20}$").WithMessage("Use 8 to 20 digits, numbers only.");
        RuleFor(x => x.AccountName)
            .Must(n => n is not null && n.Count(char.IsAsciiLetter) >= 3).WithMessage("Enter the name exactly as on the bank account.")
            .MaximumLength(100).WithMessage("The name is too long.");
        RuleFor(x => x.Mobile)
            .NotEmpty().WithMessage("Enter the mobile number.")
            .Matches(@"^9[78]\d{8}$").WithMessage("Enter a 10-digit number starting with 98 or 97.");
        RuleFor(x => x.DiscountPaisa).GreaterThanOrEqualTo(0).When(x => x.DiscountPaisa is not null)
            .WithMessage("Enter a discount less than the MRP.");
    }
}

public sealed class VerifyOtpValidator : AbstractValidator<VerifyOtpRequest>
{
    public VerifyOtpValidator()
    {
        RuleFor(x => x.Code).Matches(@"^\d{6}$").WithMessage("Enter the 6-digit code.");
    }
}
