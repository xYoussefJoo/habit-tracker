using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HabitTracker.Application;
using HabitTracker.Infrastructure;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace HabitTracker.Api;

public sealed record LoginRequest(string Email, string Password);
/// <summary>AutoLogin = the login screen is switched off on this server (the UI hides Sign out).</summary>
public sealed record MeResponse(Guid Id, string Email, bool AutoLogin);

public static class Endpoints
{
    /// <summary>Export file format: readable, camelCase, enums as names.</summary>
    private static readonly JsonSerializerOptions ExportJson = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static void MapApi(this WebApplication app)
    {
        var api = app.MapGroup("/api").AddEndpointFilter<AntiforgeryFilter>();

        MapAuth(api.MapGroup("/auth"));

        // Public health check: is the app up and can it reach the database? Returns no data, only ok/error.
        api.MapGet("/health", async (AppDbContext db, IClock clock, CancellationToken ct) =>
        {
            bool dbOk;
            try { dbOk = await db.Database.CanConnectAsync(ct); }
            catch { dbOk = false; }
            var body = new { status = dbOk ? "ok" : "degraded", database = dbOk ? "ok" : "error", checkedAt = clock.UtcNow };
            return dbOk ? Results.Ok(body) : Results.Json(body, statusCode: 503);
        });

        var secured = api.MapGroup("").RequireAuthorization();
        MapPlan(secured);
        MapAreas(secured.MapGroup("/areas"));
        MapHabits(secured.MapGroup("/habits"));
        MapTasks(secured.MapGroup("/tasks"));
        MapSessions(secured.MapGroup("/sessions"));
        MapInsights(secured);
        MapNotifications(secured);

        // Called every 1–5 minutes by a scheduler. No cookie, no antiforgery; a secret key instead.
        // POST + X-Dispatch-Key header (cron services), or GET + ?key= (MonsterASP.NET planned tasks only send GET).
        app.MapMethods("/api/internal/dispatch-notifications", [HttpMethods.Get, HttpMethods.Post],
            async (HttpContext ctx, IConfiguration config, NotificationEngine engine, CancellationToken ct) =>
            {
                if (!DispatchKeyMatches(ctx, config["Dispatch:Key"], out var configured))
                    return configured ? Results.Unauthorized() : Results.NotFound();

                var plan = await engine.PlanAllAsync(ct);
                var dispatch = await engine.DispatchAsync(ct);
                return Results.Ok(new { plan, dispatch });
            }).DisableAntiforgery();
    }

    /// <summary>Constant-time check of the dispatch key from the X-Dispatch-Key header or the ?key= query.</summary>
    public static bool DispatchKeyMatches(HttpContext ctx, string? expected, out bool configured)
    {
        configured = !string.IsNullOrEmpty(expected);
        if (!configured) return false;
        var given = ctx.Request.Headers["X-Dispatch-Key"].ToString();
        if (given.Length == 0) given = ctx.Request.Query["key"].ToString();
        return given.Length > 0 && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected!));
    }

    private static void MapNotifications(RouteGroupBuilder g)
    {
        g.MapGet("/push/vapid-public-key", (PushService s) =>
            s.VapidPublicKey is { } key ? Results.Ok(new { publicKey = key }) : Results.Problem("Push notifications are not configured on the server.", statusCode: 503));
        g.MapGet("/push/devices", async (PushService s, CancellationToken ct) => Results.Ok(new { count = await s.DeviceCountAsync(ct) }));
        g.MapPost("/push/subscribe", async (SubscribeInput input, HttpContext ctx, PushService s, CancellationToken ct) =>
        {
            await s.SubscribeAsync(input, ctx.Request.Headers.UserAgent.ToString(), ct);
            return Results.NoContent();
        });
        g.MapDelete("/push/subscribe", async ([FromBody] UnsubscribeInput input, PushService s, CancellationToken ct) =>
        {
            await s.UnsubscribeAsync(input.Endpoint, ct);
            return Results.NoContent();
        });
        g.MapPost("/push/test", async (PushService s, CancellationToken ct) => Results.Ok(await s.SendTestAsync(ct)));

        // Notification settings live on the same settings row as the rest of Settings.
        g.MapGet("/notifications/settings", async (SettingsService s, CancellationToken ct) => Results.Ok(await s.GetAsync(ct)));
        g.MapPut("/notifications/settings", async (SettingsDto input, SettingsService s, CancellationToken ct) =>
            Results.Ok(await s.UpdateAsync(input, ct)));

        g.MapGet("/notifications/inbox", async (PushService s, CancellationToken ct) => Results.Ok(await s.InboxAsync(ct)));
        g.MapPost("/notifications/{id:guid}/read", async (Guid id, PushService s, CancellationToken ct) =>
        {
            await s.MarkReadAsync(id, ct);
            return Results.NoContent();
        });
        g.MapPost("/notifications/read-all", async (PushService s, CancellationToken ct) =>
        {
            await s.MarkReadAsync(null, ct);
            return Results.NoContent();
        });
    }

    private static void MapInsights(RouteGroupBuilder g)
    {
        g.MapGet("/insights/summary", async (DateOnly from, DateOnly to, FocusGroupBy? groupBy, InsightsService s, CancellationToken ct) =>
            Results.Ok(await s.SummaryAsync(from, to, groupBy ?? FocusGroupBy.Habit, ct)));
        g.MapGet("/insights/trends", async (string? range, InsightsService s, CancellationToken ct) =>
            Results.Ok(await s.TrendsAsync(InsightsService.ParseRange(range), ct)));
        g.MapGet("/insights/habits", async (string? range, InsightsService s, CancellationToken ct) =>
            Results.Ok(await s.HabitStandingsAsync(InsightsService.ParseRange(range), ct)));

        g.MapGet("/export", async (string? format, ExportService s, UserContext me, CancellationToken ct) =>
        {
            var stamp = (await me.TodayAsync(ct)).ToString("yyyy-MM-dd");
            return (format ?? "json").ToLowerInvariant() switch
            {
                "json" => Results.File(JsonSerializer.SerializeToUtf8Bytes(await s.BuildAsync(ct), ExportJson),
                    "application/json", $"habit-tracker-{stamp}.json"),
                "csv" => Results.File(await s.CsvZipAsync(ct), "application/zip", $"habit-tracker-{stamp}-csv.zip"),
                _ => Results.Problem("format must be json or csv.", statusCode: 400),
            };
        });
    }

    private static void MapSessions(RouteGroupBuilder g)
    {
        g.MapPost("/start", async (StartSessionInput input, bool? finishOpen, SessionService s, CancellationToken ct) =>
            Results.Ok(await s.StartAsync(input, finishOpen ?? false, ct)));
        g.MapGet("/active", async (SessionService s, CancellationToken ct) =>
            await s.ActiveAsync(ct) is { } active ? Results.Ok(active) : Results.NoContent());
        g.MapPost("/{id:guid}/pause", async (Guid id, SessionService s, CancellationToken ct) => Results.Ok(await s.PauseAsync(id, ct)));
        g.MapPost("/{id:guid}/resume", async (Guid id, SessionService s, CancellationToken ct) => Results.Ok(await s.ResumeAsync(id, ct)));
        g.MapPost("/{id:guid}/finish", async (Guid id, FinishSessionInput? input, SessionService s, CancellationToken ct) =>
            Results.Ok(await s.FinishAsync(id, input ?? new FinishSessionInput(null), ct)));

        g.MapGet("", async (DateOnly from, DateOnly to, SessionService s, CancellationToken ct) =>
            Results.Ok(await s.ListAsync(from, to, ct)));
        g.MapPost("", async (SessionInput input, bool? force, SessionService s, CancellationToken ct) =>
        {
            var session = await s.CreateManualAsync(input, force ?? false, ct);
            return Results.Created($"/api/sessions/{session.Id}", session);
        });
        g.MapPut("/{id:guid}", async (Guid id, SessionInput input, bool? force, SessionService s, CancellationToken ct) =>
            Results.Ok(await s.UpdateAsync(id, input, force ?? false, ct)));
        g.MapDelete("/{id:guid}", async (Guid id, SessionService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(id, ct);
            return Results.NoContent();
        });
    }

    private static void MapAuth(RouteGroupBuilder g)
    {
        g.MapGet("/antiforgery", (HttpContext ctx, IAntiforgery af) =>
        {
            AntiforgeryFilter.IssueToken(ctx, af);
            return Results.NoContent();
        });

        g.MapPost("/login", async (LoginRequest req, SignInManager<AppUser> signIn) =>
        {
            if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
                return Results.Problem("Email and password are required.", statusCode: 400);

            var result = await signIn.PasswordSignInAsync(req.Email.Trim(), req.Password, isPersistent: true, lockoutOnFailure: true);
            if (result.IsLockedOut)
                return Results.Problem("Too many failed attempts. Try again in 15 minutes.", statusCode: 429);
            if (!result.Succeeded)
                return Results.Problem("Email or password is incorrect.", statusCode: 401);

            return Results.NoContent();
        }).RequireRateLimiting(RateLimits.Login);

        g.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        }).RequireAuthorization();

        g.MapGet("/me", (ICurrentUser user, HttpContext ctx, IConfiguration config) =>
            Results.Ok(new MeResponse(user.UserId, ctx.User.Identity?.Name ?? "", AutoLogin.IsEnabled(config)))).RequireAuthorization();
    }

    private static void MapPlan(RouteGroupBuilder g)
    {
        g.MapGet("/day", async (DateOnly? date, PlanService plan, UserContext me, CancellationToken ct) =>
            Results.Ok(await plan.GetDayAsync(date ?? await me.TodayAsync(ct), ct)));

        g.MapGet("/week", async (DateOnly? start, PlanService plan, UserContext me, CancellationToken ct) =>
            Results.Ok(await plan.GetWeekAsync(start ?? await me.TodayAsync(ct), ct)));

        g.MapGet("/settings", async (SettingsService s, CancellationToken ct) => Results.Ok(await s.GetAsync(ct)));
        g.MapPut("/settings", async (SettingsDto input, SettingsService s, CancellationToken ct) =>
            Results.Ok(await s.UpdateAsync(input, ct)));
    }

    private static void MapAreas(RouteGroupBuilder g)
    {
        g.MapGet("", async (AreaService s, CancellationToken ct) => Results.Ok(await s.ListAsync(ct)));
        g.MapPost("", async (AreaInput input, AreaService s, CancellationToken ct) =>
        {
            var area = await s.CreateAsync(input, ct);
            return Results.Created($"/api/areas/{area.Id}", area);
        });
        g.MapPut("/{id:guid}", async (Guid id, AreaInput input, AreaService s, CancellationToken ct) =>
            Results.Ok(await s.UpdateAsync(id, input, ct)));
        g.MapDelete("/{id:guid}", async (Guid id, AreaService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(id, ct);
            return Results.NoContent();
        });
    }

    private static void MapHabits(RouteGroupBuilder g)
    {
        g.MapGet("", async (bool? includeArchived, HabitService s, CancellationToken ct) =>
            Results.Ok(await s.ListAsync(includeArchived ?? false, ct)));
        g.MapGet("/{id:guid}", async (Guid id, HabitService s, CancellationToken ct) => Results.Ok(await s.GetAsync(id, ct)));
        g.MapPost("", async (CreateHabitInput input, HabitService s, CancellationToken ct) =>
        {
            var habit = await s.CreateAsync(input, ct);
            return Results.Created($"/api/habits/{habit.Id}", habit);
        });
        g.MapPut("/{id:guid}", async (Guid id, HabitInput input, HabitService s, CancellationToken ct) =>
            Results.Ok(await s.UpdateAsync(id, input, ct)));
        g.MapDelete("/{id:guid}", async (Guid id, HabitService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(id, ct);
            return Results.NoContent();
        });
        g.MapPost("/{id:guid}/schedule", async (Guid id, ScheduleInput input, HabitService s, CancellationToken ct) =>
            Results.Ok(await s.AddScheduleAsync(id, input, ct)));
        g.MapPut("/{id:guid}/entries/{date}", async (Guid id, DateOnly date, EntryInput input, HabitService s, CancellationToken ct) =>
            Results.Ok(await s.SetEntryAsync(id, date, input, ct)));
        g.MapDelete("/{id:guid}/entries/{date}", async (Guid id, DateOnly date, HabitService s, CancellationToken ct) =>
        {
            await s.ClearEntryAsync(id, date, ct);
            return Results.NoContent();
        });
    }

    private static void MapTasks(RouteGroupBuilder g)
    {
        g.MapGet("", async (DateOnly? from, DateOnly? to, TaskService s, CancellationToken ct) =>
            Results.Ok(await s.ListAsync(from, to, ct)));
        g.MapPost("", async (TaskInput input, TaskService s, CancellationToken ct) =>
        {
            var task = await s.CreateAsync(input, ct);
            return Results.Created($"/api/tasks/{task.Id}", task);
        });
        g.MapPut("/{id:guid}", async (Guid id, TaskInput input, TaskService s, CancellationToken ct) =>
            Results.Ok(await s.UpdateAsync(id, input, ct)));
        g.MapPost("/{id:guid}/move-to-today", async (Guid id, TaskService s, CancellationToken ct) =>
            Results.Ok(await s.MoveToTodayAsync(id, ct)));
        g.MapDelete("/{id:guid}", async (Guid id, TaskService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(id, ct);
            return Results.NoContent();
        });
    }
}

