using System.Security.Claims;
using HabitTracker.Application;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Api;

public static class RateLimits
{
    public const string Login = "login";
}

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid UserId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new UnauthorizedAccessException("No signed-in user.");
}

/// <summary>
/// Cookie + header antiforgery for the SPA. GET /api/auth/antiforgery sets a readable XSRF-TOKEN cookie;
/// the client echoes it in X-XSRF-TOKEN on every state-changing request (login included).
/// </summary>
public sealed class AntiforgeryFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public const string CookieName = "XSRF-TOKEN";
    public const string HeaderName = "X-XSRF-TOKEN";

    public static void IssueToken(HttpContext ctx, IAntiforgery af)
    {
        var tokens = af.GetAndStoreTokens(ctx);
        ctx.Response.Cookies.Append(CookieName, tokens.RequestToken!, new CookieOptions
        {
            HttpOnly = false,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
        });
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method) || HttpMethods.IsOptions(http.Request.Method))
            return await next(context);

        try
        {
            await antiforgery.ValidateRequestAsync(http);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.Problem("Missing or invalid antiforgery token. Call GET /api/auth/antiforgery and retry.", statusCode: 400);
        }

        return await next(context);
    }
}

public sealed class AppExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        ProblemDetails? details = ex switch
        {
            NotFoundException => new ProblemDetails { Status = 404, Title = ex.Message },
            ConflictException c => Conflict(c),
            ValidationException v => new HttpValidationProblemDetails(v.Errors) { Status = 400, Title = v.Message },
            UnauthorizedAccessException => new ProblemDetails { Status = 401, Title = "Not signed in." },
            DbUpdateException => new ProblemDetails { Status = 409, Title = "The change conflicts with existing data." },
            BadHttpRequestException b => new ProblemDetails { Status = b.StatusCode, Title = "The request is not valid." },
            _ => null,
        };
        if (details is null) return false;

        ctx.Response.StatusCode = details.Status!.Value;
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = ctx, ProblemDetails = details, Exception = ex });
    }

    /// <summary>409 with a machine-readable "code" so the client knows which prompt to show.</summary>
    private static ProblemDetails Conflict(ConflictException c)
    {
        var p = new ProblemDetails { Status = 409, Title = c.Message };
        p.Extensions["code"] = c.Code;
        foreach (var (k, v) in c.Extra) p.Extensions[k] = v;
        return p;
    }
}

/// <summary>
/// Serves the Next.js static export from wwwroot on the same origin as /api.
/// Static export has no dynamic segments, so "/day" maps to "day.html"; unknown paths get index.html.
/// </summary>
public static class SpaHosting
{
    public static void UseSpaStaticFiles(this WebApplication app)
    {
        app.UseDefaultFiles();
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = ctx =>
            {
                var path = ctx.Context.Request.Path.Value ?? "";
                // Hashed build assets never change; HTML must always be revalidated so deploys show up.
                ctx.Context.Response.Headers.CacheControl = path.StartsWith("/_next/static/")
                    ? "public, max-age=31536000, immutable"
                    : "no-cache";
            },
        });
    }

    public static void MapSpaFallback(this WebApplication app)
    {
        // Unknown API routes are API 404s, never the HTML shell.
        app.Map("/api/{**rest}", () => Results.Problem("Not found.", statusCode: 404));

        app.MapFallback(async ctx =>
        {
            var root = app.Environment.WebRootPath;
            if (root is null || !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method))
            {
                ctx.Response.StatusCode = 404;
                return;
            }

            var rel = (ctx.Request.Path.Value ?? "/").Trim('/');
            var candidates = new[] { $"{rel}.html", Path.Combine(rel, "index.html"), "index.html" };
            var rootFull = Path.GetFullPath(root);
            foreach (var candidate in candidates)
            {
                var full = Path.GetFullPath(Path.Combine(rootFull, candidate));
                if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) continue;

                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.Headers.CacheControl = "no-cache";
                await ctx.Response.SendFileAsync(full);
                return;
            }

            ctx.Response.StatusCode = 404;
        });
    }
}

/// <summary>
/// Owner-requested switch to run without a login screen (config "Auth:Disabled": true). Every request that
/// isn't already signed in is treated as the single seeded user. Anyone with the URL can then use the app,
/// so turn it off ("Auth:Disabled": false) to bring the login back; nothing else changes.
/// </summary>
public static class AutoLogin
{
    public const string ConfigKey = "Auth:Disabled";
    public const string Scheme = "AutoLogin";

    public static bool IsEnabled(IConfiguration config) => config.GetValue<bool>(ConfigKey);

    public static IApplicationBuilder UseAutoLoginIfEnabled(this WebApplication app)
    {
        if (!IsEnabled(app.Configuration)) return app;
        app.Logger.LogWarning("{Key} is true: the login screen is off and every request acts as the single user.", ConfigKey);

        Guid? userId = null;
        string? email = null;
        return app.Use(async (ctx, next) =>
        {
            if (ctx.User.Identity?.IsAuthenticated != true)
            {
                if (userId is null)
                {
                    var db = ctx.RequestServices.GetRequiredService<HabitTracker.Infrastructure.AppDbContext>();
                    var user = await db.Users.OrderBy(u => u.UserName).Select(u => new { u.Id, u.Email }).FirstOrDefaultAsync(ctx.RequestAborted);
                    (userId, email) = (user?.Id, user?.Email);
                }
                if (userId is { } id)
                {
                    ctx.User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim(ClaimTypes.Name, email ?? "")], Scheme));
                }
            }
            await next();
        });
    }
}

/// <summary>
/// Backup for the external scheduler: after an authenticated API response is sent, plan and dispatch
/// at most once a minute (IIS may idle the app, so no in-process timer). Changes to habits, schedules,
/// settings or sessions re-plan that user right away. Runs in its own scope with a 5-second budget.
/// </summary>
public static class OpportunisticNotifications
{
    private static long _lastRunTicks;
    private static readonly string[] ReplanPrefixes = ["/api/habits", "/api/settings", "/api/notifications/settings", "/api/sessions"];

    public static IApplicationBuilder UseOpportunisticNotifications(this WebApplication app)
    {
        var scopes = app.Services.GetRequiredService<IServiceScopeFactory>();
        var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(OpportunisticNotifications));

        return app.Use(async (ctx, next) =>
        {
            await next();

            var path = ctx.Request.Path.Value ?? "";
            if (!path.StartsWith("/api/") || path.StartsWith("/api/internal/") || ctx.User.Identity?.IsAuthenticated != true) return;
            if (!Guid.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return;

            var replan = !HttpMethods.IsGet(ctx.Request.Method) && ctx.Response.StatusCode < 400
                && ReplanPrefixes.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            var nowTicks = DateTime.UtcNow.Ticks;
            var last = Interlocked.Read(ref _lastRunTicks);
            var due = nowTicks - last > TimeSpan.TicksPerMinute && Interlocked.CompareExchange(ref _lastRunTicks, nowTicks, last) == last;
            if (!replan && !due) return;

            ctx.Response.OnCompleted(async () =>
            {
                using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var engine = scope.ServiceProvider.GetRequiredService<NotificationEngine>();
                    await engine.PlanUserAsync(userId, budget.Token);
                    if (due) await engine.DispatchAsync(budget.Token);
                }
                catch (Exception ex)
                {
                    log.LogWarning(ex, "Opportunistic notification run failed.");
                }
            });
        });
    }
}

public static class SecurityHeaders
{
    /// <summary>
    /// Inline-script hashes come from wwwroot/csp-hashes.txt, written by the build script (Phase 2).
    /// Styles allow 'unsafe-inline' because Next.js emits inline style attributes.
    /// </summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app, IWebHostEnvironment env)
    {
        var hashFile = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "csp-hashes.txt");
        var hashes = File.Exists(hashFile)
            ? string.Join(' ', File.ReadAllLines(hashFile).Where(l => l.StartsWith("sha256-")).Select(h => $"'{h.Trim()}'"))
            : "";

        var csp = string.Join("; ",
            "default-src 'self'",
            $"script-src 'self' {hashes}".Trim(),
            "style-src 'self' 'unsafe-inline'",
            "img-src 'self' data:",
            "font-src 'self'",
            "connect-src 'self'",
            "manifest-src 'self'",
            "worker-src 'self'",
            "base-uri 'self'",
            "form-action 'self'",
            "frame-ancestors 'none'",
            "object-src 'none'");

        return app.Use(async (ctx, next) =>
        {
            var h = ctx.Response.Headers;
            h.ContentSecurityPolicy = csp;
            h.XContentTypeOptions = "nosniff";
            h["Referrer-Policy"] = "strict-origin-when-cross-origin";
            h.XFrameOptions = "DENY";
            await next();
        });
    }
}
