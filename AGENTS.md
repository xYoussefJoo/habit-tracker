# Agent workflow (Daymark)

This project is developed with a contract-first, multi-agent workflow. Orchestrator: OpenCode.
Specialists: Gemini/agy (frontend, `web/`) and Codex (backend, `api/`).

## Rules

1. **Contract first** — `contracts/` is authoritative. Read it before coding; never invent API shapes.
   Only the orchestrator edits `contracts/`, `.agent/`, root config, and merges.
2. **Strict ownership** — Frontend may only modify `web/` and `.agent/handoff-fe.md`. Backend may only modify
   `api/` and `.agent/handoff-be.md`. File a contract gap in `.agent/blockers.md` instead.
3. **Verification gate** — work is not done until its tests/lint/build pass:
   - `web/`: `npm test`, `npm run lint`, `npm run build`
   - `api/`: `dotnet test`, `dotnet build`
4. **Commits** — specialists commit on `agent/frontend` / `agent/backend`; the orchestrator merges.
   No destructive git operations (force-push, reset --hard, branch merges).
5. **No comments policy for generated edits** — match the files' existing style.

## Current work

- Plan: `.agent/plan.md`
- Contract: `contracts/insights-habits.md`
- Handoffs: `.agent/handoff-fe.md`, `.agent/handoff-be.md`
- Blockers: `.agent/blockers.md`

## Notes

- Frontend is Next.js 16 — read `web/AGENTS.md` and `web/node_modules/next/dist/docs/` before coding.
- Auth is intentionally disabled in `api/src/HabitTracker.Api/appsettings.json` for the owner's deployment.
