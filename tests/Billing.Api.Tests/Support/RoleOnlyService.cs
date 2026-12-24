using Billing.Api.Authorization;
using Elwark.Contracts.Billing.Admin.V1;
using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Tests.Support;

[Authorize(Roles = BillingPolicies.AdminRole)]
internal sealed class RoleOnlyService : OperationsService.OperationsServiceBase;
