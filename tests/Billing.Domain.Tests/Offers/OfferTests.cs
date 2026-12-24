using Billing.Domain.Offers;

namespace Billing.Domain.Tests.Offers;

public sealed class OfferTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddMinutes(1);
    private static readonly Money Price = new(100, new Currency("EUR"));
    private static readonly Money OtherPrice = new(200, new Currency("EUR"));
    private static readonly Country Germany = new("DE");

    private readonly Offer _offer = Offer.Create(new SkuId("sku"), new ProductId("folio"), SkuAttributes.None, Now);

    [Theory]
    [InlineData(null)]
    [InlineData("DE")]
    public void AddPrice_SecondActivePriceOfACountry_IsRefused(string? value)
    {
        Country? country = Country.TryParse(value, out var parsed) ? parsed : null;
        _offer.AddPrice(NewId(), Price, country, Now);

        var result = _offer.AddPrice(NewId(), OtherPrice, country, Now);

        Assert.IsType<AddPriceResult.ActivePriceExists>(result);
        Assert.Single(_offer.Prices);
    }

    [Fact]
    public void AddPrice_DefaultCountry_Throws()
    {
        var add = () => _offer.AddPrice(NewId(), Price, default(Country), Now);

        Assert.Throws<OfferException>(add);
        Assert.Empty(_offer.Prices);
    }

    [Fact]
    public void PriceFor_CountryWithoutOwnPrice_ReturnsBasePrice()
    {
        _offer.AddPrice(NewId(), Price, null, Now);
        _offer.AddPrice(NewId(), OtherPrice, Germany, Now);

        var price = _offer.PriceFor(new Country("FR"));

        Assert.Equal(Price, price!.Price);
    }

    [Fact]
    public void PriceFor_InactiveCountryPrice_ReturnsBasePrice()
    {
        var countryPrice = NewId();
        _offer.AddPrice(NewId(), Price, null, Now);
        _offer.AddPrice(countryPrice, OtherPrice, Germany, Now);
        _offer.DeactivatePrice(countryPrice, Now);

        var price = _offer.PriceFor(Germany);

        Assert.Equal(Price, price!.Price);
    }

    [Fact]
    public void PriceFor_OnlyOtherCountryPrice_ReturnsNothing()
    {
        _offer.AddPrice(NewId(), Price, Germany, Now);

        var price = _offer.PriceFor(null);

        Assert.Null(price);
    }

    [Fact]
    public void AddProviderItem_SameProviderTwice_IsRefused()
    {
        var id = NewId();
        _offer.AddPrice(id, Price, null, Now);
        _offer.AddProviderItem(id, new ProviderId("fake"), new ProviderItem("first"), 1, Now);

        var result = _offer.AddProviderItem(id, new ProviderId("fake"), new ProviderItem("second"), 2, Now);

        Assert.IsType<AddProviderItemResult.ProviderAlreadyMapped>(result);
    }

    [Fact]
    public void ChangePrice_UnknownPrice_Throws()
    {
        var change = () => _offer.ChangePrice(NewId(), Price, Now);

        Assert.Throws<OfferException>(change);
    }

    [Fact]
    public void ChangePrice_InactivePrice_IsRefused()
    {
        var id = NewId();
        _offer.AddPrice(id, Price, null, Now);
        _offer.DeactivatePrice(id, Now);

        var result = _offer.ChangePrice(id, OtherPrice, Later);

        Assert.IsType<ChangePriceResult.PriceInactive>(result);
        Assert.Equal(Price, Assert.Single(_offer.Prices).Price);
        Assert.Equal(Now, _offer.UpdatedAt);
    }

    [Fact]
    public void ChangePrice_NewAmount_AdvancesUpdatedAt()
    {
        var id = NewId();
        _offer.AddPrice(id, Price, null, Now);

        var result = _offer.ChangePrice(id, OtherPrice, Later);

        Assert.IsType<ChangePriceResult.Changed>(result);
        Assert.Equal(Later, _offer.UpdatedAt);
    }

    [Fact]
    public void ChangePrice_SameAmount_LeavesTheOfferUntouched()
    {
        var id = NewId();
        _offer.AddPrice(id, Price, null, Now);

        var result = _offer.ChangePrice(id, Price, Later);

        Assert.IsType<ChangePriceResult.Unchanged>(result);
        Assert.Equal(Now, _offer.UpdatedAt);
    }

    [Fact]
    public void DeactivatePrice_InactivePrice_LeavesTheOfferUntouched()
    {
        var id = NewId();
        _offer.AddPrice(id, Price, null, Now);
        _offer.DeactivatePrice(id, Now);

        _offer.DeactivatePrice(id, Later);

        Assert.Equal(Now, _offer.UpdatedAt);
        Assert.Equal(Now, Assert.Single(_offer.Prices).UpdatedAt);
    }

    [Fact]
    public void Deactivate_InactiveOffer_LeavesTheOfferUntouched()
    {
        _offer.Deactivate(Now);

        _offer.Deactivate(Later);

        Assert.Equal(Now, _offer.UpdatedAt);
    }

    [Fact]
    public void AddProviderItem_InactivePrice_IsRefused()
    {
        var id = NewId();
        _offer.AddPrice(id, Price, null, Now);
        _offer.DeactivatePrice(id, Now);

        var result = _offer.AddProviderItem(id, new ProviderId("fake"), new ProviderItem("item"), 1, Later);

        Assert.IsType<AddProviderItemResult.PriceInactive>(result);
        Assert.Empty(Assert.Single(_offer.Prices).ProviderItems);
        Assert.Equal(Now, _offer.UpdatedAt);
    }

    private static PriceId NewId() =>
        new(Guid.CreateVersion7());
}
