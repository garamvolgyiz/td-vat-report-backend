# Bulk Invoice Template API LLD

## Purpose

Define the backend API that generates valid dummy XML files for bulk invoice
import testing.

## Scope

In scope:

- Generate XML compatible with `POST /api/v1/bulk-invoices/import`.
- Let testers choose invoice count and maximum line count.
- Use active VAT rates from the `vat_rate` table.
- Return generated XML directly from the API without storing metadata or payload.

Out of scope:

- Production invoice creation.
- Editing generated XML after creation.
- Non-XML template formats.

## Source Inputs

- Query parameter generator request, including optional issue date controls.
- Active VAT rates from `vat_rate`.
- XML contract in `docs/lld/api/bulk-invoice-template.xml`.
- Current UTC clock and random provider.

## Terms

- `Generated XML`: XML payload returned to the caller.
- `Line count range`: random line count from `1` to
  `maxNumberOfLinesPerInvoice`.
- `Issue date range`: inclusive date range from `issueDateFrom` to
  `issueDateTo`; generator chooses one date per invoice.

## API Contract

### GET `/api/v1/bulk-invoices/template`

Generates one XML document.

Query parameters:

```text
GET /api/v1/bulk-invoices/template?numberOfInvoices=10&maxNumberOfLinesPerInvoice=5&invoiceNumberPrefix=TEST-&issueDateFrom=2026-06-01&issueDateTo=2026-06-18
```

Query parameter rules:

- `numberOfInvoices` required, integer from `1` to `1000`.
- `maxNumberOfLinesPerInvoice` required, integer from `1` to `100`.
- `invoiceNumberPrefix` optional, string, trimmed, default empty.
- `issueDate` optional, ISO date `yyyy-MM-dd`; when present, every generated
  invoice uses this value as `<issueDate>`.
- `issueDateFrom` optional, ISO date `yyyy-MM-dd`.
- `issueDateTo` optional, ISO date `yyyy-MM-dd`.
- `issueDateFrom` and `issueDateTo` must be provided together.
- `issueDateFrom` must be less than or equal to `issueDateTo`.
- `issueDate` cannot be combined with `issueDateFrom` or `issueDateTo`.
- If `issueDateFrom` and `issueDateTo` are present, generator chooses a random
  issue date in the inclusive range for each invoice.
- If no issue date parameter is present, generator uses current UTC date as
  `<issueDate>` for every invoice.
- `invoiceNumberPrefix` max length is `20`.
- `invoiceNumberPrefix` may contain letters, digits, `.`, `_`, `/`, and `-`.
- Generated `invoiceNumber` is `{invoiceNumberPrefix}{generatedBaseNumber}`.
- Generator does not insert a separator after `invoiceNumberPrefix`; caller must
  include it in the prefix when needed.
- Resulting `invoiceNumber` must still be at most `50` characters.
- Generator chooses a random line count from `1..maxNumberOfLinesPerInvoice`
  for each invoice.
- Generator can randomize direction, seller, buyer, dates, VAT rate, quantity,
  and amounts within configured business limits.
- `issueDate` generation is controlled by the date rules above and must remain
  ISO `yyyy-MM-dd` in the XML.

Success response, HTTP `200`:

- Body is XML.
- `Content-Type: application/xml; charset=utf-8`.
- `Content-Disposition: attachment; filename="bulk-invoices-template.xml"`.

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

Optional wrapper response, if raw XML download is not used, can use:

```json
{
  "invoiceCount": 10,
  "generatedAtUtc": "2026-06-18T12:00:00Z",
  "downloadFileName": "bulk-invoices-template.xml",
  "xml": "<VatDeclarationImport version=\"1.0\">...</VatDeclarationImport>"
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
- Each generated `invoiceNumber` uses the optional `invoiceNumberPrefix` before
  the generated base number and remains unique inside the generated XML.
- Each invoice `issueDate` uses either the exact requested `issueDate`, a random
  date in `issueDateFrom..issueDateTo`, or current UTC date when no date
  parameter is provided.
- Each seller and buyer includes one address with correct `addressRole`.
- Each line includes `lineNumber`, `name`, `quantity`, `unitPriceNet`,
  `netTotal`, `vatRate`, `vatAmount`, and `grossTotal`.
- Invoice totals must equal the sum of generated lines.
- Line numbers start at `1` and are unique inside the invoice.

## Generation Flow

1. Validate query parameters.
2. Load active VAT rates from `vat_rate`.
3. Generate invoice headers, parties, addresses, lines, and totals.
4. Build invoice numbers with the validated optional prefix and generated base
   numbers.
5. Resolve the issue date strategy:
   - exact `issueDate`;
   - random inclusive date from `issueDateFrom..issueDateTo`;
   - current UTC date when no date parameter is supplied.
6. Generate one `issueDate` per invoice from the resolved strategy.
7. Serialize XML with deterministic element order and UTF-8 encoding.
8. Validate generated XML by the same XML parser and validator used by the
   import API.
9. Return XML body with download headers.

## Persistence

- No persistence is required for template generation.
- Do not write `import_batch`, generated XML, request metadata, payload hashes,
  or download records to the database.
- Do not create production `invoice` or `invoice_line` rows for generated
  templates.
- Generated XML can be imported later through the import API as a normal upload
  only when the caller submits it in a separate request.

## Validation Rules

- Query parameters required and must be valid integers.
- Reject invoice count outside `1..1000` with `invalid_range`.
- Reject max line count outside `1..100` with `invalid_range`.
- Reject `invoiceNumberPrefix` longer than `20` with `invalid_range`.
- Reject `invoiceNumberPrefix` containing unsupported characters with
  `invalid_format`.
- Reject `issueDate`, `issueDateFrom`, or `issueDateTo` not in `yyyy-MM-dd`
  format with `invalid_date`.
- Reject only one of `issueDateFrom` or `issueDateTo` being present with
  `missing_required_field`.
- Reject `issueDate` combined with `issueDateFrom` or `issueDateTo` with
  `invalid_combination`.
- Reject `issueDateFrom > issueDateTo` with `invalid_range`.
- Reject generated invoice numbers longer than `50` with `invalid_range`.
- Reject generation when no active VAT rates exist with `missing_vat_rates`.
- All generated amounts use `decimal` math and 0.01 rounding.
- Generated XML must pass import validator before response.

## Error Handling

- `missing_required_field`: required query parameter is missing.
- `invalid_format`: query parameter is not a valid integer.
- `invalid_format`: `invoiceNumberPrefix` contains unsupported characters.
- `invalid_date`: issue date parameter is not a valid ISO `yyyy-MM-dd` date.
- `invalid_combination`: exact `issueDate` is combined with issue date range
  parameters.
- `invalid_range`: numeric query parameter is outside allowed range.
- `invalid_range`: `issueDateFrom` is later than `issueDateTo`.
- `invalid_range`: `invoiceNumberPrefix` or generated invoice number exceeds
  allowed length.
- `missing_vat_rates`: no active VAT rates configured.
- `generation_failed`: unexpected generation or serialization failure.

## Logging And Audit

- Log template generation start and finish with correlation ID, user ID when
  available, invoice count, max line count, invoice number prefix length,
  issue date mode, issue date range bounds when provided, status, and duration.
- Do not log full generated XML or tax numbers.
- Do not persist generated payload references for audit or repeat download.

## Edge Cases

- `numberOfInvoices = 1` and `maxNumberOfLinesPerInvoice = 1` must generate a
  valid minimal XML.
- Maximum request `1000 * 100` lines must respect configured response and
  memory limits.
- VAT rate `0` must produce `vatAmount = 0.00` and `grossTotal = netTotal`.
- Generated inbound and outbound invoices both use seller-based duplicate keys
  when later imported.
- Empty `invoiceNumberPrefix` keeps existing generated invoice number format.
- `invoiceNumberPrefix=TEST-` generates invoice numbers such as
  `TEST-OUT-2026-0001`.
- `issueDate=2026-06-18` generates every invoice with
  `<issueDate>2026-06-18</issueDate>`.
- `issueDateFrom=2026-06-01&issueDateTo=2026-06-18` generates each invoice
  with an issue date inside that inclusive range.
- `issueDateFrom=2026-06-18&issueDateTo=2026-06-18` is valid and behaves like
  exact `issueDate` for issue date generation.
- Missing all issue date parameters uses current UTC date.

## .NET Implementation Notes

- Bind query parameters to `BulkInvoiceTemplateQuery`.
- Use services such as `BulkInvoiceTemplateService`,
  `GeneratedInvoiceFactory`, `BulkInvoiceXmlWriter`, and `VatRateResolver`.
- Reuse import DTOs, total calculator, and import validator where possible.
- Keep prefix validation in query validation before generation starts.
- Keep issue date parsing and combination validation in query validation before
  generation starts.
- Model parsed date selection as an exact date or inclusive range so generation
  code does not re-parse raw strings.
- Pass `CancellationToken` through generation and validation operations.

## Assumptions

- XML version `1.0` is the only generated MVP version.
- HUF is the generated MVP currency.
- Random generation does not need cryptographic randomness.
- Generated base invoice numbers keep the existing direction/year/sequence
  format, for example `OUT-2026-0001`.
- Issue date parameters control only generated `<issueDate>`. Generated
  `<performanceDate>` keeps existing generator behavior unless a separate
  request parameter is added.

## Unit Test Strategy

- `GivenValidRequest_WhenTemplateGenerated_ThenXmlPassesImportValidator`
- `GivenMinCounts_WhenTemplateGenerated_ThenOneInvoiceWithOneLineExists`
- `GivenMaxCounts_WhenTemplateGenerated_ThenCountersAndXmlAreConsistent`
- `GivenVatRateZero_WhenLineGenerated_ThenVatAmountIsZero`
- `GivenInvalidRange_WhenQueryValidated_ThenInvalidRangeErrorReturned`
- `GivenInvoiceNumberPrefix_WhenTemplateGenerated_ThenInvoiceNumbersStartWithPrefix`
- `GivenInvalidInvoiceNumberPrefix_WhenQueryValidated_ThenInvalidFormatErrorReturned`
- `GivenIssueDate_WhenTemplateGenerated_ThenEveryInvoiceUsesRequestedIssueDate`
- `GivenIssueDateRange_WhenTemplateGenerated_ThenEachInvoiceIssueDateIsInsideRange`
- `GivenNoIssueDateParameter_WhenTemplateGenerated_ThenIssueDateUsesCurrentUtcDate`
- `GivenInvalidIssueDate_WhenQueryValidated_ThenInvalidDateErrorReturned`
- `GivenPartialIssueDateRange_WhenQueryValidated_ThenMissingRequiredFieldErrorReturned`
- `GivenIssueDateAndRange_WhenQueryValidated_ThenInvalidCombinationErrorReturned`
- `GivenIssueDateFromAfterIssueDateTo_WhenQueryValidated_ThenInvalidRangeErrorReturned`
- `GivenNoActiveVatRates_WhenGenerated_ThenMissingVatRatesErrorReturned`
- `GivenTemplateGenerated_WhenCompleted_ThenNoDatabaseWritesOccur`

Mock clock, VAT rate query, and random provider. Do not mock pure XML
writer tests.

## Contract Test Strategy

- Keep `bulk-invoice-template.xml` as the sample-valid fixture.
- Validate generated XML against importer parser and validator.
- Verify optional `invoiceNumberPrefix` query parameter affects generated
  `invoiceNumber` values without changing XML shape.
- Verify optional `issueDate` query parameter affects generated `issueDate`
  values without changing XML shape.
- Verify optional `issueDateFrom` and `issueDateTo` query parameters generate
  invoice issue dates inside the inclusive range without changing XML shape.
- Verify `Content-Type`, `Content-Disposition`, status codes, and JSON error
  body.
- Verify generated XML remains backward compatible for XML version `1.0`.
- API provider owns route and response headers.
- Template API owns generated XML compatibility with importer API.
