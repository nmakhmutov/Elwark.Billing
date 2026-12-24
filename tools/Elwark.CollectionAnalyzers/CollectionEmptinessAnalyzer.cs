using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Elwark.CollectionAnalyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CollectionEmptinessAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new(
        "ELW0001",
        "Use collection emptiness properties",
        "Use IsEmpty or IsNotEmpty for in-memory collections",
        "Style",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var enumerable = start.Compilation.GetTypeByMetadataName("System.Linq.Enumerable");
            var sequence = start.Compilation.GetTypeByMetadataName("System.Collections.Generic.IEnumerable`1");
            var queryable = start.Compilation.GetTypeByMetadataName("System.Linq.IQueryable");
            var expression = start.Compilation.GetTypeByMetadataName("System.Linq.Expressions.Expression`1");
            if (enumerable is null || sequence is null || queryable is null || expression is null) return;

            var analysis = new CollectionAnalysis(enumerable, sequence, queryable, expression);
            start.RegisterOperationAction(analysis.Analyze, OperationKind.Invocation, OperationKind.Binary,
                OperationKind.IsPattern, OperationKind.PropertySubpattern);
        });
    }

    private sealed class CollectionAnalysis(
        INamedTypeSymbol enumerable,
        INamedTypeSymbol sequence,
        INamedTypeSymbol queryable,
        INamedTypeSymbol expression)
    {
        public void Analyze(OperationAnalysisContext context)
        {
            if (IsCollectionExtension(context.ContainingSymbol)) return;

            var isEmptinessCheck = context.Operation switch
            {
                IInvocationOperation invocation => IsEnumerableMethod(invocation, "Any"),
                IBinaryOperation { IsLifted: false } binary => IsSizeComparison(binary),
                IIsPatternOperation pattern => IsSizePattern(pattern.Value, pattern.Pattern),
                IPropertySubpatternOperation pattern => IsSizePattern(pattern.Member, pattern.Pattern),
                _ => false
            };
            if (isEmptinessCheck && !IsInExpressionTree(context.Operation))
                context.ReportDiagnostic(Diagnostic.Create(Rule, context.Operation.Syntax.GetLocation()));
        }

        private static bool IsCollectionExtension(ISymbol symbol)
        {
            for (var owner = symbol.ContainingType; owner is not null; owner = owner.ContainingType)
            {
                if (owner.Name == "CollectionExtensions"
                    && owner.ContainingNamespace.Name is "Extensions" or "Licensing")
                    return true;
            }

            return false;
        }

        private bool IsEnumerableMethod(IInvocationOperation invocation, string name)
        {
            var method = invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod;
            if (method.Name != name || method.Parameters.Length != 1
                || !SymbolEqualityComparer.Default.Equals(method.ContainingType, enumerable))
                return false;

            var source = invocation.Instance ?? invocation.Arguments[0].Value;

            return IsInMemorySequence(source);
        }

        private bool IsSizeComparison(IBinaryOperation binary)
        {
            return (binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals
                or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.LessThanOrEqual
                && IsZero(binary.RightOperand) && IsCollectionSize(binary.LeftOperand))
                || (binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals
                or BinaryOperatorKind.LessThan or BinaryOperatorKind.GreaterThanOrEqual
                && IsZero(binary.LeftOperand) && IsCollectionSize(binary.RightOperand));
        }

        private bool IsSizePattern(IOperation value, IPatternOperation pattern)
        {
            return IsCollectionSize(value) && pattern switch
            {
                IConstantPatternOperation constant => IsZero(constant.Value),
                IRelationalPatternOperation
                {
                    OperatorKind: BinaryOperatorKind.GreaterThan or BinaryOperatorKind.LessThanOrEqual
                } relational => IsZero(relational.Value),
                INegatedPatternOperation negated => IsSizePattern(value, negated.Pattern),
                _ => false
            };
        }

        private bool IsCollectionSize(IOperation operation)
        {
            return UnwrapConversion(operation) switch
            {
                IPropertyReferenceOperation { Property.Name: "Count" or "Length" or "LongLength", Instance: { } source }
                    => IsInMemorySequence(source),
                IInvocationOperation invocation => IsEnumerableMethod(invocation, "Count")
                    || IsEnumerableMethod(invocation, "LongCount"),
                _ => false
            };
        }

        private bool IsInMemorySequence(IOperation operation)
        {
            var type = UnwrapConversion(operation).Type;

            return type is not null && type.SpecialType != SpecialType.System_String
                && (type is IArrayTypeSymbol || IsOrImplements(type, sequence))
                && !IsOrImplements(type, queryable);
        }

        private static bool IsOrImplements(ITypeSymbol type, INamedTypeSymbol definition)
        {
            return SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, definition)
                || type.AllInterfaces.Any(candidate =>
                    SymbolEqualityComparer.Default.Equals(candidate.OriginalDefinition, definition));
        }

        private bool IsInExpressionTree(IOperation operation)
        {
            for (var parent = operation.Parent; parent is not null; parent = parent.Parent)
            {
                if (parent is IConversionOperation { Type.OriginalDefinition: { } type }
                    && SymbolEqualityComparer.Default.Equals(type, expression))
                    return true;
            }

            return false;
        }

        private static IOperation UnwrapConversion(IOperation operation)
        {
            while (operation is IConversionOperation { OperatorMethod: null } conversion)
                operation = conversion.Operand;

            return operation;
        }

        private static bool IsZero(IOperation operation) =>
            operation.ConstantValue is { HasValue: true, Value: 0 or 0L or 0U or 0UL };
    }
}
