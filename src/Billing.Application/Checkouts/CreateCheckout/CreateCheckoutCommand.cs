using Billing.Application.Catalog;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Extensions;
using Billing.Domain.Offers;
using Mediator;
using Microsoft.Extensions.Logging;

namespace Billing.Application.Checkouts.CreateCheckout;

public sealed record CreateCheckoutCommand(
    ProductClient Caller,
    AccountId AccountId,
    SkuId Sku,
    IdempotencyKey IdempotencyKey,
    ReturnUrl ReturnUrl,
    Country? Country
) : ICommand<Result<CheckoutSession>>;

internal sealed partial class CreateCheckoutCommandHandler(
    ICheckoutRepository checkouts,
    IOfferRepository offers,
    IPaymentProviderRepository providers,
    IEnumerable<IPaymentProvider> adapters,
    IUnitOfWork unitOfWork,
    CheckoutPolicy policy,
    TimeProvider clock,
    ILogger<CreateCheckoutCommandHandler> logger
) : ICommandHandler<CreateCheckoutCommand, Result<CheckoutSession>>
{
    internal static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(10);

    public async ValueTask<Result<CheckoutSession>> Handle(
        CreateCheckoutCommand command,
        CancellationToken cancellationToken
    )
    {
        if (!command.Caller.Allows(command.ReturnUrl))
            return Failure.Invalid.ReturnUrlNotAllowed();

        var rejected = new HashSet<ProviderId>();
        while (true)
        {
            var reservation = await ReserveAsync(command, rejected, cancellationToken);
            var step = await SettleAsync(reservation, command.AccountId, rejected, cancellationToken);
            if (step is CheckoutStep.Finished finished)
                return finished.Result;
        }
    }

    private async Task<CheckoutStep> SettleAsync(
        ReservationResult reservation,
        AccountId accountId,
        HashSet<ProviderId> rejected,
        CancellationToken cancellationToken
    )
    {
        CheckoutStep step = reservation switch
        {
            ReservationResult.Hosted hosted =>
                CheckoutStep.Finished.Create(new Success<CheckoutSession>(hosted.Session)),
            ReservationResult.Refused refused => CheckoutStep.Finished.Create(refused.Failure),
            ReservationResult.Submit submit =>
                await SubmitAsync(submit.Provider, submit.Request, accountId, rejected, cancellationToken),
            ReservationResult.Resubmit resubmit when !resubmit.Provider.IsCheckoutIdempotent =>
                CheckoutStep.Finished.Create(new Failure.ProviderUnavailable()),
            ReservationResult.Resubmit resubmit =>
                await SubmitAsync(resubmit.Provider, resubmit.Request, accountId, rejected, cancellationToken)
        };

        return step;
    }

    private async Task<CheckoutStep> SubmitAsync(
        IPaymentProvider provider,
        ProviderCheckoutRequest request,
        AccountId accountId,
        HashSet<ProviderId> rejected,
        CancellationToken cancellationToken
    )
    {
        if (rejected.Contains(provider.Id))
            return CheckoutStep.Finished.Create(new Failure.ProviderUnavailable());

        var answer = await AskAsync(provider, request, cancellationToken);
        CheckoutStep step = answer switch
        {
            ProviderCheckoutResult.Created created => CheckoutStep.Finished.Create(
                await HostAsync(provider.Id, request.CheckoutId, accountId, created.Url, cancellationToken)
            ),
            ProviderCheckoutResult.Rejected =>
                await DeclineAsync(provider.Id, request.CheckoutId, rejected, cancellationToken),
            ProviderCheckoutResult.Uncertain => CheckoutStep.Finished.Create(new Failure.ProviderUnavailable())
        };

        return step;
    }

    private async Task<CheckoutStep> DeclineAsync(
        ProviderId provider,
        CheckoutId checkout,
        HashSet<ProviderId> rejected,
        CancellationToken cancellationToken
    )
    {
        await FailAsync(checkout, cancellationToken);
        rejected.Add(provider);

        return new CheckoutStep.NextProvider();
    }

    private async Task<ReservationResult> ReserveAsync(
        CreateCheckoutCommand command,
        IReadOnlySet<ProviderId> rejected,
        CancellationToken cancellationToken
    )
    {
        var outcome = await unitOfWork.TryExecuteAsync<ReservationResult>(
            async token =>
            {
                var reservation = await ReserveLockedAsync(command, rejected, token);

                return reservation is ReservationResult.Refused
                    ? TransactionStep<ReservationResult>.RollbackStep.Create(reservation)
                    : TransactionStep<ReservationResult>.CommitStep.Create(reservation);
            },
            cancellationToken
        );

        return outcome switch
        {
            TransactionOutcome<ReservationResult>.Committed committed => committed.Value,
            TransactionOutcome<ReservationResult>.Refused refused => refused.Value,
            TransactionOutcome<ReservationResult>.Conflicted or TransactionOutcome<ReservationResult>.Duplicated =>
                ReservationResult.Refused.Create(new Failure.ConcurrentUpdate())
        };
    }

    private async Task<ReservationResult> ReserveLockedAsync(
        CreateCheckoutCommand command,
        IReadOnlySet<ProviderId> rejected,
        CancellationToken cancellationToken
    )
    {
        var accountActive = await checkouts.LockActiveAccountAsync(command.AccountId, cancellationToken);
        if (!accountActive)
            return ReservationResult.Refused.Create(new Failure.AccountDeleted());

        var request = new CheckoutRequest(
            command.Caller.ProductId,
            command.AccountId,
            command.IdempotencyKey,
            command.Sku,
            command.Country,
            command.ReturnUrl
        );
        var current = await checkouts.LoadCurrentAsync(
            request.ProductId,
            request.AccountId,
            request.IdempotencyKey,
            cancellationToken
        );
        DateTimeOffset? window = null;
        if (current is not null && (current.Status == CheckoutStatus.Completed || !current.IsExpired(clock.UtcNow)))
        {
            if (!current.Matches(request))
                return ReservationResult.Refused.Create(new Failure.IdempotencyKeyReused());

            if (current.Status == CheckoutStatus.Completed)
                return ReservationResult.Refused.Create(new Failure.CheckoutCompleted());

            if (current.DeclinedAt is not null)
                return ReservationResult.Refused.Create(new Failure.CheckoutDeclined());

            if (current.Status == CheckoutStatus.Pending)
            {
                var resumed = await ResumeAsync(current, cancellationToken);

                return resumed;
            }

            window = current.ExpiresAt;
        }

        var offer = await offers.LoadSharedAsync(request.Sku, cancellationToken);
        if (offer is null || offer.ProductId != request.ProductId)
            return ReservationResult.Refused.Create(new Failure.SkuNotFound());

        if (!offer.Active)
            return ReservationResult.Refused.Create(new Failure.OfferInactive());

        var price = offer.PriceFor(request.Country);
        if (price is null)
            return ReservationResult.Refused.Create(new Failure.PriceUnavailable());

        var route = await RouteAsync(price, rejected, cancellationToken);
        if (route is null)
            return ReservationResult.Refused.Create(new Failure.ProviderUnavailable());

        var now = clock.UtcNow;
        if (window <= now)
            return ReservationResult.Refused.Create(new Failure.CheckoutExpired());

        current?.Supersede(now);
        var quote = new CheckoutQuote(price.Id, price.Price, offer.Attributes, route.Adapter.Id, route.Item);
        var checkout = Checkout.Reserve(
            new CheckoutId(clock.NewGuid()),
            request,
            quote,
            window ?? now + Checkout.Window,
            now
        );
        checkouts.Add(checkout);

        return ReservationResult.Submit.Create(route.Adapter, Submission(checkout));
    }

    private async Task<ReservationResult> ResumeAsync(Checkout checkout, CancellationToken cancellationToken)
    {
        var registered = await providers.LoadSharedAsync([checkout.ProviderId], cancellationToken);
        var adapter = adapters.SingleOrDefault(candidate => candidate.Id == checkout.ProviderId);
        if (adapter is null || !registered.Any(provider => provider.Enabled))
            return ReservationResult.Refused.Create(new Failure.ProviderUnavailable());

        if (checkout.IsExpired(clock.UtcNow))
            return ReservationResult.Refused.Create(new Failure.CheckoutExpired());

        return checkout.Url is { } url
            ? ReservationResult.Hosted.Create(new CheckoutSession(checkout.Id, url, checkout.ExpiresAt))
            : ReservationResult.Resubmit.Create(adapter, Submission(checkout));
    }

    private static ProviderCheckoutRequest Submission(Checkout checkout) =>
        new(checkout.Id, checkout.ProviderItem, checkout.Price, checkout.ReturnUrl!.Value, checkout.ExpiresAt);

    private async Task<Route?> RouteAsync(
        OfferPrice price,
        IReadOnlySet<ProviderId> rejected,
        CancellationToken cancellationToken
    )
    {
        var mappings = price.ProviderItems
            .Where(mapping => mapping.Active)
            .Where(mapping => !rejected.Contains(mapping.ProviderId))
            .ToArray();
        if (mappings.IsEmpty)
            return null;

        var ids = mappings
            .Select(mapping => mapping.ProviderId)
            .ToArray();
        var registered = await providers.LoadSharedAsync(ids, cancellationToken);

        return registered
            .Where(provider => provider.Enabled && provider.Accepts(price.Price.Currency))
            .Join(mappings, provider => provider.Id, mapping => mapping.ProviderId, (provider, mapping) => new
            {
                Provider = provider,
                Mapping = mapping
            })
            .OrderBy(candidate => candidate.Provider.Priority)
            .ThenBy(candidate => candidate.Mapping.Priority)
            .ThenBy(candidate => candidate.Provider.Id.ToString(), StringComparer.Ordinal)
            .Join(adapters, candidate => candidate.Provider.Id, adapter => adapter.Id, (candidate, adapter) =>
                new Route(adapter, candidate.Mapping.Item)
            )
            .FirstOrDefault();
    }

    private async Task<ProviderCheckoutResult> AskAsync(
        IPaymentProvider provider,
        ProviderCheckoutRequest request,
        CancellationToken cancellationToken
    )
    {
        using var timeout = new CancellationTokenSource(ProviderTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            var result = await provider
                .CreateCheckoutAsync(request, linked.Token)
                .WaitAsync(linked.Token);

            return result;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogProviderFailure(provider.Id, request.CheckoutId, exception.GetType().Name);

            return new ProviderCheckoutResult.Uncertain();
        }
    }

    private async Task<Result<CheckoutSession>> HostAsync(
        ProviderId provider,
        CheckoutId checkout,
        AccountId accountId,
        Uri url,
        CancellationToken cancellationToken
    )
    {
        if (!WebAddress.TryParse(url.OriginalString, out var address) || !policy.Permits(address))
        {
            LogInvalidUrl(provider, checkout);

            return new Failure.ProviderUnavailable();
        }

        var hosted = new HostedUrl(url.OriginalString);
        var outcome = await unitOfWork.TryExecuteAsync<Result<CheckoutSession>>(
            async token =>
            {
                var result = await HostLockedAsync(checkout, accountId, hosted, token);

                return result.IsFailure
                    ? TransactionStep<Result<CheckoutSession>>.RollbackStep.Create(result)
                    : TransactionStep<Result<CheckoutSession>>.CommitStep.Create(result);
            },
            cancellationToken
        );

        return outcome switch
        {
            TransactionOutcome<Result<CheckoutSession>>.Committed committed => committed.Value,
            TransactionOutcome<Result<CheckoutSession>>.Refused refused => refused.Value,
            TransactionOutcome<Result<CheckoutSession>>.Conflicted
                or TransactionOutcome<Result<CheckoutSession>>.Duplicated => new Failure.ConcurrentUpdate()
        };
    }

    private async Task<Result<CheckoutSession>> HostLockedAsync(
        CheckoutId id,
        AccountId accountId,
        HostedUrl url,
        CancellationToken cancellationToken
    )
    {
        var accountActive = await checkouts.LockActiveAccountAsync(accountId, cancellationToken);
        if (!accountActive)
            return new Failure.AccountDeleted();

        var checkout = await checkouts.LoadAsync(id, cancellationToken);
        if (checkout is null)
            return new Failure.ConcurrentUpdate();

        var registered = await providers.LoadSharedAsync([checkout.ProviderId], cancellationToken);
        var now = clock.UtcNow;
        if (checkout.Status == CheckoutStatus.Completed)
            return new Failure.CheckoutCompleted();

        if (checkout.SupersededAt is not null)
            return new Failure.ConcurrentUpdate();

        if (checkout.IsExpired(now))
            return new Failure.CheckoutExpired();

        if (checkout.Status != CheckoutStatus.Pending || !registered.Any(provider => provider.Enabled))
            return new Failure.ProviderUnavailable();

        if (checkout.Url is null)
            checkout.Host(url, now);

        return new Success<CheckoutSession>(new CheckoutSession(checkout.Id, checkout.Url!.Value, checkout.ExpiresAt));
    }

    private async Task FailAsync(CheckoutId id, CancellationToken cancellationToken)
    {
        var outcome = await unitOfWork.ExecuteAsync(
            async token =>
            {
                var checkout = await checkouts.LoadAsync(id, token);
                if (checkout is { Status: CheckoutStatus.Pending, Url: null })
                    checkout.Fail(clock.UtcNow);

                return id;
            },
            cancellationToken
        );
        if (outcome is not TransactionOutcome<CheckoutId>.Committed)
            LogFailureNotRecorded(id);
    }

    [LoggerMessage(LogLevel.Warning, "Provider {Provider} gave no certain answer for {CheckoutId}: {ErrorType}")]
    private partial void LogProviderFailure(ProviderId provider, CheckoutId checkoutId, string errorType);

    [LoggerMessage(LogLevel.Warning, "Provider {Provider} returned an unacceptable URL for {CheckoutId}")]
    private partial void LogInvalidUrl(ProviderId provider, CheckoutId checkoutId);

    [LoggerMessage(LogLevel.Warning, "The rejection of {CheckoutId} was not recorded")]
    private partial void LogFailureNotRecorded(CheckoutId checkoutId);

    private sealed record Route(IPaymentProvider Adapter, ProviderItem Item);
}
