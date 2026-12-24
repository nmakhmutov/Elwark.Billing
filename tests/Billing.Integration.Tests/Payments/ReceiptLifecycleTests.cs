using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.V1;
using WireAccountId = Elwark.Contracts.Common.V1.AccountId;

namespace Billing.Integration.Tests.Payments;

public sealed class ReceiptLifecycleTests(PostgresFixture postgres) : PaymentTest(postgres)
{
    [Fact]
    public async Task ListReceipts_PaidThenRefundedCheckout_ReturnsTheSameReceiptReversed()
    {
        var checkout = await OpenAsync();
        using var paid = await ActAsync(checkout, "pay");
        var purchased = await SingleReceiptAsync();
        using var refunded = await ActAsync(checkout, "refund");

        var reversed = await SingleReceiptAsync();

        Assert.False(purchased.Reversed);
        Assert.Equal(CatalogSeeding.BasePrice, purchased.AmountMinor);
        Assert.Equal(CatalogSeeding.Sku, purchased.Sku.Value);
        Assert.True(reversed.Reversed);
        Assert.Equal(purchased.ReceiptId, reversed.ReceiptId);
        Assert.Equal(purchased.PurchasedAt, reversed.PurchasedAt);
    }

    private async Task<Receipt> SingleReceiptAsync()
    {
        var response = await Host.ReceiptsAsync(
            TestTokens.Machine(),
            new ListReceiptsRequest { AccountId = new WireAccountId { Value = Account } }
        );

        return Assert.Single(response.Receipts);
    }
}
