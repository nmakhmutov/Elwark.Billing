using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;

namespace Billing.Integration.Tests.Support;

internal sealed class ProductTokenEndpoint : HttpMessageHandler
{
    private int _issued;

    public ConcurrentQueue<string> Forms { get; } = new();

    public string? RefusedScope { get; set; }

    public static string TokenNumber(int number) =>
        $"header.payload.signature-{number}";

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        var form = await request.Content!.ReadAsStringAsync(cancellationToken);
        Forms.Enqueue(form);
        if (RefusedScope is not null && form.EndsWith($"&scope={RefusedScope}", StringComparison.Ordinal))
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

        var token = TokenNumber(Interlocked.Increment(ref _issued));

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { access_token = token, token_type = "Bearer", expires_in = 3600 })
        };
    }
}
