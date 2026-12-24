using Grpc.Core;

namespace Elwark.Contracts;

internal static class WireExtensions
{
    extension(string field)
    {
        internal InvalidWireValueException ToInvalidArgument(string rule = InvalidWireValueException.Invalid) =>
            new(field, rule);
    }
}

internal sealed class InvalidWireValueException(string field, string rule)
    : RpcException(new Status(StatusCode.InvalidArgument, $"Invalid {field}."))
{
    public const string Invalid = "invalid";
    public const string PunycodeRequired = "punycode_required";

    public string Field { get; } = field;

    public string Rule { get; } = rule;
}
