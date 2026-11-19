# Creates a local self-signed code-signing certificate for MSIX sideload only.
# Not trusted by default and NOT suitable as a publicly trusted publisher cert.
param(
    [string]$OutDir = (Join-Path $PSScriptRoot "certs"),
    [string]$Subject = "CN=Active Wallpaper Sideload Authors",
    [string]$FriendlyName = "Active Wallpaper Sideload (local only)",
    [securestring]$Password = (ConvertTo-SecureString "LocalSideloadOnly!" -AsPlainText -Force)
)

$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$pfxPath = Join-Path $OutDir "ActiveWallpaper-Sideload.pfx"
$cerPath = Join-Path $OutDir "ActiveWallpaper-Sideload.cer"

if (Test-Path $pfxPath) {
    Write-Host "PFX already exists: $pfxPath"
    Write-Host "Delete it first if you need to regenerate."
    exit 0
}

$cert = New-SelfSignedCertificate `
    -Type CodeSigningCert `
    -Subject $Subject `
    -FriendlyName $FriendlyName `
    -KeyUsage DigitalSignature `
    -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3") `
    -CertStoreLocation "Cert:\CurrentUser\My" `
    -NotAfter (Get-Date).AddYears(5)

Export-PfxCertificate -Cert $cert -FilePath $pfxPath -Password $Password | Out-Null
Export-Certificate -Cert $cert -FilePath $cerPath | Out-Null

Write-Host "Created:"
Write-Host "  PFX (private): $pfxPath"
Write-Host "  CER (public):  $cerPath"
Write-Host "Subject: $Subject"
Write-Host "Password (local script default): LocalSideloadOnly!"
Write-Host "Install the CER into Local Machine\Trusted People before sideloading the MSIX."
