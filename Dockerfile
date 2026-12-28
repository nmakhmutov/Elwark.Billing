FROM mcr.microsoft.com/dotnet/sdk:11.0.100 AS sdk
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./

FROM sdk AS publish-worker
COPY src/Billing.Worker/*.csproj src/Billing.Worker/
RUN dotnet restore src/Billing.Worker
COPY src/Billing.Worker/ src/Billing.Worker/
COPY contracts/proto/ contracts/proto/
RUN dotnet publish src/Billing.Worker -c Release -o /publish --no-restore -p:UseAppHost=false

FROM sdk AS billing-projects
COPY src/Billing.Domain/*.csproj src/Billing.Domain/
COPY src/Billing.Application/*.csproj src/Billing.Application/
COPY src/Billing.Infrastructure/*.csproj src/Billing.Infrastructure/

FROM billing-projects AS publish-cli
COPY src/Billing.Cli/*.csproj src/Billing.Cli/
RUN dotnet restore src/Billing.Cli
COPY src/Billing.Domain/ src/Billing.Domain/
COPY src/Billing.Application/ src/Billing.Application/
COPY src/Billing.Infrastructure/ src/Billing.Infrastructure/
COPY src/Billing.Cli/ src/Billing.Cli/
RUN dotnet publish src/Billing.Cli -c Release -o /publish --no-restore -p:UseAppHost=false

FROM billing-projects AS publish-api
COPY src/Billing.Api/*.csproj src/Billing.Api/
RUN dotnet restore src/Billing.Api
COPY src/Billing.Domain/ src/Billing.Domain/
COPY src/Billing.Application/ src/Billing.Application/
COPY src/Billing.Infrastructure/ src/Billing.Infrastructure/
COPY src/Billing.Api/ src/Billing.Api/
COPY contracts/proto/ contracts/proto/
RUN dotnet publish src/Billing.Api -c Release -o /publish --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
USER $APP_UID
EXPOSE 8080

FROM runtime AS cli
COPY --from=publish-cli /publish/ ./
ENTRYPOINT ["dotnet", "Billing.Cli.dll"]

FROM runtime AS worker
COPY --from=publish-worker /publish/ ./
ENTRYPOINT ["dotnet", "Billing.Worker.dll"]

FROM runtime AS api
COPY --from=publish-api /publish/ ./
EXPOSE 8081
ENTRYPOINT ["dotnet", "Billing.Api.dll"]
