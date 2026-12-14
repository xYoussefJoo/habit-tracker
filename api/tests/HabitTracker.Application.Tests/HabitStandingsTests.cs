using HabitTracker.Application;
using HabitTracker.Domain;
using HabitTracker.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Application.Tests;

public sealed class HabitStandingsTests : IDisposable
{
    // Clock: Wed 2026-12-09 12:00 Cairo.
    private static readonly DateOnly Today = new(2026, 12, 9);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly Guid _me = Guid.NewGuid();
    private readonly FixedClock _clock = new();

    public HabitStandingsTests()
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
    private HabitService Habits() => new(_db, Ctx(), _clock);
    private InsightsService Insights() => new(_db, Ctx(), _clock);

    private Task<HabitDto> Habit(
        string title, DateOnly from, ScheduleType type = ScheduleType.Daily,
        WeekDays days = WeekDays.None, int? timesPerWeek = null, Guid? areaId = null) =>
        Habits().CreateAsync(new CreateHabitInput(
            new HabitInput(title, null, HabitKind.Check, null, areaId, null),
            new ScheduleInput(from, type, days, timesPerWeek)), default);

    private Task Done(Guid habitId, DateOnly d) =>
        Habits().SetEntryAsync(habitId, d, new EntryInput(EntryStatus.Done, null), default);

    private Task Skipped(Guid habitId, DateOnly d) =>
        Habits().SetEntryAsync(habitId, d, new EntryInput(EntryStatus.Skipped, null), default);

    private Task<SessionDto> Session(int startHour, int minutes, Guid? habitId = null, int dayOffset = 0) =>
        new SessionService(_db, Ctx(), _clock).CreateManualAsync(new SessionInput(
            new DateTime(2026, 12, 9 + dayOffset, startHour, 0, 0),
            new DateTime(2026, 12, 9 + dayOffset, startHour, 0, 0).AddMinutes(minutes),
            habitId, null, null, null), force: false, default);

    [Fact]
    public async Task Standings_rank_by_rate_and_omit_habits_with_nothing_planned()
    {
        var today = await Habit("Today done", Today.AddDays(-1));
        await Done(today.Id, Today.AddDays(-1));
        await Done(today.Id, Today);

        var strong = await Habit("Strong", Today.AddDays(-2));
        await Done(strong.Id, Today.AddDays(-2));
        await Done(strong.Id, Today.AddDays(-1));

        var steady = await Habit("Steady", Today.AddDays(-2));
        await Done(steady.Id, Today.AddDays(-2));

        await Habit("Future", Today.AddDays(3));

        var standings = await Insights().HabitStandingsAsync(3, default);

        Assert.Equal([ "Today done", "Strong", "Steady" ], standings.Habits.Select(h => h.Title));
        Assert.Equal(Today.AddDays(-2), standings.From);
        Assert.Equal(Today, standings.To);
        Assert.Equal(3, standings.RangeDays);

        var top = standings.Habits[0];
        Assert.Equal((2, 2, (int?)100), (top.Planned, top.Done, top.Rate));
    }

    [Fact]
    public async Task Skipped_days_leave_the_plan_and_bonus_checks_do_not_raise_the_rate()
    {
        var habit = await Habit("Read", Today.AddDays(-3));
        await Done(habit.Id, Today.AddDays(-3));
        await Skipped(habit.Id, Today.AddDays(-2));
        await Done(habit.Id, Today.AddDays(-1));
        await Done(habit.Id, Today.AddDays(-4)); // before the schedule existed: a bonus

        var standing = Assert.Single((await Insights().HabitStandingsAsync(4, default)).Habits);

        Assert.Equal((3, 2, (int?)67, 2), (standing.Planned, standing.Done, standing.Rate, standing.CurrentStreak));
    }

    [Fact]
    public async Task Flexible_habits_count_weekly_targets_and_report_a_zero_streak()
    {
        var area = await new AreaService(_db, Ctx()).CreateAsync(new AreaInput("Study", "#2563eb"), default);
        var habit = await Habit("Gym", Today.AddDays(-8), ScheduleType.TimesPerWeek, timesPerWeek: 3, areaId: area.Id);
        await Done(habit.Id, Today.AddDays(-5));
        await Done(habit.Id, Today.AddDays(-1));
        await Done(habit.Id, Today);

        var standing = Assert.Single((await Insights().HabitStandingsAsync(7, default)).Habits);

        Assert.True(standing.IsFlexible);
        Assert.Equal((6, 3, (int?)50, 0), (standing.Planned, standing.Done, standing.Rate, standing.CurrentStreak));
        Assert.Equal((area.Id, "#2563eb"), (standing.AreaId, standing.AreaColor));
    }

    [Fact]
    public async Task Streak_walks_back_with_today_grace_and_skips_unplanned_and_skipped_days()
    {
        var grace = await Habit("Grace", Today.AddDays(-5));
        await Done(grace.Id, Today.AddDays(-5));
        await Done(grace.Id, Today.AddDays(-3));
        await Done(grace.Id, Today.AddDays(-1));
        await Skipped(grace.Id, Today.AddDays(-2)); // skipped, does not break
        // Today has no entry yet (grace) and Today-4 is a planned day without Done: the streak breaks there.

        var includingToday = await Habit("Including today", Today.AddDays(-3));
        await Done(includingToday.Id, Today.AddDays(-3));
        await Done(includingToday.Id, Today.AddDays(-2));
        await Done(includingToday.Id, Today.AddDays(-1));
        await Done(includingToday.Id, Today);

        var standings = await Insights().HabitStandingsAsync(6, default);

        Assert.Equal(2, standings.Habits.Single(h => h.Title == "Grace").CurrentStreak);
        Assert.Equal(4, standings.Habits.Single(h => h.Title == "Including today").CurrentStreak);
    }

    [Fact]
    public async Task Focus_minutes_sum_sessions_linked_to_each_habit()
    {
        var habit = await Habit("Read", Today.AddDays(-2));
        await Session(8, 30, habit.Id, dayOffset: -1);
        await Session(9, 15, habit.Id);
        await Session(10, 20); // not linked to the habit

        var standing = Assert.Single((await Insights().HabitStandingsAsync(3, default)).Habits);

        Assert.Equal(45, standing.FocusMinutes);
    }

    [Fact]
    public async Task Archived_habits_keep_history_before_the_archive_day()
    {
        var habit = await Habit("Read", Today.AddDays(-3));
        await Done(habit.Id, Today.AddDays(-3));
        await Done(habit.Id, Today.AddDays(-2));
        await Done(habit.Id, Today.AddDays(-1));
        await Habits().UpdateAsync(habit.Id,
            new HabitInput(habit.Title, null, HabitKind.Check, null, null, null, IsArchived: true), default);

        var standing = Assert.Single((await Insights().HabitStandingsAsync(4, default)).Habits);

        Assert.Equal((3, 3, (int?)100, 3), (standing.Planned, standing.Done, standing.Rate, standing.CurrentStreak));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public async Task Invalid_ranges_are_rejected(int rangeDays) =>
        await Assert.ThrowsAsync<ValidationException>(() => Insights().HabitStandingsAsync(rangeDays, default));
}

