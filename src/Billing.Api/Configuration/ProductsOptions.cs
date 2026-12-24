using Billing.Api.Authorization;
using Billing.Application;
using Billing.Domain;
using Billing.Domain.Extensions;
using Microsoft.Extensions.Options;

namespace Billing.Api.Configuration;

public sealed class ProductsOptions
{
    public const string SectionPath = "Billing";
    public const string ProductsKey = SectionPath + ":" + nameof(Products);

    public IList<ProductRegistration> Products { get; set => field = value ?? []; } = [];

    internal ProductClient? Find(string? clientId)
    {
        var registration = Products.SingleOrDefault(product => product.ClientId == clientId);
        if (registration is null)
            return null;

        var origins = new List<WebOrigin>();
        foreach (var value in registration.ReturnOrigins)
        {
            if (WebOrigin.TryParse(value, out var origin))
                origins.Add(origin);
        }

        return new ProductClient(new ProductId(registration.Id), [.. origins]);
    }

    internal sealed class Validator(IHostEnvironment environment) : IValidateOptions<ProductsOptions>
    {
        public ValidateOptionsResult Validate(string? name, ProductsOptions options)
        {
            var failures = new List<string>();
            var clients = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < options.Products.Count; index++)
            {
                var product = options.Products[index];
                var key = $"{ProductsKey}:{index}";
                if (product.Id.IsEmpty)
                    failures.Add($"`{key}:{nameof(product.Id)}` is required.");

                if (product.ClientId.IsEmpty || BillingClaims.ReservedClients.Contains(product.ClientId))
                    failures.Add($"`{key}:{nameof(product.ClientId)}` must name a product client.");
                else if (!clients.Add(product.ClientId))
                    failures.Add($"`{key}:{nameof(product.ClientId)}` is configured twice.");

                if (product.ReturnOrigins.IsEmpty || !product.ReturnOrigins.All(IsAllowed))
                    failures.Add(
                        $"`{key}:{nameof(product.ReturnOrigins)}` must list HTTPS origins with ASCII (punycode) hosts."
                    );
            }

            return failures.IsEmpty ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }

        private bool IsAllowed(string value) =>
            WebOrigin.TryParse(value, out var origin) && (origin.IsSecure || environment.IsDevelopment());
    }
}

public sealed class ProductRegistration
{
    public string Id { get; set => field = value ?? ""; } = "";

    public string ClientId { get; set => field = value ?? ""; } = "";

    public IList<string> ReturnOrigins { get; set => field = value ?? []; } = [];
}
