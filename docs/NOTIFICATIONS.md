# Notifications

Habits sends **Web Push** notifications (phone, laptop) and keeps every notification in an **in-app inbox** (the bell). If push isn't set up, or a device can't receive it, reminders still show up in the inbox.

## The five types

Each one can be turned on or off in **Settings → Notifications**.

| Type | When | Skipped / cancelled when | Opens |
|---|---|---|---|
| Habit reminder | The habit's reminder time (set in Manage), on planned days. Flexible ("3× a week") habits get one each day until the weekly target is met. | The habit is already done or skipped that day, archived, no longer planned, or the day is over | `/day?date=…` |
| Evening planning nudge | "Plan tomorrow?" at the time you set | It can't be delivered the same evening (quiet hours) | Tomorrow's day |
| Daily review | "Here's your day" at the time you set | — | `/day?date=…` |
| Forgotten timer | A focus session has run longer than N hours (default 3) | The session was finished or discarded | `/focus` |
| Weekly summary | 09:00 on the first day of your week | — | `/insights` |

The text is composed **at send time**, so numbers are always current, the copy is short, and there's never guilt language.

## How it works

```
 habit / settings / session change ──► Planner (per user, next 48 h)
                                           │  upserts ScheduledNotification rows by DedupeKey
                                           ▼  e.g. habit:{id}:{date}, plan:{date}, timer:{sessionId}
 external scheduler (every 1–5 min) ──► POST /api/internal/dispatch-notifications
                                           │  1. plan all users  2. dispatch due rows
                                           ▼
                                       Dispatcher
                                         • claims each row with a conditional UPDATE (LockedUntil) → safe to run twice at once
                                         • re-checks the condition (done already? session finished?) → Cancel
                                         • quiet hours → move DueAt to the end of the window (or cancel, per type)
                                         • several released together after quiet hours → ONE push "N reminders while you were away"
                                         • sends to every device; 404/410 → delete that device; other errors → retry (max 3)
                                         • writes the inbox entry, marks Sent
```

**No background timer runs inside the app.** IIS on shared hosting stops idle apps, so the dispatcher is triggered from outside. As a backup, any signed-in API request also runs it (at most once a minute, after the response is sent), and saving a habit, schedule, setting or session re-plans that user right away.

## 1. Generate VAPID keys (once)

VAPID keys identify your server to the browsers' push services. Generate them once and keep them. If you change them, every device has to re-enable notifications.

```powershell
cd api
dotnet run --project src/HabitTracker.Api -- generate-vapid-keys
# Push__PublicKey=BH...
# Push__PrivateKey=...
```

On the server, set these environment variables (or the matching `appsettings.Production.json` values). **Never commit them.**

| Setting | Example |
|---|---|
| `Push__PublicKey` | from the command above |
| `Push__PrivateKey` | from the command above (secret) |
| `Push__Subject` | `mailto:you@example.com` (push services contact this address if something is wrong) |
| `Dispatch__Key` | a long random string, e.g. `[guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N")` |

Without the Push keys, push is disabled: the "Enable notifications" button returns a clear error, and the inbox still works. Without `Dispatch__Key`, the internal endpoint returns 404.

## 2. Set up the external scheduler

Have something call this every **1–5 minutes**, in either form:

```
POST https://YOUR-DOMAIN/api/internal/dispatch-notifications
X-Dispatch-Key: <your Dispatch__Key>
```
```
GET  https://YOUR-DOMAIN/api/internal/dispatch-notifications?key=<your Dispatch__Key>
```

Prefer the header when the scheduler supports it, because URLs end up in access logs. The response is JSON, e.g. `{"plan":{"added":2,...},"dispatch":{"sent":1,...}}`. A wrong or missing key returns **401**.

**Option A: MonsterASP.NET planned tasks (Premium).** Website → **Tasks** → URL with `?key=…` (their tasks only send GET), schedule `*/2 * * * *`. Full steps: `docs/DEPLOY.md` step 9.

**Option B: a free external cron service** (for example cron-job.org):
1. Create a job: URL as above, method **POST**, interval **every 5 minutes** (1 minute if allowed).
2. Add the request header `X-Dispatch-Key` with your key.
3. Save, then use "Run now" or check the job history. You should see HTTP 200 and the JSON above.

Pinging regularly also keeps the IIS app warm, so the first page load is faster.

## 3. Turn it on for each device

Permission is only requested when you tap a button, never on page load.

- **Android / Chrome / Edge / Firefox (laptop or phone):** Settings → Notifications → **Enable notifications on this device** → Allow. Then **Send test**.
- **iPhone / iPad (iOS 16.4+):** push only works from the Home Screen app.
  1. Open the site in **Safari**, tap **Share** → **Add to Home Screen**.
  2. Open **Habits from the Home Screen icon** (not from Safari).
  3. Settings → Notifications → **Enable notifications on this device** → Allow → **Send test**.

  The app detects this: in Safari it shows these steps instead of the button.
- **Blocked by mistake?** Allow notifications for the site in the browser's site settings (iPhone: Settings → Notifications → Habits), then come back.

Each browser or device is one subscription. A device that's uninstalled or reset is removed automatically the next time a push to it gets 404/410.

## Quiet hours

Set them in Settings, e.g. 22:00–07:00 (windows that cross midnight are fine). During quiet hours:

- **Habit reminders** wait until the end of the window, unless the habit's day ends first (then they're cancelled), or it gets done or skipped meanwhile.
- **Planning nudge** is cancelled if it can't go out the same evening.
- **Daily review, weekly summary, forgotten timer** wait until the end of the window.
- When several are released together, you get **one** push ("3 reminders while you were away") that opens the inbox. Each one is still listed in the inbox.

## Troubleshooting

| Symptom | Check |
|---|---|
| "Send test" says "Sent to 0 of 1" | The push service rejected it. Look at the server log. Usually wrong VAPID keys (changed after subscribing): turn off and on again on that device. |
| Nothing arrives at the reminder time | Is the scheduler calling the endpoint (200 in its history)? Is the habit's reminder time set, and is the habit planned that day? Is it already done? Quiet hours? |
| "Push notifications are not configured on the server" | `Push__PublicKey` / `Push__PrivateKey` are missing on the server. |
| iPhone shows no "Enable" button | It was opened in Safari, not from the Home Screen icon. |
| Chrome DevTools: "Push API not supported in incognito" | Expected. Use a normal window. |
