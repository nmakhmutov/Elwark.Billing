namespace Billing.Domain;

[StronglyTypedId<Guid>(
    generateMongoDBBsonSerialization: false,
    generateNewtonsoftJsonConverter: false,
    generateSystemTextJsonConverter: true,
    GenerateToStringAsRecord = false,
    GuidGenerationStrategy = GuidGenerationStrategy.Version7
)]
public readonly partial struct CheckoutId
{
    public bool IsEmpty =>
        _value == Guid.Empty;

    public CheckoutId(Guid value)
    {
        if (value == Guid.Empty)
            throw new ArgumentException("The identifier must not be empty.", nameof(value));
        _value = value;
    }
}
