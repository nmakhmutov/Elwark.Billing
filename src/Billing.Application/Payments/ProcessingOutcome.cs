namespace Billing.Application.Payments;

internal closed record ProcessingOutcome
{
    public sealed record Settled : ProcessingOutcome;

    public sealed record Deferred : ProcessingOutcome;

    public sealed record Released : ProcessingOutcome;
}
