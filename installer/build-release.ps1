# SliceRing Release Build & Packaging Script
param(
    [switch]$StageLocalBackends = $true,
    [switch]$SkipTests = $false,
    [switch]$SkipUiChecks = $false,
    [switch]$SkipArchive = $false,   # skip the zip and installer (handy for a quick packaging check)
    [string]$OutDir = ""             # build somewhere other than <repo>\dist (e.g. a scratch folder for a dry run)
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$DistDir = if ($OutDir) { [System.IO.Path]::GetFullPath($OutDir) } else { Join-Path $RepoRoot "dist" }
$AppPublish = Join-Path $DistDir "publish\app"
$CliPublish = Join-Path $DistDir "publish\cli"
$BackendsDir = Join-Path $DistDir "backends"

Write-Host "=== SliceRing Release Build ===" -ForegroundColor Cyan

if (-not $SkipTests) {
    Write-Host "[1/6] Running unit tests..." -ForegroundColor Yellow
    dotnet test (Join-Path $RepoRoot "SliceRing.sln") -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw "Unit tests failed (exit code $LASTEXITCODE). Release aborted." }
}

if (-not $SkipUiChecks) {
    # Renders the real windows offscreen and checks contrast, clipping, hit targets, emoji, resource keys and wheel palettes.
    # Exit code 1 = a UI quality error and the release stops, so it cannot ship. Snapshots and report.md land in dist\ui-checks.
    # NOTE: do not add dotnet flags such as --nologo here: "dotnet run" forwards unknown flags to the tool, which rejects them (exit 2).
    Write-Host "[2/6] Running UI quality checks (see docs\RELEASE_CHECKLIST.md)..." -ForegroundColor Yellow
    dotnet run --project (Join-Path $RepoRoot "tools\SliceRing.UiSnapshots\SliceRing.UiSnapshots.csproj") -c Release -- --out (Join-Path $DistDir "ui-checks")
    if ($LASTEXITCODE -ne 0) { throw "UI quality checks failed (exit code $LASTEXITCODE). See $DistDir\ui-checks\report.md. Release aborted." }
}

Write-Host "[3/6] Publishing SliceRing.App (win-x64)..." -ForegroundColor Yellow
Remove-Item -Recurse -Force -ErrorAction SilentlyContinue $AppPublish, $CliPublish
dotnet publish (Join-Path $RepoRoot "src\SliceRing.App\SliceRing.App.csproj") `
    -c Release -r win-x64 --self-contained false -o $AppPublish --nologo

Write-Host "[4/6] Publishing SliceRing.Cli (slicering.exe)..." -ForegroundColor Yellow
dotnet publish (Join-Path $RepoRoot "src\SliceRing.Cli\SliceRing.Cli.csproj") `
    -c Release -r win-x64 --self-contained false -o $CliPublish --nologo

if ($StageLocalBackends) {
    Write-Host "[5/6] Staging available local backends..." -ForegroundColor Yellow
    New-Item -ItemType Directory -Force -Path $BackendsDir | Out-Null

    $candidates = @(
        "C:\ffmpeg\bin\ffmpeg.exe",
        "C:\ffmpeg\bin\ffprobe.exe",
        "C:\Program Files\7-Zip\7z.exe",
        "C:\Program Files\7-Zip\7z.dll"
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) {
            Copy-Item $c -Destination $BackendsDir -Force
            Write-Host "  Staged: $(Split-Path $c -Leaf)"
        }
    }
}

Write-Host "[6/6] Creating portable archive & compiling installer (if Inno Setup is installed)..." -ForegroundColor Yellow
$PortableDir = Join-Path $DistDir "SliceRing-Portable"
Remove-Item -Recurse -Force -ErrorAction SilentlyContinue $PortableDir
New-Item -ItemType Directory -Force -Path $PortableDir | Out-Null
Copy-Item -Recurse -Force (Join-Path $AppPublish "*") $PortableDir
# The CLI goes in its own folder. Its slicering.exe differs from SliceRing.exe only by case, and Windows treats those as ONE file:
# copying it next to the app silently replaces the GUI app with a console program (which then opens a console window).
$PortableCliDir = Join-Path $PortableDir "cli"
New-Item -ItemType Directory -Force -Path $PortableCliDir | Out-Null
Copy-Item -Recurse -Force (Join-Path $CliPublish "*") $PortableCliDir
Copy-Item -Force (Join-Path $RepoRoot "THIRD_PARTY_NOTICES.md") $PortableDir
Copy-Item -Force (Join-Path $RepoRoot "README.md") $PortableDir
if (Test-Path $BackendsDir) {
    Copy-Item -Recurse -Force $BackendsDir (Join-Path $PortableDir "backends")
}

# --- Verify the layout before anything is archived (this would have caught the SliceRing.exe / slicering.exe collision) ---
function Get-PeSubsystem([string]$Path) {
    $b = [System.IO.File]::ReadAllBytes($Path)
    $pe = [BitConverter]::ToInt32($b, 0x3C)
    return [int][BitConverter]::ToUInt16($b, $pe + 24 + 68)   # 2 = Windows GUI, 3 = console
}
$AppExe = Join-Path $PortableDir "SliceRing.exe"
$CliExe = Join-Path $PortableCliDir "slicering.exe"
if ((Get-PeSubsystem $AppExe) -ne 2) { throw "Portable SliceRing.exe is not a Windows GUI program, so it would open a console window. Something replaced it." }
if ((Get-FileHash $AppExe).Hash -ne (Get-FileHash (Join-Path $AppPublish "SliceRing.exe")).Hash) { throw "Portable SliceRing.exe is not the exe that was just published." }
if (-not (Test-Path $CliExe) -or (Get-PeSubsystem $CliExe) -ne 3) { throw "cli\slicering.exe is missing or is not a console program." }
Write-Host "  Layout verified: SliceRing.exe is a GUI app (no console window); cli\slicering.exe is the console CLI." -ForegroundColor Green

if ($SkipArchive) { Write-Host "  -SkipArchive: stopping before the zip and installer." -ForegroundColor DarkYellow; return }

$ZipPath = Join-Path $DistDir "SliceRing-1.0.0-win-x64-portable.zip"
Remove-Item -Force -ErrorAction SilentlyContinue $ZipPath
Compress-Archive -Path (Join-Path $PortableDir "*") -DestinationPath $ZipPath
Write-Host "  Portable ZIP created: $ZipPath" -ForegroundColor Green

$Iscc = @(
    (Get-Command iscc -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source),
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

if ($Iscc) {
    & $Iscc (Join-Path $PSScriptRoot "SliceRing.iss")
    Write-Host "  Inno Setup installer compiled into $DistDir" -ForegroundColor Green
} else {
    Write-Host "  Inno Setup (ISCC.exe) not found — skipped .exe setup compilation. Run ISCC.exe installer\SliceRing.iss once installed." -ForegroundColor DarkYellow
}
