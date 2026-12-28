using Billing.Application.Providers;
using Billing.Domain;

namespace Billing.Application.Tests.Support;

internal sealed class ScriptedProvider : IPaymentProvider
{
    public ScriptedProvider(string id)
    {
        Id = new ProviderId(id);
        Answer = Create;
    }

    public ProviderId Id { get; }

    public bool IsCheckoutIdempotent { get; set; } = true;

    public bool Silent { get; set; }

    public Task<ProviderCheckoutResult>? PendingAnswer { get; set; }

    public List<ProviderCheckoutRequest> Requests { get; } = [];

    public Func<ProviderCheckoutRequest, ProviderCheckoutResult> Answer { get; set; }

    public ProviderCheckoutResult Create(ProviderCheckoutRequest request) =>
        new ProviderCheckoutResult.Created(new Uri($"https://pay.example.test/{Id}/{request.CheckoutId}"));

    public Task<ProviderCheckoutResult> CreateCheckoutAsync(
        ProviderCheckoutRequest request,
        CancellationToken cancellationToken
    )
    {
        Requests.Add(request);

        return PendingAnswer ?? (Silent
            ? new TaskCompletionSource<ProviderCheckoutResult>().Task
            : Task.FromResult(Answer(request)));
    }
}
