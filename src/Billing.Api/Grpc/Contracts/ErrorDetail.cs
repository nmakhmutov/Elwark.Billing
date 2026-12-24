using System.Text.Json;
using Google.Protobuf;
using Grpc.Core;

namespace Elwark.Contracts.Common.V1;

public sealed partial class ErrorDetail
{
    public const string TrailerName = "elwark-error-bin";

    private const int MaximumViolations = 16;

    internal static ErrorDetail From(
        StatusCode status,
        string traceId,
        string? code = null,
        IEnumerable<FieldViolation>? violations = null
    )
    {
        var detail = new ErrorDetail
        {
            Code = JsonNamingPolicy.SnakeCaseUpper.ConvertName((code ?? status.ToString()).Replace('-', '_')),
            TraceId = traceId
        };
        if (violations is not null)
            detail.Violations.AddRange(violations.Take(MaximumViolations));

        return detail;
    }

    internal RpcException ToRpcException(Status status) =>
        new GrpcProtocolException(status, new Metadata { { TrailerName, this.ToByteArray() } });

    internal sealed class GrpcProtocolException(Status status, Metadata trailers) : RpcException(status, trailers);
}
