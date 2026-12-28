using Billing.Application.AccountEvents;
using Billing.Application.Catalog;
using Billing.Application.Checkouts;
using Billing.Application.Delivery;
using Billing.Application.Maintenance.ClearExpiredCheckoutUrls;
using Billing.Application.Orders;
using Billing.Application.Payments;
using Billing.Application.Payments.RefundChecks;
using Billing.Application.Providers;
using Billing.Application.Receipts;
using Billing.Infrastructure.Readers;
using Billing.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Infrastructure.Persistence;

internal static class DataAccessRegistration
{
    extension(IServiceCollection services)
    {
        public void AddBillingDataAccess()
        {
            services.AddScoped<IAccountSettlementRepository, AccountSettlementRepository>();
            services.AddScoped<IAccountDeletionRepository, AccountDeletionRepository>();
            services.AddScoped<IOfferRepository, OfferRepository>();
            services.AddScoped<IPaymentProviderRepository, PaymentProviderRepository>();
            services.AddScoped<ICheckoutRepository, CheckoutRepository>();
            services.AddScoped<IOfferReader, OfferReader>();
            services.AddScoped<ICheckoutReader, CheckoutReader>();
            services.AddScoped<IExpiredCheckoutUrlRepository, ExpiredCheckoutUrlRepository>();
            services.AddScoped<IRefundCheckRepository, RefundCheckRepository>();
            services.AddScoped<IRefundReviewReader, RefundReviewReader>();
            services.AddScoped<IOrderRepository, OrderRepository>();
            services.AddScoped<IOrderReader, OrderReader>();
            services.AddScoped<IReceiptReader, ReceiptReader>();
            services.AddScoped<IProviderEventRepository, ProviderEventRepository>();
            services.AddScoped<IOutboxRepository, OutboxRepository>();
            services.AddScoped<IOutboxReader, OutboxReader>();
            services.AddScoped<ICatalogAdministrationReader, CatalogAdministrationReader>();
            services.AddScoped<IProviderReader, ProviderReader>();
            services.AddScoped<IOrderLedgerReader, OrderLedgerReader>();
            services.AddScoped<IReviewEventReader, ReviewEventReader>();
        }
    }
}
