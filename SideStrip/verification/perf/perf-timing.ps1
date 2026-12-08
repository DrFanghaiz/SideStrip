param(
    [Parameter(Mandatory=$true)][string]$Root,
    [Parameter(Mandatory=$true)][string]$Runtime,
    [Parameter(Mandatory=$true)][string]$Out
)
$ErrorActionPreference='Stop'
# ASCII only: this file must stay parseable if PowerShell reads it with a legacy code page.
New-Item -ItemType Directory -Path $Out -Force | Out-Null
$sources = Get-ChildItem -Path (Join-Path $Root 'src') -Filter '*.cs' -File -Recurse |
    Where-Object Name -NE 'AssemblyInfo.cs' | Sort-Object FullName | Select-Object -ExpandProperty FullName
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:exe /main:PerfTiming /platform:x64 /optimize+ /utf8output `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    ('/r:'+(Join-Path $Runtime 'LibreHardwareMonitorLib.dll')) `
    ('/out:'+(Join-Path $Out 'perf-timing.exe')) $sources (Join-Path $PSScriptRoot 'perf-timing.cs')
if($LASTEXITCODE -ne 0){throw 'perf-timing build failed.'}
Get-ChildItem -LiteralPath $Runtime -Filter '*.dll' -File | Copy-Item -Destination $Out -Force
& (Join-Path $Out 'perf-timing.exe')
if($LASTEXITCODE -ne 0){throw 'perf-timing run failed.'}
