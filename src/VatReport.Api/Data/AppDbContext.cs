using Microsoft.EntityFrameworkCore;

namespace VatReport.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
}
