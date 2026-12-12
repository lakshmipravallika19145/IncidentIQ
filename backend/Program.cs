using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using IncidentIQ.Data;
using IncidentIQ.Domain;
using IncidentIQ.Hubs;
using IncidentIQ.Monitoring;
using IncidentIQ.Options;
using IncidentIQ.Security;
using IncidentIQ.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// ---------- Logging (Serilog, structured) ----------
builder.Host.UseSerilog((ctx, services, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

// ---------- Options ----------
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
builder.Services.Configure<MonitoringOptions>(builder.Configuration.GetSection("Monitoring"));
builder.Services.Configure<GroqOptions>(builder.Configuration.GetSection("Groq"));
builder.Services.Configure<AdminSeedOptions>(builder.Configuration.GetSection("Admin"));
builder.Services.Configure<DemoOptions>(builder.Configuration.GetSection("Demo"));

var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwt.Secret) || jwt.Secret.Length < 32)
    throw new InvalidOperationException("Jwt:Secret must be set to a random value of at least 32 characters (environment variable Jwt__Secret).");

// ---------- Database & Identity ----------
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Postgres") ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.")));

builder.Services.AddIdentityCore<ApplicationUser>(o =>
{
    o.Password.RequiredLength = 10;
    o.Password.RequireDigit = o.Password.RequireLowercase = o.Password.RequireUppercase = o.Password.RequireNonAlphanumeric = true;
    o.User.RequireUniqueEmail = true;
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    o.Lockout.AllowedForNewUsers = true;
}).AddRoles<IdentityRole>().AddEntityFrameworkStores<AppDbContext>();

// ---------- Authentication / authorization ----------
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = jwt.Issuer,
        ValidateAudience = true, ValidAudience = jwt.Audience,
        ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30),
        ValidateIssuerSigningKey = true, IssuerSigningKey = TokenService.BuildKey(jwt.Secret),
        NameClaimType = "name", RoleClaimType = "role",
    };
    // SignalR (WebSockets) cannot send headers, so it passes the token in the query string.
    o.Events = new JwtBearerEvents
    {
        OnMessageReceived = ctx =>
        {
            var token = ctx.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                ctx.Token = token;
            return Task.CompletedTask;
        },
    };
});
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.DeveloperOrAdmin, p => p.RequireRole(Roles.Admin, Roles.Developer))
    .AddPolicy(Policies.AdminOnly, p => p.RequireRole(Roles.Admin));

// ---------- Web ----------
builder.Services.AddControllers().AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddSignalR();
builder.Services.AddSingleton<IUserIdProvider, SubUserIdProvider>();

var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("ingest", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Request.Headers["X-API-Key"].FirstOrDefault() ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 1200, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "IncidentIQ API", Version = "v1", Description = "Incident monitoring and management platform." });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
        Description = "Paste the JWT returned by /api/auth/login.",
    });
    c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = [],
    });
});

// ---------- Caching (Redis with in-memory fallback) ----------
var redis = builder.Configuration.GetConnectionString("Redis");
if (!string.IsNullOrWhiteSpace(redis))
    builder.Services.AddStackExchangeRedisCache(o => { o.Configuration = redis; o.InstanceName = "incidentiq:"; });
else
    builder.Services.AddDistributedMemoryCache();

// ---------- HTTP clients ----------
builder.Services.AddHttpClient(HealthCheckRunner.ClientName, c => c.Timeout = Timeout.InfiniteTimeSpan) // per-service timeout is enforced by the runner
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseProxy = false, PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        ConnectTimeout = TimeSpan.FromSeconds(10),
    });
builder.Services.AddHttpClient(GroqInvestigator.ClientName, (sp, c) =>
{
    var groq = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<GroqOptions>>().Value;
    c.BaseAddress = new Uri(groq.BaseUrl);
    c.Timeout = TimeSpan.FromSeconds(45);
});

// ---------- Application services ----------
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<CheckCoordinator>();
builder.Services.AddSingleton<TargetGuard>();
builder.Services.AddSingleton<HealthCheckRunner>();
builder.Services.AddSingleton<GroqInvestigator>();
builder.Services.AddScoped<ProjectAccess>();
builder.Services.AddScoped<ApiKeyService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<IncidentService>();
builder.Services.AddScoped<CheckProcessor>();
builder.Services.AddScoped<InvestigationService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<RetentionService>();
builder.Services.AddScoped<JsonCache>();
builder.Services.AddHostedService<MonitoringWorker>();
builder.Services.AddHostedService<RetentionWorker>();

builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("postgres");

var app = builder.Build();

await DbInitializer.InitializeAsync(app.Services);

app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (app.Configuration.GetValue("Swagger:Enabled", true))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapHub<LiveHub>("/hubs/live");
app.MapHealthChecks("/health").AllowAnonymous();

app.Run();

public partial class Program;
