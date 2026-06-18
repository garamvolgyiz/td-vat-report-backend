# Bulk Invoice Template API LLD

This document defines the generator API for producing dummy XML input files for
bulk VAT import testing.

## Goal

- Generate a valid XML document that can be uploaded to the bulk import API.
- Let testers control invoice count and line count range.
- Persist the generated dataset so the same template can be re-downloaded or
  audited later.

## API

### POST /api/v1/bulk-invoices/template

Request body:

```json
{
  "numberOfInvoices": 10,
  "maxNumberOfLinesPerInvoice": 5
}
```

Request rules:

- `numberOfInvoices` required, integer between `1` and `1000`.
- `maxNumberOfLinesPerInvoice` required, integer between `1` and `100`.
- The generator chooses a random line count from `1..maxNumberOfLinesPerInvoice`
  for each invoice.
- The generator can randomize invoice direction, VAT rate, and amounts within
  configured business limits.

Behavior:

- Generate a valid XML document compatible with the bulk import API.
- Persist the generated batch metadata and generated XML payload.
- Return the XML so the caller can download or immediately upload it.

Response, HTTP 200:

```xml
<?xml version="1.0" encoding="utf-8"?>
<VatDeclarationImport version="1.0">
  <invoices>
    <invoice>
      <direction>outbound</direction>
      <invoiceNumber>OUT-2026-0001</invoiceNumber>
      <issueDate>2026-06-18</issueDate>
      <performanceDate>2026-06-18</performanceDate>
      <currency>HUF</currency>
      <exchangeRate>1.000000</exchangeRate>
      <seller>
        <name>Generated Seller Kft.</name>
        <taxNumber>12345678-2-42</taxNumber>
      </seller>
      <buyer>
        <name>Generated Buyer Zrt.</name>
        <taxNumber>87654321-1-42</taxNumber>
      </buyer>
      <lines>
        <line>
          <lineNumber>1</lineNumber>
          <name>Generated item</name>
          <quantity>2.00</quantity>
          <unitPriceNet>1000.00</unitPriceNet>
          <netTotal>2000.00</netTotal>
          <vatRate>27</vatRate>
          <vatAmount>540.00</vatAmount>
          <grossTotal>2540.00</grossTotal>
        </line>
      </lines>
    </invoice>
  </invoices>
</VatDeclarationImport>
```

### Suggested response headers

- `Content-Type: application/xml`
- `Content-Disposition: attachment; filename="bulk-invoices-template.xml"`

## Persistence

- Save the generator request as a batch record.
- Save the generated XML content.
- Save the generated invoice and line records only if the implementation wants
  the dummy data to be reusable as seeded test data.
- Do not mix generated template rows with user-uploaded production imports unless
  they share the same batch model and are marked by source type.

## Recommended response model for metadata

If the API returns XML only, the metadata can be returned in headers or through a
separate status endpoint.

If the API returns JSON wrapper metadata, use:

```json
{
  "templateBatchId": "1c0f9cb7-6a1b-4a8e-8d3f-7f30e17d2c41",
  "invoiceCount": 10,
  "generatedAtUtc": "2026-06-18T12:00:00Z",
  "downloadFileName": "bulk-invoices-template.xml"
}
```

## MVP Notes

- Generated XML must follow the same schema as uploaded XML.
- Randomization must still produce internally consistent totals.
- Generator should use the same VAT rate lookup as the import API.
