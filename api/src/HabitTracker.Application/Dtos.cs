using HabitTracker.Domain;

namespace HabitTracker.Application;

public sealed record AreaDto(Guid Id, string Name, string Color, bool IsArchived);
public sealed record AreaInput(string Name, string? Color, bool IsArchived = false);

public sealed record ScheduleDto(Guid Id, DateOnly EffectiveFrom, ScheduleType Type, WeekDays Days, int? TimesPerWeek);
public sealed record ScheduleInput(DateOnly? EffectiveFrom, ScheduleType Type, WeekDays Days = WeekDays.None, int? TimesPerWeek = null);

public sealed record HabitDto(
    Guid Id, string Title, string? Goal, HabitKind Kind, int? TargetMinutes, Guid? AreaId,
    TimeOnly? ReminderTime, bool IsArchived, int SortOrder, ScheduleDto? CurrentSchedule);

public sealed record HabitInput(
    string Title, string? Goal, HabitKind Kind, int? TargetMinutes, Guid? AreaId,
    TimeOnly? ReminderTime, int SortOrder = 0, bool IsArchived = false);

/// <summary>Create a habit together with its first schedule.</summary>
public sealed record CreateHabitInput(HabitInput Habit, ScheduleInput Schedule);

public sealed record EntryInput(EntryStatus Status, string? Note);
public sealed record EntryDto(Guid HabitId, DateOnly LocalDate, EntryStatus Status, EntrySource Source, string? Note);

public sealed record TaskDto(
    Guid Id, string Title, DateOnly? LocalDate, Guid? AreaId, int? EstimatedMinutes,
    TaskState Status, DateTime? CompletedAt, string? Note, int SortOrder);

public sealed record TaskInput(
    string Title, DateOnly? LocalDate, Guid? AreaId, int? EstimatedMinutes,
    TaskState Status = TaskState.Open, string? Note = null, int SortOrder = 0);

/// <summary>
/// A focus session. Times come twice: UTC instants (for the timer) and the user's local wall time (for display),
/// so the client never converts time zones. The live timer is ClosedSeconds + (now − OpenSegmentStartedAt),
/// with "now" corrected by the client's offset from ServerNow.
/// </summary>
public sealed record SessionDto(
    Guid Id, SessionState State, DateOnly LocalDate,
    DateTime StartedAt, DateTime? EndedAt, DateTime StartedAtLocal, DateTime? EndedAtLocal,
    int ClosedSeconds, DateTime? OpenSegmentStartedAt, int DurationSeconds,
    Guid? HabitId, Guid? TaskId, Guid? AreaId, string? Label, string? Note, bool IsManual, DateTime ServerNow);

public sealed record StartSessionInput(Guid? HabitId, Guid? TaskId, Guid? AreaId, string? Note);
public sealed record FinishSessionInput(string? Note);

/// <summary>Manual add/edit, in the user's local wall time (the server converts with their time zone).</summary>
public sealed record SessionInput(
    DateTime StartLocal, DateTime EndLocal, Guid? HabitId, Guid? TaskId, Guid? AreaId, string? Note);

public sealed record DayHabitDto(HabitDto Habit, bool IsPlanned, EntryDto? Entry, int FocusMinutes);
/// <summary>A flexible habit's weekly progress. Entry is the one on the requested day (Day view), if any.</summary>
public sealed record WeeklyHabitDto(HabitDto Habit, int Done, int Target, EntryDto? Entry);

public sealed record DayDto(
    DateOnly Date,
    DateOnly Today,
    IReadOnlyList<DayHabitDto> Habits,
    IReadOnlyList<WeeklyHabitDto> Weekly,
    IReadOnlyList<TaskDto> Tasks,
    IReadOnlyList<TaskDto> StillOpenFromEarlier,
    DayTotals Totals,
    IReadOnlyList<SessionDto> Sessions,
    int FocusMinutes);

public sealed record WeekDayDto(DateOnly Date, DayTotals Totals, IReadOnlyList<TaskDto> Tasks);
public sealed record WeekDto(DateOnly Start, IReadOnlyList<WeekDayDto> Days, IReadOnlyList<WeeklyHabitDto> Weekly, DayTotals Totals);

public sealed record SettingsDto(
    string TimeZone, TimeOnly DayStartsAt, DayOfWeek WeekStartsOn, WeekDays WorkDays,
    TimeOnly? QuietHoursStart, TimeOnly? QuietHoursEnd, TimeOnly? PlanningNudgeAt, TimeOnly? DailyReviewAt,
    int ForgottenTimerHours, bool NotifyHabitReminders, bool NotifyPlanningNudge, bool NotifyDailyReview,
    bool NotifyForgottenTimer, bool NotifyWeeklySummary);

internal static class Mapping
{
    public static AreaDto ToDto(this Area a) => new(a.Id, a.Name, a.Color, a.IsArchived);

    public static ScheduleDto ToDto(this HabitSchedule s) => new(s.Id, s.EffectiveFrom, s.Type, s.Days, s.TimesPerWeek);

    public static HabitDto ToDto(this Habit h, DateOnly onDate) => new(
        h.Id, h.Title, h.Goal, h.Kind, h.TargetMinutes, h.AreaId, h.ReminderTime, h.IsArchived, h.SortOrder,
        (ScheduleRules.EffectiveOn(h.Schedules, onDate) ?? h.Schedules.MinBy(s => s.EffectiveFrom))?.ToDto());

    public static EntryDto ToDto(this HabitEntry e) => new(e.HabitId, e.LocalDate, e.Status, e.Source, e.Note);

    public static TaskDto ToDto(this PlannedTask t) => new(
        t.Id, t.Title, t.LocalDate, t.AreaId, t.EstimatedMinutes, t.Status, t.CompletedAt, t.Note, t.SortOrder);

    public static SettingsDto ToDto(this UserSettings s) => new(
        s.TimeZone, s.DayStartsAt, s.WeekStartsOn, s.WorkDays, s.QuietHoursStart, s.QuietHoursEnd,
        s.PlanningNudgeAt, s.DailyReviewAt, s.ForgottenTimerHours, s.NotifyHabitReminders, s.NotifyPlanningNudge,
        s.NotifyDailyReview, s.NotifyForgottenTimer, s.NotifyWeeklySummary);
}

