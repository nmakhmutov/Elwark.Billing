namespace Billing.Domain;

public readonly record struct Money
{
    public Money(long minorUnits, Currency currency)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minorUnits);
        if (currency.IsEmpty)
            throw new ArgumentException("A currency is required.", nameof(currency));

        MinorUnits = minorUnits;
        Currency = currency;
    }

    public long MinorUnits { get; private init; }

    public Currency Currency { get; private init; }

    public bool IsEmpty => Currency.IsEmpty;

    public decimal MajorUnits
    {
        get
        {
            var amount = (decimal)MinorUnits;
            for (var digit = 0; digit < Currency.MinorUnitDigits; digit++)
                amount /= 10;

            return amount;
        }
    }
}
