using System.Collections.Immutable;
using Billing.Application.Checkouts;
using Billing.Application.Checkouts.CreateCheckout;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Offers;
using Billing.Domain.PaymentProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Billing.Application.Tests.Support;

internal sealed class CheckoutScenario
{
    public const long BasePrice = 4900;
    public const long CountryPrice = 3900;

    private static readonly Currency Euro = new("EUR");

    public CheckoutScenario()
    {
        var now = Clock.GetUtcNow();
        Primary = new ScriptedProvider("primary");
        Secondary = new ScriptedProvider("secondary");
        Store.Add(PaymentProvider.Register(Primary.Id, 1, [Euro], now));
        Store.Add(PaymentProvider.Register(Secondary.Id, 2, [Euro], now));
        var offer = Offer.Create(Sku, Product, new SkuAttributes([new SkuAttribute("seats", "1")]), now);
        AddPrice(offer, BasePrice, null);
        AddPrice(offer, CountryPrice, new Country("DE"));
        Store.Add(offer);
    }

    public static ProductId Product { get; } = new("folio");

    public static SkuId Sku { get; } = new("folio.pro");

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    public InMemoryStore Store { get; } = new();

    public ScriptedProvider Primary { get; }

    public ScriptedProvider Secondary { get; }

    public Offer Offer => Store.Offers.Single();

    public static ProductClient Caller { get; } = new(Product, Origins("https://folio.example.test"));

    public static CreateCheckoutCommand Command(
        string key = "key",
        string returnUrl = "https://folio.example.test/done",
        string? country = null
    ) =>
        new(
            Caller,
            new AccountId(42),
            Sku,
            new IdempotencyKey(key),
            new ReturnUrl(returnUrl),
            country is null ? null : new Country(country)
        );

    public FakeUnitOfWork UnitOfWork { get; } = new();

    public Task<Result<CheckoutSession>> CreateAsync(CreateCheckoutCommand? command = null) =>
        CreateCancellableAsync(command ?? Command(), TestContext.Current.CancellationToken);

    public async Task<Result<CheckoutSession>> CreateCancellableAsync(
        CreateCheckoutCommand command,
        CancellationToken cancellationToken
    )
    {
        var handler = new CreateCheckoutCommandHandler(
            Store,
            Store,
            Store,
            [Primary, Secondary],
            UnitOfWork,
            new CheckoutPolicy(false),
            Clock,
            NullLogger<CreateCheckoutCommandHandler>.Instance
        );
        var result = await handler.Handle(command, cancellationToken);

        return result;
    }

    private static ImmutableArray<WebOrigin> Origins(string value) =>
        WebOrigin.TryParse(value, out var origin) ? [origin] : [];

    private void AddPrice(Offer offer, long amount, Country? country)
    {
        var id = new PriceId(Guid.CreateVersion7());
        var now = Clock.GetUtcNow();
        offer.AddPrice(id, new Money(amount, Euro), country, now);
        offer.AddProviderItem(id, Primary.Id, new ProviderItem($"item-{amount}"), 1, now);
        offer.AddProviderItem(id, Secondary.Id, new ProviderItem($"other-{amount}"), 1, now);
    }
}
