using Billing.Worker.Security;
using Billing.Worker.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Billing.Worker.Tests;

public sealed class WorkerOptionsTests
{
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
}
