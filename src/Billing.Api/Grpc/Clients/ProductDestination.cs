using Elwark.Contracts.Billing.Events.V1;

namespace Billing.Api.Grpc.Clients;

internal sealed record ProductDestination(
    BillingEventsService.BillingEventsServiceClient Client,
    string Scope
);
