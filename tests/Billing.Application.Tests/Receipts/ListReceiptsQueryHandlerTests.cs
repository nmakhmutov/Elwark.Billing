using Billing.Application.Receipts;
using Billing.Application.Receipts.ListReceipts;
using Billing.Application.Tests.Support;
using Billing.Domain;
using NSubstitute;

namespace Billing.Application.Tests.Receipts;

public sealed class ListReceiptsQueryHandlerTests
{
    private static readonly AccountId Account = new(42);
    private static readonly PurchaseReceipt Newer = Receipt(new DateTimeOffset(2026, 6, 2, 0, 0, 0, TimeSpan.Zero));
    private static readonly PurchaseReceipt Older = Receipt(new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly IReceiptReader _receipts = Substitute.For<IReceiptReader>();

    [Fact]
    public async Task Handle_MoreThanALimit_ReturnsCursorOfTheLastItem()
    {
        _receipts.ListAsync(Account, null, 2, Arg.Any<CancellationToken>()).Returns([Newer, Older]);
        var query = new ListReceiptsQuery(Account, null, 1);

        var result = await new ListReceiptsQueryHandler(_receipts).Handle(query, TestContext.Current.CancellationToken);

        Assert.Equal(Newer, Assert.Single(result.Value().Items));
        Assert.Equal(new ReceiptCursor(Newer.PurchasedAt, Newer.Id), result.Value().Next);
    }

    [Fact]
    public async Task Handle_WithinTheLimit_ReturnsNoCursor()
    {
        _receipts.ListAsync(Account, null, 3, Arg.Any<CancellationToken>()).Returns([Newer, Older]);
        var query = new ListReceiptsQuery(Account, null, 2);

        var result = await new ListReceiptsQueryHandler(_receipts).Handle(query, TestContext.Current.CancellationToken);

        Assert.Equal([Newer, Older], result.Value().Items);
        Assert.Null(result.Value().Next);
    }

    private static PurchaseReceipt Receipt(DateTimeOffset purchasedAt) =>
        new(
            new OrderId(Guid.CreateVersion7()),
            new SkuId("sku"),
            new Money(100, new Currency("EUR")),
            purchasedAt,
            false
        );
}
