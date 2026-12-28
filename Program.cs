using System.Security.Claims;
using System.Text;
using Application.Services;
using Core.Interfaces;
using Core.Models;
using Data;
using Infrastructure;
using Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Newtonsoft.Json;
using QuestPDF.Infrastructure;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseUrls("http://0.0.0.0:5000");

// Establecer tipo de licencia
QuestPDF.Settings.License = LicenseType.Community;

AppContext.SetSwitch(
    "Npgsql.EnableLegacyTimestampBehavior",
    true
);

// Configurar CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAngularApp", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

// Configura la cadena de conexiÃ³n
string? connectionString = builder.Configuration.GetConnectionString("DefaultConnection");

// Registrar la cadena de conexiÃ³n en el contenedor de dependencias
builder.Services.AddSingleton(connectionString);

// Agrega el DbContext al contenedor de dependencias
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

// Registrar UserRepository como implementaciÃ³n de IUserRepository
builder.Services.AddScoped<IUserRepository, UserRepository>();
    builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IProductRepository, ProductRepository>();
builder.Services.AddScoped<IInfoRepository, InfoRepository>();
builder.Services.AddScoped<IInvoiceRepository, InvoiceRepository>();
builder.Services.AddScoped<ISaleRepository, SaleRepository>();
builder.Services.AddScoped<IReportRepository, ReportRepository>();
builder.Services.AddScoped<IVariantRepository, VariantRepository>();
builder.Services.AddScoped<IDashboardRepository, DashboardRepository>();
builder.Services.AddScoped<IExpensesRepository, ExpensesRepository>();
builder.Services.AddScoped<ISubscriptionRepository, SubscriptionRepository>();

builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

// Registrar los servicios
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<ProductService>();
builder.Services.AddScoped<InfoService>();
builder.Services.AddScoped<InvoiceService>();
builder.Services.AddScoped<EmailService>();
builder.Services.AddScoped<SaleService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<VariantService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<ExpensesService>();
builder.Services.AddScoped<SubscriptionService>();
builder.Services.AddScoped<BranchManagementService>();
builder.Services.AddScoped<CompanySettingsService>();
builder.Services.AddHostedService<SubscriptionReminderWorker>();

builder.Services.AddScoped<TenantService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<TenantProvider>();
builder.Services.AddScoped<ITenantProvider>(serviceProvider =>
    serviceProvider.GetRequiredService<TenantProvider>());

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("creator-login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(5),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection("JwtSettings"));

builder.Services.AddControllers()
    .AddNewtonsoftJson(options =>
    {
        options.SerializerSettings.ReferenceLoopHandling = ReferenceLoopHandling.Ignore;
    });

// Configurar autenticaciÃ³n JWT
var key = Encoding.UTF8.GetBytes("SecrePereiraKey");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        var jwtSettings = builder.Configuration.GetSection("JwtSettings").Get<JwtSettings>();
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            ValidIssuer = jwtSettings?.Issuer,
            ValidAudience = jwtSettings?.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SecretKey))
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

var app = builder.Build();
app.UseCors("AllowAngularApp");
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.Use(async (context, next) =>
{
    var endpoint = context.GetEndpoint();
    if (endpoint?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
    {
        await next();
        return;
    }

    var principal = context.User;
    if (principal.Identity?.IsAuthenticated == true)
    {
        var isPlatformCreatorEndpoint = endpoint?.Metadata.GetOrderedMetadata<IAuthorizeData>()
            .Any(data => data.Roles?.Split(',').Any(role =>
                string.Equals(role.Trim(), "platform_creator", StringComparison.OrdinalIgnoreCase)) == true) == true;

        if (!isPlatformCreatorEndpoint)
        {
            var userIdClaim = principal.FindFirst("userId")?.Value;
            var homeTenantClaim = principal.FindFirst("homeTenantId")?.Value
                ?? principal.FindFirst("tenantId")?.Value;
            var activeTenantClaim = principal.FindFirst("tenantId")?.Value;
            if (!int.TryParse(userIdClaim, out var userId)
                || !int.TryParse(homeTenantClaim, out var homeTenantId)
                || !int.TryParse(activeTenantClaim, out var activeTenantId))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            var dbContext = context.RequestServices.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;
            var activeUser = await dbContext.Usuarios
                .AnyAsync(user => user.Id == userId
                    && user.TenantId == homeTenantId
                    && user.estado == 1);
            if (!activeUser)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            var activeSession = await dbContext.UserRefreshTokens
                .Where(token => token.UserId == userId
                    && token.TenantId == homeTenantId
                    && token.ActiveTenantId == activeTenantId
                    && token.ExpiryDate > now)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(token => token.ExpiryDate, now.AddMinutes(10)));
            if (activeSession == 0)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
        }
    }

    await next();
});

// Configure the HTTP request pipeline.
//if (app.Environment.IsDevelopment())
//{
    app.UseSwagger();
    app.UseSwaggerUI();
//}

//app.UseHttpsRedirection();

var summaries = new[]
{
        "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
    };

app.MapGet("/weatherforecast", () =>
{
    var forecast = Enumerable.Range(1, 5).Select(index =>
        new WeatherForecast
        (
            DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
            Random.Shared.Next(-20, 55),
            summaries[Random.Shared.Next(summaries.Length)]
        ))
        .ToArray();
    return forecast;
})
.WithName("GetWeatherForecast")
.WithOpenApi();

app.UseAuthorization();
app.MapControllers();
app.Run();

record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}
