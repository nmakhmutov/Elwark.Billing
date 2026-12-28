using Billing.Domain.Extensions;

namespace Billing.Domain.Checkouts;

public sealed class Checkout : AggregateRoot
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    private Checkout()
    {
    }

    public CheckoutId Id { get; private set; }

    public ProductId ProductId { get; private set; }

    public AccountId AccountId { get; private set; }

    public IdempotencyKey? IdempotencyKey { get; private set; }

    public SkuId Sku { get; private set; }

    public Country? Country { get; private set; }

    public ReturnUrl? ReturnUrl { get; private set; }

    public PriceId PriceId { get; private set; }

    public Money Price { get; private set; }

    public SkuAttributes Attributes { get; private set; } = SkuAttributes.None;

    public ProviderId ProviderId { get; private set; }

    public ProviderItem ProviderItem { get; private set; }

    public HostedUrl? Url { get; private set; }

    public CheckoutStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? SupersededAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public ProviderOrderId? ProviderOrderId { get; private set; }

    public DateTimeOffset? DeclinedAt { get; private set; }

    public static Checkout Reserve(
        CheckoutId id,
        CheckoutRequest request,
        CheckoutQuote quote,
        DateTimeOffset expiresAt,
        DateTimeOffset now
    )
    {
        if (id.IsEmpty
            || request.ProductId == default
            || request.AccountId == default
            || request.IdempotencyKey.IsEmpty
            || request.Sku == default)
            throw CheckoutException.IdentityRequired();

        if (quote.PriceId.IsEmpty
            || quote.Price.IsEmpty
            || quote.ProviderId == default
            || quote.ProviderItem.IsEmpty
            || request.Country is { IsEmpty: true }
            || request.ReturnUrl.IsEmpty)
            throw CheckoutException.QuoteRequired();

        var createdAt = now.ToStoredPrecision();

        return new Checkout
        {
            Id = id,
            ProductId = request.ProductId,
            AccountId = request.AccountId,
            IdempotencyKey = request.IdempotencyKey,
            Sku = request.Sku,
            Country = request.Country,
            ReturnUrl = request.ReturnUrl,
            PriceId = quote.PriceId,
            Price = quote.Price,
            Attributes = quote.Attributes,
            ProviderId = quote.ProviderId,
            ProviderItem = quote.ProviderItem,
            Status = CheckoutStatus.Pending,
            CreatedAt = createdAt,
            ExpiresAt = expiresAt.ToStoredPrecision(),
            UpdatedAt = createdAt
        };
    }

    public bool Matches(CheckoutRequest request) =>
        Sku == request.Sku && Country == request.Country && ReturnUrl == request.ReturnUrl;

    public bool IsExpired(DateTimeOffset now) =>
        now >= ExpiresAt;

    public void RecordClosureCheck(DateTimeOffset now)
    {
        var checkedAt = now.ToStoredPrecision();
        UpdatedAt = checkedAt > UpdatedAt ? checkedAt : UpdatedAt.AddTicks(TimeSpan.TicksPerMicrosecond);
    }

    public CheckoutState StateAt(DateTimeOffset now) =>
        new(Status, Url, ExpiresAt, now);

    public void Host(HostedUrl url, DateTimeOffset now)
    {
        if (url.IsEmpty || !AwaitsSession(now))
            throw CheckoutException.NotPending();

        Url = url;
        UpdatedAt = now.ToStoredPrecision();
    }

    public void Fail(DateTimeOffset now)
    {
        if (Status != CheckoutStatus.Pending || Url is not null)
            throw CheckoutException.NotPending();

        Status = CheckoutStatus.Failed;
        UpdatedAt = now.ToStoredPrecision();
    }

    public void Supersede(DateTimeOffset now)
    {
        if (Status == CheckoutStatus.Completed)
            throw CheckoutException.AlreadyCompleted();

        if (SupersededAt is not null)
            return;

        SupersededAt = now.ToStoredPrecision();
        UpdatedAt = SupersededAt.Value;
    }

    public CheckoutPaymentResult ConfirmPayment(PaymentConfirmation payment, DateTimeOffset now)
    {
        if (payment.OrderId.IsEmpty)
            throw CheckoutException.PaymentRequired();

        if (payment.ProviderId != ProviderId)
            return new CheckoutPaymentResult.Mismatch();

        if (SupersededAt is not null)
            return new CheckoutPaymentResult.Superseded();

        if (Status == CheckoutStatus.Completed && ProviderOrderId != payment.OrderId)
            return new CheckoutPaymentResult.AlreadyPaid();

        if (payment.Amount != Price || payment.Item != ProviderItem)
            return new CheckoutPaymentResult.Mismatch();

        if (Status == CheckoutStatus.Completed)
            return new CheckoutPaymentResult.Repeated();

        Status = CheckoutStatus.Completed;
        ProviderOrderId = payment.OrderId;
        UpdatedAt = now.ToStoredPrecision();

        return new CheckoutPaymentResult.Completed();
    }

    public CheckoutDeclineResult Decline(PaymentConfirmation payment, DateTimeOffset now)
    {
        if (payment.OrderId.IsEmpty)
            throw CheckoutException.PaymentRequired();

        if (payment.ProviderId != ProviderId)
            return new CheckoutDeclineResult.Mismatch();

        if (Status == CheckoutStatus.Completed || SupersededAt is not null)
            return new CheckoutDeclineResult.Ignored();

        if (payment.Amount != Price || payment.Item is { } item && item != ProviderItem)
            return new CheckoutDeclineResult.Mismatch();

        if (DeclinedAt is null)
        {
            Status = CheckoutStatus.Failed;
            DeclinedAt = now.ToStoredPrecision();
            UpdatedAt = DeclinedAt.Value;
        }

        return new CheckoutDeclineResult.Declined();
    }

    public bool AwaitsSession(DateTimeOffset now) =>
        Status == CheckoutStatus.Pending && ReturnUrl is not null
        && Url is null && SupersededAt is null && !IsExpired(now);
}
