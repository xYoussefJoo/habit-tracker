namespace HabitTracker.Domain;

/// <summary>Turns a UTC instant into the user's "local date", respecting the day-start setting.</summary>
public static class LocalDay
{
    public static DateOnly For(DateTime utc, TimeZoneInfo zone, TimeOnly dayStartsAt)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
        return DateOnly.FromDateTime(local - dayStartsAt.ToTimeSpan());
    }

    /// <summary>
    /// UTC instant of a wall-clock time on a habit day. With a 04:00 day start, "01:00 on Monday's day"
    /// is Tuesday 01:00 on the calendar.
    /// </summary>
    public static DateTime ToUtc(DateOnly habitDay, TimeOnly time, TimeZoneInfo zone, TimeOnly dayStartsAt)
    {
        var calendarDay = time < dayStartsAt ? habitDay.AddDays(1) : habitDay;
        return ConvertLocal(calendarDay.ToDateTime(time), zone);
    }

    /// <summary>UTC instant the habit day starts (its end is the next day's start).</summary>
    public static DateTime StartUtc(DateOnly habitDay, TimeZoneInfo zone, TimeOnly dayStartsAt) =>
        ConvertLocal(habitDay.ToDateTime(dayStartsAt), zone);

    /// <summary>Local wall time → UTC; a time skipped by a clock change moves forward an hour.</summary>
    public static DateTime ConvertLocal(DateTime local, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(unspecified)) unspecified = unspecified.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, zone);
    }

    public static DateOnly WeekStart(DateOnly date, DayOfWeek weekStartsOn)
    {
        var diff = ((int)date.DayOfWeek - (int)weekStartsOn + 7) % 7;
        return date.AddDays(-diff);
    }
}

public static class ScheduleRules
{
    /// <summary>The schedule version in effect on a date, or null if the habit had no schedule yet.</summary>
    public static HabitSchedule? EffectiveOn(IEnumerable<HabitSchedule> schedules, DateOnly date) =>
        schedules.Where(s => s.EffectiveFrom <= date).MaxBy(s => s.EffectiveFrom);

    /// <summary>Archived habits stay planned on days before they were archived (rule 8).</summary>
    public static bool IsActiveOn(Habit habit, DateOnly date) =>
        !habit.IsArchived || (habit.ArchivedOn is { } archivedOn && date < archivedOn);

    /// <summary>
    /// Rule 1: planned on a specific day. TimesPerWeek habits are never planned on a day;
    /// they're tracked in the weekly strip instead.
    /// </summary>
    public static bool IsPlannedOn(Habit habit, DateOnly date, WeekDays workDays)
    {
        if (!IsActiveOn(habit, date)) return false;

        var schedule = EffectiveOn(habit.Schedules, date);
        if (schedule is null) return false;

        return schedule.Type switch
        {
            ScheduleType.Daily => true,
            ScheduleType.Weekdays => workDays.Contains(date.DayOfWeek),
            ScheduleType.SpecificDays => schedule.Days.Contains(date.DayOfWeek),
            ScheduleType.TimesPerWeek => false,
            _ => false,
        };
    }

    /// <summary>The weekly target for a flexible habit in the week starting on weekStart, or null if it isn't flexible then.</summary>
    public static int? WeeklyTarget(Habit habit, DateOnly weekStart)
    {
        // The schedule in effect at the end of the week decides, so a change mid-week applies to that week.
        var weekEnd = weekStart.AddDays(6);
        if (!IsActiveOn(habit, weekStart)) return null;

        var schedule = EffectiveOn(habit.Schedules, weekEnd);
        return schedule is { Type: ScheduleType.TimesPerWeek } ? schedule.TimesPerWeek : null;
    }
}

public sealed record DayTotals(int Planned, int Done, int Bonus);

public static class DayPlan
{
    /// <summary>
    /// Rules 2 and 3: count planned vs. done for one day.
    /// Skipped items leave the planned count. Done on an unplanned day is a bonus.
    /// Flexible (TimesPerWeek) habits count only in the weekly strip, not here.
    /// </summary>
    public static DayTotals Totals(
        DateOnly date,
        IEnumerable<Habit> habits,
        IEnumerable<PlannedTask> tasks,
        WeekDays workDays)
    {
        int planned = 0, done = 0, bonus = 0;

        foreach (var habit in habits)
        {
            var entry = habit.Entries.FirstOrDefault(e => e.LocalDate == date);
            var isFlexible = ScheduleRules.EffectiveOn(habit.Schedules, date)?.Type == ScheduleType.TimesPerWeek;
            if (isFlexible) continue;

            if (ScheduleRules.IsPlannedOn(habit, date, workDays))
            {
                if (entry?.Status == EntryStatus.Skipped) continue;
                planned++;
                if (entry?.Status == EntryStatus.Done) done++;
            }
            else if (entry?.Status == EntryStatus.Done)
            {
                bonus++;
            }
        }

        foreach (var task in tasks.Where(t => t.LocalDate == date))
        {
            planned++;
            if (task.Status == TaskState.Done) done++;
        }

        return new DayTotals(planned, done, bonus);
    }

    /// <summary>Done entries for a flexible habit inside one week ("1 of 3 this week").</summary>
    public static int WeeklyDone(Habit habit, DateOnly weekStart) =>
        habit.Entries.Count(e =>
            e.Status == EntryStatus.Done && e.LocalDate >= weekStart && e.LocalDate <= weekStart.AddDays(6));
}

public static class SessionMath
{
    /// <summary>Duration is the sum of segments from server timestamps; an open segment runs until now.</summary>
    public static TimeSpan Duration(IEnumerable<FocusSegment> segments, DateTime nowUtc) =>
        segments.Aggregate(TimeSpan.Zero, (sum, s) =>
        {
            var end = s.EndedAt ?? nowUtc;
            return end > s.StartedAt ? sum + (end - s.StartedAt) : sum;
        });

    /// <summary>Closed segments only (the client adds the running part itself, from OpenSegmentStartedAt).</summary>
    public static TimeSpan ClosedDuration(IEnumerable<FocusSegment> segments) =>
        segments.Where(s => s.EndedAt is not null)
            .Aggregate(TimeSpan.Zero, (sum, s) => s.EndedAt > s.StartedAt ? sum + (s.EndedAt.Value - s.StartedAt) : sum);

    /// <summary>Rule 7: two time ranges overlap; an open session counts as running until now.</summary>
    public static bool Overlaps(DateTime startA, DateTime endA, DateTime startB, DateTime? endB, DateTime nowUtc) =>
        startA < (endB ?? nowUtc) && startB < endA;
}

public enum AutoCompleteAction { None, MarkDone, Revert }

public static class AutoComplete
{
    /// <summary>
    /// Rule 4: a Timed habit is completed by focus sessions once that day's finished minutes reach the target.
    /// Only entries the sessions created (Source = FocusSession) are ever reverted; a manual Done is left alone.
    /// A manual "rest day" is upgraded to Done when the target is reached anyway.
    /// </summary>
    public static AutoCompleteAction Decide(Habit habit, TimeSpan finishedFocus, HabitEntry? entry)
    {
        if (habit.Kind != HabitKind.Timed || habit.TargetMinutes is not > 0) return AutoCompleteAction.None;
        var reached = finishedFocus >= TimeSpan.FromMinutes(habit.TargetMinutes.Value);

        if (reached)
            return entry is null || entry.Status == EntryStatus.Skipped ? AutoCompleteAction.MarkDone : AutoCompleteAction.None;

        return entry is { Status: EntryStatus.Done, Source: EntrySource.FocusSession }
            ? AutoCompleteAction.Revert
            : AutoCompleteAction.None;
    }
}

public static class QuietHours
{
    /// <summary>Whether a local time is inside quiet hours. Supports windows across midnight (22:00–07:00).</summary>
    public static bool Contains(TimeOnly start, TimeOnly end, TimeOnly t) =>
        start == end ? false
        : start < end ? t >= start && t < end
        : t >= start || t < end;

    /// <summary>The local date-time when the quiet window containing localNow ends.</summary>
    public static DateTime EndAfter(DateTime localNow, TimeOnly start, TimeOnly end)
    {
        var todayEnd = DateOnly.FromDateTime(localNow).ToDateTime(end);
        return todayEnd > localNow ? todayEnd : todayEnd.AddDays(1);
    }
}

/// <summary>Rule 10: past dates are editable, future dates are plannable but can't be completed yet.</summary>
public static class DatePolicy
{
    public static bool CanRecordEntry(DateOnly date, DateOnly today) => date <= today;
}
