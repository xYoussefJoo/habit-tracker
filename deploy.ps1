<#
.SYNOPSIS
  Builds Daymark and deploys it to MonsterASP.NET with Web Deploy (msdeploy).

.DESCRIPTION
  -FirstDeploy : asks (hidden input) for the database connection string and your login password,
                 generates the Web Push + dispatch keys, writes appsettings.Production.json ONLY into
                 the publish folder (never the repo), deploys, waits for the app to start (migrations +
                 your user are created), then removes the seed password from the server.
  (default)    : update deploy. Keeps the server's appsettings.Production.json, the HTTPS challenge
                 folder and logs. No passwords needed.

  Secrets created here are saved to ..\daymark-secrets.txt (outside the repo). Move them to a
  password manager.

.EXAMPLE
  .\deploy.ps1 -FirstDeploy
  .\deploy.ps1
#>
param(
    [string]$PublishSettings = "D:\New_Downloads\mytrackerhabit.runasp.net-WebDeploy.publishSettings",
    [switch]$FirstDeploy,
    [switch]$SkipBuild,
    # Recovery for a first deploy whose connection string had a masked password (*****):
    # asks only for the real database password, fixes the server settings, then finishes the first deploy.
    [switch]$FixDatabasePassword
)

$ErrorActionPreference = "Continue"   # Windows PowerShell 5.1 treats native stderr as errors; check exit codes instead.
$root = $PSScriptRoot
$publish = Join-Path $root "publish"
$secretsFile = Join-Path (Split-Path $root -Parent) "daymark-secrets.txt"
$msdeploy = "C:\Program Files\IIS\Microsoft Web Deploy V3\msdeploy.exe"

function Fail($msg) { Write-Host "`nERROR: $msg" -ForegroundColor Red; exit 1 }
function Plain([securestring]$s) { [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)) }
function Step($msg) { Write-Host "`n== $msg" -ForegroundColor Cyan }

if (-not (Test-Path $msdeploy)) { Fail "Web Deploy (msdeploy.exe) is not installed." }
if (-not (Test-Path $PublishSettings)) { Fail "Publish profile not found: $PublishSettings" }

[xml]$xml = Get-Content $PublishSettings
$p = $xml.publishData.publishProfile | Where-Object { $_.publishMethod -eq "MSDeploy" } | Select-Object -First 1
if (-not $p) { Fail "No MSDeploy profile in $PublishSettings" }
$site = $p.msdeploySite
$siteUrl = ($p.destinationAppUrl -replace "^http://", "https://").TrimEnd("/")
$destBase = "computerName=https://$($p.publishUrl):8172/msdeploy.axd?site=$site,userName=$($p.userName),password=$($p.userPWD),authType=Basic"

function Sync([string]$source, [string]$destPath, [string[]]$extra) {
    $msArgs = @("-verb:sync", "-source:contentPath=$source", "-dest:contentPath=$destPath,$destBase", "-allowUntrusted", "-retryAttempts:3") + $extra
    $out = & $msdeploy @msArgs 2>&1
    $code = $LASTEXITCODE
    $out | ForEach-Object { "$_".Replace($p.userPWD, "****") } | Select-Object -Last 4 | ForEach-Object { Write-Host "   $_" }
    return $code
}

function Wait-ForApp {
    # /api/health answers 200 only when the app has started AND can reach the database (works with or without login).
    foreach ($i in 1..30) {
        try {
            $r = Invoke-WebRequest -UseBasicParsing "$siteUrl/api/health" -TimeoutSec 20 -ErrorAction Stop
            if ($r.StatusCode -eq 200) { return $true }
        } catch { }
        Start-Sleep -Seconds 4
    }
    return $false
}

# ---------- 0. Recovery: fix the database password, then finish the first deploy ----------
if ($FixDatabasePassword) {
    $appsettings = Join-Path $publish "appsettings.Production.json"
    if (-not (Test-Path $appsettings)) { Fail "No pending first-deploy settings in $appsettings. Run .\deploy.ps1 -FirstDeploy instead." }
    Step "Fix the database password (hidden input)"
    Write-Host "Control Panel -> Databases -> your database -> Users. Use that user's password (reset it there if you don't know it)."
    $dbpw = Plain (Read-Host "Database user password" -AsSecureString)
    if ([string]::IsNullOrWhiteSpace($dbpw) -or $dbpw -match "^\*+$") { Fail "Please enter the real password, not the masked *****." }

    $json = Get-Content $appsettings -Raw | ConvertFrom-Json
    $json.ConnectionStrings.Default = ($json.ConnectionStrings.Default -replace "Password=[^;]*", ("Password=" + $dbpw.Replace('$', '$$')))
    [IO.File]::WriteAllText($appsettings, ($json | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))

    Step "Uploading settings and the normal web.config (startup logging off)"
    if ((Sync $appsettings "$site/appsettings.Production.json" @()) -ne 0) { Fail "Could not upload appsettings.Production.json." }
    if ((Sync (Join-Path $publish "web.config") "$site/web.config" @()) -ne 0) { Fail "Could not upload web.config." }

    Step "Waiting for the app to start (creates the tables and your account)"
    if (-not (Wait-ForApp)) { Fail "Still not starting. Ask Claude to read the startup log again." }
    Write-Host "   App is running." -ForegroundColor Green

    Step "Removing the seed password from the server"
    $json = Get-Content $appsettings -Raw | ConvertFrom-Json
    $json.PSObject.Properties.Remove("Seed")
    [IO.File]::WriteAllText($appsettings, ($json | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
    if ((Sync $appsettings "$site/appsettings.Production.json" @()) -ne 0) { Fail "Could not update appsettings.Production.json on the server." }
    Remove-Item $appsettings
    Write-Host "`nDeployed and running: $siteUrl  (local copy of the settings deleted)" -ForegroundColor Green
    exit 0
}

# ---------- 1. First deploy: ask for secrets up front (before the slow build) ----------
if ($FirstDeploy) {
    Step "First deploy setup (your input is hidden and never shown on screen)"
    Write-Host "Control Panel -> Databases -> your MSSQL database -> Users -> Connection string -> copy the LOCAL one."
    $cs = Plain (Read-Host "Paste the LOCAL connection string" -AsSecureString)
    if ($cs -notmatch "Server=" -or $cs -notmatch "Password=") { Fail "That doesn't look like a full connection string (Server=...;Password=...)." }
    if ($cs -match "Password=\*+(;|$)") {
        # The Control Panel shows the password masked; ask for the real one and put it in.
        Write-Host "The copied connection string has a masked password (*****)."
        $dbpw = Plain (Read-Host "Database user password" -AsSecureString)
        if ([string]::IsNullOrWhiteSpace($dbpw) -or $dbpw -match "^\*+$") { Fail "Please enter the real database password." }
        $cs = $cs -replace "Password=[^;]*", ("Password=" + $dbpw.Replace('$', '$$'))
    }

    $email = Read-Host "Your login email [xyousefjoo@gmail.com]"
    if ([string]::IsNullOrWhiteSpace($email)) { $email = "xyousefjoo@gmail.com" }

    Write-Host "Choose your Daymark password: 10+ characters with upper case, lower case, a digit and a symbol."
    $pw1 = Plain (Read-Host "Password" -AsSecureString)
    $pw2 = Plain (Read-Host "Repeat password" -AsSecureString)
    if ($pw1 -ne $pw2) { Fail "Passwords don't match." }
    if ($pw1.Length -lt 10 -or $pw1 -cnotmatch "[A-Z]" -or $pw1 -cnotmatch "[a-z]" -or $pw1 -notmatch "\d" -or $pw1 -notmatch "[^a-zA-Z0-9]") {
        Fail "Password needs 10+ characters with upper case, lower case, a digit and a symbol."
    }
}

# ---------- 2. Build ----------
if (-not $SkipBuild) {
    Step "Building (web export + API publish) - takes a minute or two"
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "build.ps1")
    if ($LASTEXITCODE) { Fail "Build failed." }
}
if (-not (Test-Path (Join-Path $publish "HabitTracker.Api.dll"))) { Fail "Nothing to deploy in $publish" }

# ---------- 3. First deploy: keys + production settings (publish folder only) ----------
$appsettings = Join-Path $publish "appsettings.Production.json"
if ($FirstDeploy) {
    Step "Generating Web Push (VAPID) and dispatch keys"
    $keys = & dotnet (Join-Path $publish "HabitTracker.Api.dll") generate-vapid-keys
    $vapidPublic = (($keys | Where-Object { $_ -like "Push__PublicKey=*" }) -split "=", 2)[1]
    $vapidPrivate = (($keys | Where-Object { $_ -like "Push__PrivateKey=*" }) -split "=", 2)[1]
    if (-not $vapidPublic -or -not $vapidPrivate) { Fail "Could not generate VAPID keys." }
    $dispatchKey = [guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N")

    $settings = [ordered]@{
        ConnectionStrings = [ordered]@{ Default = $cs }
        Seed = [ordered]@{ Email = $email; Password = $pw1 }
        Push = [ordered]@{ PublicKey = $vapidPublic; PrivateKey = $vapidPrivate; Subject = "mailto:$email" }
        Dispatch = [ordered]@{ Key = $dispatchKey }
    }
    [IO.File]::WriteAllText($appsettings, ($settings | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))

    $lines = @(
        "Daymark production secrets - created $(Get-Date -Format 'yyyy-MM-dd HH:mm')",
        "Move these to a password manager, then delete this file.",
        "",
        "Site:               $siteUrl",
        "Login email:        $email   (password: the one you just chose)",
        "Push__PublicKey:    $vapidPublic",
        "Push__PrivateKey:   $vapidPrivate",
        "Dispatch__Key:      $dispatchKey",
        "",
        "Reminder scheduler (every 1-5 minutes), pick one:",
        "  POST $siteUrl/api/internal/dispatch-notifications   header  X-Dispatch-Key: $dispatchKey",
        "  GET  $siteUrl/api/internal/dispatch-notifications?key=$dispatchKey",
        "",
        "The database connection string is in the Control Panel (Databases -> Users)."
    )
    [IO.File]::WriteAllLines($secretsFile, $lines)
    Write-Host "Saved secrets to $secretsFile" -ForegroundColor Green
}
elseif (Test-Path $appsettings) {
    Remove-Item $appsettings   # never overwrite the server's production settings on an update
}

# ---------- 4. Deploy ----------


$skips = @(
    "-enableRule:AppOffline",
    "-skip:objectName=dirPath,absolutePath=\\\.well-known",    # HTTPS certificate challenge folder
    "-skip:objectName=dirPath,absolutePath=\\logs$",
    "-skip:objectName=filePath,absolutePath=iisstart\.htm$"
)
if (-not $FirstDeploy) { $skips += "-skip:objectName=filePath,absolutePath=appsettings\.Production\.json$" }

Step "Deploying to $siteUrl (site $site)"
if ((Sync $publish $site $skips) -ne 0) { Fail "Web Deploy failed (see the lines above)." }

# ---------- 5. Wait for startup ----------
Step "Waiting for the app to start (first start applies migrations)"
if (-not (Wait-ForApp)) { Fail "The app didn't come up. Control Panel -> Logs, or check $siteUrl in a browser (HTTP 500.30 = config problem)." }
Write-Host "   App is running." -ForegroundColor Green

# ---------- 6. First deploy: remove the seed password from the server ----------
if ($FirstDeploy) {
    Step "Removing the seed password from the server"
    $json = Get-Content $appsettings -Raw | ConvertFrom-Json
    $json.PSObject.Properties.Remove("Seed")
    [IO.File]::WriteAllText($appsettings, ($json | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
    if ((Sync $appsettings "$site/appsettings.Production.json" @()) -ne 0) { Fail "Could not update appsettings.Production.json on the server." }
    Remove-Item $appsettings
    Write-Host "   Done. Local copy deleted." -ForegroundColor Green
}

Write-Host "`nDeployed: $siteUrl" -ForegroundColor Green
if ($FirstDeploy) { Write-Host "Next: set up the reminder scheduler (see $secretsFile and docs/DEPLOY.md step 9)." }
