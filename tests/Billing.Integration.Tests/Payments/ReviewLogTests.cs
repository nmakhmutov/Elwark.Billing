using System.Text.Json;
using Billing.Application.Payments;
using Billing.Application.Payments.ProcessProviderEvents;
using Billing.Domain;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Support;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Payments;

public sealed class ReviewLogTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private const string EnvironmentOutsideDevelopment = "Ci";
    private const string ReviewMessage = "requires review";
    private const string RenderedMessageProperty = "@m";
    private const long Amount = 1000;

    [Fact]
    public async Task Process_PaymentSetAsideOutsideDevelopment_WritesReasonAndStoredEventId()
    {
        var id = EventId.New();
        await SeedPaymentOfUnknownCheckoutAsync(id);
        using var console = new ConsoleCapture();
        await using var api = new BillingFactory(
            Postgres.ConnectionString,
            EnvironmentOutsideDevelopment,
            trustRoot: false
        );
        await using var scope = api.Services.CreateAsyncScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        await sender.Send(new ProcessProviderEventsCommand(), TestContext.Current.CancellationToken);

        var line = Assert.Single(
            console.Lines,
            candidate => candidate.Contains(ReviewMessage, StringComparison.Ordinal)
        );
        using var json = JsonDocument.Parse(line);
        var message = json.RootElement.GetProperty(RenderedMessageProperty).GetString()!;
        Assert.Contains(nameof(ReviewReason.UnknownCheckout), message, StringComparison.Ordinal);
        Assert.Contains(id.ToString(), message, StringComparison.Ordinal);
    }

    private async Task SeedPaymentOfUnknownCheckoutAsync(EventId id)
    {
        var payment = PaymentNotification.Paid.Create(
            new ProviderEventId("paid-unknown"),
            new ProviderOrderId("order-unknown"),
            new Money(Amount, new Currency("EUR")),
            new CheckoutId(Guid.CreateVersion7()),
            new ProviderItem("item-unknown")
        );
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        context.Add(ProviderEventRow.From(id, PaymentProvider.Fake, payment, DateTimeOffset.UtcNow));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
