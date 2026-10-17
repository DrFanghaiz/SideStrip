$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path $PSScriptRoot 'disk-probe.exe'
& $compiler /nologo /target:exe /platform:x64 /optimize+ /warnaserror+ /langversion:5 `
    /r:System.dll /r:System.Core.dll /r:System.Web.Extensions.dll `
    ('/out:' + $output) (Join-Path $projectRoot 'DiskMetrics.cs') (Join-Path $PSScriptRoot 'disk-probe.cs')
if ($LASTEXITCODE -ne 0) { throw 'Disk module compilation failed.' }
& $output (Join-Path $PSScriptRoot 'disk-results.json')
if ($LASTEXITCODE -ne 0) { throw ('Disk verification failed: ' + $LASTEXITCODE) }
