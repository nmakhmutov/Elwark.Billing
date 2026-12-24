using System.Collections.Immutable;
using Billing.Domain.Extensions;

namespace Billing.Domain.PaymentProviders;

public sealed class PaymentProvider : AggregateRoot
{
    private PaymentProvider()
    {
    }

    public static ProviderId Fake { get; } = new("fake");

    public ProviderId Id { get; private set; }

    public bool Enabled { get; private set; }

    public int Priority { get; private set; }

    public ImmutableArray<Currency> Currencies { get; private set; } = [];

    public string? SecretReference { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static PaymentProvider Register(
        ProviderId id,
        int priority,
        IEnumerable<Currency> currencies,
        DateTimeOffset now
    )
    {
        if (id == default)
            throw PaymentProviderException.IdRequired();

        var accepted = Accepted(currencies);

        return new PaymentProvider
        {
            Id = id,
            Enabled = true,
            Priority = priority,
            Currencies = accepted,
            UpdatedAt = now.ToStoredPrecision()
        };
    }

    public void Configure(bool enabled, int priority, IEnumerable<Currency> currencies, DateTimeOffset now)
    {
        var accepted = Accepted(currencies);
        if (Enabled == enabled && Priority == priority && Currencies.SequenceEqual(accepted))
            return;

        Enabled = enabled;
        Priority = priority;
        Currencies = accepted;
        UpdatedAt = now.ToStoredPrecision();
    }

    public bool Accepts(Currency currency) =>
        Currencies.Contains(currency);

    public void Enable(DateTimeOffset now) =>
        SetEnabled(true, now);

    public void Disable(DateTimeOffset now) =>
        SetEnabled(false, now);

    private static ImmutableArray<Currency> Accepted(IEnumerable<Currency> currencies)
    {
        var accepted = currencies
            .Distinct()
            .ToImmutableArray();
        if (accepted.IsEmpty || accepted.Any(currency => currency.IsEmpty))
            throw PaymentProviderException.CurrenciesRequired();

        return accepted;
    }

    private void SetEnabled(bool enabled, DateTimeOffset now)
    {
        if (Enabled == enabled)
            return;

        Enabled = enabled;
        UpdatedAt = now.ToStoredPrecision();
    }
}
