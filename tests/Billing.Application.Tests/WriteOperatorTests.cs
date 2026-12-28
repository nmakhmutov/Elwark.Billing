using Billing.Domain;

namespace Billing.Application.Tests;

public sealed class WriteOperatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CanWrite_FreshDelegatedAdmin_Allows()
    {
        var actor = Operator();

        Assert.True(actor.CanWrite(Now));
    }

    [Fact]
    public void CanWrite_ConfirmationAtAgeLimit_Allows()
    {
        var actor = Operator() with { VerifiedAt = Now.AddMinutes(-2) };

        Assert.True(actor.CanWrite(Now));
    }

    [Fact]
    public void CanWrite_ExpiredConfirmation_Denies()
    {
        var actor = Operator() with { VerifiedAt = Now.AddMinutes(-2).AddTicks(-1) };

        Assert.False(actor.CanWrite(Now));
    }

    [Fact]
    public void CanWrite_FutureConfirmation_Denies()
    {
        var actor = Operator() with { VerifiedAt = Now.AddTicks(1) };

        Assert.False(actor.CanWrite(Now));
    }

    [Fact]
    public void CanWrite_ExpiredSession_Denies()
    {
        var actor = Operator() with { ExpiresAt = Now };

        Assert.False(actor.CanWrite(Now));
    }

    [Fact]
    public void CanWrite_Viewer_Denies()
    {
        var actor = Operator() with { IsAdmin = false };

        Assert.False(actor.CanWrite(Now));
    }

    [Fact]
    public void CanWrite_WithoutScope_Denies()
    {
        var actor = Operator() with { HasWriteScope = false };

        Assert.False(actor.CanWrite(Now));
    }

    [Fact]
    public void CanWrite_WithoutDelegation_Denies()
    {
        var actor = Operator() with { IsDelegated = false };

        Assert.False(actor.CanWrite(Now));
    }

    [Fact]
    public void CanWrite_NoSession_Denies()
    {
        var actor = Operator() with { SessionId = Guid.Empty };

        Assert.False(actor.CanWrite(Now));
    }

    [Fact]
    public void CanWrite_DefaultActor_Denies()
    {
        var actor = Operator() with { ActorId = default };

        Assert.False(actor.CanWrite(Now));
    }

    private static WriteOperator Operator() =>
        new(new AccountId(1234), Guid.NewGuid(), Now, Now.AddMinutes(5), true, true, true);
}
