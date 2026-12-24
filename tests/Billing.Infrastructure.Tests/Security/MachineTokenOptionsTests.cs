using Billing.Infrastructure.Security;

namespace Billing.Infrastructure.Tests.Security;

public sealed class MachineTokenOptionsTests
{
    private const string Secret = "api-client-secret";
    private const string Endpoint = "https://identity.example.test/connect/token";

    [Fact]
    public void Validate_CompleteCredentials_Succeeds()
    {
        var options = Options(MachineTokenOptions.ApiClientId, Secret, Endpoint);

        var result = new MachineTokenOptions.Validator(true).Validate(null, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_NothingToDeliver_AcceptsMissingCredentials()
    {
        var options = new MachineTokenOptions();

        var result = new MachineTokenOptions.Validator(false).Validate(null, options);

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("elwark.billing.worker", Secret, Endpoint, "MachineTokens:ClientId")]
    [InlineData(MachineTokenOptions.ApiClientId, "", Endpoint, "MachineTokens:ClientSecret")]
    [InlineData(MachineTokenOptions.ApiClientId, Secret, "http://identity.example.test", "MachineTokens:Endpoint")]
    public void Validate_InvalidCredentials_FailsNamingTheSetting(
        string client,
        string secret,
        string endpoint,
        string setting
    )
    {
        var options = Options(client, secret, endpoint);

        var result = new MachineTokenOptions.Validator(true).Validate(null, options);

        Assert.Contains(setting, result.FailureMessage);
    }

    private static MachineTokenOptions Options(string client, string secret, string endpoint) =>
        new() { ClientId = client, ClientSecret = secret, Endpoint = new Uri(endpoint) };
}
