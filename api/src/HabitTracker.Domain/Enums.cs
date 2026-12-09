namespace HabitTracker.Domain;

public enum HabitKind { Check, Timed }

public enum ScheduleType { Daily, Weekdays, SpecificDays, TimesPerWeek }

public enum EntryStatus { Done, Skipped }

public enum EntrySource { Manual, FocusSession }

public enum TaskState { Open, Done }

public enum SessionState { Running, Paused, Finished }

public enum NotificationType { HabitReminder, PlanningNudge, DailyReview, ForgottenTimer, WeeklySummary }

public enum NotificationStatus { Pending, Sent, Cancelled, Failed }

/// <summary>Days-of-week bit mask. Bit n = (DayOfWeek)n, so Sunday = 1 … Saturday = 64.</summary>
[Flags]
public enum WeekDays
{
    None = 0,
    Sunday = 1 << 0,
    Monday = 1 << 1,
    Tuesday = 1 << 2,
    Wednesday = 1 << 3,
    Thursday = 1 << 4,
    Friday = 1 << 5,
    Saturday = 1 << 6,
    All = Sunday | Monday | Tuesday | Wednesday | Thursday | Friday | Saturday,
}

public static class WeekDaysExtensions
{
    public static WeekDays ToFlag(this DayOfWeek day) => (WeekDays)(1 << (int)day);

    public static bool Contains(this WeekDays mask, DayOfWeek day) => (mask & day.ToFlag()) != 0;
}
