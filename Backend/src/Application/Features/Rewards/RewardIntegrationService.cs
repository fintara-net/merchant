using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Rewards;

/// <summary>
/// Super admin: which engine client each bank signs as, the name of its secret, whether issuing
/// is on, and which rewards it may issue. Secrets themselves never pass through here.
/// </summary>
public sealed class RewardIntegrationService(
    IUserRepository users,
    ITenantRepository tenants,
    IRewardStore store,
    IRewardSecretStore secrets,
    IAuditLog audit)
{
    public async Task<RewardIntegrationResponse> GetAsync(Guid callerId, Guid bankId, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var bank = await BankAsync(bankId, cancellationToken);
        return await ResponseAsync(bank, cancellationToken);
    }

    /// <summary>
    /// Creates or changes a bank's integration. To rotate a secret without downtime: put the new
    /// secret in configuration under a new reference, then save the new reference here. To
    /// disable: save with IsActive false (and deactivate the client in the engine).
    /// </summary>
    public async Task<RewardIntegrationResponse> SaveAsync(
        Guid callerId, Guid bankId, SaveRewardIntegrationRequest request, CancellationToken cancellationToken)
    {
        await RequireSuperAdminAsync(callerId, cancellationToken);
        var bank = await BankAsync(bankId, cancellationToken);

        var clientId = request.EngineClientId.Trim();
        var reference = request.SecretReference.Trim();
        if (await store.IsClientIdUsedByAnotherBankAsync(clientId, bank.Id, cancellationToken))
        {
            throw new ConflictException(new Dictionary<string, string>
            {
                ["engineClientId"] = "Another bank already uses this engine client. Each bank needs its own."
            });
        }

        var integration = await store.GetIntegrationAsync(bank.Id, cancellationToken);
        if (integration is null)
        {
            integration = new RewardIntegration(bank.Id, clientId, reference);
            integration.SetActive(request.IsActive);
            await store.AddIntegrationAsync(integration, cancellationToken);
        }
        else
        {
            integration.SetCredentials(clientId, reference);
            integration.SetActive(request.IsActive);
        }

        // The list sent is the whole catalogue: rewards left out are switched off, not deleted,
        // so past issuances keep their product.
        var existing = (await store.GetProductsAsync(bank.Id, cancellationToken)).ToDictionary(p => p.Code, StringComparer.Ordinal);
        var sent = new HashSet<string>(StringComparer.Ordinal);
        foreach (var input in request.Products)
        {
            var code = input.Code.Trim();
            sent.Add(code);
            if (existing.TryGetValue(code, out var product))
            {
                product.Update(input.Name, input.RequiresMobileNumber, input.IsActive);
            }
            else
            {
                var added = new RewardProduct(bank.Id, code, input.Name, input.RequiresMobileNumber);
                if (!input.IsActive) added.Update(input.Name, input.RequiresMobileNumber, isActive: false);
                await store.AddProductAsync(added, cancellationToken);
            }
        }

        foreach (var product in existing.Values.Where(p => !sent.Contains(p.Code) && p.IsActive))
        {
            product.Update(product.Name, product.RequiresMobileNumber, isActive: false);
        }

        await store.SaveChangesAsync(cancellationToken);

        // The reference name isn't secret; the value behind it never reaches this code
        await audit.WriteAsync(callerId, "reward_integration.saved", "Tenant", bank.Id, new
        {
            engineClientId = integration.EngineClientId,
            secretReference = integration.SecretReference,
            isActive = integration.IsActive,
            products = request.Products.Select(p => new { p.Code, p.IsActive })
        }, cancellationToken);

        return await ResponseAsync(bank, cancellationToken);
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

        return new RewardIntegrationResponse(
            bank.Id,
            bank.Name,
            integration is not null,
            integration?.EngineClientId,
            integration?.SecretReference,
            integration is not null && !string.IsNullOrEmpty(secrets.GetSecret(integration.SecretReference)),
            integration?.IsActive ?? false,
            products);
    }
}
