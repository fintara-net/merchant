# HANDOFF — Multi-bank reward issuance (merchant dashboard)

Last updated: 2026-11-30: dashboard-managed bank secrets (section 5), then verified end to end against the real Go engine (section 7). The overall context and task log are in `HANDOFF-PLATFORM.md`. Branch `redemption-engine`, cut from `lending` at `640970a`; it holds the work first pushed as `feature/redemption-portal` (identical code). Kept separate on purpose: **do not merge it into `lending`** (or `main`).

Companion engine change: `fintara-net/redeemption-engine`, branch `feature/bank-scoped-hmac-clients` (cut from `main` at `44fc616`). Both are needed.

## 1. Summary

Bank users can now issue rewards from the merchant dashboard. Each request goes:

`React dashboard → .NET backend → HMAC-signed POST /api/v1/redeem → redemption engine`

- The browser never sees an HMAC secret, client id or signature.
- The backend reads the caller's bank from their account in the database (`User.Type == Bank`, `User.OrganisationId`). Nothing the browser sends decides the bank, role or credentials.
- It then loads that bank's `RewardIntegration` (engine client id + secret *reference*). The secret is looked up for that bank in the server-side encrypted secret store (section 5), and the request is signed.
- A Super Admin adds a bank's engine client ID and secret in the dashboard. No configuration edit or restart is needed per bank.
- In the engine, each bank's HMAC client is bound to the bank's issuing entity. The engine derives the bank from the authenticated client, refuses other banks' products, and stamps the issuing entity on every request and ledger row.
- Every attempt is stored in `RewardIssuances` (success, failure, unknown) and written to the audit log.

Only issuing is implemented. There is no customer-presented voucher redemption flow, as instructed.

## 2. What was verified, and what was not

On 2026-11-30 the .NET 10 SDK (Ubuntu package `dotnet-sdk-10.0`, 10.0.115), NuGet and PostgreSQL 16 were available, so the backend was built, tested and run for the first time.

| Area | Status | How |
| --- | --- | --- |
| Full .NET solution | **Verified** | `dotnet build`: succeeds (32 warnings, all pre-existing in style). `dotnet test`: **311 / 311 pass** |
| EF model vs migrations | **Verified** | `dotnet ef migrations has-pending-model-changes`: no changes, both before and after the new migration. The earlier hand-written `AddRewardIssuing` migration matches the model. |
| Migrations on PostgreSQL | **Verified** | The API started against an empty PostgreSQL 16 database and applied every migration, including `AddRewardIssuing` and `AddRewardEngineSecretStore`. |
| Super Admin set-up endpoints, on the running API | **Verified** | `curl` against the running API (section 7): first set-up, an edit without a secret, replacing the secret, a secret pasted as the client ID. |
| Issuance end to end (merchant API → fake engine) | **Verified with a stand-in engine** | A Python stand-in checked `X-Signature` exactly as the engine's HMACAuth does. It accepted the request signed with the replaced secret. After the stored secret was deleted, issuing was refused with no engine call. |
| Frontend | **Verified** | `npm run typecheck`, `npm run lint` (0 problems), `prettier --check .`, `vitest run` (**132 / 132**, 21 files), `npm run build` |
| Real redemption engine (Go), branch `feature/bank-scoped-hmac-clients` | **Verified** | Go 1.25: `go build`, `go vet`, `go test ./...` pass. Run end to end with this backend: **16/16 checks**. Covered: Khalti top-up (through a Khalti stand-in), pooled voucher, another issuer's product refused, idempotency, secret rotation, records on both sides, and no secret in DBs or logs. See `HANDOFF-PLATFORM.md` section 7. |
| Browser check (Chromium via Playwright) | **Verified** | Super Admin's Rewards set-up shows Configured and the replace-secret field. A bank user issued a pooled voucher from Issue reward through the real engine and saw the code; Reward history listed it; no page errors. |

## 3. Files and endpoints changed

### Merchant backend (`Backend/`)

| File | Change |
| --- | --- |
| `src/Domain/Entities/RewardIntegration.cs` | New. A bank's engine client id, secret reference, and on/off flag. |
| `src/Domain/Entities/RewardProduct.cs` | New. The rewards a bank may issue: engine product code, display name, whether a mobile number is needed. |
| `src/Domain/Entities/RewardIssuance.cs`, `src/Domain/Enums/RewardIssuanceStatus.cs` | New. One record per attempt: Pending, Succeeded, Failed or Unknown. Stores only the masked mobile number. |
| `src/Application/Features/Rewards/*` | New: contracts, `EngineSignature`, `RewardService`, `RewardIntegrationService`, validators |
| `src/Application/Features/Authorization/DashboardAccess.cs` | New `rewards` resource. Bank role gets View + Issue. Area not allowed for merchant roles. |
| `src/Application/Features/Me/DashboardPermissions.cs` | Adds `rewards:read` and `rewards:create` |
| `src/Application/DependencyInjection.cs` | Registers the services and validators |
| `src/Infrastructure/Rewards/RewardEngineClient.cs` | New. Typed `HttpClient`: signs and sends `POST /api/v1/redeem`, maps responses. |
| `src/Infrastructure/Rewards/RewardSecretStore.cs` | `IRewardSecretStore` implementation. `rs-…` references → `EncryptedRewardSecretStore` (table `RewardEngineSecrets`); any other reference → legacy configuration. Never falls back from one to the other. |
| `src/Infrastructure/Rewards/RewardSecretCipher.cs`, `StoredRewardSecret.cs` | AES-256-GCM with a key from `RewardEngine:SecretEncryptionKey`, bound to bank + reference; the encrypted row entity |
| `src/Infrastructure/Rewards/ConfigurationRewardSecretStore.cs` | Legacy, read-only: `RewardEngine:Secrets:<reference>`, for integrations set up before 2026-11-30 |
| `src/Infrastructure/Migrations/20261130152738_AddRewardEngineSecretStore*.cs` | Generated by `dotnet ef`: table `RewardEngineSecrets`, column `RewardIntegrations.SecretUpdatedAt` |
| `src/Infrastructure/Persistence/EfRewardStore.cs`, `Configurations/RewardConfigurations.cs`, `AppDbContext.cs` | New store, tables and indexes |
| `src/Infrastructure/Migrations/20261129160000_AddRewardIssuing*.cs`, `AppDbContextModelSnapshot.cs` | New migration (hand-written; see section 2) |
| `src/Infrastructure/DependencyInjection.cs` | Registers the store, secret store and engine `HttpClient` |
| `src/WebApi/Controllers/RewardsController.cs` | New. `RewardsController` and `RewardIntegrationsController`. |
| `src/WebApi/Controllers/DashboardControllerBase.cs` | `RewardsUnavailableException` → 503 `{ message, code: "rewards_unavailable" }`; `RewardSecretStorageUnavailableException` → 503 `{ message, code: "secret_storage_unavailable" }` |
| `src/WebApi/RateLimiting/RateLimitPolicies.cs` | `reward-issue`: 30 per IP per minute |
| `src/WebApi/SeedData.cs` | Bank role description mentions rewards (new installs only) |
| `src/WebApi/appsettings.json`, `Program.cs` | `RewardEngine` section with an empty `SecretEncryptionKey` (no secrets). If the key is set but invalid, startup fails. |
| `tests/PermissionApp.Tests/Rewards/*` | New tests (section 7) |

### Merchant backend endpoints (all under `/api/v1`, JWT required)

| Method & path | Permission | Who | Notes |
| --- | --- | --- | --- |
| `GET /rewards/catalog` | `rewards` Create | Bank users | The caller's bank's active rewards, plus `canIssue` and the reason when it can't |
| `POST /rewards/issuances` | `rewards` Create | Bank users | Body: `{ idempotencyKey, productCode, mobileNumber?, customerReference? }`. Returns the issuance. A failed redemption is still 200, with `status: "failed"`. |
| `GET /rewards/issuances?status&q&page&pageSize&bank` | `rewards` Read | Bank users: own bank only. Super admin: all banks, or one via `bank`. | `bank` is ignored for bank users |
| `GET /rewards/issuances/{id}` | `rewards` Read | As above | Another bank's id → 404 |
| `GET /issuing-banks/{bankId}/reward-integration` | `issuing_banks` Read | Super admin | Returns client id, secret *reference* (an opaque name), `secretAvailable`, `secretSource` (`stored`/`configuration`), `secretUpdatedAt`, `secretStorageReady`, on/off, rewards. Never the secret. |
| `PUT /issuing-banks/{bankId}/reward-integration` | `issuing_banks` Update | Super admin | Body: `{ engineClientId, secret?, isActive, products: [{ code, name, requiresMobileNumber, isActive }] }`. `secret` is write-only: required on first set-up; omitted or empty keeps the saved one; a value replaces it. The list replaces the catalogue; left-out rewards are switched off, not deleted. **With `isActive` true, each available reward is checked with the engine first** (`GET /api/v1/redeem/resolve/:code`, signed as the bank's client). `requiresMobileNumber` is taken from the engine's answer and the value sent is ignored. A 401 from the engine → 400 on `engineClientId` and `secret`. An unknown code, another bank's code, or a code switched off in the engine → 400 on `products.N.code`. Engine unreachable → 503. Nothing is stored in any of these cases. With `isActive` false the check is skipped. |

### Frontend (`Frontend/src/`)

| File | Change |
| --- | --- |
| `features/rewards/*` | New: schemas, API hooks, attempt-key helper, issue form, result and details, history table, rewards set-up form and panel, tests. The set-up form takes the engine secret (password field, first set-up or **Replace the saved secret**) and shows only Configured / Not configured. |
| `routes/_app/rewards/route.tsx`, `index.tsx`, `issue.tsx` | New routes: `/rewards` (history) and `/rewards/issue` (bank users only) |
| `components/layout/nav-items.ts` | New **Rewards** menu group: Issue reward, Reward history |
| `features/permissions/permissions.ts` | `REWARDS_READ`, `REWARDS_CREATE` |
| `features/issuing-banks/components/issuing-banks-table.tsx`, `routes/_app/issuing-banks/index.tsx` | **Rewards set-up** row action for the super admin |
| `routeTree.gen.ts` | Regenerated by the router plugin |

### Redemption engine (`feature/bank-scoped-hmac-clients`)

| Change | Where |
| --- | --- |
| `hmac_clients.issuing_entity_id` (default `''`, unrestricted) | entity, repository, `hmacclient.Service` |
| `POST /hmac-clients` accepts `issuing_entity_id`; `PATCH /hmac-clients/:client_id` accepts `name`, `is_active` and `issuing_entity_id` (only fields sent change) | DTOs, handler |
| `/redeem`: a bound client may only issue its issuing entity's products. Others fail as `STAT0002 "product not available for this client"`. Pool claims are filtered by issuer. | `transactionrequest.Service.Redeem`, `ClaimAvailableByProductType` |
| `/redeem/resolve/:code`: other issuers' codes resolve to `{"kind":"none"}` for a bound client | `ResolveProductCode` |
| `transaction_requests.issuing_entity_id` and `transactions.issuing_entity_id` recorded from the client mapping (never the body), on success and failure | entities, repositories, DTOs |
| Pool claim skips soft-deleted vouchers (`deleted_at IS NULL`); this was a pre-existing bug | `product_repos.go` |
| HMACAuth no longer logs the raw secret, the incoming or expected signature, or the canonical string | `middleware/hmac.go` |

Unbound clients, such as the existing spin-and-win partner, behave exactly as before.

## 4. Authentication, authorization and tenant isolation

- **Who may issue:** users whose account type is Bank, who belong to a Bank organisation, whose account is Active, and who hold `rewards:create`. The seeded Bank role has `rewards` View + Issue. Super admins and merchant users are refused issuing in the service, not only in the UI.
- **Which bank:** always `User.OrganisationId`, loaded from the database on each request. A user belongs to exactly one organisation, fixed at creation, so there is no active-bank switch to validate.
- **Credential selection:** happens only after the bank is known. It loads that bank's `RewardIntegration` and refuses if it's missing, turned off, or its secret reference has no value on this server. It never falls back to another bank or a default.
- **Engine client ids are unique per bank:** checked in the service, plus a unique index on `RewardIntegrations.EngineClientId`.
- **History:** bank users always get their own bank's records, whatever filter they send. Another bank's issuance id returns 404. The super admin sees all banks or filters by one. Merchant users get 403.
- **Rewards permission area:** has `AllowedForMerchants = false`, so the Roles page can't grant it to a merchant role.
- **Engine side:** the calling bank is derived from the authenticated `X-Client-ID` → `issuing_entity_id` mapping. A body field can't change it.
- **SessionGate still applies:** a session that must change its password or set up 2FA can't reach these endpoints.
- **Audit:** each issuance writes an `AuditLogs` row. Actions are `reward.issued`, `reward.issue_failed` and `reward.issue_unknown`. Details hold the bank id, product code, status, engine client id, engine request id and correlation id (the ASP.NET `TraceIdentifier`). Saving an integration writes `reward_integration.saved`. No secrets, signatures or full phone numbers are logged or audited.

### Transaction integrity

- **Idempotency:** the dashboard sends an `idempotencyKey` per attempt, with a unique index on `(TenantId, IdempotencyKey)`. Resending the same key returns the first result. A key reused for a different reward or user gets 409.
  - The form reuses the key when the same details are resubmitted after a lost answer, and creates a new key after a definite answer or when the details change.
- **No automatic retries:** the engine is called once. React Query mutations have `retry: false`, and the backend never retries.
- **Saved before sending:** the issuance is saved as `Pending` before the engine call, then updated. The call isn't cancelled if the user leaves the page.
- **How engine responses map:**

  | Engine response | Recorded as |
  | --- | --- |
  | HTTP 201 + `STAT0000` | Succeeded |
  | HTTP 201 + `STAT0002` | Failed (with the engine's reason) |
  | HTTP 4xx | Failed: nothing was issued |
  | 5xx, timeout, network error, or unreadable 201 | Unknown: "don't issue it again until it has been checked". Never retried. |
- **Shown only after the answer:** nothing is shown as issued until the backend answers. A Pending result is polled every 3 s.

## 5. HMAC credential configuration and provisioning

### Chosen secret store, and why

The merchant repository has no container, cloud or orchestration files, and no cloud SDK. Configuration comes from `appsettings.json`, environment variables and, locally, .NET user secrets. Nothing shows Azure Key Vault, AWS Secrets Manager or HashiCorp Vault, so none was assumed.

The backend already protects 2FA secrets the same way: AES-256-GCM in the database, with the key in configuration (`TwoFactor:EncryptionKey`). Bank engine secrets now follow that pattern, with their own key:

- **Where:** table `RewardEngineSecrets`, apart from `RewardIntegrations`. Each row holds the bank id, a reference (`rs-<32 hex>`, made by the server), a key id (a hash prefix, not the key), and `nonce | ciphertext | tag`.
- **Key:** `RewardEngine:SecretEncryptionKey`, 32 random bytes in base64, held **outside the database**. It is not the 2FA or JWT key.
- **Binding:** the bank id and reference are the AES-GCM associated data. A ciphertext copied onto another bank's row, or under another reference, won't decrypt. Every lookup also filters on the caller's bank.
- **`RewardIntegrations`** holds only the reference and `SecretUpdatedAt`: never the secret and never a ciphertext.
- **Abstraction:** `IRewardSecretStore` (`SaveAsync`, `GetAsync`, `DeleteAsync`, all per bank). If the deployment later gets a managed vault, add an implementation of this interface for it; nothing else changes.

**Decision for the platform owner.** This choice was made from what the repository shows. If production runs where a managed secret manager is available (Key Vault, Secrets Manager, Vault, or GCP Secret Manager), it is the stronger option: access policies, per-read audit, and no key to guard in app configuration. If so, say which one and an implementation of `IRewardSecretStore` can be added. Until then, the encrypted store is the supported provider.

**Trade-offs of the encrypted store**

- Anyone with **both** a database copy and the encryption key can read every bank secret. Keep the key only in the server's protected environment, never in backups of the database or in the repository.
- Lose the key and every stored secret is unreadable. Banks must then be given new engine secrets, as with the 2FA key. Back the key up separately from the database.
- The key is read at startup. Changing it needs a restart, but adding banks or secrets never does.
- .NET strings can't be wiped, so a secret stays in server memory until garbage collection. Encryption buffers are zeroed.

### Configuration (merchant backend), once per server

| Setting | Example | Notes |
| --- | --- | --- |
| `RewardEngine__BaseUrl` | `https://redeem.example.com` | Engine origin. Empty: rewards are off (503 `rewards_unavailable`). |
| `RewardEngine__TimeoutSeconds` | `20` | Default 20 |
| `RewardEngine__SecretEncryptionKey` | output of `openssl rand -base64 32` | **Required to save secrets from the dashboard.** If empty, the panel says the server can't save secrets, and saving one returns 503 `secret_storage_unavailable`. If invalid, startup fails without echoing it. |
| `RewardEngine__PreviousSecretEncryptionKeys__0` | old key | Only while rotating the encryption key (below) |
| `RewardEngine__Secrets__<reference>` | | **Legacy only.** Read for integrations whose reference isn't `rs-…`. Not needed for any new bank. |

**Provisioning the key securely**

- Generate it on a trusted machine: `openssl rand -base64 32`. Set it as an environment variable through the host's protected mechanism, for example a systemd `EnvironmentFile` readable only by the service user, the container platform's secret store, or the CI/CD secret variables. Locally, use `dotnet user-secrets set "RewardEngine:SecretEncryptionKey" "<key>"`.
- **Never** put it in `appsettings*.json`, git, the database, its backups, or any `VITE_` variable.
- Store a backup copy in the team's password manager or vault, separate from database backups.
- If several API instances run, they must all have the same key.

### Super Admin workflow: adding a bank

1. **Engine:** make sure the bank exists as an issuing entity, and note its `id`. Its reward products must have that `issuing_entity_id`.
2. **Engine:** create a client bound to the bank: `POST /api/v1/hmac-clients {"client_id":"merchant-nabil-2026-11","name":"Merchant dashboard – Nabil","issuing_entity_id":"<id>"}`. The response shows the secret once.
3. **Dashboard (Super Admin):** Issuing banks → the bank's menu → **Rewards set-up**:
   - **Engine client ID:** `merchant-nabil-2026-11`. This is the client's ID, not the secret. A 64-hex value is refused here as a probable pasted secret.
   - **Engine secret:** paste the secret from step 2. It is a password field, cleared from the form once sent, and never shown again.
   - Issuing on, add the rewards (engine product code + display name), and save.
   - The server checks the client ID, secret and every available code with the engine before saving. A wrong secret, an unknown code, or another bank's code is refused, with the error under that field.
   - Whether a reward is a payout (asks for the customer's mobile number) or a voucher comes from the engine. The panel shows it after saving; there is no checkbox for it any more.
4. The panel shows **Configured**. There is no restart and no configuration change. A bank user can issue at once.

### Replacing (rotating) a bank's secret

In Rewards set-up, turn on **Replace the saved secret**, paste the new secret, and save. Leaving it off keeps the saved secret, whatever else is changed.

On the server, replacement is ordered so that a failure never leaves the bank half-configured:

1. The new secret is saved under a **new** reference. The current one is untouched.
2. The integration is switched to the new reference in one database save.
3. Only then is the old secret deleted.

If step 1 fails, nothing changes. If step 2 fails, the new secret is deleted and the bank keeps working with the old one. If step 3 fails, an unused, encrypted row is left behind and a warning is logged. Audit entries: `reward_integration.saved` (with `secretReplaced`) and `reward_integration.secret_set` or `reward_integration.secret_replaced` (references only).

The new secret is used from the next issuance. Avoid downtime on the engine side as before:

- **New client (recommended):** create a new engine client for the same issuing entity. In Rewards set-up, change the client ID and replace the secret in one save. Then deactivate the old client: `PATCH /api/v1/hmac-clients/<old> {"is_active":false}`.
- **Same client:** the engine's `/rotate` replaces its secret immediately. Paste the new one into the dashboard straight away; issues fail with "credentials not accepted" in between.

### Rotating the encryption key itself

1. Generate a new key. Set it as `RewardEngine__SecretEncryptionKey`, and move the old one to `RewardEngine__PreviousSecretEncryptionKeys__0`. Restart.
2. Existing secrets still decrypt with the previous key. Each bank's secret is re-encrypted with the new key the next time it is replaced in the dashboard. There is no bulk re-encrypt command yet.
3. Remove the previous key only after every bank's secret has been replaced. Before that, check `SELECT "KeyId", count(*) FROM "RewardEngineSecrets" GROUP BY 1`.

### Existing configuration-based references (rollout)

1. Deploy this branch. The migration runs at startup. Set `RewardEngine__SecretEncryptionKey` first, so secrets can be saved.
2. Existing integrations keep working: references that don't start with `rs-` are still read from `RewardEngine:Secrets:<reference>`. The panel shows "Kept in the server's configuration (older set-up)".
3. For each such bank, open Rewards set-up, choose **Replace the saved secret**, paste the same secret (or a new one), and save. The reference becomes `rs-…`.
4. Then remove that bank's `RewardEngine__Secrets__<reference>` variable at the next convenient restart. A reference never falls back from the store to configuration or the other way round.
5. When no `RewardIntegrations.SecretReference` is left without the `rs-` prefix, no `RewardEngine__Secrets__*` variables are needed.
6. **Local SCB set-up (`HANDOFF-PLATFORM.md`):** replace its secret through the panel once, then drop the user-secret.

### Disabling a bank

- **Immediately, in the dashboard:** Rewards set-up → turn **Issuing on** off. Issuing stops; history stays.
- **At the engine:** `PATCH /api/v1/hmac-clients/<client_id> {"is_active":false}` rejects every request signed with that client, even if the secret leaked.
- If a secret may have leaked, do both, then follow the replacement steps.

### Other notes

- The signed path is the URL path the backend sends (`/api/v1/redeem`). If a proxy in front of the engine rewrites paths, signatures won't match.
- Server clocks must agree within 5 minutes.

## 6. Database migrations and configuration changes

- **Merchant:** migration `20261129160000_AddRewardIssuing` creates:
  - `RewardIntegrations`: unique on `TenantId` and on `EngineClientId`
  - `RewardProducts`: unique on `(TenantId, Code)`
  - `RewardIssuances`: unique on `(TenantId, IdempotencyKey)`, plus an index on `(TenantId, CreatedAt)`
- **Merchant:** migration `20261130152738_AddRewardEngineSecretStore` (generated by `dotnet ef`) creates:
  - `RewardEngineSecrets`: unique on `(TenantId, Reference)`
  - nullable `RewardIntegrations.SecretUpdatedAt`

  No foreign keys, as with `AuditLogs`. Both are applied automatically at startup (`MigrateAsync`), and both were applied to PostgreSQL 16 here. Rollback: `Down` drops the table and column. Any secrets saved in the meantime are lost and would have to be re-entered.
- **Merchant configuration:** new `RewardEngine:SecretEncryptionKey` (optional `PreviousSecretEncryptionKeys`). `RewardEngine:Secrets` is removed from `appsettings.json` and is legacy only.
- **Merchant seed:** on startup, `SeedData` adds the `rewards` permission and grants it to the super admin (all) and the Bank role (View + Issue).
- **Engine:** GORM AutoMigrate adds `hmac_clients.issuing_entity_id` (default `''`), plus `transaction_requests.issuing_entity_id` and `transactions.issuing_entity_id` (indexed). Existing rows stay unrestricted.

## 7. Tests run and their results

All run on 2026-11-30 in this session.

| Check | Result |
| --- | --- |
| `dotnet build` (Backend) | Succeeds |
| `dotnet test` (Backend) | **311 / 311 pass.** Before this change: 281 / 282. `MeQueryTests.Bank_user_gets_their_bank_and_read_only_permissions` still expected bank users to have no `rewards:*` permissions, although the earlier rewards commit had granted them on purpose; its expectation was updated. 29 tests are new. |
| `dotnet ef migrations has-pending-model-changes` | No changes |
| Frontend `typecheck`, `lint`, `prettier --check .`, `build` | Pass (lint: 0 problems) |
| Frontend `vitest run` | **132 / 132 pass** (21 files; 7 new in `reward-integration-form.test.tsx`). The tests need `VITE_API_BASE_URL` set, for example from `.env.example`. |
| Running API on PostgreSQL 16 + `curl` | First set-up without a secret → 400 on `secret`. A 64-hex client ID → 400. Set-up with a secret → 200, `secretSource: "stored"`. An edit without a secret keeps the reference. Replacing it → a new reference, and the old row is deleted. |
| Leak check on the running API | Both test secrets were searched for in every API response, a full `pg_dump --data-only`, the Serilog file log and console output: **0 matches**. |
| Issuance through a fake engine checking HMAC | Signed with the replaced secret → `signature_valid=True`, issuance `succeeded`. After the stored secret was deleted → 503 "set-up is incomplete", no request to the engine, and the panel shows `secretAvailable: false`. |
| Engine `go build`, `go vet`, `go test ./...` | Pass (Go 1.25.14) |
| Task 4 (rewards checked with the engine on save) | `dotnet test` **323/323** (12 new); frontend vitest **134/134** (2 new), typecheck, lint, prettier and build pass. Against the real engine: **22/22** end-to-end checks. The browser run of the Issue form and set-up passes. See `HANDOFF-PLATFORM.md` section 3b. |
| Merchant → real engine end to end | 16/16 checks pass (`HANDOFF-PLATFORM.md` section 7) |
| Browser run of set-up and issuing | Passes; no page errors |

New backend tests (`Rewards/RewardServiceTests.cs`, `Rewards/RewardSecretStoreTests.cs`) map to the requirements as follows:

1. **Save stores through the store and persists only a reference:** `Setting_up_a_new_bank_stores_the_secret_and_keeps_only_its_reference`, and `Setting_up_a_bank_persists_only_a_reference_and_an_encrypted_secret`. The second searches the raw SQLite tables, including the `AuditLogs` table.
2. **Reading never returns the secret:** `Reading_the_integration_never_returns_the_secret`, `The_admin_view_says_whether_the_secret_exists_but_never_returns_it`
3. **Editing other fields keeps the secret:** `Editing_other_fields_keeps_the_saved_secret`, `Saving_without_a_secret_keeps_the_existing_one`
4. **A replaced secret is used for signing:** `Replacing_the_secret_signs_later_requests_with_the_new_one_and_removes_the_old`, and `A_replaced_secret_is_used_for_signing_and_the_old_one_is_deleted`. The second goes through the real `RewardEngineClient` and recomputes `X-Signature`.
5. **Missing or unavailable secret, no fallback:** `A_missing_secret_stops_issuing_and_never_falls_back_to_another_bank`, `An_unreadable_secret_store_stops_issuing_without_a_fallback`, `A_secret_under_an_unknown_key_is_unavailable…`, `A_legacy_configuration_reference_still_resolves_but_a_stored_one_never_falls_back_to_configuration`
6. **Bank isolation:** `One_bank_cannot_read_or_delete_another_banks_secret`, `A_ciphertext_copied_to_another_bank_does_not_decrypt`, `A_bank_pointed_at_another_banks_secret_reference_cannot_use_it`, `Replacing_one_banks_secret_never_touches_another_banks`, `Only_the_super_admin_can_change_an_integration`
7. **No secret in logs, audit, responses or errors:** `Secrets_never_appear_in_audit_entries_logs_or_responses`, `Validation_messages_never_repeat_the_secret`, `Without_an_encryption_key_secrets_cannot_be_saved_and_nothing_changes`, `An_invalid_encryption_key_is_refused_without_repeating_it`
8. **Safe replacement:** `A_failed_switch_over_leaves_the_old_secret_in_place_and_no_new_copy` (real EF and SQLite), `A_secret_that_cant_be_stored_changes_nothing`, `The_first_set_up_needs_a_secret`, and key rotation in `After_rotating_the_encryption_key_the_previous_key_still_reads_old_secrets`

The existing issuance, idempotency, permission, signature and engine-client tests are unchanged apart from the fake secret store, and pass.

## 8. Unresolved questions, risks and blockers

1. **Real Khalti not exercised.** Everything up to Khalti was run against the real engine; Khalti itself was a local stand-in. Issue one small real top-up before go-live.
2. **All bank users can issue.** The Bank role is a single locked role with View + Issue. If some bank staff should only view history, a bank viewer role (or making bank roles editable) is needed. Decide before go-live.
3. **Unknown outcomes need manual reconciliation.** There is no screen to resolve an `Unknown` issuance. Find it in the engine by `customer_ref` = the issuance id (the engine's transaction-request list shows `customer_ref`). Then fix the record in the database, or add an admin "mark as" action later.
4. **Engine idempotency is still per-nonce only.** The dashboard's keys stop double issuing through the dashboard. Another integration retrying with a new nonce could still pay twice; that is engine-wide, not part of this change.
5. **The engine nonce store is in memory**, which matters with several engine replicas. This is pre-existing.
6. **Voucher codes are stored and shown** to the issuing bank, so they can be handed to the customer. They are sensitive: they are visible only to the same bank and the super admin.
7. **Issuing-entity mapping is assumed.** A bank in the dashboard corresponds to one engine issuing entity, and its reward products carry that issuing entity. Confirm the engine data is set up this way.
8. **Live engine compatibility:** confirmed against the engine branch `feature/bank-scoped-hmac-clients`. Against engine `main`, clients can't be bound to a bank, so isolation would rest on the merchant side alone.
9. **Visual check:** done on desktop width only (1280 px). Not checked on phone width.
10. **Secret provider decision.** The encrypted database store (section 5) was chosen because no managed secret manager appears in the repository. If production has one, confirm which, and an `IRewardSecretStore` implementation for it can replace the encrypted store.
11. **Encryption key custody.** Anyone with both a database copy and `RewardEngine:SecretEncryptionKey` can read all bank secrets. Keep the key out of database backups and back it up separately. Losing it means re-entering every bank's secret.
12. **Key rotation is gradual.** Secrets are re-encrypted with a new key only when they are replaced. There is no bulk re-encrypt command.
13. **Legacy configuration references still work** until each one is replaced (section 5, rollout). They can't be created from the dashboard any more.
14. **Browser-side limits.** The secret travels once over HTTPS in the PUT body. It is held in the form only until submission, then cleared, and the mutation isn't cached. Browser extensions or password managers on the admin's machine are outside the app's control (autofill hints are disabled).

## 9. Related documents

- Redemption Platform overview and open issues: `HANDOFF.md` and `docs/TECHNICAL_DOCUMENTATION.md` on the engine branch `feature/bank-scoped-hmac-clients`.
- Lending is unchanged; see the existing Frontend README.
