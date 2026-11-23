using FluentValidation;

namespace PermissionApp.Application.Features.Lending;

// Same rules as the dashboard's form (Frontend/src/features/loans/validation.ts).
public sealed class LoanRequestValidator : AbstractValidator<LoanRequest>
{
    public LoanRequestValidator()
    {
        RuleFor(x => x.RequestKey).NotEmpty();
        RuleFor(x => x.BankId).NotEmpty().WithMessage("Choose a bank.").MaximumLength(50);
        RuleFor(x => x.AccountNumber).NotEmpty().WithMessage("Enter the account number.")
            .Matches(@"^\d{8,20}$").WithMessage("Use 8 to 20 digits, numbers only.");
        RuleFor(x => x.AccountName).NotEmpty().WithMessage("Enter the name exactly as on the bank account.")
            .MaximumLength(100)
            .Must(n => n.Count(char.IsAsciiLetter) >= 3).WithMessage("Enter the name exactly as on the bank account.");
        RuleFor(x => x.Mobile).NotEmpty().WithMessage("Enter the mobile number.")
            .Matches(@"^9[78]\d{8}$").WithMessage("Enter a 10-digit number starting with 98 or 97.");
        RuleFor(x => x.ProductName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Tenure).InclusiveBetween(1, 60);
        RuleFor(x => x.Mrp).GreaterThan(0).PrecisionScale(12, 2, true);
        RuleFor(x => x.DownPayment).GreaterThan(0).PrecisionScale(12, 2, true);
        RuleFor(x => x.LoanAmount).GreaterThan(0).PrecisionScale(12, 2, true);
        RuleFor(x => x.LoanAmount)
            .Must((r, loan) => r.DownPayment + loan == r.Mrp)
            .WithMessage("The down payment and loan amount must add up to the MRP.");
    }
}
