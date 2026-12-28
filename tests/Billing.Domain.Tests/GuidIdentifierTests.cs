using System.Reflection;

namespace Billing.Domain.Tests;

public sealed class GuidIdentifierTests
{
    private const string StrategyName = "Version7";
    private const string AttributeName = "StronglyTypedIdAttribute";

    private static readonly Type[] Identifiers = typeof(AggregateRoot).Assembly.GetTypes()
        .Where(type => FindAttribute(type) is not null)
        .OrderBy(type => type.Name, StringComparer.Ordinal)
        .ToArray();

    [Fact]
    public void Attributes_GuidIdentifiers_SetStringFormatAndVersion7Explicitly()
    {
        var identifiers = Identifiers;

        Assert.Equal(
            [typeof(CheckoutId), typeof(EventId), typeof(LeaseId), typeof(OrderId), typeof(PriceId)],
            identifiers
        );
        Assert.All(identifiers, type =>
        {
            var arguments = FindAttribute(type)!.NamedArguments.ToDictionary(
                argument => argument.MemberName,
                argument => argument.TypedValue
            );
            var strategy = arguments["GuidGenerationStrategy"];
            Assert.Equal(false, arguments["GenerateToStringAsRecord"].Value);
            Assert.Equal(StrategyName, Enum.GetName(strategy.ArgumentType, strategy.Value!));
        });
    }

    [Fact]
    public void Constructor_EmptyGuid_Throws()
    {
        var identifiers = Identifiers;

        Assert.All(identifiers, type =>
        {
            var error = Assert.Throws<TargetInvocationException>(() => Activator.CreateInstance(type, Guid.Empty));
            Assert.IsType<ArgumentException>(error.InnerException);
        });
    }

    private static CustomAttributeData? FindAttribute(Type type) =>
        type.CustomAttributes.SingleOrDefault(attribute =>
            attribute.AttributeType.Name.StartsWith(AttributeName, StringComparison.Ordinal)
            && attribute.AttributeType.GenericTypeArguments is [var value]
            && value == typeof(Guid));
}
