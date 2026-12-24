using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace Billing.Api.Tests.Support;

internal sealed class TestEnvironment(string environmentName) : IHostEnvironment
{
    public string EnvironmentName { get; set; } = environmentName;

    public string ApplicationName { get; set; } = "Billing.Api";

    public string ContentRootPath { get; set; } = "";

    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
