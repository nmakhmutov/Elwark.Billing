using System.Reflection;
using Billing.Domain.Extensions;
using Xunit;

namespace Billing.Application.Tests;

public sealed class ResultArchitectureTests
{
    private static bool IsResult(Type type)
    {
        var name = type.Name.Split('`')[0];

        return name.EndsWith("Result", StringComparison.Ordinal)
            || name.EndsWith("Outcome", StringComparison.Ordinal)
            || name is "Failure" or "TransactionStep";
    }

    private static bool IsUnion(Type type) =>
        type.CustomAttributes.Any(attribute =>
            attribute.AttributeType.FullName == "System.Runtime.CompilerServices.UnionAttribute");

    [Fact]
    public void ClosedResultCases_DataAndDataless_UseFactoriesOnlyForData()
    {
        var types = typeof(TransactionOutcome<>).Assembly.GetTypes();
        Assert.Equal(typeof(Result<>), Assert.Single(types, IsUnion));
        var constructors = typeof(Result<int>).GetConstructors();
        var caseTypes = constructors.Select(constructor => Assert.Single(constructor.GetParameters()).ParameterType);
        Assert.Equal([typeof(Failure), typeof(Success<int>)], caseTypes.OrderBy(type => type.Name));
        var responses = types
            .SelectMany(type => type.GetInterfaces())
            .Where(MessageArchitectureTests.IsMessage)
            .Select(contract => contract.GenericTypeArguments[0])
            .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Result<>))
            .Select(type => type.GenericTypeArguments[0])
            .Select(type => type.IsGenericType ? type.GetGenericTypeDefinition() : type)
            .ToHashSet();
        var parents = types
            .Where(type => type != typeof(Result<>))
            .Where(type => IsResult(type) || responses.Contains(type)
                || type.BaseType is { } parent && (IsResult(parent) || responses.Contains(parent)) && IsClosed(type))
            .Where(type => IsClosed(type) || IsUnion(type)
                || types.Any(candidate => candidate != type && ReturnsParent(type, candidate)))
            .ToArray();
        Assert.NotEmpty(parents);

        Assert.All(parents, parent =>
        {
            Assert.False(IsUnion(parent));
            Assert.True(IsClosed(parent));
            Assert.NotNull(parent.GetMethod("<Clone>$"));
            var methods = parent.GetMethods(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly
            );
            Assert.DoesNotContain(methods, method => ReturnsParent(parent, method.ReturnType));
            var cases = types.Where(type => type.BaseType is { } direct && SameDefinition(direct, parent));
            Assert.NotEmpty(cases);
            Assert.All(cases, type =>
            {
                Assert.True(type.IsNested, type.FullName);
                Assert.True(type.IsSealed || IsClosed(type), type.FullName);
                if (IsClosed(type)) return;

                var constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
                var hasData = constructors.Any(constructor => constructor.GetParameters().IsNotEmpty);
                var factories = type.GetMethods(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly
                ).Where(method => ReturnsParent(parent, method.ReturnType)).ToArray();
                Assert.All(factories, factory => Assert.True(SameDefinition(factory.ReturnType, type)));
                if (hasData)
                {
                    var publicFactories = factories.Where(factory => factory.IsPublic).ToArray();
                    Assert.NotEmpty(publicFactories);
                    if (publicFactories.Length == 1 && type != typeof(Failure.Invalid))
                        Assert.NotEmpty(publicFactories[0].GetParameters());
                }
                else
                    Assert.Empty(factories);
            });
        });
    }

    private static bool IsClosed(Type type) =>
        type.CustomAttributes.Any(attribute => attribute.AttributeType.Name == "IsClosedTypeAttribute");

    private static bool SameDefinition(Type left, Type right) =>
        (left.IsGenericType ? left.GetGenericTypeDefinition() : left)
        == (right.IsGenericType ? right.GetGenericTypeDefinition() : right);

    private static bool ReturnsParent(Type parent, Type returnType)
    {
        var expected = parent.IsGenericType ? parent.GetGenericTypeDefinition() : parent;
        for (var type = returnType; type is not null; type = type.BaseType)
        {
            var candidate = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
            if (candidate == expected)
                return true;
        }

        return false;
    }
}
