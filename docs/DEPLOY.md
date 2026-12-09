# Deploying Daymark to MonsterASP.NET

This puts the whole app on **one MonsterASP.NET website**: the ASP.NET Core API serves `/api/*`, and the Next.js static export is served from the same site, so cookies stay first-party and there's no CORS.

Menu names below match the MonsterASP.NET Control Panel (admin.monsterasp.net) and help docs as of December 2026. If a menu has moved, search the help center for the guide title shown in *italics*.

---

## 0. Pick a plan

| Need | Free | Premium |
|---|---|---|
| .NET 10, one site, one MSSQL database (1 GB) | ✅ | ✅ |
| Address | `yourname.runasp.net` | custom domain (e.g. `daymark.app`) |
| HTTPS | **activated by support** (open a ticket after the first deploy) | self-service, one click |
| Planned tasks (the reminder scheduler) | ❌ use a free external cron service | ✅ built in |
| Kept awake ("AlwaysRunning") | ❌ app sleeps after 3 h with no requests | on request |
| Database backups | manual `.bak` download | automatic daily |

**Free works fine for one person.** The external cron ping (step 9) also stops the app from falling asleep.

---

## 1. Create the website

1. Control Panel → **Websites** → **Create website**. Note its address (`https://….runasp.net`).
2. Open the website → **Scripting** → choose **.NET Core / .NET 10** (*Choose the .NET and PHP version*).

## 2. Create the database

1. Control Panel → **Databases** → create an **MSSQL** database on the **same plan** as the website (Free and Premium are separate environments).
2. Open the database → **Users** → **Connection string**. Copy the **local** one (the website reaches the database inside their network). It looks like:
   ```
   Server=dbXXXX.…; Database=dbXXXX; User Id=dbXXXX; Password=…; Encrypt=True; TrustServerCertificate=True; MultipleActiveResultSets=True;
   ```

You don't need to run migrations yourself: **the app applies them on startup.**

## 3. Prepare your secrets (on your computer)

```powershell
cd D:\New_Desktop\habit-tracker\api

# Web Push keys (keep these forever; changing them means every device re-enables notifications)
dotnet run --project src/HabitTracker.Api -- generate-vapid-keys

# A long random key for the reminder scheduler
[guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N")
```

Pick a **strong password** (12+ characters) for your account. It's used once to create your user.

Save all of these in your password manager. **Never commit them.**

## 4. Set environment variables

Website → **Scripting** → **Environment variables** (*Set environment variables*). Add each one, then click **Restart application**:

| Name | Value |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__Default` | the **local** connection string from step 2 |
| `Seed__Email` | your email (your login) |
| `Seed__Password` | your strong password. **Remove it after step 7.** |
| `Push__PublicKey` | from step 3 |
| `Push__PrivateKey` | from step 3 |
| `Push__Subject` | `mailto:you@example.com` |
| `Dispatch__Key` | the random key from step 3 |

The double underscore `__` means "nested setting" (`ConnectionStrings__Default` = `ConnectionStrings:Default`). These variables live in the Control Panel, not in your files, so deploys don't overwrite them.

> **Why there's no `DataProtection` setting:** the app stores its cookie-encryption keys in the website's persistent `private` folder automatically (`../private/keys`), as MonsterASP.NET recommends (*ASP.NET Core Data Protection keys*). Deploys don't touch that folder, so you stay signed in across restarts and updates.

## 5. Build

```powershell
cd D:\New_Desktop\habit-tracker
.\build.ps1
```

It builds the web app, copies it into the API's `wwwroot`, and publishes everything into **`.\publish`**. Production settings come from step 4, so no `appsettings.Development.json` is included.

## 6. Upload

### Option A: SFTP with FileZilla (works everywhere)

1. Website → **Deploy** → the **FTP/SFTP access** card shows the server, port, login and password. Use **SFTP** (or FTPS), not plain FTP.
2. FileZilla → Site Manager → New site → paste them → Connect.
3. **First time:** upload the **contents** of `.\publish` into the server's **`/wwwroot`** folder. `HabitTracker.Api.dll` and `web.config` must sit directly in `/wwwroot`; the app's own `wwwroot` folder ends up at `/wwwroot/wwwroot`. Anything outside `/wwwroot` isn't served (403).
4. **Updates:** a running app locks its files ("550 file in use"):
   1. Upload an empty file named **`app_offline.htm`** into `/wwwroot` (or click **Stop** in the Control Panel).
   2. Upload the new `.\publish` contents and overwrite.
   3. Delete `app_offline.htm` (or click **Start**).

### Option B: Visual Studio Web Deploy

1. Website → **Deploy** → **Visual Studio access** → switch **WebDeploy** to **Enabled** → **Download publish profile**.
2. Run `.\build.ps1 -SkipPublish` first, so the site is in `wwwroot`. Visual Studio doesn't build the Next.js part.
3. Visual Studio → right-click **HabitTracker.Api** → **Publish** → **Import profile** → choose the `.publishSettings` file.
4. **Leave the "Database" and "Entity Framework Migrations" sections empty.** The connection string comes from step 4, and the app migrates itself.
5. **Publish.** Web Deploy handles locked files for you.

## 7. Turn on HTTPS, then sign in

The app needs HTTPS: its cookies are HTTPS-only, and service workers and push only work on HTTPS.

- **Free:** after the first upload, open a **support ticket** asking them to activate HTTPS for your `runasp.net` site (*Let's Encrypt HTTPS*).
- **Premium:** website → **HTTPS** → **Enable HTTPS** next to the domain → confirm. It can take up to 10 minutes.
- When `https://` works, switch **HTTPS Redirect** to **Enabled** on the same page. The certificate renews itself.

Then:
1. Open `https://your-site/` → sign in with `Seed__Email` / `Seed__Password`.
2. **Delete the `Seed__Password` variable** and restart the application. The user already exists, and the seed only runs when there are no users.
3. Settings → check your **time zone** (default `Africa/Cairo`), day start and work days → Save.

## 8. Custom domain (Premium)

1. Website → **Domains** → add your domain (*Add a custom domain*).
2. At your registrar, point DNS to MonsterASP.NET with the **A** or **CNAME** record shown in the Control Panel.
3. When DNS has updated, go to **HTTPS** → **Enable HTTPS** for the new domain, then turn on **HTTPS Redirect**.

## 9. Reminder scheduler (every 1–5 minutes)

Reminders are sent when something calls the dispatch endpoint (`docs/NOTIFICATIONS.md` explains why there's no background timer).

**Premium: built-in planned task.** Website → **Tasks** → new task (*Schedule a planned task*):
- URL: `https://your-site/api/internal/dispatch-notifications?key=YOUR_DISPATCH_KEY`
- Schedule: `*/2 * * * *` (every 2 minutes; `* * * * *` = every minute)
- Click **Run** once, then check the **Last run** column for **200**.

Their tasks send a GET, so the key goes in the URL. That's what their docs recommend, and the app accepts it.

**Free: external cron** (for example cron-job.org):
- URL: `https://your-site/api/internal/dispatch-notifications`
- Method **POST**, header `X-Dispatch-Key: YOUR_DISPATCH_KEY`. This is better than putting the key in the URL, because headers don't end up in access logs.
- Every 5 minutes (or 1 if allowed). Use "Run now" and look for 200 plus JSON like `{"plan":…,"dispatch":…}`.

A wrong or missing key returns **401**. If `Dispatch__Key` isn't set at all, the endpoint returns **404**.

## 10. Backups

- **Database:**
  - **Premium:** automatic daily backups, with one-click restore.
  - **Free:** create and download a **`.bak`** yourself from the database page in the Control Panel (*Databases* guides). Do it monthly, or before big changes.
- **Your data in a portable format:** Daymark → **Settings → Your data → JSON / CSV**. That's a full export you can keep anywhere.
- **Secrets:** keep the VAPID keys and the dispatch key in your password manager. With the database plus those, you can rebuild everything.

## 11. Troubleshooting

| Symptom | Fix |
|---|---|
| **HTTP 500.30** on start | Usually a missing or wrong `ConnectionStrings__Default`. Check the Control Panel **Logs**, or set `stdoutLogEnabled="true"` in `web.config` temporarily and read `logs/stdout*`. |
| Can't sign in / sign-in loops | The site is on `http://`. Turn on HTTPS (step 7). |
| Signed out after every restart | The `private/keys` folder isn't writable. Ask support, or set `DataProtection__KeysPath` to another writable folder outside `/wwwroot`. |
| **403 Forbidden** | The files aren't directly inside `/wwwroot` on the server. |
| "550 file in use" while uploading | Use `app_offline.htm` or **Stop** first (step 6A). |
| First load after a quiet night is slow | The app slept (3 h idle). The cron ping keeps it awake. Premium can ask support for AlwaysRunning. |
| "Push notifications are not configured" | `Push__PublicKey` / `Push__PrivateKey` are missing. |
| Reminders never arrive | Check the scheduler's run history for 200, and see `docs/NOTIFICATIONS.md` → Troubleshooting. |
| **"A new version is available"** after deploying | Expected. Tap **Reload**. |

---

# Installing Daymark (PWA)

Daymark installs like an app from the browser. There's no app store involved.

### iPhone / iPad (iOS 16.4 or later)
1. Open your Daymark address in **Safari** (it must be Safari).
2. Tap **Share** → **Add to Home Screen** → **Add**.
3. **Open Daymark from the new icon.** From now on, always use the icon.
4. Sign in → **Settings → Notifications → Enable notifications on this device** → Allow → **Send test**.

On iPhone, notifications only work in the Home Screen app, not in a Safari tab. The app shows these steps when it's opened in Safari.

### Android (Chrome)
1. Open your Daymark address in **Chrome** → sign in.
2. Tap **⋮** → **Install app** (or **Add to Home screen**). An install banner may also appear.
3. Open Daymark from the icon → **Settings → Notifications → Enable** → Allow → **Send test**.

### Laptop (Chrome or Edge, Windows/macOS)
1. Open your Daymark address → sign in.
2. Click the **install icon** in the address bar (a monitor with a down arrow), or the menu → **Install Daymark** (Edge: **Apps → Install this site as an app**).
3. It opens in its own window and appears in the Start menu / Launchpad.
4. **Settings → Notifications → Enable** → Allow → **Send test**. If nothing shows up, check that the OS allows notifications for the browser (Windows: Settings → System → Notifications).

**Every device is set up separately.** Settings shows how many devices are set up. When a device is reset or the app is removed, it drops off automatically after its next failed push.
