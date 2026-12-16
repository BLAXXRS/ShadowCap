$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "C# compiler not found at $csc"
}

$wpfDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$fxDir  = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"

# Generate multi-size PNG-encoded ShadowCap.ico
Add-Type -AssemblyName System.Drawing
$icoPath = Join-Path $PSScriptRoot "src\ShadowCap.ico"
$sizes = @(32, 64)
$pngBlobs = New-Object System.Collections.Generic.List[byte[]]
foreach ($sz in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($sz, $sz)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $bg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 16, 20, 27))
    $gr = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 118, 185, 0))
    $m1 = [float]($sz * 0.04)
    $m2 = [float]($sz * 0.16)
    $m3 = [float]($sz * 0.34)
    $g.FillEllipse($bg, $m1, $m1, $sz - 2 * $m1, $sz - 2 * $m1)
    $g.FillEllipse($gr, $m2, $m2, $sz - 2 * $m2, $sz - 2 * $m2)
    $g.FillEllipse($bg, $m3, $m3, $sz - 2 * $m3, $sz - 2 * $m3)
    $g.Dispose()
    $bg.Dispose()
    $gr.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $pngBlobs.Add($ms.ToArray())
    $ms.Dispose()
}

$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0) # reserved
$bw.Write([uint16]1) # ICO type
$bw.Write([uint16]$sizes.Count)
$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $blob = $pngBlobs[$i]
    $bw.Write([byte]($s % 256))
    $bw.Write([byte]($s % 256))
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$blob.Length)
    $bw.Write([uint32]$offset)
    $offset += $blob.Length
}
foreach ($blob in $pngBlobs) {
    $bw.Write($blob)
}
$bw.Close()
$fs.Close()

# 1. Build ShadowCap.exe (use staging path if ShadowCap.exe is currently running)
$outExe = Join-Path $PSScriptRoot "ShadowCap.exe"
$payloadExe = $outExe
$sources = Get-ChildItem (Join-Path $PSScriptRoot "src\*.cs") | ForEach-Object { $_.FullName }

$running = Get-Process ShadowCap -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $outExe }
if ($running) {
    $stageDir = Join-Path $env:TEMP "ShadowCap_build_stage"
    New-Item -ItemType Directory -Force -Path $stageDir | Out-Null
    $payloadExe = Join-Path $stageDir "ShadowCap.exe"
    Write-Host "ShadowCap.exe is currently running; staging payload build at $payloadExe" -ForegroundColor Yellow
}

$argsList = @(
    "/nologo"
    "/target:winexe"
    "/platform:x64"
    "/unsafe"
    "/optimize+"
    "/win32icon:$icoPath"
    "/out:$payloadExe"
    "/reference:$wpfDir\PresentationCore.dll"
    "/reference:$wpfDir\PresentationFramework.dll"
    "/reference:$wpfDir\WindowsBase.dll"
    "/reference:$fxDir\System.Xaml.dll"
    "/reference:$fxDir\System.Drawing.dll"
    "/reference:$fxDir\System.Windows.Forms.dll"
    "/reference:$fxDir\System.Runtime.Serialization.dll"
) + $sources

Write-Host "Building ShadowCap.exe..." -ForegroundColor Green
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "ShadowCap.exe compilation failed with exit code $LASTEXITCODE"
}

$sizeKB = [math]::Round((Get-Item $payloadExe).Length / 1024.0, 1)
Write-Host "Build succeeded: $payloadExe ($sizeKB KB)" -ForegroundColor Cyan

# 2. Build ShadowCapSetup.exe (Installer + Uninstaller with embedded ShadowCap.exe)
$setupSrc = Join-Path $PSScriptRoot "installer\Installer.cs"
$setupExe = Join-Path $PSScriptRoot "ShadowCapSetup.exe"
$setupArgs = @(
    "/nologo"
    "/target:winexe"
    "/platform:x64"
    "/optimize+"
    "/win32icon:$icoPath"
    "/resource:$payloadExe,ShadowCap.exe"
    "/out:$setupExe"
    "/reference:$wpfDir\PresentationCore.dll"
    "/reference:$wpfDir\PresentationFramework.dll"
    "/reference:$wpfDir\WindowsBase.dll"
    "/reference:$fxDir\System.Xaml.dll"
    "/reference:$fxDir\System.Windows.Forms.dll"
    $setupSrc
)

Write-Host "Building ShadowCapSetup.exe..." -ForegroundColor Green
& $csc @setupArgs
if ($LASTEXITCODE -ne 0) {
    throw "ShadowCapSetup.exe compilation failed with exit code $LASTEXITCODE"
}

$setupKB = [math]::Round((Get-Item $setupExe).Length / 1024.0, 1)
Write-Host "Installer succeeded: $setupExe ($setupKB KB)" -ForegroundColor Cyan
