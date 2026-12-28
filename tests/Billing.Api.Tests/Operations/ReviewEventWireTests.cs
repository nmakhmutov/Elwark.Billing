using Billing.Application.Payments;
using Elwark.Contracts.Billing.Admin.V1;

namespace Billing.Api.Tests.Operations;

public sealed class ReviewEventWireTests
{
    private static readonly (ReviewReason Domain, PaymentReviewReason Wire)[] Reasons =
    [
        (ReviewReason.UnknownCheckout, PaymentReviewReason.UnknownCheckout),
        (ReviewReason.StaleAttempt, PaymentReviewReason.StaleAttempt),
        (ReviewReason.SecondPayment, PaymentReviewReason.SecondPayment),
        (ReviewReason.QuoteMismatch, PaymentReviewReason.QuoteMismatch),
        (ReviewReason.ProviderOrderConflict, PaymentReviewReason.ProviderOrderConflict),
        (ReviewReason.PaymentNotReceived, PaymentReviewReason.PaymentNotReceived),
        (ReviewReason.RetriesExhausted, PaymentReviewReason.RetriesExhausted),
        (ReviewReason.Unreadable, PaymentReviewReason.Unreadable)
    ];

    [Fact]
    public void ToWire_StoredKind_ReturnsItsWireKind()
    {
        (ProviderEventKind stored, PaymentEventKind expected)[] cases =
        [
            (ProviderEventKind.Paid, PaymentEventKind.Paid),
            (ProviderEventKind.Declined, PaymentEventKind.Declined),
            (ProviderEventKind.Refunded, PaymentEventKind.Refunded),
            (ProviderEventKind.ChargedBack, PaymentEventKind.ChargedBack)
        ];

        Assert.All(cases, item => Assert.Equal(item.expected, ReviewEvent.ToWire(item.stored)));
    }

    [Fact]
    public void ToWire_StoredReason_ReturnsItsWireReason()
    {
        Assert.All(Reasons, item => Assert.Equal(item.Wire, ReviewEvent.ToWire(item.Domain)));
    }

    [Fact]
    public void ToDomain_WireReason_ReturnsItsStoredReason()
    {
        Assert.All(Reasons, item => Assert.Equal(item.Domain, ListReviewEventsRequest.ToDomain(item.Wire)));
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
