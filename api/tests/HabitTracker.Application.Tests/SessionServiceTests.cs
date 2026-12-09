using HabitTracker.Application;
using HabitTracker.Domain;
using HabitTracker.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Application.Tests;

public sealed class SessionServiceTests : IDisposable
{
    // Clock starts Wed 2026-12-09 10:00 UTC = 12:00 Cairo.
    private static readonly DateOnly Today = new(2026, 12, 9);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly Guid _me = Guid.NewGuid();
    private readonly FixedClock _clock = new();

    public SessionServiceTests()
    {
        _conn.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
        _db.Users.Add(new AppUser { Id = _me, UserName = "me@test", Email = "me@test" });
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }

    private UserContext Ctx() => new(_db, new FixedUser(_me), _clock);
    private SessionService Sessions() => new(_db, Ctx(), _clock);
    private HabitService Habits() => new(_db, Ctx(), _clock);

    private void Advance(int minutes) => _clock.UtcNow = _clock.UtcNow.AddMinutes(minutes);

    private Task<HabitDto> TimedHabit(int target = 60) =>
        Habits().CreateAsync(new CreateHabitInput(
            new HabitInput("Study", null, HabitKind.Timed, target, null, null),
            new ScheduleInput(Today.AddDays(-7), ScheduleType.Daily)), default);

    private Task<HabitEntry?> EntryOn(Guid habitId, DateOnly date) =>
        _db.HabitEntries.AsNoTracking().FirstOrDefaultAsync(e => e.HabitId == habitId && e.LocalDate == date);

    private static SessionInput Manual(int startHour, int startMin, int endHour, int endMin, Guid? habitId = null, int dayOffset = 0) =>
        new(new DateTime(2026, 12, 9 + dayOffset, startHour, startMin, 0), new DateTime(2026, 12, 9 + dayOffset, endHour, endMin, 0),
            habitId, null, null, null);

    // ---- Segments: pause/resume, duration from timestamps ----

    [Fact]
    public async Task Pause_and_resume_count_only_running_time()
    {
        var s = await Sessions().StartAsync(new StartSessionInput(null, null, null, null), false, default);
        Advance(20);
        await Sessions().PauseAsync(s.Id, default);
        Advance(10);
        var resumed = await Sessions().ResumeAsync(s.Id, default);
        Advance(15);
        var finished = await Sessions().FinishAsync(s.Id, new FinishSessionInput("Good focus"), default);

        Assert.Equal(1200, resumed.ClosedSeconds);
        Assert.NotNull(resumed.OpenSegmentStartedAt);
        Assert.Equal(35 * 60, finished.DurationSeconds);
        Assert.Equal(SessionState.Finished, finished.State);
        Assert.Equal("Good focus", finished.Note);
        Assert.Null(await Sessions().ActiveAsync(default));
    }

    [Fact]
    public async Task Pausing_a_paused_session_is_a_conflict()
    {
        var s = await Sessions().StartAsync(new StartSessionInput(null, null, null, null), false, default);
        await Sessions().PauseAsync(s.Id, default);
        await Assert.ThrowsAsync<ConflictException>(() => Sessions().PauseAsync(s.Id, default));
    }

    // ---- Rule 5: one open session ----

    [Fact]
    public async Task Rule5_starting_while_one_is_open_asks_first_then_finishes_the_old_one()
    {
        var first = await Sessions().StartAsync(new StartSessionInput(null, null, null, null), false, default);
        Advance(10);

        var conflict = await Assert.ThrowsAsync<ConflictException>(() =>
            Sessions().StartAsync(new StartSessionInput(null, null, null, null), false, default));
        Assert.Equal(SessionService.SessionOpenCode, conflict.Code);
        Assert.Equal(first.Id, conflict.Extra["activeSessionId"]);

        var second = await Sessions().StartAsync(new StartSessionInput(null, null, null, null), finishOpen: true, default);
        var all = await Sessions().ListAsync(Today, Today, default);

        Assert.Equal(second.Id, (await Sessions().ActiveAsync(default))!.Id);
        Assert.Equal(SessionState.Finished, all.Single(s => s.Id == first.Id).State);
        Assert.Equal(600, all.Single(s => s.Id == first.Id).DurationSeconds);
    }

    // ---- Rule 6: local date of the start time, with day start ----

    [Fact]
    public async Task Rule6_a_session_started_before_day_start_belongs_to_the_previous_day()
    {
        _clock.UtcNow = new DateTime(2026, 12, 9, 0, 30, 0, DateTimeKind.Utc); // 02:30 Cairo, before 04:00
        var s = await Sessions().StartAsync(new StartSessionInput(null, null, null, null), false, default);
        Assert.Equal(new DateOnly(2026, 12, 8), s.LocalDate);
    }

    // ---- Rule 4: auto-complete and revert ----

    [Fact]
    public async Task Rule4_finished_sessions_reaching_the_target_complete_the_timed_habit()
    {
        var habit = await TimedHabit(60);
        var s1 = await Sessions().StartAsync(new StartSessionInput(habit.Id, null, null, null), false, default);
        Advance(40);
        await Sessions().FinishAsync(s1.Id, new FinishSessionInput(null), default);
        Assert.Null(await EntryOn(habit.Id, Today));

        var s2 = await Sessions().StartAsync(new StartSessionInput(habit.Id, null, null, null), false, default);
        Advance(20);
        await Sessions().FinishAsync(s2.Id, new FinishSessionInput(null), default);

        var entry = await EntryOn(habit.Id, Today);
        Assert.Equal(EntryStatus.Done, entry!.Status);
        Assert.Equal(EntrySource.FocusSession, entry.Source);
    }

    [Fact]
    public async Task Rule4_deleting_or_shortening_below_target_reverts_only_session_made_entries()
    {
        var habit = await TimedHabit(60);
        var manual = await Sessions().CreateManualAsync(Manual(8, 0, 9, 0, habit.Id), false, default);
        Assert.Equal(EntrySource.FocusSession, (await EntryOn(habit.Id, Today))!.Source);

        await Sessions().UpdateAsync(manual.Id, Manual(8, 0, 8, 30, habit.Id), false, default);
        Assert.Null(await EntryOn(habit.Id, Today));

        // A manual Done is never reverted.
        await Habits().SetEntryAsync(habit.Id, Today, new EntryInput(EntryStatus.Done, null), default);
        await Sessions().DeleteAsync(manual.Id, default);
        Assert.Equal(EntrySource.Manual, (await EntryOn(habit.Id, Today))!.Source);
    }

    [Fact]
    public async Task Rule4_moving_a_session_to_another_habit_recomputes_both()
    {
        var a = await TimedHabit(30);
        var b = await Habits().CreateAsync(new CreateHabitInput(
            new HabitInput("Read", null, HabitKind.Timed, 30, null, null),
            new ScheduleInput(Today.AddDays(-7), ScheduleType.Daily)), default);
        var s = await Sessions().CreateManualAsync(Manual(8, 0, 8, 45, a.Id), false, default);

        await Sessions().UpdateAsync(s.Id, Manual(8, 0, 8, 45, b.Id), false, default);

        Assert.Null(await EntryOn(a.Id, Today));
        Assert.Equal(EntryStatus.Done, (await EntryOn(b.Id, Today))!.Status);
    }

    // ---- Rule 7: validation and overlap ----

    [Fact]
    public async Task Rule7_end_must_be_after_start_and_not_in_the_future()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Sessions().CreateManualAsync(Manual(9, 0, 8, 0), false, default));
        await Assert.ThrowsAsync<ValidationException>(() => Sessions().CreateManualAsync(Manual(11, 0, 13, 0), false, default)); // now is 12:00 local
    }

    [Fact]
    public async Task Rule7_overlap_warns_and_force_overrides()
    {
        await Sessions().CreateManualAsync(Manual(8, 0, 9, 0), false, default);

        var conflict = await Assert.ThrowsAsync<ConflictException>(() =>
            Sessions().CreateManualAsync(Manual(8, 30, 9, 30), false, default));
        Assert.Equal(SessionService.OverlapCode, conflict.Code);

        var forced = await Sessions().CreateManualAsync(Manual(8, 30, 9, 30), force: true, default);
        Assert.True(forced.IsManual);
        Assert.Equal(2, (await Sessions().ListAsync(Today, Today, default)).Count);
    }

    [Fact]
    public async Task Rule7_manual_times_are_read_in_the_users_time_zone()
    {
        var s = await Sessions().CreateManualAsync(Manual(8, 0, 9, 0), false, default);
        Assert.Equal(new DateTime(2026, 12, 9, 6, 0, 0, DateTimeKind.Utc), s.StartedAt); // Cairo is UTC+2
        Assert.Equal(new DateTime(2026, 12, 9, 8, 0, 0), s.StartedAtLocal);
    }

    [Fact]
    public async Task A_session_cannot_link_both_a_habit_and_a_task()
    {
        var habit = await TimedHabit();
        var task = await new TaskService(_db, Ctx(), _clock).CreateAsync(new TaskInput("Write", Today, null, null), default);
        await Assert.ThrowsAsync<ValidationException>(() =>
            Sessions().StartAsync(new StartSessionInput(habit.Id, task.Id, null, null), false, default));
    }
}
