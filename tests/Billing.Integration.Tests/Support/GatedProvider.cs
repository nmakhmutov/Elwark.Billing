using System.Collections.Concurrent;
using Billing.Application.Providers;
using Billing.Domain;

namespace Billing.Integration.Tests.Support;

internal sealed class GatedProvider : IPaymentProvider
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);
    private readonly ConcurrentQueue<CheckoutId> _calls = new();
    private readonly ConcurrentQueue<ProviderCheckoutRequest> _requests = new();
    private readonly ConcurrentQueue<ProviderCheckoutResult> _answers = new();
    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource? _gate;

    public static ProviderId Name { get; } = new("gated");

    public ProviderId Id => Name;

    public bool IsCheckoutIdempotent => true;

    public IReadOnlyCollection<CheckoutId> Calls => _calls;

    public IReadOnlyCollection<ProviderCheckoutRequest> Requests => _requests;

    public void Hold() =>
        _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Release() =>
        _gate?.TrySetResult();

    public void AnswerNext(ProviderCheckoutResult answer) =>
        _answers.Enqueue(answer);

    public Task WaitForCallAsync() =>
        _entered.Task.WaitAsync(Bound, TestContext.Current.CancellationToken);

    public async Task<ProviderCheckoutResult> CreateCheckoutAsync(
        ProviderCheckoutRequest request,
        CancellationToken cancellationToken
    )
    {
        _calls.Enqueue(request.CheckoutId);
        _requests.Enqueue(request);
        _entered.TrySetResult();
        if (_gate is { } gate)
            await gate.Task.WaitAsync(cancellationToken);

        return _answers.TryDequeue(out var answer)
            ? answer
            : new ProviderCheckoutResult.Created(new Uri($"https://pay.example.test/{request.CheckoutId}"));
    }
}
