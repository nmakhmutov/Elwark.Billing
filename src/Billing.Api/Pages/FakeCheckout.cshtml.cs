using System.Security.Cryptography;
using Billing.Api.Configuration;
using Billing.Api.Hosting;
using Billing.Application.Checkouts.GetFakeCheckout;
using Billing.Domain;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Billing.Api.Pages;

[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.Checkout)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FakeCheckoutModel(ISender sender, IOptions<IdentityOptions> identity) : PageModel
{
    private const int NonceBytes = 16;

    public FakeCheckoutView Checkout { get; private set; } = null!;

    public Guid CheckoutId { get; private set; }

    public string Nonce { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(NonceBytes));

    public string TermsUrl => identity.Value.Page("legal/terms");

    public string PrivacyUrl => identity.Value.Page("legal/privacy");

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty)
            return NotFound();

        var query = new GetFakeCheckoutQuery(new CheckoutId(id));
        var result = await sender.Send(query, cancellationToken);

        return result.Match<IActionResult>(view => Show(id, view), _ => NotFound());
    }

    private PageResult Show(Guid id, FakeCheckoutView view)
    {
        CheckoutId = id;
        Checkout = view;
        var headers = Response.Headers;
        headers.ContentSecurityPolicy = $"default-src 'none'; style-src 'nonce-{Nonce}'; form-action 'self'; "
            + "frame-ancestors 'none'; base-uri 'none'";
        headers.XFrameOptions = "DENY";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";

        return Page();
    }
}
