using Billing.Application.Providers;
using Billing.Application.Providers.SetProvider;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.PaymentProviders;
using Mediator;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Billing.Application.Tests.Providers;

public sealed class SetProviderCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly ProviderId Registered = new("fake");
    private static readonly ProviderId Unregistered = new("stripe");
    private static readonly Currency Euro = new("EUR");

    private readonly InMemoryStore _store = new();
    private readonly IPaymentProvider _adapter = Substitute.For<IPaymentProvider>();
    private readonly WriteOperator _actor =
        new(new AccountId(1234), Guid.NewGuid(), Now, Now.AddMinutes(5), true, true, true);

    public SetProviderCommandHandlerTests()
    {
        _adapter.Id.Returns(Registered);
        _store.Add(PaymentProvider.Register(Unregistered, 1, [Euro], Now));
    }

    [Fact]
    public async Task Handle_EnablingWithoutAdapter_ReturnsAdapterMissing()
    {
        var command = new SetProviderCommand(Unregistered, true, 1, [Euro], _actor);

        var result = await HandleAsync(command);

        Assert.IsType<Failure.ProviderAdapterMissing>(result.Failure());
    }

    [Fact]
    public async Task Handle_CreatingDisabledWithoutAdapter_ReturnsAdapterMissing()
    {
        var command = new SetProviderCommand(new ProviderId("other"), false, 1, [Euro], _actor);

        var result = await HandleAsync(command);

        Assert.IsType<Failure.ProviderAdapterMissing>(result.Failure());
        Assert.Single(_store.Providers);
    }

    private async Task<Result<Unit>> HandleAsync(SetProviderCommand command)
    {
        var handler = new SetProviderCommandHandler(
            _store,
            [_adapter],
            new FakeUnitOfWork(),
            new FakeTimeProvider(Now)
        );

        var result = await handler.Handle(command, TestContext.Current.CancellationToken);

        return result;
    }
}
