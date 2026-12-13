namespace Billing.Domain;

[StronglyTypedId<long>(
    generateMongoDBBsonSerialization: false,
    generateNewtonsoftJsonConverter: false,
    generateSystemTextJsonConverter: true,
    GenerateToStringAsRecord = false
)]
public readonly partial struct AccountId
{
    public AccountId(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
        _value = value;
    }
}
