# Checks the repo's .NET target, direct NuGet pins, and app-code HTTP clients.
# The Evergreen WebView2 runtime is reported when installed. A missing runtime is a warning
# unless -RequireRuntime is set. Package version 1.0.x is the SDK pin, not the browser build.

param(
    [switch]$RequireRuntime
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

$expectedProjects = @(
    @{
        Path = "src\ActiveWallpaperAppForLivestreams\ActiveWallpaperAppForLivestreams.csproj"
        Tfm = "net8.0-windows"
        Packages = @{ "Microsoft.Web.WebView2" = "1.0.4314.35" }
    },
    @{
        Path = "tests\ActiveWallpaperAppForLivestreams.Tests\ActiveWallpaperAppForLivestreams.Tests.csproj"
        Tfm = "net8.0-windows"
        Packages = @{
            "Microsoft.NET.Test.Sdk" = "17.11.1"
            "xunit" = "2.9.2"
            "xunit.runner.visualstudio" = "2.8.2"
        }
    },
    @{
        Path = "packaging\.tools\Tools.csproj"
        Tfm = "net8.0"
        Packages = @{ "Microsoft.Windows.SDK.BuildTools" = "10.0.26100.1742" }
    }
)

function Get-TargetFrameworks([xml]$doc) {
    $found = @()
    foreach ($group in @($doc.Project.PropertyGroup)) {
        if ($null -eq $group) { continue }
        $tfm = [string]$group.TargetFramework
        if (-not [string]::IsNullOrWhiteSpace($tfm)) {
            $found += $tfm.Trim()
        }
    }
    return $found
}

function Get-PackageMap([xml]$doc) {
    $map = @{}
    foreach ($group in @($doc.Project.ItemGroup)) {
        if ($null -eq $group) { continue }
        foreach ($ref in @($group.PackageReference)) {
            if ($null -eq $ref) { continue }
            $id = [string]$ref.Include
            if ([string]::IsNullOrWhiteSpace($id)) { continue }
            $id = $id.Trim()
            if ($map.ContainsKey($id)) {
                throw "Duplicate PackageReference '$id'."
            }
            $map[$id] = [string]$ref.Version
        }
    }
    return $map
}

function Test-ExactVersion([string]$version) {
    return $version -match '^\d+\.\d+\.\d+(\.\d+)?$'
}

foreach ($project in $expectedProjects) {
    $path = Join-Path $root $project.Path
    if (-not (Test-Path -LiteralPath $path)) {
        throw "Missing project: $($project.Path)"
    }

    [xml]$doc = Get-Content -LiteralPath $path -Raw
    $tfms = @(Get-TargetFrameworks $doc)
    if ($tfms.Count -ne 1 -or $tfms[0] -ne $project.Tfm) {
        throw "$($project.Path) target framework is '$($tfms -join ', ')'; expected $($project.Tfm)."
    }

    $actual = Get-PackageMap $doc
    $expected = $project.Packages
    foreach ($id in @($expected.Keys)) {
        if (-not $actual.ContainsKey($id)) {
            throw "$($project.Path) is missing package $id $($expected[$id])."
        }
        if ($actual[$id] -ne $expected[$id]) {
            throw "$($project.Path) package $id is $($actual[$id]); expected $($expected[$id])."
        }
    }

    foreach ($id in @($actual.Keys)) {
        $version = [string]$actual[$id]
        if (-not (Test-ExactVersion $version)) {
            throw "$($project.Path) package $id version '$version' is not an exact version."
        }
        if (-not $expected.ContainsKey($id)) {
            throw "$($project.Path) has unexpected package $id $version."
        }
    }

    Write-Host "$($project.Path): $($project.Tfm); $($expected.Count) pinned package(s)."
}

$src = Join-Path $root "src"
$pattern = 'new\s+HttpClient\b|new\s+WebClient\b|HttpWebRequest\b|WebRequest\.Create\b'
$hits = @(Get-ChildItem -LiteralPath $src -Recurse -Filter *.cs |
    Select-String -Pattern $pattern |
    Where-Object { $_.Path -notmatch 'YouTubeUrlHelper\.cs$' })
if ($hits.Count -gt 0) {
    $lines = $hits | ForEach-Object { $_.Path + ":" + $_.LineNumber }
    throw "Unexpected HTTP client in app code:`n$($lines -join "`n")"
}
Write-Host "App HTTP clients are limited to YouTubeUrlHelper."

$runtimeGuid = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"
$runtimeKeys = @(
    "HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\$runtimeGuid",
    "HKLM:\SOFTWARE\Microsoft\EdgeUpdate\Clients\$runtimeGuid",
    "HKCU:\SOFTWARE\Microsoft\EdgeUpdate\Clients\$runtimeGuid"
)
$runtimeVersion = $null
foreach ($key in $runtimeKeys) {
    if (-not (Test-Path -LiteralPath $key)) { continue }
    $item = Get-ItemProperty -LiteralPath $key
    if ($item.pv) {
        $runtimeVersion = [string]$item.pv
        break
    }
}

if ($runtimeVersion) {
    Write-Host "WebView2 Evergreen runtime: $runtimeVersion"
}
else {
    Write-Warning "WebView2 Evergreen runtime was not found. Playback needs it. Package pins were still checked."
    if ($RequireRuntime) {
        exit 1
    }
}

exit 0
