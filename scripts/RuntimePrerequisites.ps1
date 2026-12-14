# Detects the .NET 8 Desktop Runtime and the Microsoft Edge WebView2 Runtime.
# This file only reports what is missing. It does not download or install a runtime.

$DesktopRuntimeDownloadUrl = "https://dotnet.microsoft.com/download/dotnet/8.0"
$WebView2DownloadUrl = "https://developer.microsoft.com/microsoft-edge/webview2/"

function Test-DesktopRuntime8Folder([string]$dotnetRoot) {
    if ([string]::IsNullOrWhiteSpace($dotnetRoot)) {
        return $false
    }

    $shared = Join-Path $dotnetRoot "shared\Microsoft.WindowsDesktop.App"
    if (-not (Test-Path -LiteralPath $shared)) {
        return $false
    }

    foreach ($dir in @(Get-ChildItem -LiteralPath $shared -Directory -ErrorAction SilentlyContinue)) {
        if ($dir.Name -notlike "8.*") {
            continue
        }

        $marker = Join-Path $dir.FullName "WindowsBase.dll"
        if (Test-Path -LiteralPath $marker) {
            return $true
        }
    }

    return $false
}

function Test-DotNet8DesktopRuntime {
    $roots = New-Object System.Collections.Generic.List[string]
    foreach ($name in @("DOTNET_ROOT", "DOTNET_ROOT_X64")) {
        $value = [Environment]::GetEnvironmentVariable($name)
        if (-not [string]::IsNullOrWhiteSpace($value)) {
            $roots.Add($value)
        }
    }

    try {
        $hostPath = (Get-ItemProperty -LiteralPath "HKLM:\SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedhost" -ErrorAction Stop).Path
        if (-not [string]::IsNullOrWhiteSpace([string]$hostPath)) {
            $roots.Add([string]$hostPath)
        }
    }
    catch {
        # The shared host key is absent when no 64-bit .NET host is registered.
    }

    if (-not [string]::IsNullOrWhiteSpace(${env:ProgramFiles})) {
        $roots.Add((Join-Path ${env:ProgramFiles} "dotnet"))
    }

    foreach ($root in $roots) {
        if (Test-DesktopRuntime8Folder $root) {
            return $true
        }
    }

    return $false
}

function Test-WebView2RuntimeValue([string]$keyPath) {
    if (-not (Test-Path -LiteralPath $keyPath)) {
        return $false
    }

    try {
        $pv = [string](Get-ItemProperty -LiteralPath $keyPath -ErrorAction Stop).pv
    }
    catch {
        return $false
    }

    if ([string]::IsNullOrWhiteSpace($pv)) {
        return $false
    }

    return $pv.Trim() -ne "0.0.0.0"
}

function Test-WebView2Runtime {
    $keys = @(
        "HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}",
        "HKLM:\SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}",
        "HKCU:\SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"
    )

    foreach ($key in $keys) {
        if (Test-WebView2RuntimeValue $key) {
            return $true
        }
    }

    return $false
}

function Get-MissingRuntimeMessages {
    param(
        [bool]$DesktopRuntimePresent = (Test-DotNet8DesktopRuntime),
        [bool]$WebView2Present = (Test-WebView2Runtime),
        [switch]$DesktopRuntimeRequired
    )

    $messages = New-Object System.Collections.Generic.List[string]
    if ($DesktopRuntimeRequired -and -not $DesktopRuntimePresent) {
        $messages.Add("The .NET 8 Desktop Runtime is missing. Install the x64 .NET 8 Desktop Runtime from $DesktopRuntimeDownloadUrl")
    }

    if (-not $WebView2Present) {
        $messages.Add("The Microsoft Edge WebView2 Runtime is missing. Install the Evergreen WebView2 Runtime from $WebView2DownloadUrl")
    }

    if ($messages.Count -gt 0) {
        $messages.Add("This setup does not download or install those runtimes.")
    }

    return ,$messages.ToArray()
}

function Assert-InstallRuntimes {
    param(
        [switch]$DesktopRuntimeRequired
    )

    # Get-MissingRuntimeMessages returns one string array. Assign it directly so an empty
    # result stays empty, and each missing-runtime line stays its own message.
    $reported = Get-MissingRuntimeMessages -DesktopRuntimeRequired:$DesktopRuntimeRequired
    $messages = @()
    if ($null -ne $reported) {
        $messages = @($reported | ForEach-Object { $_ })
    }

    if ($messages.Count -eq 0) {
        Write-Host "Required runtimes are installed."
        return
    }

    foreach ($line in $messages) {
        Write-Host $line
    }

    throw ($messages -join " ")
}
