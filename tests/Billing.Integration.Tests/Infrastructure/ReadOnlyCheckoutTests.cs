using Billing.Application;
using Billing.Application.Checkouts.GetCheckout;
using Billing.Domain.Checkouts;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Infrastructure;

public sealed class ReadOnlyCheckoutTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    [Fact]
    public async Task Send_ExpiredPendingCheckout_ReturnsExpiredWithoutChangingStoredState()
    {
        await Postgres.SeedCheckoutsAsync("expired-read", 1, CheckoutSeeding.Expired);
        var before = Assert.Single(await Postgres.CheckoutsAsync());
        await using var scope = Postgres.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", TestContext.Current.CancellationToken);
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var query = new GetCheckoutQuery(new ProductClient(before.ProductId, []), before.AccountId, before.Id);

        var result = await sender.Send(query, TestContext.Current.CancellationToken);

        var state = result.Match(value => value, failure => throw new InvalidOperationException(failure.Code));
        Assert.Equal(CheckoutStatus.Expired, state.Status);
        Assert.Null(state.Url);
        Assert.Empty(db.ChangeTracker.Entries());
        var after = Assert.Single(await Postgres.CheckoutsAsync());
        Assert.Equal((before.Status, before.Url, before.Version), (after.Status, after.Url, after.Version));
    }
}
