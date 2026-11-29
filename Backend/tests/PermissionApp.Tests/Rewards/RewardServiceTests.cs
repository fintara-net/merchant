using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Rewards;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Rewards;

/// <summary>
/// Tenant isolation, credential selection and at-most-once issuing. Two banks share one
/// dashboard; each must only ever use its own engine credentials and see its own records.
/// </summary>
public sealed class RewardServiceTests
{
    private readonly World _w = new();

    [Fact]
    public async Task A_bank_user_issues_with_their_own_banks_credentials()
    {
        var result = await _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), "corr-1", default);

        Assert.Equal("succeeded", result.Status);
        var call = Assert.Single(_w.Engine.Calls);
        Assert.Equal("bank-a-client", call.Credentials.ClientId);
        Assert.Equal("secret-a", call.Credentials.Secret);
        Assert.Equal("TOPUP-A", call.Request.ProductCode);
        Assert.Equal(RewardService.DeliveryChannel, call.Request.DeliveryChannel);
        // The engine's customer_ref is our issuance id, for reconciliation
        Assert.Equal(result.Id.ToString(), call.Request.CustomerRef);
    }

    [Fact]
    public async Task The_mobile_number_is_kept_only_masked()
    {
        var result = await _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default);

        Assert.Equal("******4567", result.MobileNumber);
        Assert.Equal("******4567", _w.Store.Issuances.Single().RecipientMasked);
    }

    [Fact]
    public async Task A_bank_user_cannot_issue_another_banks_reward()
    {
        // TOPUP-B is in bank B's catalogue only. Nothing in the request can point at bank B.
        var error = await Assert.ThrowsAsync<FieldErrorsException>(
            () => _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-B", "9801234567"), null, default));

        Assert.True(error.FieldErrors.ContainsKey("productCode"));
        Assert.Empty(_w.Engine.Calls);
    }

    [Fact]
    public async Task Merchant_users_and_the_super_admin_cannot_issue()
    {
        await Assert.ThrowsAsync<ForbiddenAccessException>(
            () => _w.Rewards.IssueAsync(_w.MerchantUser.Id, Issue("TOPUP-A", "9801234567"), null, default));
        await Assert.ThrowsAsync<ForbiddenAccessException>(
            () => _w.Rewards.IssueAsync(_w.SuperAdmin.Id, Issue("TOPUP-A", "9801234567"), null, default));
        Assert.Empty(_w.Engine.Calls);
    }

    [Fact]
    public async Task A_deactivated_user_cannot_issue()
    {
        _w.BankAUser.SetActive(false);

        await Assert.ThrowsAsync<ForbiddenAccessException>(
            () => _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default));
        Assert.Empty(_w.Engine.Calls);
    }

    [Fact]
    public async Task A_disabled_integration_stops_issuing_before_anything_is_sent()
    {
        _w.IntegrationA.SetActive(false);

        await Assert.ThrowsAsync<RewardsUnavailableException>(
            () => _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default));
        Assert.Empty(_w.Engine.Calls);
        Assert.Empty(_w.Store.Issuances);
    }

    [Fact]
    public async Task A_missing_secret_stops_issuing_and_never_falls_back_to_another_bank()
    {
        _w.Secrets.Values.Remove("bank-a-2026");

        await Assert.ThrowsAsync<RewardsUnavailableException>(
            () => _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default));
        Assert.Empty(_w.Engine.Calls);
    }

    [Fact]
    public async Task Rotating_to_a_new_secret_reference_uses_the_new_secret()
    {
        _w.Secrets.Values["bank-a-2027"] = "secret-a-new";
        _w.IntegrationA.SetCredentials("bank-a-client", "bank-a-2027");

        await _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default);

        Assert.Equal("secret-a-new", Assert.Single(_w.Engine.Calls).Credentials.Secret);
    }

    [Fact]
    public async Task The_same_attempt_sent_twice_is_issued_once()
    {
        var request = Issue("TOPUP-A", "9801234567");

        var first = await _w.Rewards.IssueAsync(_w.BankAUser.Id, request, null, default);
        var second = await _w.Rewards.IssueAsync(_w.BankAUser.Id, request, null, default);

        Assert.Single(_w.Engine.Calls);
        Assert.Equal(first.Id, second.Id);
        Assert.Single(_w.Store.Issuances);
    }

    [Fact]
    public async Task A_key_reused_for_a_different_reward_is_refused()
    {
        var key = Guid.NewGuid();
        await _w.Rewards.IssueAsync(_w.BankAUser.Id, new IssueRewardRequest(key, "TOPUP-A", "9801234567", null), null, default);

        await Assert.ThrowsAsync<ConflictException>(() =>
            _w.Rewards.IssueAsync(_w.BankAUser.Id, new IssueRewardRequest(key, "VOUCHER-A", null, null), null, default));
        Assert.Single(_w.Engine.Calls);
    }

    [Fact]
    public async Task A_lost_answer_is_saved_as_unknown_and_not_retried()
    {
        _w.Engine.Next = () => throw new RewardEngineNoAnswerException("timeout");

        var result = await _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default);

        Assert.Equal("unknown", result.Status);
        Assert.Single(_w.Engine.Calls);
        Assert.Contains("don't issue it again", result.FailureReason);
    }

    [Fact]
    public async Task A_failed_redemption_answered_with_201_is_recorded_as_failed()
    {
        _w.Engine.Next = () => new EngineRedeemResult(false, "STAT0002", "r-9", null, null, null, null, "product pool exhausted", null);

        var result = await _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("VOUCHER-A", null), null, default);

        Assert.Equal("failed", result.Status);
        Assert.Equal("product pool exhausted", result.FailureReason);
        Assert.Equal("r-9", result.EngineRequestId);
    }

    [Fact]
    public async Task A_refused_signature_is_a_failure_and_says_nothing_was_issued()
    {
        _w.Engine.Next = () => throw new RewardEngineRejectedException(401, "INVALID_SIGNATURE", "invalid signature");

        var result = await _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default);

        Assert.Equal("failed", result.Status);
        Assert.Contains("Nothing was issued", result.FailureReason);
    }

    [Fact]
    public async Task A_payout_reward_needs_a_mobile_number()
    {
        var error = await Assert.ThrowsAsync<FieldErrorsException>(
            () => _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", null), null, default));

        Assert.True(error.FieldErrors.ContainsKey("mobileNumber"));
    }

    [Fact]
    public async Task Every_issuance_is_audited_with_user_bank_and_correlation_but_no_secret()
    {
        await _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), "corr-42", default);

        var entry = Assert.Single(_w.Audit.Entries);
        Assert.Equal(_w.BankAUser.Id, entry.Actor);
        Assert.Equal("reward.issued", entry.Action);
        var details = System.Text.Json.JsonSerializer.Serialize(entry.Details);
        Assert.Contains(_w.BankA.Id.ToString(), details);
        Assert.Contains("corr-42", details);
        Assert.DoesNotContain("secret-a", details);
        Assert.DoesNotContain("9801234567", details);
    }

    // ── History isolation ──────────────────────────────────────────────

    [Fact]
    public async Task A_bank_user_only_ever_sees_their_own_banks_history()
    {
        await _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default);
        var issuedByB = await _w.Rewards.IssueAsync(_w.BankBUser.Id, Issue("TOPUP-B", "9807654321"), null, default);

        // Asking for bank B's records by id in the filter changes nothing
        var page = await _w.Rewards.SearchAsync(_w.BankAUser.Id, new RewardIssuanceQuery(null, _w.BankB.Id, null), default);

        Assert.All(page.Items, i => Assert.Equal(_w.BankA.Id, i.BankId));
        Assert.Equal(1, page.Total);
        await Assert.ThrowsAsync<NotFoundException>(() => _w.Rewards.GetAsync(_w.BankAUser.Id, issuedByB.Id, default));
    }

    [Fact]
    public async Task The_super_admin_sees_every_bank_or_one_bank()
    {
        await _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default);
        await _w.Rewards.IssueAsync(_w.BankBUser.Id, Issue("TOPUP-B", "9807654321"), null, default);

        var all = await _w.Rewards.SearchAsync(_w.SuperAdmin.Id, new RewardIssuanceQuery(null, null, null), default);
        var onlyB = await _w.Rewards.SearchAsync(_w.SuperAdmin.Id, new RewardIssuanceQuery(null, _w.BankB.Id, null), default);

        Assert.Equal(2, all.Total);
        Assert.Equal(_w.BankB.Id, Assert.Single(onlyB.Items).BankId);
    }

    [Fact]
    public async Task Merchant_users_see_no_reward_history()
    {
        await Assert.ThrowsAsync<ForbiddenAccessException>(
            () => _w.Rewards.SearchAsync(_w.MerchantUser.Id, new RewardIssuanceQuery(null, null, null), default));
    }

    [Fact]
    public async Task The_catalogue_shows_only_the_callers_bank_and_reports_a_missing_set_up()
    {
        var catalogA = await _w.Rewards.CatalogAsync(_w.BankAUser.Id, default);
        Assert.True(catalogA.CanIssue);
        Assert.Equal(["Khalti top-up Rs 100", "Voucher A"], catalogA.Products.Select(p => p.Name));

        _w.IntegrationB.SetActive(false);
        var catalogB = await _w.Rewards.CatalogAsync(_w.BankBUser.Id, default);
        Assert.False(catalogB.CanIssue);
        Assert.NotNull(catalogB.Unavailable);
    }

    // ── Admin ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Only_the_super_admin_can_change_an_integration()
    {
        var request = new SaveRewardIntegrationRequest("bank-a-client", "bank-a-2026", true, []);

        await Assert.ThrowsAsync<ForbiddenAccessException>(
            () => _w.Integrations.SaveAsync(_w.BankAUser.Id, _w.BankA.Id, request, default));
    }

    [Fact]
    public async Task Two_banks_can_never_share_an_engine_client()
    {
        var request = new SaveRewardIntegrationRequest("bank-a-client", "bank-b-2026", true, []);

        var error = await Assert.ThrowsAsync<ConflictException>(
            () => _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankB.Id, request, default));
        Assert.True(error.FieldErrors.ContainsKey("engineClientId"));
    }

    [Fact]
    public async Task The_admin_view_says_whether_the_secret_exists_but_never_returns_it()
    {
        var view = await _w.Integrations.GetAsync(_w.SuperAdmin.Id, _w.BankA.Id, default);

        Assert.True(view.SecretAvailable);
        Assert.Equal("bank-a-2026", view.SecretReference);
        Assert.DoesNotContain("secret-a", System.Text.Json.JsonSerializer.Serialize(view));
    }

    [Theory]
    [InlineData("bank-a-2026", true)]
    [InlineData("a:b", false)]
    [InlineData("../x", false)]
    [InlineData("", false)]
    public void Secret_references_cannot_reach_other_settings(string reference, bool valid)
    {
        Assert.Equal(valid, RewardIntegration.IsValidSecretReference(reference));
    }

    private static IssueRewardRequest Issue(string product, string? mobile) => new(Guid.NewGuid(), product, mobile, "CUST-1");

    // ── Fakes ──────────────────────────────────────────────────────────

    private sealed class World
    {
        public readonly Tenant BankA = Tenant.CreateBank("Bank A", "BANKANPKA");
        public readonly Tenant BankB = Tenant.CreateBank("Bank B", "BANKBNPKA");
        public readonly Tenant Merchant = Tenant.CreateMerchant("Store", "MER00001", "123456789", "9800000000", "s@example.com");
        public readonly User SuperAdmin;
        public readonly User BankAUser;
        public readonly User BankBUser;
        public readonly User MerchantUser;
        public readonly RewardIntegration IntegrationA;
        public readonly RewardIntegration IntegrationB;
        public readonly FakeStore Store = new();
        public readonly FakeSecrets Secrets = new();
        public readonly FakeEngine Engine = new();
        public readonly FakeAudit Audit = new();
        public readonly RewardService Rewards;
        public readonly RewardIntegrationService Integrations;

        public World()
        {
            SuperAdmin = new User("admin", "admin@x", "hash", "Super", "Admin", null, UserType.SuperAdmin, null);
            BankAUser = new User("alice", "alice@a", "hash", "Alice", "A", null, UserType.Bank, BankA.Id);
            BankBUser = new User("bob", "bob@b", "hash", "Bob", "B", null, UserType.Bank, BankB.Id);
            MerchantUser = new User("mia", "mia@m", "hash", "Mia", "M", null, UserType.Merchant, Merchant.Id);

            IntegrationA = new RewardIntegration(BankA.Id, "bank-a-client", "bank-a-2026");
            IntegrationB = new RewardIntegration(BankB.Id, "bank-b-client", "bank-b-2026");
            Store.Integrations.AddRange([IntegrationA, IntegrationB]);
            Store.Products.AddRange([
                new RewardProduct(BankA.Id, "TOPUP-A", "Khalti top-up Rs 100", requiresMobileNumber: true),
                new RewardProduct(BankA.Id, "VOUCHER-A", "Voucher A", requiresMobileNumber: false),
                new RewardProduct(BankB.Id, "TOPUP-B", "Khalti top-up Rs 200", requiresMobileNumber: true)
            ]);
            Secrets.Values["bank-a-2026"] = "secret-a";
            Secrets.Values["bank-b-2026"] = "secret-b";

            var users = new FakeUsers([SuperAdmin, BankAUser, BankBUser, MerchantUser]);
            var tenants = new FakeTenants([BankA, BankB, Merchant]);
            Rewards = new RewardService(users, tenants, Store, Secrets, Engine, Audit,
                new FakeTimeProvider(DateTimeOffset.Parse("2026-11-29T10:00:00Z")), new ListLogger<RewardService>());
            Integrations = new RewardIntegrationService(users, tenants, Store, Secrets, Audit);
        }
    }

    private sealed class FakeEngine : IRewardEngineClient
    {
        public List<(EngineCredentials Credentials, EngineRedeemRequest Request)> Calls { get; } = [];
        public Func<EngineRedeemResult> Next { get; set; } =
            () => new EngineRedeemResult(true, "STAT0000", "r-1", null, null, "tx-1", 100m, null, null);

        public Task<EngineRedeemResult> RedeemAsync(EngineCredentials credentials, EngineRedeemRequest request)
        {
            Calls.Add((credentials, request));
            return Task.FromResult(Next());
        }
    }

    private sealed class FakeSecrets : IRewardSecretStore
    {
        public Dictionary<string, string> Values { get; } = [];
        public string? GetSecret(string reference) => Values.GetValueOrDefault(reference);
    }

    private sealed class FakeAudit : IAuditLog
    {
        public List<(Guid Actor, string Action, object? Details)> Entries { get; } = [];

        public Task WriteAsync(Guid actorUserId, string action, string entityType, Guid? entityId, object? details = null, CancellationToken cancellationToken = default)
        {
            Entries.Add((actorUserId, action, details));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeStore : IRewardStore
    {
        public List<RewardIntegration> Integrations { get; } = [];
        public List<RewardProduct> Products { get; } = [];
        public List<RewardIssuance> Issuances { get; } = [];

        public Task<RewardIntegration?> GetIntegrationAsync(Guid tenantId, CancellationToken ct) =>
            Task.FromResult(Integrations.FirstOrDefault(i => i.TenantId == tenantId));
        public Task<bool> IsClientIdUsedByAnotherBankAsync(string clientId, Guid tenantId, CancellationToken ct) =>
            Task.FromResult(Integrations.Any(i => i.EngineClientId == clientId && i.TenantId != tenantId));
        public Task<IReadOnlyList<RewardProduct>> GetProductsAsync(Guid tenantId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<RewardProduct>>(Products.Where(p => p.TenantId == tenantId).ToList());
        public Task<RewardProduct?> GetProductAsync(Guid tenantId, string code, CancellationToken ct) =>
            Task.FromResult(Products.FirstOrDefault(p => p.TenantId == tenantId && p.Code == code));
        public Task AddIntegrationAsync(RewardIntegration integration, CancellationToken ct) { Integrations.Add(integration); return Task.CompletedTask; }
        public Task AddProductAsync(RewardProduct product, CancellationToken ct) { Products.Add(product); return Task.CompletedTask; }
        public Task<RewardIssuance?> FindIssuanceByKeyAsync(Guid tenantId, Guid key, CancellationToken ct) =>
            Task.FromResult(Issuances.FirstOrDefault(i => i.TenantId == tenantId && i.IdempotencyKey == key));
        public Task<RewardIssuance?> GetIssuanceAsync(Guid id, CancellationToken ct) =>
            Task.FromResult(Issuances.FirstOrDefault(i => i.Id == id));

        public Task<bool> TryAddIssuanceAsync(RewardIssuance issuance, CancellationToken ct)
        {
            if (Issuances.Any(i => i.TenantId == issuance.TenantId && i.IdempotencyKey == issuance.IdempotencyKey))
            {
                return Task.FromResult(false);
            }

            Issuances.Add(issuance);
            return Task.FromResult(true);
        }

        public Task<(IReadOnlyList<RewardIssuance> Items, int Total)> SearchIssuancesAsync(
            Guid? tenantId, RewardIssuanceStatus? status, string? text, int page, int pageSize, CancellationToken ct)
        {
            var matches = Issuances
                .Where(i => tenantId is null || i.TenantId == tenantId)
                .Where(i => status is null || i.Status == status)
                .ToList();
            return Task.FromResult<(IReadOnlyList<RewardIssuance>, int)>(
                (matches.Skip((page - 1) * pageSize).Take(pageSize).ToList(), matches.Count));
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeUsers(IReadOnlyList<User> users) : IUserRepository
    {
        public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(users.FirstOrDefault(u => u.Id == id));

        public Task AddAsync(User user, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<User?> GetByLoginAsync(string login, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<User>> GetAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task UpdateAsync(User user, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(User user, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> IsUsernameTakenAsync(string username, Guid? exceptUserId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> IsEmailTakenAsync(string email, Guid? exceptUserId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<UserSearchResult> SearchAsync(UserSearch search, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeTenants(IReadOnlyList<Tenant> tenants) : ITenantRepository
    {
        public Task<Tenant?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(tenants.FirstOrDefault(t => t.Id == id));
        public Task<IReadOnlyList<Tenant>> GetByTypeAsync(TenantType type, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Tenant>>(tenants.Where(t => t.Type == type).ToList());

        public Task AddAsync(Tenant tenant, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Tenant>> GetAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task UpdateAsync(Tenant tenant, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(Tenant tenant, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> IsCodeTakenAsync(string code, Guid? exceptTenantId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> IsPanTakenAsync(string panNumber, Guid? exceptTenantId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
