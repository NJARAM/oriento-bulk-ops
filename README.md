# Oriento Bulk Operations

Port bulk-cargo operations console: cargo files and bills of lading, weighbridge tickets, stock control
(receipt → bagging → rebagging → dispatch), two-event handling billing with journals, storage billing,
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
| `WEIGHBRIDGE_SIMULATOR` | `true` | Enables `POST /api/weighbridge/simulate` (turn off in production) |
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
| Operations manager | Everything except users |
| Documentation officer | Files, BLs, documents, release orders |
| Stores clerk | Confirm/reject inbound tickets, post bagging |
| Dispatch clerk | Confirm/reject outbound tickets |
| Supervisor | Confirm both directions, approve weight variance, bagging, rebagging, close bagging, simulate tickets |
| Finance officer | Raise invoices and credit notes, recharges, vessel costs |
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
                 Billing, VesselPnl, Portal, Tariffs, Lookups)
  Services/      business rules (stock ledger, billing, weighbridge, P&L, files, read models)
  Domain/        entities and enums
  Dtos/          request/response records and mapping
  Data/          DbContext, migrations, sample-data seeder
  Common/        clock (EAT), number sequences, error handling, weighbridge API key filter
frontend/src
  pages/         one page per module
  components/    layout/navigation, toast + refresh context, shared UI
  api/           typed API client and DTO types
  hooks/ lib/    data loading and formatting helpers
```

## Business rules worth knowing

- **Stock ledger.** Every stock change is a `StockMovements` row. Balances, reconciliation and storage are
  derived from it, never stored separately.
- **Storage** accrues daily on each day's closing balance after the free days, and is billed from that accrual
  (`POST /api/billing/files/{fileNo}/storage`).
- **Final billing** = balance % on actual received + true-up of the advance. If that comes out negative it is
  raised as a credit note.
- **Dispatch** is checked against bags in stock, the release order's remaining bags, and the weight tolerance
  (outside tolerance needs supervisor approval).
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
  "releaseOrder": null, "bags": null, "grossKg": 44720, "tareKg": 15020,
  "weighedAt": "2026-11-23T11:48:00+03:00" }
```

Duplicate `ticketNo` or `apiRef` → `409`. Outbound tickets need `releaseOrder` and `bags`.

## Not built yet

- HTTPS. Put the stack behind a TLS-terminating proxy before exposing it beyond the office network
  (the session cookie is then sent only over HTTPS).
- Posting journals to the finance system (they are stored in the `Journals` tables only).
- Chart-of-accounts mapping for the placeholder account names.
