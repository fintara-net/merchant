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

            await ApplyProductsAsync(bank.Id, request.Products, cancellationToken);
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
    private async Task ApplyProductsAsync(Guid bankId, IReadOnlyList<RewardProductInput> products, CancellationToken cancellationToken)
    {
        var existing = (await store.GetProductsAsync(bankId, cancellationToken)).ToDictionary(p => p.Code, StringComparer.Ordinal);
        var sent = new HashSet<string>(StringComparer.Ordinal);
        foreach (var input in products)
        {
            var code = input.Code.Trim();
            sent.Add(code);
            if (existing.TryGetValue(code, out var product))
            {
                product.Update(input.Name, input.RequiresMobileNumber, input.IsActive);
            }
            else
            {
                var added = new RewardProduct(bankId, code, input.Name, input.RequiresMobileNumber);
                if (!input.IsActive) added.Update(input.Name, input.RequiresMobileNumber, isActive: false);
                await store.AddProductAsync(added, cancellationToken);
            }
        }

        foreach (var product in existing.Values.Where(p => !sent.Contains(p.Code) && p.IsActive))
        {
            product.Update(product.Name, product.RequiresMobileNumber, isActive: false);
        }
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
