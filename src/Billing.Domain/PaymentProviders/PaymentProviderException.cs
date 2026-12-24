namespace Billing.Domain.PaymentProviders;

public sealed class PaymentProviderException : DomainException
{
    private PaymentProviderException(string code, string message)
        : base(code, message)
    {
    }

    public static PaymentProviderException IdRequired() =>
        new(nameof(IdRequired), "A payment provider requires an identifier.");

    public static PaymentProviderException CurrenciesRequired() =>
        new(nameof(CurrenciesRequired), "A payment provider requires at least one currency.");
}
