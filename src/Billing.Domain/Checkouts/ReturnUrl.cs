using Billing.Domain.Extensions;

namespace Billing.Domain.Checkouts;

public readonly record struct ReturnUrl
{
    private readonly string? _value;

    public ReturnUrl(string value)
    {
        if (!WebAddress.TryParse(value, out var address))
            throw new ArgumentException("The return URL is invalid.", nameof(value));

        _value = address.Uri.AbsoluteUri;
    }

    public string Value => _value ?? "";

    public bool IsEmpty => _value.IsEmpty;

    public string Origin => IsEmpty ? "" : new Uri(Value).GetLeftPart(UriPartial.Authority);

    public static bool TryParse(string? value, out ReturnUrl url)
    {
        url = WebAddress.TryParse(value, out _) ? new ReturnUrl(value!) : default;

        return !url.IsEmpty;
    }

    public override string ToString() =>
        nameof(ReturnUrl);
}
