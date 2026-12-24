namespace Billing.Application;

public sealed record PagedList<T>(IReadOnlyList<T> Items, bool HasMore)
{
    public static PagedList<T> From(IReadOnlyList<T> fetched, int limit) =>
        new([.. fetched.Take(limit)], fetched.Count > limit);
}
