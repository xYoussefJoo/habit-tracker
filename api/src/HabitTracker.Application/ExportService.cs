using System.Globalization;
using System.IO.Compression;
using System.Text;
using HabitTracker.Domain;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Application;

public sealed record ExportData(
    DateTime ExportedAt,
    SettingsDto Settings,
    IReadOnlyList<AreaDto> Areas,
    IReadOnlyList<ExportHabit> Habits,
    IReadOnlyList<TaskDto> Tasks,
    IReadOnlyList<ExportSession> Sessions);

public sealed record ExportHabit(
    Guid Id, string Title, string? Goal, HabitKind Kind, int? TargetMinutes, Guid? AreaId, TimeOnly? ReminderTime,
    bool IsArchived, DateOnly? ArchivedOn, DateTime CreatedAt, IReadOnlyList<ScheduleDto> Schedules, IReadOnlyList<EntryDto> Entries);

public sealed record ExportSession(
    Guid Id, DateOnly LocalDate, DateTime StartedAt, DateTime? EndedAt, SessionState State, int DurationSeconds,
    Guid? HabitId, Guid? TaskId, Guid? AreaId, string? Note, bool IsManual,
    IReadOnlyList<ExportSegment> Segments);

public sealed record ExportSegment(DateTime StartedAt, DateTime? EndedAt);

/// <summary>Full data export: one JSON document, or a zip with one CSV per table.</summary>
public sealed class ExportService(IAppDbContext db, UserContext me, IClock clock)
{
    public async Task<ExportData> BuildAsync(CancellationToken ct)
    {
        var settings = await me.SettingsAsync(ct);
        var uid = me.UserId;
        var now = clock.UtcNow;

        var areas = await db.Areas.AsNoTracking().Where(a => a.UserId == uid).OrderBy(a => a.Name).ToListAsync(ct);
        var habits = await db.Habits.AsNoTracking().Include(h => h.Schedules).Include(h => h.Entries)
            .Where(h => h.UserId == uid).OrderBy(h => h.SortOrder).ThenBy(h => h.Title).ToListAsync(ct);
        var tasks = await db.Tasks.AsNoTracking().Where(t => t.UserId == uid).OrderBy(t => t.LocalDate).ToListAsync(ct);
        var sessions = await db.FocusSessions.AsNoTracking().Include(s => s.Segments)
            .Where(s => s.UserId == uid).OrderBy(s => s.StartedAt).ToListAsync(ct);

        return new ExportData(
            now,
            settings.ToDto(),
            areas.Select(a => a.ToDto()).ToList(),
            habits.Select(h => new ExportHabit(h.Id, h.Title, h.Goal, h.Kind, h.TargetMinutes, h.AreaId, h.ReminderTime,
                h.IsArchived, h.ArchivedOn, h.CreatedAt,
                h.Schedules.OrderBy(s => s.EffectiveFrom).Select(s => s.ToDto()).ToList(),
                h.Entries.OrderBy(e => e.LocalDate).Select(e => e.ToDto()).ToList())).ToList(),
            tasks.Select(t => t.ToDto()).ToList(),
            sessions.Select(s => new ExportSession(s.Id, s.LocalDate, s.StartedAt, s.EndedAt, s.State,
                (int)SessionMath.Duration(s.Segments, now).TotalSeconds, s.HabitId, s.TaskId, s.AreaId, s.Note, s.IsManual,
                s.Segments.OrderBy(x => x.StartedAt).Select(x => new ExportSegment(x.StartedAt, x.EndedAt)).ToList())).ToList());
    }

    public async Task<byte[]> CsvZipAsync(CancellationToken ct)
    {
        var d = await BuildAsync(ct);
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "areas.csv", ["id", "name", "color", "is_archived"],
                d.Areas.Select(a => new object?[] { a.Id, a.Name, a.Color, a.IsArchived }));
            Add(zip, "habits.csv", ["id", "title", "goal", "kind", "target_minutes", "area_id", "reminder_time", "is_archived", "archived_on", "created_at_utc"],
                d.Habits.Select(h => new object?[] { h.Id, h.Title, h.Goal, h.Kind, h.TargetMinutes, h.AreaId, h.ReminderTime, h.IsArchived, h.ArchivedOn, h.CreatedAt }));
            Add(zip, "habit_schedules.csv", ["habit_id", "effective_from", "type", "days", "times_per_week"],
                d.Habits.SelectMany(h => h.Schedules.Select(s => new object?[] { h.Id, s.EffectiveFrom, s.Type, s.Days, s.TimesPerWeek })));
            Add(zip, "habit_entries.csv", ["habit_id", "date", "status", "source", "note"],
                d.Habits.SelectMany(h => h.Entries.Select(e => new object?[] { h.Id, e.LocalDate, e.Status, e.Source, e.Note })));
            Add(zip, "tasks.csv", ["id", "title", "date", "area_id", "estimated_minutes", "status", "completed_at_utc", "note"],
                d.Tasks.Select(t => new object?[] { t.Id, t.Title, t.LocalDate, t.AreaId, t.EstimatedMinutes, t.Status, t.CompletedAt, t.Note }));
            Add(zip, "focus_sessions.csv", ["id", "date", "started_at_utc", "ended_at_utc", "state", "duration_minutes", "habit_id", "task_id", "area_id", "is_manual", "note"],
                d.Sessions.Select(s => new object?[] { s.Id, s.LocalDate, s.StartedAt, s.EndedAt, s.State, Math.Round(s.DurationSeconds / 60.0, 1), s.HabitId, s.TaskId, s.AreaId, s.IsManual, s.Note }));
            Add(zip, "focus_segments.csv", ["session_id", "started_at_utc", "ended_at_utc"],
                d.Sessions.SelectMany(s => s.Segments.Select(x => new object?[] { s.Id, x.StartedAt, x.EndedAt })));
        }
        return ms.ToArray();
    }

    private static void Add(ZipArchive zip, string name, string[] header, IEnumerable<object?[]> rows)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)); // BOM so Excel reads UTF-8
        w.Write(string.Join(',', header) + "\r\n");
        foreach (var row in rows) w.Write(string.Join(',', row.Select(Csv)) + "\r\n");
    }

    /// <summary>RFC 4180 field: quote when it contains a comma, quote or line break; double inner quotes.</summary>
    public static string Csv(object? value)
    {
        var s = value switch
        {
            null => "",
            DateTime dt => dt.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            TimeOnly t => t.ToString("HH:mm", CultureInfo.InvariantCulture),
            bool b => b ? "true" : "false",
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "",
        };
        // Guard against spreadsheet formula injection from free-text fields.
        if (s.Length > 0 && "=+-@".Contains(s[0]) && value is string) s = "'" + s;
        return s.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }
}
