using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Grpc.Core;

namespace Billing.Integration.Tests.Api.Operations;

public sealed class UnregisteredFakeOperationsTests(PostgresFixture postgres) : OperationsTest(postgres)
{
    private protected override Dictionary<string, string?> Settings()
    {
        var settings = base.Settings();
        settings["Billing:Providers:Fake:Enabled"] = bool.FalseString;

        return settings;
    }

    [Fact]
    public async Task SetProvider_FakeAdapterNotRegistered_ReturnsFailedPrecondition()
    {
        var request = Request(enabled: true);

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.SetProviderAsync(request, Admin));

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Equal("PROVIDER_ADAPTER_MISSING", DetailOf(error).Code);
    }

    [Fact]
    public async Task SetProvider_DisablingWithoutAdapter_DisablesTheProvider()
    {
        var request = Request(enabled: false);

        await Operations.SetProviderAsync(request, Admin);

        var response = await Operations.ListProvidersAsync(new ListProvidersRequest(), Admin);
        Assert.False(Assert.Single(response.Providers).Enabled);
    }

    private static SetProviderRequest Request(bool enabled) =>
        new()
        {
            Provider = new Provider
            {
                ProviderId = WireProvider(),
                Enabled = enabled,
                Priority = 10,
                Currencies = { "EUR" }
            }
        };
}
