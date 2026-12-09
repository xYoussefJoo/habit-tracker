using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using HabitTracker.Api;
using HabitTracker.Application;
using HabitTracker.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

// One-off helper: `dotnet HabitTracker.Api.dll generate-vapid-keys` prints a new key pair and exits.
if (args is ["generate-vapid-keys", ..])
{
    var (publicKey, privateKey) = WebPushSender.GenerateVapidKeys();
    Console.WriteLine($"Push__PublicKey={publicKey}");
    Console.WriteLine($"Push__PrivateKey={privateKey}");
    return;
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

// Data Protection keys encrypt the auth and antiforgery cookies. On shared IIS hosting there is no user
// profile, so the default keys live only in memory and every restart would sign you out. Persist them
// outside the deployed files (MonsterASP.NET: the site's "private" folder, untouched by deploys).
var keysPath = builder.Configuration["DataProtection:KeysPath"]
    ?? (builder.Environment.IsDevelopment() ? null : Path.Combine(builder.Environment.ContentRootPath, "..", "private", "keys"));
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("Daymark");
if (keysPath is not null) dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "ht.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.ExpireTimeSpan = TimeSpan.FromDays(30);
    o.SlidingExpiration = true;
    // An API answers with status codes, not redirects to a login page.
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();

builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = AntiforgeryFilter.HeaderName;
    o.Cookie.Name = "ht.af";
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Strict;
});

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy(RateLimits.Login, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<AppExceptionHandler>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddHsts(o => { o.MaxAge = TimeSpan.FromDays(365); o.IncludeSubDomains = true; });

var app = builder.Build();

await HabitTracker.Infrastructure.DependencyInjection.MigrateAndSeedAsync(app.Services, app.Configuration, app.Logger);

app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseHttpsRedirection();
app.UseSecurityHeaders(app.Environment);
app.UseSpaStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAutoLoginIfEnabled();   // only when "Auth:Disabled" is true (owner's choice; see Web.cs)
app.UseAuthorization();
app.UseOpportunisticNotifications();

app.MapApi();
app.MapSpaFallback();

app.Run();

