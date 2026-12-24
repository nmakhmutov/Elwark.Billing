using Billing.Api.Errors;
using Billing.Api.Hosting;
using Billing.Api.Tests.Support;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Billing.Api.Tests.Hosting;

public sealed class LoggingTests
{
    private const string PrivateText = "private-exception-text";
    private const string SettingFailure = "`Billing:Identity:Authority` must be an HTTPS issuer.";

    [Fact]
    public async Task Log_EventWithException_KeepsLevelAndTemplateWithTheTypeOnly()
    {
        var sink = new CollectingSink();
        await using var app = BuildLogging(sink);
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Billing.Api.Probe");

        logger.LogError(new InvalidOperationException(PrivateText), "The probe failed.");

        var entry = Assert.Single(sink.Events);
        Assert.Equal(LogEventLevel.Error, entry.Level);
        Assert.Equal("The probe failed.", entry.MessageTemplate.Text);
        Assert.Equal("\"InvalidOperationException\"", entry.Properties[SafeLogSink.ExceptionTypeProperty].ToString());
        Assert.Null(entry.Exception);
        Assert.DoesNotContain(PrivateText, sink.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Microsoft.EntityFrameworkCore.Database.Command", "Failed executing {CommandText}")]
    [InlineData("Npgsql.Command", "Command failed: {CommandText}")]
    [InlineData("Microsoft.AspNetCore.Server.Kestrel", "Unable to bind to {Address}")]
    [InlineData("Microsoft.AspNetCore.Hosting.Diagnostics", "Request starting {Path}")]
    [InlineData("Grpc.AspNetCore.Server.ServerCallHandler", "Error status code with detail {Detail}")]
    [InlineData("Grpc.Net.Client.Internal.GrpcCall", "Call failed for {Uri}")]
    [InlineData("Microsoft.Hosting.Lifetime", "Content root path: {ContentRoot}")]
    public async Task Log_SourceThatCarriesPrivateText_IsSilent(string source, string template)
    {
        var sink = new CollectingSink();
        await using var app = BuildLogging(sink);
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(source);

        logger.LogError(new InvalidOperationException(PrivateText), template, PrivateText);

        Assert.Empty(sink.Events);
    }

    [Fact]
    public async Task ServerStreamingServerHandler_UnexpectedException_LogsTheTypeWithoutExceptionText()
    {
        var sink = new CollectingSink();
        await using var app = BuildLogging(sink);
        var interceptor = new GrpcErrorInterceptor(
            app.Services.GetRequiredService<ILogger<GrpcErrorInterceptor>>()
        );
        var context = new TestCallContext("trace-1");

        await Assert.ThrowsAnyAsync<RpcException>(() => interceptor.ServerStreamingServerHandler<string, string>(
            "",
            null!,
            context,
            (_, _, _) => throw new InvalidOperationException(PrivateText)
        ));

        var entry = Assert.Single(sink.Events);
        Assert.Equal(LogEventLevel.Error, entry.Level);
        Assert.Equal("\"InvalidOperationException\"", entry.Properties[SafeLogSink.ExceptionTypeProperty].ToString());
        Assert.DoesNotContain(PrivateText, sink.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void LogFailure_AfterStart_SaysTheApiFailedAfterStart()
    {
        var sink = new CollectingSink();
        using var logger = CreateLogger(sink);

        logger.LogFailure(new IOException(PrivateText), started: true);

        var entry = Assert.Single(sink.Events);
        Assert.Equal("API failed after start: IOException", entry.RenderMessage());
        Assert.DoesNotContain(PrivateText, sink.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void LogFailure_DuringStartup_SaysStartupFailedWithTheType()
    {
        var sink = new CollectingSink();
        using var logger = CreateLogger(sink);

        logger.LogFailure(new IOException(PrivateText), started: false);

        var entry = Assert.Single(sink.Events);
        Assert.Equal("API startup failed: IOException", entry.RenderMessage());
        Assert.DoesNotContain(PrivateText, sink.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void LogFailure_InvalidOptions_ListsTheFailures()
    {
        var sink = new CollectingSink();
        using var logger = CreateLogger(sink);
        var exception = new OptionsValidationException("name", typeof(object), [SettingFailure]);

        logger.LogFailure(exception, started: false);

        var entry = Assert.Single(sink.Events);
        Assert.Equal($"API startup failed: OptionsValidationException {SettingFailure}", entry.RenderMessage());
    }

    private static Logger CreateLogger(CollectingSink sink) =>
        new LoggerConfiguration()
            .WriteTo.Sink(sink)
            .CreateLogger();

    private static WebApplication BuildLogging(CollectingSink sink)
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddLogging();
        builder.Services.AddSingleton<ILogEventSink>(sink);

        return builder.Build();
    }
}
