using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VatReport.Api.Data;
using VatReport.Api.Domain;
using VatReport.Api.Options;
using VatReport.Api.Services.BulkInvoices;

namespace VatReport.Api.Tests.Unit;

public sealed class BulkInvoiceImportServiceTests
{
    [Fact]
    public async Task GetOrCreateAddressAsync_reuses_unsaved_tracked_address()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(dbContext);
        var address = new ValidatedAddress("seller", "HU", "1111", "Budapest", "Example street 1.", null, null);
        var tracked = new Address
        {
            Id = Guid.NewGuid(),
            PartyRole = address.AddressRole,
            CountryCode = address.CountryCode,
            PostalCode = address.PostalCode,
            City = address.City,
            Line1 = address.Line1,
            AddressHash = BulkInvoiceImportService.ComputeAddressHash(address),
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };
        dbContext.Addresses.Add(tracked);

        var result = await InvokePrivateAsync<Address>(
            service,
            "GetOrCreateAddressAsync",
            address,
            CancellationToken.None);

        Assert.Same(tracked, result);
    }

    [Fact]
    public async Task GetOrCreateSellerAsync_reuses_unsaved_tracked_seller()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(dbContext);
        var party = new ValidatedParty(
            "Generated Seller Kft.",
            "10000001-2-42",
            new ValidatedAddress("seller", "HU", "1111", "Budapest", "Example street 1.", null, null));
        var tracked = new Seller
        {
            Id = Guid.NewGuid(),
            Name = party.Name,
            TaxNumber = "10000001-2-42",
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };
        dbContext.Sellers.Add(tracked);

        var result = await InvokePrivateAsync<Seller>(
            service,
            "GetOrCreateSellerAsync",
            party,
            tracked.TaxNumber,
            CancellationToken.None);

        Assert.Same(tracked, result);
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=vat_report_test;Username=vat_report;Password=change_me")
            .Options;

        return new AppDbContext(options);
    }

    private static BulkInvoiceImportService CreateService(AppDbContext dbContext)
    {
        return new BulkInvoiceImportService(
            dbContext,
            new BulkInvoiceXmlParser(),
            new BulkInvoiceValidator(),
            Microsoft.Extensions.Options.Options.Create(new BulkInvoiceImportOptions()));
    }

    private static async Task<T> InvokePrivateAsync<T>(BulkInvoiceImportService service, string methodName, params object[] arguments)
    {
        var method = typeof(BulkInvoiceImportService).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);

        var task = Assert.IsAssignableFrom<Task<T>>(method!.Invoke(service, arguments));

        return await task;
    }
}
