using HabitTracker.Application;
using HabitTracker.Domain;
using HabitTracker.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Application.Tests;

internal sealed class FixedUser(Guid id) : ICurrentUser
{
    public Guid UserId { get; } = id;
}

internal sealed class FixedClock : IClock
{
    // 10:00 UTC = 12:00 in Cairo, Wednesday 2026-12-09.
    public DateTime UtcNow { get; set; } = new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
}

/// <summary>Real EF Core model on in-memory SQLite, one fresh database per test.</summary>
public sealed class ServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly Guid _me = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
    private readonly FixedClock _clock = new();

    public ServiceTests()
    {
        _conn.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
        _db.Users.AddRange(
            new AppUser { Id = _me, UserName = "me@test", Email = "me@test" },
            new AppUser { Id = _other, UserName = "other@test", Email = "other@test" });
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }

    private UserContext Ctx(Guid? user = null) => new(_db, new FixedUser(user ?? _me), _clock);
    private HabitService Habits(Guid? user = null) => new(_db, Ctx(user), _clock);
    private TaskService Tasks(Guid? user = null) => new(_db, Ctx(user), _clock);
    private SessionService Sessions() => new(_db, Ctx(), _clock);
    private PlanService Plan() => new(_db, Ctx(), Sessions(), _clock);

    private Task<HabitDto> CreateDailyHabit(string title = "Read", DateOnly? from = null, Guid? user = null) =>
        Habits(user).CreateAsync(new CreateHabitInput(
            new HabitInput(title, null, HabitKind.Check, null, null, null),
            new ScheduleInput(from ?? Today.AddDays(-7), ScheduleType.Daily)), default);

    // ---- Rule 9: open tasks from earlier days stay put, shown on Today only ----

    [Fact]
    public async Task Rule9_open_past_tasks_show_on_today_and_are_not_moved_automatically()
    {
        var old = await Tasks().CreateAsync(new TaskInput("Old open", Today.AddDays(-2), null, null), default);
        await Tasks().CreateAsync(new TaskInput("Old done", Today.AddDays(-2), null, null, TaskState.Done), default);

        var today = await Plan().GetDayAsync(Today, default);
        var pastDay = await Plan().GetDayAsync(Today.AddDays(-2), default);

        Assert.Equal([old.Id], today.StillOpenFromEarlier.Select(t => t.Id));
        Assert.Empty(pastDay.StillOpenFromEarlier);
        Assert.Equal(2, pastDay.Tasks.Count); // still on its own day
    }

    [Fact]
    public async Task Rule9_move_to_today_changes_only_that_task()
    {
        var old = await Tasks().CreateAsync(new TaskInput("Old open", Today.AddDays(-3), null, null), default);

        var moved = await Tasks().MoveToTodayAsync(old.Id, default);
        var day = await Plan().GetDayAsync(Today, default);

        Assert.Equal(Today, moved.LocalDate);
        Assert.Empty(day.StillOpenFromEarlier);
        Assert.Single(day.Tasks);
    }

    // ---- Rule 10: past is editable, future is plannable ----

    [Fact]
    public async Task Rule10_can_edit_past_entries_and_plan_future_tasks_but_not_complete_future_habits()
    {
        var habit = await CreateDailyHabit();

        var past = await Habits().SetEntryAsync(habit.Id, Today.AddDays(-5), new EntryInput(EntryStatus.Done, null), default);
        var futureTask = await Tasks().CreateAsync(new TaskInput("Next week", Today.AddDays(7), null, null), default);

        Assert.Equal(EntryStatus.Done, past.Status);
        Assert.Equal(Today.AddDays(7), futureTask.LocalDate);
        await Assert.ThrowsAsync<ValidationException>(() =>
            Habits().SetEntryAsync(habit.Id, Today.AddDays(1), new EntryInput(EntryStatus.Done, null), default));
    }

    // ---- Rules 2 + 3 end to end through the day view ----

    [Fact]
    public async Task Day_view_counts_done_skipped_and_bonus()
    {
        var read = await CreateDailyHabit("Read");
        var sport = await CreateDailyHabit("Sport");
        var mondaysOnly = await Habits().CreateAsync(new CreateHabitInput(
            new HabitInput("Swim", null, HabitKind.Check, null, null, null),
            new ScheduleInput(Today.AddDays(-7), ScheduleType.SpecificDays, WeekDays.Monday)), default);

        await Habits().SetEntryAsync(read.Id, Today, new EntryInput(EntryStatus.Done, null), default);
        await Habits().SetEntryAsync(sport.Id, Today, new EntryInput(EntryStatus.Skipped, "Rest day"), default);
        await Habits().SetEntryAsync(mondaysOnly.Id, Today, new EntryInput(EntryStatus.Done, null), default);

        var day = await Plan().GetDayAsync(Today, default);

        Assert.Equal(new DayTotals(Planned: 1, Done: 1, Bonus: 1), day.Totals);
        Assert.Equal(3, day.Habits.Count);
        Assert.False(day.Habits.Single(h => h.Habit.Id == mondaysOnly.Id).IsPlanned);
    }

    // ---- Rule 8: archive keeps history ----

    [Fact]
    public async Task Rule8_archiving_hides_from_today_but_keeps_past_entries()
    {
        var habit = await CreateDailyHabit();
        await Habits().SetEntryAsync(habit.Id, Today.AddDays(-1), new EntryInput(EntryStatus.Done, null), default);

        await Habits().UpdateAsync(habit.Id, new HabitInput("Read", null, HabitKind.Check, null, null, null, IsArchived: true), default);

        var today = await Plan().GetDayAsync(Today, default);
        var yesterday = await Plan().GetDayAsync(Today.AddDays(-1), default);

        Assert.Empty(today.Habits);
        Assert.Equal(new DayTotals(1, 1, 0), yesterday.Totals);
        Assert.Empty(await Habits().ListAsync(includeArchived: false, default));
        Assert.Single(await Habits().ListAsync(includeArchived: true, default));
    }

    // ---- Schedule versioning through the service ----

    [Fact]
    public async Task New_schedule_version_applies_from_its_date_only()
    {
        var habit = await CreateDailyHabit(from: Today.AddDays(-7));
        await Habits().AddScheduleAsync(habit.Id,
            new ScheduleInput(Today, ScheduleType.SpecificDays, WeekDays.Friday), default);

        var yesterday = await Plan().GetDayAsync(Today.AddDays(-1), default);
        var today = await Plan().GetDayAsync(Today, default);

        Assert.True(yesterday.Habits.Single().IsPlanned);
        Assert.False(today.Habits.Single().IsPlanned); // Wednesday, new schedule is Friday only
    }

    [Fact]
    public async Task Adding_a_schedule_on_the_same_date_replaces_it()
    {
        var habit = await CreateDailyHabit(from: Today);
        var updated = await Habits().AddScheduleAsync(habit.Id,
            new ScheduleInput(Today, ScheduleType.TimesPerWeek, TimesPerWeek: 3), default);

        Assert.Equal(ScheduleType.TimesPerWeek, updated.CurrentSchedule!.Type);
        Assert.Equal(1, await _db.HabitSchedules.CountAsync());
    }

    // ---- Every query is scoped to the signed-in user ----

    [Fact]
    public async Task Users_cannot_see_or_change_each_others_data()
    {
        var mine = await CreateDailyHabit();
        var theirs = await CreateDailyHabit("Theirs", user: _other);

        Assert.Single(await Habits().ListAsync(false, default));
        await Assert.ThrowsAsync<NotFoundException>(() => Habits().GetAsync(theirs.Id, default));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            Habits().SetEntryAsync(theirs.Id, Today, new EntryInput(EntryStatus.Done, null), default));
        Assert.Equal(mine.Id, (await Habits().ListAsync(false, default)).Single().Id);
    }

    [Fact]
    public async Task Deleting_an_area_keeps_its_habits_and_tasks_without_the_area()
    {
        var areas = new AreaService(_db, Ctx());
        var area = await areas.CreateAsync(new AreaInput("Study", "#2563eb"), default);
        var habit = await Habits().CreateAsync(new CreateHabitInput(
            new HabitInput("Read", null, HabitKind.Check, null, area.Id, null),
            new ScheduleInput(Today, ScheduleType.Daily)), default);
        var task = await Tasks().CreateAsync(new TaskInput("Chapter 3", Today, area.Id, 30), default);

        await areas.DeleteAsync(area.Id, default);
        _db.ChangeTracker.Clear();

        Assert.Null((await Habits().GetAsync(habit.Id, default)).AreaId);
        Assert.Null((await Tasks().ListAsync(null, null, default)).Single(t => t.Id == task.Id).AreaId);
    }

    // ---- Validation ----

    [Fact]
    public async Task Timed_habit_requires_target_minutes()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Habits().CreateAsync(new CreateHabitInput(
            new HabitInput("Study", null, HabitKind.Timed, null, null, null),
            new ScheduleInput(Today, ScheduleType.Daily)), default));
    }
}

