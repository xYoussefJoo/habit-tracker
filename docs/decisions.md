# Decisions log

Choices made where the build prompt didn't specify, or where it conflicted with a platform limit.

## Phase 0 (2026-12-09)

### Platform conflicts
1. **CSP with Next.js static export.** Next.js puts inline `<script>` tags in the exported HTML. We compute SHA-256 hashes of every inline script at build time and add them to the `script-src` directive. No `'unsafe-inline'` for scripts.
2. **Antiforgery with no server rendering.** `GET /api/auth/antiforgery` sets a readable `XSRF-TOKEN` cookie. The client sends it back in the `X-XSRF-TOKEN` header on every state-changing request.
3. **Dispatcher locking with no provider-specific SQL.** Each notification row is claimed with a conditional update (`ExecuteUpdate … WHERE Status = 'Pending'`). It works on SQL Server and PostgreSQL and is safe when two dispatches run at the same time.
4. **Opportunistic planning and dispatch.** Runs inline on authenticated requests, at most once per minute (timestamp check), with a small time budget. No fire-and-forget work, because IIS can stop it.

### Architecture
5. **.NET 10 (LTS)**, Minimal APIs grouped by feature.
6. **Clean Architecture** (owner's choice): Domain / Application / Infrastructure / Api projects, plus tests. Business rules live in Domain/Application so they can be tested without a database.
7. **Web Push library:** `Lib.Net.Http.WebPush`.
8. **Week view drag-and-drop:** `@dnd-kit` (supports touch).
9. **Every table has `UserId`** (not in the spec model), so every query can be scoped to the signed-in user.
10. **FocusSession links:** Area, Habit and Task are all optional. A session can have an Area plus at most one of Habit or Task (enforced by a CHECK constraint).
11. **FocusSession.LocalDate** is stored when the session starts (rule 6), so day queries don't convert time zones.
12. **Overlap warning (rule 7):** the API returns `409` ProblemDetails, and the client re-sends with `?force=true` to override.
13. **CSV export:** a `.zip` with one CSV per table.
14. **TimesPerWeek** progress uses the *current* WeekStartsOn setting, including for past weeks.
15. **Before a habit's first schedule** (or before CreatedAt), the habit is not planned.

### Owner answers
16. **Quiet hours.** Notifications that fall in quiet hours are delayed, with these rules:
    - Habit reminders: delivered after quiet hours unless the habit's day is over or it's already Done/Skipped. Then they are cancelled.
    - Evening planning nudge: cancelled if it can't be delivered the same evening.
    - Daily review, weekly summary, forgotten timer: delayed until quiet hours end.
    - If more than one notification is released when quiet hours end, send **one combined push** ("N reminders while you were away") that links to the inbox. Each one still appears separately in the in-app inbox.
17. **Default week start is Monday** (it can be changed in Settings). This overrides the spec's default of Saturday.
18. **Start fresh in v1.** No Notion import.
19. **Repo:** a new **private** GitHub repo, `xYoussefJoo/habit-tracker`. The owner makes all commits.

## Phase 1 (2026-12-09)

20. **Packages pinned to the 10.0 line** (EF Core / Identity 10.0.16). NuGet's latest is EF Core 11, which needs .NET 11 (not LTS).
21. **`Task` entity is called `PlannedTask`** in code (table `Tasks`). This avoids a clash with `System.Threading.Tasks.Task`. The API still says "task".
22. **`Habit.ArchivedOn` (local date)** was added so rule 8 can be exact: days before archiving keep their plan and stats, and days from that date on don't count. Unarchiving clears it.
23. **"Weekdays" schedule = `UserSettings.WorkDays`**, default **Sunday–Thursday** (the work week in Egypt). It can be changed in Settings. *SpecificDays* covers any other pattern.
24. **Area, Habit and Task links use NO ACTION in the database.** SQL Server rejects a second cascade path from `AspNetUsers` (error 1785). The services clear the links with `ExecuteUpdate` before deleting an area, habit or task. History is kept, just without the link.
25. **Enums are stored as strings** (readable, the same on SQL Server and PostgreSQL). `WeekDays` and `DayOfWeek` are stored as ints. JSON uses enum names (for example `"Daily"`, `"Monday, Friday"`).
26. **Rule 10:** habit entries can be set for today and past dates, and future dates are rejected (400). Tasks can be planned on any date.
27. **Adding a schedule with the same EffectiveFrom as an existing one replaces it** (unique on HabitId + EffectiveFrom).
28. **Flexible (TimesPerWeek) habits** don't appear in the day's habit list or totals, only in the weekly strip. The week's target comes from the schedule in effect on the last day of the week.
29. **Child tables** (HabitSchedules, HabitEntries, FocusSegments) are scoped through their parent's `UserId`. Every root table has `UserId`.
30. **Antiforgery tokens are tied to the signed-in identity.** The client must call `GET /api/auth/antiforgery` again after login and logout.
31. **CSP:** `style-src` allows `'unsafe-inline'` (Next.js emits inline style attributes). Scripts use only build-time hashes.
32. **`GET/PUT /api/settings`** was added for time zone, day start, week start and work days. The spec only listed `/notifications/settings`, and Phase 5 will reuse the same settings row.
33. **Seed user:** set `Seed__Email` and `Seed__Password` as environment variables (or user-secrets) on first run. They're only read when no user exists. Login uses lockout (5 failures, then 15 minutes) and a 10-per-minute rate limit per IP.

## Phase 2 (2026-12-09)

34. **Next.js 16.5 config is split by phase.** `next build` uses `output: 'export'` with `cacheComponents` and `partialPrefetching` turned off, because static export doesn't support them. `next dev` instead proxies `/api` to `https://localhost:7555` (set `API_DEV_URL` to change it), because rewrites can't be combined with export.
35. **ASP.NET serves the export.** `/day` maps to `day.html`, an unknown non-API path gets `index.html`, and an unknown `/api/*` path gets a ProblemDetails 404. `/_next/static/*` is cached as immutable, and HTML is `no-cache`.
36. **Segment prefetch files are flattened after export.** The Next 16 export writes `manage/__next.manage/__PAGE__.txt`, but the client requests `manage/__next.manage.__PAGE__.txt`. `web/scripts/flatten-segments.mjs` writes the flat copies. Without it, link prefetches return 404.
37. **CSP hashes change on every build** (inline scripts include the build ID). The API reads `wwwroot/csp-hashes.txt` at startup, so it must restart after new files are copied. A deploy does that anyway.
38. **"Today" always comes from the API** (time zone + day start). The client never computes it from the browser clock. Date math in the client is done in UTC on `YYYY-MM-DD` strings.
39. **The Day view shows planned habits first.** Unplanned ones sit in a collapsed "Not planned for this day" list, where completing one counts as a bonus. Future days can be viewed and tasks planned, but habit toggles are disabled.
40. **Settings in Phase 2:** time zone, day start, week start, work days, and sign-out. Notifications, quiet hours and export come in Phases 4–5.
41. **No web fonts:** the system font stack keeps the CSP simple (`font-src 'self'`) and the app fast.
42. **Windows PowerShell 5.1 note for scripts:** `build.ps1` uses `$ErrorActionPreference = "Continue"` and checks `$LASTEXITCODE`, because 5.1 turns npm's stderr output into terminating errors.

## Phase 3 (2026-12-09)

43. **Rule 5 (one open session) is enforced twice:** a filtered unique index in the database, and a 409 `session_open` from `POST /sessions/start`. The client then asks "Finish it and start this one?" and retries with `?finishOpen=true`, which finishes the old session in the same request.
44. **409s carry a machine-readable `code`** (`session_open`, `session_overlap`, `session_state`) in ProblemDetails, so the client knows which prompt to show.
45. **Timer:** the API returns `closedSeconds`, `openSegmentStartedAt` and `serverNow`. The client computes `closed + (now + offset − openSegmentStart)`, with `offset = serverNow − dataUpdatedAt`. A wrong device clock doesn't skew it. The active session refetches when the window regains focus or becomes visible.
46. **Manual add/edit uses the user's local wall time** (`startLocal`/`endLocal`), converted on the server with their time zone. Responses include both UTC instants and `*Local` display times, so the browser never converts time zones. An end time earlier than the start means the next day.
47. **Manual sessions:** end must be after start, at most 24 h, and not in the future. Overlap returns 409 `session_overlap`, and `?force=true` saves anyway (rule 7). An open session counts as running until now.
48. **Editing a session's times replaces its segments with one segment.** Pauses inside an edited range are dropped. Only finished sessions can be edited. Open ones can be discarded.
49. **Auto-complete (rule 4):** only *finished* sessions count. Reaching the target creates a Done entry with Source=FocusSession, or upgrades a rest day to Done. Falling below the target removes only FocusSession entries. A manual Done is never touched. Known edge: if a rest day was upgraded and the time is then removed, the day becomes "no entry" rather than going back to "rest day".
50. **SQL Server drops `DateTimeKind`.** An EF converter marks every stored `DateTime` as UTC, so JSON always ends with `Z`.
51. **Focus is its own tab** (5 tabs on phone). History is at `/sessions?week=`. An active-session banner shows on every screen except Focus.

## Phase 4 (2026-12-09)

52. **Rolling 7- and 30-day rates use complete days only** (they end yesterday), so an unfinished today never drags them down. They count **habits only**, matching the copy "18 of your last 21 planned habits". Day and week tiles show habits, and habits + tasks separately.
53. **Focus grouped by area** uses the session's area, falling back to the linked habit's or task's area. Time with no link is shown as "No habit / No task / No area".
54. **Charts follow the dataviz method.** Single numbers are stat tiles. Focus breakdown and focus per day use **one hue** (magnitude), with no legend because there's one series. The area's own color is only a dot next to its label. Every mark has a hover/focus tooltip, there's a table view, and the filters sit in one row above the charts.
55. **Consistency calendar:** a sequential one-hue ramp. Light is `#9bbfb1 → #2a6b53` and dark is `#356353 → #62c9a1`. The dark steps were chosen separately, not flipped. Both were **validated** with `validate_palette.js --ordinal` (monotone, single hue, light end ≥ 2:1 on the surface). "Nothing planned" is a dashed outline, so it isn't confused with "planned, 0 done". A bonus on an unplanned day shows as level 1. Each cell has a label and keyboard focus.
56. **The supportive copy never mentions streaks, failures or misses.** A test enforces this.
57. **Export:** `GET /api/export?format=json` returns indented camelCase JSON with enums as names. `format=csv` returns a zip with one CSV per table: UTF-8 with BOM (for Excel), RFC 4180 quoting, and free-text cells that start with `= + - @` prefixed with `'` (spreadsheet formula-injection guard). Both are downloaded as attachments, and both require sign-in.
58. **Phone tab bar: Today, Focus, Week, Insights, More.** "More" links to Manage, Focus history and Settings. The desktop sidebar lists everything directly.

## Phase 5 (2026-12-09)

59. **Push library: `Lib.Net.Http.WebPush` 3.3.1** (targets .NET 6+, runs on .NET 10). VAPID keys are generated by the app itself (`generate-vapid-keys`, P-256 via `ECDsa`), so no Node tooling is needed.
60. **Planner = rolling 48 h, matched by DedupeKey.** Sent and failed rows are never touched. Future pending rows that are no longer wanted are cancelled. Cancelled rows can be revived. Rows held by quiet hours are left alone. Message text is composed **at send time**; the row only stores ids and a date.
61. **Dispatcher claims each row with a conditional UPDATE on `LockedUntil`** (2-minute lease), so it works on any provider and two runs never send the same row. Added columns: `LockedUntil` and `Deferred` (migration `NotificationClaims`).
62. **Delivery:** "sent" if any device accepted it, or if there are no devices (inbox only). 404/410 deletes the subscription. Other errors count against the device and retry with a short backoff, failing after 3 attempts (and then no inbox entry is written).
63. **Weekly summary at 09:00** on the week-start day (not a separate setting). **Flexible habits** with a reminder are reminded daily until the weekly target is met. **A reminder time before the day start** belongs to the next calendar day (e.g. 01:00 with a 04:00 day start).
64. **Backup trigger on requests:** after the response is sent (`Response.OnCompleted`), in its own DI scope, with a 5-second budget. At most once a minute (process-wide). Plus an immediate re-plan of the current user after a successful POST/PUT/DELETE on habits, settings or sessions.
65. **`POST /api/internal/dispatch-notifications`** sits outside the cookie/antiforgery group and checks `X-Dispatch-Key` with a constant-time comparison. Without a configured key it returns 404.
66. **PWA:**
    - **Service worker:** precaches the app's pages. `/_next/static` is cache-first (content-hashed). Pages and route payloads are network-first with a cache fallback. `/api` is never cached.
    - **Offline first visit:** the page sends the assets it already loaded to the service worker, so even the first visit works offline later.
    - **Updates:** the build stamps a build ID into `sw.js`. A new version waits until the user taps "Reload" (no automatic `skipWaiting`).
67. **Permission is only requested from a tap** (Settings, or the dismissible card on Today). iPhone/iPad in Safari (iPadOS detected as "Mac + touch") get Add to Home Screen steps instead of the button.
68. **Icons are generated by `web/scripts/make-icons.mjs`** (no image libraries) and committed. The maskable icon keeps the mark inside the 80% safe zone.
69. **Endpoint-table test:** builds the real route table so binding errors (like a DELETE body without `[FromBody]`) fail a test instead of crashing at startup.
70. **Note for local testing on Windows:** Git Bash's `date` has no time-zone database (`TZ=Africa/Cairo` silently gives UTC). Use .NET or PowerShell for local times.

## Visual identity: Daymark (2026-12-09)

71. **The app is named Daymark** (title, manifest, sidebar, login, notification fallback title). The full identity is in `docs/brand.md`.
72. **The five brand colors are mapped to roles:** accent = Forest, bg = Cream, highlight = Amber, sage = Sage, text = Ink. The only extra tokens are for readable contrast (muted, surface, warn shades) and errors (danger). Dark mode uses its own derived steps, checked separately.
73. **Amber is decorative in light mode** (2:1 on cream). It is only used as a fill behind ink text, or next to a label that says the same thing.
74. **Calendar ramp rebuilt from forest** and re-validated (light `#A0BDAB→#315C47`, dark `#375745→#8CC4A5`).
75. **Icons are rendered from the SVG mark** (master, maskable, Apple, badge) with headless Chrome. `favicon.ico` replaces the create-next-app default. The old `make-icons.mjs` was removed so it can't overwrite the brand icons.

## Phase 6: deployment (2026-12-09)

76. **Data Protection keys are persisted** to `../private/keys` (the MonsterASP.NET site's persistent `private` folder, untouched by deploys) outside Development. Override with `DataProtection__KeysPath`. Without this, shared IIS keeps the keys in memory only, so every restart or idle sleep would sign you out and break antiforgery. Verified locally: the same cookie still works after restarting a Production build.
77. **The dispatch endpoint also accepts `GET ?key=`**, because MonsterASP.NET planned tasks only send GET. POST with the header is still preferred (it keeps the key out of logs). Both use the same constant-time check, and a prefix of the key is rejected.
78. **`appsettings.Development.json` and `appsettings.Example.json` are not published.** Production config comes only from Control Panel environment variables.
79. **Plan guidance:** Free works for one person (external cron + manual `.bak`). Premium adds a custom domain, self-service HTTPS, planned tasks and automatic backups. On Free, HTTPS is activated by support after the first deploy, and the app needs HTTPS before you can sign in.
80. **Upload method:** SFTP with `app_offline.htm` for updates (works without Visual Studio). Visual Studio Web Deploy is documented as an alternative: run `build.ps1 -SkipPublish` first, and leave the EF migrations section empty (the app migrates on startup).

## Theme v2 + live deploy (2026-12-09)

81. **Theme v2 uses the same five colors with more presence.**
    - The forest sidebar, hero cards (today's plan, the timer, the session banner, login), and the amber progress line on a deeper-forest track.
    - Fraunces and DM Sans via `next/font`, self-hosted, so the CSP is unchanged.
    - Pill buttons, a sage pill for the active phone tab, and 3:1 rings on unchecked circles.
    - All new pairs are contrast-checked (`docs/brand.md`).
82. **`deploy.ps1`** deploys with Web Deploy (`msdeploy`) from the site's `.publishSettings`.
    - `-FirstDeploy` asks for the database connection string and the login password with hidden input. It writes `appsettings.Production.json` **only into the publish folder**, deploys, waits for startup, then removes the seed password from the server.
    - Updates keep the server's settings file, the `.well-known` folder (HTTPS certificate challenges) and the logs.
    - The secrets go to `..\daymark-secrets.txt`, outside the repo.

## Live (2026-12-09)

83. **Live at https://mytrackerhabit.runasp.net** (MonsterASP.NET, site116145).
84. **`GET /api/health`** is public. It returns only `{status, database, checkedAt}` (200 ok / 503 degraded) and is used by `deploy.ps1` to wait for startup.
85. **Login switched off at the owner's request (temporary):** `"Auth": { "Disabled": true }` in `appsettings.json`.
    - Unauthenticated requests act as the single user. Antiforgery stays on, and the dispatch endpoint still needs its key.
    - **Anyone with the URL can read and change the data**, export it included.
    - To restore login, set it to `false` (or add the env var `Auth__Disabled=false` on the server) and redeploy. Settings shows a notice while it's on.

## Later ideas
- Week view: let the page grow wider than the reading width on large screens so the 7 columns have more room.
- CSV import (for example, history exported from Notion as CSV).
