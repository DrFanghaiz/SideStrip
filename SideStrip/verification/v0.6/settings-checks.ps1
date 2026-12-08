param([switch]$Run)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$runtime=Join-Path $root '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$out=Join-Path $PSScriptRoot 'settings-build'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$sources = Get-ChildItem -Path (Join-Path $root 'src') -Filter '*.cs' -File -Recurse |
    Where-Object Name -NE 'AssemblyInfo.cs' | Sort-Object FullName | Select-Object -ExpandProperty FullName
& (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe') /nologo /target:exe /main:SettingsChecks /platform:x64 /optimize+ /warnaserror+ /utf8output /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ('/r:'+(Join-Path $runtime 'LibreHardwareMonitorLib.dll')) ('/out:'+(Join-Path $out 'settings-checks.exe')) $sources (Join-Path $PSScriptRoot 'settings-checks.cs')
if($LASTEXITCODE -ne 0){throw 'Settings checks build failed.'}
Get-ChildItem -LiteralPath $runtime -Filter '*.dll' -File | Copy-Item -Destination $out -Force
if($Run){& (Join-Path $out 'settings-checks.exe') $PSScriptRoot;if($LASTEXITCODE -ne 0){throw 'Settings checks failed; see settings-checks.json.'}}
