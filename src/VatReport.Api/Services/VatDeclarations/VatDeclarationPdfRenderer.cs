using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using VatReport.Api.Models.VatDeclarations;

namespace VatReport.Api.Services.VatDeclarations;

public sealed class VatDeclarationPdfRenderer(ILogger<VatDeclarationPdfRenderer> logger) : IVatDeclarationPdfRenderer
{
    public Task<byte[]> RenderAsync(VatDeclarationReportResult report, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        QuestPDF.Settings.License = LicenseType.Community;

        var bytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(style => style.FontSize(10));

                page.Header().Column(column =>
                {
                    column.Item().Text("VAT Declaration Report").FontSize(18).SemiBold();
                    column.Item().PaddingTop(4).Text($"Seller: {report.Header.SellerName}");
                    column.Item().Text($"Period: {FormatDate(report.Header.DateFrom)} - {FormatDate(report.Header.DateTo)}");
                });

                page.Content().PaddingTop(24).Column(column =>
                {
                    column.Spacing(18);
                    column.Item().Text("Inbound").FontSize(13).SemiBold();
                    column.Item().Element(container => AddTable(container, report.Inbound));
                    column.Item().Text("Outbound").FontSize(13).SemiBold();
                    column.Item().Element(container => AddTable(container, report.Outbound));
                });
            });
        }).GeneratePdf();

        logger.LogDebug("VAT declaration PDF rendered with {ByteLength} bytes.", bytes.Length);
        return Task.FromResult(bytes);
    }

    private static void AddTable(IContainer container, IReadOnlyList<VatDeclarationReportRow> rows)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn();
                columns.RelativeColumn();
                columns.RelativeColumn();
                columns.RelativeColumn();
            });

            table.Header(header =>
            {
                header.Cell().Element(HeaderCell).Text("VatLevel");
                header.Cell().Element(HeaderCell).Text("TotalNetAmount");
                header.Cell().Element(HeaderCell).Text("TotalVatAmount");
                header.Cell().Element(HeaderCell).Text("TotalGrossAmount");
            });

            foreach (var row in rows)
            {
                table.Cell().Element(BodyCell).Text(row.VatLevel.ToString("0.##", CultureInfo.InvariantCulture));
                table.Cell().Element(BodyCell).Text(FormatMoney(row.TotalNetAmount));
                table.Cell().Element(BodyCell).Text(FormatMoney(row.TotalVatAmount));
                table.Cell().Element(BodyCell).Text(FormatMoney(row.TotalGrossAmount));
            }
        });
    }

    private static string FormatDate(DateOnly value)
    {
        return value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string FormatMoney(decimal value)
    {
        return value.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static IContainer HeaderCell(IContainer container)
    {
        return container.BorderBottom(1).BorderColor(Colors.Grey.Medium).PaddingVertical(4).DefaultTextStyle(style => style.SemiBold());
    }

    private static IContainer BodyCell(IContainer container)
    {
        return container.BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4);
    }
}
