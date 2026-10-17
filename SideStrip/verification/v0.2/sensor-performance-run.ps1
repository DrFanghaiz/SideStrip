$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$runtime = Join-Path $projectRoot '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$probe = Join-Path $PSScriptRoot 'sensor-performance-probe.exe'
& $compiler /nologo /target:exe /platform:x64 /optimize+ /warnaserror+ /langversion:5 `
    /r:System.dll /r:System.Core.dll /r:System.Web.Extensions.dll `
    ('/r:' + (Join-Path $runtime 'LibreHardwareMonitorLib.dll')) `
    ('/out:' + $probe) (Join-Path $projectRoot 'HardwareSensors.cs') (Join-Path $PSScriptRoot 'sensor-performance-probe.cs')
if ($LASTEXITCODE -ne 0) { throw 'Sensor performance probe compilation failed.' }
& $probe $runtime (Join-Path $PSScriptRoot 'sensor-performance-results.json')
if ($LASTEXITCODE -ne 0) { throw ('Sensor performance probe failed: ' + $LASTEXITCODE) }
