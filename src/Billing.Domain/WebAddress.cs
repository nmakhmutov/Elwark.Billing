using System.Diagnostics.CodeAnalysis;
using Billing.Domain.Extensions;

namespace Billing.Domain;

public sealed record WebAddress
{
    public const int MaximumLength = 2048;

    private WebAddress(Uri uri) =>
        Uri = uri;

    public Uri Uri { get; }

    public bool IsSecure => Uri.Scheme == Uri.UriSchemeHttps;

    public static bool TryParse(string? value, [NotNullWhen(true)] out WebAddress? address)
    {
        address = null;
        if (value.IsEmpty
            || value.Length > MaximumLength
            || value.Any(symbol => char.IsControl(symbol) || char.IsWhiteSpace(symbol) || symbol == '\\')
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.UserInfo.Length > 0
            || uri.Host.IsEmpty
            || !uri.Host.All(char.IsAscii)
            || uri.AbsoluteUri.Length > MaximumLength
            || !(uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
            return false;

        address = new WebAddress(uri);

        return true;
    }

    public static bool NeedsPunycode(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && !uri.Host.All(char.IsAscii);

    public override string ToString() =>
        nameof(WebAddress);
}
