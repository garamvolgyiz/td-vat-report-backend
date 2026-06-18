# VAT Import Domain Model LLD

## Purpose

Define the persistent model for bulk invoice import, validation errors, generated
templates, and later VAT declaration reporting.

## Scope

In scope:

- Store uploaded and generated import batches.
- Store imported invoices and line items.
- Normalize sellers, seller addresses, and buyer addresses.
- Keep VAT rates configurable.
- Store per-record validation errors.
- Support retry-safe duplicate detection.

Out of scope:

- VAT declaration submission model.
- Customer master data beyond imported buyer fields.
- Accounting ledger posting.

## Source Inputs

- Import XML from `POST /api/v1/bulk-invoices/import`.
- Generated XML from `POST /api/v1/bulk-invoices/template`.
- Active VAT rate configuration.
- Auth user or tenant context when available.

## Terms

- `seller`: normalized supplier or issuer master data identified by tax number.
- `address`: normalized party address with seller or buyer role.
- `import_batch`: one uploaded XML or generated template operation.
- `invoice`: persisted invoice header from a valid import.
- `invoice_line`: persisted invoice line from a valid import.
- `import_error`: validation or duplicate result tied to a batch.

## Domain Model

### `seller`

Stores seller master data.

Fields:

- `id` UUID, primary key
- `name` string, required, max 200
- `tax_number` string, required, unique, normalized
- `created_at_utc` timestamp, required
- `updated_at_utc` timestamp, required

Rules:

- Trim and normalize `name`.
- Normalize `tax_number` before lookup and persistence.
- Existing seller wins when the same tax number appears with a different name.
  The importer may log an audit warning.

### `address`

Stores normalized address data for seller and buyer parties.

Fields:

- `id` UUID, primary key
- `party_role` enum, required
- `country_code` string, required, max 2
- `postal_code` string, required, max 20
- `city` string, required, max 100
- `line1` string, required, max 200
- `line2` string, optional, max 200
- `line3` string, optional, max 200
- `address_hash` string, required
- `created_at_utc` timestamp, required
- `updated_at_utc` timestamp, required

`party_role` enum values:

- `seller`
- `buyer`

Rules:

- Reuse address rows by `party_role + address_hash`.
- `address_hash` is computed from normalized country code, postal code, city,
  and address lines.
- Keep role in the row so seller and buyer address reuse stays explicit.

### `vat_rate`

Stores configurable VAT rates.

Fields:

- `id` UUID, primary key
- `rate_percent` decimal, required
- `code` string, optional, unique
- `is_active` boolean, required
- `effective_from` date, optional
- `effective_to` date, optional
- `created_at_utc` timestamp, required

Seed values for MVP:

- `0`
- `5`
- `18`
- `27`

Rules:

- Import validation resolves VAT rate from this table.
- Business logic must not hardcode active VAT rates.
- Active lookup filters by `is_active` and effective date when dates exist.

### `import_batch`

Tracks one uploaded file or one generated XML batch.

Fields:

- `id` UUID, primary key
- `source_type` enum, required
- `file_name` string, required, max 255
- `payload_sha256` string, optional, max 64
- `payload_storage_key` string, optional, max 500
- `idempotency_key` string, optional, max 200
- `status` enum, required
- `total_invoices` integer, required, default 0
- `created_invoices` integer, required, default 0
- `skipped_invoices` integer, required, default 0
- `failed_invoices` integer, required, default 0
- `created_lines` integer, required, default 0
- `created_by_user_id` string, optional
- `created_at_utc` timestamp, required
- `completed_at_utc` timestamp, optional

`source_type` enum values:

- `upload`
- `generated_template`

`status` enum values:

- `pending`
- `completed`
- `completed_with_errors`
- `failed`

Rules:

- Store either raw XML in object storage and reference it with
  `payload_storage_key`, or store it in an equivalent payload table.
- Unique idempotency constraint is user or tenant scope plus
  `idempotency_key` when key is present.
- `completed` means all invoices created.
- `completed_with_errors` means at least one invoice was skipped or failed and
  at least one invoice was created or skipped as duplicate.
- `failed` means no invoice was created because of fatal file error or
  unrecoverable server-side processing failure.

### `invoice`

Stores invoice header data.

Fields:

- `id` UUID, primary key
- `import_batch_id` UUID, foreign key to `import_batch`, required
- `seller_id` UUID, foreign key to `seller`, required
- `seller_address_id` UUID, foreign key to `address`, required
- `invoice_number` string, required, max 50
- `direction` enum, required
- `issue_date` date, required
- `performance_date` date, optional
- `currency_code` string, required, max 3
- `exchange_rate` decimal, required
- `buyer_name` string, required, max 200
- `buyer_tax_number` string, optional, max 100
- `buyer_address_id` UUID, foreign key to `address`, required
- `net_total` decimal, required
- `vat_total` decimal, required
- `gross_total` decimal, required
- `source_line_count` integer, required
- `created_at_utc` timestamp, required
- `updated_at_utc` timestamp, required

`direction` enum values:

- `inbound`
- `outbound`

Constraints:

- Unique index on `(seller_id, invoice_number)`.
- `gross_total` equals `net_total + vat_total` within money rounding tolerance.
- `net_total`, `vat_total`, `gross_total`, `exchange_rate`, quantities, and unit
  prices use decimal precision suitable for money. Recommended EF Core
  precision: `decimal(18, 2)` for money and `decimal(18, 6)` for exchange rate.

Rules:

- Duplicate detection uses normalized seller tax number plus trimmed invoice
  number before `seller_id` is known, then enforces `(seller_id, invoice_number)`
  in the database.
- Invoice totals come from XML `<totals>` and must match line sums.

### `invoice_line`

Stores invoice line items.

Fields:

- `id` UUID, primary key
- `invoice_id` UUID, foreign key to `invoice`, required
- `line_number` integer, required
- `item_name` string, required, max 200
- `quantity` decimal, required
- `unit_price_net` decimal, required
- `net_total` decimal, required
- `vat_rate_id` UUID, foreign key to `vat_rate`, required
- `vat_rate_percent` decimal, required
- `vat_amount` decimal, required
- `gross_total` decimal, required
- `created_at_utc` timestamp, required

Constraints:

- Unique index on `(invoice_id, line_number)`.
- `net_total` equals `quantity * unit_price_net` within 0.01.
- `vat_amount` equals `net_total * vat_rate_percent / 100` within 0.01.
- `gross_total` equals `net_total + vat_amount` within 0.01.

### `import_error`

Stores validation and duplicate errors for uploaded or generated batches.

Fields:

- `id` UUID, primary key
- `import_batch_id` UUID, foreign key to `import_batch`, required
- `scope` enum, required
- `error_code` string, required
- `message` string, required
- `invoice_index` integer, optional
- `line_index` integer, optional
- `field_name` string, optional
- `xml_path` string, optional
- `seller_tax_number` string, optional
- `seller_name` string, optional
- `invoice_number` string, optional
- `created_at_utc` timestamp, required

`scope` enum values:

- `file`
- `invoice`
- `line`
- `seller`
- `buyer`
- `address`
- `vat_rate`

Rules:

- Error codes must match the API error response contract.
- Store enough context to display the failed invoice or line without reparsing
  XML.
- Do not store full raw XML in `import_error`.

## Relationships

- One `seller` has many `invoice` rows.
- One `address` can be reused by many invoices as `seller_address_id` or
  `buyer_address_id`.
- One `import_batch` has many `invoice` rows.
- One `import_batch` has many `import_error` rows.
- One `invoice` has many `invoice_line` rows.
- One `invoice_line` references one `vat_rate`.

## Import Flow Mapping

- Import API creates one `import_batch` with `source_type = upload`.
- Template API creates one `import_batch` with
  `source_type = generated_template`.
- Import validation resolves sellers by tax number and addresses by normalized
  hash.
- Valid uploaded invoices create `seller`, `address`, `invoice`, and
  `invoice_line` rows.
- Validation failures and duplicates create `import_error` rows.
- Generated templates do not create production invoice rows until imported.

## Template And XML Rules

- XML root version `1.0` maps to this model.
- XML `<totals>` maps to invoice totals.
- XML seller address maps to `invoice.seller_address_id`.
- XML buyer address maps to `invoice.buyer_address_id`.
- XML line `vatRate` maps to both `invoice_line.vat_rate_id` and
  `invoice_line.vat_rate_percent`.
- Unknown XML fields must be rejected before persistence.

## API Contract Mapping

- `import_batch.status` maps to response `status`.
- Batch counters map to response `summary`.
- `import_error.error_code` maps to response `errors[].errorCode`.
- `import_error.field_name` maps to response `errors[].field`.
- `import_error.xml_path` maps to response `errors[].path`.
- `seller_tax_number`, `seller_name`, and `invoice_number` map to response error
  context fields.

## Validation Rules

- Enforce required fields before persistence.
- Enforce duplicate invoice uniqueness with a database unique index.
- Enforce positive quantity and non-negative amounts.
- Enforce configured active VAT rates.
- Enforce invoice and line total consistency in application validation before
  save. Database check constraints can mirror simple amount rules.
- Enforce `seller_address_id.party_role = seller` and
  `buyer_address_id.party_role = buyer` in application validation.

## Error Handling

- Domain persistence should expose typed errors or stable error codes, not only
  exception messages.
- Unique index violation on `(seller_id, invoice_number)` maps to
  `duplicate_invoice`.
- Missing active VAT rate maps to `invalid_vat_rate`.
- Total mismatch maps to `totals_mismatch`.
- Unexpected database failure rolls back the transaction.

## Logging And Audit

- Use `import_batch` and `import_error` as audit records.
- Application logs include batch ID, correlation ID, status, counters, and
  duration.
- Application logs must not include full XML, tax numbers, names, or addresses.
- Payload retention policy should be configurable.

## Idempotency And Retry

- Store `idempotency_key` when the API request supplies one.
- Exact replay with same idempotency key and user or tenant scope returns the
  existing batch result.
- Duplicate invoice unique index protects concurrent imports.
- Retrying after a partial-success import skips already-created invoices and can
  create previously failed invoices after data is corrected.

## Edge Cases

- Same seller tax number with changed seller name keeps existing seller row.
- Same normalized address reuses address row.
- Duplicate line number fails one invoice before persistence.
- Zero VAT rate is valid when active in `vat_rate`.
- Currency is stored even though MVP only accepts `HUF`.
- A generated template batch can later be uploaded and becomes a separate
  `upload` batch.

## Reporting Use

VAT declaration summaries can be produced from `invoice` and `invoice_line`
grouped by:

- reporting period
- invoice direction
- VAT rate
- seller

The summary remains derivable without storing a second copy of report data.

## Assumptions

- Tenant scoping is added to unique indexes if the wider application is
  multi-tenant.
- Payload storage can be a table or object storage; model keeps
  `payload_storage_key` neutral.
- Buyer master data is not normalized for MVP.

## Unit Test Strategy

- `GivenNewSeller_WhenImportPersists_ThenSellerCreatedByTaxNumber`
- `GivenExistingSeller_WhenNameDiffers_ThenExistingSellerReused`
- `GivenSameAddress_WhenImportPersists_ThenAddressReusedByHash`
- `GivenDuplicateInvoice_WhenSaving_ThenDuplicateInvoiceErrorReturned`
- `GivenValidInvoice_WhenSaved_ThenInvoiceAndLinesReferenceBatch`
- `GivenInvalidAddressRole_WhenValidated_ThenAddressRoleErrorReturned`
- `GivenVatRateInactive_WhenValidated_ThenInvalidVatRateReturned`
- `GivenIdempotencyReplay_WhenResolved_ThenExistingBatchReturned`

Mock repositories, clock, ID generator, storage, and user context. Do not mock
pure total calculators or address hash normalization tests.

## Contract Test Strategy

- Verify EF Core model constraints for unique seller tax number, unique invoice
  key, unique line number, required FKs, required fields, and decimal precision.
- Verify importer API response mapping from `import_batch` and `import_error`.
- Verify template API stores `generated_template` batches without production
  invoice rows.
- Keep golden database fixtures for valid import, duplicate invoice, validation
  failure, and generated template batch.
- Domain model owner owns database contract and migration compatibility.
