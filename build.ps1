<#
.SYNOPSIS
  Builds the Next.js static export, copies it into the API's wwwroot, and publishes the API.

.PARAMETER SkipPublish
  Only build the web app and copy it into wwwroot (for running the API locally).

.EXAMPLE
  ./build.ps1              # full build -> ./publish
  ./build.ps1 -SkipPublish # refresh wwwroot, then `dotnet run --project api/src/HabitTracker.Api`
#>
param([switch]$SkipPublish)

# "Continue", not "Stop": Windows PowerShell 5.1 turns any stderr output from npm/node into a
# terminating error. Failures are detected through $LASTEXITCODE after each step instead.
$ErrorActionPreference = "Continue"
$root = $PSScriptRoot
$web = Join-Path $root "web"
$wwwroot = Join-Path $root "api/src/HabitTracker.Api/wwwroot"

Write-Host "1/4 Building web (static export)..." -ForegroundColor Cyan
Push-Location $web
try {
    if (-not (Test-Path "node_modules")) { npm ci; if ($LASTEXITCODE) { throw "npm ci failed" } }
    npm run build; if ($LASTEXITCODE) { throw "next build failed" }

    Write-Host "2/4 Post-processing export (segment files, CSP hashes)..." -ForegroundColor Cyan
    node scripts/flatten-segments.mjs out; if ($LASTEXITCODE) { throw "flatten-segments failed" }
    node scripts/stamp-sw.mjs out; if ($LASTEXITCODE) { throw "stamp-sw failed" }
    node scripts/csp-hashes.mjs out; if ($LASTEXITCODE) { throw "csp-hashes failed" }
}
finally { Pop-Location }

Write-Host "3/4 Copying export into wwwroot..." -ForegroundColor Cyan
if (Test-Path $wwwroot) { Remove-Item -Recurse -Force $wwwroot }
Copy-Item -Recurse (Join-Path $web "out") $wwwroot

if ($SkipPublish) { Write-Host "Done (wwwroot refreshed, publish skipped)." -ForegroundColor Green; exit 0 }

Write-Host "4/4 Publishing API..." -ForegroundColor Cyan
dotnet publish (Join-Path $root "api/src/HabitTracker.Api") -c Release -o (Join-Path $root "publish")
if ($LASTEXITCODE) { throw "dotnet publish failed" }
Write-Host "Done. Upload the ./publish folder to the host (see docs/DEPLOY.md, Phase 6)." -ForegroundColor Green
