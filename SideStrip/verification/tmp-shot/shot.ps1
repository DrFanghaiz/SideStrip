$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot '..\..'
$runtime=Join-Path $root '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$out=Join-Path $PSScriptRoot 'shot-build'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$sources=@('Native.cs','SideStrip.cs','StripLayout.cs','AppSettings.cs','Appearance.cs','SettingsForm.cs','HardwareSensors.cs','Metrics.cs','DiskMetrics.cs')|ForEach-Object{Join-Path $root $_}
& (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe') /nologo /target:exe /main:Shot /platform:x64 /optimize+ /utf8output /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ('/r:'+(Join-Path $runtime 'LibreHardwareMonitorLib.dll')) ('/out:'+(Join-Path $out 'shot.exe')) $sources (Join-Path $PSScriptRoot 'Shot.cs')
if($LASTEXITCODE -ne 0){throw 'shot build failed'}
Get-ChildItem -LiteralPath $runtime -Filter '*.dll' -File | Copy-Item -Destination $out -Force
& (Join-Path $out 'shot.exe') $args[0]
