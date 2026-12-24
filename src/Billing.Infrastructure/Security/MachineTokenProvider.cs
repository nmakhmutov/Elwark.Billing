using System.Text.Json;
using System.Text.Json.Serialization;
using Billing.Domain.Extensions;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Security;

public sealed class MachineTokenProvider(
    IHttpClientFactory clients,
    IOptions<MachineTokenOptions> options,
    HybridCache cache,
    TimeProvider clock
) : IDisposable
{
    internal const string HttpClientName = "BillingProductMachineTokens";
    internal const string CacheKeyPrefix = "api:machine-token:";

    private const int MaximumResponseBytes = 32_768;
    private const int MaximumTokenLength = 16_384;
    private const int MaximumLifetimeSeconds = 3600;
    private const int MaximumRefreshMarginSeconds = 30;
    private const int RefreshMarginDivisor = 10;
    private const string InvalidResponse = "The product token response was invalid.";
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RenewalWindow = TimeSpan.FromSeconds(5);

    private static readonly HybridCacheEntryOptions EntryOptions = new()
    {
        Expiration = TimeSpan.FromSeconds(MaximumLifetimeSeconds),
        LocalCacheExpiration = TimeSpan.FromSeconds(MaximumLifetimeSeconds),
        Flags = HybridCacheEntryFlags.DisableDistributedCache
    };

    private static readonly HybridCacheEntryOptions RenewalOptions = new()
    {
        Expiration = RenewalWindow,
        LocalCacheExpiration = RenewalWindow,
        Flags = HybridCacheEntryFlags.DisableDistributedCache
    };

    private static readonly HybridCacheEntryOptions PeekOptions = new()
    {
        Flags = HybridCacheEntryFlags.DisableDistributedCache
            | HybridCacheEntryFlags.DisableUnderlyingData
            | HybridCacheEntryFlags.DisableLocalCacheWrite
    };

    private readonly SemaphoreSlim _replacement = new(1, 1);

    public async Task<string> GetAsync(string scope, CancellationToken cancellationToken)
    {
        var key = CacheKeyPrefix + scope;
        var created = false;
        var token = await cache.GetOrCreateAsync(
                key,
                async cancellation =>
                {
                    created = true;
                    var result = await RequestAsync(scope, cancellation);

                    return result;
                },
                EntryOptions
            )
            .AsTask()
            .WaitAsync(cancellationToken);
        if (created || token.ExpiresAt > clock.UtcNow)
            return token.Value;

        var fresh = await cache.GetOrCreateAsync(
                $"{key}:renew:{token.ExpiresAt.UtcTicks}",
                (Provider: this, Scope: scope),
                static (state, cancellation) =>
                    new ValueTask<MachineToken>(state.Provider.RenewAsync(state.Scope, cancellation)),
                RenewalOptions
            )
            .AsTask()
            .WaitAsync(cancellationToken);

        return fresh.Value;
    }

    public async Task EvictAsync(string scope, string rejected, CancellationToken cancellationToken)
    {
        var key = CacheKeyPrefix + scope;
        await _replacement.WaitAsync(cancellationToken);
        try
        {
            var cached = await cache.GetOrCreateAsync(
                key,
                static _ => ValueTask.FromResult<MachineToken?>(null),
                PeekOptions,
                cancellationToken: cancellationToken
            );
            if (cached?.Value == rejected)
                await cache.RemoveAsync(key, cancellationToken);
        }
        finally
        {
            _replacement.Release();
        }
    }

    private async Task<MachineToken> RenewAsync(string scope, CancellationToken cancellationToken)
    {
        var fresh = await RequestAsync(scope, cancellationToken);
        await _replacement.WaitAsync(cancellationToken);
        try
        {
            await cache.SetAsync(CacheKeyPrefix + scope, fresh, EntryOptions, cancellationToken: cancellationToken);
        }
        finally
        {
            _replacement.Release();
        }

        return fresh;
    }

    public void Dispose() =>
        _replacement.Dispose();

    private async Task<MachineToken> RequestAsync(string scope, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);
        var requestedAt = clock.UtcNow;
        var settings = options.Value;
        using var http = clients.CreateClient(HttpClientName);
        using var content = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = settings.ClientId,
                ["client_secret"] = settings.ClientSecret,
                ["scope"] = scope
            }
        );
        using var request = new HttpRequestMessage(HttpMethod.Post, settings.Endpoint) { Content = content };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("The product token request failed.", null, response.StatusCode);

        TokenResponse? body;
        try
        {
            await response.Content.LoadIntoBufferAsync(MaximumResponseBytes, timeout.Token);
            body = await response.Content.ReadFromJsonAsync<TokenResponse>(timeout.Token);
        }
        catch (JsonException)
        {
            throw new HttpRequestException(InvalidResponse);
        }

        if (body is not { AccessToken.Length: > 0 and <= MaximumTokenLength, ExpiresIn: > 0 }
            || !string.Equals(body.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase)
            || !body.AccessToken.All(character =>
                char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_'
            ))
            throw new HttpRequestException(InvalidResponse);

        var lifetime = TimeSpan.FromSeconds(Math.Min(body.ExpiresIn, MaximumLifetimeSeconds));
        var margin = TimeSpan.FromSeconds(
            Math.Min(MaximumRefreshMarginSeconds, lifetime.TotalSeconds / RefreshMarginDivisor)
        );

        return new MachineToken(body.AccessToken, requestedAt + lifetime - margin);
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("token_type")] string? TokenType,
        [property: JsonPropertyName("expires_in")] long ExpiresIn
    );
}
