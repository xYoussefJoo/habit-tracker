using HabitTracker.Domain;

namespace HabitTracker.Domain.Tests;

public class SessionRuleTests
{
    private static readonly DateTime T0 = new(2026, 12, 9, 8, 0, 0, DateTimeKind.Utc);

    private static FocusSegment Seg(int fromMin, int? toMin) => new()
    {
        StartedAt = T0.AddMinutes(fromMin),
        EndedAt = toMin is null ? null : T0.AddMinutes(toMin.Value),
    };

    // ---- Duration is the sum of segments, from timestamps ----

    [Fact]
    public void Duration_sums_segments_and_skips_paused_gaps()
    {
        // 0–20 running, 20–30 paused, 30–45 running
        var segments = new[] { Seg(0, 20), Seg(30, 45) };
        Assert.Equal(TimeSpan.FromMinutes(35), SessionMath.Duration(segments, T0.AddHours(5)));
    }

    [Fact]
    public void Open_segment_runs_until_now_but_closed_duration_excludes_it()
    {
        var segments = new[] { Seg(0, 20), Seg(30, null) };
        Assert.Equal(TimeSpan.FromMinutes(30), SessionMath.Duration(segments, T0.AddMinutes(40)));
        Assert.Equal(TimeSpan.FromMinutes(20), SessionMath.ClosedDuration(segments));
    }

    // ---- Rule 7: overlap ----

    [Theory]
    [InlineData(0, 60, 30, 90, true)]    // partial
    [InlineData(0, 60, 60, 90, false)]   // touching end-to-start is fine
    [InlineData(0, 60, 10, 20, true)]    // contained
    [InlineData(0, 60, 61, 90, false)]   // after
    public void Rule7_detects_overlapping_ranges(int a0, int a1, int b0, int b1, bool expected) =>
        Assert.Equal(expected, SessionMath.Overlaps(T0.AddMinutes(a0), T0.AddMinutes(a1), T0.AddMinutes(b0), T0.AddMinutes(b1), T0.AddDays(1)));

    [Fact]
    public void Rule7_an_open_session_counts_as_running_until_now()
    {
        var now = T0.AddMinutes(50);
        Assert.True(SessionMath.Overlaps(T0.AddMinutes(40), T0.AddMinutes(45), T0, null, now));
        Assert.False(SessionMath.Overlaps(T0.AddMinutes(55), T0.AddMinutes(60), T0, null, now));
    }

    // ---- Rule 4: auto-complete ----

    private static Habit Timed(int target) => new() { Kind = HabitKind.Timed, TargetMinutes = target };

    private static HabitEntry E(EntryStatus s, EntrySource src) => new() { Status = s, Source = src };

    [Fact]
    public void Rule4_marks_done_when_target_reached()
    {
        Assert.Equal(AutoCompleteAction.MarkDone, AutoComplete.Decide(Timed(60), TimeSpan.FromMinutes(60), null));
        Assert.Equal(AutoCompleteAction.None, AutoComplete.Decide(Timed(60), TimeSpan.FromMinutes(59), null));
    }

    [Fact]
    public void Rule4_reverts_only_session_made_entries_when_below_target()
    {
        Assert.Equal(AutoCompleteAction.Revert,
            AutoComplete.Decide(Timed(60), TimeSpan.FromMinutes(30), E(EntryStatus.Done, EntrySource.FocusSession)));
        Assert.Equal(AutoCompleteAction.None,
            AutoComplete.Decide(Timed(60), TimeSpan.FromMinutes(30), E(EntryStatus.Done, EntrySource.Manual)));
    }

    [Fact]
    public void Rule4_leaves_manual_done_alone_and_upgrades_a_rest_day()
    {
        Assert.Equal(AutoCompleteAction.None,
            AutoComplete.Decide(Timed(60), TimeSpan.FromMinutes(90), E(EntryStatus.Done, EntrySource.Manual)));
        Assert.Equal(AutoCompleteAction.MarkDone,
            AutoComplete.Decide(Timed(60), TimeSpan.FromMinutes(90), E(EntryStatus.Skipped, EntrySource.Manual)));
    }

    [Fact]
    public void Rule4_ignores_check_habits()
    {
        var check = new Habit { Kind = HabitKind.Check };
        Assert.Equal(AutoCompleteAction.None, AutoComplete.Decide(check, TimeSpan.FromHours(3), null));
    }
}
