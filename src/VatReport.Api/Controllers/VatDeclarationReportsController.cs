using Microsoft.AspNetCore.Mvc;
using VatReport.Api.Models.VatDeclarations;
using VatReport.Api.Services.VatDeclarations;

namespace VatReport.Api.Controllers;

[ApiController]
[Route("api/v1")]
public sealed class VatDeclarationReportsController(
    IVatDeclarationReportService reportService,
    IVatDeclarationPdfRenderer pdfRenderer,
    ILogger<VatDeclarationReportsController> logger) : ControllerBase
{
    private const string PdfFileName = "vat-declaration-report.pdf";

    /// <summary>
    /// Returns sellers available for VAT declaration report selection.
    /// </summary>
    [HttpGet("sellers")]
    [ProducesResponseType(typeof(SellerListResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<SellerListResponse>> Sellers(CancellationToken cancellationToken)
    {
        return Ok(await reportService.ListSellersAsync(cancellationToken));
    }

    /// <summary>
    /// Returns a JSON VAT declaration summary report.
    /// </summary>
    [HttpGet("vat-declarations/report")]
    [ProducesResponseType(typeof(VatDeclarationReportResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(VatDeclarationReportErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(VatDeclarationReportErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(VatDeclarationReportErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<VatDeclarationReportResult>> Report(
        [FromQuery] string? sellerId,
        [FromQuery] string? dateFrom,
        [FromQuery] string? dateTo,
        CancellationToken cancellationToken)
    {
        var result = await reportService.GenerateReportAsync(new VatDeclarationReportQuery(sellerId, dateFrom, dateTo), cancellationToken);
        return MapReportResult(result);
    }

    /// <summary>
    /// Returns a PDF VAT declaration summary report.
    /// </summary>
    [HttpGet("vat-declarations/report/pdf")]
    [Produces("application/pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(VatDeclarationReportErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(VatDeclarationReportErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(VatDeclarationReportErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ReportPdf(
        [FromQuery] string? sellerId,
        [FromQuery] string? dateFrom,
        [FromQuery] string? dateTo,
        CancellationToken cancellationToken)
    {
        var result = await reportService.GenerateReportAsync(new VatDeclarationReportQuery(sellerId, dateFrom, dateTo), cancellationToken);
        if (!result.Success)
        {
            return MapReportResult(result).Result!;
        }

        try
        {
            var bytes = await pdfRenderer.RenderAsync(result.Report!, cancellationToken);
            return File(bytes, "application/pdf", PdfFileName);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "VAT declaration PDF generation failed.");
            var error = new VatDeclarationReportErrorResponse([
                new VatDeclarationReportError(null, "pdf_generation_failed", "PDF generation failed.")
            ]);
            return StatusCode(StatusCodes.Status500InternalServerError, error);
        }
    }

    private ActionResult<VatDeclarationReportResult> MapReportResult(VatDeclarationReportServiceResult result)
    {
        if (result.Success)
        {
            return Ok(result.Report);
        }

        var response = new VatDeclarationReportErrorResponse(result.Errors);
        return StatusCode(result.StatusCode, response);
    }
}
