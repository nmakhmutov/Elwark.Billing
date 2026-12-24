using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Persistence;

public sealed class DatabaseOptions
{
    public string ConnectionString { get; set; } = "";

    public string RootCertificatePem { get; set; } = "";

    public void ReadFrom(IConfiguration configuration)
    {
        ConnectionString = configuration.GetConnectionString(PostgresConnectionSettings.ConnectionStringName) ?? "";
        RootCertificatePem = configuration[PostgresConnectionSettings.RootCertificateKey] ?? "";
    }

    public PostgresConnectionSettings CreateSettings(bool requireTransportSecurity) =>
        PostgresConnectionSettings.Create(ConnectionString, RootCertificatePem, requireTransportSecurity);

    internal sealed class Validator(bool requireTransportSecurity) : IValidateOptions<DatabaseOptions>
    {
        public ValidateOptionsResult Validate(string? name, DatabaseOptions options)
        {
            try
            {
                using var settings = options.CreateSettings(requireTransportSecurity);

                return ValidateOptionsResult.Success;
            }
            catch (PostgresSettingsException exception)
            {
                return ValidateOptionsResult.Fail(exception.Message);
            }
        }
    }
}
