using System.Diagnostics;

namespace Billing.Application.Behaviors;

public sealed class MediatorDiagnostics : IDisposable
{
    public const string SourceName = "Billing.Mediator";

    public ActivitySource Source { get; } = new(SourceName);

    public void Dispose() =>
        Source.Dispose();
}
