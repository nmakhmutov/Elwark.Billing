using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Elwark.CollectionAnalyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StringEmptinessAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new(
        "ELW0002",
        "Use string emptiness properties",
        "Use IsEmpty or IsNotEmpty for blank strings",
        "Style",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(
            GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics
        );
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(Analyze, OperationKind.Invocation);
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var method = ((IInvocationOperation)context.Operation).TargetMethod;
        if (method.ContainingType.SpecialType != SpecialType.System_String
            || method.Name is not (nameof(string.IsNullOrEmpty) or nameof(string.IsNullOrWhiteSpace)))
            return;

        if (context.ContainingSymbol is IMethodSymbol
            {
                AssociatedSymbol.Name: "IsEmpty",
                ContainingType.ExtensionParameter.Type.SpecialType: SpecialType.System_String,
                ContainingType.ContainingType.Name: "StringExtensions",
                ContainingNamespace.Name: "Extensions" or "Licensing"
            })
            return;

        var location = context.Operation.Syntax.GetLocation();
        if (!context.IsGeneratedCode || location.GetMappedLineSpan().HasMappedPath)
            context.ReportDiagnostic(Diagnostic.Create(Rule, location));
    }
}
