using Microsoft.Extensions.Logging;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Rewards;

/// <summary>
/// Super admin: which engine client each bank signs as, its engine secret, whether issuing is on,
/// and which rewards it may issue. The secret is accepted here once per save, handed straight to
/// the server-side <see cref="IRewardSecretStore"/>, and never returned, logged or audited.
/// </summary>
public sealed class RewardIntegrationService(
    IUserRepository users,
    ITenantRepository tenants,
    IRewardStore store,
    IRewardSecretStore secrets,
    IRewardEngineClient engine,
    IAuditLog audit,
    TimeProvider clock,
    ILogger<RewardIntegrationService> logger)
{
    public async Task<RewardIntegrationResponse> GetAsync(Guid callerId, Guid bankId, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var bank = await BankAsync(bankId, cancellationToken);
        return await ResponseAsync(bank, cancellationToken);
    }

    /// <summary>
    /// Creates or changes a bank's integration. A secret is needed the first time; after that it
    /// is kept unless a new one is sent. Replacing it is safe to fail at any step:
    /// <list type="number">
    /// <item>the new secret is saved under a new reference (the current one is not touched);</item>
    /// <item>the integration is switched to the new reference in one database save;</item>
    /// <item>only then is the old secret removed.</item>
    /// </list>
    /// If step 2 fails the new secret is removed again and the bank keeps working with the old one.
    /// To disable: save with IsActive false (and deactivate the client in the engine).
    /// </summary>
    public async Task<RewardIntegrationResponse> SaveAsync(
        Guid callerId, Guid bankId, SaveRewardIntegrationRequest request, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var bank = await BankAsync(bankId, cancellationToken);

        var clientId = request.EngineClientId.Trim();
        if (await store.IsClientIdUsedByAnotherBankAsync(clientId, bank.Id, cancellationToken))
        {
            throw new ConflictException(new Dictionary<string, string>
            {
                ["engineClientId"] = "Another bank already uses this engine client. Each bank needs its own."
            });
        }

        var integration = await store.GetIntegrationAsync(bank.Id, cancellationToken);
        if (integration is null && !request.ReplacesSecret)
        {
            throw new FieldErrorsException("secret", "Enter the engine secret for this bank's client.");
        }

        // With issuing on, every available reward is checked with the engine first, signed with
        // the client id and secret being saved. Nothing is stored if the engine refuses them.
        // Whether a reward needs a mobile number comes from the engine, not from the form.
        var checkedProducts = request.IsActive
            ? await CheckWithEngineAsync(bank.Id, clientId, integration, request, cancellationToken)
            : new Dictionary<string, EngineProductInfo>(StringComparer.Ordinal);

        // Step 1: the new secret goes into the store first, under a reference nobody uses yet.
        // Nothing in the database has changed at this point.
        string? newReference = null;
        if (request.ReplacesSecret)
        {
            newReference = await secrets.SaveAsync(bank.Id, request.Secret!, cancellationToken);
        }

        var oldReference = integration?.SecretReference;
        var now = clock.GetUtcNow().UtcDateTime;
        try
        {
            // Step 2: the integration and catalogue change in one save
            if (integration is null)
            {
                integration = new RewardIntegration(bank.Id, clientId, newReference!);
                integration.UseSecret(newReference!, now);
                integration.SetActive(request.IsActive);
                await store.AddIntegrationAsync(integration, cancellationToken);
            }
            else
            {
                integration.SetEngineClientId(clientId);
                if (newReference is not null)
                {
                    integration.UseSecret(newReference, now);
                }
                integration.SetActive(request.IsActive);
            }

            await ApplyProductsAsync(bank.Id, request.Products, checkedProducts, cancellationToken);
            await store.SaveChangesAsync(newReference is null ? cancellationToken : CancellationToken.None);
        }
        catch when (newReference is not null)
        {
            // The switch-over failed: the integration still points at the old secret, so remove
            // the new one rather than leave an unused copy behind
            await DeleteQuietlyAsync(bank.Id, newReference, "unused new");
            throw;
        }

        // Step 3: the old secret is no longer referenced
        if (newReference is not null && oldReference is not null && oldReference != newReference)
        {
            await DeleteQuietlyAsync(bank.Id, oldReference, "replaced");
        }

        // The reference is an opaque name; the secret itself is never written anywhere here
        await audit.WriteAsync(callerId, "reward_integration.saved", "Tenant", bank.Id, new
        {
            engineClientId = integration.EngineClientId,
            secretReference = integration.SecretReference,
            secretReplaced = newReference is not null,
            isActive = integration.IsActive,
            products = request.Products.Select(p => new { p.Code, p.IsActive })
        }, CancellationToken.None);

        if (newReference is not null)
        {
            await audit.WriteAsync(callerId, oldReference is null ? "reward_integration.secret_set" : "reward_integration.secret_replaced",
                "Tenant", bank.Id, new
                {
                    engineClientId = integration.EngineClientId,
                    secretReference = newReference,
                    previousSecretReference = oldReference
                }, CancellationToken.None);
            logger.LogInformation("Engine secret for bank {BankId} saved as {SecretReference} (previous {PreviousSecretReference})",
                bank.Id, newReference, oldReference);
        }

        return await ResponseAsync(bank, CancellationToken.None);
    }

    /// <summary>
    /// The list sent is the whole catalogue: rewards left out are switched off, not deleted, so
    /// past issuances keep their product.
    /// </summary>
    private async Task ApplyProductsAsync(
        Guid bankId, IReadOnlyList<RewardProductInput> products, IReadOnlyDictionary<string, EngineProductInfo> checkedProducts,
        CancellationToken cancellationToken)
    {
        var existing = (await store.GetProductsAsync(bankId, cancellationToken)).ToDictionary(p => p.Code, StringComparer.Ordinal);
        var sent = new HashSet<string>(StringComparer.Ordinal);
        foreach (var input in products)
        {
            var code = input.Code.Trim();
            sent.Add(code);
            existing.TryGetValue(code, out var product);
            // The engine's answer when it was checked; otherwise what was known before
            var needsMobile = checkedProducts.TryGetValue(code, out var info)
                ? info.NeedsMobileNumber
                : product?.RequiresMobileNumber ?? input.RequiresMobileNumber;
            if (product is not null)
            {
                product.Update(input.Name, needsMobile, input.IsActive);
            }
            else
            {
                var added = new RewardProduct(bankId, code, input.Name, needsMobile);
                if (!input.IsActive) added.Update(input.Name, needsMobile, isActive: false);
                await store.AddProductAsync(added, cancellationToken);
            }
        }

        foreach (var product in existing.Values.Where(p => !sent.Contains(p.Code) && p.IsActive))
        {
            product.Update(product.Name, product.RequiresMobileNumber, isActive: false);
        }
    }

    /// <summary>
    /// Asks the engine about each reward marked available, as this bank's client. Refuses the
    /// save (nothing stored) when the engine rejects the credentials, doesn't know a code for this
    /// client (including another bank's code), has the product switched off, or can't be reached.
    /// </summary>
    private async Task<Dictionary<string, EngineProductInfo>> CheckWithEngineAsync(
        Guid bankId, string clientId, RewardIntegration? integration, SaveRewardIntegrationRequest request,
        CancellationToken cancellationToken)
    {
        var secret = request.ReplacesSecret
            ? request.Secret!
            : await secrets.GetAsync(bankId, integration!.SecretReference, cancellationToken);
        if (string.IsNullOrEmpty(secret))
        {
            throw new FieldErrorsException("secret",
                "No usable secret is saved for this bank. Paste the engine secret, or turn Issuing off to save without it.");
        }

        var credentials = new EngineCredentials(clientId, secret);
        var results = new Dictionary<string, EngineProductInfo>(StringComparer.Ordinal);
        var errors = new Dictionary<string, string>();
        for (var i = 0; i < request.Products.Count; i++)
        {
            var input = request.Products[i];
            var code = input.Code.Trim();
            if (!input.IsActive || results.ContainsKey(code))
            {
                continue;
            }

            EngineProductInfo info;
            try
            {
                info = await engine.ResolveAsync(credentials, code, cancellationToken);
            }
            catch (RewardEngineRejectedException e) when (e.StatusCode == 401)
            {
                var message = "The redemption engine didn't accept this client ID and secret. Check both. Nothing was saved.";
                throw new FieldErrorsException(request.ReplacesSecret
                    ? new Dictionary<string, string> { ["engineClientId"] = message, ["secret"] = message }
                    : new Dictionary<string, string> { ["engineClientId"] = message });
            }
            catch (Exception e) when (e is RewardEngineRejectedException or RewardEngineNoAnswerException or RewardsUnavailableException)
            {
                logger.LogWarning(e, "Checking reward {ProductCode} for bank {BankId} with the engine failed", code, bankId);
                throw new RewardsUnavailableException(
                    "Couldn't check the rewards with the redemption engine, so nothing was saved. Try again, or turn Issuing off to save without checking.");
            }

            var field = $"products.{i}.code";
            if (info.Kind == EngineProductInfo.Kinds.None)
            {
                errors[field] = "The redemption engine has no reward with this code for this bank's client.";
            }
            else if (info.Kind == EngineProductInfo.Kinds.Product && !info.IsActive)
            {
                errors[field] = "This reward is switched off in the redemption engine. Turn it on there, or mark it unavailable here.";
            }
            else if (info.Kind is not (EngineProductInfo.Kinds.Product or EngineProductInfo.Kinds.Pool))
            {
                errors[field] = "The redemption engine returned an unknown kind of reward for this code.";
            }

            results[code] = info;
        }

        if (errors.Count > 0)
        {
            throw new FieldErrorsException(errors);
        }

        return results;
    }

    /// <summary>A secret that is no longer referenced is removed; failing to remove it is logged, not fatal.</summary>
    private async Task DeleteQuietlyAsync(Guid bankId, string reference, string why)
    {
        try
        {
            await secrets.DeleteAsync(bankId, reference, CancellationToken.None);
        }
        catch (Exception e)
        {
            // The exception comes from the store and never carries the secret
            logger.LogWarning(e, "Couldn't remove the {Why} engine secret {SecretReference} of bank {BankId}; it is no longer used",
                why, reference, bankId);
        }
    }

    private async Task RequireSuperAdminAsync(Guid callerId, CancellationToken cancellationToken)
    {
        var caller = await users.GetByIdAsync(callerId, cancellationToken);
        if (caller is null || caller.Type != UserType.SuperAdmin)
        {
            throw new ForbiddenAccessException("Only Fintara administrators can set up reward integrations.");
        }
    }

    private async Task<Tenant> BankAsync(Guid bankId, CancellationToken cancellationToken)
    {
        var bank = await tenants.GetByIdAsync(bankId, cancellationToken);
        return bank is { Type: TenantType.Bank } ? bank : throw new NotFoundException("Issuing bank not found.");
    }

    private async Task<RewardIntegrationResponse> ResponseAsync(Tenant bank, CancellationToken cancellationToken)
    {
        var integration = await store.GetIntegrationAsync(bank.Id, cancellationToken);
        var products = (await store.GetProductsAsync(bank.Id, cancellationToken))
            .OrderBy(p => p.Name)
            .Select(p => new RewardProductAdminResponse(p.Code, p.Name, p.RequiresMobileNumber, p.IsActive))
            .ToList();

        var available = integration is not null
            && !string.IsNullOrEmpty(await secrets.GetAsync(bank.Id, integration.SecretReference, cancellationToken));

        return new RewardIntegrationResponse(
            bank.Id,
            bank.Name,
            integration is not null,
            integration?.EngineClientId,
            integration?.SecretReference,
            available,
            integration is null ? null : secrets.SourceOf(integration.SecretReference) switch
            {
                RewardSecretSource.Stored => "stored",
                _ => "configuration"
            },
            integration?.SecretUpdatedAt,
            secrets.CanSave,
            integration?.IsActive ?? false,
            products);
    }
}
