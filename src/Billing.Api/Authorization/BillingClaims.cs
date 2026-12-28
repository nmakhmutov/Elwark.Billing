using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Billing.Api.Configuration;
using Billing.Application;
using Billing.Domain;
using Billing.Infrastructure.Security;

namespace Billing.Api.Authorization;

internal static class BillingClaims
{
    private const string Identity = "elwark.identity.api";
    private const string Backoffice = "elwark.backoffice.web";
    private const string Worker = "elwark.billing.worker";
    private const string MaintenanceScope = "billing.maintenance";
    private const string ClientCredentials = "client_credentials";

    internal static IReadOnlySet<string> ReservedClients { get; } =
        new HashSet<string>(
            [Identity, Backoffice, Worker, MachineTokenOptions.ApiClientId],
            StringComparer.Ordinal
        );

    extension(ClaimsPrincipal user)
    {
        internal bool IsAccountEventsCaller() =>
            user.GetSingle("aud") == BillingPolicies.AccountEventsAudience
            && user.GetSingle("sub") == Identity
            && user.IsClient(Identity)
            && user.GetSingle("gty") == ClientCredentials
            && !user.HasClaim(claim => claim.Type == "act")
            && user.GetSingle("scope") == BillingPolicies.AccountEvents;

        internal bool IsReceiptsCaller() =>
            user.GetSingle("aud") == BillingPolicies.MachineAudience
            && user.GetSingle("sub") == Identity
            && user.IsClient(Identity)
            && user.GetSingle("gty") == ClientCredentials
            && !user.HasClaim(claim => claim.Type == "act")
            && user.HasScope(BillingPolicies.ReadReceipts);

        internal ProductClient? FindProduct(ProductsOptions products) =>
            products.Find(user.GetSingle("client_id"));

        internal bool IsCheckoutCaller(ProductsOptions products) =>
            user.GetSingle("aud") == BillingPolicies.MachineAudience
            && user.GetSingle("client_id") is { } client
            && products.Find(client) is not null
            && user.GetSingle("sub") == client
            && user.IsClient(client)
            && user.GetSingle("gty") == ClientCredentials
            && !user.HasClaim(claim => claim.Type == "act")
            && user.HasScope(BillingPolicies.Checkout);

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

        internal WriteOperator? FindWriteOperator(DateTimeOffset now)
        {
            if (!user.IsOperator(BillingPolicies.WriteOperations)
                || !user.IsInRole(BillingPolicies.AdminRole)
                || !TryReadUnixTime(user.GetSingle("elwark:user_verified_at"), out var verified)
                || !TryReadUnixTime(user.GetSingle("exp"), out var expiry))
                return null;

            var actor = long.Parse(user.GetSingle("sub")!, CultureInfo.InvariantCulture);
            var session = Guid.Parse(user.GetSingle("sid")!);

            var writeOperator = new WriteOperator(
                new AccountId(actor),
                session,
                verified,
                expiry,
                true,
                true,
                true
            );

            return writeOperator.CanWrite(now) ? writeOperator : null;
        }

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

    private static bool TryReadUnixTime(string? claim, out DateTimeOffset time)
    {
        time = default;
        if (!long.TryParse(claim, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
            return false;

        time = DateTimeOffset.FromUnixTimeSeconds(seconds);

        return true;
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
