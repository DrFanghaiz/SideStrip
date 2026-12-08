param([switch]$Run)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$runtime=Join-Path $root '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$out=Join-Path $PSScriptRoot 'out'
New-Item -ItemType Directory -Path $out -Force | Out-Null
# ASCII only: this file must stay parseable if PowerShell reads it with a legacy code page.
$sources = Get-ChildItem -Path (Join-Path $root 'src') -Filter '*.cs' -File -Recurse |
    Where-Object Name -NE 'AssemblyInfo.cs' | Sort-Object FullName | Select-Object -ExpandProperty FullName
& (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe') /nologo /target:exe /main:SettingsV24Checks /platform:x64 /optimize+ /warnaserror+ /utf8output /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ('/r:'+(Join-Path $runtime 'LibreHardwareMonitorLib.dll')) ('/out:'+(Join-Path $out 'v24-ui-checks.exe')) $sources (Join-Path $PSScriptRoot 'v24-ui-checks.cs')
if($LASTEXITCODE -ne 0){throw 'Settings v2.4 UI checks build failed.'}
Get-ChildItem -LiteralPath $runtime -Filter '*.dll' -File | Copy-Item -Destination $out -Force
if($Run){& (Join-Path $out 'v24-ui-checks.exe') $PSScriptRoot;if($LASTEXITCODE -ne 0){throw 'Settings v2.4 UI checks failed; see v24-ui-checks.json.'}}
