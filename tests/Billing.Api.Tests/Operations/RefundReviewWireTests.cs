using Billing.Application.Payments.RefundChecks;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using Elwark.Contracts.Billing.Admin.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Check = Billing.Domain.Orders.RefundCheckStatus;
using Review = Billing.Domain.Orders.RefundReviewReason;
using WireCheck = Elwark.Contracts.Billing.Admin.V1.RefundCheckStatus;
using WireReason = Elwark.Contracts.Billing.Admin.V1.RefundReviewReason;

namespace Billing.Api.Tests.Operations;

public sealed class RefundReviewWireTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(Review.PaymentMismatch, WireReason.PaymentMismatch)]
    [InlineData(Review.AmountMismatch, WireReason.AmountMismatch)]
    [InlineData(Review.ConflictingReversal, WireReason.ConflictingReversal)]
    [InlineData(Review.EventConflict, WireReason.EventConflict)]
    [InlineData(Review.AmbiguousAttempt, WireReason.AmbiguousAttempt)]
    public void From_Review_MapsClassificationOnly(Review reason, WireReason expected)
    {
        var item = Pending() with { Status = Check.Review, Reason = reason };

        var response = RefundReview.From(item);

        Assert.Equal(expected, response.ReviewReason);
        Assert.Equal(WireCheck.Review, response.CheckStatus);
    }

    [Fact]
    public void From_AcceptedAttempt_PreservesVersionAndOptionalFields()
    {
        var item = Pending();

        var response = RefundReview.From(item);

        Assert.Equal(RefundAttemptStatus.Accepted, response.AttemptStatus);
        Assert.Equal(WireCheck.AwaitingEvent, response.CheckStatus);
        Assert.False(response.HasReviewReason);
        Assert.Equal(item.LastCheckAt, response.LastCheckAt.ToDateTimeOffset());
        Assert.Null(response.NextCheckAt);
        var reference = RefundAttemptRef.ToDomain(response.Attempt);
        Assert.Equal(item.OrderId, reference.OrderId);
        Assert.Equal(item.Sequence, reference.Sequence);
        Assert.Equal(item.UpdatedAt, reference.UpdatedAt);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(1, -1000)]
    public void ToDomain_InvalidAttemptOrPrecision_RejectsInput(int sequence, int nanos)
    {
        var attempt = RefundReview.From(Pending()).Attempt;
        attempt.Sequence = sequence;
        attempt.UpdatedAt = new Timestamp { Nanos = nanos };

        var error = Assert.ThrowsAny<RpcException>(() => RefundAttemptRef.ToDomain(attempt));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    private static RefundReviewItem Pending() =>
        new(
            OrderId.New(),
            PaymentProvider.Fake,
            new ProviderOrderId("payment"),
            new Money(300, new Currency("EUR")),
            Now,
            Check.AwaitingEvent,
            null,
            null,
            Now.AddMinutes(1),
            2,
            ManualRefundOutcome.Accepted,
            Now.AddMinutes(1).AddTicks(TimeSpan.TicksPerMicrosecond)
        );
}
