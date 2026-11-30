# HANDOFF — Fintara Redemption Platform + Merchant Dashboard Reward Issuing

Complete context for another AI assistant or developer picking up this work. It covers three repositories and what has been done in each, where the code lives, how to run it locally, the current state, and what is left.

Last updated: 2026-11-30, after task 4 (merchant set-up now checks rewards with the engine; fixes "recipient_number is required"). The same file is kept as `HANDOFF-PLATFORM.md` on the merchant branch and `HANDOFF.md` on the engine branch. The task log is in section 11.

---

## 0. TL;DR

- **Redemption engine** (Go): redeems prizes for partner systems over an HMAC-signed API. It either sends a Khalti mobile top-up or returns a voucher code.
- **Redemption dashboard** (React): admin UI for the engine.
- **Merchant dashboard** (React + .NET): a separate app for banks and merchants.

New work lets **bank users issue rewards from the merchant dashboard**. The request flow is:

`React → .NET backend → HMAC-signed POST /api/v1/redeem → engine`

Each bank uses its own engine client and secret. The Super Admin enters the secret in the merchant dashboard; the server stores it encrypted.

The new code is on:
- merchant branch **`redemption-engine`** (not to be merged into `lending`)
- engine branch **`feature/bank-scoped-hmac-clients`** (draft PR #10)

**Verified end to end** against the real Go engine, with Khalti replaced by a local stand-in (section 7). Still open: a run against real Khalti, and the product decisions in section 9.

**Current blocker for the user:** SCB's rewards set-up in the merchant dashboard was misconfigured. The fix is in section 8.

---

## 1. Repositories and branches

| Repo | Role | Stack | Branches that matter |
| --- | --- | --- | --- |
| `fintara-net/redeemption-engine` (double "e") | Redemption backend | Go 1.25, Gin, GORM, PostgreSQL, zap | `main` @ `44fc616` (live code). `feature/bank-scoped-hmac-clients`: new work, **draft PR #10**. It builds, vets and passes its tests with Go 1.25, and was run end to end with the merchant backend. |
| `fintara-net/redemption-dashboard` | Engine admin UI ("Redemption Ledger") | React 19, Vite 8, Tailwind 4 | `main` @ `4df5471`. Includes `docs/TECHNICAL_DOCUMENTATION.md` (PR #3, merged). |
| `fintara-net/merchant` | Merchant/bank dashboard, with existing Digital Lending | React 19 + TanStack Router/Query, zod, Tailwind; .NET 10 (Clean Architecture: Domain, Application, Infrastructure, WebApi), EF Core + PostgreSQL | `lending` @ `640970a`: untouched. **`redemption-engine` @ `5496637` or later: all reward-issuing work; the user wants it kept separate, not merged into `lending`.** `feature/redemption-portal` @ `9c22611`: same code, older; draft PR #2 targets `lending` and should probably be closed. `main` and `merchant` are not involved. |

Docs in the repos:
- Engine branch: `HANDOFF.md`, `docs/TECHNICAL_DOCUMENTATION.md`
- Merchant branch: `HANDOFF.md` (merchant-specific)
- Dashboard `main`: `docs/TECHNICAL_DOCUMENTATION.md`
- This file supersedes them as the single overall context.

---

## 2. Redemption engine (as on `main`)

### Purpose

A partner calls `POST /api/v1/redeem` with a `product_code`. The product's flags decide what happens:

| Kind | Flags | Result |
| --- | --- | --- |
| Payout | `requires_payout=true` | Khalti top-up of `actual_value` to `recipient_number`. Reusable; not deactivated. |
| Single voucher | `requires_payout=false`, `redemption_entity_id` set | Returns its own code once, then deactivates it atomically |
| Pool head | `is_pool_head=true` | Claims one active, unexpired voucher of the same `product_type_id` (`FOR UPDATE SKIP LOCKED`) and returns its code |

Every attempt writes a `transaction_requests` row (`STAT0000` success, `STAT0002` failed + `reason`) and a `transactions` ledger row.

**A failed redemption still returns HTTP 201**; read `status`.

### Code layout

| Path | Contents |
| --- | --- |
| `cmd/api/main.go` | Wiring, startup migrations, seeding |
| `internal/domain` | Entities |
| `internal/application/<aggregate>` | Services |
| `internal/infrastructure` | GORM repos, Khalti client, JWT/HMAC/bcrypt, config |
| `internal/interfaces/http` | Router, middleware, handlers, DTOs |
| `pkg/response` | JSON errors, pagination, role scoping |

### Domain

- Product type, issuing entity (the company that issues products), redemption entity (where a voucher is claimed; also scopes BANK/MERCHANT users), product.
- TransactionRequest, Transaction.
- User (roles SUPERADMIN, BANK, MERCHANT), RefreshToken.
- HMACClient: `client_id`, `name`, plaintext `secret`, `is_active`.
- IDs are strings. Soft delete via `deleted_at`, with partial unique indexes.

### Partner HMAC signing (the contract the merchant backend implements)

Headers:

| Header | Value |
| --- | --- |
| `X-Client-ID` | The client's id |
| `X-Timestamp` | Unix **seconds**, ±5 min of server time |
| `X-Nonce` | Unique per client |
| `X-Signature` | See below |

`X-Signature` is lowercase hex HMAC-SHA256, keyed with the secret, over:

`client_id + timestamp + nonce + METHOD + path + hex(sha256(raw_body))`

- No separators between the fields.
- `path` excludes the query string, e.g. `/api/v1/redeem`.

Body of `/redeem`:

```json
{
  "product_code": "...",
  "recipient_number": "...",
  "delivery_channel": "...",
  "customer_ref": "..."
}
```

Response:

```json
{
  "request_id": "...",
  "status": "STAT0000",
  "code": "...",
  "expires_at": "...",
  "transaction": { "id": "...", "amount": 100 },
  "reason": "...",
  "warning": "..."
}
```

Engine secrets are 64 lowercase hex characters. Nonces are stored in process memory.

### Admin API (JWT; `/api/v1`)

- `/auth/login`, `/auth/refresh`, `/auth/me`
- `/users`, `/product-types`, `/issuing-entities`, `/redemption-entities`, `/products` (+ `/import` xlsx)
- `/transactions`, `/transaction-requests`
- `/hmac-clients` (+ `/rotate`, `/secret`)

Pagination: `limit` (default 50, max 200) and `offset`. Errors: `{code, message}`.

### Engine issues found in review (on `main`)

| # | Severity | Issue | Status |
| --- | --- | --- | --- |
| 1 | **Critical** | HMAC middleware logs each client's **raw secret** (plus canonical string and signatures) to `logs/app.log` | Fixed on branch only |
| 2 | High | Pool claim SQL ignores `deleted_at`, so soft-deleted vouchers can be handed out | Fixed on branch only |
| 3 | High | Login/refresh ignore user status, so BLOCKED/INACTIVE users can log in | Open |
| 4 | High | Pooled voucher is consumed before the redemption-entity check, so it is lost on failure | Open |
| 5 | Medium | No engine-side idempotency: a retry with a new nonce pays twice | Open (merchant side mitigates its own calls) |
| 6 | Medium | Nonce store is in memory (lost on restart, not shared across replicas) | Open |
| 7 | Medium | Rate limit is global and hard-coded at 100/s; `RATE_LIMIT`/`RATE_BURST` ignored | Open |
| 8 | Medium | Real-looking secrets in `.env.example`; dashboard commits `.env` | Open |
| 10 | **High** | On databases created before multi-product-type issuing entities (`83739ae`), **creating any issuing entity fails**: `null value in column "product_offered" … violates not-null constraint`. Entities created the old way also show no product types. | **Fixed** on branch `fix/issuing-entity-legacy-product-offered` (from `main`) and on `feature/bank-scoped-hmac-clients`. Not yet in `main`. See section 3a. |
| 9 | Low | No `expires_at` in PATCH product; history pages only show 50 rows; Excel import skips token refresh; Dockerfile `EXPOSE 3001` vs `8080`; no CORS; stale dashboard README; almost no tests | Open |

---

## 3. Engine changes on `feature/bank-scoped-hmac-clients` (draft PR #10)

**Purpose:** make the engine itself enforce bank isolation for the merchant dashboard.

1. **Clients bound to an issuing entity.**
   - New column `hmac_clients.issuing_entity_id` (default `''` = unrestricted).
   - A bound client may only `/redeem` or `/resolve` its own issuer's products. Other products fail with `STAT0002 "product not available for this client"`, or resolve to `{"kind":"none"}`.
   - Pool claims are filtered by the issuer.
2. **Bank recorded on every row.** The client's issuing entity is stored on `transaction_requests.issuing_entity_id` and `transactions.issuing_entity_id`. It comes from the authenticated client mapping, never from the request body.
3. **Client API.**
   - `POST /hmac-clients` accepts `issuing_entity_id`.
   - `PATCH /hmac-clients/:client_id` accepts `name`, `is_active` and `issuing_entity_id` (only the fields sent change), so a client can be disabled without deleting it.
4. **Fixes:**
   - Pool claim adds `deleted_at IS NULL`.
   - HMACAuth no longer logs the secret, the signatures, or the canonical string.
5. **Tests:** `internal/application/transactionrequest/client_scope_test.go`.

Unbound clients (e.g. `spin-wheel-service`) behave exactly as before.

The engine dashboard (`redemption-dashboard`) has **no UI field** for `issuing_entity_id` yet. Set it with the API.

**Built and tested (2026-11-30)** with Go 1.25.14 (Ubuntu package `golang-1.25-go`): `go build ./...` and `go vet ./...` are clean, and `go test ./...` passes. That covers the 5 tests in `client_scope_test.go` and the logging tests. It also ran against PostgreSQL 16 for the end-to-end run in section 7.

---

## 3a. Fix: issuing entity creation on older engine databases (task 3)

**Symptom (reported from the engine dashboard):**

```
issuing_entity_repos.go:72 ERROR: null value in column "product_offered" of relation "issuing_entity" violates not-null constraint (SQLSTATE 23502)
POST /api/v1/issuing-entities → 500 "failed to create issuing entity"
```

**Cause:**
- Before commit `83739ae` (6 Sep 2026), an issuing entity had one product type, in `issuing_entity.product_offered` (`bigint NOT NULL`).
- `83739ae` moved product types to the `issuing_entity_product_types` join table and removed the field from the model.
- GORM AutoMigrate adds tables and columns but never drops or relaxes old ones. Any database created before that commit keeps the NOT NULL column, and every insert from the current code leaves it empty. Databases created after it never had the column, so they aren't affected. That is why the end-to-end run in section 7 didn't hit it.
- Second symptom of the same gap: entities created the old way show **no product types**, because their `product_offered` value was never copied into the join table.

**Fix:** `persistence.UpgradeLegacyIssuingEntitySchema`, called from `cmd/api/main.go` right after AutoMigrate. When `issuing_entity.product_offered` exists:
1. It copies `product_offered` into `issuing_entity_product_types`. This happens only for entities with no product types yet, so later edits are kept, and only when the product type still exists (not soft-deleted).
2. It makes `product_offered` nullable. **The column and its values are kept** for reference; nothing is deleted.

It runs in a transaction on every startup, is idempotent, and does nothing on a fresh database. When it copies rows it logs `issuing_entity legacy product types carried into issuing_entity_product_types {"rows": N}`.

**Where:**
- Branch `fix/issuing-entity-legacy-product-offered` (`646c0e8`), cut from `main`, so it can be merged on its own.
- The same commit is cherry-picked onto `feature/bank-scoped-hmac-clients` (`e4df21c`).

**How to apply it:**
- Pull the branch you run and restart the engine; nothing else is needed.
- **If you can't update yet:** run this once on the engine database. It is the same fix by hand:

```sql
BEGIN;
INSERT INTO issuing_entity_product_types (issuing_entity_model_id, product_type_model_id)
SELECT ie.id, ie.product_offered FROM issuing_entity ie
JOIN product_types pt ON pt.id = ie.product_offered AND pt.deleted_at IS NULL
WHERE ie.product_offered IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM issuing_entity_product_types j WHERE j.issuing_entity_model_id = ie.id)
ON CONFLICT DO NOTHING;
ALTER TABLE issuing_entity ALTER COLUMN product_offered DROP NOT NULL;
COMMIT;
```

- Optionally, once you've confirmed nothing reads it, drop the column: `ALTER TABLE issuing_entity DROP COLUMN product_offered;`

**Verified:**
- **Reproduced first.** I built a database with the pre-`83739ae` engine and created a bank the old way. Current `main` then gave the exact reported error (500), and the old bank showed no product types.
- **With the fix:** the fix branch and the feature branch each gave 201 on the same request, and the old bank got its product type back. A second startup changed nothing.
- Every run used a freshly rebuilt legacy database, with no leftover engine process.
- `go build ./...` and `go vet ./...` pass, and `go test ./...` passes on both branches.
- New test `internal/infrastructure/persistence/legacy_schema_test.go` checks four things: the legacy insert fails before the upgrade; the backfill copies only entities with no product types; deleted product types are skipped; a second run does nothing. It needs `TEST_DATABASE_URL` pointing at a throwaway Postgres database and skips without it.

**Not checked:** the redemption-dashboard UI itself (not cloned). The error you posted shows the dashboard's request was otherwise valid.

---

## 3b. Fix: "recipient_number is required" on Issue reward (task 4)

**Symptom:** an SCB user issued reward "Topup-200" (code `test`) and got **Failed: recipient_number is required**. The Issue form never asked for a mobile number.

**Cause:**
- In Rewards set-up, "Payout to a mobile number (Khalti top-up)" was a checkbox the Super Admin had to tick by hand.
- For `test`, which the engine treats as a payout product, it wasn't ticked. So the merchant didn't ask for or send `recipient_number`, and the engine refused the request.
- Nothing was paid; the Failed status was correct. Codes were also never checked against the engine, so a typo, another bank's code, or a wrong secret only showed up at the first issue.

**Fix (merchant, branch `redemption-engine`):**
- When the Super Admin saves with **Issuing on**, the backend asks the engine about every available reward, using `GET /api/v1/redeem/resolve/:code` signed as the bank's own client (the client ID and secret being saved).
  - **Payout or voucher comes from the engine** (`kind=product` + `requires_payout`). The checkbox is gone; the panel shows "Payout to the customer's mobile number" or "Voucher code (no mobile number needed)".
  - **Unknown code, or another bank's code** (a bound client sees those as `none`) → error under that reward; nothing is saved.
  - **Code switched off in the engine** → error under that reward.
  - **Wrong client ID or secret** (engine 401) → error on those fields. Nothing is saved, and the secret is not stored.
  - **Engine unreachable** → 503 "Couldn't check the rewards…". Saving with Issuing off skips the check, so the set-up can still be edited while the engine is down.
- `IRewardEngineClient.ResolveAsync` signs a GET with an empty body over the unescaped path, which is what the engine's HMACAuth checks.

**For the user's SCB set-up:** open Rewards set-up for SCB and press **Save** (Issuing on). `test` is then marked as a payout from the engine's answer, and the Issue form asks for the mobile number. Existing rows are corrected only on that save.

**Verified:**
- `dotnet test` 323/323, 12 new: engine decides payout vs voucher; the check uses the saved or new credentials; unknown or other-bank code refused with nothing stored; 401 refused before the secret is stored; switched-off product; unreachable engine; unavailable rewards not checked; resolve signing and the response kinds.
- Frontend 134/134, plus typecheck, lint, prettier and build.
- Real engine end to end, **22/22** checks: your exact case (top-up saved without the mobile flag → stored as needing one; issuing without a number is stopped before the engine), wrong secret, other bank's code and an unknown code refused at save time, plus every earlier check.
- Browser: the Topup form shows the mobile field and issues.

---

## 4. Merchant dashboard: reward issuing (branch `redemption-engine`)

### Existing app facts that the design relies on

- Each user belongs to exactly **one** organisation (`User.OrganisationId`, fixed at creation).
- `User.Type` is SuperAdmin, Bank or Merchant.
- Data scope is always read from the caller's DB record, never from the request.
- Permissions use resource + action flags (`DashboardAccess.cs`). The Bank role is a single locked role, re-synced by `SeedData` at startup.
- Migrations auto-apply at startup. `IAuditLog` already exists. Rate limits are in `RateLimitPolicies`.
- Frontend: `src/lib/api-client.ts` (token refresh), `features/permissions`, `components/layout/nav-items.ts`, file routes under `src/routes/_app`.

### Design

**Request flow:** React → .NET → engine. The browser never sees a secret, client ID or signature.

**How the bank and its credentials are chosen:**
- The bank is always the caller's own organisation, loaded from the database.
- That bank's `RewardIntegration` supplies two things:
  - the engine client ID
  - a **secret reference**: an opaque name, `rs-…`
- The secret is entered by the Super Admin in Rewards set-up. It is stored AES-256-GCM encrypted in `RewardEngineSecrets`, with the key in `RewardEngine:SecretEncryptionKey` outside the database. It is looked up for the caller's bank only.
- Older references (no `rs-` prefix) are still read from `RewardEngine:Secrets:<reference>` until replaced.
- If the integration is missing, turned off, or has no secret on the server, issuing is refused. It never falls back to another bank.

**Who may issue:** only Active Bank users holding `rewards:create`.
- Super admins and merchant users are refused issuing in the service, not just hidden in the UI.
- The merchant role catalogue cannot grant `rewards`.

**At-most-once issuing:**
- One `idempotencyKey` per attempt, with a unique index on (bank, key).
- Resending the same attempt returns the first result.
- The engine is called once and never retried.

**How engine responses map:**

| Engine response | Recorded as |
| --- | --- |
| 201 + `STAT0000` | Succeeded |
| 201 + `STAT0002` | Failed |
| 4xx | Failed: nothing issued |
| 5xx, timeout or unreadable reply | **Unknown**: "don't issue again until checked" |

The issuance is saved as Pending before the engine call. `customer_ref` sent to the engine is the issuance id, which is the reconciliation key.

**Privacy and audit:**
- Only the masked mobile number is stored (e.g. `******4567`).
- Each issuance writes an audit entry with user, bank, product, result, engine request id and correlation id. No secrets, signatures or full numbers.

### Backend files (`Backend/src/...`)

| Layer | Files |
| --- | --- |
| Domain | `Entities/RewardIntegration.cs`, `RewardProduct.cs`, `RewardIssuance.cs`; `Enums/RewardIssuanceStatus.cs` |
| Application | `Features/Rewards/` (`RewardContracts.cs`, `EngineSignature.cs`, `RewardService.cs`, `RewardIntegrationService.cs`, `RewardValidators.cs`). Edited: `Authorization/DashboardAccess.cs` (new `rewards` resource; Bank role gets View + Issue), `Me/DashboardPermissions.cs`, `DependencyInjection.cs`. |
| Infrastructure | `Rewards/RewardEngineClient.cs` (typed HttpClient), `Rewards/ConfigurationRewardSecretStore.cs`, `Persistence/EfRewardStore.cs`, `Persistence/Configurations/RewardConfigurations.cs`, `AppDbContext.cs`, `DependencyInjection.cs`. Migration `20261129160000_AddRewardIssuing` (hand-written in EF format) + snapshot. |
| WebApi | `Controllers/RewardsController.cs` (also holds `RewardIntegrationsController`); `DashboardControllerBase.cs` maps `RewardsUnavailableException` → 503; `RateLimitPolicies.cs` (`reward-issue`, 30/min/IP); `SeedData.cs`; `appsettings.json` (`RewardEngine` section, no secrets) |
| Tests | `tests/PermissionApp.Tests/Rewards/` (signing, engine client, service isolation/idempotency, configuration/permissions) |

### Endpoints (`/api/v1`, JWT)

| Method & path | Who |
| --- | --- |
| `GET /rewards/catalog` | Bank users: their bank's active rewards, plus `canIssue` / `unavailable` |
| `POST /rewards/issuances` `{idempotencyKey, productCode, mobileNumber?, customerReference?}` | Bank users |
| `GET /rewards/issuances?status&q&page&pageSize&bank` | Bank users see their own bank only (`bank` ignored); super admin sees all or filters by `bank` |
| `GET /rewards/issuances/{id}` | Same scoping; another bank's id → 404 |
| `GET` / `PUT /issuing-banks/{bankId}/reward-integration` | Super admin: `{engineClientId, secretReference, isActive, products:[{code, name, requiresMobileNumber, isActive}]}`. The secret is never returned. Response includes `secretAvailable`. |

### Tables

| Table | Unique keys | Other indexes |
| --- | --- | --- |
| `RewardIntegrations` | `TenantId`; `EngineClientId` | |
| `RewardProducts` | `(TenantId, Code)` | |
| `RewardIssuances` | `(TenantId, IdempotencyKey)` | `(TenantId, CreatedAt)` |

No foreign keys, matching `AuditLogs`.

### Frontend (`Frontend/src/...`)

- `features/rewards/`: schemas, API hooks, attempt-key helper, issue form, result/details, history table, set-up form and panel, tests.
- Routes:
  - `/rewards/issue`: bank users only
  - `/rewards`: history; super admin gets a bank filter
- Nav group **Rewards**.
- Issuing banks page: row action **Rewards set-up** (super admin).

The issue form reuses its key when the same details are resent after a lost answer, and creates a new key after a definite answer. React Query `retry: false`.

---

## 5. Configuration (merchant backend)

| Setting | Meaning |
| --- | --- |
| `RewardEngine:BaseUrl` | Engine origin, e.g. `http://localhost:8080`. Empty means rewards are off. |
| `RewardEngine:TimeoutSeconds` | Default 20 |
| `RewardEngine:SecretEncryptionKey` | 32 random bytes in base64 (`openssl rand -base64 32`). Encrypts bank secrets saved from the dashboard. Set once per server; all instances need the same key. Back it up separately from the database. |
| `RewardEngine:PreviousSecretEncryptionKeys:<n>` | Only while rotating the encryption key |
| `RewardEngine:Secrets:<reference>` | **Legacy only**, for integrations set up before 2026-11-30. Not needed for new banks. |

Where to set them:
- **Local development:** .NET user secrets. The WebApi project has a `UserSecretsId`.
- **Deployed:** environment variables (`RewardEngine__BaseUrl`, `RewardEngine__SecretEncryptionKey`) through the host's protected mechanism.

Rules:
- **Never** put a secret or the encryption key in `appsettings*.json`, the database, git or any `VITE_` variable.
- Adding a bank or replacing its secret needs **no** restart. Changing the settings above does.
- Server clocks must agree within 5 minutes.
- The engine must see the path `/api/v1/redeem`; a path-rewriting proxy breaks signatures.

Local ports:

| Service | URL |
| --- | --- |
| Merchant backend | `http://localhost:5076` |
| Merchant frontend dev server | proxies `/api` to the backend |
| Engine dashboard | `http://localhost:5174` |
| Engine | `http://localhost:8080` (default) |

---

## 6. Provisioning, rotating, disabling a bank

### Provision

1. **Engine:** the bank should exist as an **issuing entity**, and its reward products should carry that `issuing_entity_id`.
2. **Engine:** create an HMAC client for the bank. In the engine dashboard: HMAC Clients → Register client. Copy the secret.
   - On the engine branch, also bind it to the bank: `PATCH /api/v1/hmac-clients/<client_id> {"issuing_entity_id":"<id>"}`.
3. **Merchant dashboard (super admin):** go to Issuing banks → bank menu → **Rewards set-up**.
   - **Engine client ID** = the engine `client_id` (NOT the secret; a 64-hex value is refused)
   - **Engine secret** = the secret from step 2 (password field; never shown again)
   - **Issuing on**
   - Add rewards: the engine product codes, with "Payout to a mobile number" ticked for Khalti top-ups.
   - Save. The panel shows **Configured**. No restart is needed.
4. **Test:** a bank user goes to Rewards → Issue reward.

### Replace (rotate) a secret

In Rewards set-up, turn on **Replace the saved secret**, paste the new one and save. The new secret is stored under a new reference first; the integration switches in one save; the old secret is then deleted. A failure leaves the old secret in use. To avoid downtime at the engine, create a new engine client for the same issuer and change the client ID in the same save, then deactivate the old client (`PATCH … {"is_active":false}`).

### Disable

- **Immediately:** turn off **Issuing on** in Rewards set-up.
- **At the engine:** deactivate the client.
- If the secret may have leaked, do both, then replace it.

---

## 7. Verification status (be honest about this)

On 2026-11-30 NuGet and the Go module proxy were both reachable. The .NET 10 SDK and Go 1.25 were installed from Ubuntu's packages.

| Area | Status |
| --- | --- |
| Merchant frontend | **Verified:** build, typecheck, lint, prettier; vitest 132/132 |
| Merchant full .NET solution | **Verified:** `dotnet build`; `dotnet test` 311/311; `dotnet ef migrations has-pending-model-changes` reports no changes |
| Engine branch | **Verified:** `go build`, `go vet` and `go test ./...` pass |
| Migrations on PostgreSQL 16 | **Verified** for both apps, applied at startup on empty databases |
| **Merchant → real engine `/api/v1/redeem`** | **Verified, 16/16 checks** (below). Khalti was a local stand-in. |
| Merchant React UI in a browser (Chromium, Playwright) | **Verified:** the Super Admin opened Rewards set-up (Configured status, replace-secret field); a bank user issued a pooled voucher on Issue reward through the real engine and saw the code; history listed it; no page errors |
| Real Khalti top-up | **Not run** (no Khalti credentials here) |

### End-to-end run (task 2)

The setup was the real engine binary (`go run ./cmd/api`) and the real merchant API, each on its own PostgreSQL database, plus a Khalti stand-in on `KHALTI_BASE_URL`.

1. Engine admin API: two issuing entities (Smoke Bank and Other Bank); products `SMOKE-TOPUP-100` (payout), `SMOKE-FOOD-POOL` (pool head with 2 vouchers), and `OTHER-TOPUP-100` (Other Bank's); and HMAC client `merchant-smoke` bound to Smoke Bank.
2. Merchant dashboard API as the Super Admin: created the bank and saved client ID + secret + rewards, with no restart. `OTHER-TOPUP-100` was put in the list on purpose, to check that the engine refuses it.
3. Issued as a bank user through `POST /rewards/issuances`.

| Check | Result |
| --- | --- |
| Khalti top-up through `/redeem` | Succeeded; the engine returned its request and transaction ids; the stand-in Khalti received number and amount 100 |
| Pooled voucher | Succeeded; voucher code returned and shown to the bank user |
| Other issuer's product | Failed with the engine's `product not available for this client`. Nothing was paid. |
| Khalti rejects the number | Recorded as failed: `payment failed: Invalid mobile number` |
| Same idempotency key sent twice | One engine request; same issuance returned |
| Secret rotated in the engine, old one still in the merchant | Engine 401 → "didn't accept this bank's credentials. Nothing was issued." |
| New secret pasted into Rewards set-up | Issuing works again on the next request, with no restart |
| Engine records | `transaction_requests`: `source = merchant-smoke`, `issuing_entity_id` = Smoke Bank, `delivery_channel = merchant-dashboard`, `customer_ref` = merchant issuance id, `STAT0000`. Ledger rows carry Smoke Bank's issuing entity; Other Bank has no successful rows. |
| Secrets | Neither secret appears in the merchant DB dump, merchant logs, or engine logs |

**Contract check (code review, both sides):** the canonical string is `client_id + timestamp + nonce + METHOD + path + hex(sha256(body))`. The signature is lowercase hex HMAC-SHA256 and the timestamp is Unix seconds within ±5 minutes. Field names are `product_code`, `recipient_number`, `delivery_channel` and `customer_ref`. Success is HTTP 201 with a bare `RedeemResponse` (no wrapper); `STAT0002` also comes back with 201. Errors are `{code, message}`. The merchant client matches all of this; no code change was needed.

---

## 8. Current state of the user's local setup (2026-11-30)

- **Engine dashboard** (`localhost:5174`, HMAC Clients):
  - client **`SCB`** (name SCB, client ID `SCB`, Active) with a 64-hex secret
  - bootstrap client `spin-wheel-service`
- **Merchant dashboard, Rewards set-up for SCB:**
  - **Engine client ID: wrong.** It held the SCB *secret* instead of `SCB`.
  - Secret reference `SCB`.
  - "The server has no secret for the saved reference."
  - Issuing on. No rewards added.

**Fix (with the dashboard-managed secret):**

```bash
cd Backend/src/WebApi
dotnet user-secrets set "RewardEngine:BaseUrl" "http://localhost:8080"                 # the engine's real port
dotnet user-secrets set "RewardEngine:SecretEncryptionKey" "$(openssl rand -base64 32)" # once; keep a copy
# restart the merchant backend (needed once, for these two settings only)
```

Then, in Rewards set-up for SCB:
- Set **Engine client ID = `SCB`**.
- Turn on **Replace the saved secret** and paste the SCB secret from the engine's HMAC Clients page.
- Add rewards (engine product codes).
- Save. The panel should show **Configured**. The old `RewardEngine:Secrets:SCB` user secret is no longer needed.

**Security note:** the SCB secret was pasted into the client ID field, so it is stored in the merchant DB and the audit log. It was also shown in screenshots in chat. If it is anything other than a throwaway local value, **rotate it** and use the new one.

If the user's engine runs `main`, SCB is an **unbound** client. Issuing works, but the engine doesn't restrict SCB to its own products or record SCB's issuing entity. That needs the engine branch plus the `issuing_entity_id` binding.

---

## 9. Open items / next steps

1. Finish the SCB setup on the user's machine (section 8), and **re-save SCB's Rewards set-up** so codes like `test` get their payout or voucher kind from the engine (section 3b). The same flow already passed end to end here (section 7).
   - Then issue one **real** Khalti top-up with a small amount. Khalti itself has only been tested with a stand-in.
2. **Merge the engine fix into `main`:** branch `fix/issuing-entity-legacy-product-offered` (section 3a). No PR has been opened yet. Until it's merged, anyone running `main` on an older database can't create issuing entities.
3. Review and merge decisions: engine draft PR #10 (`feature/bank-scoped-hmac-clients`) now builds and passes tests. The merchant branch `redemption-engine` stays separate from `lending`.
4. Merchant PR housekeeping: close draft PR #2 (it targets `lending`; the user doesn't want that merge). Optionally delete `feature/redemption-portal`; `redemption-engine` holds identical code.
5. Decide whether to merge engine PR #10 into `main` (it carries the critical secret-logging fix). After deploying it, rotate every HMAC secret that ran on the old build and purge old logs.
6. **Product decisions:**
   - **Every bank user can issue.** There is no view-only bank role.
   - **"Unknown" issuances have no reconciliation screen.** To check one manually, find it in the engine by `customer_ref` = issuance id.
7. Add an `issuing_entity_id` field to the engine dashboard's HMAC client form.
8. Remaining engine issues 3–9 in section 2.
9. Confirm the secret provider for production (`HANDOFF.md` section 5): the encrypted store is in place. If a managed secret manager exists there, add an `IRewardSecretStore` for it.

## 10. Rules for whoever continues

- Branch and open PRs; never commit to `main` or `lending`. **Do not merge `redemption-engine` into `lending`** (the user's instruction).
- Never take bank, role or client ID from the browser. Derive them from the authenticated user server-side.
- Never log or store secrets, signatures, tokens or full phone numbers.
- Never auto-retry an engine redeem call.
- Every redemption path must write a TransactionRequest and a Transaction, on success and failure.
- After each change, update this file's sections 7–9.

## 11. Task log (a handoff is written after each task)

| # | Date | Task | Outcome | Commits |
| --- | --- | --- | --- | --- |
| 1 | 2026-11-30 | Bank engine secrets entered in the dashboard instead of `RewardEngine:Secrets:*` configuration | Done. The secret is AES-256-GCM encrypted in `RewardEngineSecrets`, with the key outside the database. There is a replace-secret flow, and legacy configuration references still work. | merchant `5496637` |
| 2 | 2026-11-30 | Confirm the merchant dashboard redeems through the Go engine's `POST /api/v1/redeem` | Done. The engine branch was built and tested; contract checked; 16/16 end-to-end checks passed against the real engine; browser run of set-up and issuing. No code change was needed. | handoff updates only |
| 3 | 2026-11-30 | Fix: creating an issuing entity failed with `product_offered` NOT NULL | Done. The engine now upgrades older databases at startup (copies the old product type into the join table and makes the column nullable). Reproduced and verified before/after; new Postgres test. | engine `646c0e8` (fix branch from `main`), `e4df21c` (feature branch) |
| 4 | 2026-11-30 | Fix: Issue reward failed with "recipient_number is required" (payout reward set up without the mobile-number flag) | Done. Set-up now checks every available reward, the client ID and the secret with the engine (`/redeem/resolve`) before saving; payout vs voucher comes from the engine; the checkbox is removed. 323 backend, 134 frontend, 22/22 end to end, browser checked. | merchant (this commit) |
