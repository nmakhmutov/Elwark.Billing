using Billing.Application.Delivery;
using Billing.Domain;
using Billing.Infrastructure.Security;
using Elwark.Contracts.Billing.Events.V1;
using Grpc.Core;

namespace Billing.Api.Grpc.Clients;

internal sealed class BillingEventSender(
    ProductEventChannels channels,
    MachineTokenProvider tokens,
    TimeProvider clock
) : IBillingEventSender
{
    internal static readonly TimeSpan CallTimeout = IBillingEventSender.MaximumDuration / 2;

    private const string Unmappable = "UnmappableEvent";
    private const string MismatchedEvent = "EventIdMismatch";

    public IReadOnlyCollection<ProductId> Products =>
        channels.Products;

    public async Task<DeliveryResult> SendAsync(
        ProductId product,
        BillingEvent billingEvent,
        CancellationToken cancellationToken
    )
    {
        HandleBillingEventRequest request;
        try
        {
            request = HandleBillingEventRequest.From(billingEvent);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
            or NullReferenceException or OverflowException)
        {
            return DeliveryResult.Rejected.Create(Unmappable);
        }

        var destination = channels.For(product);
        string token;
        try
        {
            using var patience = new CancellationTokenSource(CallTimeout, clock);
            using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, patience.Token);
            token = await tokens.GetAsync(destination.Scope, waiting.Token);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            return DeliveryResult.NotContacted.Create(exception.GetType().Name);
        }

        using var timeout = new CancellationTokenSource(CallTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            var headers = new Metadata { { "authorization", $"Bearer {token}" } };
            var response = await destination.Client.HandleBillingEventAsync(
                request,
                headers,
                cancellationToken: linked.Token
            );

            return response.EventId?.TryToDomain() == billingEvent.Id
                ? new DeliveryResult.Acknowledged()
                : DeliveryResult.Failed.Create(MismatchedEvent);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            if (timeout.IsCancellationRequested)
                return DeliveryResult.Failed.Create(nameof(StatusCode.DeadlineExceeded));

            if (exception is not RpcException rpc)
                return DeliveryResult.Failed.Create(exception.GetType().Name);

            if (rpc.StatusCode is StatusCode.Unauthenticated or StatusCode.PermissionDenied)
                await tokens.EvictAsync(destination.Scope, token, cancellationToken);

            return Refusal(rpc.StatusCode);
        }
    }

    private static DeliveryResult Refusal(StatusCode status) =>
        status switch
        {
            StatusCode.Unauthenticated => DeliveryResult.CredentialsRefused.Create(status.ToString()),
            StatusCode.InvalidArgument
                or StatusCode.Unimplemented
                or StatusCode.FailedPrecondition
                or StatusCode.OutOfRange
                or StatusCode.NotFound
                or StatusCode.PermissionDenied => DeliveryResult.Rejected.Create(status.ToString()),
            _ => DeliveryResult.Failed.Create(status.ToString())
        };
}
