namespace Billing.Domain;

[StronglyTypedId<string>(
    generateMongoDBBsonSerialization: false,
    generateNewtonsoftJsonConverter: false,
    generateSystemTextJsonConverter: true,
    GenerateToStringAsRecord = false
)]
public readonly partial struct ProductId
{
    public ProductId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        _value = value;
    }
}
