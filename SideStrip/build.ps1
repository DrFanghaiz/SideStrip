param(
    [string]$OutputPath = (Join-Path $PSScriptRoot 'bin'),
    [string]$ZipPath = '',
    [string]$IconPath = (Join-Path $PSScriptRoot 'Assets\sidestrip.ico')
)
$ErrorActionPreference = 'Stop'
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sensorRuntime = Join-Path $PSScriptRoot '.vendor\LibreHardwareMonitor-0.9.6\runtime'
if (-not (Test-Path -LiteralPath (Join-Path $sensorRuntime 'LibreHardwareMonitorLib.dll'))) {
    throw 'Missing pinned LibreHardwareMonitor 0.9.6 runtime. See .vendor/LibreHardwareMonitor-0.9.6/README.md.'
}
New-Item -ItemType Directory -Path $OutputPath -Force | Out-Null
if (-not (Test-Path -LiteralPath $IconPath)) { throw "Missing application icon: $IconPath" }
& $compilerPath /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ /utf8output `
    ('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest')) `
    ('/win32icon:' + $IconPath) `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    ('/r:' + (Join-Path $sensorRuntime 'LibreHardwareMonitorLib.dll')) `
    ('/out:' + (Join-Path $OutputPath 'SideStrip.exe')) `
    (Join-Path $PSScriptRoot 'AssemblyInfo.cs') (Join-Path $PSScriptRoot 'Native.cs') (Join-Path $PSScriptRoot 'SideStrip.cs') `
    (Join-Path $PSScriptRoot 'AppSettings.cs') (Join-Path $PSScriptRoot 'Appearance.cs') `
    (Join-Path $PSScriptRoot 'SettingsForm.cs') (Join-Path $PSScriptRoot 'SettingsControls.cs') (Join-Path $PSScriptRoot 'HardwareSensors.cs') `
    (Join-Path $PSScriptRoot 'Metrics.cs') (Join-Path $PSScriptRoot 'StripLayout.cs') (Join-Path $PSScriptRoot 'DiskMetrics.cs')
if ($LASTEXITCODE -ne 0) { throw 'SideStrip compilation failed.' }
Get-ChildItem -LiteralPath $sensorRuntime -Filter '*.dll' -File | Copy-Item -Destination $OutputPath -Force
$exe = Get-Item -LiteralPath (Join-Path $OutputPath 'SideStrip.exe')
# Packaging is opt-in via -ZipPath. Only runtime files are shipped: the exe, its DLLs and PACKAGING.txt.
if ($ZipPath.Length -ne 0) {
    if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
    $staging = Join-Path ([System.IO.Path]::GetTempPath()) ('sidestrip-pack-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $staging | Out-Null
    Copy-Item -LiteralPath (Join-Path $OutputPath 'SideStrip.exe') -Destination $staging -Force
    Get-ChildItem -LiteralPath $OutputPath -Filter '*.dll' -File | Copy-Item -Destination $staging -Force
    $readme = Join-Path $PSScriptRoot 'PACKAGING.txt'
    if (Test-Path -LiteralPath $readme) { Copy-Item -LiteralPath $readme -Destination $staging }
    Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $ZipPath -CompressionLevel Optimal
    Remove-Item -LiteralPath $staging -Recurse -Force
    Get-Item -LiteralPath $ZipPath | Select-Object FullName, Length
}
$exe | Select-Object FullName, Length
