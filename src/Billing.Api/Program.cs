using Billing.Api.Hosting;

var builder = WebApplication.CreateBuilder(args);
builder.AddBillingApi();

await using var app = builder.Build();
if (args is ["--migrate-database"])
    await app.MigrateBillingDatabaseAsync();
else
    await app.MapBillingApi().RunAsync();

public partial class Program;
