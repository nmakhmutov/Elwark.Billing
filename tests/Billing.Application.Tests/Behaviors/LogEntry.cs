using Microsoft.Extensions.Logging;

namespace Billing.Application.Tests.Behaviors;

public sealed record LogEntry(LogLevel Level, Exception? Exception, string Message);
