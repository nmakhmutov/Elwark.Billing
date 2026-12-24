using Billing.Api.Authorization;
using Elwark.Contracts.Billing.V1;
using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Tests.Support;

[Authorize(Policy = BillingPolicies.ReadReceipts)]
internal sealed class CompliantService : ReceiptsService.ReceiptsServiceBase;
