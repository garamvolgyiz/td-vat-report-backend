# td-vat-report-backend

## Layout

- `src/VatReport.Api` - ASP.NET Core Web API
- `tests/VatReport.Api.Tests.Unit` - unit tests
- `tests/VatReport.Api.Tests.Contract` - HTTP contract tests
- `docs/lld/api/health.lld.md` - health endpoint contract
- `docs/lld/api/bulk-invoice-importer.lld.md` - bulk XML import API contract
- `docs/lld/api/bulk-invoice-template.lld.md` - dummy XML generator API contract
- `docs/lld/api/vat-declaration-report.lld.md` - VAT declaration summary and PDF API contract
- `docs/lld/api/bulk-invoice-template.xml` - uploadable XML template sample
- `docs/lld/models/vat-import-domain.lld.md` - VAT import persistence model

## Out Of Scope From LLDs

Bulk invoice import API:

- VAT declaration submission.
- Manual correction UI.
- Non-XML import formats.

Bulk invoice template API:

- Production invoice creation.
- Editing generated XML after creation.
- Non-XML template formats.

VAT declaration report API:

- VAT declaration submission to an external authority.
- Editing imported invoices.
- Report snapshots, caching, or report history tables.
- Changing bulk invoice import persistence rules.

VAT import domain model:

- VAT declaration submission model.
- Customer master data beyond imported buyer fields.
- Accounting ledger posting.

## Run

```bash
Authentication__Enabled=false \
ConnectionStrings__Postgres='Host=localhost;Port=5432;Database=vat_report;Username=vat_report;Password=change_me' \
Api__Port=5003 \
dotnet run --project src/VatReport.Api/VatReport.Api.csproj
```

Set `Authentication__Enabled=true` plus `Authentication__Authority` and
`Authentication__Audience` when wiring real bearer auth.

## Docker

Create `.env` from `.env.example`, then start the API container on `proxy-net`:

```bash
docker compose up -d api
```

Run migrations with the one-shot `migrate` container:

```bash
docker compose --profile migrate run --rm migrate
```

`proxy-net` must already exist because nginx is expected to join the same
external network. Set `ConnectionStrings__Postgres` to a host reachable from
inside the container; `localhost` only works if Postgres is running in the same container namespace.

## Database Migration

```bash
ConnectionStrings__Postgres='Host=localhost;Port=5432;Database=vat_report;Username=vat_report;Password=change_me' \
dotnet ef database update --context AppDbContext --project src/VatReport.Api/VatReport.Api.csproj --startup-project src/VatReport.Api/VatReport.Api.csproj
```

The migration `20260618000100_CreateVatImportDomain` creates `seller`,
`address`, `vat_rate`, `import_batch`, `invoice`, `invoice_line`, and
`import_error`, including unique duplicate guards and seed VAT rates `0`, `5`,
`18`, and `27`.

`src/VatReport.Api/Migrations/Scripts/20260618000200_EnsureBulkInvoiceTemplateVatRates.sql`
is an idempotent SQL script that keeps the active VAT rates required by the
template generator available. The template endpoint does not create tables and
does not persist generated XML.

`src/VatReport.Api/Migrations/Scripts/20260618000300_BulkInvoiceTemplateCreatorNoSchemaChanges.sql`
records the template creator API change as a no-schema migration step because
`invoiceNumberPrefix` is request-only data.

`src/VatReport.Api/Migrations/Scripts/20260618000400_BulkInvoiceTemplateIssueDateControlsNoSchemaChanges.sql`
records the issue date generator controls as another no-schema step because
template request parameters are not persisted.

`src/VatReport.Api/Migrations/Scripts/20260618000500_AddVatDeclarationReportIndexes.sql`
adds idempotent read-path indexes for VAT declaration report filtering and
aggregation. Reports are generated from existing import tables and are not
persisted.

## Bulk Invoice Template

Endpoint:

- `GET /api/v1/bulk-invoices/template`
- Query parameters: `numberOfInvoices` from `1` to `1000`,
  `maxNumberOfLinesPerInvoice` from `1` to `100`,
  optional `invoiceNumberPrefix` up to `20` characters using letters, digits,
  `.`, `_`, `/`, and `-`,
  optional exact `issueDate=yyyy-MM-dd`, or optional inclusive date range
  `issueDateFrom=yyyy-MM-dd&issueDateTo=yyyy-MM-dd`
- Returns `application/xml; charset=utf-8`
- Sets `Content-Disposition: attachment; filename="bulk-invoices-template.xml"`

Generate a test XML file:

```bash
curl -OJ \
  'http://localhost:5003/api/v1/bulk-invoices/template?numberOfInvoices=10&maxNumberOfLinesPerInvoice=5&invoiceNumberPrefix=TEST-'
```

Generate with fixed issue date:

```bash
curl -OJ \
  'http://localhost:5003/api/v1/bulk-invoices/template?numberOfInvoices=10&maxNumberOfLinesPerInvoice=5&invoiceNumberPrefix=TEST-&issueDate=2026-06-18'
```

Generate with randomized issue dates inside an inclusive range:

```bash
curl -OJ \
  'http://localhost:5003/api/v1/bulk-invoices/template?numberOfInvoices=10&maxNumberOfLinesPerInvoice=5&issueDateFrom=2026-06-01&issueDateTo=2026-06-18'
```

Validation error example:

```bash
curl -i \
  'http://localhost:5003/api/v1/bulk-invoices/template?numberOfInvoices=0&maxNumberOfLinesPerInvoice=5'
```

## Bulk Invoice Import

Endpoint:

- `POST /api/v1/bulk-invoices/import`
- Accepts `application/xml`, `text/xml`, or `multipart/form-data` with field
  `file`
- Optional headers: `Idempotency-Key`, `X-Correlation-Id`

Import sample XML:

```bash
curl -i \
  -H 'Content-Type: application/xml' \
  -H 'Idempotency-Key: demo-import-001' \
  --data-binary @docs/lld/api/bulk-invoice-template.xml \
  http://localhost:5003/api/v1/bulk-invoices/import
```

Multipart upload:

```bash
curl -i \
  -H 'Idempotency-Key: demo-import-002' \
  -F 'file=@docs/lld/api/bulk-invoice-template.xml;type=application/xml' \
  http://localhost:5003/api/v1/bulk-invoices/import
```

## VAT Declaration Report

Seller selector endpoint:

- `GET /api/v1/sellers`
- Returns `{ "items": [] }` when no sellers exist
- Items include `id`, `name`, and `taxNumber`

List sellers:

```bash
curl -i http://localhost:5003/api/v1/sellers
```

JSON report endpoint:

- `GET /api/v1/vat-declarations/report`
- Required query parameters: `sellerId`, `dateFrom=yyyy-MM-dd`,
  `dateTo=yyyy-MM-dd`
- Returns header plus inbound/outbound VAT-level totals

Generate JSON report:

```bash
curl -i \
  'http://localhost:5003/api/v1/vat-declarations/report?sellerId=8c4e5d7c-5bb1-4af2-9a19-c4c8d1df7ce2&dateFrom=2026-06-01&dateTo=2026-06-18'
```

PDF report endpoint:

- `GET /api/v1/vat-declarations/report/pdf`
- Uses the same query parameters and aggregation as the JSON report
- Returns `application/pdf`
- Sets `Content-Disposition: attachment; filename="vat-declaration-report.pdf"`

Download PDF report:

```bash
curl -OJ \
  'http://localhost:5003/api/v1/vat-declarations/report/pdf?sellerId=8c4e5d7c-5bb1-4af2-9a19-c4c8d1df7ce2&dateFrom=2026-06-01&dateTo=2026-06-18'
```

Validation error example:

```bash
curl -i \
  'http://localhost:5003/api/v1/vat-declarations/report?sellerId=not-a-guid&dateFrom=2026-06-01&dateTo=2026-06-18'
```

OpenAPI/Swagger documents:

- `http://localhost:5003/openapi/v1.json`
- `http://localhost:5003/swagger/v1/swagger.json`
- `http://localhost:5003/swagger`
