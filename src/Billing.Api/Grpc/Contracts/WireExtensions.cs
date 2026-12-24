using Google.Protobuf.WellKnownTypes;
using Grpc.Core;

namespace Elwark.Contracts;

internal static class WireExtensions
{
    extension(int priority)
    {
        internal int ToPriority() =>
            priority >= 0 ? priority : throw "priority".ToInvalidArgument();
    }

    extension(Timestamp? timestamp)
    {
        internal DateTimeOffset? ToUpdatedAt()
        {
            if (timestamp is null)
                return null;

            try
            {
                return timestamp.ToDateTimeOffset();
            }
            catch (InvalidOperationException)
            {
                throw "updated_at".ToInvalidArgument();
            }
        }
    }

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
