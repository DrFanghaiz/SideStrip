param([string]$OutputPath = (Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference = 'Stop'
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$outputDirectory = $OutputPath
$sensorRuntime = Join-Path $PSScriptRoot '.vendor\LibreHardwareMonitor-0.9.6\runtime'
if (-not (Test-Path -LiteralPath (Join-Path $sensorRuntime 'LibreHardwareMonitorLib.dll'))) {
    throw 'Missing pinned LibreHardwareMonitor 0.9.6 runtime. See .vendor/LibreHardwareMonitor-0.9.6/README.md.'
}
New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
& $compilerPath /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ /utf8output `
    ('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest')) `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    ('/r:' + (Join-Path $sensorRuntime 'LibreHardwareMonitorLib.dll')) `
    ('/out:' + (Join-Path $outputDirectory 'SideStrip.exe')) `
    (Join-Path $PSScriptRoot 'Native.cs') (Join-Path $PSScriptRoot 'SideStrip.cs') `
    (Join-Path $PSScriptRoot 'AppSettings.cs') (Join-Path $PSScriptRoot 'Appearance.cs') `
    (Join-Path $PSScriptRoot 'SettingsForm.cs') (Join-Path $PSScriptRoot 'HardwareSensors.cs') `
    (Join-Path $PSScriptRoot 'Metrics.cs') (Join-Path $PSScriptRoot 'StripLayout.cs') (Join-Path $PSScriptRoot 'DiskMetrics.cs')
if ($LASTEXITCODE -ne 0) { throw 'SideStrip compilation failed.' }
Get-ChildItem -LiteralPath $sensorRuntime -Filter '*.dll' -File | Copy-Item -Destination $outputDirectory -Force
Get-Item -LiteralPath (Join-Path $outputDirectory 'SideStrip.exe') | Select-Object FullName, Length
