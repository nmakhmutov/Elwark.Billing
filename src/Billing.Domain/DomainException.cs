namespace Billing.Domain;

public closed class DomainException : Exception
{
    protected private DomainException(string code, string message)
        : base(message) =>
        Code = code;

    public string Code { get; }
}
