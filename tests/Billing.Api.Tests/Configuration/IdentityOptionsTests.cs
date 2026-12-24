using Billing.Api.Configuration;

namespace Billing.Api.Tests.Configuration;

public sealed class IdentityOptionsTests
{
    [Fact]
    public void Validate_HttpsAuthority_Succeeds()
    {
        var options = new IdentityOptions { Authority = "https://identity.example.test/" };

        var result = new IdentityOptions.Validator().Validate(null, options);

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("")]
    [InlineData("identity.example.test")]
    [InlineData("http://identity.example.test/")]
    [InlineData("https://user@identity.example.test/")]
    [InlineData("https://identity.example.test/?tenant=1")]
    [InlineData("https://identity.example.test/#fragment")]
    public void Validate_UnsafeAuthority_Fails(string authority)
    {
        var options = new IdentityOptions { Authority = authority };

        var result = new IdentityOptions.Validator().Validate(null, options);

        Assert.Contains(IdentityOptions.AuthorityKey, result.FailureMessage);
    }
}
