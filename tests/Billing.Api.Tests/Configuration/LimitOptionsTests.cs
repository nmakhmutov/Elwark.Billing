using Billing.Api.Configuration;

namespace Billing.Api.Tests.Configuration;

public sealed class LimitOptionsTests
{
    [Fact]
    public void Validate_DefaultRateLimits_Succeeds()
    {
        var result = new RateLimitOptions.Validator().Validate(null, new RateLimitOptions());

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_EmptyBucket_Fails()
    {
        var options = new RateLimitOptions { Webhook = new RateLimitOptions.Bucket() };

        var result = new RateLimitOptions.Validator().Validate(null, options);

        Assert.True(result.Failed);
    }

    [Fact]
    public void Validate_ZeroRequestLimit_Fails()
    {
        var options = new RequestLimitOptions { HttpBodyBytes = 0 };

        var result = new RequestLimitOptions.Validator().Validate(null, options);

        Assert.True(result.Failed);
    }

    [Fact]
    public void Validate_ZeroTimeout_Fails()
    {
        var options = new TimeoutOptions { WebhookSeconds = 0 };

        var result = new TimeoutOptions.Validator().Validate(null, options);

        Assert.True(result.Failed);
    }
}
