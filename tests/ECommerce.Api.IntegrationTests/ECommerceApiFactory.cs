using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using ECommerce.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace ECommerce.Api.IntegrationTests;

public sealed class ECommerceApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("ecommerce_test")
        .WithUsername("test")
        .WithPassword("test")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilPortIsAvailable(5432))
        .Build();

    public string AdminEmail { get; } = "admin@example.com";
    public string AdminPassword { get; } = "Admin123!";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        // The API captures the connection string during service registration,
        // before WebApplicationFactory applies its test configuration.
        builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<ECommerceDbContext>((_, options) =>
                options.UseNpgsql(_postgres.GetConnectionString())));

        builder.ConfigureAppConfiguration((ctx, cfg) =>
        {
            var connectionString = _postgres.GetConnectionString();
            var testSettings = new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Postgres",
                ["ConnectionStrings:DefaultConnection"] = connectionString
            };
            cfg.AddInMemoryCollection(testSettings);
        });
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}
