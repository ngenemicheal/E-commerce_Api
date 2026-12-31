using System.Text.Json;

namespace ECommerce.Api.IntegrationTests;

[Collection(nameof(ECommerceApiCollection))]
public sealed class SwaggerDocumentationTests(ECommerceApiFactory factory)
{
    [Fact]
    public async Task Document_describes_operations_and_distinguishes_public_and_protected_routes()
    {
        using var client = factory.CreateClient();
        using var document = JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json"));
        var root = document.RootElement;
        root.TryGetProperty("security", out _).Should().BeFalse();
        var paths = root.GetProperty("paths").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value, StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths.Values)
            foreach (var operation in path.EnumerateObject())
                operation.Value.GetProperty("summary").GetString().Should().NotBeNullOrWhiteSpace();

        var products = paths["/api/products"];
        products.GetProperty("get").TryGetProperty("security", out _).Should().BeFalse();
        products.GetProperty("post").GetProperty("description").GetString().Should().Contain("Admin");
        paths["/api/carts/me"].GetProperty("get").GetProperty("security")[0]
            .TryGetProperty("Bearer", out _).Should().BeTrue();
    }
}
