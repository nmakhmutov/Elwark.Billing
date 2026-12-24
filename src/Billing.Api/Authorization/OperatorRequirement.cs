using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Authorization;

internal sealed record OperatorRequirement(string Scope) : IAuthorizationRequirement;
