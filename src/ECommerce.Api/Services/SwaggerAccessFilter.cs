using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace ECommerce.Api.Services;

public sealed class SwaggerAccessFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var metadata = context.ApiDescription.ActionDescriptor.EndpointMetadata;
        var rules = metadata.OfType<IAuthorizeData>().ToArray();
        if (rules.Length == 0 || metadata.OfType<IAllowAnonymous>().Any())
            return;

        operation.Security = [new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
        }];
        var roles = rules.Select(rule => rule.Roles).Where(role => !string.IsNullOrEmpty(role));
        var access = string.Join(", ", roles);
        operation.Description = string.Join("\n\n", new[] { operation.Description,
            access.Length == 0 ? "Requires a signed-in user." : $"Required role: {access}." }
            .Where(text => !string.IsNullOrEmpty(text)));
    }
}
