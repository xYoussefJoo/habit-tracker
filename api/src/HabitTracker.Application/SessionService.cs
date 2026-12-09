using HabitTracker.Domain;
using Microsoft.EntityFrameworkCore;

namespace HabitTracker.Application;

/// <summary>Focus sessions: start / pause / resume / finish, manual add and edit, and auto-complete (rules 4–7).</summary>
public sealed class SessionService(IAppDbContext db, UserContext me, IClock clock)
{
    public const string SessionOpenCode = "session_open";
    public const string OverlapCode = "session_overlap";
    public const string WrongStateCode = "session_state";

    // ---------- Live sessions ----------

    /// <summary>Rule 5: one open session at a time. With finishOpen the old one is finished first.</summary>
    public async Task<SessionDto> StartAsync(StartSessionInput input, bool finishOpen, CancellationToken ct)
    {
        await ValidateLinksAsync(input.HabitId, input.TaskId, input.AreaId, ct);
        ValidateNote(input.Note);

        var open = await OpenSessionQuery().FirstOrDefaultAsync(ct);
        if (open is not null)
        {
            if (!finishOpen)
                throw new ConflictException("A focus session is already running. Finish it before starting a new one.",
                    SessionOpenCode, new Dictionary<string, object?> { ["activeSessionId"] = open.Id });
            await FinishCoreAsync(open, null, ct);
        }

        var now = clock.UtcNow;
        var session = new FocusSession
        {
            Id = Guid.NewGuid(),
            UserId = me.UserId,
            StartedAt = now,
            State = SessionState.Running,
            LocalDate = await me.LocalDateForAsync(now, ct),
            HabitId = input.HabitId,
            TaskId = input.TaskId,
            AreaId = input.AreaId,
            Note = Clean(input.Note),
        };
        session.Segments.Add(new FocusSegment { Id = Guid.NewGuid(), SessionId = session.Id, StartedAt = now });
        db.FocusSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(session, ct);
    }

    public async Task<SessionDto?> ActiveAsync(CancellationToken ct)
    {
        var open = await OpenSessionQuery().FirstOrDefaultAsync(ct);
        return open is null ? null : await ToDtoAsync(open, ct);
    }

    /// <summary>Pause closes the open segment.</summary>
    public async Task<SessionDto> PauseAsync(Guid id, CancellationToken ct)
    {
        var s = await FindAsync(id, ct);
        if (s.State != SessionState.Running) throw WrongState("Only a running session can be paused.");
        CloseOpenSegment(s, clock.UtcNow);
        s.State = SessionState.Paused;
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(s, ct);
    }

    /// <summary>Resume opens a new segment.</summary>
    public async Task<SessionDto> ResumeAsync(Guid id, CancellationToken ct)
    {
        var s = await FindAsync(id, ct);
        if (s.State != SessionState.Paused) throw WrongState("Only a paused session can be resumed.");
        db.FocusSegments.Add(new FocusSegment { Id = Guid.NewGuid(), SessionId = s.Id, StartedAt = clock.UtcNow });
        s.State = SessionState.Running;
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(await FindAsync(id, ct), ct);
    }

    public async Task<SessionDto> FinishAsync(Guid id, FinishSessionInput input, CancellationToken ct)
    {
        ValidateNote(input.Note);
        var s = await FindAsync(id, ct);
        if (s.State == SessionState.Finished) throw WrongState("This session is already finished.");
        await FinishCoreAsync(s, input.Note, ct);
        return await ToDtoAsync(s, ct);
    }

    private async Task FinishCoreAsync(FocusSession s, string? note, CancellationToken ct)
    {
        var now = clock.UtcNow;
        CloseOpenSegment(s, now);
        s.State = SessionState.Finished;
        s.EndedAt = s.Segments.Max(x => x.EndedAt) ?? now;
        if (note is not null) s.Note = Clean(note);
        await db.SaveChangesAsync(ct);
        await RecomputeAutoCompleteAsync(s.HabitId, s.LocalDate, ct);
    }

    // ---------- History, manual add, edit, delete ----------

    public async Task<IReadOnlyList<SessionDto>> ListAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (to < from) throw ValidationException.For("to", "'to' must be on or after 'from'.");
        if (to.DayNumber - from.DayNumber > 370) throw ValidationException.For("to", "Pick a range of a year or less.");

        var sessions = await db.FocusSessions.AsNoTracking().Include(s => s.Segments)
            .Where(s => s.UserId == me.UserId && s.LocalDate >= from && s.LocalDate <= to)
            .OrderByDescending(s => s.StartedAt)
            .ToListAsync(ct);
        return await ToDtosAsync(sessions, ct);
    }

    /// <summary>Rule 7: manual sessions need end &gt; start and warn on overlap unless forced.</summary>
    public async Task<SessionDto> CreateManualAsync(SessionInput input, bool force, CancellationToken ct)
    {
        await ValidateLinksAsync(input.HabitId, input.TaskId, input.AreaId, ct);
        ValidateNote(input.Note);
        var (start, end) = await ToUtcRangeAsync(input, ct);
        if (!force) await EnsureNoOverlapAsync(start, end, null, ct);

        var session = new FocusSession
        {
            Id = Guid.NewGuid(),
            UserId = me.UserId,
            StartedAt = start,
            EndedAt = end,
            State = SessionState.Finished,
            LocalDate = await me.LocalDateForAsync(start, ct),
            HabitId = input.HabitId,
            TaskId = input.TaskId,
            AreaId = input.AreaId,
            Note = Clean(input.Note),
            IsManual = true,
        };
        session.Segments.Add(new FocusSegment { Id = Guid.NewGuid(), SessionId = session.Id, StartedAt = start, EndedAt = end });
        db.FocusSessions.Add(session);
        await db.SaveChangesAsync(ct);
        await RecomputeAutoCompleteAsync(session.HabitId, session.LocalDate, ct);
        return await ToDtoAsync(session, ct);
    }

    /// <summary>
    /// Edits a finished session. Changing the times replaces its segments with one segment
    /// (pauses inside an edited range are dropped). Auto-complete is recomputed for both the old and new habit/day.
    /// </summary>
    public async Task<SessionDto> UpdateAsync(Guid id, SessionInput input, bool force, CancellationToken ct)
    {
        var s = await FindAsync(id, ct);
        if (s.State != SessionState.Finished) throw WrongState("Finish the session before editing it.");
        await ValidateLinksAsync(input.HabitId, input.TaskId, input.AreaId, ct);
        ValidateNote(input.Note);
        var (start, end) = await ToUtcRangeAsync(input, ct);

        var timesChanged = !SameMinute(start, s.StartedAt) || !SameMinute(end, s.EndedAt!.Value);
        if (timesChanged && !force) await EnsureNoOverlapAsync(start, end, s.Id, ct);

        var (oldHabit, oldDate) = (s.HabitId, s.LocalDate);
        if (timesChanged)
        {
            db.FocusSegments.RemoveRange(s.Segments);
            db.FocusSegments.Add(new FocusSegment { Id = Guid.NewGuid(), SessionId = s.Id, StartedAt = start, EndedAt = end });
            s.StartedAt = start;
            s.EndedAt = end;
            s.LocalDate = await me.LocalDateForAsync(start, ct);
        }
        s.HabitId = input.HabitId;
        s.TaskId = input.TaskId;
        s.AreaId = input.AreaId;
        s.Note = Clean(input.Note);
        await db.SaveChangesAsync(ct);

        await RecomputeAutoCompleteAsync(oldHabit, oldDate, ct);
        if (s.HabitId != oldHabit || s.LocalDate != oldDate) await RecomputeAutoCompleteAsync(s.HabitId, s.LocalDate, ct);
        return await ToDtoAsync(await FindAsync(id, ct), ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var s = await FindAsync(id, ct);
        var (habit, date) = (s.HabitId, s.LocalDate);
        db.FocusSessions.Remove(s);
        await db.SaveChangesAsync(ct);
        await RecomputeAutoCompleteAsync(habit, date, ct);
    }

    // ---------- Rule 4: auto-complete ----------

    internal async Task RecomputeAutoCompleteAsync(Guid? habitId, DateOnly date, CancellationToken ct)
    {
        if (habitId is not { } hid) return;
        var habit = await db.Habits.FirstOrDefaultAsync(h => h.Id == hid && h.UserId == me.UserId, ct);
        if (habit is null || !ScheduleRules.IsActiveOn(habit, date)) return;

        var segments = await db.FocusSegments
            .Where(seg => db.FocusSessions.Any(s => s.Id == seg.SessionId && s.HabitId == hid
                && s.LocalDate == date && s.State == SessionState.Finished))
            .ToListAsync(ct);
        var total = SessionMath.Duration(segments, clock.UtcNow);
        var entry = await db.HabitEntries.FirstOrDefaultAsync(e => e.HabitId == hid && e.LocalDate == date, ct);

        switch (AutoComplete.Decide(habit, total, entry))
        {
            case AutoCompleteAction.MarkDone:
                if (entry is null)
                {
                    entry = new HabitEntry { Id = Guid.NewGuid(), HabitId = hid, LocalDate = date };
                    db.HabitEntries.Add(entry);
                }
                entry.Status = EntryStatus.Done;
                entry.Source = EntrySource.FocusSession;
                entry.UpdatedAt = clock.UtcNow;
                break;
            case AutoCompleteAction.Revert:
                db.HabitEntries.Remove(entry!);
                break;
            default:
                return;
        }
        await db.SaveChangesAsync(ct);
    }

    // ---------- Mapping ----------

    public async Task<IReadOnlyList<SessionDto>> ToDtosAsync(IReadOnlyList<FocusSession> sessions, CancellationToken ct)
    {
        if (sessions.Count == 0) return [];
        var zone = await me.ZoneAsync(ct);
        var labels = await LabelsAsync(sessions, ct);
        var now = clock.UtcNow;
        return sessions.Select(s => Map(s, zone, labels, now)).ToList();
    }

    private async Task<SessionDto> ToDtoAsync(FocusSession s, CancellationToken ct) => (await ToDtosAsync([s], ct))[0];

    private static SessionDto Map(FocusSession s, TimeZoneInfo zone, Dictionary<Guid, string> labels, DateTime now)
    {
        DateTime Local(DateTime utc) =>
            DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone), DateTimeKind.Unspecified);

        var open = s.Segments.FirstOrDefault(x => x.EndedAt is null);
        string? label = null;
        foreach (var id in new[] { s.HabitId, s.TaskId, s.AreaId })
            if (id is { } g && labels.TryGetValue(g, out var l)) { label = l; break; }

        return new SessionDto(
            s.Id, s.State, s.LocalDate,
            s.StartedAt, s.EndedAt, Local(s.StartedAt), s.EndedAt is { } e ? Local(e) : null,
            (int)SessionMath.ClosedDuration(s.Segments).TotalSeconds, open?.StartedAt,
            (int)SessionMath.Duration(s.Segments, now).TotalSeconds,
            s.HabitId, s.TaskId, s.AreaId, label, s.Note, s.IsManual, now);
    }

    private async Task<Dictionary<Guid, string>> LabelsAsync(IReadOnlyList<FocusSession> sessions, CancellationToken ct)
    {
        var habitIds = sessions.Where(s => s.HabitId != null).Select(s => s.HabitId!.Value).Distinct().ToList();
        var taskIds = sessions.Where(s => s.TaskId != null).Select(s => s.TaskId!.Value).Distinct().ToList();
        var areaIds = sessions.Where(s => s.AreaId != null).Select(s => s.AreaId!.Value).Distinct().ToList();

        var labels = new Dictionary<Guid, string>();
        foreach (var h in await db.Habits.Where(h => habitIds.Contains(h.Id)).Select(h => new { h.Id, h.Title }).ToListAsync(ct))
            labels[h.Id] = h.Title;
        foreach (var t in await db.Tasks.Where(t => taskIds.Contains(t.Id)).Select(t => new { t.Id, t.Title }).ToListAsync(ct))
            labels[t.Id] = t.Title;
        foreach (var a in await db.Areas.Where(a => areaIds.Contains(a.Id)).Select(a => new { a.Id, a.Name }).ToListAsync(ct))
            labels[a.Id] = a.Name;
        return labels;
    }

    // ---------- Helpers ----------

    private IQueryable<FocusSession> OpenSessionQuery() =>
        db.FocusSessions.Include(s => s.Segments)
            .Where(s => s.UserId == me.UserId && s.State != SessionState.Finished);

    private async Task<FocusSession> FindAsync(Guid id, CancellationToken ct) =>
        await db.FocusSessions.Include(s => s.Segments)
            .FirstOrDefaultAsync(s => s.Id == id && s.UserId == me.UserId, ct)
        ?? throw new NotFoundException("Session");

    private static void CloseOpenSegment(FocusSession s, DateTime now)
    {
        foreach (var seg in s.Segments.Where(x => x.EndedAt is null)) seg.EndedAt = now;
    }

    private async Task<(DateTime Start, DateTime End)> ToUtcRangeAsync(SessionInput input, CancellationToken ct)
    {
        var zone = await me.ZoneAsync(ct);
        DateTime start, end;
        try
        {
            start = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(input.StartLocal, DateTimeKind.Unspecified), zone);
            end = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(input.EndLocal, DateTimeKind.Unspecified), zone);
        }
        catch (ArgumentException)
        {
            throw ValidationException.For(nameof(input.StartLocal), "That time doesn't exist in your time zone (clock change).");
        }

        if (end <= start) throw ValidationException.For(nameof(input.EndLocal), "End must be after start.");
        if (end - start > TimeSpan.FromHours(24)) throw ValidationException.For(nameof(input.EndLocal), "A session can be at most 24 hours.");
        if (end > clock.UtcNow.AddMinutes(1)) throw ValidationException.For(nameof(input.EndLocal), "A session can't end in the future.");
        return (start, end);
    }

    private async Task EnsureNoOverlapAsync(DateTime start, DateTime end, Guid? exceptId, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var overlapping = await db.FocusSessions
            .Where(s => s.UserId == me.UserId && s.Id != exceptId
                && s.StartedAt < end && (s.EndedAt ?? now) > start)
            .Select(s => s.Id)
            .ToListAsync(ct);
        if (overlapping.Count > 0)
            throw new ConflictException("This overlaps another focus session. Save anyway?", OverlapCode,
                new Dictionary<string, object?> { ["overlappingIds"] = overlapping });
    }

    private async Task ValidateLinksAsync(Guid? habitId, Guid? taskId, Guid? areaId, CancellationToken ct)
    {
        if (habitId is not null && taskId is not null)
            throw ValidationException.For("TaskId", "Link a session to a habit or a task, not both.");
        if (habitId is { } h && !await db.Habits.AnyAsync(x => x.Id == h && x.UserId == me.UserId, ct))
            throw ValidationException.For("HabitId", "Habit not found.");
        if (taskId is { } t && !await db.Tasks.AnyAsync(x => x.Id == t && x.UserId == me.UserId, ct))
            throw ValidationException.For("TaskId", "Task not found.");
        if (areaId is { } a && !await db.Areas.AnyAsync(x => x.Id == a && x.UserId == me.UserId, ct))
            throw ValidationException.For("AreaId", "Area not found.");
    }

    private static void ValidateNote(string? note)
    {
        if (note is { Length: > 2000 }) throw ValidationException.For("Note", "Note is too long (max 2000 characters).");
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static bool SameMinute(DateTime a, DateTime b) => Math.Abs((a - b).TotalSeconds) < 60;

    private static ConflictException WrongState(string message) => new(message, WrongStateCode);
}
