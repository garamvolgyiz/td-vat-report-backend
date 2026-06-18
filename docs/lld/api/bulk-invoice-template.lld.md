# Bulk Invoice Template API LLD

## Purpose

Define the backend API that generates valid dummy XML files for bulk invoice
import testing.

## Scope

In scope:

- Generate XML compatible with `POST /api/v1/bulk-invoices/import`.
- Let testers choose invoice count and maximum line count.
- Use active VAT rates from configuration.
- Persist generated batch metadata and XML payload for audit and download.

Out of scope:

- Production invoice creation.
- Editing generated XML after creation.
- Non-XML template formats.

## Source Inputs

- JSON generator request.
- Active VAT rates from `vat_rate`.
- XML contract in `docs/lld/api/bulk-invoice-template.xml`.
- Current UTC clock and ID generator.

## Terms

- `TemplateBatch`: `import_batch` row with `source_type = generated_template`.
- `Generated XML`: XML payload returned to the caller and stored with the batch.
- `Line count range`: random line count from `1` to
  `maxNumberOfLinesPerInvoice`.

## API Contract

### POST `/api/v1/bulk-invoices/template`

Generates one XML document.

Request:

```json
{
  "numberOfInvoices": 10,
  "maxNumberOfLinesPerInvoice": 5
}
```

Request rules:

- `numberOfInvoices` required, integer from `1` to `1000`.
- `maxNumberOfLinesPerInvoice` required, integer from `1` to `100`.
- Generator chooses a random line count from `1..maxNumberOfLinesPerInvoice`
  for each invoice.
- Generator can randomize direction, seller, buyer, dates, VAT rate, quantity,
  and amounts within configured business limits.

Success response, HTTP `200`:

- Body is XML.
- `Content-Type: application/xml; charset=utf-8`.
- `Content-Disposition: attachment; filename="bulk-invoices-template.xml"`.
- `X-Template-Batch-Id`: generated batch ID.

Validation error response, HTTP `400`:

```json
{
  "errors": [
    {
      "field": "numberOfInvoices",
      "errorCode": "invalid_range",
      "message": "Number of invoices must be between 1 and 1000."
    }
  ]
}
```

Optional metadata endpoint or wrapper response can use:

```json
{
  "templateBatchId": "1c0f9cb7-6a1b-4a8e-8d3f-7f30e17d2c41",
  "invoiceCount": 10,
  "generatedAtUtc": "2026-06-18T12:00:00Z",
  "downloadFileName": "bulk-invoices-template.xml"
}
```

Do not return JSON wrapper and raw XML in the same response.

## XML Rules

- Generated XML must match `bulk-invoice-template.xml`.
- Root element is `<VatDeclarationImport version="1.0">`.
- No namespace for MVP.
- Each invoice includes `direction`, `invoiceNumber`, `issueDate`,
  `performanceDate`, `currency`, `exchangeRate`, `totals`, `seller`, `buyer`,
  and `lines`.
- Each seller and buyer includes one address with correct `addressRole`.
- Each line includes `lineNumber`, `name`, `quantity`, `unitPriceNet`,
  `netTotal`, `vatRate`, `vatAmount`, and `grossTotal`.
- Invoice totals must equal the sum of generated lines.
- Line numbers start at `1` and are unique inside the invoice.

## Generation Flow

1. Validate JSON request.
2. Load active VAT rates from `vat_rate`.
3. Generate invoice headers, parties, addresses, lines, and totals.
4. Serialize XML with deterministic element order and UTF-8 encoding.
5. Validate generated XML by the same XML parser and validator used by the
   import API.
6. Persist `import_batch` with `source_type = generated_template`,
   `status = completed`, request metadata, counters, payload hash, and XML
   payload reference.
7. Return XML body with download headers.

## Persistence

- Save one `import_batch` per template generation.
- Store generator request values and XML payload reference on the batch or
  related storage.
- Do not create production `invoice` or `invoice_line` rows for generated
  templates.
- Generated batches can be imported later through the import API as normal
  upload batches.

## Validation Rules

- Request body required and must be valid JSON.
- Reject invoice count outside `1..1000` with `invalid_range`.
- Reject max line count outside `1..100` with `invalid_range`.
- Reject generation when no active VAT rates exist with `missing_vat_rates`.
- All generated amounts use `decimal` math and 0.01 rounding.
- Generated XML must pass import validator before response.

## Error Handling

- `invalid_json`: request body is not valid JSON.
- `missing_required_field`: required request field is missing.
- `invalid_range`: numeric request field is outside allowed range.
- `missing_vat_rates`: no active VAT rates configured.
- `generation_failed`: unexpected generation or serialization failure.

## Logging And Audit

- Log template generation start and finish with correlation ID, template batch
  ID, user ID when available, invoice count, max line count, status, and
  duration.
- Do not log full generated XML or tax numbers.
- Persist generated payload reference for audit and repeat download.

## Idempotency And Retry

- Template generation is not idempotent by default because generated values can
  differ per call.
- If `Idempotency-Key` is provided, return the same generated XML for replay in
  the same user or tenant scope.
- Replayed template generation must not create a second `import_batch`.

## Edge Cases

- `numberOfInvoices = 1` and `maxNumberOfLinesPerInvoice = 1` must generate a
  valid minimal XML.
- Maximum request `1000 * 100` lines must respect configured response and
  storage limits.
- VAT rate `0` must produce `vatAmount = 0.00` and `grossTotal = netTotal`.
- Generated inbound and outbound invoices both use seller-based duplicate keys
  when later imported.

## .NET Implementation Notes

- Use request DTO `BulkInvoiceTemplateRequest`.
- Use services such as `BulkInvoiceTemplateService`,
  `GeneratedInvoiceFactory`, `BulkInvoiceXmlWriter`, and `VatRateResolver`.
- Reuse import DTOs, total calculator, and import validator where possible.
- Use async persistence and pass `CancellationToken`.

## Assumptions

- XML version `1.0` is the only generated MVP version.
- HUF is the generated MVP currency.
- Random generation does not need cryptographic randomness.

## Unit Test Strategy

- `GivenValidRequest_WhenTemplateGenerated_ThenXmlPassesImportValidator`
- `GivenMinCounts_WhenTemplateGenerated_ThenOneInvoiceWithOneLineExists`
- `GivenMaxCounts_WhenTemplateGenerated_ThenCountersAndXmlAreConsistent`
- `GivenVatRateZero_WhenLineGenerated_ThenVatAmountIsZero`
- `GivenInvalidRange_WhenRequestValidated_ThenInvalidRangeErrorReturned`
- `GivenNoActiveVatRates_WhenGenerated_ThenMissingVatRatesErrorReturned`
- `GivenIdempotencyKeyReplay_WhenGenerated_ThenSameBatchAndXmlReturned`

Mock repositories, clock, ID generator, and random provider. Do not mock pure XML
writer tests.

## Contract Test Strategy

- Keep `bulk-invoice-template.xml` as the sample-valid fixture.
- Validate generated XML against importer parser and validator.
- Verify `Content-Type`, `Content-Disposition`, `X-Template-Batch-Id`, status
  codes, and JSON error body.
- Verify generated XML remains backward compatible for XML version `1.0`.
- API provider owns route and response headers.
- Template API owns generated XML compatibility with importer API.
