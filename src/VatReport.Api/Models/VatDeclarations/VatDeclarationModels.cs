namespace VatReport.Api.Models.VatDeclarations;

public sealed record SellerListResponse(IReadOnlyList<SellerListItemDto> Items);

public sealed record SellerListItemDto(Guid Id, string Name, string TaxNumber);

public sealed record VatDeclarationReportQuery(string? SellerId, string? DateFrom, string? DateTo);

public sealed record VatDeclarationReportRequest(Guid SellerId, DateOnly DateFrom, DateOnly DateTo);

public sealed record VatDeclarationReportHeader(Guid SellerId, string SellerName, DateOnly DateFrom, DateOnly DateTo);

public sealed record VatDeclarationReportRow(decimal VatLevel, decimal TotalNetAmount, decimal TotalVatAmount, decimal TotalGrossAmount);

public sealed record VatDeclarationReportResult(
    VatDeclarationReportHeader Header,
    IReadOnlyList<VatDeclarationReportRow> Inbound,
    IReadOnlyList<VatDeclarationReportRow> Outbound);

public sealed record VatDeclarationReportErrorResponse(IReadOnlyList<VatDeclarationReportError> Errors);

public sealed record VatDeclarationReportError(string? Field, string ErrorCode, string Message);
