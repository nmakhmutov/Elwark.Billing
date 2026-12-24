using Billing.Domain.Extensions;

namespace Billing.Domain.Checkouts;

public readonly record struct HostedUrl
{
    private readonly string? _value;

    public HostedUrl(string value)
    {
        if (!WebAddress.TryParse(value, out var address))
            throw new ArgumentException("The hosted URL is invalid.", nameof(value));

        _value = address.Uri.AbsoluteUri;
    }

    public string Value => _value ?? "";

    public bool IsEmpty => _value.IsEmpty;

    public override string ToString() =>
        nameof(HostedUrl);
}
