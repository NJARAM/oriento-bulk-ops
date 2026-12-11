# Oriento Bulk Operations

Port bulk-cargo operations console: cargo files and bills of lading, weighbridge tickets, stock control
(receipt → bagging → dispatch), two-event handling billing with journals, storage billing,
gross profit per vessel, and a client portal.

| Layer    | Stack |
|----------|-------|
| API      | ASP.NET Core on .NET 10, controllers, EF Core 10 + Npgsql |
| Database | PostgreSQL 19 |
| Web      | React 19 + TypeScript, Vite, React Router 7, served by nginx |
| Runtime  | Docker Compose (`db`, `api`, `web`) |

## Run with Docker

```bash
docker compose up -d --build
```

- Web console: http://localhost:8095 (change with `WEB_PORT`)
- API: http://localhost:5096 · OpenAPI document at `/openapi/v1.json` in Development · health at `/health`
- PostgreSQL: `localhost:5432`, database/user `oriento`, password `oriento_dev` (set `POSTGRES_PASSWORD`)

The API applies migrations and loads the sample data on start. Turn sample data off with `SEED_SAMPLE_DATA=false`.
To start from a clean database: `docker compose down -v`.

| Variable | Default | Purpose |
|----------|---------|---------|
| `POSTGRES_PASSWORD` | `oriento_dev` | Database password |
| `WEIGHBRIDGE_API_KEY` | `dev-weighbridge-key` | `X-Api-Key` the weighbridge system must send |
| `SEED_SAMPLE_DATA` | `true` | Loads the three sample files and one demo user per role on an empty database |
| `DEMO_PASSWORD` | see `docker-compose.yml` | Password for every demo user (sample data only) |
| `BOOTSTRAP_ADMIN_PASSWORD` | empty | With sample data off: creates user `admin` with this temporary password on an empty Users table |
| `ASPNETCORE_ENVIRONMENT` | `Development` | Set `Production` to hide the OpenAPI document |

## Sign-in and roles

Everyone signs in with their own account (HttpOnly, SameSite=Strict session cookie, 10-hour sliding expiry).
Five wrong passwords lock an account for 5 minutes; an administrator's password reset also unlocks it.
Users created or reset by an administrator get a temporary password and must choose their own before
they can use anything else. Disabling a user, resetting their password or their own password change ends
their other sessions straight away.

Demo users (sample data): `admin`, `manager`, `docs`, `stores`, `dispatch`, `supervisor`, `finance`,
`client.a`, `client.b`, all with the `DEMO_PASSWORD`. Change or disable them before real use.

| Role | Can do (besides viewing the operations console) |
|------|------|
| Administrator | Everything, plus users and roles |
| Operations manager | Everything except users (incl. tariffs per file and all master data) |
| Documentation officer | Files, BLs, documents; clients, products, vessels, bag sizes, document types |
| Stores clerk | Accept/reject inbound tickets, enter bagging (for approval) |
| Dispatch clerk | Confirm/reject outbound tickets |
| Supervisor | Confirm both directions, enter and approve bagging, close bagging, dummy tickets |
| Finance officer | Request and approve invoices, credit notes and recharges; vessel costs, cost categories, port charges |
| Client | Only the client portal for the client on their account, and that client's documents |

The permission table lives in `backend/Oriento.Api/Common/Auth.cs` (`Permissions.Map`). The API enforces
it on every endpoint; the web app receives the caller's permissions from `/api/auth/me` and hides what they
cannot do.

## Run for development

```bash
docker compose up -d db
```

```bash
cd backend/Oriento.Api && dotnet run
```

```bash
cd frontend && npm install && npm run dev
```

Vite serves http://localhost:5173 and proxies `/api` to http://localhost:5096.

## Layout

```
backend/Oriento.Api
  Controllers/   one controller per module (Dashboard, Files, Documents, Weighbridge, Stock,
                 Billing, VesselPnl, Portal, Tariffs, Lookups, Users, Auth) and one per
                 master-data list (Clients, Products, Vessels, BagSizes, CostCategories, DocumentTypes)
  Services/      business rules (stock ledger, billing, weighbridge, P&L, files, read models)
  Domain/        entities and enums
  Dtos/          request/response records and mapping
  Data/          DbContext, migrations, master-data / sample-data / user seeders
  Common/        clock (EAT), number sequences, error handling, weighbridge API key filter
frontend/src
  pages/         one page per module
  components/    layout/navigation, toast + refresh context, shared UI
  api/           typed API client and DTO types
  hooks/ lib/    data loading and formatting helpers
```

## Data model

Master data lives in its own tables (`Clients`, `Products`, `Vessels`, `BagSizes`, `CostCategories`,
`PortCharges`, `DocumentTypes`) and everything else points at it by id: files, invoices, vessel costs, documents, stock
movements, tickets and client users. Rows in use cannot be deleted, only deactivated, so history keeps
pointing at them. Each file has its own `FileTariffs` row; the single `Tariffs` row holds the defaults copied
into new files plus the company's labour cost rates. A new install starts with Sulphur and Ammonium Nitrate,
25 kg / 50 kg / 1 tonne bags, six cost categories, eight port charges (port handling, GSLA charges, wharfage,
amendment charges, vessel trimming cost, transport cost, agency fees, other reimbursement) and seven document types.

## Business rules worth knowing

- **Stock ledger.** Every stock change is a `StockMovements` row. Balances, reconciliation and storage are
  derived from it, never stored separately.
- **Files.** Opening a file needs the client, product, vessel, BLs and the **cargo destination**.
- **Tariff register.** A new file gets its tariff from the defaults straight away, so billing is active as soon as
  the manifest is saved; change the agreed rates under Tariffs before requesting the advance. A tariff turns **inactive**
  automatically when its file is fully dispatched (bagging closed, nothing left in bulk or bags); it is then
  closed for edits, but its rates still apply to any invoice the file still needs.
- **Rates are per file.** Handling, advance %, storage, free days, dispatch tolerance and default bag size come
  from the file's tariff. Once the advance is invoiced its % and basis are fixed; once final billing is raised
  the handling rate is fixed too.
- **Bag sizes.** Bagging and outbound tickets each name a bag size; stock is kept per size and
  bagged tonnes = bags × that size's weight. A size already used keeps its weight.
- **Storage** accrues daily on each day's closing balance after the file's free days, and is billed from that accrual
  (`POST /api/billing/files/{fileNo}/storage` requests it).
- **Final billing** = balance % on actual received + true-up of the advance. If that comes out negative it is
  raised as a credit note.
- **Accepting tickets.** The clerk ticks pending tickets (any vessel, or filter to one) and accepts them into the
  warehouse; the API confirms them one vessel at a time. Dispatch is checked against bags of that size in stock; a net weight outside the
  file's tolerance is flagged and listed in the weight variance report, but does not block confirmation.
- **Dummy tickets.** For demos and training, supervisors and managers create dummy inbound or outbound tickets
  at the top of the Weighbridge page. They are tagged *Demo*; pending ones can be deleted in one click.
  Administrators and the operations manager switch the feature on or off there (no server setting needed).
- **Bagging is maker-checker.** A bagging shift (day or night, per bag size) is entered on Stock control and
  waits under *Bagging awaiting approval*; stock only moves when a supervisor or manager **other than the person
  who entered it** approves. Bulk held by pending entries cannot be bagged twice, and a file with pending entries
  cannot be closed. The person who entered an entry may withdraw it; others reject it with a reason.
- **Invoices are maker-checker.** Advance, final (or credit note), storage and recharge invoices are *requested*;
  the invoice is numbered and journalised only when a different user with *Approve invoices* (administrator,
  operations manager, finance officer) approves it under Billing → Invoices awaiting approval. The amount is
  recalculated on the day of approval.
- **Reports** holds the stock position per file, the stock ledger and the weight variance report.
- **Weight variance.** Outbound tickets whose net weight is outside the file's tolerance are flagged
  *Outside tolerance* but can be confirmed like any other; Reports → Weight variance lists every outbound truck's
  expected vs net weight for a date range (`GET /api/weighbridge/variance?from=&to=`).
- **Reimbursements** (Billing → Reimbursements) can be recorded several lines at a time; each line picks a port
  charge from master data plus an optional note; all lines save or none.
- **Closing bagging** with bulk still on hand returns `409 bulk_remaining`; the UI asks, then retries with `force=true`.
  Nothing changes on a refused close.
- **File edits.** The client is locked once a file has invoices; BL quantities are locked once bagging is closed
  or final billing is raised.
- **Vessel P&L** excludes reimbursable (pass-through) costs and recharges.

## Weighbridge integration

The weighbridge system posts each completed weighing:

```http
POST /api/weighbridge/tickets
X-Api-Key: <WEIGHBRIDGE_API_KEY>
Content-Type: application/json

{ "ticketNo": "WB-IN-18820", "apiRef": "API-7F3A30", "direction": "INBOUND",
  "vehicle": "T 655 DLZ", "driver": "J. Mushi", "fileNo": "ORI-26-0431",
  "bags": null, "bagSizeKg": null, "grossKg": 44720, "tareKg": 15020,
  "weighedAt": "2026-11-23T11:48:00+03:00" }
```

Duplicate `ticketNo` or `apiRef` → `409`. Outbound tickets need `bags` and `bagSizeKg` (25, 50 or 1000, or
any size set up under Master data).

## Not built yet

- HTTPS. Put the stack behind a TLS-terminating proxy before exposing it beyond the office network
  (the session cookie is then sent only over HTTPS).
- Posting journals to the finance system (they are stored in the `Journals` tables only).
- Chart-of-accounts mapping for the placeholder account names.
