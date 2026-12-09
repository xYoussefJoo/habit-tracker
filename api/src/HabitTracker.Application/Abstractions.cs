using HabitTracker.Domain;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Application;

public interface IAppDbContext
{
    DbSet<UserSettings> UserSettings { get; }
    DbSet<Area> Areas { get; }
    DbSet<Habit> Habits { get; }
    DbSet<HabitSchedule> HabitSchedules { get; }
    DbSet<HabitEntry> HabitEntries { get; }
    DbSet<PlannedTask> Tasks { get; }
    DbSet<FocusSession> FocusSessions { get; }
    DbSet<FocusSegment> FocusSegments { get; }
    DbSet<PushSubscription> PushSubscriptions { get; }
    DbSet<ScheduledNotification> ScheduledNotifications { get; }
    DbSet<InAppNotification> InAppNotifications { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface ICurrentUser
{
    Guid UserId { get; }
}

public interface IClock
{
    DateTime UtcNow { get; }
}

public sealed class NotFoundException(string what) : Exception($"{what} was not found.");

/// <summary>409: the request conflicts with current state. Extra is copied into the ProblemDetails extensions.</summary>
public sealed class ConflictException(string message, string code, IDictionary<string, object?>? extra = null) : Exception(message)
{
    public string Code { get; } = code;
    public IDictionary<string, object?> Extra { get; } = extra ?? new Dictionary<string, object?>();
}

public sealed class ValidationException(IDictionary<string, string[]> errors)
    : Exception("One or more validation errors occurred.")
{
    public IDictionary<string, string[]> Errors { get; } = errors;

    public static ValidationException For(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = [message] });
}

/// <summary>The signed-in user's settings plus "today" in their time zone.</summary>
public sealed class UserContext(IAppDbContext db, ICurrentUser user, IClock clock)
{
    private UserSettings? _settings;

    public Guid UserId => user.UserId;

    public async Task<UserSettings> SettingsAsync(CancellationToken ct = default)
    {
        if (_settings is not null) return _settings;

        _settings = await db.UserSettings.FirstOrDefaultAsync(s => s.UserId == user.UserId, ct);
        if (_settings is null)
        {
            _settings = new UserSettings { UserId = user.UserId };
            db.UserSettings.Add(_settings);
            await db.SaveChangesAsync(ct);
        }
        return _settings;
    }

    public Task<DateOnly> TodayAsync(CancellationToken ct = default) => LocalDateForAsync(clock.UtcNow, ct);

    public async Task<TimeZoneInfo> ZoneAsync(CancellationToken ct = default) =>
        TimeZoneInfo.FindSystemTimeZoneById((await SettingsAsync(ct)).TimeZone);

    /// <summary>Rule 6: the local date an instant belongs to, respecting DayStartsAt.</summary>
    public async Task<DateOnly> LocalDateForAsync(DateTime utc, CancellationToken ct = default)
    {
        var s = await SettingsAsync(ct);
        return LocalDay.For(utc, await ZoneAsync(ct), s.DayStartsAt);
    }
}
