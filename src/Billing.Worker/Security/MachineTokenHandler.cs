using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using Grpc.Core;

namespace Billing.Worker.Security;

internal sealed class MachineTokenHandler(MachineTokenProvider tokens) : DelegatingHandler
{
    private const string GrpcStatusHeader = "grpc-status";

    private static readonly string UnauthenticatedStatus =
        ((int)StatusCode.Unauthenticated).ToString(CultureInfo.InvariantCulture);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        var token = await tokens.GetAsync(cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await base.SendAsync(request, cancellationToken);
        if (IsUnauthenticated(response))
            await tokens.EvictAsync(token, cancellationToken);

        return response;
    }

    private static bool IsUnauthenticated(HttpResponseMessage response) =>
        response.StatusCode == HttpStatusCode.Unauthorized
        || response.Headers.TryGetValues(GrpcStatusHeader, out var values)
        && values.Contains(UnauthenticatedStatus);
}
