using VatReport.Api.Models.VatDeclarations;

namespace VatReport.Api.Services.VatDeclarations;

public sealed record VatDeclarationReportServiceResult(
    VatDeclarationReportResult? Report,
    IReadOnlyList<VatDeclarationReportError> Errors,
    int StatusCode)
{
    public bool Success => Report is not null;

    public static VatDeclarationReportServiceResult Ok(VatDeclarationReportResult report)
    {
        return new VatDeclarationReportServiceResult(report, [], StatusCodes.Status200OK);
    }

    public static VatDeclarationReportServiceResult BadRequest(IReadOnlyList<VatDeclarationReportError> errors)
    {
        return new VatDeclarationReportServiceResult(null, errors, StatusCodes.Status400BadRequest);
    }

    public static VatDeclarationReportServiceResult NotFound(VatDeclarationReportError error)
    {
        return new VatDeclarationReportServiceResult(null, [error], StatusCodes.Status404NotFound);
    }

    public static VatDeclarationReportServiceResult Failed(string errorCode, string message)
    {
        return new VatDeclarationReportServiceResult(
            null,
            [new VatDeclarationReportError(null, errorCode, message)],
            StatusCodes.Status500InternalServerError);
    }
}
