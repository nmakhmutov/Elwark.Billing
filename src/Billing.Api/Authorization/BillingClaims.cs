using System.Globalization;
using System.Security.Claims;
using System.Text.Json;

namespace Billing.Api.Authorization;

internal static class BillingClaims
{
    private const string Identity = "elwark.identity.api";
    private const string Backoffice = "elwark.backoffice.web";
    private const string Worker = "elwark.billing.worker";
    private const string MaintenanceScope = "billing.maintenance";
    private const string ClientCredentials = "client_credentials";

    extension(ClaimsPrincipal user)
    {
        internal bool IsReceiptsCaller() =>
            user.GetSingle("aud") == BillingPolicies.MachineAudience
            && user.GetSingle("sub") == Identity
            && user.IsClient(Identity)
            && user.GetSingle("gty") == ClientCredentials
            && !user.HasClaim(claim => claim.Type == "act")
            && user.HasScope(BillingPolicies.ReadReceipts);

        internal bool IsMaintenanceCaller() =>
            user.GetSingle("aud") == BillingPolicies.MaintenanceAudience
            && user.GetSingle("sub") == Worker
            && user.IsClient(Worker)
            && user.GetSingle("gty") == ClientCredentials
            && !user.HasClaim(claim => claim.Type == "act")
            && user.HasScope(MaintenanceScope);

        internal bool IsOperator(string scope) =>
            user.GetSingle("aud") == BillingPolicies.StaffAudience
            && user.IsClient(Backoffice)
            && !user.HasClaim(claim => claim.Type == "gty")
            && user.GetSingle("acr") == "elwark:passkey-uv"
            && long.TryParse(user.GetSingle("sub"), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && id > 0
            && Guid.TryParseExact(user.GetSingle("sid"), "D", out var session)
            && session != Guid.Empty
            && user.HasScope(scope)
            && IsBackofficeActor(user.GetSingle("act"));

        private bool IsClient(string client) =>
            user.GetSingle("client_id") == client
            && user.FindAll("azp")
                .All(claim => claim.Value == client);

        private bool HasScope(string scope) =>
            user.GetSingle("scope")?.Split(' ').Contains(scope, StringComparer.Ordinal) == true;

        private string? GetSingle(string type) =>
            user.FindAll(type)
                .Select(claim => claim.Value)
                .Take(2)
                .ToArray() is [var value]
                ? value
                : null;
    }

    private static bool IsBackofficeActor(string? actor)
    {
        if (actor is null)
            return false;

        try
        {
            using var document = JsonDocument.Parse(actor);
            var value = document.RootElement;

            return value.ValueKind == JsonValueKind.Object
                && value.TryGetProperty("sub", out var subject)
                && subject.ValueKind == JsonValueKind.String
                && subject.ValueEquals(Backoffice);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
