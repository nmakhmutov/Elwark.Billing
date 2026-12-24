using System.Data.Common;

namespace Billing.Api.Errors;

internal static class TransientFailureExtensions
{
    extension(Exception exception)
    {
        internal bool IsTransientStorageFailure =>
            exception is DbException { IsTransient: true }
            || (exception.InnerException is { IsTransientStorageFailure: true });
    }
}
