namespace VatReport.Api.OpenApi;

public static class OpenApiDocuments
{
    public const string V1Json = """
{
  "openapi": "3.0.3",
  "info": {
    "title": "VAT Report API",
    "version": "v1"
  },
  "paths": {
    "/api/v1/bulk-invoices/template": {
      "get": {
        "summary": "Generate bulk invoice XML template",
        "operationId": "generateBulkInvoiceTemplate",
        "parameters": [
          {
            "name": "numberOfInvoices",
            "in": "query",
            "required": true,
            "schema": { "type": "integer", "format": "int32", "minimum": 1, "maximum": 1000 }
          },
          {
            "name": "maxNumberOfLinesPerInvoice",
            "in": "query",
            "required": true,
            "schema": { "type": "integer", "format": "int32", "minimum": 1, "maximum": 100 }
          },
          {
            "name": "invoiceNumberPrefix",
            "in": "query",
            "required": false,
            "description": "Optional prefix prepended to generated invoice numbers. Allowed characters: letters, digits, '.', '_', '/', and '-'.",
            "schema": {
              "type": "string",
              "maxLength": 20,
              "pattern": "^[A-Za-z0-9._/-]*$",
              "example": "TEST-"
            }
          },
          {
            "name": "issueDate",
            "in": "query",
            "required": false,
            "description": "Exact issue date for every generated invoice. Cannot be combined with issueDateFrom or issueDateTo.",
            "schema": { "type": "string", "format": "date", "example": "2026-06-18" }
          },
          {
            "name": "issueDateFrom",
            "in": "query",
            "required": false,
            "description": "Inclusive lower issue date bound. Must be provided together with issueDateTo.",
            "schema": { "type": "string", "format": "date", "example": "2026-06-01" }
          },
          {
            "name": "issueDateTo",
            "in": "query",
            "required": false,
            "description": "Inclusive upper issue date bound. Must be provided together with issueDateFrom.",
            "schema": { "type": "string", "format": "date", "example": "2026-06-18" }
          }
        ],
        "responses": {
          "200": {
            "description": "Generated XML document.",
            "headers": {
              "Content-Disposition": {
                "schema": { "type": "string" },
                "description": "attachment; filename=\"bulk-invoices-template.xml\""
              }
            },
            "content": {
              "application/xml": {
                "schema": { "type": "string" }
              }
            }
          },
          "400": {
            "description": "Invalid generator parameters or missing active VAT rates.",
            "content": {
              "application/json": {
                "schema": { "$ref": "#/components/schemas/BulkInvoiceTemplateErrorResponse" }
              }
            }
          },
          "500": { "description": "Unexpected server failure." }
        }
      }
    },
    "/api/v1/bulk-invoices/import": {
      "post": {
        "summary": "Import bulk invoice XML",
        "operationId": "importBulkInvoices",
        "parameters": [
          {
            "name": "Idempotency-Key",
            "in": "header",
            "required": false,
            "schema": { "type": "string", "maxLength": 200 }
          },
          {
            "name": "X-Correlation-Id",
            "in": "header",
            "required": false,
            "schema": { "type": "string" }
          }
        ],
        "requestBody": {
          "required": true,
          "content": {
            "application/xml": {
              "schema": { "type": "string", "format": "binary" }
            },
            "text/xml": {
              "schema": { "type": "string", "format": "binary" }
            },
            "multipart/form-data": {
              "schema": {
                "type": "object",
                "required": [ "file" ],
                "properties": {
                  "file": { "type": "string", "format": "binary" }
                }
              }
            }
          }
        },
        "responses": {
          "200": {
            "description": "Import completed, possibly with invoice-level errors.",
            "content": {
              "application/json": {
                "schema": { "$ref": "#/components/schemas/BulkInvoiceImportResponse" }
              }
            }
          },
          "400": {
            "description": "Fatal XML validation failure.",
            "content": {
              "application/json": {
                "schema": { "$ref": "#/components/schemas/BulkInvoiceImportResponse" }
              }
            }
          },
          "413": { "description": "Payload exceeds configured upload limit." },
          "415": { "description": "Unsupported media type." },
          "500": { "description": "Unexpected server failure." }
        }
      }
    },
    "/api/v1/sellers": {
      "get": {
        "summary": "List sellers for VAT declaration reports",
        "operationId": "listSellers",
        "responses": {
          "200": {
            "description": "Sellers sorted by name, tax number, and id.",
            "content": {
              "application/json": {
                "schema": { "$ref": "#/components/schemas/SellerListResponse" }
              }
            }
          },
          "500": { "description": "Unexpected server failure." }
        }
      }
    },
    "/api/v1/vat-declarations/report": {
      "get": {
        "summary": "Generate VAT declaration JSON report",
        "operationId": "generateVatDeclarationReport",
        "parameters": [
          {
            "name": "sellerId",
            "in": "query",
            "required": true,
            "schema": { "type": "string", "format": "uuid" }
          },
          {
            "name": "dateFrom",
            "in": "query",
            "required": true,
            "schema": { "type": "string", "format": "date", "example": "2026-06-01" }
          },
          {
            "name": "dateTo",
            "in": "query",
            "required": true,
            "schema": { "type": "string", "format": "date", "example": "2026-06-18" }
          }
        ],
        "responses": {
          "200": {
            "description": "VAT declaration summary.",
            "content": {
              "application/json": {
                "schema": { "$ref": "#/components/schemas/VatDeclarationReportResult" }
              }
            }
          },
          "400": {
            "description": "Invalid query parameters.",
            "content": {
              "application/json": {
                "schema": { "$ref": "#/components/schemas/VatDeclarationReportErrorResponse" }
              }
            }
          },
          "404": {
            "description": "Seller was not found.",
            "content": {
              "application/json": {
                "schema": { "$ref": "#/components/schemas/VatDeclarationReportErrorResponse" }
              }
            }
          },
          "500": {
            "description": "Unexpected server failure.",
            "content": {
              "application/json": {
                "schema": { "$ref": "#/components/schemas/VatDeclarationReportErrorResponse" }
              }
            }
          }
        }
      }
    },
    "/api/v1/vat-declarations/report/pdf": {
      "get": {
        "summary": "Generate VAT declaration PDF report",
        "operationId": "generateVatDeclarationReportPdf",
        "parameters": [
          {
            "name": "sellerId",
            "in": "query",
            "required": true,
            "schema": { "type": "string", "format": "uuid" }
          },
          {
            "name": "dateFrom",
            "in": "query",
            "required": true,
            "schema": { "type": "string", "format": "date", "example": "2026-06-01" }
          },
          {
            "name": "dateTo",
            "in": "query",
            "required": true,
            "schema": { "type": "string", "format": "date", "example": "2026-06-18" }
          }
        ],
        "responses": {
          "200": {
            "description": "VAT declaration PDF.",
            "headers": {
              "Content-Disposition": {
                "schema": { "type": "string" },
                "description": "attachment; filename=\"vat-declaration-report.pdf\""
              }
            },
            "content": {
              "application/pdf": {
                "schema": { "type": "string", "format": "binary" }
              }
            }
          },
          "400": {
            "description": "Invalid query parameters.",
            "content": {
              "application/json": {
                "schema": { "$ref": "#/components/schemas/VatDeclarationReportErrorResponse" }
              }
            }
          },
          "404": {
            "description": "Seller was not found.",
            "content": {
              "application/json": {
                "schema": { "$ref": "#/components/schemas/VatDeclarationReportErrorResponse" }
              }
            }
          },
          "500": {
            "description": "Unexpected server failure.",
            "content": {
              "application/json": {
                "schema": { "$ref": "#/components/schemas/VatDeclarationReportErrorResponse" }
              }
            }
          }
        }
      }
    },
    "/health/live": {
      "get": {
        "summary": "Liveness check",
        "responses": { "200": { "description": "API process is live." } }
      }
    },
    "/health/ready": {
      "get": {
        "summary": "Readiness check",
        "responses": {
          "200": { "description": "API dependencies are ready." },
          "503": { "description": "A dependency is unavailable." }
        }
      }
    }
  },
  "components": {
    "schemas": {
      "BulkInvoiceImportResponse": {
        "type": "object",
        "required": [ "importBatchId", "fileName", "status", "summary", "errors" ],
        "properties": {
          "importBatchId": { "type": "string", "format": "uuid" },
          "fileName": { "type": "string" },
          "status": { "type": "string", "enum": [ "completed", "completed_with_errors", "failed" ] },
          "summary": { "$ref": "#/components/schemas/BulkInvoiceImportSummary" },
          "errors": {
            "type": "array",
            "items": { "$ref": "#/components/schemas/BulkInvoiceImportError" }
          }
        }
      },
      "BulkInvoiceImportSummary": {
        "type": "object",
        "required": [ "totalInvoices", "createdInvoices", "skippedInvoices", "failedInvoices", "createdLines" ],
        "properties": {
          "totalInvoices": { "type": "integer", "format": "int32" },
          "createdInvoices": { "type": "integer", "format": "int32" },
          "skippedInvoices": { "type": "integer", "format": "int32" },
          "failedInvoices": { "type": "integer", "format": "int32" },
          "createdLines": { "type": "integer", "format": "int32" }
        }
      },
      "BulkInvoiceImportError": {
        "type": "object",
        "required": [ "scope", "errorCode", "message" ],
        "properties": {
          "scope": { "type": "string", "enum": [ "file", "invoice", "line", "seller", "buyer", "address", "vat_rate" ] },
          "errorCode": { "type": "string" },
          "message": { "type": "string" },
          "path": { "type": "string", "nullable": true },
          "invoiceIndex": { "type": "integer", "nullable": true },
          "lineIndex": { "type": "integer", "nullable": true },
          "field": { "type": "string", "nullable": true },
          "sellerTaxNumber": { "type": "string", "nullable": true },
          "sellerName": { "type": "string", "nullable": true },
          "invoiceNumber": { "type": "string", "nullable": true }
        }
      },
      "BulkInvoiceTemplateErrorResponse": {
        "type": "object",
        "required": [ "errors" ],
        "properties": {
          "errors": {
            "type": "array",
            "items": { "$ref": "#/components/schemas/BulkInvoiceTemplateError" }
          }
        }
      },
      "BulkInvoiceTemplateError": {
        "type": "object",
        "required": [ "errorCode", "message" ],
        "properties": {
          "field": { "type": "string", "nullable": true },
          "errorCode": { "type": "string" },
          "message": { "type": "string" }
        }
      },
      "SellerListResponse": {
        "type": "object",
        "required": [ "items" ],
        "properties": {
          "items": {
            "type": "array",
            "items": { "$ref": "#/components/schemas/SellerListItemDto" }
          }
        }
      },
      "SellerListItemDto": {
        "type": "object",
        "required": [ "id", "name", "taxNumber" ],
        "properties": {
          "id": { "type": "string", "format": "uuid" },
          "name": { "type": "string" },
          "taxNumber": { "type": "string" }
        }
      },
      "VatDeclarationReportResult": {
        "type": "object",
        "required": [ "header", "inbound", "outbound" ],
        "properties": {
          "header": { "$ref": "#/components/schemas/VatDeclarationReportHeader" },
          "inbound": {
            "type": "array",
            "items": { "$ref": "#/components/schemas/VatDeclarationReportRow" }
          },
          "outbound": {
            "type": "array",
            "items": { "$ref": "#/components/schemas/VatDeclarationReportRow" }
          }
        }
      },
      "VatDeclarationReportHeader": {
        "type": "object",
        "required": [ "sellerId", "sellerName", "dateFrom", "dateTo" ],
        "properties": {
          "sellerId": { "type": "string", "format": "uuid" },
          "sellerName": { "type": "string" },
          "dateFrom": { "type": "string", "format": "date" },
          "dateTo": { "type": "string", "format": "date" }
        }
      },
      "VatDeclarationReportRow": {
        "type": "object",
        "required": [ "vatLevel", "totalNetAmount", "totalVatAmount", "totalGrossAmount" ],
        "properties": {
          "vatLevel": { "type": "number", "format": "decimal" },
          "totalNetAmount": { "type": "number", "format": "decimal" },
          "totalVatAmount": { "type": "number", "format": "decimal" },
          "totalGrossAmount": { "type": "number", "format": "decimal" }
        }
      },
      "VatDeclarationReportErrorResponse": {
        "type": "object",
        "required": [ "errors" ],
        "properties": {
          "errors": {
            "type": "array",
            "items": { "$ref": "#/components/schemas/VatDeclarationReportError" }
          }
        }
      },
      "VatDeclarationReportError": {
        "type": "object",
        "required": [ "errorCode", "message" ],
        "properties": {
          "field": { "type": "string", "nullable": true },
          "errorCode": { "type": "string" },
          "message": { "type": "string" }
        }
      }
    }
  }
}
""";

    public const string SwaggerHtml = """
<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8">
  <title>VAT Report API Swagger</title>
  <style>
    body { font-family: system-ui, sans-serif; margin: 2rem; line-height: 1.5; }
    pre { padding: 1rem; background: #f6f8fa; overflow: auto; }
  </style>
</head>
<body>
  <h1>VAT Report API Swagger</h1>
  <p>OpenAPI document: <a href="/swagger/v1/swagger.json">/swagger/v1/swagger.json</a></p>
  <pre id="spec">Loading...</pre>
  <script>
    fetch('/swagger/v1/swagger.json').then(r => r.text()).then(t => document.getElementById('spec').textContent = t);
  </script>
</body>
</html>
""";
}
