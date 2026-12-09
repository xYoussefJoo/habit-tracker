using System.IO.Compression;
using HabitTracker.Application;
using HabitTracker.Domain;
using HabitTracker.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Application.Tests;

public sealed class InsightsTests : IDisposable
{
    // Clock: Wed 2026-12-09 12:00 Cairo.
    private static readonly DateOnly Today = new(2026, 12, 9);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly Guid _me = Guid.NewGuid();
    private readonly FixedClock _clock = new();

    public InsightsTests()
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
    private SessionService Sessions() => new(_db, Ctx(), _clock);
    private InsightsService Insights() => new(_db, Ctx(), _clock);
    private ExportService Export() => new(_db, Ctx(), _clock);

    private Task<HabitDto> Daily(string title, DateOnly from, Guid? areaId = null) =>
        Habits().CreateAsync(new CreateHabitInput(
            new HabitInput(title, null, HabitKind.Check, null, areaId, null),
            new ScheduleInput(from, ScheduleType.Daily)), default);

    private Task Done(Guid habitId, DateOnly d) =>
        Habits().SetEntryAsync(habitId, d, new EntryInput(EntryStatus.Done, null), default);

    private Task<SessionDto> Session(int startHour, int minutes, Guid? habitId = null, Guid? areaId = null, int dayOffset = 0) =>
        Sessions().CreateManualAsync(new SessionInput(
            new DateTime(2026, 12, 9 + dayOffset, startHour, 0, 0),
            new DateTime(2026, 12, 9 + dayOffset, startHour, 0, 0).AddMinutes(minutes),
            habitId, null, areaId, null), force: false, default);

    [Fact]
    public async Task Summary_groups_focus_minutes_by_habit_with_unlinked_time_separate()
    {
        var read = await Daily("Read", Today.AddDays(-3));
        await Session(8, 30, read.Id);
        await Session(9, 15, read.Id);
        await Session(10, 20);

        var summary = await Insights().SummaryAsync(Today, Today, FocusGroupBy.Habit, default);

        Assert.Equal(65, summary.FocusMinutes);
        Assert.Equal([("Read", 45), ("No habit", 20)], summary.Groups.Select(g => (g.Label, g.Minutes)));
    }

    [Fact]
    public async Task Area_grouping_falls_back_to_the_linked_habits_area()
    {
        var area = await new AreaService(_db, Ctx()).CreateAsync(new AreaInput("Study", "#2563eb"), default);
        var habit = await Daily("Read", Today, area.Id);
        await Session(8, 40, habit.Id);              // area from habit
        await Session(9, 10, null, area.Id);         // area on the session

        var summary = await Insights().SummaryAsync(Today, Today, FocusGroupBy.Area, default);

        var g = Assert.Single(summary.Groups);
        Assert.Equal(("Study", "#2563eb", 50), (g.Label, g.Color, g.Minutes));
    }

    [Fact]
    public async Task Summary_counts_planned_vs_done_habits_and_tasks_over_the_range()
    {
        var h = await Daily("Read", Today.AddDays(-2));
        await Done(h.Id, Today.AddDays(-2));
        await Done(h.Id, Today);
        await new TaskService(_db, Ctx(), _clock).CreateAsync(new TaskInput("Write", Today, null, null), default);

        var summary = await Insights().SummaryAsync(Today.AddDays(-2), Today, FocusGroupBy.Habit, default);

        Assert.Equal(new DayTotals(Planned: 4, Done: 2, Bonus: 0), summary.Totals);
        Assert.Equal(new DayTotals(Planned: 3, Done: 2, Bonus: 0), summary.HabitTotals);
    }

    [Fact]
    public async Task Rolling_rates_use_complete_days_only_so_today_never_drags_them_down()
    {
        var h = await Daily("Read", Today.AddDays(-10));
        for (var i = 1; i <= 6; i++) await Done(h.Id, Today.AddDays(-i)); // 6 of the last 7 complete days

        var trends = await Insights().TrendsAsync(30, default);

        Assert.Equal(new RateDto(7, 7, 6), trends.Last7);    // today (not yet done) is excluded
        Assert.Equal(new RateDto(30, 10, 6), trends.Last30); // habit only existed for 10 complete days
        Assert.Equal(30, trends.Days.Count);
        Assert.Equal(Today, trends.Days[^1].Date);
    }

    [Fact]
    public async Task Trends_report_focus_minutes_per_day()
    {
        await Session(8, 25, dayOffset: -1);
        await Session(8, 50);

        var trends = await Insights().TrendsAsync(7, default);

        Assert.Equal(25, trends.Days.Single(d => d.Date == Today.AddDays(-1)).FocusMinutes);
        Assert.Equal(50, trends.Days.Single(d => d.Date == Today).FocusMinutes);
    }

    [Theory]
    [InlineData("7d", 7)]
    [InlineData("30D", 30)]
    [InlineData(null, 30)]
    public void Range_parsing(string? input, int expected) => Assert.Equal(expected, InsightsService.ParseRange(input));

    [Fact]
    public void Range_parsing_rejects_garbage() =>
        Assert.Throws<ValidationException>(() => InsightsService.ParseRange("a month"));

    // ---- Export ----

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("line1\nline2", "\"line1\nline2\"")]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData(null, "")]
    public void Csv_fields_are_escaped(string? input, string expected) => Assert.Equal(expected, ExportService.Csv(input));

    [Fact]
    public void Csv_numbers_are_not_treated_as_formulas() => Assert.Equal("-5", ExportService.Csv(-5));

    [Fact]
    public async Task Export_contains_all_user_data()
    {
        var h = await Daily("Read, slowly", Today.AddDays(-1));
        await Done(h.Id, Today);
        await Session(8, 30, h.Id);

        var data = await Export().BuildAsync(default);
        Assert.Single(data.Habits);
        Assert.Single(data.Habits[0].Entries);
        Assert.Single(data.Habits[0].Schedules);
        Assert.Single(data.Sessions);
        Assert.Single(data.Sessions[0].Segments);

        using var zip = new ZipArchive(new MemoryStream(await Export().CsvZipAsync(default)));
        Assert.Equal(
            ["areas.csv", "focus_segments.csv", "focus_sessions.csv", "habit_entries.csv", "habit_schedules.csv", "habits.csv", "tasks.csv"],
            zip.Entries.Select(e => e.Name).Order());
        using var reader = new StreamReader(zip.GetEntry("habits.csv")!.Open());
        var lines = (await reader.ReadToEndAsync()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("id,title,goal,kind", lines[0]);
        Assert.Contains("\"Read, slowly\"", lines[1]);
    }
}
