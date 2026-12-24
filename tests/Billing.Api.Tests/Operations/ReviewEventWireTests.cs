using Billing.Application.Payments;
using Elwark.Contracts.Billing.Admin.V1;

namespace Billing.Api.Tests.Operations;

public sealed class ReviewEventWireTests
{
    [Theory]
    [InlineData((int)ProviderEventKind.Paid, PaymentEventKind.Paid)]
    [InlineData((int)ProviderEventKind.Declined, PaymentEventKind.Declined)]
    [InlineData((int)ProviderEventKind.Refunded, PaymentEventKind.Refunded)]
    [InlineData((int)ProviderEventKind.ChargedBack, PaymentEventKind.ChargedBack)]
    public void ToWire_StoredKind_ReturnsItsWireKind(int stored, PaymentEventKind expected)
    {
        var kind = (ProviderEventKind)stored;

        var wire = ReviewEvent.ToWire(kind);

        Assert.Equal(expected, wire);
    }

    [Theory]
    [InlineData(ReviewReason.UnknownCheckout, PaymentReviewReason.UnknownCheckout)]
    [InlineData(ReviewReason.StaleAttempt, PaymentReviewReason.StaleAttempt)]
    [InlineData(ReviewReason.SecondPayment, PaymentReviewReason.SecondPayment)]
    [InlineData(ReviewReason.QuoteMismatch, PaymentReviewReason.QuoteMismatch)]
    [InlineData(ReviewReason.ProviderOrderConflict, PaymentReviewReason.ProviderOrderConflict)]
    [InlineData(ReviewReason.PaymentNotReceived, PaymentReviewReason.PaymentNotReceived)]
    [InlineData(ReviewReason.RetriesExhausted, PaymentReviewReason.RetriesExhausted)]
    [InlineData(ReviewReason.Unreadable, PaymentReviewReason.Unreadable)]
    public void ToWire_StoredReason_ReturnsItsWireReason(ReviewReason reason, PaymentReviewReason expected)
    {
        var wire = ReviewEvent.ToWire(reason);

        Assert.Equal(expected, wire);
    }

    [Theory]
    [InlineData(PaymentReviewReason.UnknownCheckout, ReviewReason.UnknownCheckout)]
    [InlineData(PaymentReviewReason.StaleAttempt, ReviewReason.StaleAttempt)]
    [InlineData(PaymentReviewReason.SecondPayment, ReviewReason.SecondPayment)]
    [InlineData(PaymentReviewReason.QuoteMismatch, ReviewReason.QuoteMismatch)]
    [InlineData(PaymentReviewReason.ProviderOrderConflict, ReviewReason.ProviderOrderConflict)]
    [InlineData(PaymentReviewReason.PaymentNotReceived, ReviewReason.PaymentNotReceived)]
    [InlineData(PaymentReviewReason.RetriesExhausted, ReviewReason.RetriesExhausted)]
    [InlineData(PaymentReviewReason.Unreadable, ReviewReason.Unreadable)]
    public void ToDomain_WireReason_ReturnsItsStoredReason(PaymentReviewReason reason, ReviewReason expected)
    {
        var domain = ListReviewEventsRequest.ToDomain(reason);

        Assert.Equal(expected, domain);
    }

    [Fact]
    public void ToWire_EveryStoredKind_ReturnsItsOwnSpecifiedKind()
    {
        var kinds = Enum.GetValues<ProviderEventKind>();

        var wire = kinds.Select(kind => ReviewEvent.ToWire(kind)).ToArray();

        Assert.DoesNotContain(PaymentEventKind.Unspecified, wire);
        Assert.Distinct(wire);
    }

    [Fact]
    public void ToWire_EveryStoredReason_ReturnsItsOwnSpecifiedReason()
    {
        var reasons = Enum.GetValues<ReviewReason>();

        var wire = reasons.Select(reason => ReviewEvent.ToWire(reason)).ToArray();

        Assert.DoesNotContain(PaymentReviewReason.Unspecified, wire);
        Assert.Distinct(wire);
    }

    [Fact]
    public void ToDomain_EverySpecifiedWireReason_ReturnsItsOwnStoredReason()
    {
        var reasons = Enum.GetValues<PaymentReviewReason>()
            .Except([PaymentReviewReason.Unspecified]);

        var stored = reasons.Select(reason => ListReviewEventsRequest.ToDomain(reason)).ToArray();

        Assert.DoesNotContain(null, stored);
        Assert.Distinct(stored);
    }
}
