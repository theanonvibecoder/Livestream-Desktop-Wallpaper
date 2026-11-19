# Installs the public sideload CER into Local Machine\Trusted People (admin required).
param(
    [string]$CerPath = (Join-Path $PSScriptRoot "certs\ActiveWallpaper-Sideload.cer")
)

$ErrorActionPreference = "Stop"
if (-not (Test-Path $CerPath)) {
    throw "Certificate not found: $CerPath. Run New-SideloadCertificate.ps1 / Build-Packages.ps1 first."
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).
    IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    throw "Run this script from an elevated PowerShell (Run as administrator)."
}

Import-Certificate -FilePath $CerPath -CertStoreLocation "Cert:\LocalMachine\TrustedPeople" | Out-Null
Write-Host "Installed $CerPath into Local Machine\Trusted People."
Write-Host "You can now sideload the signed MSIX (Developer Mode or Sideload apps must be enabled)."
