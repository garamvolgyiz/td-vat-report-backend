using Microsoft.AspNetCore.Mvc;
using VatReport.Api.Models.BulkInvoices;
using VatReport.Api.Services.BulkInvoices;

namespace VatReport.Api.Controllers;

[ApiController]
[Route("api/v1/bulk-invoices")]
public sealed class BulkInvoicesController(IBulkInvoiceImportService importService) : ControllerBase
{
    /// <summary>
    /// Imports inbound and outbound invoices from a VAT declaration XML document.
    /// </summary>
    [HttpPost("import")]
    [Consumes("application/xml", "text/xml", "multipart/form-data")]
    [ProducesResponseType(typeof(BulkInvoiceImportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(BulkInvoiceImportResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<BulkInvoiceImportResponse>> Import(CancellationToken cancellationToken)
    {
        var contentType = Request.ContentType ?? string.Empty;
        var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault();

        BulkInvoiceImportResponse response;
        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync(cancellationToken);
            var file = form.Files.GetFile("file");
            if (file is null)
            {
                return StatusCode(StatusCodes.Status415UnsupportedMediaType);
            }

            await using var stream = file.OpenReadStream();
            response = await importService.ImportAsync(stream, file.FileName, idempotencyKey, cancellationToken);
        }
        else if (contentType.StartsWith("application/xml", StringComparison.OrdinalIgnoreCase) ||
                 contentType.StartsWith("text/xml", StringComparison.OrdinalIgnoreCase))
        {
            response = await importService.ImportAsync(Request.Body, "bulk-invoices.xml", idempotencyKey, cancellationToken);
        }
        else
        {
            return StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        if (response.Status == "failed" && response.Summary.TotalInvoices == 0)
        {
            return BadRequest(response);
        }

        return Ok(response);
    }
}
