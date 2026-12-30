using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace ECommerce.Api.IntegrationTests;

public class StartupGuardTests
{
    [Theory]
    [InlineData("Production", "Jwt__Issuer", null, "JWT Issuer is required")]
    [InlineData("Production", "Jwt__Audience", null, "JWT Audience is required")]
    [InlineData("Production", "Jwt__SecretKey", null, "JWT SecretKey is required")]
    [InlineData("Production", "Jwt__SecretKey", "short", "at least 32 bytes")]
    [InlineData("Production", "Jwt__SecretKey", "development-key", "not allowed outside Development")]
    [InlineData("Production", "BootstrapAdmin__Email", null, "BootstrapAdmin:Email is required")]
    [InlineData("Production", "BootstrapAdmin__Password", null, "BootstrapAdmin:Password is required")]
    [InlineData("Staging", "BootstrapAdmin__Password", null, "BootstrapAdmin:Password is required")]
    public async Task Invalid_configuration_stops_the_api_before_database_access(
        string environment, string setting, string? value, string expectedError)
    {
        var start = new ProcessStartInfo("dotnet", "ECommerce.Api.dll")
        {
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false,
            RedirectStandardError = true
        };
        start.Environment.Clear();
        foreach (var name in new[] { "PATH", "HOME", "DOTNET_ROOT", "SystemRoot", "TEMP", "TMP" })
            if (Environment.GetEnvironmentVariable(name) is { } inherited)
                start.Environment[name] = inherited;

        start.Environment["ASPNETCORE_ENVIRONMENT"] = environment;
        // A database attempt must fail differently from the configuration error under test.
        start.Environment["ConnectionStrings__DefaultConnection"] = "Host=127.0.0.1;Port=1;Timeout=1";
        start.Environment["Jwt__Issuer"] = "test-issuer";
        start.Environment["Jwt__Audience"] = "test-audience";
        start.Environment["Jwt__SecretKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        start.Environment["BootstrapAdmin__Email"] = "bootstrap@example.test";
        start.Environment["BootstrapAdmin__Password"] = Guid.NewGuid().ToString();

        if (value is null)
            start.Environment.Remove(setting);
        else if (value == "development-key")
        {
            using var dev = JsonDocument.Parse(File.ReadAllText(
                Path.Combine(AppContext.BaseDirectory, "appsettings.Development.json")));
            start.Environment[setting] = dev.RootElement.GetProperty("Jwt").GetProperty("SecretKey").GetString();
        }
        else
            start.Environment[setting] = value;

        using var api = Process.Start(start)!;
        var stderr = api.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            await api.WaitForExitAsync(timeout.Token);
        }
        finally
        {
            if (!api.HasExited)
                api.Kill(entireProcessTree: true);
        }
        api.ExitCode.Should().NotBe(0);
        (await stderr).Should().Contain(expectedError);
    }
}
