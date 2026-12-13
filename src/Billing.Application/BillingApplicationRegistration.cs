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
