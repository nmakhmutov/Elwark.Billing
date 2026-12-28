using FluentValidation.Results;

namespace Billing.Application;

public closed record Failure(FailureKind Kind, string Code)
{
    public sealed record Validation(string Code, IReadOnlyList<ValidationError> Errors)
        : Failure(new FailureKind.Invalid(), Code)
    {
        public static Validation Create(IReadOnlyList<ValidationFailure> errors)
        {
            var details = errors
                .Select(error => new ValidationError(error.PropertyName, error.ErrorCode))
                .ToArray();

            return new Validation(errors.ToFailure().Code, Array.AsReadOnly(details));
        }
    }

    public sealed record Invalid(string Code) : Failure(new FailureKind.Invalid(), Code)
    {
        public static Invalid ValidationFailed() =>
            new("validation-failed");

        public static Invalid ReturnUrlNotAllowed() =>
            new("return-url-not-allowed");
    }

    public sealed record ConcurrentUpdate() : Failure(new FailureKind.Conflicting(), "concurrent-update");

    public sealed record OfferExists() : Failure(new FailureKind.Duplicate(), "offer-exists");

    public sealed record PriceExists() : Failure(new FailureKind.Duplicate(), "price-exists");

    public sealed record PriceNotFound() : Failure(new FailureKind.Missing(), "price-not-found");

    public sealed record ProductImmutable() : Failure(new FailureKind.Precondition(), "product-immutable");

    public sealed record SkuImmutable() : Failure(new FailureKind.Precondition(), "sku-immutable");

    public sealed record ActivePriceExists() : Failure(new FailureKind.Precondition(), "active-price-exists");

    public sealed record OfferHasPrices() : Failure(new FailureKind.Precondition(), "offer-has-prices");

    public sealed record UnknownProvider() : Failure(new FailureKind.Precondition(), "unknown-provider");

    public sealed record ProviderAdapterMissing()
        : Failure(new FailureKind.Precondition(), "provider-adapter-missing");

    public sealed record ForeignProduct() : Failure(new FailureKind.Forbidden(), "foreign-product");

    public sealed record SkuNotFound() : Failure(new FailureKind.Missing(), "sku-not-found");

    public sealed record AccountDeleted() : Failure(new FailureKind.Precondition(), "account-deleted");

    public sealed record CheckoutNotFound() : Failure(new FailureKind.Missing(), "checkout-not-found");

    public sealed record ReceiptNotFound() : Failure(new FailureKind.Missing(), "receipt-not-found");

    public sealed record OfferInactive() : Failure(new FailureKind.Precondition(), "offer-inactive");

    public sealed record PriceUnavailable() : Failure(new FailureKind.Precondition(), "price-unavailable");

    public sealed record CheckoutCompleted() : Failure(new FailureKind.Precondition(), "checkout-completed");

    public sealed record CheckoutDeclined() : Failure(new FailureKind.Precondition(), "checkout-declined");

    public sealed record CheckoutActionRefused()
        : Failure(new FailureKind.Precondition(), "checkout-action-refused");

    public sealed record OrderNotFound() : Failure(new FailureKind.Missing(), "order-not-found");

    public sealed record OrderNotPaid() : Failure(new FailureKind.Precondition(), "order-not-paid");

    public sealed record OrderReversed() : Failure(new FailureKind.Precondition(), "order-reversed");

    public sealed record EventNotFound() : Failure(new FailureKind.Missing(), "event-not-found");

    public sealed record EventNotInReview() : Failure(new FailureKind.Precondition(), "event-not-in-review");

    public sealed record EventConflictsWithRejection()
        : Failure(new FailureKind.Precondition(), "event-conflicts-with-rejection");

    public sealed record EventUnreadable() : Failure(new FailureKind.Precondition(), "event-unreadable");

    public sealed record RefundRejected() : Failure(new FailureKind.Precondition(), "refund-rejected");

    public sealed record RefundPending() : Failure(new FailureKind.Precondition(), "refund-pending");

    public sealed record RefundOperatorDenied() : Failure(new FailureKind.Forbidden(), "refund-operator-denied");

    public sealed record WriteOperatorDenied() : Failure(new FailureKind.Forbidden(), "write-operator-denied");

    public sealed record CheckoutExpired() : Failure(new FailureKind.Precondition(), "checkout-expired");

    public sealed record IdempotencyKeyReused()
        : Failure(new FailureKind.Duplicate(), "idempotency-key-reused");

    public sealed record ProviderUnavailable() : Failure(new FailureKind.Unavailable(), "provider-unavailable");
}
