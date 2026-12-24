using Billing.Domain.PaymentProviders;

namespace Billing.Domain.Tests.PaymentProviders;

public sealed class PaymentProviderTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddMinutes(1);
    private static readonly Currency Euro = new("EUR");
    private static readonly Currency Dollar = new("USD");

    private readonly PaymentProvider _provider = PaymentProvider.Register(PaymentProvider.Fake, 1, [Euro], Now);

    [Fact]
    public void Configure_NewSettings_AppliesThem()
    {
        _provider.Configure(false, 7, [Dollar, Dollar], Later);

        Assert.False(_provider.Enabled);
        Assert.Equal(7, _provider.Priority);
        Assert.Equal([Dollar], _provider.Currencies);
        Assert.Equal(Later, _provider.UpdatedAt);
    }

    [Fact]
    public void Configure_SameSettings_KeepsUpdateTime()
    {
        _provider.Configure(true, 1, [Euro], Later);

        Assert.Equal(Now, _provider.UpdatedAt);
    }

    [Fact]
    public void Configure_NoCurrencies_Throws()
    {
        var configure = () => _provider.Configure(false, 1, [], Later);

        Assert.Throws<PaymentProviderException>(configure);
        Assert.True(_provider.Enabled);
    }
}
