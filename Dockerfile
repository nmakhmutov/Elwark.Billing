FROM mcr.microsoft.com/dotnet/sdk:11.0.100 AS build
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Billing.Domain/*.csproj src/Billing.Domain/packages.lock.json src/Billing.Domain/
COPY src/Billing.Application/*.csproj src/Billing.Application/packages.lock.json src/Billing.Application/
COPY src/Billing.Infrastructure/*.csproj src/Billing.Infrastructure/packages.lock.json src/Billing.Infrastructure/
COPY src/Billing.Worker/*.csproj src/Billing.Worker/packages.lock.json src/Billing.Worker/
COPY src/Billing.Api/*.csproj src/Billing.Api/packages.lock.json src/Billing.Api/
RUN dotnet restore src/Billing.Api --locked-mode && dotnet restore src/Billing.Worker --locked-mode
COPY src/ src/
COPY contracts/proto/ contracts/proto/

FROM build AS publish-worker
RUN dotnet publish src/Billing.Worker -c Release -o /publish --no-restore -p:UseAppHost=false

FROM build AS publish-api
RUN dotnet publish src/Billing.Api -c Release -o /publish --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
USER $APP_UID
EXPOSE 8080

FROM runtime AS worker
COPY --from=publish-worker /publish/ ./
ENTRYPOINT ["dotnet", "Billing.Worker.dll"]

FROM runtime AS api
COPY --from=publish-api /publish/ ./
EXPOSE 8081
ENTRYPOINT ["dotnet", "Billing.Api.dll"]
