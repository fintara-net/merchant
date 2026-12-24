# Fintara-Gateway (online payments)

The Transactions page can also show payments customers made on the **Fintara-Gateway** checkout, as
payment mode **Online**. The dashboard reads them from the gateway's PostgreSQL database with a
read-only login. It never writes there and never calls the gateway.

Until it's set up, nothing about the dashboard changes. (The Plus Gateway, for loans, is a different
system: [PLUS-GATEWAY.md](PLUS-GATEWAY.md).)

## 1. Create the read-only login

Whoever runs the gateway does this once, connected to the gateway's database as its owner. Replace the
two `REPLACE_` values. It works on PostgreSQL 10 and newer.

```sql
CREATE ROLE dashboard_reader LOGIN PASSWORD 'REPLACE_PASSWORD' CONNECTION LIMIT 20;
ALTER ROLE dashboard_reader SET default_transaction_read_only = on;

GRANT CONNECT ON DATABASE "REPLACE_DATABASE" TO dashboard_reader;
GRANT USAGE ON SCHEMA public TO dashboard_reader;

-- Only the columns the dashboard shows or filters on. Not the customer's name, email or phone,
-- and nothing at all on "merchants", which holds secrets.
GRANT SELECT (id, "orderId", "merchantId", "terminalId", amount, currency, "bankId", "tenureMonths",
              status, "gatewayTransactionId", crrn, "createdAt")
    ON public.transactions TO dashboard_reader;
GRANT SELECT (id, "bankCode", name) ON public.banks TO dashboard_reader;
```

To check it, sign in as `dashboard_reader` and run `SELECT * FROM public.transactions LIMIT 1;`. It must
fail with "permission denied".

The dashboard's server also needs network access to the database (host and port, usually 5432).

## 2. Fill in the settings

In the server's `appsettings.json` or environment variables, never in git:

| Setting | Meaning |
| --- | --- |
| `ConnectionStrings:GatewayReadOnly` | The login above. Empty or missing: online payments are off |
| `FintaraGateway:MerchantIds` | Optional. Only for merchants whose ID at the gateway isn't their merchant code |

```json
"ConnectionStrings": {
  "GatewayReadOnly": "Host=REPLACE_HOST;Port=5432;Database=REPLACE_DATABASE;Username=dashboard_reader;Password=REPLACE_PASSWORD;SSL Mode=VerifyFull"
},
"FintaraGateway": {
  "MerchantIds": {
    "MER-001": "the-gateways-id-for-this-merchant"
  }
}
```

Update the frontend and backend together **before** adding the connection: an older frontend doesn't
know the mode "Online" and can't show a list that has one. Then restart. Startup logs either
`Online payments are read from the Fintara-Gateway database`, `Online payments are off`, or what's wrong
with the settings.

## Who sees what

- **Merchants** see payments whose gateway `merchantId` is exactly their merchant code (or their ID in
  `MerchantIds`). Each gateway ID can belong to one merchant only: given to two, neither sees it.
- **Branch and outlet users** see only payments that carry one of their terminals' IDs. A payment without
  a terminal ID shows only to the merchant's own users, banks and Fintara.
- **Banks** see payments whose gateway `bankCode` is exactly the bank's SWIFT code. If the gateway uses
  other codes, banks see no online payments.

## Good to know

- **A paid order can stay Pending.** The gateway marks a payment as paid only while the customer's page is
  open or returns to it. If they close it early, the gateway's own database keeps `PENDING`, and so does
  the dashboard.
- **Only `SUCCESS` shows as Successful.** Any status other than `SUCCESS`, `FAILED` or `PENDING` shows as
  Pending, and the log names it once.
- **The gateway doesn't record card or QR**, so the mode is just "Online".
- **The Overview's totals and Settlements don't include online payments**, because the same payment could
  also arrive through the transactions API and be counted twice.
- **If the gateway's database is down**, the list shows everything else with a message. Exports are refused
  unless filtered to Card or QR, so no file silently misses payments. A merchant's code can't change
  until the gateway can be checked again.
- By default the dashboard uses at most 10 connections, waits 3 seconds to connect and 10 for an answer.
  `Maximum Pool Size`, `Timeout` and `Command Timeout` in the connection string change that.
- An index on `transactions ("createdAt")` helps once the table is large. That's the gateway team's call.

## Tests

`GatewayPostgresTests` runs the login SQL above and every filter against a real server, in a temporary
database it creates and drops. It's skipped unless `TEST_POSTGRES` holds the connection string of a local
server where it may create databases and logins:

```bash
TEST_POSTGRES="Host=localhost;Username=postgres" dotnet test --project tests/PermissionApp.Tests
```
