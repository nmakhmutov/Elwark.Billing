using Billing.Application.Providers;
using Billing.Domain.PaymentProviders;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Billing.Api.Pages;

internal static class PageRegistration
{
    private const string FakeCheckoutPage = "/FakeCheckout";

    extension(IServiceCollection services)
    {
        internal void AddBillingPages()
        {
            services.AddAntiforgery(options => options.SuppressXFrameOptionsHeader = true);
            services.AddRazorPages()
                .AddApplicationPart(typeof(PageRegistration).Assembly);
            services.AddOptions<RazorPagesOptions>()
                .Configure<IEnumerable<IPaymentProvider>>((options, providers) =>
                {
                    if (providers.All(provider => provider.Id != PaymentProvider.Fake))
                        options.Conventions.AddPageRouteModelConvention(
                            FakeCheckoutPage,
                            model => model.Selectors.Clear()
                        );
                });
        }
    }
}
