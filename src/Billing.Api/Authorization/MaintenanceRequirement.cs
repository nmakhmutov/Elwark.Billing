using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Authorization;

internal sealed record MaintenanceRequirement : IAuthorizationRequirement;
