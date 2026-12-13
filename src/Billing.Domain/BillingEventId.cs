namespace Billing.Domain;

[StronglyTypedId<Guid>(
    generateMongoDBBsonSerialization: false,
    generateNewtonsoftJsonConverter: false,
    generateSystemTextJsonConverter: true,
    GenerateToStringAsRecord = false
)]
public readonly partial struct BillingEventId
{
    public BillingEventId(Guid value)
    {
        if (value == Guid.Empty)
            throw new ArgumentException("The identifier must not be empty.", nameof(value));
        _value = value;
    }
}
