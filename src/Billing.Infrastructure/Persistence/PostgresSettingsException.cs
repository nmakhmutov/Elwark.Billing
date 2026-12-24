namespace Billing.Infrastructure.Persistence;

public sealed class PostgresSettingsException(string message) : Exception(message);
