using Billing.Application.Catalog;
using Billing.Application.Checkouts;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Offers;
using Billing.Domain.PaymentProviders;

namespace Billing.Application.Tests.Support;

internal sealed class InMemoryStore : IOfferRepository, IPaymentProviderRepository, ICheckoutRepository
{
    public List<Offer> Offers { get; } = [];

    public List<PaymentProvider> Providers { get; } = [];

    public List<Checkout> Checkouts { get; } = [];

    public bool AccountActive { get; set; } = true;

    public Action ProvidersLoading { get; set; } = () => { };

    public Task<Offer?> LoadForCreationAsync(SkuId sku, CancellationToken cancellationToken) =>
        LoadSharedAsync(sku, cancellationToken);

    public Task<PaymentProvider?> LoadForRegistrationAsync(ProviderId id, CancellationToken cancellationToken) =>
        Task.FromResult(Providers.SingleOrDefault(provider => provider.Id == id));

    public Task<Offer?> LoadForUpdateAsync(SkuId sku, CancellationToken cancellationToken) =>
        LoadSharedAsync(sku, cancellationToken);

    public Task<SkuId?> FindSkuAsync(PriceId id, CancellationToken cancellationToken) =>
        Task.FromResult(Offers
            .Where(offer => offer.Prices.Any(price => price.Id == id))
            .Select(offer => (SkuId?)offer.Sku)
            .SingleOrDefault());

    public void Remove(Offer offer) =>
        Offers.Remove(offer);

    public void Remove(OfferPrice price)
    {
    }

    public Task<PaymentProvider?> LoadForUpdateAsync(ProviderId id, CancellationToken cancellationToken) =>
        LoadForRegistrationAsync(id, cancellationToken);

    public Task<Offer?> LoadSharedAsync(SkuId sku, CancellationToken cancellationToken) =>
        Task.FromResult(Offers.SingleOrDefault(offer => offer.Sku == sku));

    public void Add(Offer offer) =>
        Offers.Add(offer);

    public Task<IReadOnlyList<PaymentProvider>> LoadSharedAsync(
        IReadOnlyList<ProviderId> ids,
        CancellationToken cancellationToken
    )
    {
        ProvidersLoading();

        return Task.FromResult<IReadOnlyList<PaymentProvider>>(
            Providers
                .Where(provider => ids.Contains(provider.Id))
                .ToArray()
        );
    }

    public void Add(PaymentProvider provider) =>
        Providers.Add(provider);

    public Task<AccountId?> FindOwnerAsync(CheckoutId id, CancellationToken cancellationToken) =>
        Task.FromResult<AccountId?>(Checkouts.SingleOrDefault(checkout => checkout.Id == id)?.AccountId);

    public Task<bool> LockActiveAccountAsync(AccountId accountId, CancellationToken cancellationToken) =>
        Task.FromResult(AccountActive);

    public Task<Checkout?> LoadCurrentAsync(
        ProductId productId,
        AccountId accountId,
        IdempotencyKey idempotencyKey,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult(Checkouts.SingleOrDefault(checkout => checkout.ProductId == productId
            && checkout.AccountId == accountId
            && checkout.IdempotencyKey == idempotencyKey
            && checkout.SupersededAt is null));

    public Task<Checkout?> LoadAsync(CheckoutId id, CancellationToken cancellationToken) =>
        Task.FromResult(Checkouts.SingleOrDefault(checkout => checkout.Id == id));

    public void Add(Checkout checkout) =>
        Checkouts.Add(checkout);
}
