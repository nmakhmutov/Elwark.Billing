using System.Security.Cryptography.X509Certificates;
using Billing.Tests.Shared;
using Billing.Worker.Security;
using Billing.Worker.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Billing.Worker.Tests;

public sealed class WorkerOptionsTests
{
    private const string SecureEndpoint = "https://api.test:8081";

    [Theory]
    [InlineData(WorkerServices.IntervalKey, "00:00:00", nameof(WorkerOptions.ClearExpiredCheckoutUrlsInterval))]
    [InlineData(WorkerServices.IntervalKey, "8.00:00:00", nameof(WorkerOptions.ClearExpiredCheckoutUrlsInterval))]
    [InlineData(
        WorkerServices.ProviderEventsIntervalKey,
        "00:00:00",
        nameof(WorkerOptions.ProcessProviderEventsInterval)
    )]
    [InlineData(
        WorkerServices.ProviderEventsIntervalKey,
        "8.00:00:00",
        nameof(WorkerOptions.ProcessProviderEventsInterval)
    )]
    [InlineData(
        WorkerServices.DeliveryIntervalKey,
        "00:00:00",
        nameof(WorkerOptions.DeliverBillingEventsInterval)
    )]
    [InlineData(
        WorkerServices.DeliveryIntervalKey,
        "8.00:00:00",
        nameof(WorkerOptions.DeliverBillingEventsInterval)
    )]
    [InlineData(WorkerServices.MaintenanceEndpointKey, "", "Maintenance:Endpoint")]
    [InlineData(WorkerServices.MaintenanceEndpointKey, "not-a-url", "Maintenance:Endpoint")]
    [InlineData(WorkerServices.MaintenanceEndpointKey, "ftp://api.test", "Maintenance:Endpoint")]
    [InlineData(WorkerServices.RootCertificateKey, "not-a-certificate", "Maintenance:RootCertificatePem")]
    [InlineData(
        WorkerServices.RootCertificateKey,
        "-----BEGIN CERTIFICATE-----\nAAAA\n-----END CERTIFICATE-----",
        "Maintenance:RootCertificatePem"
    )]
    [InlineData(WorkerServices.TokenEndpointKey, "", "MachineTokens:Endpoint")]
    [InlineData(WorkerServices.TokenEndpointKey, "http://identity.test/connect/token", "MachineTokens:Endpoint")]
    [InlineData(WorkerServices.ClientSecretKey, "", nameof(MachineTokenOptions.ClientSecret))]
    [InlineData(WorkerServices.ClientIdKey, "elwark.fit.worker", "MachineTokens:ClientId")]
    public async Task ValidateStartup_InvalidSetting_FailsNamingTheSetting(string key, string value, string setting)
    {
        await using var services = new WorkerServices().With(key, value).Build();
        var validator = services.GetRequiredService<IAsyncStartupValidator>();

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            validator.ValidateAsync(TestContext.Current.CancellationToken)
        );

        Assert.Contains(setting, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(WorkerServices.ClientSecret, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task ValidateStartup_PlainHttpMaintenanceOutsideDevelopment_Fails(string environment)
    {
        await using var services = new WorkerServices().In(environment).Build();
        var validator = services.GetRequiredService<IAsyncStartupValidator>();

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            validator.ValidateAsync(TestContext.Current.CancellationToken)
        );

        Assert.Contains("must be an HTTPS URI outside Development", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValidateStartup_HttpsWithPrivateRootInProduction_Succeeds()
    {
        using var authority = X509Certificate2.CreateAuthority("billing-test-root");
        await using var services = new WorkerServices()
            .In(Environments.Production)
            .With(WorkerServices.MaintenanceEndpointKey, SecureEndpoint)
            .With(WorkerServices.RootCertificateKey, authority.ExportCertificatePem())
            .Build();
        var validator = services.GetRequiredService<IAsyncStartupValidator>();

        var error = await Record.ExceptionAsync(() =>
            validator.ValidateAsync(TestContext.Current.CancellationToken)
        );

        Assert.Null(error);
    }
}
