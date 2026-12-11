using System;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.RateLimiting;
using EMS.API.Filters;
using EMS.API.Middleware;
using EMS.API.Services;
using EMS.Application.Interfaces;
using EMS.Application.Interfaces.Services;
using EMS.Application.Services;
using EMS.Infrastructure.Persistence;
using EMS.Infrastructure.Repositories;
using EMS.Infrastructure.Security;
using EMS.Infrastructure.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using Serilog;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

// Serilog Configuration
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .WriteTo.File("logs/ems-log.txt", rollingInterval: Serilog.RollingInterval.Day)
    .CreateLogger();

builder.Host.UseSerilog();

// CORS Configuration
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? new[] { "http://localhost:4200", "https://localhost:4200" };

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowedFrontend", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .WithMethods("GET", "POST", "PUT", "DELETE", "OPTIONS")
              .WithHeaders("Authorization", "Content-Type", "X-XSRF-TOKEN")
              .AllowCredentials();
    });
});

// Database Configuration (SQLite by default; optional PostgreSQL via Database:Provider)
// Resolved via service provider so WebApplicationFactory/environment overrides apply before DbContext creation.
builder.Services.AddDbContext<ApplicationDbContext>((sp, options) =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var databaseProvider = config["Database:Provider"] ?? "Sqlite";
    var connectionString = config.GetConnectionString("DefaultConnection");
    var usePostgres = string.Equals(databaseProvider, "PostgreSQL", StringComparison.OrdinalIgnoreCase)
        || string.Equals(databaseProvider, "Postgres", StringComparison.OrdinalIgnoreCase);

    if (usePostgres)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:DefaultConnection must be configured when Database:Provider is PostgreSQL.");
        }

        options.UseNpgsql(connectionString);
    }
    else
    {
        options.UseSqlite(string.IsNullOrWhiteSpace(connectionString)
            ? "Data Source=EMS.db"
            : connectionString);
    }
});

// Core Infrastructure & Security
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
builder.Services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();
builder.Services.AddSingleton<IRealtimeNotificationService, RealtimeNotificationService>();
builder.Services.AddSingleton<ApiMetricsService>();
builder.Services.AddHttpClient("Oidc", client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
});

// Dependency Injection
builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
builder.Services.AddScoped<IDepartmentService, DepartmentService>();
builder.Services.AddScoped<IDesignationService, DesignationService>();
builder.Services.AddScoped<IEmployeeService, EmployeeService>();
builder.Services.AddScoped<IAttendanceService, AttendanceService>();
builder.Services.AddScoped<ILeaveService, LeaveService>();
builder.Services.AddScoped<IHolidayService, HolidayService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<ISecurityAuditLogger, SecurityAuditLogger>();
builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
builder.Services.AddScoped<ITokenService, TokenService>();

// FluentValidation
builder.Services.AddValidatorsFromAssemblyContaining<EMS.Application.Validations.CreateEmployeeValidator>();

// JWT Authentication
var startupJwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(startupJwtKey) || startupJwtKey.Length < 32)
{
    throw new InvalidOperationException(
        "Jwt:Key must be configured with at least 32 characters (use appsettings.Development.json, user-secrets, or Jwt__Key environment variable).");
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IConfiguration>((options, config) =>
    {
        var key = config["Jwt:Key"]!;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            ValidIssuer = config["Jwt:Issuer"],
            ValidAudience = config["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key))
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var authHeader = context.Request.Headers.Authorization.FirstOrDefault();
                if (string.IsNullOrEmpty(authHeader) &&
                    context.Request.Cookies.TryGetValue(CsrfProtectionMiddleware.AuthCookieName, out var cookieToken) &&
                    !string.IsNullOrWhiteSpace(cookieToken))
                {
                    context.Token = cookieToken;
                }
                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                var userIdValue = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? context.Principal?.FindFirstValue("sub");
                var verValue = context.Principal?.FindFirstValue("ver");
                var orgValue = context.Principal?.FindFirstValue("org");

                if (!Guid.TryParse(userIdValue, out var userId) ||
                    !int.TryParse(verValue, out var tokenVersion) ||
                    !Guid.TryParse(orgValue, out var tokenOrgId))
                {
                    context.Fail("Invalid session claims.");
                    return;
                }

                var db = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
                var account = await db.Users
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => new { u.IsActive, u.TokenVersion, u.OrganizationId })
                    .FirstOrDefaultAsync();

                if (account == null ||
                    !account.IsActive ||
                    account.TokenVersion != tokenVersion ||
                    account.OrganizationId != tokenOrgId)
                {
                    context.Fail("Session has been revoked or deactivated.");
                }
            }
        };
    });

builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
});

builder.Services.AddControllers(options =>
{
    options.Filters.Add<ValidationFilter>();
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
        }

        context.HttpContext.Response.ContentType = "application/problem+json";
        await context.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too many requests",
            Detail = "Rate limit exceeded. Please wait before trying again.",
            Instance = context.HttpContext.Request.Path
        }, cancellationToken);
    };

    var authPermitLimit = builder.Configuration.GetValue<int?>("RateLimiting:AuthPermitLimit") ?? 10;
    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = authPermitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseReadinessHealthCheck>("database", tags: new[] { "ready" });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

await DatabaseInitializer.InitializeAsync(app.Services, app.Environment.IsDevelopment(), app.Configuration);

if (app.Configuration.GetValue<bool>("ForwardedHeaders:Enabled"))
{
    var forwardedOptions = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
    };
    var knownProxies = app.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>();
    if (knownProxies != null)
    {
        foreach (var proxyIp in knownProxies)
        {
            if (IPAddress.TryParse(proxyIp, out var ip))
            {
                forwardedOptions.KnownProxies.Add(ip);
            }
        }
    }
    if (app.Configuration.GetValue<bool>("ForwardedHeaders:TrustDockerBridge"))
    {
        forwardedOptions.KnownIPNetworks.Clear();
        forwardedOptions.KnownProxies.Clear();
    }
    app.UseForwardedHeaders(forwardedOptions);
}

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<ExceptionHandlingMiddleware>();

app.Use(async (context, next) =>
{
    if (string.Equals(context.Request.Path.Value, "/metrics", StringComparison.OrdinalIgnoreCase))
    {
        await next();
        return;
    }

    var metrics = context.RequestServices.GetRequiredService<ApiMetricsService>();
    var sw = System.Diagnostics.Stopwatch.StartNew();
    await next();
    sw.Stop();
    metrics.RecordRequest(
        context.Request.Method,
        context.Request.Path.Value ?? "/",
        context.Response.StatusCode,
        sw.Elapsed.TotalSeconds);
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseHsts();
    if (app.Configuration.GetValue<bool?>("HttpsRedirection:Enabled") ?? true)
    {
        app.UseHttpsRedirection();
    }
}

// CORS must be called before UseRateLimiter/UseAuthentication/UseAuthorization
app.UseCors("AllowedFrontend");
app.UseRateLimiter();

app.UseAuthentication();
app.UseMiddleware<CsrfProtectionMiddleware>();
app.UseAuthorization();
app.MapHealthChecks("/health", CreateHealthCheckOptions(_ => false)).AllowAnonymous();
app.MapHealthChecks("/health/live", CreateHealthCheckOptions(_ => false)).AllowAnonymous();
app.MapHealthChecks("/health/ready", CreateHealthCheckOptions(r => r.Tags.Contains("ready"))).AllowAnonymous();

var metricsEndpoint = app.MapGet("/metrics", (ApiMetricsService metrics) =>
    Results.Text(metrics.RenderPrometheusText(), "text/plain; version=0.0.4; charset=utf-8"));
if (app.Configuration.GetValue<bool>("Metrics:AllowAnonymousScrape"))
{
    metricsEndpoint.AllowAnonymous();
}
else
{
    metricsEndpoint.RequireAuthorization(policy => policy.RequireRole("Admin"));
}

app.MapControllers();

app.Run();

static HealthCheckOptions CreateHealthCheckOptions(Func<HealthCheckRegistration, bool> predicate) =>
    new()
    {
        Predicate = predicate,
        ResponseWriter = async (context, report) =>
        {
            context.Response.ContentType = "application/json";
            var payload = new
            {
                status = report.Status.ToString(),
                checks = report.Entries.Select(e => new
                {
                    name = e.Key,
                    status = e.Value.Status.ToString()
                })
            };
            await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
        }
    };

public partial class Program { }

file sealed class DatabaseReadinessHealthCheck : IHealthCheck
{
    private readonly IServiceScopeFactory _scopeFactory;

    public DatabaseReadinessHealthCheck(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var canConnect = await db.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? HealthCheckResult.Healthy("Database connection verified.")
                : HealthCheckResult.Unhealthy("Database unreachable.");
        }
        catch
        {
            return HealthCheckResult.Unhealthy("Database readiness check failed.");
        }
    }
}
