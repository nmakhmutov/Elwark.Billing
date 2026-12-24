using Billing.Domain.Extensions;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Events;
using Serilog.Filters;
using Serilog.Formatting.Compact;

namespace Billing.Api.Hosting;

internal static class LoggingRegistration
{
    internal const string ApplicationName = "Billing.Api";

    extension(WebApplicationBuilder builder)
    {
        internal void AddLogging()
        {
            builder.Logging.ClearProviders();
            builder.Services.AddSerilog(
                (services, logger) => logger
                    .EnrichApiLogging(builder.Environment.EnvironmentName)
                    .ReadFrom.Configuration(builder.Configuration)
                    .MinimumLevel.Override("Microsoft.AspNetCore.Hosting.Diagnostics", LogEventLevel.Warning)
                    .Enrich.With<RequestScopeEnricher>()
                    .WriteTo.Sink(
                        new SafeLogSink(
                            new LoggerConfiguration()
                                .MinimumLevel.Verbose()
                                .WriteApiConsole(builder.Environment.EnvironmentName)
                                .ReadFrom.Services(services)
                                .CreateLogger()
                        )
                    )
                    .Filter.ByExcluding(Matching.FromSource("Microsoft.AspNetCore"))
                    .Filter.ByExcluding(Matching.FromSource("Microsoft.EntityFrameworkCore"))
                    .Filter.ByExcluding(Matching.FromSource("Microsoft.Extensions.Diagnostics.HealthChecks"))
                    .Filter.ByExcluding(Matching.FromSource("Grpc.AspNetCore.Server"))
                    .Filter.ByExcluding(Matching.FromSource("Grpc.Net.Client"))
                    .Filter.ByExcluding(Matching.FromSource("Microsoft.Extensions.Hosting.Internal.Host"))
                    .Filter.ByExcluding(Matching.FromSource("Microsoft.Hosting.Lifetime"))
                    .Filter.ByExcluding(Matching.FromSource("Npgsql"))
                    .Filter.ByExcluding(Matching.FromSource("System.Net.Http.HttpClient")),
                preserveStaticLogger: true
            );
        }
    }

    extension(IHostEnvironment? environment)
    {
        internal void LogHostFailure(Exception exception, bool started)
        {
            var name = environment?.EnvironmentName
                ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
                ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
                ?? Environments.Production;
            using var logger = new LoggerConfiguration()
                .EnrichApiLogging(name)
                .WriteApiConsole(name)
                .CreateLogger();
            logger.LogFailure(exception, started);
        }
    }

    extension(Serilog.ILogger logger)
    {
        internal void LogFailure(Exception exception, bool started)
        {
            var type = exception.GetType().Name;
            var reasons = exception.OptionsFailures;
            if (started)
                logger.Fatal("API failed after start: {ExceptionType:l}", type);
            else if (reasons.IsEmpty)
                logger.Fatal("API startup failed: {ExceptionType:l}", type);
            else
                logger.Fatal("API startup failed: {ExceptionType:l} {Reasons:l}", type, string.Join(' ', reasons));
        }
    }

    extension(Exception exception)
    {
        private string[] OptionsFailures =>
            exception switch
            {
                OptionsValidationException options => [.. options.Failures],
                AggregateException aggregate
                    when aggregate.InnerExceptions.All(static inner => inner is OptionsValidationException) =>
                    [.. aggregate.InnerExceptions.OfType<OptionsValidationException>().SelectMany(e => e.Failures)],
                _ => []
            };
    }

    extension(LoggerConfiguration logger)
    {
        private LoggerConfiguration EnrichApiLogging(string environment) =>
            logger.Enrich
                .WithProperty(nameof(ApplicationName), ApplicationName)
                .Enrich.WithProperty("Environment", environment);

        private LoggerConfiguration WriteApiConsole(string environment)
        {
            return string.Equals(environment, Environments.Development, StringComparison.OrdinalIgnoreCase)
                ? logger.WriteTo.Console(
                    outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}"
                )
                : logger.WriteTo.Console(new RenderedCompactJsonFormatter());
        }
    }
}
