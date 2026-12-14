# Developer CLI for Livestream Desktop Wallpaper.
# Usage:
#   powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 install
#   powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 install -NoStartAtLogon
#   powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 install -NoFirstAvailable
#   powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 uninstall [-Purge]
#   powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 test
#
# Prefer portable publish for fast local runs (skips MSIX).

[CmdletBinding()]
param(
    [Parameter(Position = 0, Mandatory = $true)]
    [ValidateSet("install", "uninstall", "test", "help")]
    [string]$Command,

    [switch]$Purge,

    # Sign-in startup is on unless this switch is passed. It adds a per-user Startup shortcut.
    [switch]$NoStartAtLogon,

    # Auto-switch to the first livestream is on unless this switch is passed.
    # It writes a marker only when settings.json is not already there.
    [switch]$NoFirstAvailable,
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "RuntimePrerequisites.ps1")
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root "src\ActiveWallpaperAppForLivestreams\ActiveWallpaperAppForLivestreams.csproj"
$sln = Join-Path $root "ActiveWallpaperAppForLivestreams.sln"
$artifacts = Join-Path $root "artifacts"
$portableDir = Join-Path $artifacts "portable\win-x64"
$exeName = "ActiveWallpaperAppForLivestreams.exe"
$portableExe = Join-Path $portableDir $exeName
$processName = "ActiveWallpaperAppForLivestreams"
$packageFamilyHint = "ActiveWallpaperAppForLivestreams"
$startMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$shortcutName = "Livestream Desktop Wallpaper.lnk"
$legacyShortcutName = "Active Wallpaper App for Livestreams.lnk"
$startMenuShortcut = Join-Path $startMenuDir $shortcutName
$logonShortcut = Join-Path ([Environment]::GetFolderPath("Startup")) $shortcutName
$settingsDir = Join-Path $env:APPDATA "ActiveWallpaperAppForLivestreams"
$localAppDir = Join-Path $env:LOCALAPPDATA "ActiveWallpaperAppForLivestreams"

function Write-Step([string]$msg) { Write-Host "== $msg ==" -ForegroundColor Cyan }

function Get-AppProcesses {
    Get-Process -Name $processName -ErrorAction SilentlyContinue
}

function Test-PortablePublishNeeded {
    if (-not (Test-Path $portableExe)) {
        return $true
    }

    $exeTime = (Get-Item $portableExe).LastWriteTimeUtc
    $sourceStamp = Get-ChildItem (Join-Path $root "src\ActiveWallpaperAppForLivestreams") -Recurse -File |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
        Sort-Object LastWriteTimeUtc -Descending |
        Select-Object -First 1
    return $null -ne $sourceStamp -and $sourceStamp.LastWriteTimeUtc -gt $exeTime
}

function Get-ProjectInstallVersion {
    if (-not (Test-Path -LiteralPath $proj)) {
        return $null
    }

    $text = Get-Content -LiteralPath $proj -Raw
    $match = [regex]::Match($text, '<InformationalVersion>([^<]+)</InformationalVersion>')
    if (-not $match.Success) {
        $match = [regex]::Match($text, '<Version>([^<]+)</Version>')
    }

    if (-not $match.Success) {
        return $null
    }

    $version = $match.Groups[1].Value.Trim()
    if ([string]::IsNullOrWhiteSpace($version)) {
        return $null
    }

    if (-not $version.StartsWith("v") -and -not $version.StartsWith("V")) {
        $version = "v$version"
    }

    return $version
}

function Get-PortablePackageVersion {
    if (-not (Test-Path -LiteralPath $portableExe)) {
        return $null
    }

    $product = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($portableExe).ProductVersion
    if ([string]::IsNullOrWhiteSpace($product)) {
        return $null
    }

    $version = $product.Trim()
    if (-not $version.StartsWith("v") -and -not $version.StartsWith("V")) {
        $version = "v$version"
    }

    return $version
}

function Get-InstallVersion {
    $needsPublish = Test-PortablePublishNeeded
    $running = @(Get-AppProcesses)
    if ($needsPublish -and $running.Count -eq 0) {
        $projectVersion = Get-ProjectInstallVersion
        if (-not [string]::IsNullOrWhiteSpace($projectVersion)) {
            return $projectVersion
        }
    }

    $packageVersion = Get-PortablePackageVersion
    if (-not [string]::IsNullOrWhiteSpace($packageVersion)) {
        return $packageVersion
    }

    $fallback = Get-ProjectInstallVersion
    if (-not [string]::IsNullOrWhiteSpace($fallback)) {
        return $fallback
    }

    return "unknown"
}

function Ensure-PortablePublish {
    $needsPublish = Test-PortablePublishNeeded

    if (-not $needsPublish) {
        Write-Host "Portable publish is up to date: $portableExe"
        return
    }

    Write-Step "Publish portable ($Configuration / $Runtime)"
    New-Item -ItemType Directory -Force -Path $artifacts | Out-Null
    if (Test-Path $portableDir) {
        # Keep folder if app is running from it; publish into a staging dir then swap when stopped.
        $running = @(Get-AppProcesses)
        if ($running.Count -gt 0) {
            Write-Host "App is already running; skipping republish (idempotent install)."
            return
        }
        Remove-Item $portableDir -Recurse -Force
    }

    dotnet publish $proj `
        -c $Configuration `
        -r $Runtime `
        --self-contained false `
        -p:PublishSingleFile=false `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -o $portableDir | Out-Host

    if (-not (Test-Path $portableExe)) {
        throw "Publish succeeded but exe missing: $portableExe"
    }
}

function Ensure-StartMenuShortcut {
    if (-not (Test-Path $portableExe)) {
        return
    }

    New-Item -ItemType Directory -Force -Path $startMenuDir | Out-Null
    $wsh = New-Object -ComObject WScript.Shell
    $shortcut = $wsh.CreateShortcut($startMenuShortcut)
    $shortcut.TargetPath = $portableExe
    $shortcut.WorkingDirectory = $portableDir
    $shortcut.Description = "Livestream Desktop Wallpaper"
    $shortcut.Save()
    Write-Host "Start menu shortcut: $startMenuShortcut"
}

function Ensure-LogonShortcut {
    param(
        [string]$ExePath = $portableExe,
        [string]$ShortcutPath = $logonShortcut,
        [string]$WorkingDirectory = $portableDir
    )

    if (-not (Test-Path -LiteralPath $ExePath)) {
        throw "Cannot add the sign-in shortcut because the app exe is missing: $ExePath"
    }

    $startupDir = Split-Path -Parent $ShortcutPath
    if ([string]::IsNullOrWhiteSpace($startupDir)) {
        throw "Windows did not provide a folder for the sign-in shortcut."
    }

    New-Item -ItemType Directory -Force -Path $startupDir | Out-Null
    $wsh = New-Object -ComObject WScript.Shell
    $shortcut = $wsh.CreateShortcut($ShortcutPath)
    $shortcut.TargetPath = $ExePath
    $shortcut.WorkingDirectory = $WorkingDirectory
    $shortcut.Description = "Start the livestream wallpaper when you sign in to Windows"
    $shortcut.Save()
    Write-Host "Sign-in shortcut: $ShortcutPath"
}

function Remove-LogonShortcut {
    param([string]$ShortcutPath = $logonShortcut)

    $paths = @($ShortcutPath)
    $startupDir = Split-Path -Parent $ShortcutPath
    if (-not [string]::IsNullOrWhiteSpace($startupDir)) {
        $paths += (Join-Path $startupDir $legacyShortcutName)
    }

    $removed = $false
    foreach ($path in ($paths | Select-Object -Unique)) {
        if ([string]::IsNullOrWhiteSpace($path) -or -not (Test-Path -LiteralPath $path)) {
            continue
        }

        Remove-Item -LiteralPath $path -Force
        Write-Host "Removed sign-in shortcut: $path"
        $removed = $true
    }

    if (-not $removed) {
        Write-Host "No sign-in shortcut to remove."
    }
}

function Start-AppIfNeeded {
    $running = @(Get-AppProcesses)
    if ($running.Count -gt 0) {
        Write-Host "Already running (PID(s): $($running.Id -join ', ')). Idempotent - nothing to start."
        return
    }

    if (-not (Test-Path $portableExe)) {
        throw "Missing $portableExe"
    }

    Write-Step "Start portable app"
    Start-Process -FilePath $portableExe -WorkingDirectory $portableDir | Out-Null
    Start-Sleep -Milliseconds 800
    $after = @(Get-AppProcesses)
    if ($after.Count -eq 0) {
        Write-Warning "Process did not stay running. Check %AppData%\ActiveWallpaperAppForLivestreams\app.log"
    }
    else {
        Write-Host "Started PID(s): $($after.Id -join ', ')"
    }
}

function Stop-AppGracefully {
    $procs = @(Get-AppProcesses)
    if ($procs.Count -eq 0) {
        Write-Host "No running $processName process."
        return
    }

    Write-Step "Stop wallpaper process (graceful)"
    # Named quit event - App tears down WorkerW/WebView/tray cleanly (CloseMainWindow is unreliable for tray hosts).
    try {
        $quit = [System.Threading.EventWaitHandle]::new(
            $false,
            [System.Threading.EventResetMode]::AutoReset,
            "Local\ActiveWallpaperAppForLivestreams-Quit")
        [void]$quit.Set()
        $quit.Dispose()
        Write-Host "Signaled Local\ActiveWallpaperAppForLivestreams-Quit."
    }
    catch {
        Write-Host "Quit signal failed: $($_.Exception.Message); falling back to CloseMainWindow."
        foreach ($p in $procs) {
            try { [void]$p.CloseMainWindow() } catch { }
        }
    }

    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline) {
        $left = @(Get-AppProcesses)
        if ($left.Count -eq 0) { break }
        Start-Sleep -Milliseconds 250
    }

    $left = @(Get-AppProcesses)
    if ($left.Count -gt 0) {
        Write-Host "Force-stopping remaining PID(s): $($left.Id -join ', ') (process exit tears down WorkerW child HWND)."
        $left | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 400
    }

    Write-Host "Wallpaper process stopped."
}

function Remove-StartMenuLinks {
    $patterns = @(
        $startMenuShortcut,
        (Join-Path $startMenuDir "Active Wallpaper*.lnk"),
        (Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\Active Wallpaper*.lnk")
    )

    $removed = 0
    foreach ($pattern in $patterns) {
        Get-Item $pattern -ErrorAction SilentlyContinue | ForEach-Object {
            Remove-Item $_.FullName -Force -ErrorAction SilentlyContinue
            Write-Host "Removed shortcut: $($_.FullName)"
            $removed++
        }
    }

    if ($removed -eq 0) {
        Write-Host "No Start menu shortcuts found."
    }
}

function Remove-AppxIfPresent {
    Write-Step "Remove AppX registration if present"
    $pkgs = @()
    try {
        $pkgs = @(Get-AppxPackage -Name "*$packageFamilyHint*" -ErrorAction SilentlyContinue)
    }
    catch {
        Write-Host "Get-AppxPackage unavailable or failed: $($_.Exception.Message)"
        return
    }

    if ($pkgs.Count -eq 0) {
        Write-Host "No AppX package matching *$packageFamilyHint* for this user."
        return
    }

    foreach ($pkg in $pkgs) {
        Write-Host "Removing AppX: $($pkg.PackageFullName)"
        try {
            Remove-AppxPackage -Package $pkg.PackageFullName -ErrorAction Stop
        }
        catch {
            Write-Warning "Failed to remove $($pkg.PackageFullName): $($_.Exception.Message)"
        }
    }
}

function Register-WindowsUninstall {
    param(
        [string]$ExePath = $portableExe,
        [string]$InstallDirectory = $portableDir,
        [string]$RegistryPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ActiveWallpaperAppForLivestreams",
        [string]$VersionFile = $(Join-Path $root "VERSION")
    )

    if (-not (Test-Path -LiteralPath $ExePath)) {
        throw "Cannot register Windows uninstall; exe missing: $ExePath"
    }

    $version = "0.0.0.0"
    if (Test-Path -LiteralPath $VersionFile) {
        $version = (Get-Content -LiteralPath $VersionFile -Raw).Trim()
        if ($version.StartsWith("v") -or $version.StartsWith("V")) {
            $version = $version.Substring(1)
        }
    }

    New-Item -Path $RegistryPath -Force | Out-Null
    $quoted = "`"$ExePath`" --uninstall"
    Set-ItemProperty -Path $RegistryPath -Name DisplayName -Value "Livestream Desktop Wallpaper"
    Set-ItemProperty -Path $RegistryPath -Name DisplayVersion -Value $version
    Set-ItemProperty -Path $RegistryPath -Name Publisher -Value "The Active Wallpaper App For Livestreams authors"
    Set-ItemProperty -Path $RegistryPath -Name InstallLocation -Value $InstallDirectory
    Set-ItemProperty -Path $RegistryPath -Name UninstallString -Value $quoted
    Set-ItemProperty -Path $RegistryPath -Name QuietUninstallString -Value $quoted
    # The exe icon resource supplies the picture. A path with no icon resource shows a generic tile.
    Set-ItemProperty -Path $RegistryPath -Name DisplayIcon -Value $ExePath
    Set-ItemProperty -Path $RegistryPath -Name NoModify -Type DWord -Value 1
    Set-ItemProperty -Path $RegistryPath -Name NoRepair -Type DWord -Value 1

    $bytes = (Get-ChildItem -LiteralPath $InstallDirectory -Recurse -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum
    if ($bytes -gt 0) {
        $kb = [int][Math]::Ceiling($bytes / 1kb)
        Set-ItemProperty -Path $RegistryPath -Name EstimatedSize -Type DWord -Value $kb
    }

    Write-Host "Windows uninstall entry: $RegistryPath"
}

function Remove-WindowsUninstallRegistration {
    param(
        [string]$RegistryPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ActiveWallpaperAppForLivestreams"
    )

    if (Test-Path -LiteralPath $RegistryPath) {
        Remove-Item -LiteralPath $RegistryPath -Recurse -Force
        Write-Host "Removed Windows uninstall entry."
        return
    }

    Write-Host "No Windows uninstall entry to remove."
}

function Set-NoFirstAvailablePreference {
    $settingsPath = Join-Path $settingsDir "settings.json"
    $marker = Join-Path $settingsDir "no-first-available"
    if ($NoFirstAvailable) {
        if (Test-Path -LiteralPath $settingsPath) {
            Write-Host "-NoFirstAvailable left the saved first-available preference unchanged."
            return
        }

        if (-not (Test-Path -LiteralPath $portableExe)) {
            throw "Cannot record -NoFirstAvailable because the app exe is missing: $portableExe"
        }

        Write-Host "First launch will not auto-switch to the first livestream (-NoFirstAvailable)."
        & $portableExe --no-first-available
        if ($LASTEXITCODE -ne 0) {
            throw "Could not record -NoFirstAvailable (exit $LASTEXITCODE)."
        }

        return
    }

    if ((Test-Path -LiteralPath $marker) -and -not (Test-Path -LiteralPath $settingsPath)) {
        Remove-Item -LiteralPath $marker -Force
        Write-Host "Cleared an earlier -NoFirstAvailable marker. The first launch auto-switches."
    }
}

function Invoke-Install {
    Write-Step "Quick Install (portable preferred)"
    Write-Host "Installing version $(Get-InstallVersion)"
    # The developer CLI install and Quick Install are this same command.
    # The portable publish is framework-dependent, so the .NET 8 Desktop Runtime is required.
    Assert-InstallRuntimes -DesktopRuntimeRequired
    Ensure-PortablePublish
    Ensure-StartMenuShortcut
    if ($NoStartAtLogon) {
        Remove-LogonShortcut
        Write-Host "Sign-in startup is off."
    }
    else {
        Ensure-LogonShortcut
    }
    Register-WindowsUninstall
    Set-NoFirstAvailablePreference
    Start-AppIfNeeded
    Write-Host "Quick Install done. Tray icon controls the livestream wallpaper."
    Write-Host "Windows Settings can uninstall this portable copy. Settings stay in $settingsDir."
}

function Test-ReparsePoint([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) {
        return $false
    }

    $item = Get-Item -LiteralPath $path -Force
    return [bool]($item.Attributes -band [IO.FileAttributes]::ReparsePoint)
}

function Remove-WebViewUserData {
    $webViewDir = Join-Path $localAppDir "WebView2"
    if (-not (Test-Path -LiteralPath $webViewDir)) {
        return
    }

    if (Test-ReparsePoint $webViewDir) {
        Write-Warning "Left WebView user data in place because it is a link: $webViewDir"
        return
    }

    Remove-Item -LiteralPath $webViewDir -Recurse -Force
    Write-Host "Removed WebView user data: $webViewDir"
}

# Stable across builds. Each MSI gets a new ProductCode; Windows Installer maps this UpgradeCode to the installed one.
$MsiUpgradeCode = "{6f2a9c4e-1b87-4d35-8e6a-0c4f7b2d91a3}"

function Get-MsiStringListCount($list) {
    if ($null -eq $list) {
        return 0
    }

    # PowerShell enumerates this COM list as empty, so Count and foreach both miss installed products.
    return [int]$list.GetType().InvokeMember("Count", "GetProperty", $null, $list, $null)
}

function Get-MsiStringListItem($list, [int]$index) {
    return [string]$list.GetType().InvokeMember("Item", "GetProperty", $null, $list, @($index))
}

function Add-MsiProductCode($found, [string]$codeText) {
    $list = @($found)
    $trimmed = $codeText.Trim().Trim("{}")
    $parsed = [guid]::Empty
    if (-not [guid]::TryParse($trimmed, [ref]$parsed)) {
        Write-Warning "Skipping an MSI product code that is not a GUID."
        return ,$list
    }

    $list += $parsed.ToString("B").ToUpperInvariant()
    return ,$list
}

function Get-UninstallRegistryProductCodes {
    # HKLM only. A per-machine product is registered there. HKCU is writable by the user, so an
    # elevated purge must not treat a planted Uninstall key as a product code to pass to msiexec.
    $roots = @(
        "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    )
    $found = @()
    foreach ($root in $roots) {
        if (-not (Test-Path $root)) {
            continue
        }

        foreach ($key in @(Get-ChildItem -LiteralPath $root -ErrorAction SilentlyContinue)) {
            $name = [string]$key.GetValue("DisplayName")
            $publisher = [string]$key.GetValue("Publisher")
            if ($name -ne "Livestream Desktop Wallpaper") {
                continue
            }

            if ($publisher -ne "The Active Wallpaper App For Livestreams authors") {
                continue
            }

            $uninstall = [string]$key.GetValue("UninstallString")
            $match = [regex]::Match($uninstall, "\{[0-9A-Fa-f-]{36}\}")
            if (-not $match.Success) {
                continue
            }

            $found = Add-MsiProductCode $found $match.Value
        }
    }

    return $found
}

function Get-InstalledMsiProductCodes {
    $installer = $null
    $found = @()
    try {
        $installer = New-Object -ComObject WindowsInstaller.Installer
        $related = $installer.GetType().InvokeMember(
            "RelatedProducts",
            "GetProperty",
            $null,
            $installer,
            @($MsiUpgradeCode))
        $count = Get-MsiStringListCount $related
        for ($i = 0; $i -lt $count; $i++) {
            $found = Add-MsiProductCode $found (Get-MsiStringListItem $related $i)
        }
    }
    catch {
        Write-Warning "Could not ask Windows Installer which product is installed: $($_.Exception.Message)"
    }
    finally {
        if ($null -ne $installer) {
            [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($installer)
        }
    }

    foreach ($code in @(Get-UninstallRegistryProductCodes)) {
        $found = Add-MsiProductCode $found $code
    }

    return @($found | Select-Object -Unique)
}

function Test-IsElevated {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Invoke-MsiExecUninstall([string]$code) {
    $parsed = [guid]::Empty
    if (-not [guid]::TryParse($code.Trim().Trim("{}"), [ref]$parsed)) {
        throw "Refusing to uninstall an MSI product code that is not a GUID."
    }

    $product = $parsed.ToString("B").ToUpperInvariant()
    $start = @{
        FilePath = "$env:SystemRoot\System32\msiexec.exe"
        ArgumentList = @("/x", $product, "/qn", "/norestart")
        Wait = $true
        PassThru = $true
    }
    # An unelevated per-machine uninstall exits 1603. Ask Windows to approve this one process.
    if (-not (Test-IsElevated)) {
        Write-Host "Asking Windows to approve the MSI uninstall."
        $start.Verb = "RunAs"
    }

    try {
        $proc = Start-Process @start
    }
    catch {
        Write-Warning "MSI uninstall did not start: $($_.Exception.Message)"
        return 1223
    }

    if ($null -eq $proc.ExitCode) {
        try {
            $proc.Refresh()
            if (-not $proc.HasExited) {
                $proc.WaitForExit()
            }
        }
        catch {
            Write-Warning "msiexec /x $product did not report an exit code."
            return 1603
        }
    }

    if ($null -eq $proc.ExitCode) {
        Write-Warning "msiexec /x $product did not report an exit code."
        return 1603
    }

    return [int]$proc.ExitCode
}

function Uninstall-InstalledMsi {
    $codes = @(Get-InstalledMsiProductCodes)
    if ($codes.Count -eq 0) {
        Write-Host "No MSI install is registered for this app."
        return $false
    }

    $failed = $false
    foreach ($code in $codes) {
        Write-Host "Uninstalling MSI $code"
        $exit = Invoke-MsiExecUninstall $code
        if ($exit -in 0, 3010, 1605) {
            Write-Host "MSI uninstall finished for $code (exit $exit)."
        }
        else {
            Write-Warning "msiexec /x $code exited $exit."
            $failed = $true
        }
    }

    return $failed
}

function Remove-LocalAppData {
    if (Test-ReparsePoint $localAppDir) {
        Write-Warning "Left local app data in place because it is a link: $localAppDir"
        return
    }

    $webViewDir = Join-Path $localAppDir "WebView2"
    if (Test-ReparsePoint $webViewDir) {
        Get-ChildItem -LiteralPath $localAppDir -Force |
            Where-Object { $_.Name -ne "WebView2" } |
            Remove-Item -Recurse -Force
        Write-Host "Left the WebView link in place: $webViewDir"
        return
    }

    Remove-Item -LiteralPath $localAppDir -Recurse -Force
    Write-Host "Removed local app data: $localAppDir"
}

function Invoke-Uninstall {
    Write-Step "Quick Uninstall"
    Stop-AppGracefully
    Remove-StartMenuLinks
    Remove-LogonShortcut
    Remove-AppxIfPresent
    Remove-WindowsUninstallRegistration

    if ($Purge) {
        Write-Step "Purge MSI install, LocalAppData, and settings (-Purge)"
        $msiUninstallFailed = Uninstall-InstalledMsi
        Remove-WebViewUserData
        if (Test-Path $portableDir) {
            Remove-Item $portableDir -Recurse -Force
            Write-Host "Removed portable folder: $portableDir"
        }
        $zip = Join-Path $artifacts "ActiveWallpaperAppForLivestreams-v0.4.0.24-win-x64-portable.zip"
        if (Test-Path $zip) {
            Remove-Item $zip -Force
            Write-Host "Removed portable zip: $zip"
        }
        $builtMsi = Join-Path $artifacts "ActiveWallpaperAppForLivestreams-v0.4.0.24-win-x64.msi"
        if (Test-Path $builtMsi) {
            Write-Host "Left the built MSI in place: $builtMsi"
        }
        if (Test-Path $settingsDir) {
            Remove-Item $settingsDir -Recurse -Force
            Write-Host "Removed settings: $settingsDir"
        }
        if (Test-Path $localAppDir) {
            Remove-LocalAppData
        }
        if ($msiUninstallFailed) {
            throw "MSI uninstall did not succeed. Local AppData was still cleaned."
        }
    }
    else {
        Write-Host "Left install files in place (default), including the availability log and pre-recorded links."
        Write-Host "  Portable: $portableDir"
        Write-Host "  Settings, availability log, and pre-recorded links: $settingsDir"
        Write-Host "  WebView user data: $(Join-Path $localAppDir 'WebView2')"
        Write-Host "Pass -Purge to uninstall an installed MSI, then remove LocalAppData, the install folder, settings, and logs."
    }

    Write-Host "Quick Uninstall done."
}

function Invoke-Test {
    Write-Step "dotnet test"
    dotnet test $sln -c $Configuration --nologo | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet test failed with exit code $LASTEXITCODE"
    }
}

function Show-Help {
    @"
Livestream Desktop Wallpaper developer CLI

  install     Publish portable bits if needed, ensure Start menu shortcut, start app (idempotent).
              Stops and names the download page if the .NET 8 Desktop Runtime or the WebView2 Runtime is missing.
              Also puts a shortcut in the per-user Startup folder so the tray and wallpaper load
              at the next Windows sign-in. That is on by default.
              Registers the portable app in Windows Settings so Uninstall there can remove it.
  install -NoStartAtLogon
              Same install, without the sign-in shortcut. Removes one left by an earlier install.
  install -NoFirstAvailable
              Same install, but the first launch keeps the saved stream instead of auto-switching
              to the first livestream. Writes %AppData%\ActiveWallpaperAppForLivestreams\no-first-available
              only when settings.json is not already there. A later launch keeps the tray choice.
              Install without this switch removes that marker when settings.json is still absent.
  uninstall   Stop app / detach wallpaper path, remove Start menu shortcuts, the sign-in shortcut,
              the Windows Settings entry, and AppX if present.
              Default keeps the portable folder, the %AppData% settings, availability log, and pre-recorded links,
              and %LocalAppData%\ActiveWallpaperAppForLivestreams\WebView2. Use -Purge to uninstall the MSI
              with msiexec /x and its product code when one is installed, then remove LocalAppData
              (including WebView2), the portable folder, settings, and logs. If this PowerShell is not
              already elevated, Windows asks to approve that uninstall. The built MSI file under artifacts
              is kept.
              Windows Settings -> Apps runs the portable exe with --uninstall, which removes the
              portable program folder and keeps the settings folder.
  test        Run solution tests (dotnet test).

Examples:
  powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 install
  powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 install -NoStartAtLogon
  powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 install -NoFirstAvailable
  powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 uninstall
  powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 uninstall -Purge
  powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 test
"@ | Write-Host
}

# Dot-sourcing loads the functions without installing or uninstalling.
if ($MyInvocation.InvocationName -ne '.') {
    switch ($Command) {
        "install"   { Invoke-Install }
        "uninstall" { Invoke-Uninstall }
        "test"      { Invoke-Test }
        "help"      { Show-Help }
    }
}
