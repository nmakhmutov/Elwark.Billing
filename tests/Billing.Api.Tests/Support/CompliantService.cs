using Billing.Api.Authorization;
using Elwark.Contracts.Billing.Admin.V1;
using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Tests.Support;

[Authorize(Policy = BillingPolicies.ReadReceipts)]
internal sealed class CompliantService : OperationsService.OperationsServiceBase;
