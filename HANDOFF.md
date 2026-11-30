# HANDOFF — Multi-bank reward issuance (merchant dashboard)

Last updated: 2026-11-30. Branch `redemption-engine`, cut from `lending` at `640970a`; it holds the work first pushed as `feature/redemption-portal` (identical code). Kept separate on purpose: **do not merge it into `lending`** (or `main`).

Companion engine change: `fintara-net/redeemption-engine`, branch `feature/bank-scoped-hmac-clients` (cut from `main` at `44fc616`). Both are needed.

## 1. Summary

Bank users can now issue rewards from the merchant dashboard. Each request goes:

`React dashboard → .NET backend → HMAC-signed POST /api/v1/redeem → redemption engine`

- The browser never sees an HMAC secret, client id or signature.
- The backend reads the caller's bank from their account in the database (`User.Type == Bank`, `User.OrganisationId`). Nothing the browser sends decides the bank, role or credentials.
- It then loads that bank's `RewardIntegration` (engine client id + secret *reference*). The secret comes from server configuration, and the request is signed.
- In the engine, each bank's HMAC client is bound to the bank's issuing entity. The engine derives the bank from the authenticated client, refuses other banks' products, and stamps the issuing entity on every request and ledger row.
- Every attempt is stored in `RewardIssuances` (success, failure, unknown) and written to the audit log.

Only issuing is implemented. There is no customer-presented voucher redemption flow, as instructed.

## 2. What was verified, and what was not

The network in this session blocked `api.nuget.org` and `proxy.golang.org`. Treat everything marked **not verified** as untested until it has been built in an environment that can reach those hosts.

| Area | Status | How |
| --- | --- | --- |
| Frontend | **Verified** | `npm run build`, `npm run typecheck`, `npm run lint`, `prettier --check .`, `vitest run`: 20 files, **125 tests pass** (11 new) |
| .NET Domain project | **Verified** | `dotnet build` (no NuGet dependencies) |
| .NET rewards logic: `RewardService`, `RewardIntegrationService`, `EngineSignature`, `RewardEngineClient`, `ConfigurationRewardSecretStore`, permission grants | **Compiled and tested in a scratch project** | The real source files and the real xUnit test files were compiled against the ASP.NET shared framework with a minimal xUnit stand-in. **49 tests pass.** |
| .NET validators (FluentValidation), `EfRewardStore`, EF configurations, the migration, controllers, DI registration | **Not verified** | These need NuGet packages. The migration and snapshot were hand-written in EF's generated format, because `dotnet ef` couldn't run. |
| Full .NET solution build and `dotnet test` | **Not run** | NuGet blocked |
| Engine (Go) | **Not compiled** | `gofmt -e` syntax check only. Unit tests written in `client_scope_test.go` but not run. |
| End to end (dashboard → backend → engine) | **Not run** | No running engine or database here |
| Lending regression | Frontend lending tests pass | Backend lending tests not run (NuGet) |

**First thing to do with network access:**

```bash
cd Backend && dotnet build && dotnet test
cd Backend/src/Infrastructure && dotnet ef migrations has-pending-model-changes   # must print no changes
cd redeemption-engine && go build ./... && go vet ./... && go test ./...
```

If `has-pending-model-changes` reports changes, the hand-written snapshot is off. Delete `20261129160000_AddRewardIssuing*` and the snapshot edits, then run `dotnet ef migrations add AddRewardIssuing`.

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
| `src/Infrastructure/Rewards/ConfigurationRewardSecretStore.cs` | New. Reads `RewardEngine:Secrets:<reference>` |
| `src/Infrastructure/Persistence/EfRewardStore.cs`, `Configurations/RewardConfigurations.cs`, `AppDbContext.cs` | New store, tables and indexes |
| `src/Infrastructure/Migrations/20261129160000_AddRewardIssuing*.cs`, `AppDbContextModelSnapshot.cs` | New migration (hand-written; see section 2) |
| `src/Infrastructure/DependencyInjection.cs` | Registers the store, secret store and engine `HttpClient` |
| `src/WebApi/Controllers/RewardsController.cs` | New. `RewardsController` and `RewardIntegrationsController`. |
| `src/WebApi/Controllers/DashboardControllerBase.cs` | `RewardsUnavailableException` → 503 `{ message, code: "rewards_unavailable" }` |
| `src/WebApi/RateLimiting/RateLimitPolicies.cs` | `reward-issue`: 30 per IP per minute |
| `src/WebApi/SeedData.cs` | Bank role description mentions rewards (new installs only) |
| `src/WebApi/appsettings.json` | `RewardEngine` section (no secrets) |
| `tests/PermissionApp.Tests/Rewards/*` | New tests (section 7) |

### Merchant backend endpoints (all under `/api/v1`, JWT required)

| Method & path | Permission | Who | Notes |
| --- | --- | --- | --- |
| `GET /rewards/catalog` | `rewards` Create | Bank users | The caller's bank's active rewards, plus `canIssue` and the reason when it can't |
| `POST /rewards/issuances` | `rewards` Create | Bank users | Body: `{ idempotencyKey, productCode, mobileNumber?, customerReference? }`. Returns the issuance. A failed redemption is still 200, with `status: "failed"`. |
| `GET /rewards/issuances?status&q&page&pageSize&bank` | `rewards` Read | Bank users: own bank only. Super admin: all banks, or one via `bank`. | `bank` is ignored for bank users |
| `GET /rewards/issuances/{id}` | `rewards` Read | As above | Another bank's id → 404 |
| `GET /issuing-banks/{bankId}/reward-integration` | `issuing_banks` Read | Super admin | Returns client id, secret *reference*, `secretAvailable`, on/off, rewards. Never the secret. |
| `PUT /issuing-banks/{bankId}/reward-integration` | `issuing_banks` Update | Super admin | Body: `{ engineClientId, secretReference, isActive, products: [{ code, name, requiresMobileNumber, isActive }] }`. The list replaces the catalogue; left-out rewards are switched off, not deleted. |

### Frontend (`Frontend/src/`)

| File | Change |
| --- | --- |
| `features/rewards/*` | New: schemas, API hooks, attempt-key helper, issue form, result and details, history table, rewards set-up form and panel, tests |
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

### Configuration (merchant backend)

| Setting | Example | Notes |
| --- | --- | --- |
| `RewardEngine__BaseUrl` | `https://redeem.example.com` | Engine origin. Empty: rewards are off (503 `rewards_unavailable`). |
| `RewardEngine__TimeoutSeconds` | `20` | Default 20 |
| `RewardEngine__Secrets__<reference>` | `RewardEngine__Secrets__nabil-2026-11=<secret>` | One per bank credential. Set as an environment variable or through a secret manager that feeds .NET configuration. **Never** in `appsettings*.json`, the database, git, or any `VITE_` variable. |

- The database stores only the *reference* name. References may use only letters, digits, `-` and `_` (at most 64), so a reference can't read another setting.
- Environment variables are read at startup, so **restart the backend after adding a secret.**
- The signed path is the URL path the backend sends (`/api/v1/redeem`). If a proxy in front of the engine rewrites paths (for example strips a prefix), signatures won't match. Point `BaseUrl` at an origin where the engine sees `/api/v1/redeem`.
- Server clocks must agree within 5 minutes, because the engine rejects timestamps outside that window.

### Provisioning a bank

1. **Engine:** make sure the bank exists as an issuing entity, and note its `id`. Its reward products (payout products and/or voucher pool heads plus vouchers) must have that `issuing_entity_id`.
2. **Engine:** create a client bound to the bank:
   `POST /api/v1/hmac-clients {"client_id":"merchant-nabil-2026-11","name":"Merchant dashboard – Nabil","issuing_entity_id":"<id>"}`
   The response shows the secret once.
3. **Merchant server:** set `RewardEngine__Secrets__nabil-2026-11=<secret>` in the protected deployment configuration, then restart.
4. **Dashboard (super admin):** go to Issuing banks → the bank's menu → **Rewards set-up**:
   - Engine client ID: `merchant-nabil-2026-11`
   - Secret reference: `nabil-2026-11`
   - Issuing on.
   - Add each reward's engine product code and name, and tick "Payout to a mobile number" for Khalti top-ups.
   - Save. The panel shows whether the server has the secret.
5. **Check:** a bank user opens Rewards → Issue reward and issues a test reward.

### Rotating a bank's secret without downtime

The engine keeps one secret per client, and `POST /hmac-clients/:id/rotate` replaces it immediately, which would break issuing until the dashboard catches up. Instead:

1. Create a **new** engine client for the same issuing entity (for example `merchant-nabil-2027-01`). Both clients now work.
2. Add `RewardEngine__Secrets__nabil-2027-01` on the merchant server, then restart.
3. In Rewards set-up, change the client ID and secret reference to the new ones, then save. This takes effect on the next request.
4. Deactivate the old client in the engine: `PATCH /api/v1/hmac-clients/merchant-nabil-2026-11 {"is_active":false}`. Later, delete it and remove the old variable.

History is unaffected, because the engine records the bank's issuing entity on each transaction.

### Disabling a bank

- **Immediately, in the dashboard:** Rewards set-up → turn **Issuing on** off. Issuing stops; history stays.
- **At the engine:** `PATCH /api/v1/hmac-clients/<client_id> {"is_active":false}` rejects every request signed with that client, even if the secret leaked.
- If a secret may have leaked, do both, then follow the rotation steps.

## 6. Database migrations and configuration changes

- **Merchant:** migration `20261129160000_AddRewardIssuing` creates:
  - `RewardIntegrations`: unique on `TenantId` and on `EngineClientId`
  - `RewardProducts`: unique on `(TenantId, Code)`
  - `RewardIssuances`: unique on `(TenantId, IdempotencyKey)`, plus an index on `(TenantId, CreatedAt)`

  No foreign keys, as with `AuditLogs`. It is applied automatically at startup (`MigrateAsync`).
- **Merchant seed:** on startup, `SeedData` adds the `rewards` permission and grants it to the super admin (all) and the Bank role (View + Issue).
- **Engine:** GORM AutoMigrate adds `hmac_clients.issuing_entity_id` (default `''`), plus `transaction_requests.issuing_entity_id` and `transactions.issuing_entity_id` (indexed). Existing rows stay unrestricted.

## 7. Tests run and their results

| Suite | Result |
| --- | --- |
| Frontend `vitest run` | 125 / 125 pass (20 files). New: `attempt.test.ts` (key reuse) and `issue-reward-form.test.tsx`, which covers: mobile number required for top-ups; same key reused after a lost answer, so it can't issue twice; new key after a definite answer; failed results passed on as failed; unavailable message shown. |
| Frontend build, typecheck, lint, prettier | Pass |
| .NET rewards tests (scratch build, real sources and tests) | 49 / 49 pass: `EngineSignatureTests`, `RewardEngineClientTests`, `RewardServiceTests`, `RewardConfigurationTests` |
| .NET full `dotnet test` | **Not run** (NuGet blocked) |
| Engine `go test` (`client_scope_test.go`: bound client can't issue another issuer's product; issuer recorded on request and ledger; pool claim filtered by issuer; unbound partner unchanged; resolve hides other issuers' codes) | **Not run** (Go module proxy blocked) |

The signature test vectors were computed independently with Python's `hmac` and `hashlib`, from the engine's documented canonical string.

## 8. Unresolved questions, risks and blockers

1. **Build and run everything in a networked environment** (section 2) before review sign-off. The .NET migration, EF store, controllers, validators and the Go engine changes are unverified.
2. **All bank users can issue.** The Bank role is a single locked role with View + Issue. If some bank staff should only view history, a bank viewer role (or making bank roles editable) is needed. Decide before go-live.
3. **Unknown outcomes need manual reconciliation.** There is no screen to resolve an `Unknown` issuance. Find it in the engine by `customer_ref` = the issuance id (the engine's transaction-request list shows `customer_ref`). Then fix the record in the database, or add an admin "mark as" action later.
4. **Engine idempotency is still per-nonce only.** The dashboard's keys stop double issuing through the dashboard. Another integration retrying with a new nonce could still pay twice; that is engine-wide, not part of this change.
5. **The engine nonce store is in memory**, which matters with several engine replicas. This is pre-existing.
6. **Voucher codes are stored and shown** to the issuing bank, so they can be handed to the customer. They are sensitive: they are visible only to the same bank and the super admin.
7. **Issuing-entity mapping is assumed.** A bank in the dashboard corresponds to one engine issuing entity, and its reward products carry that issuing entity. Confirm the engine data is set up this way.
8. **Live engine compatibility is unconfirmed.** The engine's `/redeem` contract was read from its code at `44fc616`. It was not exercised against a running engine.
9. **No visual check.** The new pages were not opened in a browser against a running backend.

## 9. Related documents

- Redemption Platform overview and open issues: `HANDOFF.md` and `docs/TECHNICAL_DOCUMENTATION.md` on the engine branch `feature/bank-scoped-hmac-clients`.
- Lending is unchanged; see the existing Frontend README.
