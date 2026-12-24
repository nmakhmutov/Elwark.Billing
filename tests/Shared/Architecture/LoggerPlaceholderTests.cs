using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace Billing.Tests.Architecture;

public sealed partial class LoggerPlaceholderTests
{
    private const BindingFlags DeclaredMethods = BindingFlags.DeclaredOnly
        | BindingFlags.Instance
        | BindingFlags.Static
        | BindingFlags.Public
        | BindingFlags.NonPublic;

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "ApplicationName",
        "ConnectionId",
        "Environment",
        "EventId",
        "Exception",
        "Level",
        "Message",
        "MessageTemplate",
        "NewLine",
        "Properties",
        "QueryString",
        "RequestPath",
        "RequestQueryString",
        "SourceContext",
        "Timestamp"
    };

    [Fact]
    public void LoggerMessages_BillingAssemblies_UseNoReservedPlaceholder()
    {
        var templates = Directory.EnumerateFiles(AppContext.BaseDirectory, "Billing.*.dll")
            .Where(path => !path.EndsWith(".Tests.dll", StringComparison.Ordinal))
            .Select(Assembly.LoadFrom)
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetMethods(DeclaredMethods))
            .SelectMany(method => method.GetCustomAttributes<LoggerMessageAttribute>())
            .Select(attribute => attribute.Message)
            .ToArray();

        var collisions = templates
            .Where(template => Placeholder()
                .Matches(template)
                .Any(match => Reserved.Contains(match.Groups[1].Value)))
            .ToArray();

        Assert.NotEmpty(templates);
        Assert.Empty(collisions);
    }

    [GeneratedRegex(@"(?<!\{)\{[@$]?(\w+)")]
    private static partial Regex Placeholder();
}
