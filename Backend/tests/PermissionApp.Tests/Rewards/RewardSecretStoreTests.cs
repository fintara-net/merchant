using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PermissionApp.Application.Features.Rewards;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Infrastructure.Rewards;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Rewards;

/// <summary>
/// The encrypted secret store and the set-up flow over a real (SQLite) database: what is
/// persisted, bank isolation, key handling, safe replacement, and the HMAC signature produced
/// with a replaced secret.
/// </summary>
public sealed class RewardSecretStoreTests : IDisposable
{
    private const string SecretA = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string SecretA2 = "aaaabbbbccccddddeeeeffff00001111aaaabbbbccccddddeeeeffff00001111";
    private const string SecretB = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    private static readonly string Key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly Tenant _bankA = Tenant.CreateBank("Bank A", "BANKANPKA");
    private readonly Tenant _bankB = Tenant.CreateBank("Bank B", "BANKBNPKA");
    private readonly User _admin = new("admin", "admin@x", "hash", "Super", "Admin", null, UserType.SuperAdmin, null);
    private readonly User _userA;
    private readonly ListLogger<EncryptedRewardSecretStore> _storeLog = new();
    private readonly ListLogger<RewardIntegrationService> _serviceLog = new();

    public RewardSecretStoreTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = NewContext();
        _db.Database.EnsureCreated();

        _userA = new User("alice", "alice@a", "hash", "Alice", "A", null, UserType.Bank, _bankA.Id);
        _db.Tenants.AddRange(_bankA, _bankB);
        _db.Users.AddRange(_admin, _userA);
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private RewardSecretStore Store(string key = "", string[]? previous = null, IConfiguration? configuration = null, AppDbContext? db = null) =>
        new(new EncryptedRewardSecretStore(db ?? _db,
                new RewardSecretCipher(new RewardSecretEncryptionOptions { SecretEncryptionKey = key, PreviousSecretEncryptionKeys = previous ?? [] }),
                _storeLog),
            new ConfigurationRewardSecretStore(configuration ?? new ConfigurationBuilder().Build()));

    private RewardIntegrationService Service(IRewardSecretStore secrets) =>
        new(new EfUserRepository(_db), new EfTenantRepository(_db), new EfRewardStore(_db), secrets, new AnyCodeEngine(), new EfAuditLog(_db),
            new FakeTimeProvider(DateTimeOffset.Parse("2026-11-30T10:00:00Z")), _serviceLog);

    private static SaveRewardIntegrationRequest Save(string clientId, string? secret, params RewardProductInput[] products) =>
        new(clientId, secret, true, products);

    /// <summary>Everything in a table, as text, to search for a secret.</summary>
    private string Dump(string table)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = $"SELECT * FROM \"{table}\"";
        using var reader = command.ExecuteReader();
        var text = new StringBuilder();
        while (reader.Read())
        {
            for (var i = 0; i < reader.FieldCount; i++)
            {
                var value = reader.GetValue(i);
                text.Append(value is byte[] bytes ? Encoding.UTF8.GetString(bytes) + Convert.ToBase64String(bytes) : value).Append('|');
            }
            text.AppendLine();
        }
        return text.ToString();
    }

    // ── What is persisted ──────────────────────────────────────────────

    [Fact]
    public async Task Setting_up_a_bank_persists_only_a_reference_and_an_encrypted_secret()
    {
        var view = await Service(Store(Key)).SaveAsync(_admin.Id, _bankA.Id, Save("bank-a-client", SecretA), default);

        Assert.True(view.SecretAvailable);
        Assert.Equal("stored", view.SecretSource);

        var integrations = Dump("RewardIntegrations");
        Assert.Contains(view.SecretReference!, integrations);
        Assert.DoesNotContain(SecretA, integrations);

        var secrets = Dump("RewardEngineSecrets");
        Assert.Contains(view.SecretReference!, secrets);
        Assert.DoesNotContain(SecretA, secrets);                                    // not as text
        Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(SecretA)), secrets); // nor as raw bytes

        Assert.DoesNotContain(SecretA, Dump("AuditLogs"));
        Assert.Contains("reward_integration.secret_set", Dump("AuditLogs"));
    }

    [Fact]
    public async Task Reading_the_integration_never_returns_the_secret()
    {
        var service = Service(Store(Key));
        await service.SaveAsync(_admin.Id, _bankA.Id, Save("bank-a-client", SecretA), default);

        var view = await service.GetAsync(_admin.Id, _bankA.Id, default);

        Assert.True(view.SecretAvailable);
        Assert.DoesNotContain(SecretA, System.Text.Json.JsonSerializer.Serialize(view));
    }

    [Fact]
    public async Task Saving_without_a_secret_keeps_the_existing_one()
    {
        var store = Store(Key);
        var service = Service(store);
        var first = await service.SaveAsync(_admin.Id, _bankA.Id, Save("bank-a-client", SecretA), default);

        var second = await service.SaveAsync(_admin.Id, _bankA.Id,
            new SaveRewardIntegrationRequest("bank-a-client", null, false, [new("TOPUP-A", "Top-up", true, true)]), default);

        Assert.Equal(first.SecretReference, second.SecretReference);
        Assert.False(second.IsActive);
        Assert.Equal(SecretA, await store.GetAsync(_bankA.Id, first.SecretReference!, default));
    }

    // ── Replacement ────────────────────────────────────────────────────

    [Fact]
    public async Task A_replaced_secret_is_used_for_signing_and_the_old_one_is_deleted()
    {
        var store = Store(Key);
        var service = Service(store);
        var first = await service.SaveAsync(_admin.Id, _bankA.Id, Save("bank-a-client", SecretA), default);

        var second = await service.SaveAsync(_admin.Id, _bankA.Id, Save("bank-a-client", SecretA2), default);

        Assert.NotEqual(first.SecretReference, second.SecretReference);
        Assert.Null(await store.GetAsync(_bankA.Id, first.SecretReference!, default));
        Assert.Equal(1, await _db.StoredRewardSecrets.CountAsync(s => s.TenantId == _bankA.Id));

        // Sign through the real engine client with what the store now returns for bank A
        var secret = await store.GetAsync(_bankA.Id, second.SecretReference!, default);
        var handler = new CapturingHandler();
        var client = new RewardEngineClient(new HttpClient(handler) { BaseAddress = new Uri("http://engine.test/") },
            new FakeTimeProvider(DateTimeOffset.FromUnixTimeSeconds(1767225600)), new ListLogger<RewardEngineClient>());
        await client.RedeemAsync(new EngineCredentials("bank-a-client", secret!),
            new EngineRedeemRequest("TOPUP-A", "9801234567", "merchant-dashboard", "issuance-1"));

        var expected = EngineSignature.Sign(SecretA2, EngineSignature.Canonical(
            "bank-a-client", handler.Headers["X-Timestamp"], handler.Headers["X-Nonce"], "POST", "/api/v1/redeem", handler.Body));
        Assert.Equal(expected, handler.Headers["X-Signature"]);
        Assert.Contains(_db.AuditLogs, a => a.Action == "reward_integration.secret_replaced");
    }

    [Fact]
    public async Task A_failed_switch_over_leaves_the_old_secret_in_place_and_no_new_copy()
    {
        var first = await Service(Store(Key)).SaveAsync(_admin.Id, _bankA.Id, Save("bank-a-client", SecretA), default);

        // A fresh context, as a new request would have. The same product code twice breaks the
        // unique index, so the integration save fails after the new secret was stored.
        using var db = NewContext();
        var store = Store(Key, db: db);
        var service = new RewardIntegrationService(new EfUserRepository(db), new EfTenantRepository(db), new EfRewardStore(db), store,
            new AnyCodeEngine(), new EfAuditLog(db), new FakeTimeProvider(DateTimeOffset.UtcNow), _serviceLog);
        await Assert.ThrowsAsync<DbUpdateException>(() => service.SaveAsync(_admin.Id, _bankA.Id,
            Save("bank-a-client", SecretA2, new("DUP", "One", false, true), new("DUP", "Two", false, true)), default));

        using var check = NewContext();
        var integration = await check.RewardIntegrations.SingleAsync(i => i.TenantId == _bankA.Id);
        Assert.Equal(first.SecretReference, integration.SecretReference);
        var rows = await check.StoredRewardSecrets.Where(s => s.TenantId == _bankA.Id).ToListAsync();
        Assert.Equal(first.SecretReference, Assert.Single(rows).Reference);
        Assert.Equal(SecretA, await Store(Key, db: check).GetAsync(_bankA.Id, first.SecretReference!, default));
    }

    // ── Isolation ──────────────────────────────────────────────────────

    [Fact]
    public async Task One_bank_cannot_read_or_delete_another_banks_secret()
    {
        var store = Store(Key);
        var referenceA = await store.SaveAsync(_bankA.Id, SecretA, default);

        Assert.Null(await store.GetAsync(_bankB.Id, referenceA, default));
        await store.DeleteAsync(_bankB.Id, referenceA, default);
        Assert.Equal(SecretA, await store.GetAsync(_bankA.Id, referenceA, default));
    }

    [Fact]
    public async Task A_ciphertext_copied_to_another_bank_does_not_decrypt()
    {
        var store = Store(Key);
        var referenceA = await store.SaveAsync(_bankA.Id, SecretA, default);
        var rowA = await _db.StoredRewardSecrets.AsNoTracking().SingleAsync(s => s.Reference == referenceA);

        // Someone with database access copies bank A's encrypted secret onto bank B
        _db.StoredRewardSecrets.Add(new StoredRewardSecret(_bankB.Id, referenceA, rowA.KeyId, rowA.Ciphertext));
        await _db.SaveChangesAsync();

        Assert.Null(await store.GetAsync(_bankB.Id, referenceA, default));
    }

    [Fact]
    public async Task Each_bank_gets_its_own_secret_back()
    {
        var store = Store(Key);
        var a = await store.SaveAsync(_bankA.Id, SecretA, default);
        var b = await store.SaveAsync(_bankB.Id, SecretB, default);

        Assert.Equal(SecretA, await store.GetAsync(_bankA.Id, a, default));
        Assert.Equal(SecretB, await store.GetAsync(_bankB.Id, b, default));
        Assert.Null(await store.GetAsync(_bankA.Id, b, default));
    }

    // ── Keys and availability ──────────────────────────────────────────

    [Fact]
    public async Task Without_an_encryption_key_secrets_cannot_be_saved_and_nothing_changes()
    {
        var store = Store(key: "");
        Assert.False(store.CanSave);

        var error = await Assert.ThrowsAsync<RewardSecretStorageUnavailableException>(
            () => Service(store).SaveAsync(_admin.Id, _bankA.Id, Save("bank-a-client", SecretA), default));

        Assert.DoesNotContain(SecretA, error.Message);
        Assert.Empty(_db.RewardIntegrations);
        Assert.Empty(_db.StoredRewardSecrets);
    }

    [Fact]
    public async Task A_secret_under_an_unknown_key_is_unavailable_and_nothing_is_logged_but_its_name()
    {
        var reference = await Store(Key).SaveAsync(_bankA.Id, SecretA, default);
        var otherKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        Assert.Null(await Store(otherKey).GetAsync(_bankA.Id, reference, default));
        Assert.Contains(_storeLog.Messages, m => m.Contains(reference));
        Assert.All(_storeLog.Messages, m => Assert.DoesNotContain(SecretA, m));
    }

    [Fact]
    public async Task After_rotating_the_encryption_key_the_previous_key_still_reads_old_secrets()
    {
        var reference = await Store(Key).SaveAsync(_bankA.Id, SecretA, default);
        var newKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        Assert.Equal(SecretA, await Store(newKey, previous: [Key]).GetAsync(_bankA.Id, reference, default));
    }

    [Fact]
    public void An_invalid_encryption_key_is_refused_without_repeating_it()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => new RewardSecretCipher(new RewardSecretEncryptionOptions { SecretEncryptionKey = "not-a-real-key" }));

        Assert.DoesNotContain("not-a-real-key", error.Message);
    }

    // ── Legacy configuration references ────────────────────────────────

    [Fact]
    public async Task A_legacy_configuration_reference_still_resolves_but_a_stored_one_never_falls_back_to_configuration()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RewardEngine:Secrets:nabil-2026-11"] = "legacy-secret",
            ["RewardEngine:Secrets:rs-0000"] = "planted"
        }).Build();
        var store = Store(Key, configuration: configuration);

        Assert.Equal("legacy-secret", await store.GetAsync(_bankA.Id, "nabil-2026-11", default));
        Assert.Equal(RewardSecretSource.Configuration, store.SourceOf("nabil-2026-11"));
        Assert.Null(await store.GetAsync(_bankA.Id, "rs-0000", default));
        Assert.Equal(RewardSecretSource.Stored, store.SourceOf("rs-0000"));
    }

    [Fact]
    public async Task Replacing_a_legacy_secret_moves_the_bank_to_the_encrypted_store()
    {
        _db.RewardIntegrations.Add(new RewardIntegration(_bankA.Id, "bank-a-client", "nabil-2026-11"));
        await _db.SaveChangesAsync();

        var view = await Service(Store(Key)).SaveAsync(_admin.Id, _bankA.Id, Save("bank-a-client", SecretA), default);

        Assert.StartsWith("rs-", view.SecretReference);
        Assert.Equal("stored", view.SecretSource);
        Assert.True(view.SecretAvailable);
    }

    // ── Validation ─────────────────────────────────────────────────────

    [Theory]
    [InlineData("short", "secret")]
    [InlineData("has spaces in the middle of it", "secret")]
    [InlineData(SecretA, "engineClientId")]   // the secret pasted as the client id
    public void Validation_messages_never_repeat_the_secret(string value, string field)
    {
        var request = field == "secret"
            ? new SaveRewardIntegrationRequest("bank-a-client", value, true, [])
            : new SaveRewardIntegrationRequest(value, SecretB, true, []);

        var result = new SaveRewardIntegrationRequestValidator().Validate(request);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => string.Equals(e.PropertyName, field, StringComparison.OrdinalIgnoreCase));
        Assert.All(result.Errors, e => Assert.DoesNotContain(value, e.ErrorMessage));
    }

    [Fact]
    public void A_secret_equal_to_the_client_id_is_refused()
    {
        var result = new SaveRewardIntegrationRequestValidator().Validate(
            new SaveRewardIntegrationRequest("bank-a-client-0001", "bank-a-client-0001", true, []));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void No_secret_on_an_edit_is_valid()
    {
        Assert.True(new SaveRewardIntegrationRequestValidator().Validate(
            new SaveRewardIntegrationRequest("bank-a-client", null, true, [])).IsValid);
    }

    /// <summary>An engine that knows every code as an active voucher. These tests are about secrets.</summary>
    private sealed class AnyCodeEngine : IRewardEngineClient
    {
        public Task<EngineRedeemResult> RedeemAsync(EngineCredentials credentials, EngineRedeemRequest request) =>
            throw new NotSupportedException();

        public Task<EngineProductInfo> ResolveAsync(EngineCredentials credentials, string productCode, CancellationToken cancellationToken) =>
            Task.FromResult(new EngineProductInfo(EngineProductInfo.Kinds.Product, true, false, null));
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public Dictionary<string, string> Headers { get; private set; } = [];
        public byte[] Body { get; private set; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
            Headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value));
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("""{"request_id":"r1","status":"STAT0000"}""", Encoding.UTF8, "application/json")
            };
        }
    }
}
