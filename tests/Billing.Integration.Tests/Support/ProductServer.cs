using System.Collections.Concurrent;
using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Elwark.Contracts.Billing.Events.V1;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using DomainEventId = Billing.Domain.EventId;

namespace Billing.Integration.Tests.Support;

internal delegate Task<HandleBillingEventResponse> ProductAnswer(
    HandleBillingEventRequest request,
    ServerCallContext context
);

internal sealed record ReceivedEvent(HandleBillingEventRequest Request, string? Authorization)
{
    public DomainEventId EventId => ProductServer.EventIdOf(Request);
}

internal sealed class ProductServer : IAsyncDisposable
{
    private readonly ConcurrentQueue<ReceivedEvent> _received = new();
    private readonly TaskCompletionSource _first = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private WebApplication _app = null!;

    public ProductAnswer Answer { get; set; } = Acknowledge;

    public IReadOnlyList<ReceivedEvent> Received => [.. _received];

    public Task FirstReceived => _first.Task;

    public string Address => _app.Urls.Single();

    public static Task<HandleBillingEventResponse> Acknowledge(
        HandleBillingEventRequest request,
        ServerCallContext context
    ) =>
        Task.FromResult(new HandleBillingEventResponse
        {
            EventId = Elwark.Contracts.Common.V1.EventId.From(EventIdOf(request))
        });

    public static ProductAnswer Fail(StatusCode status) =>
        (_, _) => throw new RpcException(new Status(status, "private-product-detail"));

    public static DomainEventId EventIdOf(HandleBillingEventRequest request) =>
        request.EventCase == HandleBillingEventRequest.EventOneofCase.Completed
            ? request.Completed.EventId.ToDomain()
            : request.Reversed.EventId.ToDomain();

    public static async Task<ProductServer> StartAsync(
        X509Certificate2? certificate = null,
        SslProtocols protocols = SslProtocols.Tls13
    )
    {
        var server = new ProductServer();
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddGrpc();
        builder.Services.AddSingleton(server);
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen =>
        {
            listen.Protocols = HttpProtocols.Http2;
            if (certificate is not null)
                listen.UseHttps(certificate, https => https.SslProtocols = protocols);
        }));
        server._app = builder.Build();
        server._app.MapGrpcService<Service>();
        await server._app.StartAsync(TestContext.Current.CancellationToken);

        return server;
    }

    public async ValueTask DisposeAsync() =>
        await _app.DisposeAsync();

    private sealed class Service(ProductServer server) : BillingEventsService.BillingEventsServiceBase
    {
        public override Task<HandleBillingEventResponse> HandleBillingEvent(
            HandleBillingEventRequest request,
            ServerCallContext context
        )
        {
            server._received.Enqueue(
                new ReceivedEvent(request, context.RequestHeaders.GetValue("authorization"))
            );
            server._first.TrySetResult();

            return server.Answer(request, context);
        }
    }
}
