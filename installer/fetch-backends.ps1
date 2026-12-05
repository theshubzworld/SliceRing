<#
  Fetches the optional ImageMagick and Ghostscript backends into dist\backends, verifying pinned SHA-256 hashes.
  dist\ is gitignored, so run this after a fresh checkout (before build-release.ps1) to get the PDF and image actions.

  Layout produced (what BackendLocator expects):
    dist\backends\magick.exe + *.xml + sRGB.icc        (ImageMagick, config files must sit beside the exe)
    dist\backends\ghostscript\{bin,lib,Resource,iccprofiles}\   (Ghostscript standard layout)

  Requires a 7-Zip to unpack: uses dist\backends\7z.exe if present, else C:\Program Files\7-Zip\7z.exe.
  Ghostscript is AGPL-3.0: see THIRD_PARTY_NOTICES.md before redistributing it.
#>
param(
    [string]$DistDir = (Join-Path $PSScriptRoot "..\dist")
)
$ErrorActionPreference = "Stop"

$Backends = Join-Path $DistDir "backends"
New-Item -ItemType Directory -Force -Path $Backends | Out-Null

$SevenZip = @((Join-Path $Backends "7z.exe"), "C:\Program Files\7-Zip\7z.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $SevenZip) { throw "7-Zip not found. Place 7z.exe in $Backends or install 7-Zip." }

$Packages = @(
    @{
        Name   = "ImageMagick 7.1.2-36 (portable Q16-HDRI x64)"
        Url    = "https://github.com/ImageMagick/ImageMagick/releases/download/7.1.2-36/ImageMagick-7.1.2-36-portable-Q16-HDRI-x64.7z"
        Sha256 = "e7c705840e2d989eb9fdbd5c2ac87c5b7a9f95b97daee1a1e6e66aa152548ae5"
        File   = "magick.7z"
    },
    @{
        Name   = "Ghostscript 10.08.0 (win64 installer, unpacked)"
        Url    = "https://github.com/ArtifexSoftware/ghostpdl-downloads/releases/download/gs10080/gs10080w64.exe"
        Sha256 = "52a91b8bf09298788d7a57b9206127026c23eacd75405f0a131e26dc381dce50"
        File   = "gs.exe"
    }
)

$Work = Join-Path ([System.IO.Path]::GetTempPath()) ("slicering_backends_" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $Work | Out-Null
try {
    foreach ($p in $Packages) {
        Write-Host "Downloading $($p.Name)..." -ForegroundColor Yellow
        $dl = Join-Path $Work $p.File
        Invoke-WebRequest -Uri $p.Url -OutFile $dl -UseBasicParsing
        $hash = (Get-FileHash $dl -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($hash -ne $p.Sha256) { throw "SHA-256 mismatch for $($p.Name): expected $($p.Sha256), got $hash" }
        $out = Join-Path $Work ($p.File + ".x")
        & $SevenZip x -y "-o$out" $dl | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "7-Zip failed to extract $($p.Name)" }
    }

    # ImageMagick: one exe (the other tools are byte-identical copies) + config + licence
    $im = Join-Path $Work "magick.7z.x"
    Copy-Item (Join-Path $im "magick.exe") $Backends -Force
    Copy-Item (Join-Path $im "*.xml"), (Join-Path $im "sRGB.icc") $Backends -Force
    $imLic = Join-Path $Backends "imagemagick-licence"
    New-Item -ItemType Directory -Force -Path $imLic | Out-Null
    Copy-Item (Join-Path $im "LICENSE.txt"), (Join-Path $im "NOTICE.txt") $imLic -Force

    # Ghostscript: console exe + dll + resources, no docs/examples/vcredist/GUI exe
    $gs = Join-Path $Work "gs.exe.x"
    $gsOut = Join-Path $Backends "ghostscript"
    New-Item -ItemType Directory -Force -Path (Join-Path $gsOut "bin") | Out-Null
    Copy-Item (Join-Path $gs "bin\gswin64c.exe"), (Join-Path $gs "bin\gsdll64.dll") (Join-Path $gsOut "bin") -Force
    foreach ($d in "lib", "Resource", "iccprofiles") { Copy-Item (Join-Path $gs $d) $gsOut -Recurse -Force }
    Copy-Item (Join-Path $gs "doc\COPYING") $gsOut -Force

    Write-Host "Done. ImageMagick + Ghostscript staged in $Backends" -ForegroundColor Green
}
finally {
    Remove-Item -Recurse -Force $Work -ErrorAction SilentlyContinue
}
