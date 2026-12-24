using System.Data.Common;
using System.Text.RegularExpressions;
using Billing.Domain.Extensions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Billing.Infrastructure.Persistence;

internal sealed class RowLockInterceptor : DbCommandInterceptor
{
    internal const string ForUpdateTag = "billing:row-lock:for-update";
    internal const string ForShareTag = "billing:row-lock:for-share";
    internal const string SkipLockedTag = "billing:row-lock:skip-locked";

    private const string TagLinePrefix = "-- ";
    private const string ForUpdateClause = "FOR UPDATE";
    private const string ForShareClause = "FOR SHARE";
    private const string SkipLockedClause = "FOR UPDATE SKIP LOCKED";
    private const string SelectKeyword = "SELECT";
    private const char LineBreak = '\n';
    private const char StatementEnd = ';';
    private const string ReaderOnlyMessage = "The row lock tag '{0}' is only supported on a SELECT query.";
    private const string ConflictingTagsMessage = "A query cannot carry both '{0}' and '{1}'.";
    private const string TransactionRequiredMessage = "The row lock tag '{0}' requires an active transaction.";

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result
    )
    {
        Complete(command);

        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default
    )
    {
        Complete(command);

        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result
    )
    {
        Reject(command);

        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        Reject(command);

        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result
    )
    {
        Reject(command);

        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default
    )
    {
        Reject(command);

        return ValueTask.FromResult(result);
    }

    private static void Reject(DbCommand command)
    {
        var rowLock = LockOf(TagsOf(command.CommandText));
        if (rowLock is not null)
            throw new InvalidOperationException(string.Format(ReaderOnlyMessage, rowLock.Tag));
    }

    private static void Complete(DbCommand command)
    {
        var tags = TagsOf(command.CommandText);
        var rowLock = LockOf(tags);
        if (rowLock is null)
            return;

        if (command.Transaction is null)
            throw new InvalidOperationException(string.Format(TransactionRequiredMessage, rowLock.Tag));

        var body = string.Join(LineBreak, command.CommandText.Split(LineBreak).Skip(tags.Count)).Trim();
        var text = command.CommandText.TrimEnd().TrimEnd(StatementEnd).TrimEnd();
        if (body.EndsWith(rowLock.Clause, StringComparison.Ordinal))
            body = body[..^rowLock.Clause.Length].TrimEnd();
        if (!IsPlainSingleTableSelect(body))
            throw new InvalidOperationException(
                $"The row lock tag '{rowLock.Tag}' requires a supported single-table SELECT "
                + "without JOIN or unsafe subqueries."
            );

        if (text.EndsWith(rowLock.Clause, StringComparison.Ordinal))
            return;

        command.CommandText = $"{text}{LineBreak}{rowLock.Clause}";
    }

    private static List<string> TagsOf(string commandText) =>
        commandText.StartsWith(TagLinePrefix, StringComparison.Ordinal)
            ? commandText
                .Split(LineBreak)
                .TakeWhile(line => line.StartsWith(TagLinePrefix, StringComparison.Ordinal))
                .Select(line => line[TagLinePrefix.Length..].TrimEnd())
                .ToList()
            : [];

    private static bool IsPlainSingleTableSelect(string body)
    {
        if (!body.StartsWith(SelectKeyword + " ", StringComparison.OrdinalIgnoreCase)
            || body.TrimEnd(StatementEnd).Contains(StatementEnd)
            || Regex.IsMatch(body, @"\bJOIN\b|\bFOR\s+(UPDATE|SHARE)\b", RegexOptions.IgnoreCase)
            || !Regex.IsMatch(body, @"\bFROM\s+", RegexOptions.IgnoreCase))
            return false;

        var selects = Regex.Matches(body, @"\bSELECT\b", RegexOptions.IgnoreCase);
        var exists = Regex.Matches(body, @"\bEXISTS\b", RegexOptions.IgnoreCase);
        var where = body.IndexOf("WHERE", StringComparison.OrdinalIgnoreCase);
        var from = body.IndexOf("FROM", StringComparison.OrdinalIgnoreCase);
        if ((where >= 0 && from > where) || Regex.IsMatch(body, @"\bFROM\s*\(", RegexOptions.IgnoreCase)
            || selects.Count != exists.Count + 1 || (exists.IsNotEmpty && where < 0))
            return false;

        foreach (Match select in selects.Cast<Match>().Skip(1))
        {
            var prefix = body[..select.Index];
            if (select.Index < where || !Regex.IsMatch(prefix, @"\bNOT\s+EXISTS\s*\(\s*$", RegexOptions.IgnoreCase))
                return false;
        }

        return true;
    }

    private static RowLock? LockOf(List<string> tags)
    {
        var present = new List<RowLock>();
        if (tags.Contains(SkipLockedTag))
            present.Add(new RowLock(SkipLockedTag, SkipLockedClause));

        if (tags.Contains(ForUpdateTag))
            present.Add(new RowLock(ForUpdateTag, ForUpdateClause));

        if (tags.Contains(ForShareTag))
            present.Add(new RowLock(ForShareTag, ForShareClause));

        if (present.Count > 1)
            throw new InvalidOperationException(string.Format(ConflictingTagsMessage, present[0].Tag, present[1].Tag));

        return present.SingleOrDefault();
    }

    private sealed record RowLock(string Tag, string Clause);
}
