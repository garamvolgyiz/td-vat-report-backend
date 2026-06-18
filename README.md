# td-vat-report-backend

## Layout

- `src/VatReport.Api` - ASP.NET Core Web API
- `tests/VatReport.Api.Tests.Unit` - unit tests
- `tests/VatReport.Api.Tests.Contract` - HTTP contract tests
- `docs/lld/api/health.lld.md` - health endpoint contract
- `docs/lld/api/bulk-invoice-importer.lld.md` - bulk XML import API contract
- `docs/lld/api/bulk-invoice-template.lld.md` - dummy XML generator API contract
- `docs/lld/api/bulk-invoice-template.xml` - uploadable XML template sample
- `docs/lld/models/vat-import-domain.lld.md` - VAT import persistence model

## Run

```bash
Authentication__Enabled=false \
ConnectionStrings__Postgres='Host=localhost;Port=5432;Database=vat_report;Username=vat_report;Password=change_me' \
Api__Port=5003 \
dotnet run --project src/VatReport.Api/VatReport.Api.csproj
```

Set `Authentication__Enabled=true` plus `Authentication__Authority` and
`Authentication__Audience` when wiring real bearer auth.

## Database Migration

```bash
ConnectionStrings__Postgres='Host=localhost;Port=5432;Database=vat_report;Username=vat_report;Password=change_me' \
dotnet ef migrations add InitialCreate --context AppDbContext --project src/VatReport.Api/VatReport.Api.csproj --startup-project src/VatReport.Api/VatReport.Api.csproj
```

```bash
ConnectionStrings__Postgres='Host=localhost;Port=5432;Database=vat_report;Username=vat_report;Password=change_me' \
dotnet ef database update --context AppDbContext --project src/VatReport.Api/VatReport.Api.csproj --startup-project src/VatReport.Api/VatReport.Api.csproj
```
