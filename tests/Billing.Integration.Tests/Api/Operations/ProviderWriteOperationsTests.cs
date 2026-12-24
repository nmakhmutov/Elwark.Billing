using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Api.Operations;

public sealed class ProviderWriteOperationsTests(PostgresFixture postgres) : OperationsTest(postgres)
{
    private const string Reference = "vault://providers/fake";

    [Fact]
    public async Task SetProvider_NewSettings_ChangesTheProvider()
    {
        var request = Request(Fake, enabled: false, priority: 2, "USD", "EUR");

        await Operations.SetProviderAsync(request, Admin);

        var provider = await ProviderAsync(Fake);
        Assert.Equal(request.Provider, provider);
    }

    [Fact]
    public async Task SetProvider_NewProviderWithAdapter_CreatesIt()
    {
        var request = Request("gated", enabled: true, priority: 4, "EUR");

        await Operations.SetProviderAsync(request, Admin);

        Assert.Equal(request.Provider, await ProviderAsync("gated"));
    }

    [Fact]
    public async Task SetProvider_ExistingProvider_KeepsTheSecretReference()
    {
        await SetSecretReferenceAsync();

        await Operations.SetProviderAsync(Request(Fake, enabled: true, priority: 8, "EUR"), Admin);

        Assert.Equal(Reference, await SecretReferenceAsync());
    }

    [Fact]
    public async Task SetProvider_NewProviderWithoutAdapter_ReturnsFailedPrecondition()
    {
        var request = Request("stripe", enabled: false, priority: 1, "EUR");

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.SetProviderAsync(request, Admin));

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
    }

    [Fact]
    public async Task SetProvider_NoCurrencies_ReturnsInvalidArgument()
    {
        var request = Request(Fake, enabled: true, priority: 1);

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.SetProviderAsync(request, Admin));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Fact]
    public async Task SetProvider_NegativePriority_ReturnsInvalidArgument()
    {
        var request = Request(Fake, enabled: true, priority: -1, "EUR");

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.SetProviderAsync(request, Admin));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    private static SetProviderRequest Request(string id, bool enabled, int priority, params string[] currencies) =>
        new()
        {
            Provider = new Provider
            {
                ProviderId = WireProvider(id),
                Enabled = enabled,
                Priority = priority,
                Currencies = { currencies }
            }
        };

    private async Task<Provider> ProviderAsync(string id)
    {
        var response = await Operations.ListProvidersAsync(new ListProvidersRequest(), Admin);

        return response.Providers.Single(provider => provider.ProviderId.Value == id);
    }

    private async Task SetSecretReferenceAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await context.Set<PaymentProvider>()
            .ExecuteUpdateAsync(
                set => set.SetProperty(provider => provider.SecretReference, Reference),
                TestContext.Current.CancellationToken
            );
    }

    private async Task<string?> SecretReferenceAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        var reference = await context.Set<PaymentProvider>()
            .Select(provider => provider.SecretReference)
            .SingleAsync(TestContext.Current.CancellationToken);

        return reference;
    }
}
