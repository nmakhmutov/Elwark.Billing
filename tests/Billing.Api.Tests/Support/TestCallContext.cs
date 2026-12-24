using Grpc.Core;
using Microsoft.AspNetCore.Http;

namespace Billing.Api.Tests.Support;

internal sealed class TestCallContext : ServerCallContext
{
    private const string HttpContextKey = "__HttpContext";

    private readonly Dictionary<object, object> _state;
    private readonly CancellationToken _cancellationToken;

    public TestCallContext(string traceId, CancellationToken cancellationToken = default)
    {
        _cancellationToken = cancellationToken;
        _state = new Dictionary<object, object>
        {
            [HttpContextKey] = new DefaultHttpContext { TraceIdentifier = traceId }
        };
    }

    protected override string MethodCore => "/test.Service/Method";

    protected override string HostCore => "localhost";

    protected override string PeerCore => "peer";

    protected override DateTime DeadlineCore => DateTime.MaxValue;

    protected override Metadata RequestHeadersCore { get; } = new();

    protected override CancellationToken CancellationTokenCore => _cancellationToken;

    protected override Metadata ResponseTrailersCore { get; } = new();

    protected override Status StatusCore { get; set; }

    protected override WriteOptions? WriteOptionsCore { get; set; }

    protected override AuthContext AuthContextCore { get; } = new(null, new Dictionary<string, List<AuthProperty>>());

    protected override IDictionary<object, object> UserStateCore => _state;

    protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) =>
        null!;

    protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) =>
        Task.CompletedTask;
}
