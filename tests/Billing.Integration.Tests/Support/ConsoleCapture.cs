namespace Billing.Integration.Tests.Support;

internal sealed class ConsoleCapture : IDisposable
{
    private readonly TextWriter _original = Console.Out;
    private readonly StringWriter _captured = new();

    public ConsoleCapture() =>
        Console.SetOut(_captured);

    public string[] Lines => _captured.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    public void Dispose() =>
        Console.SetOut(_original);
}
