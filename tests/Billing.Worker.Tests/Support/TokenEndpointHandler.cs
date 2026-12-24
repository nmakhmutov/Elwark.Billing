using System.Net;
using System.Net.Http.Json;

namespace Billing.Worker.Tests.Support;

internal sealed class TokenEndpointHandler : HttpMessageHandler
{
    public const int LifetimeSeconds = 3600;
    public const string AccessToken = "header.payload.signature";
    public const string BearerType = "Bearer";

    private int _requests;

    public int Requests => _requests;

    public HttpMethod? LastMethod { get; private set; }

    public Uri? LastUri { get; private set; }

    public string LastBody { get; private set; } = string.Empty;

    public Task? Gate { get; set; }

    public string Token { get; set; } = AccessToken;

    public string TokenType { get; init; } = BearerType;

    public long Lifetime { get; init; } = LifetimeSeconds;

    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    public string? RawBody { get; init; }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        Interlocked.Increment(ref _requests);
        LastMethod = request.Method;
        LastUri = request.RequestUri;
        LastBody = await request.Content!.ReadAsStringAsync(cancellationToken);
        if (Gate is not null)
            await Gate;

        return new HttpResponseMessage(Status)
        {
            Content = RawBody is null
                ? JsonContent.Create(new { access_token = Token, token_type = TokenType, expires_in = Lifetime })
                : new StringContent(RawBody)
        };
    }
}
