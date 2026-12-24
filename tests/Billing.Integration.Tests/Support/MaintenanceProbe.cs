using Billing.Api.Authorization;
using Elwark.Contracts.Billing.V1;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;

namespace Billing.Integration.Tests.Support;

[Authorize(Policy = BillingPolicies.Maintenance)]
internal sealed class MaintenanceProbe : CheckoutService.CheckoutServiceBase
{
    public override Task<ListOffersResponse> ListOffers(ListOffersRequest request, ServerCallContext context) =>
        Task.FromResult(new ListOffersResponse());
}
