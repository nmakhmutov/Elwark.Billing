using System.Net;
using System.Net.Sockets;

namespace Billing.Api.Hosting;

internal static class ClientAddress
{
    extension(HttpContext context)
    {
        internal IPAddress GetClientNetwork()
        {
            const int addressBytes = 16;
            const int networkBytes = 8;
            var address = context.Connection.RemoteIpAddress ?? IPAddress.IPv6None;
            if (address.IsIPv4MappedToIPv6)
                return address.MapToIPv4();

            if (address.AddressFamily == AddressFamily.InterNetwork)
                return address;

            Span<byte> bytes = stackalloc byte[addressBytes];
            address.TryWriteBytes(bytes, out _);
            bytes[networkBytes..].Clear();

            return new IPAddress(bytes);
        }
    }
}
