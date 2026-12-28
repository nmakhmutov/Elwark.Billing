using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Billing.Domain.Extensions;
using Npgsql;

namespace Billing.Infrastructure.Persistence;

public sealed class PostgresConnectionSettings : IDisposable
{
    public const string ConnectionStringName = "PostgreSQL";
    public const string ConnectionStringKey = "ConnectionStrings:" + ConnectionStringName;
    public const string RootCertificateKey = "Persistence:RootCertificatePem";
    public const string SslModeKey = "SSL Mode";

    private PostgresConnectionSettings(string connectionString, X509Certificate2? rootCertificate)
    {
        ConnectionString = connectionString;
        RootCertificate = rootCertificate;
    }

    public string ConnectionString { get; }

    public X509Certificate2? RootCertificate { get; }

    public static PostgresConnectionSettings Create(
        string? connectionString,
        string? rootCertificatePem,
        bool requireTransportSecurity
    )
    {
        if (connectionString.IsEmpty)
            throw new PostgresSettingsException($"Connection string '{ConnectionStringKey}' is not configured.");

        var builder = Parse(connectionString);
        if (builder.Host.IsEmpty)
            throw new PostgresSettingsException($"Host in '{ConnectionStringKey}' is required.");

        if (rootCertificatePem.IsEmpty)
        {
            if (requireTransportSecurity)
                throw new PostgresSettingsException($"{RootCertificateKey} is required outside Development and Ci.");

            return new PostgresConnectionSettings(builder.ConnectionString, null);
        }

        if (builder.ShouldSerialize(SslModeKey) && builder.SslMode != SslMode.VerifyFull)
            throw new PostgresSettingsException(
                $"{RootCertificateKey} requires '{SslModeKey}=VerifyFull' in '{ConnectionStringKey}', "
                + $"but it is '{builder.SslMode}'."
            );

        builder.SslMode = SslMode.VerifyFull;

        return new PostgresConnectionSettings(builder.ConnectionString, LoadCertificate(rootCertificatePem));
    }

    public NpgsqlDataSource CreateDataSource(Action<NpgsqlConnectionStringBuilder>? configure = null)
    {
        var connection = new NpgsqlConnectionStringBuilder(ConnectionString);
        configure?.Invoke(connection);
        var dataSource = new NpgsqlDataSourceBuilder(connection.ConnectionString);
        dataSource.UseBillingJson();
        if (RootCertificate is not null)
            dataSource.UseRootCertificate(RootCertificate);

        return dataSource.Build();
    }

    public void Dispose() => RootCertificate?.Dispose();

    private static NpgsqlConnectionStringBuilder Parse(string connectionString)
    {
        try
        {
            return new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            throw new PostgresSettingsException(
                $"'{ConnectionStringKey}' is not a valid PostgreSQL connection string."
            );
        }
    }

    private static X509Certificate2 LoadCertificate(string pem)
    {
        try
        {
            return X509Certificate2.CreateFromPem(pem.Replace("\\n", "\n", StringComparison.Ordinal));
        }
        catch (CryptographicException)
        {
            throw new PostgresSettingsException($"{RootCertificateKey} is not a valid PEM certificate.");
        }
    }
}
