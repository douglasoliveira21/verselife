# The LifeVerse Financial Core (docs/financeiro/FASE-5.md). Build context: the repository root.
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY global.json ./
COPY financial-core/LifeVerse.FinancialCore.csproj financial-core/
RUN dotnet restore financial-core/LifeVerse.FinancialCore.csproj
COPY financial-core/ financial-core/
RUN dotnet publish financial-core/LifeVerse.FinancialCore.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine
WORKDIR /app
RUN addgroup -S financial && adduser -S financial -G financial
COPY --from=build /app .
USER financial
# 8443: mutual TLS, the only door to the ledger. 8080: plain, answers only /health.
EXPOSE 8443 8080
ENTRYPOINT ["dotnet", "LifeVerse.FinancialCore.dll"]
