using VatReport.Api.Models.VatDeclarations;

namespace VatReport.Api.Services.VatDeclarations;

public interface IVatDeclarationReportService
{
    Task<SellerListResponse> ListSellersAsync(CancellationToken cancellationToken);

    Task<VatDeclarationReportServiceResult> GenerateReportAsync(VatDeclarationReportQuery query, CancellationToken cancellationToken);
}
