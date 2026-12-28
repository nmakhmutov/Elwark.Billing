using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.PaymentProviders;
using Billing.Integration.Tests.Payments;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Elwark.Contracts.Common.V1;
using Google.Protobuf;
using Grpc.Core;
using WireOrderId = Elwark.Contracts.Billing.V1.OrderId;
using WirePriceId = Elwark.Contracts.Billing.Admin.V1.PriceId;
using WireProviderId = Elwark.Contracts.Billing.Admin.V1.ProviderId;
using WireSkuId = Elwark.Contracts.Billing.V1.SkuId;

namespace Billing.Integration.Tests.Api.Operations;

public abstract class OperationsTest(PostgresFixture postgres) : PaymentTest(postgres)
{
    private protected const string Sku = CatalogSeeding.Sku;
    private protected const string Fake = "fake";

    private protected OperationsService.OperationsServiceClient Operations => Host.Operations;

    private protected CallOptions Admin => Host.Call(TestTokens.Staff(verifiedAt: Clock.UtcNow));

    private protected CallOptions Viewer => Host.Call(TestTokens.Staff("billing.viewer", Clock.UtcNow));

    private protected static WireSkuId WireSku(string sku = Sku) =>
        new() { Value = sku };

    private protected static WireProviderId WireProvider(string provider = Fake) =>
        new() { Value = provider };

    private protected static WirePriceId WirePrice(Guid id) =>
        new() { Value = ByteString.CopyFrom(id.ToByteArray(true)) };

    private protected static WirePriceId WirePrice(Billing.Domain.PriceId id) =>
        WirePriceId.From(id);

    private protected static WireOrderId WireOrder(OrderId id) =>
        WireOrderId.From(id);

    private protected static ErrorDetail DetailOf(RpcException error) =>
        ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes("elwark-error-bin"));

    private protected async Task<OrderId> PaidOrderAsync()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        var orders = await OrdersAsync();

        return orders.Single().Id;
    }
}
