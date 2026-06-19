using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using VatReport.Api.Data;
using VatReport.Api.OpenApi;
using VatReport.Api.Options;
using VatReport.Api.Services;
using VatReport.Api.Services.BulkInvoices;
using VatReport.Api.Services.VatDeclarations;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
});
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddOptions<ApiOptions>()
    .Bind(builder.Configuration.GetSection(ApiOptions.SectionName))
    .Validate(options => options.Port is > 0 and <= 65535, "Api:Port must be between 1 and 65535.")
    .ValidateOnStart();

builder.Services.AddOptions<AuthenticationOptions>()
    .Bind(builder.Configuration.GetSection(AuthenticationOptions.SectionName))
    .Validate(options => !options.Enabled || (!string.IsNullOrWhiteSpace(options.Authority) && !string.IsNullOrWhiteSpace(options.Audience)),
        "Authentication:Authority and Authentication:Audience are required when Authentication:Enabled is true.")
    .ValidateOnStart();

builder.Services.AddOptions<BulkInvoiceImportOptions>()
    .Bind(builder.Configuration.GetSection(BulkInvoiceImportOptions.SectionName))
    .Validate(options => options.MaxUploadBytes is > 0 and <= 100 * 1024 * 1024, "BulkInvoiceImport:MaxUploadBytes must be between 1 byte and 100 MiB.")
    .ValidateOnStart();

builder.Services.AddOptions<CorsOptions>()
    .Bind(builder.Configuration.GetSection(CorsOptions.SectionName))
    .Validate(options => options.AllowedOrigins.All(origin => Uri.TryCreate(origin, UriKind.Absolute, out _)),
        "Cors:AllowedOrigins entries must be absolute origins.")
    .ValidateOnStart();

var corsOptions = builder.Configuration.GetSection(CorsOptions.SectionName).Get<CorsOptions>() ?? new CorsOptions();
if (corsOptions.AllowedOrigins.Length > 0)
{
    builder.Services.AddCors(options =>
    {
        options.AddDefaultPolicy(policy =>
        {
            policy.WithOrigins(corsOptions.AllowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod();
        });
    });
}

var postgresConnectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres is missing.");

builder.WebHost.ConfigureKestrel(options =>
{
    var apiOptions = builder.Configuration.GetSection(ApiOptions.SectionName).Get<ApiOptions>() ?? new ApiOptions();
    options.ListenAnyIP(apiOptions.Port);
});

builder.Services.AddSingleton(NpgsqlDataSource.Create(postgresConnectionString));
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(postgresConnectionString));
builder.Services.AddScoped<IDatabaseReadinessCheck, PostgresDatabaseReadinessCheck>();
builder.Services.AddScoped<BulkInvoiceXmlParser>();
builder.Services.AddScoped<BulkInvoiceValidator>();
builder.Services.AddScoped<IBulkInvoiceImportService, BulkInvoiceImportService>();
builder.Services.AddScoped<IBulkInvoiceTemplateVatRateProvider, BulkInvoiceTemplateVatRateProvider>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IBulkInvoiceTemplateRandom, BulkInvoiceTemplateRandom>();
builder.Services.AddScoped<IBulkInvoiceTemplateService, BulkInvoiceTemplateService>();
builder.Services.AddScoped<IVatDeclarationReportService, VatDeclarationReportService>();
builder.Services.AddScoped<IVatDeclarationPdfRenderer, VatDeclarationPdfRenderer>();

var authenticationOptions = builder.Configuration.GetSection(AuthenticationOptions.SectionName).Get<AuthenticationOptions>() ?? new AuthenticationOptions();

builder.Services.AddAuthorization(options =>
{
    if (authenticationOptions.Enabled)
    {
        options.FallbackPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .Build();
    }
});

var authenticationBuilder = builder.Services.AddAuthentication(options =>
{
    if (authenticationOptions.Enabled)
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    }
});

if (authenticationOptions.Enabled)
{
    authenticationBuilder.AddJwtBearer(options =>
    {
        options.Authority = authenticationOptions.Authority;
        options.Audience = authenticationOptions.Audience;
        options.RequireHttpsMetadata = true;
    });
}

var app = builder.Build();

app.MapGet("/openapi/v1.json", () => Results.Text(OpenApiDocuments.V1Json, "application/json"))
    .AllowAnonymous();
app.MapGet("/swagger/v1/swagger.json", () => Results.Text(OpenApiDocuments.V1Json, "application/json"))
    .AllowAnonymous();
app.MapGet("/swagger", () => Results.Text(OpenApiDocuments.SwaggerHtml, "text/html"))
    .AllowAnonymous();

if (corsOptions.AllowedOrigins.Length > 0)
{
    app.UseCors();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

public partial class Program { }
