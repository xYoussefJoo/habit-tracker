# Backend handoff (Codex)

Last task: Best Habits standings endpoint (contract: contracts/insights-habits.md).
Branch: agent/backend. Implemented by OpenCode after the Codex run timed out on repeated
"Reconnecting..." errors without producing any changes (approved fallback).

## Changed files

- `api/src/HabitTracker.Application/InsightsService.cs` — added `HabitStandingDto`,
  `HabitStandingsDto`, `HabitStandingsAsync(rangeDays, ct)`, and the private `CurrentStreak` helper.
- `api/src/HabitTracker.Api/Endpoints.cs` — added `GET /api/insights/habits` (uses `InsightsService.ParseRange`).
- `api/tests/HabitTracker.Application.Tests/HabitStandingsTests.cs` — new tests for ranking/omission,
  skipped days + bonus, flexible weekly targets, streak grace/gaps, focus minutes, archived history,
  and invalid ranges.
- `api/tests/HabitTracker.Application.Tests/EndpointTableTests.cs` — asserts the new route builds.

## Contracts used

- `contracts/insights-habits.md` (authoritative): window `from = today - (rangeDays - 1)`; scheduled
  planned days via `ScheduleRules.IsPlannedOn` with `Skipped` removed; flexible `TimesPerWeek` weekly
  targets counted in full per overlapping week from `WeekStartsOn`; `Done` on unplanned days is a bonus
  only (not counted); `rate = round(100*done/planned)` capped at 100, null when `planned == 0`;
  streak walks back from today with today grace, skipping unplanned/skipped days; flexible streak 0;
  focus minutes via `SessionMath.Duration`; archived days on/after `ArchivedOn` excluded; omit
  `planned == 0 && done == 0`; order rate desc (null last), done desc, focus desc, title asc.
- Notes: entries are loaded for all past dates (not just the window) so streaks longer than the range
  stay accurate. `isFlexible` = habit has a `TimesPerWeek` schedule (not archived-aware, matching the
  weekly-target lookups).

## Verification

From `api/` in `.wt/backend`:

- `dotnet test HabitTracker.slnx` — Passed: Domain 24/24, Application 72/72 (96 total).
- `dotnet build HabitTracker.slnx --no-restore` — 0 warnings, 0 errors.

## Notes / blockers

- Codex CLI failed before editing anything (network reconnects); no partial backend changes existed.
- Live smoke of `GET /api/insights/habits?range=30d` requires the app's SQL Server; not run here.
