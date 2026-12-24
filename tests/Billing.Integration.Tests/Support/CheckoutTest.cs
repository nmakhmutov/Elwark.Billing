using Billing.Application.Providers;
using Billing.Domain.PaymentProviders;
using Elwark.Contracts.Billing.V1;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ProductId = Elwark.Contracts.Common.V1.ProductId;
using WireAccountId = Elwark.Contracts.Common.V1.AccountId;

namespace Billing.Integration.Tests.Support;

public abstract class CheckoutTest(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private protected const long Account = 42;
    private protected const string Key = "request-1";
    private protected const string ReturnUrl = TestProducts.FolioOrigin + "/purchase/done";
    private protected ApiHost Host { get; private set; } = null!;

    private protected GatedProvider Gated { get; } = new();

    private protected FakeTimeProvider Clock { get; } = new(TestTime.Now);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Postgres.SeedProviderAsync(PaymentProvider.Fake, 10);
        await Postgres.SeedOfferAsync(CatalogSeeding.Sku, TestProducts.Folio, PaymentProvider.Fake);
        Host = await ApiHost.StartAsync(
            Settings(),
            ConfigureServices
        );
    }

    private protected virtual void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton<IPaymentProvider, RejectingProvider>();
        services.AddSingleton<IPaymentProvider>(Gated);
    }

    private protected virtual Dictionary<string, string?> Settings() =>
        new()
        {
            ["ConnectionStrings:PostgreSQL"] = Postgres.ConnectionString,
            ["Billing:Providers:Fake:Enabled"] = bool.TrueString
        };

    public override async ValueTask DisposeAsync()
    {
        await Host.DisposeAsync();
        await base.DisposeAsync();
    }

    private protected static CreateCheckoutRequest CheckoutRequest(
        string sku = CatalogSeeding.Sku,
        string key = Key,
        string returnUrl = ReturnUrl,
        string? country = null
    )
    {
        var request = new CreateCheckoutRequest
        {
            AccountId = new WireAccountId { Value = Account },
            Sku = new SkuId { Value = sku },
            IdempotencyKey = key,
            ReturnUrl = returnUrl
        };
        if (country is not null)
            request.Country = country;

        return request;
    }

    private protected static ListOffersRequest OffersRequest(string product = TestProducts.Folio) =>
        new() { ProductId = new ProductId { Value = product } };

    private protected Task<CreateCheckoutResponse> CreateAsync(CreateCheckoutRequest? request = null) =>
        Host.CreateCheckoutAsync(TestTokens.Product(), request ?? CheckoutRequest());

    private protected Task<GetCheckoutResponse> ReadAsync(
        CheckoutId id,
        long account = Account,
        string client = TestProducts.FolioClient
    ) =>
        Host.GetCheckoutAsync(
            TestTokens.Product(client),
            new GetCheckoutRequest { AccountId = new WireAccountId { Value = account }, CheckoutId = id }
        );
}
