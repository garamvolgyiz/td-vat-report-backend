# Bulk Invoice Import API LLD

This document defines the backend API for uploading invoice XML files and
persisting valid records for Hungarian VAT declaration processing.

## Goals

- Accept a bulk XML file with inbound and outbound invoices.
- Support multiple invoice lines per invoice.
- Support multiple VAT levels on different invoice lines.
- Validate the XML before persistence.
- Skip duplicate invoices when `Seller + InvoiceNumber` already exists.
- Persist valid data and return a structured validation error response for
  invalid records.
- Keep VAT rates configurable without code changes.

## API

### POST /api/v1/bulk-invoices/import

Upload a source XML document.

Request content type:

- `application/xml`
- `text/xml`
- `multipart/form-data` with a single `file` field, if the frontend uploads
  files through a browser form

Request body:

- XML document defined by `docs/lld/api/bulk-invoice-template.xml`

Behavior:

- Parse XML into a normalized import model.
- Validate file-level, invoice-level, address-level, seller-level, and
  line-level constraints.
- Create an import batch record.
- For each valid invoice:
  - resolve or create seller
  - resolve or create addresses
  - resolve VAT rate from database configuration
  - create invoice header and invoice lines
- If `Seller + InvoiceNumber` already exists, skip the invoice and add a
  duplicate error to the response.
- Continue processing the remaining invoices even if one invoice fails.

Response, HTTP 200:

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
      "message": "Invoice already exists for the same seller and invoice number.",
      "invoiceIndex": 4,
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
      "sellerName": "Sample Trade Zrt.",
      "invoiceNumber": "OUT-2026-0044"
    }
  ]
}
```

## Validation Response Contract

Validation errors must be returned in a structure that can be displayed after
upload.

Recommended response shape:

```json
{
  "importBatchId": "8b9f5d2c-7d1d-4a72-9f8f-2b7fdb6a1f27",
  "status": "failed",
  "errors": [
    {
      "scope": "file",
      "errorCode": "invalid_xml",
      "message": "XML document is not well formed.",
      "path": "/VatDeclarationImport"
    },
    {
      "scope": "invoice",
      "errorCode": "missing_required_field",
      "message": "Invoice number is required.",
      "invoiceIndex": 1,
      "field": "invoiceNumber"
    },
    {
      "scope": "line",
      "errorCode": "invalid_amount",
      "message": "Gross total must be greater than or equal to net total.",
      "invoiceIndex": 3,
      "lineIndex": 1,
      "field": "grossTotal"
    }
  ]
}
```

### Error object fields

- `scope` identifies the failing level: `file`, `invoice`, `line`, `seller`,
  `buyer`, `address`, or `vat_rate`.
- `errorCode` is a stable machine-readable code.
- `message` is a user-facing message.
- `path` is the XML path when available.
- `invoiceIndex` is the 1-based position in the uploaded XML.
- `lineIndex` is the 1-based line position inside the invoice.
- `field` identifies the failing field.
- `sellerName` and `invoiceNumber` help the UI locate the failing record.

## XML Contract

The XML structure must support:

- multiple invoices per file
- inbound and outbound invoice direction
- multiple lines per invoice
- line-specific VAT rate
- seller and buyer parties
- seller and buyer addresses
- net, VAT, and gross totals

Example structure:

```xml
<VatDeclarationImport version="1.0">
  <invoices>
    <invoice>
      <direction>outbound</direction>
      <invoiceNumber>INV-2026-0001</invoiceNumber>
      <issueDate>2026-06-18</issueDate>
      <performanceDate>2026-06-18</performanceDate>
      <currency>HUF</currency>
      <exchangeRate>1.000000</exchangeRate>
      <seller>
        <name>Seller Kft.</name>
        <taxNumber>12345678-2-42</taxNumber>
      </seller>
      <buyer>
        <name>Buyer Zrt.</name>
        <taxNumber>87654321-1-42</taxNumber>
      </buyer>
      <lines>
        <line>
          <lineNumber>1</lineNumber>
          <name>Service fee</name>
          <quantity>1.00</quantity>
          <unitPriceNet>10000.00</unitPriceNet>
          <netTotal>10000.00</netTotal>
          <vatRate>27</vatRate>
          <vatAmount>2700.00</vatAmount>
          <grossTotal>12700.00</grossTotal>
        </line>
      </lines>
    </invoice>
  </invoices>
</VatDeclarationImport>
```

The concrete template file lives in `docs/lld/api/bulk-invoice-template.xml`.

## Validation Rules

### File level

- XML must be well formed.
- Root element must be `VatDeclarationImport`.
- `version` must be present.
- File must contain at least one `<invoice>`.

### Invoice level

- `direction` required, allowed values: `inbound`, `outbound`.
- `invoiceNumber` required, trimmed, max 50 chars.
- `issueDate` required, ISO date.
- `performanceDate` optional, ISO date when present.
- `currency` required, ISO 4217 code, default `HUF` for MVP.
- `exchangeRate` required for non-HUF invoices, positive decimal.
- `seller` required.
- `buyer` required.
- `lines` required and must contain at least one line.
- Invoice totals must equal the sum of invoice lines.
- Duplicate detection uses `Seller tax number + InvoiceNumber`.

### Seller level

- `name` required, max 200 chars.
- `taxNumber` required, Hungarian format or foreign tax identifier.
- Seller must be resolved or created before invoice persistence.

### Buyer level

- `name` required, max 200 chars.
- `taxNumber` optional for MVP.

### Address level

- `countryCode` required, ISO 3166-1 alpha-2.
- `postalCode` required, max 20 chars.
- `city` required, max 100 chars.
- `line1` required, max 200 chars.
- `line2` optional.
- `line3` optional.
- `addressRole` required when stored, allowed values: `seller`, `buyer`.

### Line level

- `lineNumber` required, positive integer.
- `name` required, simple text, max 200 chars.
- `quantity` required, decimal greater than 0.
- `unitPriceNet` required, decimal greater than or equal to 0.
- `netTotal` required, decimal greater than or equal to 0.
- `vatRate` required, must match a configured VAT rate.
- `vatAmount` required, decimal greater than or equal to 0.
- `grossTotal` required, decimal greater than or equal to `netTotal`.
- `netTotal` must equal `quantity * unitPriceNet` within rounding tolerance.
- `grossTotal` must equal `netTotal + vatAmount` within rounding tolerance.

### VAT rate rules

- Supported business rates for MVP: `0`, `5`, `18`, `27`.
- Rates must be read from the database, not hardcoded in business logic.
- New rates can be activated by data change only.

## Persistence Rules

- Store the raw file metadata in `import_batch`.
- Store the imported seller, addresses, invoices, and lines in normalized
  tables.
- Store per-row validation errors for failed imports if the implementation needs
  later auditability.
- Duplicate invoices must not create new invoice rows.

## MVP Notes

- XML is the canonical import format.
- The parser should be strict about structure and tolerant about whitespace.
- Business calculations should use decimal math only.
