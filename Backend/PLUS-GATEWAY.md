# Plus Gateway (loans)

The dashboard sells EMI loans through the **Plus Gateway**, which passes each step to the
customer's bank. The dashboard never talks to a bank directly.

| Step on screen | Gateway call | What comes back |
| --- | --- | --- |
| New application: bank list | `GET api/v1/banks` | Active banks (kept for 5 minutes) |
| Submit the application | `POST api/v1/loan/request` | The bank texts the customer a code; we get its reference and the masked number |
| Enter the code | `POST api/v1/loan/confirmation` | The bank's decision at once: full (`00`), partial (`03`) or declined (`LOAN_NOT_ELIGIBLE`) |
| Choose the down payment | `POST api/v1/payment` | The bank's QR |
| QR screen (every 3 s, and "Check payment") | `GET api/v1/payment/status` | Paid (`00`), pending (`09`) or failed (`99`) |

Who sold the loan (`SaleMerchant`): `mid` is the merchant code, `store_id` the outlet code
(the merchant code when the sale has no outlet), `merchant_name` / `merchant` the merchant's name.
No `terminal` is sent yet.

Booking is ours: once the QR is paid, the dashboard gives the loan its account number
(`LN-YYMMDD-NNNN`), the Delivery Order No. (`DOI-…`) and the EMI schedule.

## Settings (`PlusGateway`)

| Setting | Meaning |
| --- | --- |
| `Mode` | `Off` (default): loans are paused, everything else works. `Live`: use the gateway |
| `BaseUrl` | The gateway's **root** address. `https://` required, except for `localhost` |
| `ApiKey` | The key the gateway issued to the dashboard |
| `HmacSecret` | Its signing secret (at least 32 characters). Server settings or user-secrets only, never in git |
| `TimeoutSeconds` | How long to wait for each call (1–60, default 10). Calls are never retried |

A missing or wrong setting never stops the app: it logs an error at startup naming the setting
and runs as `Off`. Startup always logs one line: `Plus Gateway: Live at …`, `Plus Gateway is off`,
or the problems found.

If the gateway is down or slow, only the loan steps say "Loans are unavailable right now". Lists,
reports, settlements and loan details keep working. After 5 failures in a row the dashboard stops
calling for 30 seconds, then tries again.

## Local development

1. Run the gateway (its own repo and database), on `http://localhost:5080`.
2. In `Backend/src/WebApi/appsettings.Development.json` (not in git):

   ```json
   "PlusGateway": {
     "Mode": "Live",
     "BaseUrl": "http://localhost:5080",
     "ApiKey": "los_dev_key",
     "HmacSecret": "<the dev secret from the gateway's README>",
     "TimeoutSeconds": 10
   }
   ```

3. Start the API. The bank list shows the gateway's mock banks.
4. The mock bank doesn't send real texts: read the code from the gateway's database with your own
   query. The gateway's `requestId` is the application id without dashes.

**Mock bank answers**, by the account number's last 4 digits:

| Ends in | Result |
| --- | --- |
| `4444` | Declined |
| `3333` | Partial approval (50%) |
| `0000` | Account not found (shown under the account number) |
| `1111` | Account dormant |
| `7777`, `9999` | The bank doesn't answer: "unavailable" after the timeout |
| anything else | Approved in full |

The QR is paid at once, unless the gateway's reference ends in `8888` (stays pending) or `0000`
(fails).

## UAT and production

- `Mode: Live`, the gateway's address over **https**, and the key and secret the gateway team
  issues for that environment, in the server's `appsettings.json` (never committed).
- Point `BaseUrl` at the gateway's root. If a proxy serves it under a path and strips that path,
  every call fails with `INVALID_SIGNATURE`, because the signature covers the path.
- The server's clock must be right (within 5 minutes of the gateway's) or calls are refused.
- To pause loans at any time: `Mode: Off` and restart. Nothing else changes.

## Code

Only `Backend/src/Infrastructure/PlusGateway/` knows the gateway: `Signing/` (HMAC), `Wire/`
(its JSON, rupees ↔ paisa), `Live/` (calls, error map, circuit breaker, bank cache) and `Off/`.
The rest of the app uses `IPlusGatewayClient` and our own types
(`Application/Features/Lending/Gateway/`). `PlusGatewayBoundaryTests` keeps it that way.
