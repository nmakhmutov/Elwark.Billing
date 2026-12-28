using Billing.Domain;
using Elwark.Contracts.Billing.Admin.V1;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.IdentityModel.Tokens;
using AdminListOffersRequest = Elwark.Contracts.Billing.Admin.V1.ListOffersRequest;
using ProductId = Elwark.Contracts.Common.V1.ProductId;
using WireEventId = Elwark.Contracts.Common.V1.EventId;
using WireOrderId = Elwark.Contracts.Billing.V1.OrderId;
using WirePriceId = Elwark.Contracts.Billing.Admin.V1.PriceId;
using WireProviderId = Elwark.Contracts.Billing.Admin.V1.ProviderId;
using WireSkuId = Elwark.Contracts.Billing.V1.SkuId;

namespace Billing.Integration.Tests.Support;

internal sealed class OperationCalls(ApiHost host)
{
    private readonly IReadOnlyDictionary<string, Func<ApiHost, CallOptions, Task>> _calls =
        new Dictionary<string, Func<ApiHost, CallOptions, Task>>
        {
            ["ListOffers"] = (host, options) =>
                host.Operations.ListOffersAsync(new AdminListOffersRequest(), options).ResponseAsync,
            ["ListPrices"] = (host, options) =>
                host.Operations.ListPricesAsync(new ListPricesRequest(), options).ResponseAsync,
            ["ListProviders"] = (host, options) =>
                host.Operations.ListProvidersAsync(new ListProvidersRequest(), options).ResponseAsync,
            ["ListOrders"] = (host, options) =>
                host.Operations.ListOrdersAsync(new ListOrdersRequest(), options).ResponseAsync,
            ["GetOrder"] = (host, options) =>
                host.Operations.GetOrderAsync(new GetOrderRequest { OrderId = Order() }, options).ResponseAsync,
            ["ListPaymentEvents"] = (host, options) =>
                host.Operations
                    .ListPaymentEventsAsync(new ListPaymentEventsRequest { OrderId = Order() }, options)
                    .ResponseAsync,
            ["ListReviewEvents"] = (host, options) =>
                host.Operations.ListReviewEventsAsync(new ListReviewEventsRequest(), options).ResponseAsync,
            ["RetryReviewEvent"] = (host, options) =>
                host.Operations.RetryReviewEventAsync(Retry(), options).ResponseAsync,
            ["SetOffer"] = (host, options) =>
                host.Operations.SetOfferAsync(Offer(), options).ResponseAsync,
            ["DeleteOffer"] = (host, options) =>
                host.Operations.DeleteOfferAsync(new DeleteOfferRequest { Sku = Sku() }, options).ResponseAsync,
            ["SetPrice"] = (host, options) =>
                host.Operations.SetPriceAsync(Price(), options).ResponseAsync,
            ["DeletePrice"] = (host, options) =>
                host.Operations
                    .DeletePriceAsync(new DeletePriceRequest { PriceId = NewPrice() }, options)
                    .ResponseAsync,
            ["SetProvider"] = (host, options) =>
                host.Operations.SetProviderAsync(Provider(), options).ResponseAsync,
            ["ListRefundReviews"] = (host, options) =>
                host.Operations.ListRefundReviewsAsync(new ListRefundReviewsRequest(), options).ResponseAsync,
            ["RequestRefundCheck"] = (host, options) =>
                host.Operations.RequestRefundCheckAsync(new RequestRefundCheckRequest { Attempt = Attempt() }, options)
                    .ResponseAsync,
            ["ConfirmRefundResult"] = (host, options) =>
                host.Operations.ConfirmRefundResultAsync(new ConfirmRefundResultRequest
                {
                    Attempt = Attempt(),
                    ProviderConfirmationId = "provider-proof",
                    Reason = "Verified refund"
                }, options).ResponseAsync,
            ["RefundOrder"] = (host, options) =>
                host.Operations.RefundOrderAsync(
                    new RefundOrderRequest { OrderId = Order(), Reason = "Manual refund approved" },
                    options).ResponseAsync
        };

    public Task InvokeAsync(string operation, SecurityTokenDescriptor? token = null) =>
        _calls[operation](host, host.Call(token));

    private static RefundAttemptRef Attempt() =>
        new() { OrderId = Order(), Sequence = 1, UpdatedAt = Timestamp.FromDateTimeOffset(TestTime.Now) };

    private static WireOrderId Order() =>
        WireOrderId.From(new OrderId(Guid.CreateVersion7()));

    private static WireSkuId Sku() =>
        new() { Value = CatalogSeeding.Sku };

    private static WirePriceId NewPrice() =>
        new() { Value = ByteString.CopyFrom(Guid.CreateVersion7().ToByteArray(true)) };

    private static RetryReviewEventRequest Retry() =>
        new()
        {
            EventId = WireEventId.From(EventId.New()),
            UpdatedAt = Timestamp.FromDateTimeOffset(TestTime.Now)
        };

    private static SetOfferRequest Offer() =>
        new()
        {
            Offer = new AdminOffer
            {
                Sku = Sku(),
                ProductId = new ProductId { Value = TestProducts.Folio },
                Active = true
            }
        };

    private static SetPriceRequest Price() =>
        new()
        {
            Price = new OfferPrice
            {
                PriceId = NewPrice(),
                Sku = Sku(),
                AmountMinor = CatalogSeeding.BasePrice,
                Currency = "EUR",
                Active = true
            }
        };

    private static SetProviderRequest Provider() =>
        new()
        {
            Provider = new Provider
            {
                ProviderId = new WireProviderId { Value = "fake" },
                Enabled = true,
                Priority = 1,
                Currencies = { "EUR" }
            }
        };
}
