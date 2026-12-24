using Billing.Application.Receipts;
using Billing.Application.Receipts.GetReceipt;
using Billing.Application.Tests.Support;
using Billing.Domain;
using NSubstitute;

namespace Billing.Application.Tests.Receipts;

public sealed class GetReceiptQueryHandlerTests
{
    private static readonly AccountId Account = new(42);
    private static readonly OrderId Id = new(Guid.CreateVersion7());
    private readonly IReceiptReader _receipts = Substitute.For<IReceiptReader>();

    [Fact]
    public async Task Handle_NoReceiptForTheAccount_ReturnsReceiptNotFound()
    {
        var query = new GetReceiptQuery(Account, Id);

        var result = await new GetReceiptQueryHandler(_receipts).Handle(query, TestContext.Current.CancellationToken);

        Assert.IsType<Failure.ReceiptNotFound>(result.Failure());
    }
}
