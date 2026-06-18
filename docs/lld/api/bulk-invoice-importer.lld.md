# Bulk Invoice Import API LLD

## Purpose

Define the backend API that accepts bulk invoice XML, validates it, persists
valid invoices, and returns per-record import results for Hungarian VAT
declaration processing.

## Scope

In scope:

- Upload one XML file per request.
- Import inbound and outbound invoices.
- Import multiple invoice lines and line-specific VAT rates.
- Validate XML structure, invoice data, party data, address data, totals, and VAT
  rates before invoice persistence.
- Persist valid invoices and validation errors under one import batch.
- Skip duplicates using `seller.taxNumber + invoiceNumber`.
- Continue after recoverable invoice-level failures.

Out of scope:

- VAT declaration submission.
- Manual correction UI.
- Non-XML import formats.

## Source Inputs

- XML body from `application/xml` or `text/xml`.
- Uploaded XML file from `multipart/form-data` field `file`.
- XML contract in `docs/lld/api/bulk-invoice-template.xml`.
- Configured VAT rates from `vat_rate`.
- Existing sellers, addresses, invoices, and import batches from persistence.

## Terms

- `ImportBatch`: one uploaded XML file and its processing summary.
- `ImportInvoice`: one `<invoice>` node from XML.
- `ImportLine`: one `<line>` node from XML.
- `Duplicate invoice`: existing invoice with same seller tax number and invoice
  number.
- `Recoverable error`: invoice or line error that fails one invoice but lets the
  import continue.
- `Fatal error`: file-level error that prevents invoice parsing.

## API Contract

### POST `/api/v1/bulk-invoices/import`

Uploads a source XML document.

Headers:

- `Content-Type: application/xml`, `text/xml`, or `multipart/form-data`.
- `X-Correlation-Id` optional. Generate one if missing.
- `Idempotency-Key` optional. Recommended for retries.

Request body:

- XML document matching `docs/lld/api/bulk-invoice-template.xml`.
- For `multipart/form-data`, the XML file is sent in a single `file` field.

Success response, HTTP `200`:

```json
{
  "importBatchId": "8b9f5d2c-7d1d-4a72-9f8f-2b7fdb6a1f27",
  "fileName": "bulk-invoices.xml",
  "status": "completed_with_errors",
  "summary": {
    "totalInvoices": 12,
    "createdInvoices": 9,
    "skippedInvoices": 1,
    "failedInvoices": 2,
    "createdLines": 31
  },
  "errors": [
    {
      "scope": "invoice",
      "errorCode": "duplicate_invoice",
      "message": "Invoice already exists for the same seller tax number and invoice number.",
      "invoiceIndex": 4,
      "sellerTaxNumber": "12345678-2-42",
      "sellerName": "ABC Kft.",
      "invoiceNumber": "INV-2026-0012"
    },
    {
      "scope": "line",
      "errorCode": "invalid_vat_rate",
      "message": "VAT rate 17 is not configured.",
      "invoiceIndex": 7,
      "lineIndex": 2,
      "field": "vatRate",
      "sellerTaxNumber": "22334455-2-42",
      "sellerName": "Sample Trade Zrt.",
      "invoiceNumber": "OUT-2026-0044"
    }
  ]
}
```

Fatal validation response, HTTP `400`:

```json
{
  "importBatchId": "8b9f5d2c-7d1d-4a72-9f8f-2b7fdb6a1f27",
  "fileName": "bulk-invoices.xml",
  "status": "failed",
  "summary": {
    "totalInvoices": 0,
    "createdInvoices": 0,
    "skippedInvoices": 0,
    "failedInvoices": 0,
    "createdLines": 0
  },
  "errors": [
    {
      "scope": "file",
      "errorCode": "invalid_xml",
      "message": "XML document is not well formed.",
      "path": "/VatDeclarationImport"
    }
  ]
}
```

Other status codes:

- `401` or `403` when auth fails, if auth is enabled.
- `413` when body exceeds configured upload limit.
- `415` when content type is unsupported.
- `422` only when request is syntactically valid but cannot be processed before
  an import batch can be created.
- `500` for unexpected server failures.

## Response Error Object

- `scope`: `file`, `invoice`, `line`, `seller`, `buyer`, `address`, or
  `vat_rate`.
- `errorCode`: stable machine-readable code in snake case.
- `message`: user-facing message.
- `path`: XML path when available.
- `invoiceIndex`: 1-based invoice position in XML.
- `lineIndex`: 1-based line position inside invoice.
- `field`: XML field name in camel case.
- `sellerTaxNumber`: seller tax number when known.
- `sellerName`: seller name when known.
- `invoiceNumber`: invoice number when known.

## XML Rules

Root:

- Root element is `<VatDeclarationImport>`.
- Required `version` attribute. Supported value for MVP: `1.0`.
- No namespace for MVP.
- Unknown elements are rejected with `unknown_element`.
- Element order follows `bulk-invoice-template.xml`.
- Whitespace around text values is trimmed.

Invoice:

- `<invoices>` contains one or more `<invoice>`.
- `<invoice>` contains `direction`, `invoiceNumber`, `issueDate`,
  `performanceDate`, `currency`, `exchangeRate`, `totals`, `seller`, `buyer`,
  and `lines`.
- `<totals>` contains invoice-level `netTotal`, `vatTotal`, and `grossTotal`.
- `<seller>` and `<buyer>` each contain `name`, `taxNumber`, and `address`.
- `<address>` contains `addressRole`, `countryCode`, `postalCode`, `city`,
  `line1`, optional `line2`, and optional `line3`.
- `<lines>` contains one or more `<line>`.

## Import Flow

1. Accept request and read the XML stream asynchronously with cancellation.
2. Validate content type and configured file size limit.
3. Compute payload SHA-256 hash.
4. Create `import_batch` with `source_type = upload` and `status = pending`.
5. Parse XML with secure XML reader settings. Disable DTD and external entity
   resolution.
6. Validate root, version, structure, and required file-level nodes.
7. Map XML to immutable import DTOs.
8. Validate invoice, party, address, line, VAT rate, duplicate, and total rules.
9. Persist all valid invoices in one database transaction for the batch.
10. Persist `import_error` rows for duplicates and invalid invoices.
11. Update `import_batch` counters and final status.
12. Return summary and errors.

Transaction rule:

- Fatal file-level errors create or update an `import_batch` as `failed` when
  enough request metadata exists.
- Recoverable invoice-level errors do not rollback valid invoices.
- Unexpected persistence failure rolls back the database transaction and returns
  `500`.

## Validation Rules

### File Level

- XML must be well formed.
- Root element must be `VatDeclarationImport`.
- `version` required and equal to `1.0`.
- At least one `<invoice>` required.
- Empty file fails with `empty_file`.
- Malformed XML fails with `invalid_xml`.
- Unknown element fails with `unknown_element`.

### Invoice Level

- `direction` required. Allowed values: `inbound`, `outbound`.
- `invoiceNumber` required, trimmed, max 50 chars.
- `issueDate` required, ISO `yyyy-MM-dd`.
- `performanceDate` optional, ISO `yyyy-MM-dd` when present.
- `currency` required, ISO 4217 uppercase code. MVP accepts `HUF`.
- `exchangeRate` required, decimal greater than 0. Use `1.000000` for `HUF`.
- `totals` required.
- `seller` required.
- `buyer` required.
- `lines` required and must contain at least one line.
- Invoice `netTotal` equals sum of line `netTotal` within 0.01.
- Invoice `vatTotal` equals sum of line `vatAmount` within 0.01.
- Invoice `grossTotal` equals sum of line `grossTotal` within 0.01.
- Duplicate detection uses normalized seller tax number plus trimmed invoice
  number.

### Party Level

- Seller `name` required, max 200 chars.
- Seller `taxNumber` required, Hungarian tax number or foreign tax identifier.
- Buyer `name` required, max 200 chars.
- Buyer `taxNumber` optional for MVP.
- Seller and buyer `address` required for MVP.

### Address Level

- `addressRole` required. Seller address must be `seller`; buyer address must be
  `buyer`.
- `countryCode` required, ISO 3166-1 alpha-2 uppercase.
- `postalCode` required, max 20 chars.
- `city` required, max 100 chars.
- `line1` required, max 200 chars.
- `line2` optional, max 200 chars.
- `line3` optional, max 200 chars.

### Line Level

- `lineNumber` required, positive integer, unique inside invoice.
- `name` required, max 200 chars.
- `quantity` required, decimal greater than 0.
- `unitPriceNet` required, decimal greater than or equal to 0.
- `netTotal` required, decimal greater than or equal to 0.
- `vatRate` required and must match an active `vat_rate.rate_percent`.
- `vatAmount` required, decimal greater than or equal to 0.
- `grossTotal` required, decimal greater than or equal to `netTotal`.
- `netTotal` equals `quantity * unitPriceNet` within 0.01.
- `vatAmount` equals `netTotal * vatRate / 100` within 0.01.
- `grossTotal` equals `netTotal + vatAmount` within 0.01.

### VAT Rate Rules

- Seed MVP rates: `0`, `5`, `18`, `27`.
- Validation reads active rates from `vat_rate`.
- Business logic must not hardcode the active rate list.
- New rates are enabled by data change only.

## Error Handling

Stable error codes:

- `empty_file`
- `invalid_xml`
- `unsupported_version`
- `unknown_element`
- `missing_required_field`
- `invalid_format`
- `invalid_amount`
- `invalid_date`
- `invalid_currency`
- `invalid_address_role`
- `invalid_vat_rate`
- `totals_mismatch`
- `duplicate_invoice`
- `file_too_large`
- `unsupported_content_type`

Severity:

- File-level errors are fatal.
- Invoice, seller, buyer, address, VAT rate, duplicate, and line errors are
  recoverable for the batch.

## Persistence Rules

- Store request metadata, payload hash, source type, status, counters, and raw
  XML payload reference in `import_batch`.
- Resolve or create seller by normalized tax number.
- Resolve or create seller and buyer addresses by normalized address fields and
  role.
- Store seller and buyer address references on `invoice`.
- Store invoice lines with both `vat_rate_id` and imported
  `vat_rate_percent`.
- Store per-record validation errors in `import_error`.
- Duplicate invoices must not create invoice or invoice line rows.

## Logging And Audit

- Log import start and finish with correlation ID, import batch ID, user ID when
  available, file name, payload hash, counters, status, and duration.
- Log one warning per fatal file error.
- Do not log full XML payload, buyer names, seller names, addresses, or tax
  numbers in application logs.
- Persist detailed import errors in `import_error` for audit and UI display.

## Idempotency And Retry

- If `Idempotency-Key` is provided, store it on `import_batch` with user or
  tenant scope and return the original result for replay.
- If no idempotency key is provided, use payload hash plus user or tenant scope
  to detect exact replay when feasible.
- Duplicate invoice behavior is always retry-safe: existing invoices are
  skipped with `duplicate_invoice`.
- Do not partially reuse a failed batch ID for a new upload.

## Edge Cases

- Empty file returns `400` with `empty_file`.
- Valid XML with zero invoices returns `400` with `missing_required_field`.
- Very large file returns `413` before parsing.
- Duplicate line numbers fail the invoice.
- Same seller tax number with different seller name resolves to the existing
  seller and can log a warning for audit.
- Foreign seller tax identifiers are accepted as non-empty trimmed strings until
  stricter country-specific validation exists.
- Rounding tolerance is 0.01 in invoice currency.

## .NET Implementation Notes

- Use DTOs such as `BulkInvoiceImportRequest`, `ImportInvoiceDto`,
  `ImportLineDto`, `ImportPartyDto`, and `ImportAddressDto`.
- Use services such as `BulkInvoiceImportService`,
  `BulkInvoiceXmlParser`, `BulkInvoiceImportValidator`, and
  `VatRateResolver`.
- Use `decimal` for all amounts and rates.
- Use async EF Core calls and pass `CancellationToken`.
- Keep parsing, mapping, validation, persistence, and response building
  separate.

## Assumptions

- XML version `1.0` is the only supported MVP version.
- XML has no namespace for MVP.
- Auth and tenant scoping are handled by shared API middleware if present.
- HUF is the only accepted MVP currency, but the contract keeps `currency` and
  `exchangeRate` for later foreign-currency support.

## Unit Test Strategy

- `GivenValidXml_WhenImported_ThenCreatesBatchInvoicesLinesAndSummary`
- `GivenMalformedXml_WhenImported_ThenReturnsInvalidXmlFatalError`
- `GivenUnknownElement_WhenImported_ThenReturnsUnknownElementError`
- `GivenMissingRequiredField_WhenValidated_ThenReturnsStableFieldError`
- `GivenDuplicateSellerTaxNumberAndInvoiceNumber_WhenImported_ThenSkipsInvoice`
- `GivenInvalidVatRate_WhenValidated_ThenFailsOnlyThatInvoice`
- `GivenInvoiceTotalsMismatch_WhenValidated_ThenReturnsTotalsMismatch`
- `GivenDuplicateLineNumber_WhenValidated_ThenFailsInvoice`
- `GivenRetryWithIdempotencyKey_WhenImported_ThenReturnsOriginalResult`

Mock repositories, clock, ID generator, user context, and storage. Do not mock
pure mappers or total calculators.

## Contract Test Strategy

- Keep golden XML fixtures for valid import, malformed XML, unknown element,
  validation failure, duplicate replay, and totals mismatch.
- Validate route, method, content types, headers, status codes, success body, and
  error body against OpenAPI when available.
- Verify `bulk-invoice-template.xml` imports successfully.
- Verify response fields use camel case and stable error codes.
- API provider owns route and response contract.
- Template producer and XML importer jointly own XML v1.0 compatibility.
