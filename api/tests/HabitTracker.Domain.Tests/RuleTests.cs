using HabitTracker.Domain;

namespace HabitTracker.Domain.Tests;

public class RuleTests
{
    // 2026-12-07 is a Monday.
    private static readonly DateOnly Mon = new(2026, 12, 7);
    private static readonly DateOnly Fri = new(2026, 12, 11);
    private static readonly WeekDays SunToThu =
        WeekDays.Sunday | WeekDays.Monday | WeekDays.Tuesday | WeekDays.Wednesday | WeekDays.Thursday;

    private static Habit HabitWith(params HabitSchedule[] schedules) => new()
    {
        Id = Guid.NewGuid(),
        Title = "Read",
        Schedules = [.. schedules],
    };

    private static HabitSchedule Sched(DateOnly from, ScheduleType type, WeekDays days = WeekDays.None, int? times = null) =>
        new() { Id = Guid.NewGuid(), EffectiveFrom = from, Type = type, Days = days, TimesPerWeek = times };

    private static HabitEntry Entry(Habit h, DateOnly d, EntryStatus s) =>
        new() { Id = Guid.NewGuid(), HabitId = h.Id, LocalDate = d, Status = s };

    // ---- Rule 1: planned on a date per its effective schedule ----

    [Fact]
    public void Rule1_daily_habit_is_planned_every_day_from_its_start()
    {
        var h = HabitWith(Sched(Mon, ScheduleType.Daily));
        Assert.True(ScheduleRules.IsPlannedOn(h, Mon, SunToThu));
        Assert.True(ScheduleRules.IsPlannedOn(h, Fri, SunToThu));
        Assert.False(ScheduleRules.IsPlannedOn(h, Mon.AddDays(-1), SunToThu));
    }

    [Fact]
    public void Rule1_weekdays_follow_the_users_work_days()
    {
        var h = HabitWith(Sched(Mon, ScheduleType.Weekdays));
        Assert.True(ScheduleRules.IsPlannedOn(h, Mon, SunToThu));
        Assert.False(ScheduleRules.IsPlannedOn(h, Fri, SunToThu));
        Assert.True(ScheduleRules.IsPlannedOn(h, Fri, WeekDays.Friday));
    }

    [Fact]
    public void Rule1_specific_days_only_on_those_days()
    {
        var h = HabitWith(Sched(Mon, ScheduleType.SpecificDays, WeekDays.Monday | WeekDays.Friday));
        Assert.True(ScheduleRules.IsPlannedOn(h, Mon, SunToThu));
        Assert.False(ScheduleRules.IsPlannedOn(h, Mon.AddDays(1), SunToThu));
        Assert.True(ScheduleRules.IsPlannedOn(h, Fri, SunToThu));
    }

    [Fact]
    public void Rule1_times_per_week_is_never_planned_on_a_day_but_has_a_weekly_target()
    {
        var h = HabitWith(Sched(Mon, ScheduleType.TimesPerWeek, times: 3));
        h.Entries.Add(Entry(h, Mon, EntryStatus.Done));
        h.Entries.Add(Entry(h, Fri, EntryStatus.Done));

        Assert.False(ScheduleRules.IsPlannedOn(h, Mon, SunToThu));
        Assert.Equal(3, ScheduleRules.WeeklyTarget(h, Mon));
        Assert.Equal(2, DayPlan.WeeklyDone(h, Mon));
    }

    [Fact]
    public void Rule1_past_days_use_the_schedule_that_was_in_effect_then()
    {
        var h = HabitWith(
            Sched(Mon, ScheduleType.Daily),
            Sched(Mon.AddDays(3), ScheduleType.SpecificDays, WeekDays.Saturday));

        Assert.True(ScheduleRules.IsPlannedOn(h, Mon.AddDays(1), SunToThu));   // Tue: old daily schedule
        Assert.False(ScheduleRules.IsPlannedOn(h, Mon.AddDays(4), SunToThu));  // Fri: new schedule, Saturday only
        Assert.True(ScheduleRules.IsPlannedOn(h, Mon.AddDays(5), SunToThu));   // Sat
    }

    // ---- Rule 2: planned vs. completed, bonus on unplanned days ----

    [Fact]
    public void Rule2_counts_planned_and_done_habits_and_tasks()
    {
        var read = HabitWith(Sched(Mon, ScheduleType.Daily));
        var sport = HabitWith(Sched(Mon, ScheduleType.Daily));
        read.Entries.Add(Entry(read, Mon, EntryStatus.Done));
        var tasks = new[]
        {
            new PlannedTask { LocalDate = Mon, Status = TaskState.Done },
            new PlannedTask { LocalDate = Mon, Status = TaskState.Open },
            new PlannedTask { LocalDate = Fri, Status = TaskState.Done },
        };

        var totals = DayPlan.Totals(Mon, [read, sport], tasks, SunToThu);

        Assert.Equal(new DayTotals(Planned: 4, Done: 2, Bonus: 0), totals);
    }

    [Fact]
    public void Rule2_done_on_an_unplanned_day_is_a_bonus_not_planned()
    {
        var h = HabitWith(Sched(Mon, ScheduleType.SpecificDays, WeekDays.Monday));
        h.Entries.Add(Entry(h, Mon.AddDays(1), EntryStatus.Done));

        var totals = DayPlan.Totals(Mon.AddDays(1), [h], [], SunToThu);

        Assert.Equal(new DayTotals(0, 0, 1), totals);
    }

    [Fact]
    public void Rule2_flexible_habits_do_not_count_in_the_day_totals()
    {
        var h = HabitWith(Sched(Mon, ScheduleType.TimesPerWeek, times: 2));
        h.Entries.Add(Entry(h, Mon, EntryStatus.Done));

        Assert.Equal(new DayTotals(0, 0, 0), DayPlan.Totals(Mon, [h], [], SunToThu));
    }

    // ---- Rule 3: Skipped removes the item from the planned count ----

    [Fact]
    public void Rule3_skipped_is_a_rest_day_not_a_miss()
    {
        var read = HabitWith(Sched(Mon, ScheduleType.Daily));
        var sport = HabitWith(Sched(Mon, ScheduleType.Daily));
        sport.Entries.Add(Entry(sport, Mon, EntryStatus.Skipped));

        var totals = DayPlan.Totals(Mon, [read, sport], [], SunToThu);

        Assert.Equal(new DayTotals(Planned: 1, Done: 0, Bonus: 0), totals);
    }

    // ---- Rule 6 helper: local date respects the day-start setting ----

    [Fact]
    public void Rule6_times_before_day_start_belong_to_the_previous_day()
    {
        var cairo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
        var dayStart = new TimeOnly(4, 0);

        // 2026-12-09 00:30 UTC = 02:30 in Cairo (UTC+2), before the 04:00 day start.
        Assert.Equal(new DateOnly(2026, 12, 8), LocalDay.For(new DateTime(2026, 12, 9, 0, 30, 0, DateTimeKind.Utc), cairo, dayStart));
        // 2026-12-09 03:00 UTC = 05:00 in Cairo.
        Assert.Equal(new DateOnly(2026, 12, 9), LocalDay.For(new DateTime(2026, 12, 9, 3, 0, 0, DateTimeKind.Utc), cairo, dayStart));
    }

    [Fact]
    public void Week_start_follows_the_setting()
    {
        var wed = new DateOnly(2026, 12, 9);
        Assert.Equal(Mon, LocalDay.WeekStart(wed, DayOfWeek.Monday));
        Assert.Equal(new DateOnly(2026, 12, 5), LocalDay.WeekStart(wed, DayOfWeek.Saturday));
        Assert.Equal(Mon, LocalDay.WeekStart(Mon, DayOfWeek.Monday));
    }

    // ---- Rule 8: archiving hides from planning but keeps history ----

    [Fact]
    public void Rule8_archived_habit_is_not_planned_from_the_archive_date_but_still_is_before_it()
    {
        var h = HabitWith(Sched(Mon, ScheduleType.Daily));
        h.IsArchived = true;
        h.ArchivedOn = Mon.AddDays(2);
        h.Entries.Add(Entry(h, Mon, EntryStatus.Done));

        Assert.True(ScheduleRules.IsPlannedOn(h, Mon, SunToThu));
        Assert.False(ScheduleRules.IsPlannedOn(h, Mon.AddDays(2), SunToThu));
        Assert.Equal(new DayTotals(1, 1, 0), DayPlan.Totals(Mon, [h], [], SunToThu));
    }

    // ---- Rule 10: past is editable, future is plannable only ----

    [Fact]
    public void Rule10_entries_allowed_for_today_and_past_not_future()
    {
        var today = new DateOnly(2026, 12, 9);
        Assert.True(DatePolicy.CanRecordEntry(today, today));
        Assert.True(DatePolicy.CanRecordEntry(today.AddDays(-30), today));
        Assert.False(DatePolicy.CanRecordEntry(today.AddDays(1), today));
    }
}
