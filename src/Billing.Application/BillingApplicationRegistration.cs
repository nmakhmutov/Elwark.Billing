using Billing.Application.Behaviors;
using Billing.Application.Delivery;
using Billing.Application.Payments;
using FluentValidation;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Billing.Application;

public static class BillingApplicationRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddBillingApplication()
        {
            services.TryAddSingleton(TimeProvider.System);
            services.TryAddSingleton<MediatorDiagnostics>();
            services.AddSingleton<BacklogWarnings>();
            services.AddScoped<ProviderEventProcessor>();
            services.AddValidatorsFromAssembly(typeof(BillingApplicationRegistration).Assembly);
            services.AddMediator(options =>
            {
                options.ServiceLifetime = ServiceLifetime.Scoped;
                options.PipelineBehaviors = [typeof(RequestLoggingBehavior<,>), typeof(ValidationBehavior<,>)];
            });

            return services;
        }
    }
}
