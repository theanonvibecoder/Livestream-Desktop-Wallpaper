# Generates minimal solid-color PNG assets required by Package.appxmanifest.
param(
    [string]$OutDir = (Join-Path $PSScriptRoot "Assets")
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

function Write-SolidPng([string]$path, [int]$width, [int]$height, [System.Drawing.Color]$color) {
    $bmp = New-Object System.Drawing.Bitmap $width, $height
    try {
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        try {
            $g.Clear($color)
            # Simple mark so tiles aren't a blank block.
            $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(220, 255, 255, 255)), ([Math]::Max(2, [int]($width / 24)))
            $margin = [int]($width * 0.18)
            $g.DrawRectangle($pen, $margin, $margin, $width - 2 * $margin, $height - 2 * $margin)
            $pen.Dispose()
        }
        finally { $g.Dispose() }
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally { $bmp.Dispose() }
}

$bg = [System.Drawing.Color]::FromArgb(255, 32, 32, 32)
Write-SolidPng (Join-Path $OutDir "StoreLogo.png") 50 50 $bg
Write-SolidPng (Join-Path $OutDir "Square44x44Logo.png") 44 44 $bg
Write-SolidPng (Join-Path $OutDir "Square150x150Logo.png") 150 150 $bg
Write-SolidPng (Join-Path $OutDir "Wide310x150Logo.png") 310 150 $bg
Write-SolidPng (Join-Path $OutDir "SplashScreen.png") 620 300 $bg

Write-Host "Wrote package assets to $OutDir"
