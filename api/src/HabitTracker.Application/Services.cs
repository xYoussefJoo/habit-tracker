using HabitTracker.Domain;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Application;

public sealed class AreaService(IAppDbContext db, UserContext me)
{
    public async Task<IReadOnlyList<AreaDto>> ListAsync(CancellationToken ct) =>
        await db.Areas.Where(a => a.UserId == me.UserId).OrderBy(a => a.Name)
            .Select(a => new AreaDto(a.Id, a.Name, a.Color, a.IsArchived)).ToListAsync(ct);

    public async Task<AreaDto> CreateAsync(AreaInput input, CancellationToken ct)
    {
        Validate(input);
        var area = new Area { Id = Guid.NewGuid(), UserId = me.UserId };
        Apply(area, input);
        db.Areas.Add(area);
        await db.SaveChangesAsync(ct);
        return area.ToDto();
    }

    public async Task<AreaDto> UpdateAsync(Guid id, AreaInput input, CancellationToken ct)
    {
        Validate(input);
        var area = await FindAsync(id, ct);
        Apply(area, input);
        await db.SaveChangesAsync(ct);
        return area.ToDto();
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var area = await FindAsync(id, ct);
        // Links are NO ACTION in the database, so clear them first. History stays, just without the area.
        await db.Habits.Where(h => h.AreaId == id).ExecuteUpdateAsync(s => s.SetProperty(h => h.AreaId, (Guid?)null), ct);
        await db.Tasks.Where(t => t.AreaId == id).ExecuteUpdateAsync(s => s.SetProperty(t => t.AreaId, (Guid?)null), ct);
        await db.FocusSessions.Where(f => f.AreaId == id).ExecuteUpdateAsync(s => s.SetProperty(f => f.AreaId, (Guid?)null), ct);
        db.Areas.Remove(area);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Area> FindAsync(Guid id, CancellationToken ct) =>
        await db.Areas.FirstOrDefaultAsync(a => a.Id == id && a.UserId == me.UserId, ct)
        ?? throw new NotFoundException("Area");

    private static void Apply(Area area, AreaInput input)
    {
        area.Name = input.Name.Trim();
        area.Color = string.IsNullOrWhiteSpace(input.Color) ? area.Color : input.Color.Trim();
        area.IsArchived = input.IsArchived;
    }

    private static void Validate(AreaInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 100)
            throw ValidationException.For(nameof(input.Name), "Name is required (max 100 characters).");
        if (input.Color is { } c && !System.Text.RegularExpressions.Regex.IsMatch(c, "^#[0-9a-fA-F]{6}$"))
            throw ValidationException.For(nameof(input.Color), "Color must look like #1a2b3c.");
    }
}

public sealed class HabitService(IAppDbContext db, UserContext me, IClock clock)
{
    public async Task<IReadOnlyList<HabitDto>> ListAsync(bool includeArchived, CancellationToken ct)
    {
        var today = await me.TodayAsync(ct);
        var habits = await db.Habits.Include(h => h.Schedules)
            .Where(h => h.UserId == me.UserId && (includeArchived || !h.IsArchived))
            .OrderBy(h => h.SortOrder).ThenBy(h => h.Title)
            .ToListAsync(ct);
        return habits.Select(h => h.ToDto(today)).ToList();
    }

    public async Task<HabitDto> GetAsync(Guid id, CancellationToken ct) =>
        (await FindAsync(id, ct)).ToDto(await me.TodayAsync(ct));

    public async Task<HabitDto> CreateAsync(CreateHabitInput input, CancellationToken ct)
    {
        Validate(input.Habit);
        await ValidateAreaAsync(input.Habit.AreaId, ct);
        var today = await me.TodayAsync(ct);

        var habit = new Habit { Id = Guid.NewGuid(), UserId = me.UserId, CreatedAt = clock.UtcNow };
        await ApplyAsync(habit, input.Habit, ct);
        habit.Schedules.Add(BuildSchedule(habit.Id, input.Schedule, today));

        db.Habits.Add(habit);
        await db.SaveChangesAsync(ct);
        return habit.ToDto(today);
    }

    public async Task<HabitDto> UpdateAsync(Guid id, HabitInput input, CancellationToken ct)
    {
        Validate(input);
        await ValidateAreaAsync(input.AreaId, ct);
        var habit = await FindAsync(id, ct);
        await ApplyAsync(habit, input, ct);
        await db.SaveChangesAsync(ct);
        return habit.ToDto(await me.TodayAsync(ct));
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var habit = await FindAsync(id, ct);
        await db.FocusSessions.Where(f => f.HabitId == id).ExecuteUpdateAsync(s => s.SetProperty(f => f.HabitId, (Guid?)null), ct);
        db.Habits.Remove(habit);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Adds a new schedule version from a date. Past days keep the schedule they had.</summary>
    public async Task<HabitDto> AddScheduleAsync(Guid id, ScheduleInput input, CancellationToken ct)
    {
        var habit = await FindAsync(id, ct);
        var today = await me.TodayAsync(ct);
        var schedule = BuildSchedule(habit.Id, input, today);

        var sameDay = habit.Schedules.FirstOrDefault(s => s.EffectiveFrom == schedule.EffectiveFrom);
        if (sameDay is not null)
        {
            sameDay.Type = schedule.Type;
            sameDay.Days = schedule.Days;
            sameDay.TimesPerWeek = schedule.TimesPerWeek;
        }
        else
        {
            db.HabitSchedules.Add(schedule);
        }

        await db.SaveChangesAsync(ct);
        return (await FindAsync(id, ct)).ToDto(today);
    }

    public async Task<EntryDto> SetEntryAsync(Guid habitId, DateOnly date, EntryInput input, CancellationToken ct)
    {
        var habit = await FindAsync(habitId, ct);
        if (!DatePolicy.CanRecordEntry(date, await me.TodayAsync(ct)))
            throw ValidationException.For("date", "You can't complete a habit on a future date.");
        if (!ScheduleRules.IsActiveOn(habit, date))
            throw ValidationException.For("date", "This habit was archived before that date.");
        if (input.Note is { Length: > 1000 })
            throw ValidationException.For(nameof(input.Note), "Note is too long (max 1000 characters).");

        var entry = await db.HabitEntries.FirstOrDefaultAsync(e => e.HabitId == habitId && e.LocalDate == date, ct);
        if (entry is null)
        {
            entry = new HabitEntry { Id = Guid.NewGuid(), HabitId = habitId, LocalDate = date };
            db.HabitEntries.Add(entry);
        }

        entry.Status = input.Status;
        entry.Source = EntrySource.Manual;
        entry.Note = input.Note;
        entry.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return entry.ToDto();
    }

    public async Task ClearEntryAsync(Guid habitId, DateOnly date, CancellationToken ct)
    {
        await FindAsync(habitId, ct);
        var entry = await db.HabitEntries.FirstOrDefaultAsync(e => e.HabitId == habitId && e.LocalDate == date, ct);
        if (entry is null) return;
        db.HabitEntries.Remove(entry);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Habit> FindAsync(Guid id, CancellationToken ct) =>
        await db.Habits.Include(h => h.Schedules)
            .FirstOrDefaultAsync(h => h.Id == id && h.UserId == me.UserId, ct)
        ?? throw new NotFoundException("Habit");

    private async Task ApplyAsync(Habit habit, HabitInput input, CancellationToken ct)
    {
        habit.Title = input.Title.Trim();
        habit.Goal = string.IsNullOrWhiteSpace(input.Goal) ? null : input.Goal.Trim();
        habit.Kind = input.Kind;
        habit.TargetMinutes = input.Kind == HabitKind.Timed ? input.TargetMinutes : null;
        habit.AreaId = input.AreaId;
        habit.ReminderTime = input.ReminderTime;
        habit.SortOrder = input.SortOrder;

        // Rule 8: archiving hides the habit from planning from today on, and keeps its history.
        if (input.IsArchived && !habit.IsArchived) habit.ArchivedOn = await me.TodayAsync(ct);
        if (!input.IsArchived) habit.ArchivedOn = null;
        habit.IsArchived = input.IsArchived;
    }

    private async Task ValidateAreaAsync(Guid? areaId, CancellationToken ct)
    {
        if (areaId is { } id && !await db.Areas.AnyAsync(a => a.Id == id && a.UserId == me.UserId, ct))
            throw ValidationException.For("AreaId", "Area not found.");
    }

    private static void Validate(HabitInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 200)
            throw ValidationException.For(nameof(input.Title), "Title is required (max 200 characters).");
        if (input.Goal is { Length: > 500 })
            throw ValidationException.For(nameof(input.Goal), "Goal is too long (max 500 characters).");
        if (input.Kind == HabitKind.Timed && input.TargetMinutes is not (> 0 and <= 1440))
            throw ValidationException.For(nameof(input.TargetMinutes), "Timed habits need target minutes between 1 and 1440.");
    }

    private static HabitSchedule BuildSchedule(Guid habitId, ScheduleInput input, DateOnly today)
    {
        if (input.Type == ScheduleType.SpecificDays && (input.Days & WeekDays.All) == WeekDays.None)
            throw ValidationException.For(nameof(input.Days), "Pick at least one day.");
        if (input.Type == ScheduleType.TimesPerWeek && input.TimesPerWeek is not (>= 1 and <= 7))
            throw ValidationException.For(nameof(input.TimesPerWeek), "Times per week must be between 1 and 7.");

        return new HabitSchedule
        {
            Id = Guid.NewGuid(),
            HabitId = habitId,
            EffectiveFrom = input.EffectiveFrom ?? today,
            Type = input.Type,
            Days = input.Type == ScheduleType.SpecificDays ? input.Days & WeekDays.All : WeekDays.None,
            TimesPerWeek = input.Type == ScheduleType.TimesPerWeek ? input.TimesPerWeek : null,
        };
    }
}

public sealed class TaskService(IAppDbContext db, UserContext me, IClock clock)
{
    public async Task<IReadOnlyList<TaskDto>> ListAsync(DateOnly? from, DateOnly? to, CancellationToken ct) =>
        await db.Tasks.Where(t => t.UserId == me.UserId
                && (from == null || t.LocalDate >= from)
                && (to == null || t.LocalDate <= to))
            .OrderBy(t => t.LocalDate).ThenBy(t => t.SortOrder)
            .Select(t => new TaskDto(t.Id, t.Title, t.LocalDate, t.AreaId, t.EstimatedMinutes, t.Status, t.CompletedAt, t.Note, t.SortOrder))
            .ToListAsync(ct);

    public async Task<TaskDto> CreateAsync(TaskInput input, CancellationToken ct)
    {
        await ValidateAsync(input, ct);
        var task = new PlannedTask { Id = Guid.NewGuid(), UserId = me.UserId };
        Apply(task, input);
        db.Tasks.Add(task);
        await db.SaveChangesAsync(ct);
        return task.ToDto();
    }

    public async Task<TaskDto> UpdateAsync(Guid id, TaskInput input, CancellationToken ct)
    {
        await ValidateAsync(input, ct);
        var task = await FindAsync(id, ct);
        Apply(task, input);
        await db.SaveChangesAsync(ct);
        return task.ToDto();
    }

    /// <summary>Rule 9: an open task from an earlier day moves to today only when the user asks.</summary>
    public async Task<TaskDto> MoveToTodayAsync(Guid id, CancellationToken ct)
    {
        var task = await FindAsync(id, ct);
        task.LocalDate = await me.TodayAsync(ct);
        await db.SaveChangesAsync(ct);
        return task.ToDto();
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var task = await FindAsync(id, ct);
        await db.FocusSessions.Where(f => f.TaskId == id).ExecuteUpdateAsync(s => s.SetProperty(f => f.TaskId, (Guid?)null), ct);
        db.Tasks.Remove(task);
        await db.SaveChangesAsync(ct);
    }

    private async Task<PlannedTask> FindAsync(Guid id, CancellationToken ct) =>
        await db.Tasks.FirstOrDefaultAsync(t => t.Id == id && t.UserId == me.UserId, ct)
        ?? throw new NotFoundException("Task");

    private void Apply(PlannedTask task, TaskInput input)
    {
        task.Title = input.Title.Trim();
        task.LocalDate = input.LocalDate;
        task.AreaId = input.AreaId;
        task.EstimatedMinutes = input.EstimatedMinutes;
        task.Note = input.Note;
        task.SortOrder = input.SortOrder;

        if (input.Status == TaskState.Done && task.Status != TaskState.Done) task.CompletedAt = clock.UtcNow;
        if (input.Status == TaskState.Open) task.CompletedAt = null;
        task.Status = input.Status;
    }

    private async Task ValidateAsync(TaskInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 300)
            throw ValidationException.For(nameof(input.Title), "Title is required (max 300 characters).");
        if (input.EstimatedMinutes is < 1 or > 1440)
            throw ValidationException.For(nameof(input.EstimatedMinutes), "Estimate must be between 1 and 1440 minutes.");
        if (input.Note is { Length: > 2000 })
            throw ValidationException.For(nameof(input.Note), "Note is too long (max 2000 characters).");
        if (input.AreaId is { } areaId && !await db.Areas.AnyAsync(a => a.Id == areaId && a.UserId == me.UserId, ct))
            throw ValidationException.For(nameof(input.AreaId), "Area not found.");
    }
}

public sealed class PlanService(IAppDbContext db, UserContext me, SessionService sessionService, IClock clock)
{
    public async Task<DayDto> GetDayAsync(DateOnly date, CancellationToken ct)
    {
        var settings = await me.SettingsAsync(ct);
        var today = await me.TodayAsync(ct);
        var weekStart = LocalDay.WeekStart(date, settings.WeekStartsOn);
        var habits = await LoadHabitsAsync(weekStart, weekStart.AddDays(6), ct);

        var tasks = await db.Tasks.Where(t => t.UserId == me.UserId && t.LocalDate == date)
            .OrderBy(t => t.SortOrder).ToListAsync(ct);

        // Rule 9: shown only on today's view, never moved automatically.
        var stillOpen = date == today
            ? await db.Tasks.Where(t => t.UserId == me.UserId && t.Status == TaskState.Open && t.LocalDate < today)
                .OrderBy(t => t.LocalDate).ThenBy(t => t.SortOrder).ToListAsync(ct)
            : [];

        var sessions = await db.FocusSessions.AsNoTracking().Include(s => s.Segments)
            .Where(s => s.UserId == me.UserId && s.LocalDate == date)
            .OrderBy(s => s.StartedAt).ToListAsync(ct);
        var now = clock.UtcNow;
        int FocusMinutes(IEnumerable<FocusSession> ss) =>
            (int)ss.Aggregate(TimeSpan.Zero, (sum, s) => sum + SessionMath.Duration(s.Segments, now)).TotalMinutes;

        var dayHabits = habits
            .Where(h => ScheduleRules.IsActiveOn(h, date)
                && ScheduleRules.EffectiveOn(h.Schedules, date) is { Type: not ScheduleType.TimesPerWeek })
            .Select(h => new DayHabitDto(
                h.ToDto(date),
                ScheduleRules.IsPlannedOn(h, date, settings.WorkDays),
                h.Entries.FirstOrDefault(e => e.LocalDate == date)?.ToDto(),
                FocusMinutes(sessions.Where(s => s.HabitId == h.Id))))
            .ToList();

        return new DayDto(
            date, today, dayHabits, Weekly(habits, weekStart, date), tasks.Select(t => t.ToDto()).ToList(),
            stillOpen.Select(t => t.ToDto()).ToList(),
            DayPlan.Totals(date, habits, tasks, settings.WorkDays),
            await sessionService.ToDtosAsync(sessions, ct),
            FocusMinutes(sessions));
    }

    public async Task<WeekDto> GetWeekAsync(DateOnly start, CancellationToken ct)
    {
        var settings = await me.SettingsAsync(ct);
        var weekStart = LocalDay.WeekStart(start, settings.WeekStartsOn);
        var weekEnd = weekStart.AddDays(6);
        var habits = await LoadHabitsAsync(weekStart, weekEnd, ct);
        var tasks = await db.Tasks.Where(t => t.UserId == me.UserId && t.LocalDate >= weekStart && t.LocalDate <= weekEnd)
            .OrderBy(t => t.SortOrder).ToListAsync(ct);

        var days = Enumerable.Range(0, 7).Select(i => weekStart.AddDays(i)).Select(d => new WeekDayDto(
            d,
            DayPlan.Totals(d, habits, tasks, settings.WorkDays),
            tasks.Where(t => t.LocalDate == d).Select(t => t.ToDto()).ToList())).ToList();

        var total = new DayTotals(days.Sum(d => d.Totals.Planned), days.Sum(d => d.Totals.Done), days.Sum(d => d.Totals.Bonus));
        return new WeekDto(weekStart, days, Weekly(habits, weekStart, weekEnd), total);
    }

    private async Task<List<Habit>> LoadHabitsAsync(DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.Habits.AsNoTracking()
            .Include(h => h.Schedules)
            .Include(h => h.Entries.Where(e => e.LocalDate >= from && e.LocalDate <= to))
            .Where(h => h.UserId == me.UserId && (!h.IsArchived || h.ArchivedOn > from))
            .OrderBy(h => h.SortOrder).ThenBy(h => h.Title)
            .ToListAsync(ct);

    private static List<WeeklyHabitDto> Weekly(List<Habit> habits, DateOnly weekStart, DateOnly onDate) =>
        habits.Select(h => (Habit: h, Target: ScheduleRules.WeeklyTarget(h, weekStart)))
            .Where(x => x.Target is not null)
            .Select(x => new WeeklyHabitDto(
                x.Habit.ToDto(onDate), DayPlan.WeeklyDone(x.Habit, weekStart), x.Target!.Value,
                x.Habit.Entries.FirstOrDefault(e => e.LocalDate == onDate)?.ToDto()))
            .ToList();
}

public sealed class SettingsService(IAppDbContext db, UserContext me)
{
    public async Task<SettingsDto> GetAsync(CancellationToken ct) => (await me.SettingsAsync(ct)).ToDto();

    public async Task<SettingsDto> UpdateAsync(SettingsDto input, CancellationToken ct)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(input.TimeZone, out _))
            throw ValidationException.For(nameof(input.TimeZone), "Unknown time zone.");
        if (input.ForgottenTimerHours is < 1 or > 24)
            throw ValidationException.For(nameof(input.ForgottenTimerHours), "Must be between 1 and 24 hours.");
        if ((input.QuietHoursStart is null) != (input.QuietHoursEnd is null))
            throw ValidationException.For(nameof(input.QuietHoursStart), "Set both quiet-hours start and end, or neither.");
        if ((input.WorkDays & WeekDays.All) == WeekDays.None)
            throw ValidationException.For(nameof(input.WorkDays), "Pick at least one work day.");

        var s = await me.SettingsAsync(ct);
        s.TimeZone = input.TimeZone;
        s.DayStartsAt = input.DayStartsAt;
        s.WeekStartsOn = input.WeekStartsOn;
        s.WorkDays = input.WorkDays & WeekDays.All;
        s.QuietHoursStart = input.QuietHoursStart;
        s.QuietHoursEnd = input.QuietHoursEnd;
        s.PlanningNudgeAt = input.PlanningNudgeAt;
        s.DailyReviewAt = input.DailyReviewAt;
        s.ForgottenTimerHours = input.ForgottenTimerHours;
        s.NotifyHabitReminders = input.NotifyHabitReminders;
        s.NotifyPlanningNudge = input.NotifyPlanningNudge;
        s.NotifyDailyReview = input.NotifyDailyReview;
        s.NotifyForgottenTimer = input.NotifyForgottenTimer;
        s.NotifyWeeklySummary = input.NotifyWeeklySummary;
        await db.SaveChangesAsync(ct);
        return s.ToDto();
    }
}


