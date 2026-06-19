# syntax=docker/dockerfile:1.7

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/VatReport.Api/VatReport.Api.csproj src/VatReport.Api/
RUN dotnet restore src/VatReport.Api/VatReport.Api.csproj

COPY . .
RUN dotnet publish src/VatReport.Api/VatReport.Api.csproj \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://+:5003 \
    DOTNET_EnableDiagnostics=0

EXPOSE 5003

COPY --from=build /app/publish .
USER $APP_UID

ENTRYPOINT ["dotnet", "VatReport.Api.dll"]

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS migrate
WORKDIR /src

COPY src/VatReport.Api/VatReport.Api.csproj src/VatReport.Api/
RUN dotnet restore src/VatReport.Api/VatReport.Api.csproj \
    && dotnet tool install --global dotnet-ef --version 10.0.0

COPY . .
ENV PATH="/root/.dotnet/tools:${PATH}"

ENTRYPOINT ["dotnet", "ef", "database", "update", "--context", "AppDbContext", "--project", "src/VatReport.Api/VatReport.Api.csproj", "--startup-project", "src/VatReport.Api/VatReport.Api.csproj"]
