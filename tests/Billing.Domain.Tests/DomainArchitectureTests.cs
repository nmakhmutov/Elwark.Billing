using System.Reflection;
using Billing.Domain.Extensions;
using Xunit;

namespace Billing.Domain.Tests;

public sealed class DomainArchitectureTests
{
    [Fact]
    public void Domain_References_NoOuterLayersOrFrameworks()
    {
        var references = typeof(AggregateRoot).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => name is "System.Linq.Expressions" or "System.Linq.Queryable"
                || name != "System" && !name.StartsWith("System.", StringComparison.Ordinal)
                && name != "netstandard" && name != "mscorlib"
                && name != "Meziantou.Framework.StronglyTypedId.Annotations");

        Assert.Empty(references);
    }

    [Fact]
    public void Aggregates_State_HasPrivateConstructionAndSetters()
    {
        var roots = typeof(AggregateRoot).Assembly.GetTypes()
            .Where(type => type.BaseType == typeof(AggregateRoot))
            .ToArray();
        Assert.NotEmpty(roots);
        foreach (var root in roots)
        {
            Assert.True(root.IsSealed);
            Assert.Contains(root.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly),
                method => method.ReturnType != typeof(void));
            Assert.All(root.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic),
                constructor => Assert.True(constructor.IsPrivate));
            Assert.All(root.GetProperties(BindingFlags.Instance | BindingFlags.Public), property =>
            {
                var setter = property.GetSetMethod(true);
                Assert.True(setter is null || setter.IsPrivate);
            });
        }

        var version = typeof(AggregateRoot).GetProperty(nameof(AggregateRoot.Version))!;
        Assert.Equal(typeof(uint), version.PropertyType);
        Assert.True(version.GetSetMethod(true)!.IsPrivate);
    }

    [Fact]
    public void OperationResults_Cases_AreNestedSealedRecordsWithFactoriesForData()
    {
        var types = typeof(AggregateRoot).Assembly.GetTypes();
        var results = types
            .Where(type =>
            {
                var name = type.Name.Split('`')[0];

                return name.EndsWith("Result", StringComparison.Ordinal)
                    || name.EndsWith("Outcome", StringComparison.Ordinal)
                    || name == "FactorChallenge";
            })
            .Where(type => types.Any(candidate => IsDirectCase(type, candidate))
                || type.CustomAttributes.Any(attribute =>
                    attribute.AttributeType.FullName == "System.Runtime.CompilerServices.UnionAttribute"))
            .ToArray();
        Assert.NotEmpty(results);
        foreach (var result in results)
        {
            Assert.Contains(result.CustomAttributes, attribute =>
                attribute.AttributeType.Name == "IsClosedTypeAttribute");
            Assert.NotNull(result.GetMethod("<Clone>$"));
            var cases = types.Where(type => IsDirectCase(result, type)).ToArray();
            Assert.NotEmpty(cases);
            Assert.All(cases, type =>
            {
                Assert.True(type.IsSealed);
                Assert.True(type.IsNestedPublic);
                Assert.Equal(result, type.DeclaringType);
                Assert.NotNull(type.GetMethod("<Clone>$"));
                var constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
                var constructor = Assert.Single(constructors);
                var methods = type.GetMethods(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly
                );
                var factories = methods.Where(method => result.IsAssignableFrom(method.ReturnType)).ToArray();
                if (constructor.GetParameters().IsEmpty)
                {
                    Assert.Empty(factories);
                }
                else
                {
                    Assert.Contains(factories, factory => factory.IsPublic && factory.ReturnType == type);
                }
            });
            var parentMethods = result.GetMethods(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly
            );
            Assert.DoesNotContain(parentMethods, method => result.IsAssignableFrom(method.ReturnType));
        }
    }

    private static bool IsDirectCase(Type parent, Type candidate)
    {
        var baseType = candidate.BaseType;
        if (baseType is null) return false;
        var actual = baseType.IsGenericType ? baseType.GetGenericTypeDefinition() : baseType;
        var expected = parent.IsGenericType ? parent.GetGenericTypeDefinition() : parent;

        return actual == expected;
    }

    [Fact]
    public void DomainExceptions_Declared_AreSealedWithPrivateConstructors()
    {
        var exceptions = typeof(DomainException).Assembly.GetTypes()
            .Where(type => type != typeof(DomainException) && typeof(DomainException).IsAssignableFrom(type))
            .ToArray();

        var baseConstructors = typeof(DomainException)
            .GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        Assert.All(baseConstructors, constructor => Assert.True(constructor.IsFamilyAndAssembly));
        Assert.NotEmpty(exceptions);
        Assert.All(exceptions, type =>
        {
            Assert.True(type.IsSealed);
            Assert.All(type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic),
                constructor => Assert.True(constructor.IsPrivate));
            Assert.Contains(type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly),
                method => method.ReturnType == type);
            Assert.Contains(typeof(AggregateRoot).Assembly.GetTypes(), root =>
                root.BaseType == typeof(AggregateRoot) && type.Name == root.Name + "Exception");
        });
    }
}
