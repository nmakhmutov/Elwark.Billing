namespace Billing.Domain.Tests.Values;

public sealed class MoneyTests
{
    private static readonly Currency Euro = new("EUR");

    [Theory]
    [InlineData(1)]
    [InlineData(long.MaxValue)]
    public void Constructor_PositiveAmount_KeepsIt(long minorUnits)
    {
        var money = new Money(minorUnits, Euro);

        Assert.Equal(minorUnits, money.MinorUnits);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(long.MinValue)]
    public void Constructor_NonPositiveAmount_Throws(long minorUnits)
    {
        Func<object> create = () => new Money(minorUnits, Euro);

        Assert.Throws<ArgumentOutOfRangeException>(create);
    }

    [Fact]
    public void Constructor_EmptyCurrency_Throws()
    {
        Func<object> create = () => new Money(1, default);

        Assert.Throws<ArgumentException>(create);
    }

    [Theory]
    [InlineData("EUR", "12345.67")]
    [InlineData("JPY", "1234567")]
    [InlineData("KWD", "1234.567")]
    [InlineData("CLF", "123.4567")]
    public void MajorUnits_CurrencyExponent_ShiftsTheAmount(string currency, string expected)
    {
        var money = new Money(1234567, new Currency(currency));

        var amount = money.MajorUnits;

        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), amount);
    }
}
