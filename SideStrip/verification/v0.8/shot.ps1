param([string]$Out = "")
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$runtime = Join-Path $root '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$build = Join-Path $PSScriptRoot 'shot-build'
if ($Out.Length -eq 0) { $Out = Join-Path $root 'bin-v2.2\screenshots-material' }
New-Item -ItemType Directory -Path $build -Force | Out-Null
New-Item -ItemType Directory -Path $Out -Force | Out-Null
# ASCII only in this file: PowerShell may read it with a legacy code page.
$sources = @('Native.cs','SideStrip.cs','StripLayout.cs','AppSettings.cs','Appearance.cs','SettingsForm.cs','SettingsControls.cs','HardwareSensors.cs','Metrics.cs','DiskMetrics.cs') | ForEach-Object { Join-Path $root $_ }
& (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe') /nologo /target:exe /main:Shot /platform:x64 /optimize+ /warnaserror+ /utf8output /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ('/r:' + (Join-Path $runtime 'LibreHardwareMonitorLib.dll')) ('/out:' + (Join-Path $build 'shot.exe')) $sources (Join-Path $PSScriptRoot 'shot.cs')
if ($LASTEXITCODE -ne 0) { throw 'Shot build failed.' }
Get-ChildItem -LiteralPath $runtime -Filter '*.dll' -File | Copy-Item -Destination $build -Force
& (Join-Path $build 'shot.exe') $Out
if ($LASTEXITCODE -ne 0) { throw 'Shot run failed.' }
Get-ChildItem -LiteralPath $Out -Filter '*.png' | Select-Object Name, Length | Format-Table -AutoSize
