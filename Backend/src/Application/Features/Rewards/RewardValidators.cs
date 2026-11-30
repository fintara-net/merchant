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
    public const int MinSecretLength = 16;
    public const int MaxSecretLength = 256;

    public static bool LooksLikeEngineSecret(string? value) =>
        value is { Length: 64 } && value.All(char.IsAsciiHexDigit);

    public SaveRewardIntegrationRequestValidator()
    {
        RuleFor(x => x.EngineClientId).NotEmpty().WithMessage("Enter the engine client id.")
            .MaximumLength(RewardIntegration.MaxClientIdLength).WithMessage("Use 64 characters or fewer.")
            // The engine's secrets are 64 hex characters. A value like that here is almost
            // certainly the secret pasted into the wrong field, and would be stored and audited.
            .Must(id => !LooksLikeEngineSecret(id))
            .WithMessage("This looks like the engine secret, not the client ID. Enter the client's ID and put the secret in the secret field.");

        // Write-only: empty keeps the saved secret. Messages never repeat the value.
        When(x => !string.IsNullOrEmpty(x.Secret), () =>
        {
            RuleFor(x => x.Secret!)
                .Must(s => s.Length is >= MinSecretLength and <= MaxSecretLength && s.All(c => c is > ' ' and <= '~'))
                .WithMessage($"Paste the secret exactly as the engine showed it: {MinSecretLength}–{MaxSecretLength} characters, no spaces.")
                .Must((request, secret) => !string.Equals(secret.Trim(), request.EngineClientId?.Trim(), StringComparison.Ordinal))
                .WithMessage("The secret can't be the same as the client ID.");
        });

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
