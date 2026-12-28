using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Elwark.Contracts.Billing.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using AdminListOffersRequest = Elwark.Contracts.Billing.Admin.V1.ListOffersRequest;
using ProductId = Elwark.Contracts.Common.V1.ProductId;

namespace Billing.Integration.Tests.Api.Operations;

public sealed class OfferWriteOperationsTests(PostgresFixture postgres) : OperationsTest(postgres)
{
    private const string NewSku = "folio.team.v1";

    [Fact]
    public async Task SetOffer_NewSku_CreatesTheOffer()
    {
        var request = NewOffer(active: true);

        await Operations.SetOfferAsync(request, Admin);

        var offer = await OfferAsync(NewSku);
        Assert.Equal(TestProducts.Folio, offer.ProductId.Value);
        Assert.True(offer.Active);
        Assert.Equal("seats", Assert.Single(offer.Attributes).Key);
    }

    [Fact]
    public async Task SetOffer_InactiveNewSku_CreatesInactiveOffer()
    {
        var request = NewOffer(active: false);

        await Operations.SetOfferAsync(request, Admin);

        var offer = await OfferAsync(NewSku);
        Assert.False(offer.Active);
    }

    [Fact]
    public async Task SetOffer_ExistingSkuWithoutUpdatedAt_ReturnsAlreadyExists()
    {
        var request = NewOffer(active: true);
        request.Offer.Sku = WireSku();

        var error = await RejectedAsync(request);

        Assert.Equal(StatusCode.AlreadyExists, error.StatusCode);
        Assert.Equal("OFFER_EXISTS", DetailOf(error).Code);
    }

    [Fact]
    public async Task SetOffer_CurrentUpdatedAt_ChangesTheOffer()
    {
        var offer = await OfferAsync(Sku);
        offer.Active = false;
        offer.Attributes.Clear();
        Clock.Advance(TimeSpan.FromMinutes(1));

        await Operations.SetOfferAsync(new SetOfferRequest { Offer = offer }, Admin);

        var stored = await OfferAsync(Sku);
        Assert.False(stored.Active);
        Assert.Empty(stored.Attributes);
        Assert.Equal(Clock.GetUtcNow(), stored.UpdatedAt.ToDateTimeOffset());
    }

    [Fact]
    public async Task SetOffer_StaleUpdatedAt_ReturnsAborted()
    {
        var offer = await OfferAsync(Sku);
        offer.UpdatedAt = Timestamp.FromDateTimeOffset(TestTime.Now.AddMinutes(-1));
        offer.Active = false;

        var error = await RejectedAsync(new SetOfferRequest { Offer = offer });

        Assert.Equal(StatusCode.Aborted, error.StatusCode);
        Assert.True((await OfferAsync(Sku)).Active);
    }

    [Fact]
    public async Task SetOffer_UnknownSkuWithUpdatedAt_ReturnsNotFound()
    {
        var request = NewOffer(active: true);
        request.Offer.UpdatedAt = Timestamp.FromDateTimeOffset(TestTime.Now);

        var error = await RejectedAsync(request);

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task SetOffer_OtherProduct_ReturnsFailedPrecondition()
    {
        var offer = await OfferAsync(Sku);
        offer.ProductId = new ProductId { Value = TestProducts.Fit };

        var error = await RejectedAsync(new SetOfferRequest { Offer = offer });

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Equal("PRODUCT_IMMUTABLE", DetailOf(error).Code);
    }

    [Fact]
    public async Task SetOffer_DuplicateAttributeKeys_ReturnsInvalidArgument()
    {
        var request = NewOffer(active: true);
        request.Offer.Attributes.Add(new Elwark.Contracts.Billing.V1.Attribute { Key = "seats", Value = "2" });

        var error = await RejectedAsync(request);

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Fact]
    public async Task SetOffer_ProductIdOverLengthLimit_ReturnsInvalidArgument()
    {
        var request = NewOffer(active: true);
        request.Offer.ProductId = new ProductId { Value = new string('x', 129) };

        var error = await RejectedAsync(request);

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        Assert.Equal("product_id", Assert.Single(DetailOf(error).Violations).Field);
    }

    [Fact]
    public async Task DeleteOffer_OfferWithPrices_ReturnsFailedPrecondition()
    {
        var request = new DeleteOfferRequest { Sku = WireSku() };

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.DeleteOfferAsync(request, Admin));

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Equal("OFFER_HAS_PRICES", DetailOf(error).Code);
    }

    [Fact]
    public async Task DeleteOffer_OfferWithoutPrices_DeletesIt()
    {
        await Operations.SetOfferAsync(NewOffer(active: true), Admin);

        await Operations.DeleteOfferAsync(new DeleteOfferRequest { Sku = WireSku(NewSku) }, Admin);

        var response = await Operations.ListOffersAsync(new AdminListOffersRequest(), Admin);
        Assert.Equal(Sku, Assert.Single(response.Offers).Sku.Value);
    }

    [Fact]
    public async Task DeleteOffer_UnknownSku_ReturnsNotFound()
    {
        var request = new DeleteOfferRequest { Sku = WireSku(NewSku) };

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.DeleteOfferAsync(request, Admin));

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
    }

    private static SetOfferRequest NewOffer(bool active) =>
        new()
        {
            Offer = new AdminOffer
            {
                Sku = WireSku(NewSku),
                ProductId = new ProductId { Value = TestProducts.Folio },
                Attributes = { new Elwark.Contracts.Billing.V1.Attribute { Key = "seats", Value = "5" } },
                Active = active
            }
        };

    private Task<RpcException> RejectedAsync(SetOfferRequest request) =>
        Assert.ThrowsAsync<RpcException>(async () => await Operations.SetOfferAsync(request, Admin));

    private async Task<AdminOffer> OfferAsync(string sku)
    {
        var response = await Operations.ListOffersAsync(new AdminListOffersRequest(), Admin);

        return response.Offers.Single(offer => offer.Sku.Value == sku);
    }
}
