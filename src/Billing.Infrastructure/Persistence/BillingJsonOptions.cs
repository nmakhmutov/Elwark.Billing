using System.Text.Json;
using Billing.Infrastructure.Persistence.Entities;
using Npgsql;

namespace Billing.Infrastructure.Persistence;

internal static class BillingJsonOptions
{
    extension(NpgsqlDataSourceBuilder builder)
    {
        public void UseBillingJson()
        {
            builder.ConfigureJsonOptions(new JsonSerializerOptions { AllowOutOfOrderMetadataProperties = true });
            builder.EnableDynamicJson(jsonbClrTypes: [typeof(IBillingEventPayload)]);
        }
    }
}
