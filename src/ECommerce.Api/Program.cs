using System.Text;
using ECommerce.Api.Middleware;
using ECommerce.Api.Services;
using ECommerce.Application.Extensions;
using ECommerce.Application.Interfaces;
using ECommerce.Infrastructure.Extensions;
using ECommerce.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

var keysDir = Path.Combine(Path.GetTempPath(), "ecommerce-aspnet-keys");
Directory.CreateDirectory(keysDir);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysDir))
    .SetApplicationName("ECommerce");

builder.Services.AddControllers();

builder.Services.AddHttpContextAccessor();

builder.Services.AddApplicationServices();

builder.Services.AddInfrastructureServices(builder.Configuration);

builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();

var jwtSettings = builder.Configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>()
    ?? throw new InvalidOperationException(
        $"Missing required configuration section: '{JwtSettings.SectionName}'.");

if (string.IsNullOrWhiteSpace(jwtSettings.SecretKey))
    throw new InvalidOperationException("JWT SecretKey is required.");

if (Encoding.UTF8.GetByteCount(jwtSettings.SecretKey) < 32)
    throw new InvalidOperationException("JWT SecretKey must be at least 32 bytes when UTF-8 encoded.");

if (!builder.Environment.IsDevelopment() &&
    jwtSettings.SecretKey.Contains("THIS_IS_A_DEVELOPMENT_SECRET_KEY", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("The development JWT SecretKey is not allowed outside Development.");

if (string.IsNullOrWhiteSpace(jwtSettings.Issuer))
    throw new InvalidOperationException("JWT Issuer is required.");

if (string.IsNullOrWhiteSpace(jwtSettings.Audience))
    throw new InvalidOperationException("JWT Audience is required.");

builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidAudience = jwtSettings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SecretKey)),
            ClockSkew = TimeSpan.Zero,
            NameClaimType = System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub,
            RoleClaimType = System.Security.Claims.ClaimTypes.Role
        };
    });

builder.Services.AddAuthorizationBuilder();

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "E-Commerce API",
        Version = "v1",
        Description = """
            Browse the catalog, manage your cart, and place orders. **Try it out** uses the API you are viewing:
            writes on the [hosted service](https://e-commerce-api-k160.onrender.com/swagger/) change real data.

            ### Try a checkout
            1. Browse `GET /api/products?page=1&pageSize=20`. Copy an in-stock product's `id`.
            2. Register a customer or log in under **Identity**. Copy `token` from the response.
            3. Click **Authorize** and paste the token alone. Swagger adds the `Bearer` prefix.
            4. Call `POST /api/carts/me/items` with `{"productId":"<product-id>","quantity":1}`.
            5. Call `POST /api/orders/checkout` with `{}`, then `GET /api/orders/me` to see your order.

            ### Access and errors
            Catalog reads are public. Cart and order operations require a signed-in user.
            Catalog writes and the all-orders list require the Admin role.
            `400` indicates invalid input; `401` means authentication failed or is missing;
            `403` means access is denied; `409` indicates a conflict with the current state.
            """.Trim()
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste the token returned by register or login, without the Bearer prefix."
    });

    options.OperationFilter<ECommerce.Api.Services.SwaggerAccessFilter>();
});

var app = builder.Build();

await DatabaseSeeder.MigrateAndSeedAsync(app.Services, app.Configuration);

app.UseMiddleware<ExceptionHandlingMiddleware>();

app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "E-Commerce API v1");
    options.RoutePrefix = "swagger";
    options.EnableFilter();
});

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
