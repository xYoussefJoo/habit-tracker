# Contract: Best Habits standings

Status: **authoritative** — implementation in `api/` and `web/` must match this file.
Owner: OpenCode (orchestrator). Specialists must not edit this directory.

## Endpoint

`GET /api/insights/habits?range=30d`

- `range` — optional, default `30d`. Format `<days>d`, `1..365`. Invalid values return `400` (`ValidationException` → ProblemDetails).
- Auth: standard app cookie. When `Auth:Disabled` is true the owner is auto-signed-in.
- Response `200` (`camelCase`, enum-free):

```json
{
  "from": "2026-11-15",
  "to": "2026-12-14",
  "rangeDays": 30,
  "habits": [
    {
      "habitId": "0b7f6f5e-6e2a-4c55-9c1e-3d8f6a1b2c3d",
      "title": "Read",
      "areaId": null,
      "areaColor": null,
      "isFlexible": false,
      "planned": 20,
      "done": 18,
      "rate": 90,
      "currentStreak": 6,
      "focusMinutes": 320
    }
  ]
}
```

## Semantics

Window is inclusive: `to` = user's today, `from` = `today - (rangeDays - 1)`.

- **Planned (scheduled habits)** — a day counts when the schedule in effect is `Daily`, `Weekdays` (user's
  `WorkDays`) or `SpecificDays` and the day is active per `ScheduleRules.IsPlannedOn`. A `Skipped` entry
  removes the day from `planned` (same rule as `DayPlan.Totals`).
- **Planned (flexible / TimesPerWeek)** — each week starting on the user's `WeekStartsOn` that overlaps the
  window contributes its weekly target in full (the current partial week included). `done` counts `Done`
  entries inside that week and inside the window.
- **Done (scheduled)** — `Done` entries only on planned days. A `Done` on an unplanned day is a bonus and does
  **not** raise the rate.
- **rate** — `round(100 * done / planned)`, capped at 100; `null` when `planned == 0`.
- **currentStreak** — scheduled habits only: consecutive planned days with `Done`, walking backwards from
  today. Unplanned or `Skipped` days are skipped without breaking the streak; a planned day without `Done`
  breaks it. Today with no entry yet is a grace day (not counted, not breaking). Flexible habits report `0`.
- **focusMinutes** — completed focus time linked to the habit inside the window, running sessions counted up
  to now (same math as `InsightsService.Summary`).
- **Archived habits** — days on/after `ArchivedOn` never count; earlier days keep their plan.
- **Omission** — habits with `planned == 0 && done == 0` are omitted.
- **Ordering** — `rate` desc (`null` last), then `done` desc, then `focusMinutes` desc, then `title` asc.

## C# DTOs (owner: `api/src/HabitTracker.Application/InsightsService.cs`)

```csharp
public sealed record HabitStandingDto(
    Guid HabitId, string Title, Guid? AreaId, string? AreaColor, bool IsFlexible,
    int Planned, int Done, int? Rate, int CurrentStreak, int FocusMinutes);

public sealed record HabitStandingsDto(
    DateOnly From, DateOnly To, int RangeDays, IReadOnlyList<HabitStandingDto> Habits);
```

## TypeScript mirror (owner: `web/lib/types.ts`)

```ts
export interface HabitStanding {
  habitId: string;
  title: string;
  areaId: string | null;
  areaColor: string | null;
  isFlexible: boolean;
  planned: number;
  done: number;
  rate: number | null;
  currentStreak: number;
  focusMinutes: number;
}

export interface HabitStandings {
  from: IsoDate;
  to: IsoDate;
  rangeDays: number;
  habits: HabitStanding[];
}
```

## UI expectations (owner: `web/`)

- "Habits you're strongest at" section on the Insights page, using the existing `auth`-fetched query client.
- Top three shown as a podium; full ranking as an accessible ordered list with rate bars.
- Supportive Daymark voice (docs/brand.md): no guilt or streak-loss language; use existing design tokens,
  light + dark mode, WCAG AA, no color-only signals.
- Empty state when nothing has been planned yet.
