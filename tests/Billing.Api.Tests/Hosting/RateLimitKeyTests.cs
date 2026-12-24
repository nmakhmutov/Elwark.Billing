using System.Security.Claims;
using Billing.Api.Hosting;
using Microsoft.AspNetCore.Http;

namespace Billing.Api.Tests.Hosting;

public sealed class RateLimitKeyTests
{
    private const string Machine = "elwark.identity.api";
    private const string Delegate = "elwark.backoffice.web";
    private const string Subject = "1234";
    private const string MachineKey = "caller:elwark.identity.api";
    private const string DelegatedKey = "caller:elwark.backoffice.web:1234";

    [Fact]
    public void RateLimitKey_MachineToken_UsesClient()
    {
        var context = Context(Machine, Machine);

        var key = context.RateLimitKey;

        Assert.Equal(MachineKey, key);
    }

    [Fact]
    public void RateLimitKey_DelegatedToken_UsesClientAndSubject()
    {
        var context = Context(Delegate, Subject);

        var key = context.RateLimitKey;

        Assert.Equal(DelegatedKey, key);
    }

    private static DefaultHttpContext Context(string client, string subject) =>
        new()
        {
            User = new ClaimsPrincipal(
                new ClaimsIdentity([new Claim("client_id", client), new Claim("sub", subject)], "test")
            )
        };
}
