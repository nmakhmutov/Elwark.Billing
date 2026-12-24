using Billing.Application.Delivery;
using Billing.Domain;
using Microsoft.Extensions.Time.Testing;

namespace Billing.Application.Tests.Delivery;

public sealed class BacklogWarningsTests
{
    private static readonly TimeSpan AlmostTheInterval = TimeSpan.FromMinutes(59);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private static readonly BacklogProblem Stuck = new(new ProductId("folio"), BacklogCondition.Stuck);
    private static readonly BacklogProblem NoEndpoint = new(new ProductId("folio"), BacklogCondition.NoEndpoint);
    private static readonly BacklogProblem AnotherProduct = new(new ProductId("fit"), BacklogCondition.Stuck);

    private readonly FakeTimeProvider _clock = new();
    private readonly BacklogWarnings _warnings;

    public BacklogWarningsTests() =>
        _warnings = new BacklogWarnings(_clock);

    [Fact]
    public void Due_NewProblem_ReportsIt()
    {
        var due = _warnings.Due([Stuck]);

        Assert.Equal([Stuck], due);
    }

    [Fact]
    public void Due_SameProblemWithinTheHour_ReportsNothing()
    {
        _warnings.Due([Stuck]);
        _clock.Advance(AlmostTheInterval);

        var due = _warnings.Due([Stuck]);

        Assert.Empty(due);
    }

    [Fact]
    public void Due_SameProblemAfterTheHour_ReportsItAgain()
    {
        _warnings.Due([Stuck]);
        _clock.Advance(Interval);

        var due = _warnings.Due([Stuck]);

        Assert.Equal([Stuck], due);
    }

    [Fact]
    public void Due_ProblemReappearsAfterItEnded_ReportsItAtOnce()
    {
        _warnings.Due([Stuck]);
        _warnings.Due([]);

        var due = _warnings.Due([Stuck]);

        Assert.Equal([Stuck], due);
    }

    [Fact]
    public void Due_AnotherConditionAndProduct_ReportsOnlyTheNewOnes()
    {
        _warnings.Due([Stuck]);

        var due = _warnings.Due([Stuck, NoEndpoint, AnotherProduct]);

        Assert.Equal(new HashSet<BacklogProblem> { NoEndpoint, AnotherProduct }, due);
    }
}
