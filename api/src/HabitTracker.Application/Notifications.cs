using System.Text.Json;
using HabitTracker.Domain;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Application;

// ---------- Push transport (implemented in Infrastructure) ----------

public enum PushOutcome { Ok, Gone, Failed }

public sealed record PushResult(PushOutcome Outcome, string? Error = null);

/// <summary>What the service worker receives. Tag lets the OS replace instead of stack duplicates.</summary>
public sealed record PushPayload(string Title, string Body, string Url, string Tag);

public interface IPushSender
{
    /// <summary>Null when VAPID keys are not configured (push disabled; in-app inbox still works).</summary>
    string? VapidPublicKey { get; }

    Task<PushResult> SendAsync(PushSubscription subscription, PushPayload payload, CancellationToken ct);
}

/// <summary>Stored in ScheduledNotification.PayloadJson. Text is composed at send time so it is never stale.</summary>
public sealed record NotificationRef(Guid? HabitId = null, DateOnly? Date = null, Guid? SessionId = null);

public sealed record PlanResult(int Added, int Updated, int Cancelled);
public sealed record DispatchResult(int Sent, int Cancelled, int Deferred, int Retrying, int Failed);

// ---------- Planner + dispatcher (run for every user; no signed-in user needed) ----------

public sealed class NotificationEngine(IAppDbContext db, IPushSender push, IClock clock)
{
    public static readonly TimeSpan Window = TimeSpan.FromHours(48);
    public static readonly TimeOnly WeeklySummaryAt = new(9, 0);
    private static readonly TimeSpan ClaimFor = TimeSpan.FromMinutes(2);
    private const int MaxAttempts = 3;

    // ===== Planner =====

    public async Task<PlanResult> PlanAllAsync(CancellationToken ct)
    {
        var users = await db.UserSettings.Select(s => s.UserId).ToListAsync(ct);
        var total = new PlanResult(0, 0, 0);
        foreach (var u in users)
        {
            var r = await PlanUserAsync(u, ct);
            total = new PlanResult(total.Added + r.Added, total.Updated + r.Updated, total.Cancelled + r.Cancelled);
        }
        return total;
    }

    /// <summary>
    /// Creates ScheduledNotification rows for the next 48 hours. Safe to re-run: rows are matched by DedupeKey,
    /// sent rows are never touched, and future pending rows that are no longer wanted are cancelled.
    /// </summary>
    public async Task<PlanResult> PlanUserAsync(Guid userId, CancellationToken ct)
    {
        var s = await SettingsFor(userId, ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(s.TimeZone);
        var now = clock.UtcNow;
        var until = now + Window;
        var today = LocalDay.For(now, zone, s.DayStartsAt);
        var days = Enumerable.Range(0, 3).Select(i => today.AddDays(i)).ToList();
        var desired = new Dictionary<string, ScheduledNotification>();

        void Want(NotificationType type, string key, DateTime dueUtc, NotificationRef r)
        {
            if (dueUtc <= now || dueUtc > until) return;
            desired[key] = new ScheduledNotification
            {
                Id = Guid.NewGuid(), UserId = userId, Type = type, DedupeKey = key, DueAtUtc = dueUtc,
                PayloadJson = JsonSerializer.Serialize(r), Status = NotificationStatus.Pending,
            };
        }

        if (s.NotifyHabitReminders)
        {
            var habits = await db.Habits.AsNoTracking().Include(h => h.Schedules)
                .Where(h => h.UserId == userId && !h.IsArchived && h.ReminderTime != null).ToListAsync(ct);
            foreach (var h in habits)
            foreach (var d in days)
            {
                var schedule = ScheduleRules.EffectiveOn(h.Schedules, d);
                var flexible = schedule?.Type == ScheduleType.TimesPerWeek;
                if (schedule is null || !(flexible || ScheduleRules.IsPlannedOn(h, d, s.WorkDays))) continue;
                Want(NotificationType.HabitReminder, $"habit:{h.Id}:{d:yyyy-MM-dd}",
                    LocalDay.ToUtc(d, h.ReminderTime!.Value, zone, s.DayStartsAt), new NotificationRef(h.Id, d));
            }
        }

        foreach (var d in days)
        {
            if (s.NotifyPlanningNudge && s.PlanningNudgeAt is { } plan)
                Want(NotificationType.PlanningNudge, $"plan:{d:yyyy-MM-dd}", LocalDay.ToUtc(d, plan, zone, s.DayStartsAt), new NotificationRef(Date: d));
            if (s.NotifyDailyReview && s.DailyReviewAt is { } review)
                Want(NotificationType.DailyReview, $"review:{d:yyyy-MM-dd}", LocalDay.ToUtc(d, review, zone, s.DayStartsAt), new NotificationRef(Date: d));
            if (s.NotifyWeeklySummary && d.DayOfWeek == s.WeekStartsOn)
                Want(NotificationType.WeeklySummary, $"weekly:{d:yyyy-MM-dd}", LocalDay.ToUtc(d, WeeklySummaryAt, zone, s.DayStartsAt), new NotificationRef(Date: d));
        }

        if (s.NotifyForgottenTimer)
        {
            var open = await db.FocusSessions.AsNoTracking()
                .Where(x => x.UserId == userId && x.State != SessionState.Finished).ToListAsync(ct);
            foreach (var o in open)
                Want(NotificationType.ForgottenTimer, $"timer:{o.Id}", o.StartedAt.AddHours(s.ForgottenTimerHours), new NotificationRef(SessionId: o.Id));
        }

        // Sync with what exists.
        var keys = desired.Keys.ToList();
        var existing = await db.ScheduledNotifications
            .Where(n => n.UserId == userId && (keys.Contains(n.DedupeKey) || (n.Status == NotificationStatus.Pending && n.DueAtUtc > now)))
            .ToListAsync(ct);

        int added = 0, updated = 0, cancelled = 0;
        foreach (var row in existing.Where(r => r.Status == NotificationStatus.Pending && r.DueAtUtc > now && !desired.ContainsKey(r.DedupeKey)))
        {
            row.Status = NotificationStatus.Cancelled;
            row.Error = "No longer planned.";
            cancelled++;
        }

        var byKey = existing.ToDictionary(r => r.DedupeKey);
        foreach (var want in desired.Values)
        {
            if (!byKey.TryGetValue(want.DedupeKey, out var row))
            {
                db.ScheduledNotifications.Add(want);
                added++;
                continue;
            }
            if (row.Status is NotificationStatus.Sent or NotificationStatus.Failed) continue;
            if (row.Status == NotificationStatus.Pending && row.Deferred) continue; // held by quiet hours

            if (row.Status == NotificationStatus.Cancelled || row.DueAtUtc != want.DueAtUtc || row.PayloadJson != want.PayloadJson)
            {
                row.Status = NotificationStatus.Pending;
                row.DueAtUtc = want.DueAtUtc;
                row.PayloadJson = want.PayloadJson;
                row.Attempts = 0;
                row.Error = null;
                updated++;
            }
        }

        await db.SaveChangesAsync(ct);
        return new PlanResult(added, updated, cancelled);
    }

    // ===== Dispatcher =====

    /// <summary>
    /// Sends every due pending notification. Safe to run concurrently: each row is claimed with a
    /// conditional update, so only one run owns it. Conditions are re-checked at send time.
    /// </summary>
    public async Task<DispatchResult> DispatchAsync(CancellationToken ct, int limit = 200)
    {
        var now = clock.UtcNow;
        var candidates = await db.ScheduledNotifications
            .Where(n => n.Status == NotificationStatus.Pending && n.DueAtUtc <= now && (n.LockedUntil == null || n.LockedUntil < now))
            .OrderBy(n => n.DueAtUtc).Select(n => n.Id).Take(limit).ToListAsync(ct);

        var claimed = new List<Guid>();
        foreach (var id in candidates)
        {
            var rows = await db.ScheduledNotifications
                .Where(n => n.Id == id && n.Status == NotificationStatus.Pending && (n.LockedUntil == null || n.LockedUntil < now))
                .ExecuteUpdateAsync(u => u.SetProperty(n => n.LockedUntil, now + ClaimFor), ct);
            if (rows == 1) claimed.Add(id);
        }
        if (claimed.Count == 0) return new DispatchResult(0, 0, 0, 0, 0);

        var items = await db.ScheduledNotifications.Where(n => claimed.Contains(n.Id)).ToListAsync(ct);
        int sent = 0, cancelled = 0, deferred = 0, retrying = 0, failed = 0;

        foreach (var group in items.GroupBy(n => n.UserId))
        {
            var s = await SettingsFor(group.Key, ct);
            var zone = TimeZoneInfo.FindSystemTimeZoneById(s.TimeZone);
            var localNow = TimeZoneInfo.ConvertTimeFromUtc(now, zone);
            var toSend = new List<(ScheduledNotification Row, PushPayload Payload)>();

            foreach (var n in group.OrderBy(n => n.DueAtUtc))
            {
                var payload = await ComposeAsync(n, s, zone, now, ct);
                if (payload is null)
                {
                    Cancel(n, "No longer relevant.");
                    cancelled++;
                    continue;
                }

                if (s.QuietHoursStart is { } qs && s.QuietHoursEnd is { } qe && QuietHours.Contains(qs, qe, TimeOnly.FromDateTime(localNow)))
                {
                    var endLocal = QuietHours.EndAfter(localNow, qs, qe);
                    var endUtc = LocalDay.ConvertLocal(endLocal, zone);
                    if (!CanWaitUntil(n, endLocal, endUtc, zone, s))
                    {
                        Cancel(n, "Quiet hours ran past when it was useful.");
                        cancelled++;
                        continue;
                    }
                    n.DueAtUtc = endUtc;
                    n.Deferred = true;
                    n.LockedUntil = null;
                    deferred++;
                    continue;
                }

                toSend.Add((n, payload));
            }

            if (toSend.Count == 0) continue;
            var subs = await db.PushSubscriptions.Where(p => p.UserId == group.Key).ToListAsync(ct);

            // Several released at the end of quiet hours: one combined push, each still in the inbox.
            if (toSend.Count > 1 && toSend.Any(x => x.Row.Deferred))
            {
                var combined = new PushPayload($"{toSend.Count} reminders while you were away",
                    string.Join(" · ", toSend.Select(x => x.Payload.Title)), "/notifications", "combined");
                var ok = await DeliverAsync(subs, combined, ct);
                foreach (var (row, payload) in toSend) Tally(Finish(row, payload, ok, now));
            }
            else
            {
                foreach (var (row, payload) in toSend) Tally(Finish(row, payload, await DeliverAsync(subs, payload, ct), now));
            }
        }

        await db.SaveChangesAsync(ct);
        return new DispatchResult(sent, cancelled, deferred, retrying, failed);

        void Tally(NotificationStatus? outcome)
        {
            if (outcome == NotificationStatus.Sent) sent++;
            else if (outcome == NotificationStatus.Failed) failed++;
            else retrying++;
        }
    }

    /// <summary>
    /// Delivery to all of a user's devices. Ok if any device took it, or if there are no devices
    /// left (in-app only). 404/410 removes the subscription; other errors count against it.
    /// </summary>
    private async Task<(bool Delivered, string? Error)> DeliverAsync(List<PushSubscription> subs, PushPayload payload, CancellationToken ct)
    {
        bool anyOk = false, anyFailed = false;
        string? error = null;
        foreach (var sub in subs.ToList())
        {
            var r = await push.SendAsync(sub, payload, ct);
            switch (r.Outcome)
            {
                case PushOutcome.Ok:
                    anyOk = true;
                    sub.LastSuccessAt = clock.UtcNow;
                    sub.FailureCount = 0;
                    break;
                case PushOutcome.Gone:
                    db.PushSubscriptions.Remove(sub);
                    subs.Remove(sub);
                    break;
                default:
                    anyFailed = true;
                    sub.FailureCount++;
                    error = r.Error;
                    break;
            }
        }
        return (anyOk || !anyFailed, error);
    }

    /// <returns>Sent, Failed, or null when it will be retried.</returns>
    private NotificationStatus? Finish(ScheduledNotification n, PushPayload payload, (bool Delivered, string? Error) result, DateTime now)
    {
        n.LockedUntil = null;
        if (result.Delivered)
        {
            n.Status = NotificationStatus.Sent;
            n.SentAt = now;
            n.Error = null;
            db.InAppNotifications.Add(new InAppNotification
            {
                Id = Guid.NewGuid(), UserId = n.UserId, Title = payload.Title, Body = payload.Body, Url = payload.Url, CreatedAt = now,
            });
            return NotificationStatus.Sent;
        }

        n.Attempts++;
        n.Error = result.Error;
        if (n.Attempts >= MaxAttempts)
        {
            n.Status = NotificationStatus.Failed;
            return NotificationStatus.Failed;
        }
        n.DueAtUtc = now.AddMinutes(n.Attempts * 2); // short backoff
        return null;
    }

    private static void Cancel(ScheduledNotification n, string reason)
    {
        n.Status = NotificationStatus.Cancelled;
        n.Error = reason;
        n.LockedUntil = null;
    }

    /// <summary>Quiet-hours policy per type (see docs/decisions.md #16).</summary>
    private static bool CanWaitUntil(ScheduledNotification n, DateTime quietEndLocal, DateTime quietEndUtc, TimeZoneInfo zone, UserSettings s)
    {
        var r = Ref(n);
        return n.Type switch
        {
            // The evening nudge is only useful the same evening.
            NotificationType.PlanningNudge =>
                DateOnly.FromDateTime(quietEndLocal) == DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(n.DueAtUtc, zone)),
            // A habit reminder is useless once its day is over.
            NotificationType.HabitReminder => r.Date is { } d && quietEndUtc < LocalDay.StartUtc(d.AddDays(1), zone, s.DayStartsAt),
            _ => true,
        };
    }

    /// <summary>Builds the message from current data, or null when the notification no longer applies.</summary>
    private async Task<PushPayload?> ComposeAsync(ScheduledNotification n, UserSettings s, TimeZoneInfo zone, DateTime now, CancellationToken ct)
    {
        var r = Ref(n);
        switch (n.Type)
        {
            case NotificationType.HabitReminder:
            {
                if (!s.NotifyHabitReminders || r.HabitId is not { } hid || r.Date is not { } d) return null;
                if (now >= LocalDay.StartUtc(d.AddDays(1), zone, s.DayStartsAt)) return null; // the day is over
                var weekStart = LocalDay.WeekStart(d, s.WeekStartsOn);
                var h = await db.Habits.AsNoTracking().Include(x => x.Schedules)
                    .Include(x => x.Entries.Where(e => e.LocalDate >= weekStart && e.LocalDate <= weekStart.AddDays(6)))
                    .FirstOrDefaultAsync(x => x.Id == hid && x.UserId == n.UserId, ct);
                if (h is null || !ScheduleRules.IsActiveOn(h, d) || h.Entries.Any(e => e.LocalDate == d)) return null;

                var tag = $"habit:{h.Id}:{d:yyyy-MM-dd}";
                var url = $"/day?date={d:yyyy-MM-dd}";
                if (ScheduleRules.WeeklyTarget(h, weekStart) is { } target)
                {
                    var done = DayPlan.WeeklyDone(h, weekStart);
                    return done >= target ? null : new PushPayload(h.Title, $"{done} of {target} this week. Today could be one.", url, tag);
                }
                if (!ScheduleRules.IsPlannedOn(h, d, s.WorkDays)) return null;
                return new PushPayload($"Time for {h.Title}", h.Goal ?? "A small step still counts.", url, tag);
            }

            case NotificationType.PlanningNudge:
                return !s.NotifyPlanningNudge || r.Date is not { } pd ? null
                    : new PushPayload("Plan tomorrow?", "Two minutes now makes tomorrow easier.", $"/day?date={pd.AddDays(1):yyyy-MM-dd}", $"plan:{pd:yyyy-MM-dd}");

            case NotificationType.DailyReview:
            {
                if (!s.NotifyDailyReview || r.Date is not { } d) return null;
                var (totals, focus) = await StatsAsync(n.UserId, d, d, s, now, ct);
                var body = totals.Planned == 0 && focus == 0
                    ? "A quiet day. Rest counts too."
                    : $"{totals.Done} of {totals.Planned} planned done · {Minutes(focus)} of focus.";
                return new PushPayload("Here's your day", body, $"/day?date={d:yyyy-MM-dd}", $"review:{d:yyyy-MM-dd}");
            }

            case NotificationType.WeeklySummary:
            {
                if (!s.NotifyWeeklySummary || r.Date is not { } d) return null;
                var (totals, focus) = await StatsAsync(n.UserId, d.AddDays(-7), d.AddDays(-1), s, now, ct);
                var body = totals.Planned == 0 && focus == 0
                    ? "A fresh week starts today."
                    : $"Last week: {totals.Done} of {totals.Planned} planned habits · {Minutes(focus)} of focus.";
                return new PushPayload("Your week in review", body, "/insights", $"weekly:{d:yyyy-MM-dd}");
            }

            case NotificationType.ForgottenTimer:
            {
                if (!s.NotifyForgottenTimer || r.SessionId is not { } sid) return null;
                var session = await db.FocusSessions.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == sid && x.UserId == n.UserId && x.State != SessionState.Finished, ct);
                if (session is null) return null;
                var hours = Math.Max(1, (int)(now - session.StartedAt).TotalHours);
                return new PushPayload("Still focusing?", $"Your session started {hours} h ago. Finish or pause it when you're done.", "/focus", $"timer:{sid}");
            }

            default:
                return null;
        }
    }

    /// <summary>Habit totals (planned vs done) and focus minutes over a date range.</summary>
    private async Task<(DayTotals Totals, int FocusMinutes)> StatsAsync(Guid userId, DateOnly from, DateOnly to, UserSettings s, DateTime now, CancellationToken ct)
    {
        var habits = await db.Habits.AsNoTracking().Include(h => h.Schedules)
            .Include(h => h.Entries.Where(e => e.LocalDate >= from && e.LocalDate <= to))
            .Where(h => h.UserId == userId).ToListAsync(ct);
        var sessions = await db.FocusSessions.AsNoTracking().Include(x => x.Segments)
            .Where(x => x.UserId == userId && x.LocalDate >= from && x.LocalDate <= to).ToListAsync(ct);

        int planned = 0, done = 0, bonus = 0;
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var t = DayPlan.Totals(d, habits, [], s.WorkDays);
            planned += t.Planned; done += t.Done; bonus += t.Bonus;
        }
        var focus = sessions.Aggregate(TimeSpan.Zero, (sum, x) => sum + SessionMath.Duration(x.Segments, now));
        return (new DayTotals(planned, done, bonus), (int)focus.TotalMinutes);
    }

    private static string Minutes(int m) => m < 60 ? $"{m} min" : m % 60 == 0 ? $"{m / 60} h" : $"{m / 60} h {m % 60} min";

    private static NotificationRef Ref(ScheduledNotification n) =>
        JsonSerializer.Deserialize<NotificationRef>(n.PayloadJson) ?? new NotificationRef();

    private async Task<UserSettings> SettingsFor(Guid userId, CancellationToken ct) =>
        await db.UserSettings.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, ct) ?? new UserSettings { UserId = userId };
}

// ---------- Signed-in user: devices, test push, inbox ----------

public sealed record SubscribeInput(string Endpoint, SubscriptionKeys Keys, string? DeviceLabel);
public sealed record SubscriptionKeys(string P256dh, string Auth);
public sealed record UnsubscribeInput(string Endpoint);
public sealed record TestPushResult(int Devices, int Delivered, int Removed);
public sealed record InboxItemDto(Guid Id, string Title, string Body, string Url, DateTime CreatedAt, bool IsRead);
public sealed record InboxDto(int Unread, IReadOnlyList<InboxItemDto> Items);

public sealed class PushService(IAppDbContext db, UserContext me, IPushSender push, IClock clock)
{
    public string? VapidPublicKey => push.VapidPublicKey;

    public async Task SubscribeAsync(SubscribeInput input, string? userAgent, CancellationToken ct)
    {
        if (!Uri.TryCreate(input.Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || input.Endpoint.Length > 1000)
            throw ValidationException.For(nameof(input.Endpoint), "Endpoint must be an https URL.");
        if (string.IsNullOrWhiteSpace(input.Keys?.P256dh) || string.IsNullOrWhiteSpace(input.Keys.Auth)
            || input.Keys.P256dh.Length > 200 || input.Keys.Auth.Length > 100)
            throw ValidationException.For(nameof(input.Keys), "Subscription keys are missing.");

        // Endpoints are unique per browser; re-subscribing (or another sign-in on the same browser) takes it over.
        var sub = await db.PushSubscriptions.FirstOrDefaultAsync(p => p.Endpoint == input.Endpoint, ct);
        if (sub is null)
        {
            sub = new PushSubscription { Id = Guid.NewGuid(), Endpoint = input.Endpoint, CreatedAt = clock.UtcNow };
            db.PushSubscriptions.Add(sub);
        }
        sub.UserId = me.UserId;
        sub.P256dh = input.Keys.P256dh;
        sub.Auth = input.Keys.Auth;
        sub.DeviceLabel = Trim(input.DeviceLabel, 100);
        sub.UserAgent = Trim(userAgent, 500);
        sub.FailureCount = 0;
        await db.SaveChangesAsync(ct);
    }

    public async Task UnsubscribeAsync(string endpoint, CancellationToken ct)
    {
        var sub = await db.PushSubscriptions.FirstOrDefaultAsync(p => p.Endpoint == endpoint && p.UserId == me.UserId, ct);
        if (sub is null) return;
        db.PushSubscriptions.Remove(sub);
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> DeviceCountAsync(CancellationToken ct) =>
        await db.PushSubscriptions.CountAsync(p => p.UserId == me.UserId, ct);

    public async Task<TestPushResult> SendTestAsync(CancellationToken ct)
    {
        var payload = new PushPayload("Notifications are on", "This is a test. Reminders will look like this.", "/settings", "test");
        var subs = await db.PushSubscriptions.Where(p => p.UserId == me.UserId).ToListAsync(ct);
        int delivered = 0, removed = 0;
        foreach (var sub in subs)
        {
            var r = await push.SendAsync(sub, payload, ct);
            if (r.Outcome == PushOutcome.Ok) { delivered++; sub.LastSuccessAt = clock.UtcNow; sub.FailureCount = 0; }
            else if (r.Outcome == PushOutcome.Gone) { db.PushSubscriptions.Remove(sub); removed++; }
            else sub.FailureCount++;
        }
        db.InAppNotifications.Add(new InAppNotification
        {
            Id = Guid.NewGuid(), UserId = me.UserId, Title = payload.Title, Body = payload.Body, Url = payload.Url, CreatedAt = clock.UtcNow,
        });
        await db.SaveChangesAsync(ct);
        return new TestPushResult(subs.Count, delivered, removed);
    }

    public async Task<InboxDto> InboxAsync(CancellationToken ct)
    {
        var items = await db.InAppNotifications.Where(n => n.UserId == me.UserId)
            .OrderByDescending(n => n.CreatedAt).Take(50)
            .Select(n => new InboxItemDto(n.Id, n.Title, n.Body, n.Url, n.CreatedAt, n.ReadAt != null))
            .ToListAsync(ct);
        var unread = await db.InAppNotifications.CountAsync(n => n.UserId == me.UserId && n.ReadAt == null, ct);
        return new InboxDto(unread, items);
    }

    public async Task MarkReadAsync(Guid? id, CancellationToken ct)
    {
        var now = clock.UtcNow;
        await db.InAppNotifications
            .Where(n => n.UserId == me.UserId && n.ReadAt == null && (id == null || n.Id == id))
            .ExecuteUpdateAsync(u => u.SetProperty(n => n.ReadAt, now), ct);
    }

    private static string? Trim(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Length > max ? s[..max] : s.Trim();
}
