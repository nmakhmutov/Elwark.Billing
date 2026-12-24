using System.Security.Cryptography;
using Billing.Api.Configuration;
using Billing.Api.Errors;
using Billing.Api.Hosting;
using Billing.Application.Checkouts.ActOnFakeCheckout;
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

    public async Task<IActionResult> OnGetAsync(Guid id, string? operation, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty || operation is not null)
            return NotFound();

        var query = new GetFakeCheckoutQuery(new CheckoutId(id));
        var result = await sender.Send(query, cancellationToken);

        return result.Match<IActionResult>(view => Show(id, view), _ => NotFound());
    }

    public async Task<IActionResult> OnPostAsync(Guid id, string? operation, CancellationToken cancellationToken)
    {
        FakeCheckoutOperation? requested = operation switch
        {
            "pay" => FakeCheckoutOperation.Pay,
            "decline" => FakeCheckoutOperation.Decline,
            "refund" => FakeCheckoutOperation.Refund,
            _ => null
        };
        if (id == Guid.Empty || requested is null)
            return NotFound();

        var command = new ActOnFakeCheckoutCommand(new CheckoutId(id), requested.Value);
        var result = await sender.Send(command, cancellationToken);

        return result.Match<IActionResult>(
            url => Redirect(url.Value),
            failure => StatusCode(failure.Kind.ToHttpStatus())
        );
    }

    private PageResult Show(Guid id, FakeCheckoutView view)
    {
        CheckoutId = id;
        Checkout = view;
        var headers = Response.Headers;
        headers.ContentSecurityPolicy = $"default-src 'none'; style-src 'nonce-{Nonce}'; "
            + $"form-action 'self' {view.ReturnOrigin}; frame-ancestors 'none'; base-uri 'none'";
        headers.XFrameOptions = "DENY";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";

        return Page();
    }
}
