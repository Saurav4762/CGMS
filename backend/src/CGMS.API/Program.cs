using System.Net;
using System.Threading.RateLimiting;
using CGMS.API;
using CGMS.API.Controllers;
using CGMS.API.Demo;
using CGMS.API.Security;
using CGMS.Application;
using CGMS.Application.Common.Interfaces;
using CGMS.Infrastructure;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var knownProxies = builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [];
if (knownProxies.Length > 0)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.RequireHeaderSymmetry = true;
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var address in knownProxies)
        {
            if (!IPAddress.TryParse(address, out var proxy) || proxy.Equals(IPAddress.Any) || proxy.Equals(IPAddress.IPv6Any))
                throw new InvalidOperationException("ReverseProxy:KnownProxies must contain individual proxy IP addresses.");
            options.KnownProxies.Add(proxy.IsIPv4MappedToIPv6 ? proxy.MapToIPv4() : proxy);
        }
    });
}
if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("CGMS_START_LOCAL_SERVICES"))
    builder.Services.AddHostedService<LocalDevelopmentServices>();

// Add services to the container.

builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
{
    options.SuppressMapClientErrors = true;
});
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
var connectionString = builder.Configuration.GetConnectionString("Cgms");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("Configure ConnectionStrings:Cgms with the CGMS PostgreSQL connection string.");
}
builder.Services.AddApplication();
var demoEnabled = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("DemoWorkspace:Enabled");
if (demoEnabled && builder.Configuration.GetValue<bool>("DemoWorkspace:UseLocalDatabase"))
    connectionString = DemoWorkspace.UseLocalDatabase(connectionString);
var demo = new DemoWorkspace(demoEnabled, connectionString);
if (demo.Enabled)
    builder.WebHost.ConfigureKestrel(options => options.Listen(System.Net.IPAddress.Loopback, DemoWorkspace.ApiPort));
builder.Services.AddSingleton(demo);
builder.Services.AddInfrastructure(connectionString);
builder.Services.AddDeadlineEmail(builder.Configuration.GetSection("DeadlineEmail"));
builder.Services.AddStaffInvitationEmail(builder.Configuration.GetSection("StaffInvitations"));
builder.Services.AddHostedService<DeadlineNotificationWorker>();
var universitySignIn = UniversitySignIn.Read(builder.Configuration);
builder.Services.AddSingleton(universitySignIn);
var authentication = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.CookieManager = new TabCookieManager();
        options.Cookie.Name = demo.Enabled ? "CGMS.Demo.Session" : "CGMS.Session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.ExpireTimeSpan = AccountSession.IdleTimeout;
        options.SlidingExpiration = false;
        options.EventsType = typeof(AccountSession);
    });
if (universitySignIn.Enabled)
    authentication.AddOpenIdConnect(UniversitySignIn.Scheme, universitySignIn.Configure);

builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
});
builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(StudentGrievancesController.CodeRequestLimit, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 240,
            Window = TimeSpan.FromMinutes(10)
        }));
    options.AddPolicy(StudentGrievancesController.CodeAttemptLimit, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 300,
            Window = TimeSpan.FromMinutes(5)
        }));
    options.AddPolicy(StaffInvitationsController.AcceptanceRateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1)
        }));
    options.AddPolicy(AuthController.SignInRateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.AddScoped<AccountSession>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment() || args.FirstOrDefault() == "migrate-organizations")
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
    await database.Database.MigrateAsync();
    if (demo.Enabled)
        await demo.SeedAsync(database, scope.ServiceProvider.GetRequiredService<IPasswordHashService>(), CancellationToken.None);

    if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();
}

if (args.FirstOrDefault() == "migrate-organizations")
{
    var registry = app.Services.GetRequiredService<OrganizationRegistry>();
    foreach (var organization in await registry.ListAsync(CancellationToken.None))
        await registry.MigrateAsync(organization, CancellationToken.None);
    return;
}

if (args.FirstOrDefault() is "create-super-admin" or "create-admin")
{
    Environment.ExitCode = await AdminBootstrap.RunAsync(app.Services, args);
    return;
}

if (knownProxies.Length > 0)
    app.UseForwardedHeaders();
app.UseHttpsRedirection();

app.Use(OrganizationRouting.RouteAsync);
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
