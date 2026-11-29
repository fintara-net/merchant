using FluentValidation;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Rewards;

public sealed class IssueRewardRequestValidator : AbstractValidator<IssueRewardRequest>
{
    public IssueRewardRequestValidator()
    {
        RuleFor(x => x.IdempotencyKey).NotEmpty().WithMessage("Reload the page and try again.");

        RuleFor(x => x.ProductCode).NotEmpty().WithMessage("Choose a reward.")
            .MaximumLength(RewardProduct.MaxCodeLength);

        // The same rule as Digital Lending: Khalti top-ups go to Nepal mobile numbers
        RuleFor(x => x.MobileNumber!)
            .Matches(@"^9[78]\d{8}$").WithMessage("Enter a 10-digit number starting with 98 or 97.")
            .When(x => !string.IsNullOrWhiteSpace(x.MobileNumber));

        RuleFor(x => x.CustomerReference!)
            .MaximumLength(RewardIssuance.MaxCustomerReferenceLength)
            .Matches(@"^[A-Za-z0-9 ._/\-]*$").WithMessage("Use letters, digits, spaces and . _ / - only.")
            .When(x => !string.IsNullOrWhiteSpace(x.CustomerReference));
    }
}

public sealed class SaveRewardIntegrationRequestValidator : AbstractValidator<SaveRewardIntegrationRequest>
{
    public SaveRewardIntegrationRequestValidator()
    {
        RuleFor(x => x.EngineClientId).NotEmpty().WithMessage("Enter the engine client id.")
            .MaximumLength(RewardIntegration.MaxClientIdLength);

        RuleFor(x => x.SecretReference).NotEmpty().WithMessage("Enter the secret reference.")
            .Must(RewardIntegration.IsValidSecretReference)
            .WithMessage("Use up to 64 letters, digits, '-' and '_'. This is the secret's name, not the secret.");

        RuleFor(x => x.Products).NotNull();

        RuleForEach(x => x.Products).ChildRules(product =>
        {
            product.RuleFor(p => p.Code).NotEmpty().WithMessage("Enter the engine product code.")
                .MaximumLength(RewardProduct.MaxCodeLength);
            product.RuleFor(p => p.Name).NotEmpty().WithMessage("Enter the reward's name.")
                .MaximumLength(RewardProduct.MaxNameLength);
        });

        RuleFor(x => x.Products)
            .Must(products => products.Select(p => p?.Code?.Trim()).Distinct(StringComparer.Ordinal).Count() == products.Count)
            .WithMessage("Each product code can only be listed once.")
            .When(x => x.Products is not null);
    }
}
