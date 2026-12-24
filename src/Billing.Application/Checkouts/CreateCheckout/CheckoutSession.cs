using Billing.Domain;
using Billing.Domain.Checkouts;

namespace Billing.Application.Checkouts.CreateCheckout;

public sealed record CheckoutSession(CheckoutId Id, HostedUrl Url, DateTimeOffset ExpiresAt);
