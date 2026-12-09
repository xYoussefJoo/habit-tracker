using HabitTracker.Application;
using HabitTracker.Domain;
using HabitTracker.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Application.Tests;

internal sealed class FakePush : IPushSender
{
    public string? VapidPublicKey => "test-key";
    public List<(string Endpoint, PushPayload Payload)> Sent { get; } = [];
    public Dictionary<string, PushOutcome> Outcomes { get; } = [];

    public Task<PushResult> SendAsync(PushSubscription subscription, PushPayload payload, CancellationToken ct)
    {
        var outcome = Outcomes.GetValueOrDefault(subscription.Endpoint, PushOutcome.Ok);
        if (outcome == PushOutcome.Ok) Sent.Add((subscription.Endpoint, payload));
        return Task.FromResult(new PushResult(outcome, outcome == PushOutcome.Ok ? null : "boom"));
    }
}

public sealed class NotificationTests : IDisposable
{
    // Clock: Wed 2026-12-09 10:00 UTC = 12:00 Cairo. Day starts 04:00.
    private static readonly DateOnly Today = new(2026, 12, 9);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly Guid _me = Guid.NewGuid();
    private readonly FixedClock _clock = new();
    private readonly FakePush _push = new();

    public NotificationTests()
    {
        _conn.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
        _db.Users.Add(new AppUser { Id = _me, UserName = "me@test", Email = "me@test" });
        _db.UserSettings.Add(new UserSettings { UserId = _me });
        _db.PushSubscriptions.Add(new PushSubscription { Id = Guid.NewGuid(), UserId = _me, Endpoint = "https://push.example/phone", P256dh = "k", Auth = "a" });
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }

    private UserContext Ctx() => new(_db, new FixedUser(_me), _clock);
    private HabitService Habits() => new(_db, Ctx(), _clock);
    private NotificationEngine Engine() => new(_db, _push, _clock);

    private void At(int year, int month, int day, int hourUtc, int minute = 0) =>
        _clock.UtcNow = new DateTime(year, month, day, hourUtc, minute, 0, DateTimeKind.Utc);

    private async Task Settings(Action<UserSettings> change)
    {
        var s = await _db.UserSettings.SingleAsync();
        change(s);
        await _db.SaveChangesAsync();
    }

    private Task<HabitDto> Habit(string title, TimeOnly reminder, ScheduleType type = ScheduleType.Daily, WeekDays days = WeekDays.None, int? times = null) =>
        Habits().CreateAsync(new CreateHabitInput(
            new HabitInput(title, "Ten minutes", HabitKind.Check, null, null, reminder),
            new ScheduleInput(Today.AddDays(-7), type, days, times)), default);

    private Task<List<ScheduledNotification>> Rows() => _db.ScheduledNotifications.AsNoTracking().OrderBy(n => n.DueAtUtc).ToListAsync();

    // ---- Planner ----

    [Fact]
    public async Task Plans_habit_reminders_for_planned_days_in_the_next_48_hours_in_local_time()
    {
        var read = await Habit("Read", new TimeOnly(20, 0));
        await Habit("Swim", new TimeOnly(18, 0), ScheduleType.SpecificDays, WeekDays.Friday);

        await Engine().PlanUserAsync(_me, default);
        var rows = await Rows();

        // Read: today 20:00 and tomorrow 20:00 Cairo (18:00 UTC). Day after (Fri 20:00 = 58 h away) is outside the window.
        var readRows = rows.Where(r => r.DedupeKey.StartsWith($"habit:{read.Id}")).ToList();
        Assert.Equal([new DateTime(2026, 12, 9, 18, 0, 0), new DateTime(2026, 12, 10, 18, 0, 0)], readRows.Select(r => r.DueAtUtc));
        // Swim is Fridays only: Fri 18:00 Cairo = 56 h away, outside the window.
        Assert.DoesNotContain(rows, r => r.DedupeKey.Contains("Swim"));
        Assert.Equal(2, rows.Count);
    }

    [Fact]
    public async Task Reminder_before_day_start_belongs_to_the_next_calendar_day()
    {
        var late = await Habit("Journal", new TimeOnly(1, 0)); // 01:00, day starts 04:00
        await Engine().PlanUserAsync(_me, default);

        var first = (await Rows()).First(r => r.DedupeKey == $"habit:{late.Id}:2026-12-09");
        Assert.Equal(new DateTime(2026, 12, 9, 23, 0, 0), first.DueAtUtc); // Thu 01:00 Cairo
    }

    [Fact]
    public async Task Replanning_is_idempotent_and_cancels_what_is_no_longer_wanted()
    {
        var read = await Habit("Read", new TimeOnly(20, 0));
        await Engine().PlanUserAsync(_me, default);
        var again = await Engine().PlanUserAsync(_me, default);
        Assert.Equal(new PlanResult(0, 0, 0), again);

        await Habits().UpdateAsync(read.Id, new HabitInput("Read", null, HabitKind.Check, null, null, null), default); // reminder removed
        var after = await Engine().PlanUserAsync(_me, default);

        Assert.Equal(2, after.Cancelled);
        Assert.All(await Rows(), r => Assert.Equal(NotificationStatus.Cancelled, r.Status));
    }

    [Fact]
    public async Task Turning_a_type_off_plans_nothing_for_it()
    {
        await Habit("Read", new TimeOnly(20, 0));
        await Settings(s => { s.NotifyHabitReminders = false; s.PlanningNudgeAt = new TimeOnly(21, 0); s.NotifyPlanningNudge = true; });

        await Engine().PlanUserAsync(_me, default);

        Assert.All(await Rows(), r => Assert.Equal(NotificationType.PlanningNudge, r.Type));
    }

    [Fact]
    public async Task Plans_a_forgotten_timer_check_for_an_open_session()
    {
        await Settings(s => s.ForgottenTimerHours = 3);
        var session = await new SessionService(_db, Ctx(), _clock).StartAsync(new StartSessionInput(null, null, null, null), false, default);

        await Engine().PlanUserAsync(_me, default);

        var row = Assert.Single(await Rows());
        Assert.Equal(($"timer:{session.Id}", new DateTime(2026, 12, 9, 13, 0, 0)), (row.DedupeKey, row.DueAtUtc));
    }

    // ---- Dispatcher ----

    [Fact]
    public async Task Sends_due_reminders_once_and_adds_them_to_the_inbox()
    {
        await Habit("Read", new TimeOnly(20, 0));
        await Engine().PlanUserAsync(_me, default);

        At(2026, 12, 9, 18, 1);
        var first = await Engine().DispatchAsync(default);
        var second = await Engine().DispatchAsync(default);

        Assert.Equal(1, first.Sent);
        Assert.Equal(0, second.Sent);
        var (_, payload) = Assert.Single(_push.Sent);
        Assert.Equal(("Time for Read", "Ten minutes", "/day?date=2026-12-09"), (payload.Title, payload.Body, payload.Url));
        Assert.Single(await _db.InAppNotifications.ToListAsync());
    }

    [Fact]
    public async Task A_reminder_for_a_habit_already_done_or_skipped_is_cancelled_at_send_time()
    {
        var read = await Habit("Read", new TimeOnly(20, 0));
        await Engine().PlanUserAsync(_me, default);
        await Habits().SetEntryAsync(read.Id, Today, new EntryInput(EntryStatus.Skipped, null), default);

        At(2026, 12, 9, 18, 1);
        var result = await Engine().DispatchAsync(default);

        Assert.Equal(1, result.Cancelled);
        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task A_flexible_habit_reminds_until_its_weekly_target_is_met()
    {
        var sport = await Habit("Sport", new TimeOnly(20, 0), ScheduleType.TimesPerWeek, times: 1);
        await Engine().PlanUserAsync(_me, default);
        await Habits().SetEntryAsync(sport.Id, Today.AddDays(-1), new EntryInput(EntryStatus.Done, null), default); // 1 of 1 this week

        At(2026, 12, 9, 18, 1);
        Assert.Equal(1, (await Engine().DispatchAsync(default)).Cancelled);
    }

    [Fact]
    public async Task Quiet_hours_defer_then_release_as_one_combined_push()
    {
        await Settings(s => { s.QuietHoursStart = new TimeOnly(19, 0); s.QuietHoursEnd = new TimeOnly(21, 0); });
        await Habit("Read", new TimeOnly(19, 30));
        await Habit("Stretch", new TimeOnly(20, 0));
        await Engine().PlanUserAsync(_me, default);

        At(2026, 12, 9, 18, 5); // 20:05 Cairo: both due, both inside quiet hours
        var during = await Engine().DispatchAsync(default);
        Assert.Equal(2, during.Deferred);
        Assert.Empty(_push.Sent);

        At(2026, 12, 9, 19, 0); // 21:00 Cairo: quiet hours over
        var after = await Engine().DispatchAsync(default);

        Assert.Equal(2, after.Sent);
        var (_, combined) = Assert.Single(_push.Sent);
        Assert.Equal("2 reminders while you were away", combined.Title);
        Assert.Equal("/notifications", combined.Url);
        Assert.Equal(2, await _db.InAppNotifications.CountAsync()); // each one is still in the inbox
    }

    [Fact]
    public async Task Planning_nudge_is_cancelled_if_quiet_hours_run_into_the_next_day()
    {
        await Settings(s => { s.PlanningNudgeAt = new TimeOnly(22, 0); s.QuietHoursStart = new TimeOnly(21, 30); s.QuietHoursEnd = new TimeOnly(7, 0); });
        await Engine().PlanUserAsync(_me, default);

        At(2026, 12, 9, 20, 1); // 22:01 Cairo
        var result = await Engine().DispatchAsync(default);

        Assert.Equal(1, result.Cancelled);
        Assert.Contains(await Rows(), r => r.Type == NotificationType.PlanningNudge && r.Status == NotificationStatus.Cancelled);
    }

    [Fact]
    public async Task A_habit_reminder_is_cancelled_if_quiet_hours_end_after_its_day()
    {
        await Settings(s => { s.QuietHoursStart = new TimeOnly(22, 0); s.QuietHoursEnd = new TimeOnly(8, 0); }); // ends after the 04:00 day start
        await Habit("Read", new TimeOnly(23, 0));
        await Engine().PlanUserAsync(_me, default);

        At(2026, 12, 9, 21, 1); // 23:01 Cairo
        Assert.Equal(1, (await Engine().DispatchAsync(default)).Cancelled);
    }

    [Fact]
    public async Task Gone_subscriptions_are_removed_and_the_notification_still_counts_as_sent()
    {
        _push.Outcomes["https://push.example/phone"] = PushOutcome.Gone;
        await Habit("Read", new TimeOnly(20, 0));
        await Engine().PlanUserAsync(_me, default);

        At(2026, 12, 9, 18, 1);
        var result = await Engine().DispatchAsync(default);

        Assert.Equal(1, result.Sent); // in-app inbox still gets it
        Assert.Empty(await _db.PushSubscriptions.ToListAsync());
    }

    [Fact]
    public async Task Transient_failures_retry_up_to_three_times_then_fail()
    {
        _push.Outcomes["https://push.example/phone"] = PushOutcome.Failed;
        await Habit("Read", new TimeOnly(20, 0));
        await Engine().PlanUserAsync(_me, default);

        At(2026, 12, 9, 18, 1);
        Assert.Equal(1, (await Engine().DispatchAsync(default)).Retrying);
        At(2026, 12, 9, 18, 10);
        Assert.Equal(1, (await Engine().DispatchAsync(default)).Retrying);
        At(2026, 12, 9, 18, 20);
        Assert.Equal(1, (await Engine().DispatchAsync(default)).Failed);

        var sub = await _db.PushSubscriptions.AsNoTracking().SingleAsync();
        Assert.Equal(3, sub.FailureCount);
        Assert.Empty(await _db.InAppNotifications.ToListAsync());
    }

    [Fact]
    public async Task A_row_claimed_by_another_run_is_not_sent_twice()
    {
        await Habit("Read", new TimeOnly(20, 0));
        await Engine().PlanUserAsync(_me, default);
        At(2026, 12, 9, 18, 1);

        // Another dispatcher has just claimed every due row.
        await _db.ScheduledNotifications.ExecuteUpdateAsync(u => u.SetProperty(n => n.LockedUntil, _clock.UtcNow.AddMinutes(2)));

        Assert.Equal(new DispatchResult(0, 0, 0, 0, 0), await Engine().DispatchAsync(default));
        Assert.Empty(_push.Sent);
    }

    // ---- Domain helpers ----

    [Theory]
    [InlineData("22:00", "07:00", "23:30", true)]
    [InlineData("22:00", "07:00", "06:59", true)]
    [InlineData("22:00", "07:00", "07:00", false)]
    [InlineData("13:00", "15:00", "14:00", true)]
    [InlineData("13:00", "15:00", "15:30", false)]
    public void Quiet_hours_windows_including_overnight(string start, string end, string t, bool expected) =>
        Assert.Equal(expected, QuietHours.Contains(TimeOnly.Parse(start), TimeOnly.Parse(end), TimeOnly.Parse(t)));
}
