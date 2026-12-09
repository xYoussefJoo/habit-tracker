namespace HabitTracker.Domain;

public sealed class UserSettings
{
    public Guid UserId { get; set; }
    public string TimeZone { get; set; } = "Africa/Cairo";
    public TimeOnly DayStartsAt { get; set; } = new(4, 0);
    public DayOfWeek WeekStartsOn { get; set; } = DayOfWeek.Monday;

    /// <summary>Which days the "Weekdays" schedule type means. Default Sunday–Thursday (Egypt work week).</summary>
    public WeekDays WorkDays { get; set; } =
        WeekDays.Sunday | WeekDays.Monday | WeekDays.Tuesday | WeekDays.Wednesday | WeekDays.Thursday;

    public TimeOnly? QuietHoursStart { get; set; }
    public TimeOnly? QuietHoursEnd { get; set; }
    public TimeOnly? PlanningNudgeAt { get; set; }
    public TimeOnly? DailyReviewAt { get; set; }
    public int ForgottenTimerHours { get; set; } = 3;

    public bool NotifyHabitReminders { get; set; } = true;
    public bool NotifyPlanningNudge { get; set; } = true;
    public bool NotifyDailyReview { get; set; } = true;
    public bool NotifyForgottenTimer { get; set; } = true;
    public bool NotifyWeeklySummary { get; set; } = true;
}

public sealed class Area
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#64748b";
    public bool IsArchived { get; set; }
}

public sealed class Habit
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Title { get; set; } = "";
    public string? Goal { get; set; }
    public HabitKind Kind { get; set; }
    public int? TargetMinutes { get; set; }
    public Guid? AreaId { get; set; }
    public TimeOnly? ReminderTime { get; set; }
    public bool IsArchived { get; set; }

    /// <summary>Local date the habit was archived. Days before it keep their plan and stats.</summary>
    public DateOnly? ArchivedOn { get; set; }

    public DateTime CreatedAt { get; set; }
    public int SortOrder { get; set; }

    public List<HabitSchedule> Schedules { get; set; } = [];
    public List<HabitEntry> Entries { get; set; } = [];
}

public sealed class HabitSchedule
{
    public Guid Id { get; set; }
    public Guid HabitId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public ScheduleType Type { get; set; }
    public WeekDays Days { get; set; }
    public int? TimesPerWeek { get; set; }
}

public sealed class HabitEntry
{
    public Guid Id { get; set; }
    public Guid HabitId { get; set; }
    public DateOnly LocalDate { get; set; }
    public EntryStatus Status { get; set; }
    public EntrySource Source { get; set; }
    public string? Note { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>A one-off task. Named PlannedTask to avoid clashing with System.Threading.Tasks.Task.</summary>
public sealed class PlannedTask
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Title { get; set; } = "";
    public DateOnly? LocalDate { get; set; }
    public Guid? AreaId { get; set; }
    public int? EstimatedMinutes { get; set; }
    public TaskState Status { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? Note { get; set; }
    public int SortOrder { get; set; }
}

public sealed class FocusSession
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public SessionState State { get; set; }
    public DateOnly LocalDate { get; set; }
    public Guid? HabitId { get; set; }
    public Guid? TaskId { get; set; }
    public Guid? AreaId { get; set; }
    public string? Note { get; set; }
    public bool IsManual { get; set; }
    public List<FocusSegment> Segments { get; set; } = [];
}

public sealed class FocusSegment
{
    public Guid Id { get; set; }
    public Guid SessionId { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
}

public sealed class PushSubscription
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Endpoint { get; set; } = "";
    public string P256dh { get; set; } = "";
    public string Auth { get; set; } = "";
    public string? DeviceLabel { get; set; }
    public string? UserAgent { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastSuccessAt { get; set; }
    public int FailureCount { get; set; }
}

public sealed class ScheduledNotification
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public NotificationType Type { get; set; }
    public DateTime DueAtUtc { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public string DedupeKey { get; set; } = "";
    public NotificationStatus Status { get; set; }
    public int Attempts { get; set; }

    /// <summary>Claim lock: a dispatcher owns the row until this time (safe concurrent runs).</summary>
    public DateTime? LockedUntil { get; set; }

    /// <summary>Held back by quiet hours; released ones may be combined into one push.</summary>
    public bool Deferred { get; set; }
    public DateTime? SentAt { get; set; }
    public string? Error { get; set; }
}

public sealed class InAppNotification
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string Url { get; set; } = "/";
    public DateTime CreatedAt { get; set; }
    public DateTime? ReadAt { get; set; }
}
