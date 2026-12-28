using System.Security.Claims;
using Billing.Api.Authorization;
using Billing.Api.Tests.Support;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Api.Tests.Authorization;

public sealed class AccessPolicyTests
{
    private const string Worker = "elwark.billing.worker";
    private const string OtherClient = "elwark.fit.worker";
    private const string Identity = "elwark.identity.api";
    private const string Backoffice = "elwark.backoffice.web";
    private const string Product = "elwark.folio.api";
    private const string BackofficeActor = "{\"sub\":\"elwark.backoffice.web\"}";
    private const string StaffSubject = "1234";
    private const string StaffSession = "019f0000-0000-7000-8000-000000000001";

    [Fact]
    public async Task AccountEvents_IdentityToken_Succeeds()
    {
        var result = await AuthorizeAsync(Principal(AccountEventClaims()), BillingPolicies.AccountEvents);

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("aud", "billing")]
    [InlineData("scope", "billing.account-events.receive billing.receipts.read")]
    [InlineData("client_id", "elwark.folio.api")]
    [InlineData("sub", "elwark.folio.api")]
    [InlineData("gty", "authorization_code")]
    public async Task AccountEvents_WrongClaim_Fails(string type, string value)
    {
        var claims = AccountEventClaims().Where(claim => claim.Type != type)
            .Append(new Claim(type, value));

        var result = await AuthorizeAsync(Principal(claims), BillingPolicies.AccountEvents);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task AccountEvents_ActorClaim_Fails()
    {
        var claims = AccountEventClaims().Append(new Claim("act", BackofficeActor));

        var result = await AuthorizeAsync(Principal(claims), BillingPolicies.AccountEvents);

        Assert.False(result.Succeeded);
    }

    private static Claim[] AccountEventClaims() =>
    [
        new("aud", BillingPolicies.AccountEventsAudience),
        new("client_id", Identity),
        new("sub", Identity),
        new("gty", "client_credentials"),
        new("scope", BillingPolicies.AccountEvents)
    ];

    [Fact]
    public void FindWriteOperator_MultipleStaffRoles_RecognizesAdmin()
    {
        var principal = Principal(
        [
            .. StaffClaims().Where(claim => claim.Type != "role"),
            new Claim("role", BillingPolicies.ViewerRole),
            new Claim("role", BillingPolicies.AdminRole)
        ]);

        var actor = principal.FindWriteOperator(DateTimeOffset.UtcNow);

        Assert.NotNull(actor);
        Assert.Equal(1234, actor.ActorId.Value);
    }

    [Fact]
    public async Task Maintenance_WorkerToken_Succeeds()
    {
        var principal = Principal(MaintenanceClaims());

        var result = await AuthorizeAsync(principal, BillingPolicies.Maintenance);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task Maintenance_MatchingAuthorizedParty_Succeeds()
    {
        var principal = Principal([.. MaintenanceClaims(), new Claim("azp", Worker)]);

        var result = await AuthorizeAsync(principal, BillingPolicies.Maintenance);

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("aud", BillingPolicies.MachineAudience)]
    [InlineData("aud", BillingPolicies.StaffAudience)]
    [InlineData("scope", "billing.receipts.read")]
    [InlineData("client_id", OtherClient)]
    [InlineData("sub", OtherClient)]
    [InlineData("gty", "authorization_code")]
    public async Task Maintenance_WrongClaim_Fails(string type, string value)
    {
        var principal = Principal(
        [
            .. MaintenanceClaims()
                .Where(claim => claim.Type != type),
            new Claim(type, value)
        ]);

        var result = await AuthorizeAsync(principal, BillingPolicies.Maintenance);

        Assert.False(result.Succeeded);
    }

    [Theory]
    [InlineData("aud")]
    [InlineData("scope")]
    [InlineData("client_id")]
    [InlineData("sub")]
    [InlineData("gty")]
    public async Task Maintenance_MissingClaim_Fails(string type)
    {
        var principal = Principal(
        [
            .. MaintenanceClaims()
                .Where(claim => claim.Type != type)
        ]);

        var result = await AuthorizeAsync(principal, BillingPolicies.Maintenance);

        Assert.False(result.Succeeded);
    }

    [Theory]
    [InlineData("act", "{\"sub\":\"elwark.backoffice.web\"}")]
    [InlineData("azp", OtherClient)]
    [InlineData("aud", BillingPolicies.MachineAudience)]
    public async Task Maintenance_ExtraClaim_Fails(string type, string value)
    {
        var principal = Principal([.. MaintenanceClaims(), new Claim(type, value)]);

        var result = await AuthorizeAsync(principal, BillingPolicies.Maintenance);

        Assert.False(result.Succeeded);
    }

    [Theory]
    [InlineData(BillingPolicies.ReadReceipts)]
    [InlineData(BillingPolicies.ReadOperations)]
    [InlineData(BillingPolicies.WriteOperations)]
    public async Task OtherPolicy_WorkerToken_Fails(string policy)
    {
        var principal = Principal([.. MaintenanceClaims(), new Claim("role", BillingPolicies.AdminRole)]);

        var result = await AuthorizeAsync(principal, policy);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ReadReceipts_IdentityMachineToken_Succeeds()
    {
        var principal = Principal(ReceiptsClaims());

        var result = await AuthorizeAsync(principal, BillingPolicies.ReadReceipts);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task ReadReceipts_ActorClaim_Fails()
    {
        var principal = Principal([.. ReceiptsClaims(), new Claim("act", BackofficeActor)]);

        var result = await AuthorizeAsync(principal, BillingPolicies.ReadReceipts);

        Assert.False(result.Succeeded);
    }

    [Theory]
    [InlineData(BillingPolicies.ReadOperations, BillingPolicies.MachineAudience)]
    [InlineData(BillingPolicies.ReadOperations, BillingPolicies.MaintenanceAudience)]
    [InlineData(BillingPolicies.WriteOperations, BillingPolicies.MachineAudience)]
    [InlineData(BillingPolicies.WriteOperations, BillingPolicies.MaintenanceAudience)]
    public async Task Operations_OtherAudience_Fails(string policy, string audience)
    {
        var principal = Principal(WithAudience(StaffClaims(), audience));

        var result = await AuthorizeAsync(principal, policy);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Checkout_ProductToken_Succeeds()
    {
        var principal = Principal(CheckoutClaims());

        var result = await AuthorizeAsync(principal, BillingPolicies.Checkout);

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("aud", BillingPolicies.StaffAudience)]
    [InlineData("scope", "billing.receipts.read")]
    [InlineData("client_id", Identity)]
    [InlineData("sub", OtherClient)]
    [InlineData("gty", "authorization_code")]
    public async Task Checkout_WrongClaim_Fails(string type, string value)
    {
        var principal = Principal(
        [
            .. CheckoutClaims()
                .Where(claim => claim.Type != type),
            new Claim(type, value)
        ]);

        var result = await AuthorizeAsync(principal, BillingPolicies.Checkout);

        Assert.False(result.Succeeded);
    }

    [Theory]
    [InlineData("act", BackofficeActor)]
    [InlineData("azp", OtherClient)]
    [InlineData("aud", BillingPolicies.MaintenanceAudience)]
    public async Task Checkout_ExtraClaim_Fails(string type, string value)
    {
        var principal = Principal([.. CheckoutClaims(), new Claim(type, value)]);

        var result = await AuthorizeAsync(principal, BillingPolicies.Checkout);

        Assert.False(result.Succeeded);
    }

    private static Claim[] CheckoutClaims() =>
    [
        new("aud", BillingPolicies.MachineAudience),
        new("client_id", Product),
        new("sub", Product),
        new("gty", "client_credentials"),
        new("scope", "billing.checkout")
    ];

    private static Claim[] ReceiptsClaims() =>
    [
        new("aud", BillingPolicies.MachineAudience),
        new("client_id", Identity),
        new("sub", Identity),
        new("gty", "client_credentials"),
        new("scope", "billing.receipts.read")
    ];

    private static Claim[] StaffClaims() =>
    [
        new("aud", BillingPolicies.StaffAudience),
        new("client_id", Backoffice),
        new("act", BackofficeActor),
        new("acr", "elwark:passkey-uv"),
        new("elwark:user_verified_at", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString()),
        new("exp", DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds().ToString()),
        new("sub", StaffSubject),
        new("sid", StaffSession),
        new("scope", "billing.admin.read billing.admin.write"),
        new("role", BillingPolicies.AdminRole)
    ];

    private static Claim[] WithAudience(Claim[] claims, string audience) =>
    [
        .. claims
            .Where(claim => claim.Type != "aud"),
        new Claim("aud", audience)
    ];

    private static Claim[] MaintenanceClaims() =>
    [
        new("aud", BillingPolicies.MaintenanceAudience),
        new("client_id", Worker),
        new("sub", Worker),
        new("gty", "client_credentials"),
        new("scope", "billing.maintenance")
    ];

    private static ClaimsPrincipal Principal(IEnumerable<Claim> claims) =>
        new(new ClaimsIdentity(claims, "test", "sub", "role"));

    private static async Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal principal, string policy)
    {
        await using var app = WebApplication.BuildBillingApi();
        var authorization = app.Services.GetRequiredService<IAuthorizationService>();

        return await authorization.AuthorizeAsync(principal, null, policy);
    }
}
