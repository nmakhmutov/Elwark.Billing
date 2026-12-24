using Billing.Infrastructure.Configuration;
using Billing.Infrastructure.Persistence;
using Billing.Tests.Shared;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Tests;

public sealed class DatabaseOptionsTests
{
    private const string Password = "test-password";
    private const string Plain = "Host=db.test;Database=billing;Username=billing;Password=" + Password;
    private const string VerifyFull = "SSL Mode=VerifyFull";
    private const string InvalidPem = "-----BEGIN CERTIFICATE-----\nnot-a-certificate\n-----END CERTIFICATE-----";

    [Theory]
    [InlineData("")]
    [InlineData("Database=billing")]
    [InlineData("Host=db.test;Port=not-a-port")]
    public void CreateSettings_UnusableConnectionString_Throws(string connectionString)
    {
        var options = new DatabaseOptions { ConnectionString = connectionString };

        var error = Assert.Throws<PostgresSettingsException>(() => options.CreateSettings(false));

        Assert.Contains(PostgresConnectionSettings.ConnectionStringKey, error.Message);
    }

    [Fact]
    public void CreateSettings_NoCertificateWhenOptional_KeepsTheConnectionString()
    {
        var options = new DatabaseOptions { ConnectionString = Plain };

        using var settings = options.CreateSettings(false);

        Assert.Null(settings.RootCertificate);
        Assert.DoesNotContain(VerifyFull, settings.ConnectionString);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CreateSettings_RootCertificate_SetsVerifyFull(bool requireTransportSecurity)
    {
        var options = new DatabaseOptions
        {
            ConnectionString = Plain,
            RootCertificatePem = new TestCertificate().Pem
        };

        using var settings = options.CreateSettings(requireTransportSecurity);

        Assert.NotNull(settings.RootCertificate);
        Assert.Contains(VerifyFull, settings.ConnectionString);
    }

    [Theory]
    [InlineData(Plain + ";SSL Mode=Disable")]
    [InlineData(Plain + ";SSL Mode=Require")]
    public void CreateSettings_WeakerSslMode_Throws(string connectionString)
    {
        var options = new DatabaseOptions
        {
            ConnectionString = connectionString,
            RootCertificatePem = new TestCertificate().Pem
        };

        var error = Assert.Throws<PostgresSettingsException>(() => options.CreateSettings(true));

        Assert.Contains(VerifyFull, error.Message);
        Assert.DoesNotContain(Password, error.Message);
    }

    [Fact]
    public void CreateSettings_InvalidCertificate_Throws()
    {
        var options = new DatabaseOptions { ConnectionString = Plain, RootCertificatePem = InvalidPem };

        var error = Assert.Throws<PostgresSettingsException>(() => options.CreateSettings(true));

        Assert.Contains(PostgresConnectionSettings.RootCertificateKey, error.Message);
        Assert.DoesNotContain(Password, error.Message);
    }

    [Fact]
    public void Validate_MissingRequiredCertificate_Fails()
    {
        var validator = new DatabaseOptions.Validator(true);

        var result = validator.Validate(Options.DefaultName, new DatabaseOptions { ConnectionString = Plain });

        Assert.True(result.Failed);
        Assert.Contains(PostgresConnectionSettings.RootCertificateKey, result.FailureMessage);
    }

    [Theory]
    [InlineData("Development", false)]
    [InlineData("Ci", false)]
    [InlineData("Staging", true)]
    [InlineData("Production", true)]
    public void RequiresDatabaseCertificate_Environment_ReturnsWhetherTransportIsRequired(
        string environmentName,
        bool expected
    )
    {
        IHostEnvironment environment = new HostingEnvironment { EnvironmentName = environmentName };

        var required = environment.RequiresDatabaseCertificate();

        Assert.Equal(expected, required);
    }
}
