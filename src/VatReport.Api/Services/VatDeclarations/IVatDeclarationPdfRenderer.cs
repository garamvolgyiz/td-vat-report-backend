using VatReport.Api.Models.VatDeclarations;

namespace VatReport.Api.Services.VatDeclarations;

public interface IVatDeclarationPdfRenderer
{
    Task<byte[]> RenderAsync(VatDeclarationReportResult report, CancellationToken cancellationToken);
}
