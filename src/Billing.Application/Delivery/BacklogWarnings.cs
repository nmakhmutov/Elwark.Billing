using Billing.Domain.Extensions;

namespace Billing.Application.Delivery;

internal sealed class BacklogWarnings(TimeProvider clock)
{
    internal static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private readonly Lock _gate = new();
    private Dictionary<BacklogProblem, DateTimeOffset> _reported = new();

    public IReadOnlySet<BacklogProblem> Due(IReadOnlyCollection<BacklogProblem> current)
    {
        lock (_gate)
        {
            var now = clock.UtcNow;
            var due = new HashSet<BacklogProblem>();
            var lasting = new Dictionary<BacklogProblem, DateTimeOffset>();
            foreach (var problem in current)
            {
                if (_reported.TryGetValue(problem, out var reportedAt) && now - reportedAt < Interval)
                    lasting[problem] = reportedAt;
                else
                {
                    lasting[problem] = now;
                    due.Add(problem);
                }
            }

            _reported = lasting;

            return due;
        }
    }
}
