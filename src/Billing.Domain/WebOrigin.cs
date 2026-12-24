using System.Diagnostics.CodeAnalysis;
using Billing.Domain.Checkouts;

namespace Billing.Domain;

public sealed record WebOrigin
{
    private readonly WebAddress _address;

    private WebOrigin(WebAddress address) =>
        _address = address;

    public bool IsSecure => _address.IsSecure;

    public static bool TryParse(string? value, [NotNullWhen(true)] out WebOrigin? origin)
    {
        origin = WebAddress.TryParse(value, out var address)
            && address.Uri.PathAndQuery == "/"
            && address.Uri.Fragment.Length == 0
                ? new WebOrigin(address)
                : null;

        return origin is not null;
    }

    public bool Contains(ReturnUrl url)
    {
        if (!WebAddress.TryParse(url.Value, out var target))
            return false;

        return target.Uri.Scheme == _address.Uri.Scheme
            && string.Equals(target.Uri.IdnHost, _address.Uri.IdnHost, StringComparison.OrdinalIgnoreCase)
            && target.Uri.Port == _address.Uri.Port;
    }
}
