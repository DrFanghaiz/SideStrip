param([switch]$Run)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$runtime=Join-Path $root '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$out=Join-Path $PSScriptRoot 'settings-apply-build'
New-Item -ItemType Directory -Path $out -Force | Out-Null
# ASCII only: this file must stay parseable if PowerShell reads it with a legacy code page.
$sources=@('Native.cs','SideStrip.cs','StripLayout.cs','AppSettings.cs','Appearance.cs','SettingsForm.cs','SettingsControls.cs','HardwareSensors.cs','Metrics.cs','DiskMetrics.cs') | ForEach-Object {Join-Path $root $_}
& (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe') /nologo /target:exe /main:SettingsApplyChecks /platform:x64 /optimize+ /warnaserror+ /utf8output /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ('/r:'+(Join-Path $runtime 'LibreHardwareMonitorLib.dll')) ('/out:'+(Join-Path $out 'settings-apply-checks.exe')) $sources (Join-Path $PSScriptRoot 'settings-apply-checks.cs')
if($LASTEXITCODE -ne 0){throw 'Settings apply checks build failed.'}
Get-ChildItem -LiteralPath $runtime -Filter '*.dll' -File | Copy-Item -Destination $out -Force
if($Run){& (Join-Path $out 'settings-apply-checks.exe') $PSScriptRoot;if($LASTEXITCODE -ne 0){throw 'Settings apply checks failed; see settings-apply-checks.json.'}}
