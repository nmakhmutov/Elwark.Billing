using Billing.Application.Providers;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.Checkouts;

namespace Billing.Application.Tests.Checkouts;

public sealed class CreateCheckoutCommandHandlerTests
{
    private static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(10);
    private readonly CheckoutScenario _scenario = new();

    [Fact]
    public async Task Handle_RepeatedKey_ReturnsTheStoredSession()
    {
        var first = await _scenario.CreateAsync();

        var repeated = await _scenario.CreateAsync();

        Assert.Equal(first.Value(), repeated.Value());
        Assert.Single(_scenario.Primary.Requests);
    }

    [Fact]
    public async Task Handle_Country_QuotesTheCountryPrice()
    {
        var command = CheckoutScenario.Command(country: "DE");

        await _scenario.CreateAsync(command);

        var checkout = Assert.Single(_scenario.Store.Checkouts);
        Assert.Equal(CheckoutScenario.CountryPrice, checkout.Price.MinorUnits);
        Assert.Equal(new Country("DE"), checkout.Country);
    }

    [Fact]
    public async Task Handle_SameKeyOtherCountry_ReturnsKeyReused()
    {
        await _scenario.CreateAsync();

        var result = await _scenario.CreateAsync(CheckoutScenario.Command(country: "DE"));

        Assert.IsType<Failure.IdempotencyKeyReused>(result.Failure());
    }

    [Fact]
    public async Task Handle_SameKeyOtherReturnUrl_ReturnsKeyReused()
    {
        await _scenario.CreateAsync();

        var result = await _scenario.CreateAsync(
            CheckoutScenario.Command(returnUrl: "https://folio.example.test/other")
        );

        Assert.IsType<Failure.IdempotencyKeyReused>(result.Failure());
    }

    [Theory]
    [InlineData("https://other.example.test/done")]
    [InlineData("https://folio.example.test.attacker.test/done")]
    [InlineData("https://folio.example.test:8443/done")]
    public async Task Handle_ForeignReturnOrigin_ReturnsNotAllowed(string returnUrl)
    {
        var command = CheckoutScenario.Command(returnUrl: returnUrl);

        var result = await _scenario.CreateAsync(command);

        Assert.Equal(Failure.Invalid.ReturnUrlNotAllowed(), result.Failure());
        Assert.Empty(_scenario.Store.Checkouts);
    }

    [Fact]
    public async Task Handle_UncertainThenRetry_ResumesTheSameAttempt()
    {
        var answer = _scenario.Primary.Answer;
        _scenario.Primary.Answer = _ => new ProviderCheckoutResult.Uncertain();
        await _scenario.CreateAsync();
        _scenario.Primary.Answer = answer;

        var result = await _scenario.CreateAsync();

        var checkout = Assert.Single(_scenario.Store.Checkouts);
        Assert.Equal(checkout.Id, result.Value().Id);
        Assert.Equal([checkout.Id, checkout.Id], _scenario.Primary.Requests.Select(request => request.CheckoutId));
    }

    [Fact]
    public async Task Handle_ProviderThrows_ReturnsUnavailable()
    {
        _scenario.Primary.Answer = _ => throw new HttpRequestException();

        var result = await _scenario.CreateAsync();

        Assert.IsType<Failure.ProviderUnavailable>(result.Failure());
        Assert.Equal(CheckoutStatus.Pending, Assert.Single(_scenario.Store.Checkouts).Status);
    }

    [Fact]
    public async Task Handle_FirstProviderRejects_FallsBackByPriority()
    {
        _scenario.Primary.Answer = _ => new ProviderCheckoutResult.Rejected();

        var result = await _scenario.CreateAsync();

        Assert.Equal(
            [CheckoutStatus.Failed, CheckoutStatus.Pending],
            _scenario.Store.Checkouts.Select(checkout => checkout.Status)
        );
        Assert.Equal(_scenario.Store.Checkouts[1].Id, result.Value().Id);
        Assert.Equal(_scenario.Secondary.Id, _scenario.Store.Checkouts[1].ProviderId);
    }

    [Fact]
    public async Task Handle_EveryProviderRejects_ReturnsUnavailable()
    {
        _scenario.Primary.Answer = _ => new ProviderCheckoutResult.Rejected();
        _scenario.Secondary.Answer = _ => new ProviderCheckoutResult.Rejected();

        var result = await _scenario.CreateAsync();

        Assert.IsType<Failure.ProviderUnavailable>(result.Failure());
    }

    [Fact]
    public async Task Handle_InsecureSessionUrl_IsNotStored()
    {
        _scenario.Primary.Answer = _ => new ProviderCheckoutResult.Created(new Uri("http://pay.example.test/"));

        var result = await _scenario.CreateAsync();

        Assert.IsType<Failure.ProviderUnavailable>(result.Failure());
        Assert.Null(Assert.Single(_scenario.Store.Checkouts).Url);
    }

    [Fact]
    public async Task Handle_ExpiryDuringProviderCall_DoesNotStoreTheUrl()
    {
        var answer = _scenario.Primary.Answer;
        _scenario.Primary.Answer = request =>
        {
            _scenario.Clock.Advance(Checkout.Window);

            return answer(request);
        };

        var result = await _scenario.CreateAsync();

        Assert.IsType<Failure.CheckoutExpired>(result.Failure());
        Assert.Null(Assert.Single(_scenario.Store.Checkouts).Url);
    }

    [Fact]
    public async Task Handle_ProviderDisabledDuringCall_DoesNotStoreTheUrl()
    {
        var answer = _scenario.Primary.Answer;
        _scenario.Primary.Answer = request =>
        {
            _scenario.Store.Providers[0].Disable(_scenario.Clock.GetUtcNow());

            return answer(request);
        };

        var result = await _scenario.CreateAsync();

        Assert.IsType<Failure.ProviderUnavailable>(result.Failure());
        Assert.Null(Assert.Single(_scenario.Store.Checkouts).Url);
    }

    [Fact]
    public async Task Handle_OfferChangedAfterReservation_KeepsQuotedAttributesAndPrice()
    {
        var answer = _scenario.Primary.Answer;
        _scenario.Primary.Answer = _ => new ProviderCheckoutResult.Uncertain();
        await _scenario.CreateAsync();
        var price = _scenario.Offer.PriceFor(null)!;
        _scenario.Offer.ChangePrice(price.Id, new Money(1, new Currency("EUR")), _scenario.Clock.GetUtcNow());
        _scenario.Primary.Answer = answer;

        await _scenario.CreateAsync();

        Assert.Equal(CheckoutScenario.BasePrice, _scenario.Primary.Requests[1].Price.MinorUnits);
        Assert.Equal("seats", Assert.Single(Assert.Single(_scenario.Store.Checkouts).Attributes.Items).Key);
    }

    [Fact]
    public async Task Handle_NewAttempt_AsksForASessionEndingWithTheCheckout()
    {
        var expiresAt = _scenario.Clock.GetUtcNow() + Checkout.Window;

        await _scenario.CreateAsync();

        Assert.Equal(expiresAt, Assert.Single(_scenario.Primary.Requests).ExpiresAt);
    }

    [Fact]
    public async Task Handle_FirstSubmissionWithoutCapability_ReturnsTheSession()
    {
        _scenario.Primary.IsCheckoutIdempotent = false;

        var result = await _scenario.CreateAsync();

        Assert.Equal(Assert.Single(_scenario.Store.Checkouts).Id, result.Value().Id);
    }

    [Fact]
    public async Task Handle_ReplayWithoutCapability_DoesNotCallTheProvider()
    {
        _scenario.Primary.IsCheckoutIdempotent = false;
        _scenario.Primary.Answer = _ => new ProviderCheckoutResult.Uncertain();
        await _scenario.CreateAsync();
        _scenario.Primary.Answer = _scenario.Primary.Create;

        var result = await _scenario.CreateAsync();

        Assert.IsType<Failure.ProviderUnavailable>(result.Failure());
        Assert.Single(_scenario.Primary.Requests);
    }

    [Fact]
    public async Task Handle_CompletedKeyWithinTheWindow_ReturnsCompleted()
    {
        await _scenario.CreateAsync();
        _scenario.Store.Checkouts[0].MarkCompleted();

        var result = await _scenario.CreateAsync();

        Assert.IsType<Failure.CheckoutCompleted>(result.Failure());
    }

    [Fact]
    public async Task Handle_CompletedKeyAfterTheWindow_ReturnsCompletedWithoutNewAttempt()
    {
        await _scenario.CreateAsync();
        _scenario.Store.Checkouts[0].MarkCompleted();
        _scenario.Clock.Advance(Checkout.Window);

        var result = await _scenario.CreateAsync();

        Assert.IsType<Failure.CheckoutCompleted>(result.Failure());
        Assert.Null(Assert.Single(_scenario.Store.Checkouts).SupersededAt);
    }

    [Fact]
    public async Task Handle_CompletedKeyOtherRequestAfterTheWindow_ReturnsKeyReused()
    {
        await _scenario.CreateAsync();
        _scenario.Store.Checkouts[0].MarkCompleted();
        _scenario.Clock.Advance(Checkout.Window);

        var result = await _scenario.CreateAsync(CheckoutScenario.Command(country: "DE"));

        Assert.IsType<Failure.IdempotencyKeyReused>(result.Failure());
        Assert.Single(_scenario.Store.Checkouts);
    }

    [Fact]
    public async Task Handle_UnrecordedRejection_DoesNotCallTheProviderAgain()
    {
        _scenario.UnitOfWork.LosesPlainCommits = true;
        _scenario.Primary.Answer = request =>
        {
            _scenario.Primary.Answer = _scenario.Primary.Create;

            return new ProviderCheckoutResult.Rejected();
        };

        var result = await _scenario.CreateAsync();

        Assert.IsType<Failure.ProviderUnavailable>(result.Failure());
        Assert.Single(_scenario.Primary.Requests);
    }

    [Fact]
    public async Task Handle_ProviderSilentUntilTheTimeout_ReturnsUnavailable()
    {
        _scenario.Primary.Silent = true;
        var pending = _scenario.CreateAsync();
        _scenario.Clock.Advance(ProviderTimeout);

        var result = await pending;

        Assert.IsType<Failure.ProviderUnavailable>(result.Failure());
        Assert.Equal(CheckoutStatus.Pending, Assert.Single(_scenario.Store.Checkouts).Status);
    }

    [Fact]
    public void Handle_ProviderSilentBeforeTheTimeout_KeepsWaiting()
    {
        _scenario.Primary.Silent = true;
        var pending = _scenario.CreateAsync();

        _scenario.Clock.Advance(ProviderTimeout - TimeSpan.FromTicks(1));

        Assert.False(pending.IsCompleted);
    }

    [Fact]
    public async Task Handle_CallerCancelsDuringTheProviderCall_PropagatesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        _scenario.Primary.Silent = true;
        var pending = _scenario.CreateCancellableAsync(CheckoutScenario.Command(), cancellation.Token);
        await cancellation.CancelAsync();

        var create = () => pending;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(create);
    }

    [Fact]
    public async Task Handle_WindowEndsWhileRoutingAfterAFailedAttempt_ReturnsExpiredWithoutNewAttempt()
    {
        _scenario.Primary.Answer = _ => new ProviderCheckoutResult.Rejected();
        _scenario.Secondary.Answer = _ => new ProviderCheckoutResult.Rejected();
        await _scenario.CreateAsync();
        _scenario.Store.ProvidersLoading = () => _scenario.Clock.Advance(Checkout.Window);

        var result = await _scenario.CreateAsync();

        Assert.IsType<Failure.CheckoutExpired>(result.Failure());
        Assert.Equal(2, _scenario.Store.Checkouts.Count);
    }

    [Fact]
    public async Task Handle_WindowEndsWhileResuming_ReturnsExpired()
    {
        await _scenario.CreateAsync();
        _scenario.Store.ProvidersLoading = () => _scenario.Clock.Advance(Checkout.Window);

        var result = await _scenario.CreateAsync();

        Assert.IsType<Failure.CheckoutExpired>(result.Failure());
    }

    [Fact]
    public async Task Handle_AttemptSupersededDuringTheCall_ReturnsConcurrentUpdate()
    {
        _scenario.Primary.Answer = request =>
        {
            _scenario.Store.Checkouts[0].Supersede(_scenario.Clock.GetUtcNow());

            return _scenario.Primary.Create(request);
        };

        var result = await _scenario.CreateAsync();

        Assert.IsType<Failure.ConcurrentUpdate>(result.Failure());
        Assert.Null(Assert.Single(_scenario.Store.Checkouts).Url);
    }
}
