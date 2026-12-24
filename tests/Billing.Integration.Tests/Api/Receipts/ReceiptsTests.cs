using Billing.Domain.Orders;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.V1;
using Elwark.Contracts.Common.V1;
using Grpc.Core;
using WireAccountId = Elwark.Contracts.Common.V1.AccountId;

namespace Billing.Integration.Tests.Api.Receipts;

public sealed class ReceiptsTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private const long Account = 42;
    private const long OtherAccount = 43;

    private static readonly Guid First = new("01990000-0000-7000-8000-000000000001");
    private static readonly Guid Second = new("01990000-0000-7000-8000-000000000002");
    private static readonly Guid Third = new("01990000-0000-7000-8000-000000000003");
    private static readonly Guid Fourth = new("01990000-0000-7000-8000-000000000004");
    private static readonly DateTimeOffset Earlier = TestTime.Now.AddDays(-2);
    private static readonly DateTimeOffset Later = TestTime.Now.AddDays(-1);

    private ApiHost _host = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _host = await ApiHost.StartAsync(new Dictionary<string, string?>
        {
            ["ConnectionStrings:PostgreSQL"] = Postgres.ConnectionString
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        await base.DisposeAsync();
    }

    [Fact]
    public async Task ListReceipts_AccountWithOrders_ReturnsOnlyOwnReceipts()
    {
        await Postgres.SeedPurchaseAsync(First, Account, Earlier, "fit");
        await Postgres.SeedPurchaseAsync(Second, Account, Later, "folio");
        await Postgres.SeedPurchaseAsync(Third, OtherAccount, Later);

        var response = await ListAsync();

        Assert.Equal([Wire(Second), Wire(First)], Ids(response));
        Assert.False(response.HasNextToken);
    }

    [Fact]
    public async Task ListReceipts_NextPage_ReturnsFollowingItems()
    {
        await Postgres.SeedPurchaseAsync(First, Account, Earlier.AddHours(-1));
        await Postgres.SeedPurchaseAsync(Second, Account, Earlier);
        await Postgres.SeedPurchaseAsync(Third, Account, Later);
        var first = await ListAsync(limit: 2);

        var response = await ListAsync(limit: 2, token: first.NextToken);

        Assert.Equal([Wire(First)], Ids(response));
        Assert.False(response.HasNextToken);
    }

    [Fact]
    public async Task ListReceipts_EqualTimesAcrossPageBorder_ReturnsEachReceiptOnce()
    {
        await Postgres.SeedPurchaseAsync(First, Account, Later);
        await Postgres.SeedPurchaseAsync(Third, Account, Later);
        await Postgres.SeedPurchaseAsync(Second, Account, Later);
        var first = await ListAsync(limit: 2);

        var response = await ListAsync(limit: 2, token: first.NextToken);

        Assert.Equal([Wire(Third), Wire(Second)], Ids(first));
        Assert.Equal([Wire(First)], Ids(response));
    }

    [Fact]
    public async Task ListReceipts_PurchaseBetweenPages_NeitherRepeatsNorHidesReceipts()
    {
        await Postgres.SeedPurchaseAsync(First, Account, Earlier.AddHours(-1));
        await Postgres.SeedPurchaseAsync(Second, Account, Earlier);
        await Postgres.SeedPurchaseAsync(Third, Account, Later);
        var first = await ListAsync(limit: 2);
        await Postgres.SeedPurchaseAsync(Fourth, Account, TestTime.Now);

        var response = await ListAsync(limit: 2, token: first.NextToken);

        Assert.Equal([Wire(First)], Ids(response));
    }

    [Fact]
    public async Task ListReceipts_ExactlyOnePage_ReturnsNoNextToken()
    {
        await Postgres.SeedPurchaseAsync(First, Account, Earlier);
        await Postgres.SeedPurchaseAsync(Second, Account, Later);

        var response = await ListAsync(limit: 2);

        Assert.Equal(2, response.Receipts.Count);
        Assert.False(response.HasNextToken);
    }

    [Fact]
    public async Task ListReceipts_TokenOfAnotherAccount_ReturnsOnlyRequestedAccount()
    {
        await Postgres.SeedPurchaseAsync(First, OtherAccount, Earlier);
        await Postgres.SeedPurchaseAsync(Second, Account, Later);
        await Postgres.SeedPurchaseAsync(Third, Account, TestTime.Now);
        var own = await ListAsync(limit: 1);

        var response = await ListAsync(OtherAccount, token: own.NextToken);

        Assert.Equal([Wire(First)], Ids(response));
    }

    [Theory]
    [InlineData(0, 25)]
    [InlineData(-1, 25)]
    [InlineData(20, 20)]
    [InlineData(1000, 100)]
    public async Task ListReceipts_RequestedLimit_ReturnsBoundedPage(int limit, int expected)
    {
        await Postgres.SeedPurchasesAsync(Account, 101, Later);

        var response = await ListAsync(limit: limit);

        Assert.Equal(expected, response.Receipts.Count);
        Assert.True(response.HasNextToken);
    }

    [Theory]
    [InlineData("")]
    [InlineData("MjU")]
    [InlineData("!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("________________________________")]
    [InlineData("AAAAAAAAAAABAZkAAABwAIAAAAAAAAABAA")]
    [InlineData("AAAAAAAAAAABAZkAAABwAIAAAAAAAA  ")]
    public async Task ListReceipts_InvalidToken_ReturnsInvalidArgumentForToken(string token)
    {
        var error = await Assert.ThrowsAsync<RpcException>(() => ListAsync(token: token));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        Assert.Equal("page.token", Field(error));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ListReceipts_InvalidAccount_ReturnsInvalidArgumentForAccount(long account)
    {
        var error = await Assert.ThrowsAsync<RpcException>(() => ListAsync(account));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        Assert.Equal("account_id", Field(error));
    }

    [Fact]
    public async Task ListReceipts_OrdersThatWereNeverPurchased_ReturnsNone()
    {
        await Postgres.SeedOrderAsync(First, Account, _ => { });
        await Postgres.SeedOrderAsync(Second, Account, order => order.Decline(Later));
        await Postgres.SeedOrderAsync(
            Third,
            Account,
            order => order.Reverse(order.Price, ReversalReason.Refund, Later)
        );

        var response = await ListAsync();

        Assert.Empty(response.Receipts);
    }

    [Theory]
    [InlineData(ReversalReason.Refund)]
    [InlineData(ReversalReason.Chargeback)]
    public async Task GetReceipt_ReversedOrder_ReturnsReversedStatus(ReversalReason reason)
    {
        await Postgres.SeedOrderAsync(First, Account, order =>
        {
            order.Pay(Earlier);
            order.Reverse(order.Price, reason, Later);
        });

        var response = await GetAsync(First);

        Assert.True(response.Receipt.Reversed);
        Assert.Equal(Earlier, response.Receipt.PurchasedAt.ToDateTimeOffset());
    }

    [Fact]
    public async Task GetReceipt_PaidOrder_ReturnsTheOrderAsSold()
    {
        await Postgres.SeedPurchaseAsync(First, Account, Later.AddTicks(1_234_560), "folio");

        var response = await GetAsync(First);

        Assert.Equal(Wire(First), response.Receipt.ReceiptId);
        Assert.Equal("folio.sku", response.Receipt.Sku.Value);
        Assert.Equal(ReceiptSeeding.Price, response.Receipt.AmountMinor);
        Assert.Equal(ReceiptSeeding.Currency, response.Receipt.Currency);
        Assert.Equal(Later.AddTicks(1_234_560), response.Receipt.PurchasedAt.ToDateTimeOffset());
        Assert.False(response.Receipt.Reversed);
        Assert.False(response.Receipt.HasReceiptUrl);
    }

    [Fact]
    public async Task GetReceipt_ForeignReceiptId_ReturnsNotFound()
    {
        await Postgres.SeedPurchaseAsync(First, OtherAccount, Later);

        var error = await Assert.ThrowsAsync<RpcException>(() => GetAsync(First));

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
        Assert.Equal("RECEIPT_NOT_FOUND", Detail(error).Code);
    }

    [Fact]
    public async Task GetReceipt_UnknownReceiptId_ReturnsNotFound()
    {
        var error = await Assert.ThrowsAsync<RpcException>(() => GetAsync(Fourth));

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
        Assert.Equal("RECEIPT_NOT_FOUND", Detail(error).Code);
    }

    [Fact]
    public async Task GetReceipt_PendingOrder_ReturnsNotFound()
    {
        await Postgres.SeedOrderAsync(First, Account, _ => { });

        var error = await Assert.ThrowsAsync<RpcException>(() => GetAsync(First));

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    public async Task GetReceipt_MalformedReceiptId_ReturnsInvalidArgument(int length)
    {
        var request = new GetReceiptRequest
        {
            AccountId = new WireAccountId { Value = Account },
            ReceiptId = new ReceiptId { Value = Google.Protobuf.ByteString.CopyFrom(new byte[length]) }
        };

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.GetReceiptAsync(TestTokens.Machine(), request));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        Assert.Equal("receipt_id", Field(error));
    }

    [Fact]
    public async Task ListReceipts_CallerWithoutMachineIdentity_ReturnsUnauthenticated()
    {
        var client = _host.AnonymousReceipts();
        var request = new ListReceiptsRequest { AccountId = new WireAccountId { Value = Account } };

        var error = await Assert.ThrowsAsync<RpcException>(() => client
            .ListReceiptsAsync(request, cancellationToken: TestContext.Current.CancellationToken)
            .ResponseAsync);

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }

    private Task<ListReceiptsResponse> ListAsync(long account = Account, int limit = 0, string? token = null)
    {
        var page = new PageRequest { Limit = limit };
        if (token is not null)
            page.Token = token;

        return _host.ReceiptsAsync(
            TestTokens.Machine(),
            new ListReceiptsRequest { AccountId = new WireAccountId { Value = account }, Page = page }
        );
    }

    private Task<GetReceiptResponse> GetAsync(Guid id) =>
        _host.GetReceiptAsync(
            TestTokens.Machine(),
            new GetReceiptRequest { AccountId = new WireAccountId { Value = Account }, ReceiptId = Wire(id) }
        );

    private static ReceiptId Wire(Guid id) =>
        ReceiptId.From(new Billing.Domain.OrderId(id));

    private static IEnumerable<ReceiptId> Ids(ListReceiptsResponse response) =>
        response.Receipts
            .Select(receipt => receipt.ReceiptId);

    private static ErrorDetail Detail(RpcException error) =>
        ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes("elwark-error-bin"));

    private static string Field(RpcException error) =>
        Assert.Single(Detail(error).Violations).Field;
}
