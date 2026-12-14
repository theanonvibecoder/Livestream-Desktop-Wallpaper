# Publishes portable bits, a zip, a per-machine MSI, and a self-signed MSIX for Windows 11 sideload.
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$SkipMsix
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root "src\ActiveWallpaperAppForLivestreams\ActiveWallpaperAppForLivestreams.csproj"
$artifacts = Join-Path $root "artifacts"
$portableDir = Join-Path $artifacts "portable\win-x64"
$portableZip = Join-Path $artifacts "ActiveWallpaperAppForLivestreams-v0.4.0.22-win-x64-portable.zip"
$selfContainedDir = Join-Path $artifacts "portable\win-x64-self-contained"
$selfContainedZip = Join-Path $artifacts "ActiveWallpaperAppForLivestreams-v0.4.0.22-win-x64-self-contained.zip"
$msiPath = Join-Path $artifacts "ActiveWallpaperAppForLivestreams-v0.4.0.22-win-x64.msi"
$msiProj = Join-Path $PSScriptRoot "msi\ActiveWallpaper.wixproj"
$msixLayout = Join-Path $artifacts "msix-layout"
$msixPath = Join-Path $artifacts "ActiveWallpaperAppForLivestreams-v0.4.0.22-sideload.msix"
$certsDir = Join-Path $PSScriptRoot "certs"
$pfx = Join-Path $certsDir "ActiveWallpaper-Sideload.pfx"
$cer = Join-Path $certsDir "ActiveWallpaper-Sideload.cer"
$assetsDir = Join-Path $PSScriptRoot "Assets"
$toolsProj = Join-Path $PSScriptRoot ".tools\Tools.csproj"
$pfxPassword = "LocalSideloadOnly!"

function Find-SdkTool([string]$name) {
    $hit = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools" -Recurse -Filter $name -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending |
        Select-Object -First 1 -ExpandProperty FullName
    if (-not $hit) {
        throw "Could not find $name. Restore packaging/.tools/Tools.csproj first."
    }
    return $hit
}

Write-Host "== Ensure SDK build tools =="
if (-not (Test-Path $toolsProj)) {
    throw "Missing $toolsProj"
}
dotnet restore $toolsProj | Out-Host

Write-Host "== Ensure package assets =="
& (Join-Path $PSScriptRoot "New-PackageAssets.ps1")

Write-Host "== Ensure sideload certificate =="
if (-not (Test-Path $pfx)) {
    & (Join-Path $PSScriptRoot "New-SideloadCertificate.ps1") -OutDir $certsDir
}

Write-Host "== Publish portable (framework-dependent win-x64) =="
New-Item -ItemType Directory -Force -Path $artifacts | Out-Null
$packageDir = $portableDir
$running = @(Get-Process -Name "ActiveWallpaperAppForLivestreams" -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    Write-Host "App is running; packaging uses a staging folder and leaves the running copy in place."
    $packageDir = Join-Path $artifacts "package-layout\win-x64"
}
if (Test-Path $packageDir) { Remove-Item $packageDir -Recurse -Force }
dotnet publish $proj `
    -c $Configuration `
    -r $Runtime `
    --self-contained false `
    -p:PublishSingleFile=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $packageDir | Out-Host

Copy-Item (Join-Path $root "LICENSE") (Join-Path $packageDir "LICENSE") -Force
Copy-Item (Join-Path $root "NOTICE") (Join-Path $packageDir "NOTICE") -Force
Copy-Item (Join-Path $PSScriptRoot "FIRST-RUN.txt") (Join-Path $packageDir "FIRST-RUN.txt") -Force
Copy-Item (Join-Path $root "docs\privacy-policy.txt") (Join-Path $packageDir "privacy-policy.txt") -Force

if (Test-Path $portableZip) { Remove-Item $portableZip -Force }
Compress-Archive -Path (Join-Path $packageDir "*") -DestinationPath $portableZip -Force
Write-Host "Portable folder: $packageDir"
Write-Host "Portable zip:    $portableZip"

Write-Host "== Publish self-contained win-x64 =="
if (Test-Path $selfContainedDir) { Remove-Item $selfContainedDir -Recurse -Force }
dotnet publish $proj `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $selfContainedDir | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Self-contained publish failed with exit $LASTEXITCODE" }
Copy-Item (Join-Path $root "LICENSE") (Join-Path $selfContainedDir "LICENSE") -Force
Copy-Item (Join-Path $root "NOTICE") (Join-Path $selfContainedDir "NOTICE") -Force
Copy-Item (Join-Path $root "docs\privacy-policy.txt") (Join-Path $selfContainedDir "privacy-policy.txt") -Force
if (Test-Path $selfContainedZip) { Remove-Item $selfContainedZip -Force }
Compress-Archive -Path (Join-Path $selfContainedDir "*") -DestinationPath $selfContainedZip -Force
Write-Host "Self-contained folder: $selfContainedDir"
Write-Host "Self-contained zip:    $selfContainedZip"

Write-Host "== Build MSI =="
$publishArg = $packageDir.TrimEnd('\') + '\'
dotnet build $msiProj -c $Configuration "-p:PublishDir=$publishArg" --nologo | Out-Host
if ($LASTEXITCODE -ne 0) { throw "WiX MSI build failed with exit $LASTEXITCODE" }
$builtMsi = Get-ChildItem -Path (Join-Path $PSScriptRoot "msi") -Recurse -Filter "ActiveWallpaperAppForLivestreams-v0.4.0.22-win-x64.msi" |
    Where-Object { $_.FullName -notmatch '\\obj\\' } |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1
if (-not $builtMsi) { throw "MSI build did not produce ActiveWallpaperAppForLivestreams-v0.4.0.22-win-x64.msi." }
if (Test-Path $msiPath) { Remove-Item $msiPath -Force }
Copy-Item $builtMsi.FullName $msiPath -Force
$signtool = Find-SdkTool "signtool.exe"
Write-Host "== Sign MSI (self-signed) =="
& $signtool sign /fd SHA256 /a /f $pfx /p $pfxPassword /v $msiPath | Out-Host
if ($LASTEXITCODE -ne 0) { throw "signtool failed for the MSI with exit $LASTEXITCODE" }
Write-Host "MSI: $msiPath"

if ($SkipMsix) {
    Write-Host "Skipping MSIX (-SkipMsix)."
    exit 0
}

Write-Host "== Stage MSIX layout =="
if (Test-Path $msixLayout) { Remove-Item $msixLayout -Recurse -Force }
New-Item -ItemType Directory -Force -Path $msixLayout | Out-Null
Copy-Item -Path (Join-Path $packageDir "*") -Destination $msixLayout -Recurse -Force
Copy-Item -Path (Join-Path $PSScriptRoot "Package.appxmanifest") -Destination (Join-Path $msixLayout "AppxManifest.xml") -Force
$layoutAssets = Join-Path $msixLayout "Assets"
New-Item -ItemType Directory -Force -Path $layoutAssets | Out-Null
Copy-Item -Path (Join-Path $assetsDir "*") -Destination $layoutAssets -Force
# Manifest paths use backslashes; ensure expected filenames exist.
$required = @(
    "StoreLogo.png",
    "Square44x44Logo.png",
    "Square150x150Logo.png",
    "Wide310x150Logo.png",
    "SplashScreen.png"
)
foreach ($name in $required) {
    $p = Join-Path $layoutAssets $name
    if (-not (Test-Path $p)) {
        throw "Missing package asset in layout: $p"
    }
}

$makeappx = Find-SdkTool "makeappx.exe"

Write-Host "== Pack MSIX =="
if (Test-Path $msixPath) { Remove-Item $msixPath -Force }
& $makeappx pack /d $msixLayout /p $msixPath /o | Out-Host
if ($LASTEXITCODE -ne 0) { throw "makeappx failed with exit $LASTEXITCODE" }

Write-Host "== Sign MSIX (self-signed) =="
& $signtool sign /fd SHA256 /a /f $pfx /p $pfxPassword /v $msixPath | Out-Host
if ($LASTEXITCODE -ne 0) { throw "signtool failed for the MSIX with exit $LASTEXITCODE" }

Write-Host ""
Write-Host "Done."
Write-Host "  MSI:      $msiPath"
Write-Host "  MSIX:     $msixPath"
Write-Host "  CER:      $cer"
Write-Host "  Portable: $portableZip"
Write-Host "  Self-contained: $selfContainedZip"
Write-Host "Sideload: install CER into Local Machine\Trusted People, enable sideloading, then Add-AppxPackage the MSIX."
