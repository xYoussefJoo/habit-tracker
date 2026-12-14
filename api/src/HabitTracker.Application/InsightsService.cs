using HabitTracker.Domain;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Application;

public enum FocusGroupBy { Habit, Task, Area }

public sealed record FocusGroupDto(string Key, string Label, string? Color, int Minutes);

/// <summary>Totals = habits + tasks; HabitTotals = habits only (used for the "N of your last M planned habits" copy).</summary>
public sealed record SummaryDto(
    DateOnly From, DateOnly To, DayTotals Totals, DayTotals HabitTotals, int FocusMinutes,
    FocusGroupBy GroupBy, IReadOnlyList<FocusGroupDto> Groups);

public sealed record TrendDayDto(DateOnly Date, DayTotals Totals, DayTotals HabitTotals, int FocusMinutes);

/// <summary>A rolling window of complete days (it ends yesterday, so an unfinished today never drags it down).</summary>
public sealed record RateDto(int Days, int Planned, int Done);

public sealed record TrendsDto(DateOnly Today, IReadOnlyList<TrendDayDto> Days, RateDto Last7, RateDto Last30);

public sealed record HabitStandingDto(
    Guid HabitId, string Title, Guid? AreaId, string? AreaColor, bool IsFlexible,
    int Planned, int Done, int? Rate, int CurrentStreak, int FocusMinutes);

public sealed record HabitStandingsDto(DateOnly From, DateOnly To, int RangeDays, IReadOnlyList<HabitStandingDto> Habits);

public sealed class InsightsService(IAppDbContext db, UserContext me, IClock clock)
{
    private sealed record DayStat(DateOnly Date, DayTotals Totals, DayTotals HabitTotals, int FocusMinutes);

    public async Task<SummaryDto> SummaryAsync(DateOnly from, DateOnly to, FocusGroupBy groupBy, CancellationToken ct)
    {
        ValidateRange(from, to);
        var (days, sessions, habits, tasks, areas) = await LoadAsync(from, to, ct);
        var now = clock.UtcNow;

        var minutesBySession = sessions.ToDictionary(s => s.Id, s => SessionMath.Duration(s.Segments, now).TotalMinutes);
        var habitById = habits.ToDictionary(h => h.Id);
        var taskById = tasks.ToDictionary(t => t.Id);
        var areaById = areas.ToDictionary(a => a.Id);

        // Area grouping falls back to the linked habit's or task's area when the session has none.
        Guid? KeyOf(FocusSession s) => groupBy switch
        {
            FocusGroupBy.Habit => s.HabitId,
            FocusGroupBy.Task => s.TaskId,
            _ => s.AreaId
                ?? (s.HabitId is { } h && habitById.TryGetValue(h, out var hh) ? hh.AreaId : null)
                ?? (s.TaskId is { } t && taskById.TryGetValue(t, out var tt) ? tt.AreaId : null),
        };

        string LabelOf(Guid id) => groupBy switch
        {
            FocusGroupBy.Habit => habitById.TryGetValue(id, out var h) ? h.Title : "Deleted habit",
            FocusGroupBy.Task => taskById.TryGetValue(id, out var t) ? t.Title : "Task",
            _ => areaById.TryGetValue(id, out var a) ? a.Name : "Deleted area",
        };

        var groups = sessions
            .GroupBy(KeyOf)
            .Select(g => g.Key is { } id
                ? new FocusGroupDto(id.ToString(), LabelOf(id), groupBy == FocusGroupBy.Area && areaById.TryGetValue(id, out var a) ? a.Color : null,
                    (int)Math.Round(g.Sum(s => minutesBySession[s.Id])))
                : new FocusGroupDto("none", groupBy switch { FocusGroupBy.Habit => "No habit", FocusGroupBy.Task => "No task", _ => "No area" }, null,
                    (int)Math.Round(g.Sum(s => minutesBySession[s.Id]))))
            .Where(g => g.Minutes > 0)
            .OrderByDescending(g => g.Minutes)
            .ToList();

        return new SummaryDto(from, to, Sum(days.Select(d => d.Totals)), Sum(days.Select(d => d.HabitTotals)),
            days.Sum(d => d.FocusMinutes), groupBy, groups);
    }

    public async Task<TrendsDto> TrendsAsync(int rangeDays, CancellationToken ct)
    {
        if (rangeDays is < 1 or > 365) throw ValidationException.For("range", "Range must be between 1d and 365d.");
        var today = await me.TodayAsync(ct);
        var from = today.AddDays(-Math.Max(rangeDays - 1, 30));
        var (days, _, _, _, _) = await LoadAsync(from, today, ct);

        RateDto Rate(int n)
        {
            var window = days.Where(d => d.Date < today && d.Date >= today.AddDays(-n)).ToList();
            return new RateDto(n, window.Sum(d => d.HabitTotals.Planned), window.Sum(d => d.HabitTotals.Done));
        }

        var shown = days.Where(d => d.Date > today.AddDays(-rangeDays))
            .Select(d => new TrendDayDto(d.Date, d.Totals, d.HabitTotals, d.FocusMinutes)).ToList();
        return new TrendsDto(today, shown, Rate(7), Rate(30));
    }

    /// <summary>Ranking of the habits the user is strongest at over a range ending today.</summary>
    public async Task<HabitStandingsDto> HabitStandingsAsync(int rangeDays, CancellationToken ct)
    {
        if (rangeDays is < 1 or > 365) throw ValidationException.For("range", "Range must be between 1d and 365d.");
        var today = await me.TodayAsync(ct);
        var from = today.AddDays(-(rangeDays - 1));
        var settings = await me.SettingsAsync(ct);

        // Entries are not windowed: a streak can reach back further than the reported range.
        var habits = await db.Habits.AsNoTracking().Include(h => h.Schedules)
            .Include(h => h.Entries.Where(e => e.LocalDate <= today))
            .Where(h => h.UserId == me.UserId).ToListAsync(ct);
        var sessions = await db.FocusSessions.AsNoTracking().Include(s => s.Segments)
            .Where(s => s.UserId == me.UserId && s.LocalDate >= from && s.LocalDate <= today && s.HabitId != null).ToListAsync(ct);
        var areas = await db.Areas.AsNoTracking().Where(a => a.UserId == me.UserId).ToListAsync(ct);

        var now = clock.UtcNow;
        var areaById = areas.ToDictionary(a => a.Id);
        var focusByHabit = sessions.GroupBy(s => s.HabitId!.Value)
            .ToDictionary(g => g.Key, g => (int)Math.Round(g.Sum(s => SessionMath.Duration(s.Segments, now).TotalMinutes)));

        var weeks = new List<DateOnly>();
        for (var week = LocalDay.WeekStart(from, settings.WeekStartsOn); week <= today; week = week.AddDays(7)) weeks.Add(week);

        var standings = new List<HabitStandingDto>();
        foreach (var habit in habits)
        {
            var byDate = habit.Entries.ToDictionary(e => e.LocalDate);
            var isFlexible = habit.Schedules.Any(s => s.Type == ScheduleType.TimesPerWeek);
            int planned = 0, done = 0;

            if (isFlexible)
            {
                foreach (var week in weeks)
                {
                    if (ScheduleRules.WeeklyTarget(habit, week) is not { } target) continue;
                    planned += target;
                    var weekEnd = week.AddDays(6);
                    done += byDate.Values.Count(e => e.Status == EntryStatus.Done
                        && e.LocalDate >= week && e.LocalDate <= weekEnd && e.LocalDate >= from && e.LocalDate <= today);
                }
            }
            else
            {
                for (var date = from; date <= today; date = date.AddDays(1))
                {
                    if (!ScheduleRules.IsPlannedOn(habit, date, settings.WorkDays)) continue;
                    byDate.TryGetValue(date, out var entry);
                    if (entry?.Status == EntryStatus.Skipped) continue;
                    planned++;
                    if (entry?.Status == EntryStatus.Done) done++;
                }
            }

            if (planned == 0 && done == 0) continue;

            var rate = planned == 0 ? (int?)null : Math.Min(100, (int)Math.Round(100.0 * done / planned));
            var streak = isFlexible ? 0 : CurrentStreak(habit, byDate, today, settings.WorkDays);
            var areaColor = habit.AreaId is { } areaId && areaById.TryGetValue(areaId, out var area) ? area.Color : null;

            standings.Add(new HabitStandingDto(habit.Id, habit.Title, habit.AreaId, areaColor, isFlexible,
                planned, done, rate, streak, focusByHabit.GetValueOrDefault(habit.Id)));
        }

        var ordered = standings
            .OrderByDescending(s => s.Rate ?? int.MinValue)
            .ThenByDescending(s => s.Done)
            .ThenByDescending(s => s.FocusMinutes)
            .ThenBy(s => s.Title, StringComparer.Ordinal)
            .ToList();
        return new HabitStandingsDto(from, today, rangeDays, ordered);
    }

    /// <summary>
    /// Consecutive planned days with Done, walking back from today. Unplanned or Skipped days do not break it;
    /// a planned day without Done does. Today with no entry yet is a grace day.
    /// </summary>
    private static int CurrentStreak(Habit habit, IReadOnlyDictionary<DateOnly, HabitEntry> entries, DateOnly today, WeekDays workDays)
    {
        if (habit.Schedules.Count == 0) return 0;
        var earliest = habit.Schedules.Min(s => s.EffectiveFrom);
        var streak = 0;
        var todayGrace = true;

        for (var date = today; date >= earliest; date = date.AddDays(-1))
        {
            entries.TryGetValue(date, out var entry);
            if (entry?.Status == EntryStatus.Skipped || !ScheduleRules.IsPlannedOn(habit, date, workDays))
            {
                todayGrace = false;
                continue;
            }
            if (entry?.Status == EntryStatus.Done)
            {
                streak++;
                todayGrace = false;
                continue;
            }
            if (todayGrace && entry is null)
            {
                todayGrace = false;
                continue;
            }
            break;
        }
        return streak;
    }

    public static int ParseRange(string? range)
    {
        var text = (range ?? "30d").Trim().ToLowerInvariant();
        if (text.EndsWith('d') && int.TryParse(text[..^1], out var days)) return days;
        throw ValidationException.For("range", "Use a range like 7d, 30d or 90d.");
    }

    private async Task<(List<DayStat> Days, List<FocusSession> Sessions, List<Habit> Habits, List<PlannedTask> Tasks, List<Area> Areas)>
        LoadAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var settings = await me.SettingsAsync(ct);
        var habits = await db.Habits.AsNoTracking().Include(h => h.Schedules)
            .Include(h => h.Entries.Where(e => e.LocalDate >= from && e.LocalDate <= to))
            .Where(h => h.UserId == me.UserId).ToListAsync(ct);
        var tasks = await db.Tasks.AsNoTracking()
            .Where(t => t.UserId == me.UserId && t.LocalDate >= from && t.LocalDate <= to).ToListAsync(ct);
        var sessions = await db.FocusSessions.AsNoTracking().Include(s => s.Segments)
            .Where(s => s.UserId == me.UserId && s.LocalDate >= from && s.LocalDate <= to).ToListAsync(ct);
        var areas = await db.Areas.AsNoTracking().Where(a => a.UserId == me.UserId).ToListAsync(ct);

        // Labels for tasks linked from sessions but dated outside the range.
        var missingTaskIds = sessions.Where(s => s.TaskId is { } id && tasks.All(t => t.Id != id)).Select(s => s.TaskId!.Value).Distinct().ToList();
        var linkedTasks = missingTaskIds.Count == 0 ? [] : await db.Tasks.AsNoTracking().Where(t => missingTaskIds.Contains(t.Id)).ToListAsync(ct);

        var now = clock.UtcNow;
        var days = new List<DayStat>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var date = d;
            var focus = sessions.Where(s => s.LocalDate == date)
                .Aggregate(TimeSpan.Zero, (sum, s) => sum + SessionMath.Duration(s.Segments, now));
            days.Add(new DayStat(date,
                DayPlan.Totals(date, habits, tasks, settings.WorkDays),
                DayPlan.Totals(date, habits, [], settings.WorkDays),
                (int)focus.TotalMinutes));
        }
        return (days, sessions, habits, [.. tasks, .. linkedTasks], areas);
    }

    private static void ValidateRange(DateOnly from, DateOnly to)
    {
        if (to < from) throw ValidationException.For("to", "'to' must be on or after 'from'.");
        if (to.DayNumber - from.DayNumber > 366) throw ValidationException.For("to", "Pick a range of a year or less.");
    }

    private static DayTotals Sum(IEnumerable<DayTotals> totals) =>
        totals.Aggregate(new DayTotals(0, 0, 0), (a, b) => new DayTotals(a.Planned + b.Planned, a.Done + b.Done, a.Bonus + b.Bonus));
}
