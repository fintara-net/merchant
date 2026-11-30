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
        _w.Secrets.Values.Remove((_w.BankA.Id, "rs-bank-a"));

        await Assert.ThrowsAsync<RewardsUnavailableException>(
            () => _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default));
        Assert.Empty(_w.Engine.Calls);
        // Bank B's secret was there all along and was not used
        Assert.True(_w.Secrets.Values.ContainsKey((_w.BankB.Id, "rs-bank-b")));
    }

    [Fact]
    public async Task An_unreadable_secret_store_stops_issuing_without_a_fallback()
    {
        _w.Secrets.Unreadable = true;

        var error = await Assert.ThrowsAsync<RewardsUnavailableException>(
            () => _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default));
        Assert.Empty(_w.Engine.Calls);
        Assert.Empty(_w.Store.Issuances);
        Assert.DoesNotContain("secret-a", error.Message);
    }

    [Fact]
    public async Task A_bank_pointed_at_another_banks_secret_reference_cannot_use_it()
    {
        // Even if bank A's row named bank B's reference, the lookup is scoped to bank A
        _w.IntegrationA.UseSecret("rs-bank-b", DateTime.UtcNow);

        await Assert.ThrowsAsync<RewardsUnavailableException>(
            () => _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default));
        Assert.Empty(_w.Engine.Calls);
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
        var request = new SaveRewardIntegrationRequest("bank-a-client", NewSecret, true, []);

        await Assert.ThrowsAsync<ForbiddenAccessException>(
            () => _w.Integrations.SaveAsync(_w.BankAUser.Id, _w.BankA.Id, request, default));
        await Assert.ThrowsAsync<ForbiddenAccessException>(
            () => _w.Integrations.SaveAsync(_w.BankBUser.Id, _w.BankA.Id, request, default));
        await Assert.ThrowsAsync<ForbiddenAccessException>(
            () => _w.Integrations.GetAsync(_w.BankBUser.Id, _w.BankA.Id, default));
        // Nothing was stored for the refused calls
        Assert.Equal(2, _w.Secrets.Values.Count);
    }

    [Fact]
    public async Task Two_banks_can_never_share_an_engine_client()
    {
        var request = new SaveRewardIntegrationRequest("bank-a-client", NewSecret, true, []);

        var error = await Assert.ThrowsAsync<ConflictException>(
            () => _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankB.Id, request, default));
        Assert.True(error.FieldErrors.ContainsKey("engineClientId"));
        // Refused before the secret was stored
        Assert.DoesNotContain(NewSecret, _w.Secrets.Values.Values);
    }

    [Fact]
    public async Task The_admin_view_says_whether_the_secret_exists_but_never_returns_it()
    {
        var view = await _w.Integrations.GetAsync(_w.SuperAdmin.Id, _w.BankA.Id, default);

        Assert.True(view.SecretAvailable);
        Assert.Equal("stored", view.SecretSource);
        Assert.True(view.SecretStorageReady);
        Assert.DoesNotContain("secret-a", System.Text.Json.JsonSerializer.Serialize(view));
    }

    // ── Secrets saved from the dashboard ───────────────────────────────

    private const string NewSecret = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string OtherSecret = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    [Fact]
    public async Task Setting_up_a_new_bank_stores_the_secret_and_keeps_only_its_reference()
    {
        var bankC = _w.AddBank("Bank C");

        var view = await _w.Integrations.SaveAsync(_w.SuperAdmin.Id, bankC.Id,
            new SaveRewardIntegrationRequest("bank-c-client", NewSecret, true, [new("TOPUP-C", "Top-up C", true, true)]), default);

        var integration = _w.Store.Integrations.Single(i => i.TenantId == bankC.Id);
        Assert.StartsWith("rs-", integration.SecretReference);
        Assert.Equal(NewSecret, _w.Secrets.Values[(bankC.Id, integration.SecretReference)]);
        // The integration row holds nothing but the reference
        Assert.DoesNotContain(NewSecret, System.Text.Json.JsonSerializer.Serialize(integration));
        Assert.True(view.SecretAvailable);
        Assert.NotNull(view.SecretUpdatedAt);
        Assert.DoesNotContain(NewSecret, System.Text.Json.JsonSerializer.Serialize(view));
    }

    [Fact]
    public async Task A_new_bank_can_issue_right_after_set_up_with_the_saved_secret()
    {
        var bankC = _w.AddBank("Bank C");
        var userC = _w.AddBankUser(bankC);
        await _w.Integrations.SaveAsync(_w.SuperAdmin.Id, bankC.Id,
            new SaveRewardIntegrationRequest("bank-c-client", NewSecret, true, [new("TOPUP-C", "Top-up C", true, true)]), default);

        await _w.Rewards.IssueAsync(userC.Id, Issue("TOPUP-C", "9801234567"), null, default);

        var call = Assert.Single(_w.Engine.Calls);
        Assert.Equal("bank-c-client", call.Credentials.ClientId);
        Assert.Equal(NewSecret, call.Credentials.Secret);
    }

    [Fact]
    public async Task The_first_set_up_needs_a_secret()
    {
        var bankC = _w.AddBank("Bank C");

        var error = await Assert.ThrowsAsync<FieldErrorsException>(() => _w.Integrations.SaveAsync(_w.SuperAdmin.Id, bankC.Id,
            new SaveRewardIntegrationRequest("bank-c-client", null, true, []), default));

        Assert.True(error.FieldErrors.ContainsKey("secret"));
        Assert.DoesNotContain(_w.Store.Integrations, i => i.TenantId == bankC.Id);
    }

    [Fact]
    public async Task Editing_other_fields_keeps_the_saved_secret()
    {
        var before = _w.IntegrationA.SecretReference;

        await _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id,
            new SaveRewardIntegrationRequest("bank-a-client-2", null, false, [new("TOPUP-A", "Renamed", true, true)]), default);
        await _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id,
            new SaveRewardIntegrationRequest("bank-a-client-2", "", true, [new("TOPUP-A", "Renamed", true, true)]), default);

        Assert.Equal(before, _w.IntegrationA.SecretReference);
        Assert.Equal("secret-a", _w.Secrets.Values[(_w.BankA.Id, before)]);
        Assert.Equal("bank-a-client-2", _w.IntegrationA.EngineClientId);
        Assert.DoesNotContain(_w.Audit.Entries, e => e.Action.StartsWith("reward_integration.secret_"));
    }

    [Fact]
    public async Task Replacing_the_secret_signs_later_requests_with_the_new_one_and_removes_the_old()
    {
        var old = _w.IntegrationA.SecretReference;

        await _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id,
            new SaveRewardIntegrationRequest("bank-a-client", NewSecret, true, [new("TOPUP-A", "Khalti top-up Rs 100", true, true)]), default);
        await _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default);

        Assert.NotEqual(old, _w.IntegrationA.SecretReference);
        Assert.Equal(NewSecret, Assert.Single(_w.Engine.Calls).Credentials.Secret);
        Assert.False(_w.Secrets.Values.ContainsKey((_w.BankA.Id, old)));
        // Bank B untouched
        Assert.Equal("secret-b", _w.Secrets.Values[(_w.BankB.Id, "rs-bank-b")]);
        var replaced = Assert.Single(_w.Audit.Entries, e => e.Action == "reward_integration.secret_replaced");
        Assert.DoesNotContain(NewSecret, System.Text.Json.JsonSerializer.Serialize(replaced.Details));
    }

    [Fact]
    public async Task A_failed_switch_over_keeps_the_old_secret_working_and_drops_the_new_one()
    {
        var old = _w.IntegrationA.SecretReference;
        _w.Store.FailNextSave = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id,
            new SaveRewardIntegrationRequest("bank-a-client", NewSecret, true, []), default));

        // A real store would roll back the integration change; the fake can't, so check the store
        Assert.Equal("secret-a", _w.Secrets.Values[(_w.BankA.Id, old)]);
        Assert.DoesNotContain(NewSecret, _w.Secrets.Values.Values);
        Assert.Empty(_w.Audit.Entries);
    }

    [Fact]
    public async Task A_secret_that_cant_be_stored_changes_nothing()
    {
        _w.Secrets.CanSave = false;
        var old = _w.IntegrationA.SecretReference;

        await Assert.ThrowsAsync<RewardSecretStorageUnavailableException>(() => _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id,
            new SaveRewardIntegrationRequest("bank-a-client-new", NewSecret, false, []), default));

        Assert.Equal(old, _w.IntegrationA.SecretReference);
        Assert.Equal("bank-a-client", _w.IntegrationA.EngineClientId);
        Assert.True(_w.IntegrationA.IsActive);
    }

    [Fact]
    public async Task Replacing_one_banks_secret_never_touches_another_banks()
    {
        await _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankB.Id,
            new SaveRewardIntegrationRequest("bank-b-client", OtherSecret, true, [new("TOPUP-B", "Khalti top-up Rs 200", true, true)]), default);

        await _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), null, default);
        await _w.Rewards.IssueAsync(_w.BankBUser.Id, Issue("TOPUP-B", "9807654321"), null, default);

        Assert.Equal("secret-a", _w.Engine.Calls[0].Credentials.Secret);
        Assert.Equal(OtherSecret, _w.Engine.Calls[1].Credentials.Secret);
        Assert.Equal("rs-bank-a", _w.IntegrationA.SecretReference);
    }

    // ── Rewards checked with the engine on save ────────────────────────

    [Fact]
    public async Task Whether_a_reward_needs_a_mobile_number_comes_from_the_engine_not_the_form()
    {
        // The admin gets both flags wrong, as in the reported "recipient_number is required" case
        var view = await _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id, new SaveRewardIntegrationRequest(
            "bank-a-client", null, true,
            [new("TOPUP-A", "Top-up", RequiresMobileNumber: false, true), new("VOUCHER-A", "Voucher", RequiresMobileNumber: true, true)]), default);

        Assert.True(view.Products.Single(p => p.Code == "TOPUP-A").RequiresMobileNumber);
        Assert.False(view.Products.Single(p => p.Code == "VOUCHER-A").RequiresMobileNumber);

        // So the issue form asks for the number, and the service insists on it
        var error = await Assert.ThrowsAsync<FieldErrorsException>(
            () => _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", null), null, default));
        Assert.True(error.FieldErrors.ContainsKey("mobileNumber"));
        Assert.Empty(_w.Engine.Calls);
    }

    [Fact]
    public async Task The_check_uses_the_client_and_secret_being_saved()
    {
        await _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id, new SaveRewardIntegrationRequest(
            "bank-a-client-2", NewSecret, true, [new("TOPUP-A", "Top-up", true, true)]), default);
        await _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id, new SaveRewardIntegrationRequest(
            "bank-a-client-2", null, true, [new("TOPUP-A", "Top-up", true, true)]), default);

        Assert.All(_w.Engine.Resolves, r => Assert.Equal("bank-a-client-2", r.Credentials.ClientId));
        // The second save, without a new secret, used the stored one
        Assert.All(_w.Engine.Resolves, r => Assert.Equal(NewSecret, r.Credentials.Secret));
    }

    [Fact]
    public async Task A_code_the_engine_doesnt_know_for_this_client_is_refused_and_nothing_is_stored()
    {
        var old = _w.IntegrationA.SecretReference;

        // OTHER-BANK-TOPUP stands for another bank's code: a bound client sees it as "none"
        var error = await Assert.ThrowsAsync<FieldErrorsException>(() => _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id,
            new SaveRewardIntegrationRequest("bank-a-client", NewSecret, true,
                [new("TOPUP-A", "Top-up", true, true), new("OTHER-BANK-TOPUP", "Other", true, true)]), default));

        Assert.Equal(["products.1.code"], error.FieldErrors.Keys);
        Assert.Equal(old, _w.IntegrationA.SecretReference);
        Assert.DoesNotContain(NewSecret, _w.Secrets.Values.Values);
        Assert.DoesNotContain(_w.Store.Products, p => p.Code == "OTHER-BANK-TOPUP");
    }

    [Fact]
    public async Task A_client_id_or_secret_the_engine_rejects_is_refused_before_anything_is_stored()
    {
        _w.Engine.Resolve = (_, _) => throw new RewardEngineRejectedException(401, "INVALID_SIGNATURE", "invalid signature");

        var error = await Assert.ThrowsAsync<FieldErrorsException>(() => _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id,
            new SaveRewardIntegrationRequest("bank-a-client", NewSecret, true, [new("TOPUP-A", "Top-up", true, true)]), default));

        Assert.Contains("secret", error.FieldErrors.Keys);
        Assert.Contains("engineClientId", error.FieldErrors.Keys);
        Assert.All(error.FieldErrors.Values, m => Assert.DoesNotContain(NewSecret, m));
        Assert.DoesNotContain(NewSecret, _w.Secrets.Values.Values);
        Assert.Equal("rs-bank-a", _w.IntegrationA.SecretReference);
    }

    [Fact]
    public async Task A_reward_switched_off_in_the_engine_is_refused()
    {
        _w.Engine.Resolve = (_, _) => new EngineProductInfo(EngineProductInfo.Kinds.Product, IsActive: false, RequiresPayout: true, null);

        var error = await Assert.ThrowsAsync<FieldErrorsException>(() => _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id,
            new SaveRewardIntegrationRequest("bank-a-client", null, true, [new("TOPUP-A", "Top-up", true, true)]), default));

        Assert.True(error.FieldErrors.ContainsKey("products.0.code"));
    }

    [Fact]
    public async Task An_unreachable_engine_blocks_saving_with_issuing_on_but_not_with_issuing_off()
    {
        _w.Engine.Resolve = (_, _) => throw new RewardEngineNoAnswerException("timeout");
        var request = new SaveRewardIntegrationRequest("bank-a-client", null, true, [new("TOPUP-A", "Renamed", true, true)]);

        await Assert.ThrowsAsync<RewardsUnavailableException>(() => _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id, request, default));
        Assert.Equal("Khalti top-up Rs 100", _w.Store.Products.Single(p => p.Code == "TOPUP-A").Name);

        _w.Engine.Resolves.Clear();
        var view = await _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id, request with { IsActive = false }, default);

        Assert.False(view.IsActive);
        Assert.Empty(_w.Engine.Resolves);
        Assert.Equal("Renamed", _w.Store.Products.Single(p => p.Code == "TOPUP-A").Name);
    }

    [Fact]
    public async Task Rewards_marked_unavailable_are_not_checked()
    {
        await _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id, new SaveRewardIntegrationRequest(
            "bank-a-client", null, true, [new("TOPUP-A", "Top-up", true, true), new("RETIRED-1", "Old", false, IsActive: false)]), default);

        Assert.Equal(["TOPUP-A"], _w.Engine.Resolves.Select(r => r.Code));
    }

    [Fact]
    public async Task Secrets_never_appear_in_audit_entries_logs_or_responses()
    {
        var view = await _w.Integrations.SaveAsync(_w.SuperAdmin.Id, _w.BankA.Id,
            new SaveRewardIntegrationRequest("bank-a-client", NewSecret, true, [new("TOPUP-A", "Khalti top-up Rs 100", true, true)]), default);
        var issued = await _w.Rewards.IssueAsync(_w.BankAUser.Id, Issue("TOPUP-A", "9801234567"), "corr-1", default);
        var get = await _w.Integrations.GetAsync(_w.SuperAdmin.Id, _w.BankA.Id, default);

        foreach (var entry in _w.Audit.Entries)
        {
            Assert.DoesNotContain(NewSecret, System.Text.Json.JsonSerializer.Serialize(entry.Details));
        }
        Assert.All(_w.IntegrationLog.Messages.Concat(_w.RewardLog.Messages), m => Assert.DoesNotContain(NewSecret, m));
        Assert.DoesNotContain(NewSecret, System.Text.Json.JsonSerializer.Serialize(view));
        Assert.DoesNotContain(NewSecret, System.Text.Json.JsonSerializer.Serialize(get));
        Assert.DoesNotContain(NewSecret, System.Text.Json.JsonSerializer.Serialize(issued));
        // Records print their properties; the request and credentials hide the secret
        Assert.DoesNotContain(NewSecret, new SaveRewardIntegrationRequest("c", NewSecret, true, []).ToString());
        Assert.DoesNotContain(NewSecret, new EngineCredentials("c", NewSecret).ToString());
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
        public readonly ListLogger<RewardService> RewardLog = new();
        public readonly ListLogger<RewardIntegrationService> IntegrationLog = new();
        public readonly RewardService Rewards;
        public readonly RewardIntegrationService Integrations;
        private readonly List<Tenant> _tenants;
        private readonly List<User> _users;

        public World()
        {
            SuperAdmin = new User("admin", "admin@x", "hash", "Super", "Admin", null, UserType.SuperAdmin, null);
            BankAUser = new User("alice", "alice@a", "hash", "Alice", "A", null, UserType.Bank, BankA.Id);
            BankBUser = new User("bob", "bob@b", "hash", "Bob", "B", null, UserType.Bank, BankB.Id);
            MerchantUser = new User("mia", "mia@m", "hash", "Mia", "M", null, UserType.Merchant, Merchant.Id);

            IntegrationA = new RewardIntegration(BankA.Id, "bank-a-client", "rs-bank-a");
            IntegrationB = new RewardIntegration(BankB.Id, "bank-b-client", "rs-bank-b");
            Store.Integrations.AddRange([IntegrationA, IntegrationB]);
            Store.Products.AddRange([
                new RewardProduct(BankA.Id, "TOPUP-A", "Khalti top-up Rs 100", requiresMobileNumber: true),
                new RewardProduct(BankA.Id, "VOUCHER-A", "Voucher A", requiresMobileNumber: false),
                new RewardProduct(BankB.Id, "TOPUP-B", "Khalti top-up Rs 200", requiresMobileNumber: true)
            ]);
            Secrets.Values[(BankA.Id, "rs-bank-a")] = "secret-a";
            Secrets.Values[(BankB.Id, "rs-bank-b")] = "secret-b";

            _users = [SuperAdmin, BankAUser, BankBUser, MerchantUser];
            _tenants = [BankA, BankB, Merchant];
            var users = new FakeUsers(_users);
            var tenants = new FakeTenants(_tenants);
            var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-11-29T10:00:00Z"));
            Rewards = new RewardService(users, tenants, Store, Secrets, Engine, Audit, clock, RewardLog);
            Integrations = new RewardIntegrationService(users, tenants, Store, Secrets, Engine, Audit, clock, IntegrationLog);
        }

        /// <summary>A bank added in the dashboard: no configuration, no restart.</summary>
        public Tenant AddBank(string name)
        {
            var bank = Tenant.CreateBank(name, "BANKCNPKA");
            _tenants.Add(bank);
            return bank;
        }

        public User AddBankUser(Tenant bank)
        {
            var user = new User("carol", "carol@c", "hash", "Carol", "C", null, UserType.Bank, bank.Id);
            _users.Add(user);
            return user;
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

        public List<(EngineCredentials Credentials, string Code)> Resolves { get; } = [];

        /// <summary>
        /// What the engine says each code is. Default: TOPUP-* are payouts, VOUCHER-* are pools,
        /// anything else is unknown to this client.
        /// </summary>
        public Func<EngineCredentials, string, EngineProductInfo> Resolve { get; set; } = (_, code) =>
            code.StartsWith("TOPUP-", StringComparison.Ordinal) ? new EngineProductInfo(EngineProductInfo.Kinds.Product, true, true, null)
            : code.StartsWith("VOUCHER-", StringComparison.Ordinal) ? new EngineProductInfo(EngineProductInfo.Kinds.Pool, false, false, 5)
            : new EngineProductInfo(EngineProductInfo.Kinds.None, false, false, null);

        public Task<EngineProductInfo> ResolveAsync(EngineCredentials credentials, string productCode, CancellationToken cancellationToken)
        {
            Resolves.Add((credentials, productCode));
            return Task.FromResult(Resolve(credentials, productCode));
        }
    }

    /// <summary>Scoped by bank like the real store: (bank, reference) → secret.</summary>
    private sealed class FakeSecrets : IRewardSecretStore
    {
        public Dictionary<(Guid TenantId, string Reference), string> Values { get; } = [];
        public bool CanSave { get; set; } = true;
        public bool Unreadable { get; set; }

        public Task<string> SaveAsync(Guid tenantId, string secret, CancellationToken cancellationToken)
        {
            if (!CanSave) throw new RewardSecretStorageUnavailableException("Secret storage isn't configured.");
            var reference = "rs-" + Guid.NewGuid().ToString("N");
            Values[(tenantId, reference)] = secret;
            return Task.FromResult(reference);
        }

        public Task<string?> GetAsync(Guid tenantId, string reference, CancellationToken cancellationToken) =>
            Task.FromResult(Unreadable ? null : Values.GetValueOrDefault((tenantId, reference)));

        public Task DeleteAsync(Guid tenantId, string reference, CancellationToken cancellationToken)
        {
            Values.Remove((tenantId, reference));
            return Task.CompletedTask;
        }

        public RewardSecretSource SourceOf(string reference) =>
            reference.StartsWith("rs-", StringComparison.Ordinal) ? RewardSecretSource.Stored : RewardSecretSource.Configuration;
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

        public bool FailNextSave { get; set; }

        public Task SaveChangesAsync(CancellationToken ct)
        {
            if (!FailNextSave) return Task.CompletedTask;
            FailNextSave = false;
            throw new InvalidOperationException("database unavailable");
        }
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
