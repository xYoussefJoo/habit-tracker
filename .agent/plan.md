# Plan: Best Habits insights + theme polish

Approved: 2026-12-14. Orchestrator: OpenCode. Specialists: Codex (`api/`), Gemini/agy (`web/`).

## Goal

Show the owner which habits they are strongest at, computed from real completion history, and make the
Insights experience feel best-in-class within the existing Daymark identity. Not a rebrand: brand tokens and
`docs/brand.md` stay authoritative.

## Contract (authoritative)

- `contracts/insights-habits.md` — endpoint, semantics, C# DTOs, TS mirrors, UI expectations.

## Role mapping (bridge env)

| Role | Owned paths | Handoff | Verify |
| --- | --- | --- | --- |
| Frontend (Gemini/agy) | `web/` | `.agent/handoff-fe.md` | `npm test`, `npm run lint`, `npm run build` in `web/` |
| Backend (Codex) | `api/` | `.agent/handoff-be.md` | `dotnet test`, `dotnet build` in `api/` |

Orchestrator owns `contracts/`, `.agent/`, root config, merges, and final verification.

## Tasks

### BE — standings endpoint

1. Add `HabitStandingDto` / `HabitStandingsDto` and `InsightsService.HabitStandingsAsync(int rangeDays, ct)`
   exactly per contract (scheduled + flexible semantics, skipped days, streak grace, focus minutes, ordering).
2. Add `GET /api/insights/habits` in `Endpoints.cs` (parse with `InsightsService.ParseRange`, validate 1..365).
3. Tests: new `HabitStandingsTests.cs` using the existing SQLite-in-memory + `FixedClock` pattern
   (`*_Tests.cs` in `api/tests/HabitTracker.Application.Tests`). Cover: rate + ranking, skipped exclusion,
   bonus not inflating rate, flexible weekly target, streak with today pending and unplanned gaps, focus
   minutes, invalid range, archived habits. Extend `EndpointTableTests` to assert the route exists.
4. Update `.agent/handoff-be.md`; commit on `agent/backend`.

### FE — Best Habits UI + drag

1. Mirror the contract types in `web/lib/types.ts`; add `useHabitStandings(rangeDays)` to `web/lib/queries.ts`
   with query key `["insights", "habits", rangeDays]`.
2. Add a "Habits you're strongest at" section to `web/components/InsightsView.tsx`:
   - top-3 podium (rank, rate, done/planned, current streak, area dot/name, flexible "weekly goal" chip);
   - accessible full ranking list with rate bars (`<ol>`, labels, `aria-hidden` decoration, table-free);
   - supportive empty + loading states; range = 7 days for "This week", 30 days otherwise.
3. Theme polish within brand: refine hierarchy/spacing/typography of the section with existing tokens
   (`bg-accent`, `bg-sage`, `text-muted`, `bg-highlight text-highlight-ink` only for small highlights), keep
   light/dark contrast AA, no color-only meaning, honor `prefers-reduced-motion`. Do not rewrite
   `docs/brand.md` or token values.
4. Add pure helper(s) with vitest coverage in `web/lib/` (e.g. supportive copy + rank labels).
5. Read `web/AGENTS.md` first (Next.js 16 rules). Update `.agent/handoff-fe.md`; commit on `agent/frontend`.

## Acceptance

- Contract JSON matches exactly; semantics proven by tests.
- `dotnet test` (api) green; `npm test`, `npm run lint`, `npm run build` (web) green.
- Only owned paths changed (plus each handoff). No contract or cross-role edits.
- Insights shows a meaningful ranking for seeded/dev data; empty state is kind.

## Verification (orchestrator)

Merge `agent/backend` then `agent/frontend` into `main`; rerun both gates at root; live smoke
`GET /api/insights/habits?range=30d` when SQL Server is available; record results here; clean worktrees.

## Known caveats

- Auth is intentionally disabled (`appsettings.json`) for the owner's single-user deployment.
- Live E2E needs a reachable SQL Server; unit/integration tests use SQLite in memory.
