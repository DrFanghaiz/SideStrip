$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$runtimeDirectory = Join-Path $projectRoot '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path $PSScriptRoot 'sensor-module.exe'
& $compiler /nologo /target:exe /platform:x64 /optimize+ /warnaserror+ /langversion:5 `
    /r:System.dll /r:System.Core.dll /r:System.Web.Extensions.dll `
    ('/r:' + (Join-Path $runtimeDirectory 'LibreHardwareMonitorLib.dll')) `
    ('/out:' + $output) (Join-Path $projectRoot 'HardwareSensors.cs') (Join-Path $PSScriptRoot 'sensor-module.cs')
if ($LASTEXITCODE -ne 0) { throw 'Hardware sensor module compilation failed.' }
& $output $runtimeDirectory (Join-Path $PSScriptRoot 'sensor-module-results.json')
if ($LASTEXITCODE -ne 0) { throw ('Hardware sensor verification failed: ' + $LASTEXITCODE) }
