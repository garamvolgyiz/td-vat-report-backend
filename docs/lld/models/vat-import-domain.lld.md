# VAT Import Domain Model LLD

This document defines the persistent model for invoice import, validation, and
VAT declaration reporting.

## Domain Goals

- Persist uploaded invoices and line items.
- Keep seller and address data normalized.
- Support inbound and outbound invoices.
- Keep VAT rates configurable without code changes.
- Track import batches and validation errors.
- Provide a clean base for VAT declaration summary generation later.

## Core Tables

### `seller`

Stores seller master data.

Fields:

- `id` UUID, primary key
- `name` string, required
- `tax_number` string, required, unique
- `created_at_utc` timestamp
- `updated_at_utc` timestamp

Rules:

- `name` must be trimmed and normalized.
- `tax_number` must be unique across sellers.

### `address`

Stores address data for both seller and buyer parties.

Fields:

- `id` UUID, primary key
- `party_role` enum, required
- `country_code` string, required
- `postal_code` string, required
- `city` string, required
- `line1` string, required
- `line2` string, optional
- `line3` string, optional
- `created_at_utc` timestamp
- `updated_at_utc` timestamp

`party_role` enum values:

- `seller`
- `buyer`

Rules:

- Address rows can be reused if the same normalized address is encountered.
- Keep role in the row so the UI can filter seller and buyer addresses.

### `vat_rate`

Stores configurable VAT rates.

Fields:

- `id` UUID, primary key
- `rate_percent` decimal, required
- `code` string, optional, unique
- `is_active` boolean
- `effective_from` date, optional
- `effective_to` date, optional
- `created_at_utc` timestamp

Seed values for MVP:

- `0`
- `5`
- `18`
- `27`

Rules:

- Import validation must resolve VAT rate from this table.
- Business logic must not hardcode the rate list.
- New rates are introduced by data change only.

### `import_batch`

Tracks one uploaded file or one generated XML batch.

Fields:

- `id` UUID, primary key
- `source_type` enum, required
- `file_name` string, required
- `file_hash` string, optional
- `status` enum, required
- `total_invoices` integer
- `created_invoices` integer
- `skipped_invoices` integer
- `failed_invoices` integer
- `created_lines` integer
- `created_at_utc` timestamp

`source_type` enum values:

- `upload`
- `generated_template`

`status` enum values:

- `pending`
- `completed`
- `completed_with_errors`
- `failed`

### `invoice`

Stores invoice header data.

Fields:

- `id` UUID, primary key
- `import_batch_id` UUID, foreign key to `import_batch`
- `seller_id` UUID, foreign key to `seller`
- `invoice_number` string, required
- `direction` enum, required
- `issue_date` date, required
- `performance_date` date, optional
- `currency_code` string, required
- `exchange_rate` decimal, required
- `buyer_name` string, required
- `buyer_tax_number` string, optional
- `buyer_address_id` UUID, foreign key to `address`, optional
- `net_total` decimal, required
- `vat_total` decimal, required
- `gross_total` decimal, required
- `source_line_count` integer, required
- `created_at_utc` timestamp
- `updated_at_utc` timestamp

`direction` enum values:

- `inbound`
- `outbound`

Constraints:

- Unique index on `(seller_id, invoice_number)`.
- `gross_total` must equal `net_total + vat_total`.
- `net_total`, `vat_total`, and `gross_total` use decimal money precision.

### `invoice_line`

Stores invoice line items.

Fields:

- `id` UUID, primary key
- `invoice_id` UUID, foreign key to `invoice`
- `line_number` integer, required
- `item_name` string, required
- `quantity` decimal, required
- `unit_price_net` decimal, required
- `net_total` decimal, required
- `vat_rate_id` UUID, foreign key to `vat_rate`
- `vat_rate_percent` decimal, required
- `vat_amount` decimal, required
- `gross_total` decimal, required
- `created_at_utc` timestamp

Constraints:

- Unique index on `(invoice_id, line_number)`.
- `net_total` must equal `quantity * unit_price_net`.
- `gross_total` must equal `net_total + vat_amount`.

### `import_error`

Stores validation errors for uploaded or generated batches.

Fields:

- `id` UUID, primary key
- `import_batch_id` UUID, foreign key to `import_batch`
- `scope` enum, required
- `error_code` string, required
- `message` string, required
- `invoice_index` integer, optional
- `line_index` integer, optional
- `field_name` string, optional
- `xml_path` string, optional
- `seller_name` string, optional
- `invoice_number` string, optional
- `created_at_utc` timestamp

`scope` enum values:

- `file`
- `invoice`
- `line`
- `seller`
- `buyer`
- `address`
- `vat_rate`

## Relationships

- One `seller` has many `invoice` rows.
- One `invoice` has many `invoice_line` rows.
- One `invoice` may reference one buyer address.
- One `import_batch` has many `invoice` rows and many `import_error` rows.
- One `invoice_line` references one `vat_rate`.

## Suggested API Mapping

- Bulk import API creates one `import_batch`.
- Uploaded invoices create `seller`, `address`, `invoice`, and
  `invoice_line` rows.
- Validation failures create `import_error` rows.
- Dummy XML generator creates a `generated_template` batch and may persist the
  generated payload for repeatable testing.

## Reporting Use

The VAT declaration summary can be produced from `invoice` and `invoice_line`
rows grouped by:

- reporting period
- invoice direction
- VAT rate
- seller

That keeps the summary derivable without storing a second copy of calculated
report data.
