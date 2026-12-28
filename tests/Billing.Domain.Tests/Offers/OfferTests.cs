using Billing.Domain.Offers;

namespace Billing.Domain.Tests.Offers;

public sealed class OfferTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddMinutes(1);
    private static readonly Money Price = new(100, new Currency("EUR"));
    private static readonly Money OtherPrice = new(200, new Currency("EUR"));
    private static readonly Country Germany = new("DE");
    private static readonly ProductId Folio = new("folio");

    private readonly Offer _offer = Offer.Create(new SkuId("sku"), new ProductId("folio"), SkuAttributes.None, Now);

    [Fact]
    public void Revise_OtherProduct_IsRefused()
    {
        var result = _offer.Revise(new ProductId("fit"), SkuAttributes.None, true, Later);

        Assert.IsType<ReviseOfferResult.ProductImmutable>(result);
        Assert.Equal(Now, _offer.UpdatedAt);
    }

    [Fact]
    public void Revise_SameState_KeepsUpdateTime()
    {
        var result = _offer.Revise(Folio, SkuAttributes.None, true, Later);

        Assert.IsType<ReviseOfferResult.Unchanged>(result);
        Assert.Equal(Now, _offer.UpdatedAt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Revise_ActiveChangedAndBack_FollowsTheRequest(bool active)
    {
        _offer.Revise(Folio, SkuAttributes.None, !active, Now);

        var result = _offer.Revise(Folio, SkuAttributes.None, active, Later);

        Assert.IsType<ReviseOfferResult.Revised>(result);
        Assert.Equal(active, _offer.Active);
        Assert.Equal(Later, _offer.UpdatedAt);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(1L)]
    [InlineData(-TimeSpan.TicksPerSecond)]
    public void Revise_ClockDoesNotAdvanceStoredTime_AdvancesVersion(long ticks)
    {
        var result = _offer.Revise(Folio, SkuAttributes.None, false, Now.AddTicks(ticks));

        Assert.IsType<ReviseOfferResult.Revised>(result);
        Assert.Equal(Now.AddMicroseconds(1), _offer.UpdatedAt);
    }

    [Fact]
    public void SetPrice_UnknownId_AddsThePriceWithItsRoutes()
    {
        var id = NewId();

        var result = _offer.SetPrice(id, Price, null, true, [Route("fake")], Later);

        Assert.IsType<SetPriceResult.Added>(result);
        var price = Assert.Single(_offer.Prices);
        Assert.Equal(new ProviderId("fake"), Assert.Single(price.ProviderItems).ProviderId);
        Assert.Equal(Later, _offer.UpdatedAt);
    }

    [Fact]
    public void SetPrice_OtherRoutesWithEarlierClock_ReplacesTheSetAndAdvancesBothVersions()
    {
        var id = NewId();
        _offer.SetPrice(id, Price, null, true, [Route("kept"), Route("removed")], Now);
        _offer.Revise(Folio, SkuAttributes.None, false, Later);

        var result = _offer.SetPrice(id, Price, null, true, [Route("kept", "new-item"), Route("added")], Now);

        Assert.IsType<SetPriceResult.Changed>(result);
        var price = Assert.Single(_offer.Prices);
        var routes = price.ProviderItems.OrderBy(route => route.ProviderId.Value);
        Assert.Equal(["added", "kept"], routes.Select(route => route.ProviderId.Value));
        Assert.Equal(["item", "new-item"], routes.Select(route => route.Item.Value));
        Assert.Equal(Later.AddMicroseconds(1), _offer.UpdatedAt);
        Assert.Equal(_offer.UpdatedAt, price.UpdatedAt);
    }

    [Fact]
    public void SetPrice_SameState_KeepsUpdateTime()
    {
        var id = NewId();
        _offer.SetPrice(id, Price, Germany, true, [Route("fake")], Now);
        var updatedAt = _offer.UpdatedAt;

        var result = _offer.SetPrice(id, Price, Germany, true, [Route("fake")], Later);

        Assert.IsType<SetPriceResult.Unchanged>(result);
        Assert.Equal(updatedAt, _offer.UpdatedAt);
        Assert.Equal(updatedAt, Assert.Single(_offer.Prices).UpdatedAt);
    }

    [Fact]
    public void SetPrice_ReactivationBesideAnActivePrice_IsRefused()
    {
        var inactive = NewId();
        _offer.SetPrice(inactive, Price, null, false, [], Now);
        _offer.SetPrice(NewId(), OtherPrice, null, true, [], Now);

        var result = _offer.SetPrice(inactive, Price, null, true, [], Later);

        Assert.IsType<SetPriceResult.ActivePriceExists>(result);
        Assert.False(_offer.Prices.Single(price => price.Id == inactive).Active);
    }

    [Fact]
    public void SetPrice_TwoRoutesOfOneProvider_Throws()
    {
        var set = () => _offer.SetPrice(NewId(), Price, null, true, [Route("fake"), Route("fake", "other")], Now);

        Assert.Throws<OfferException>(set);
        Assert.Empty(_offer.Prices);
    }

    [Fact]
    public void RemovePrice_ExistingPrice_RemovesIt()
    {
        var id = NewId();
        _offer.SetPrice(id, Price, null, true, [], Now);

        var result = _offer.RemovePrice(id, Later);

        Assert.Equal(id, Assert.IsType<RemovePriceResult.Removed>(result).Price.Id);
        Assert.Empty(_offer.Prices);
        Assert.Equal(Later, _offer.UpdatedAt);
    }

    [Fact]
    public void RemovePrice_UnknownPrice_IsRefused()
    {
        var result = _offer.RemovePrice(NewId(), Later);

        Assert.IsType<RemovePriceResult.Missing>(result);
        Assert.Equal(Now, _offer.UpdatedAt);
    }

    private static ProviderRoute Route(string provider, string item = "item") =>
        new(new ProviderId(provider), new ProviderItem(item), true, 1);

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
        var updatedAt = _offer.UpdatedAt;

        var result = _offer.ChangePrice(id, OtherPrice, Later);

        Assert.IsType<ChangePriceResult.PriceInactive>(result);
        Assert.Equal(Price, Assert.Single(_offer.Prices).Price);
        Assert.Equal(updatedAt, _offer.UpdatedAt);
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
        var updatedAt = _offer.UpdatedAt;

        var result = _offer.ChangePrice(id, Price, Later);

        Assert.IsType<ChangePriceResult.Unchanged>(result);
        Assert.Equal(updatedAt, _offer.UpdatedAt);
    }

    [Fact]
    public void DeactivatePrice_InactivePrice_LeavesTheOfferUntouched()
    {
        var id = NewId();
        _offer.AddPrice(id, Price, null, Now);
        _offer.DeactivatePrice(id, Now);
        var updatedAt = _offer.UpdatedAt;

        _offer.DeactivatePrice(id, Later);

        Assert.Equal(updatedAt, _offer.UpdatedAt);
        Assert.Equal(updatedAt, Assert.Single(_offer.Prices).UpdatedAt);
    }

    [Fact]
    public void Deactivate_InactiveOffer_LeavesTheOfferUntouched()
    {
        _offer.Deactivate(Now);
        var updatedAt = _offer.UpdatedAt;

        _offer.Deactivate(Later);

        Assert.Equal(updatedAt, _offer.UpdatedAt);
    }

    [Fact]
    public void AddProviderItem_InactivePrice_IsRefused()
    {
        var id = NewId();
        _offer.AddPrice(id, Price, null, Now);
        _offer.DeactivatePrice(id, Now);
        var updatedAt = _offer.UpdatedAt;

        var result = _offer.AddProviderItem(id, new ProviderId("fake"), new ProviderItem("item"), 1, Later);

        Assert.IsType<AddProviderItemResult.PriceInactive>(result);
        Assert.Empty(Assert.Single(_offer.Prices).ProviderItems);
        Assert.Equal(updatedAt, _offer.UpdatedAt);
    }

    private static PriceId NewId() =>
        new(Guid.CreateVersion7());
}
