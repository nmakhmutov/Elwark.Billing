using Billing.Infrastructure.Health;

namespace Billing.Infrastructure.Tests.Health;

public sealed class HealthOptionsTests
{
    [Fact]
    public void Validate_Defaults_Succeeds()
    {
        var result = new HealthOptions.Validator().Validate(null, new HealthOptions());

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_ZeroTimeout_Fails()
    {
        var options = new HealthOptions { Timeout = TimeSpan.Zero };

        var result = new HealthOptions.Validator().Validate(null, options);

        Assert.True(result.Failed);
    }

    [Fact]
    public void Validate_ZeroCacheDuration_Fails()
    {
        var options = new HealthOptions { CacheDuration = TimeSpan.Zero };

        var result = new HealthOptions.Validator().Validate(null, options);

        Assert.True(result.Failed);
    }
}
