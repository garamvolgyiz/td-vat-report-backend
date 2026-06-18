# VAT Declaration Report API LLD

## Purpose

Define read-only backend APIs that list sellers and generate Hungarian VAT
declaration summary reports from invoices created by the bulk invoice importer.

## Scope

In scope:

- Return sellers for the report selector.
- Build one JSON VAT declaration summary for one seller and inclusive issue-date
  range.
- Build one PDF VAT declaration summary from the same report result.
- Reuse `seller`, `invoice`, `invoice_line`, and `vat_rate`.
- Group line totals by invoice `direction` and line VAT percentage.
- Return zero rows for VAT levels with no matching invoice lines.
- Version all report routes under `api/v1`.
- Add OpenAPI v1 paths and schemas for the new report APIs.

Out of scope:

- VAT declaration submission to an external authority.
- Editing imported invoices.
- Report snapshots, caching, or report history tables.
- Changing bulk invoice import persistence rules.

## Source Inputs

- `seller` rows from the VAT import domain model.
- `invoice` rows persisted by `POST /api/v1/bulk-invoices/import`.
- `invoice_line` rows persisted by the importer.
- `vat_rate` rows for configured VAT levels.
- Query parameters `sellerId`, `dateFrom`, and `dateTo`.
- Existing ASP.NET Core auth, API versioning convention, logging, and OpenAPI
  exposure.
- QuestPDF for PDF rendering.

## Terms

- `Seller list item`: one seller row returned for the UI selector.
- `Report period`: inclusive `DateOnly` range from `dateFrom` through `dateTo`.
- `VAT level`: numeric VAT percentage. Source is
  `invoice_line.vat_rate_percent`; configured universe is `vat_rate.rate_percent`.
- `Direction`: invoice direction. Allowed values are `inbound` and `outbound`.
- `Report row`: totals for one direction and one VAT level.
- `Zero row`: report row with zero money totals when no source lines exist.
- `Report result`: immutable DTO shared by JSON and PDF endpoints.

## Domain Model

No new persistent report model is required. Report generation must not write to
the database.

### DTOs

- `SellerListResponse`
  - `items`: `IReadOnlyList<SellerListItemDto>`
- `SellerListItemDto`
  - `id`: `Guid`
  - `name`: `string`
  - `taxNumber`: `string`
- `VatDeclarationReportQuery`
  - `sellerId`: raw query string
  - `dateFrom`: raw query string
  - `dateTo`: raw query string
- `VatDeclarationReportRequest`
  - `sellerId`: `Guid`
  - `dateFrom`: `DateOnly`
  - `dateTo`: `DateOnly`
- `VatDeclarationReportHeader`
  - `sellerId`: `Guid`
  - `sellerName`: `string`
  - `dateFrom`: `DateOnly`
  - `dateTo`: `DateOnly`
- `VatDeclarationReportRow`
  - `vatLevel`: `decimal`
  - `totalNetAmount`: `decimal`
  - `totalVatAmount`: `decimal`
  - `totalGrossAmount`: `decimal`
- `VatDeclarationReportResult`
  - `header`: `VatDeclarationReportHeader`
  - `inbound`: `IReadOnlyList<VatDeclarationReportRow>`
  - `outbound`: `IReadOnlyList<VatDeclarationReportRow>`
- `VatDeclarationReportErrorResponse`
  - `errors`: `IReadOnlyList<VatDeclarationReportError>`
- `VatDeclarationReportError`
  - `field`: `string?`
  - `errorCode`: `string`
  - `message`: `string`

### Services

- `IVatDeclarationReportService`
  - validates query, resolves seller, aggregates report rows.
- `IVatDeclarationPdfRenderer`
  - renders `VatDeclarationReportResult` to PDF bytes or stream.
- `VatDeclarationReportsController`
  - owns report routes and maps service results to HTTP responses.
- Optional `SellerQueryService`
  - owns seller selector query if keeping report service focused.

### Database Mapping

- `seller.id`, `seller.name`, `seller.tax_number` feed seller list and report
  header.
- `invoice.seller_id`, `invoice.direction`, and `invoice.issue_date` filter and
  group invoices.
- `invoice_line.invoice_id`, `invoice_line.vat_rate_percent`,
  `invoice_line.net_total`, `invoice_line.vat_amount`, and
  `invoice_line.gross_total` feed aggregation.
- `vat_rate.rate_percent`, `vat_rate.is_active`, `effective_from`, and
  `effective_to` feed configured VAT-level rows.

## API Contract

### 1. GET `/api/v1/sellers`

Returns all sellers for the report selector.

Query parameters:

- None.

Success response, HTTP `200`:

```json
{
  "items": [
    {
      "id": "8c4e5d7c-5bb1-4af2-9a19-c4c8d1df7ce2",
      "name": "ABC Kft.",
      "taxNumber": "12345678-2-42"
    },
    {
      "id": "b2f1a9c8-03cc-47aa-8dbe-7d6f1f6c2d91",
      "name": "Sample Trade Zrt.",
      "taxNumber": "22334455-2-42"
    }
  ]
}
```

Rules:

- Return every row from `seller`.
- Sort by `name` ascending, then `tax_number` ascending, then `id` ascending.
- Return `taxNumber` because seller names are not unique.
- Return `{ "items": [] }` when no sellers exist.

### 2. GET `/api/v1/vat-declarations/report`

Creates the JSON VAT declaration summary.

Query parameters:

- `sellerId` required, GUID.
- `dateFrom` required, ISO date `yyyy-MM-dd`.
- `dateTo` required, ISO date `yyyy-MM-dd`.

Success response, HTTP `200`:

```json
{
  "header": {
    "sellerId": "8c4e5d7c-5bb1-4af2-9a19-c4c8d1df7ce2",
    "sellerName": "ABC Kft.",
    "dateFrom": "2026-06-01",
    "dateTo": "2026-06-18"
  },
  "inbound": [
    {
      "vatLevel": 0,
      "totalNetAmount": 0.00,
      "totalVatAmount": 0.00,
      "totalGrossAmount": 0.00
    },
    {
      "vatLevel": 5,
      "totalNetAmount": 12500.00,
      "totalVatAmount": 625.00,
      "totalGrossAmount": 13125.00
    }
  ],
  "outbound": [
    {
      "vatLevel": 0,
      "totalNetAmount": 0.00,
      "totalVatAmount": 0.00,
      "totalGrossAmount": 0.00
    },
    {
      "vatLevel": 5,
      "totalNetAmount": 25000.00,
      "totalVatAmount": 1250.00,
      "totalGrossAmount": 26250.00
    }
  ]
}
```

Rules:

- `header.sellerName` comes from persisted `seller.name`.
- Echo `dateFrom` and `dateTo` as ISO dates.
- Filter by `invoice.issue_date >= dateFrom` and
  `invoice.issue_date <= dateTo`.
- Filter by `invoice.seller_id == sellerId`.
- Group only persisted valid invoices. `import_error` rows are not report input.
- Group by `invoice.direction` and `invoice_line.vat_rate_percent`.
- Aggregate from invoice lines, not invoice header totals.
- Use `decimal` math. Round response and PDF money values to 2 decimals with
  `MidpointRounding.AwayFromZero`.
- Sort rows by `vatLevel` ascending inside each direction.
- Return the same VAT-level set for `inbound` and `outbound`.

### 3. GET `/api/v1/vat-declarations/report/pdf`

Creates the PDF VAT declaration summary.

Query parameters:

- `sellerId` required, GUID.
- `dateFrom` required, ISO date `yyyy-MM-dd`.
- `dateTo` required, ISO date `yyyy-MM-dd`.

Success response, HTTP `200`:

- Body is PDF bytes.
- `Content-Type: application/pdf`.
- `Content-Disposition: attachment; filename="vat-declaration-report.pdf"`.

PDF structure:

- Header with seller name and report period.
- Inbound invoice table.
- Outbound invoice table.
- Columns:
  - `VatLevel`
  - `TotalNetAmount`
  - `TotalVatAmount`
  - `TotalGrossAmount`
- Include zero rows.
- Use invariant internal formatting, but display dates as `yyyy-MM-dd` and
  amounts with 2 decimals.
- Use the same `VatDeclarationReportResult` as the JSON endpoint.

## VAT-Level Resolution

Resolve VAT levels once per report request.

Include the union of:

- `vat_rate.rate_percent` where `is_active = true` and the rate is effective for
  any day in the requested report period.
- distinct `invoice_line.vat_rate_percent` joined through matching seller,
  direction, and issue-date-filtered invoices.

Effective-date rule:

- A VAT rate is effective for the report period when
  `(effective_from is null or effective_from <= dateTo)` and
  `(effective_to is null or effective_to >= dateFrom)`.
- If effective dates are not used, active rows still appear.

Ordering:

- Sort VAT levels numerically ascending.
- Do not hardcode MVP seed rates in report logic.

Empty universe rule:

- If no active/configured VAT level exists and no invoice line exists in the
  period, return empty `inbound` and `outbound` arrays.

## Validation Rules

### Shared Rules

- Validate raw query strings before aggregation.
- `sellerId` is required and must parse as `Guid`.
- `dateFrom` is required and must parse exactly as `yyyy-MM-dd`.
- `dateTo` is required and must parse exactly as `yyyy-MM-dd`.
- `dateFrom` must be less than or equal to `dateTo`.
- `sellerId` must reference an existing seller.
- Stop before aggregation when validation fails.

### Error Codes

- Missing `sellerId`, `dateFrom`, or `dateTo`: `missing_required_field`.
- Malformed `sellerId`: `invalid_format`.
- Malformed `dateFrom` or `dateTo`: `invalid_date`.
- `dateFrom > dateTo`: `invalid_range`.
- Existing GUID with no matching seller: `seller_not_found`.
- Unexpected PDF rendering failure: `pdf_generation_failed`.
- Unexpected report query failure: `report_generation_failed`.

## Error Handling

Use one stable JSON error body for JSON and PDF report endpoints.

```json
{
  "errors": [
    {
      "field": "sellerId",
      "errorCode": "invalid_format",
      "message": "Seller id must be a valid GUID."
    }
  ]
}
```

HTTP status codes:

- `200` for success.
- `400` for missing, malformed, or inconsistent query parameters.
- `404` when `sellerId` is valid but no seller exists.
- `401` or `403` when auth fails, if auth is enabled.
- `500` for unexpected server failure.

Rules:

- For `404`, return `VatDeclarationReportErrorResponse` with
  `seller_not_found`.
- PDF endpoint validation errors return JSON, not PDF.
- Do not expose exception messages in `message`.
- Use structured internal result types or typed exceptions. Do not branch on
  free-text messages.

## Import Flow

Not an import endpoint. Report-generation flow:

1. Accept request and bind raw query strings.
2. Validate required fields and parse values with invariant culture.
3. Resolve seller by `seller.id`.
4. Resolve VAT-level universe.
5. Run grouped line aggregation for matching invoices.
6. Merge grouped totals with VAT-level universe for both directions.
7. Build immutable `VatDeclarationReportResult`.
8. For JSON endpoint, return result directly.
9. For PDF endpoint, pass result to QuestPDF renderer and return file response.

Transaction rule:

- Use read-only queries.
- No explicit database transaction is required.
- Use `AsNoTracking`.
- Pass `CancellationToken` through EF Core and PDF generation.

## Template/XML Rules

Not applicable. Report endpoints consume persisted importer tables, not XML.

## OpenAPI Contract

Add these paths to `OpenApiDocuments.V1Json`:

- `/api/v1/sellers`
- `/api/v1/vat-declarations/report`
- `/api/v1/vat-declarations/report/pdf`

Add schemas:

- `SellerListResponse`
- `SellerListItemDto`
- `VatDeclarationReportResult`
- `VatDeclarationReportHeader`
- `VatDeclarationReportRow`
- `VatDeclarationReportErrorResponse`
- `VatDeclarationReportError`

OpenAPI rules:

- Query parameters use `type: string`, `format: uuid` for `sellerId`.
- Query parameters use `type: string`, `format: date` for dates.
- JSON report `200` references `VatDeclarationReportResult`.
- PDF report `200` content is `application/pdf` with binary string schema.
- `400` and `404` reference `VatDeclarationReportErrorResponse`.

## Logging And Audit

- Log report start and finish with correlation ID, seller ID, date range, status,
  duration, direction count, and VAT-level count.
- Do not log buyer details, invoice numbers, raw tax numbers, or line-level
  amounts.
- For PDF generation, log output byte length only at debug level.
- Use structured logging message templates.
- No audit rows are created because the report is read-only and reproducible.

## Idempotency And Retry

- Idempotency key is not applicable for `GET`.
- Requests are retry-safe because they are read-only.
- Concurrent imports may change results between requests. This is accepted for
  MVP because no report snapshot table exists.
- Future caching must include `sellerId`, `dateFrom`, `dateTo`, and data-change
  invalidation.

## Edge Cases

- No invoices in period returns all resolved VAT levels with zero totals for
  both directions.
- Seller exists but has no invoice rows returns header plus zero rows.
- Historical invoice lines with inactive VAT levels still appear when they exist
  in the period.
- Invoices for other sellers never affect totals or VAT-level resolution except
  active configured VAT rates.
- Unknown `invoice.direction` values are ignored and logged as data-quality
  warnings. Import validation should prevent them.
- Large date ranges use grouped database projection; do not load invoices and
  lines into memory.
- Decimal precision comes from EF `decimal(18, 2)` money columns and
  `decimal(5, 2)` VAT rate columns.
- A VAT percentage such as `5.50` remains numeric in JSON and PDF. Do not cast
  VAT levels to integer.

## Assumptions

- `invoice.issue_date` is the report period field.
- `invoice_line.vat_rate_percent` is the grouping key because it preserves the
  imported rate even if `vat_rate` changes later.
- Report totals are line sums and are not recalculated from quantities or header
  totals.
- The API uses default camel-case JSON serialization, matching existing bulk
  invoice responses.
- Auth and tenant scoping follow shared middleware when present. If tenant scope
  is later added to persistence, seller and invoice queries must filter by tenant.
- QuestPDF renders in memory for MVP.

## .NET Implementation Notes

- Add `Models/VatDeclarations` for report DTOs and errors.
- Add `Services/VatDeclarations/VatDeclarationReportService`.
- Add `Services/VatDeclarations/VatDeclarationPdfRenderer`.
- Add `Controllers/VatDeclarationReportsController`.
- Register report service and PDF renderer in `Program.cs`.
- Keep controller thin. Service owns validation and aggregation.
- Use `DateOnly.TryParseExact(..., "yyyy-MM-dd", CultureInfo.InvariantCulture,
  DateTimeStyles.None, out value)`.
- Use EF Core projections and `GroupBy`.
- Use one aggregation query grouped by direction and VAT percentage where
  practical.
- Use `ToListAsync(cancellationToken)` and `AsNoTracking()`.
- Keep QuestPDF references out of the aggregation service.

## Unit Test Strategy

- `GivenExistingSellers_WhenListRequested_ThenReturnsSortedSellerItems`
- `GivenNoSellers_WhenListRequested_ThenReturnsEmptyItemsArray`
- `GivenValidQuery_WhenReportRequested_ThenReturnsHeaderAndAggregatedRows`
- `GivenMissingVatLevel_WhenReportRequested_ThenReturnsZeroRow`
- `GivenMixedDirections_WhenReportRequested_ThenSeparatesInboundAndOutbound`
- `GivenSellerWithoutInvoices_WhenReportRequested_ThenReturnsZeroRows`
- `GivenHistoricalInactiveVatLevel_WhenReportRequested_ThenVatLevelAppears`
- `GivenDecimalVatLevel_WhenReportRequested_ThenVatLevelIsNotTruncated`
- `GivenOtherSellerInvoices_WhenReportRequested_ThenTotalsAreUnchanged`
- `GivenInvalidSellerId_WhenReportRequested_ThenInvalidFormatErrorReturned`
- `GivenMissingDateFrom_WhenReportRequested_ThenMissingRequiredFieldErrorReturned`
- `GivenMissingDateTo_WhenReportRequested_ThenMissingRequiredFieldErrorReturned`
- `GivenInvalidDate_WhenReportRequested_ThenInvalidDateErrorReturned`
- `GivenDateFromAfterDateTo_WhenReportRequested_ThenInvalidRangeErrorReturned`
- `GivenUnknownSeller_WhenReportRequested_ThenSellerNotFoundErrorReturned`
- `GivenValidResult_WhenPdfRendered_ThenContainsHeaderAndBothTables`
- `GivenPdfRequest_WhenRendered_ThenUsesSameAggregationAsJsonReport`

Mock clock only if timestamps are introduced. Mock PDF renderer in controller
tests. Do not mock pure aggregation helpers.

## Contract Test Strategy

- `GET /api/v1/sellers` returns HTTP `200` and `SellerListResponse`.
- `GET /api/v1/vat-declarations/report` returns HTTP `200` and
  `VatDeclarationReportResult`.
- `GET /api/v1/vat-declarations/report/pdf` returns HTTP `200`,
  `application/pdf`, and attachment disposition.
- Validation failures return HTTP `400` with
  `VatDeclarationReportErrorResponse`.
- Unknown seller returns HTTP `404` with `seller_not_found`.
- OpenAPI document exposes all three paths, query parameters, response schemas,
  and PDF content type.
- JSON field names remain camel case.
- Report responses stay stable when invoices are added for other sellers.
- PDF output is verified with text extraction or a golden fixture containing
  seller name, period, inbound table label, and outbound table label.
- API provider owns seller/report JSON and PDF HTTP contracts.
- Importer owns persisted invoice/table semantics used as report input.
