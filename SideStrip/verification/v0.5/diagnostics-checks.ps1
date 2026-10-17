$ErrorActionPreference = 'Stop'
$projectPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$runtimePath = Join-Path $projectPath '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$checkPath = Join-Path $PSScriptRoot 'diagnostics-checks.exe'
& $compilerPath /nologo /target:exe /platform:x64 /optimize+ /warnaserror+ /utf8output `
    /r:System.dll /r:System.Core.dll /r:System.Web.Extensions.dll `
    ('/r:' + (Join-Path $runtimePath 'LibreHardwareMonitorLib.dll')) `
    ('/out:' + $checkPath) (Join-Path $projectPath 'HardwareSensors.cs') (Join-Path $PSScriptRoot 'diagnostics-checks.cs')
if ($LASTEXITCODE -ne 0) { throw 'Diagnostic checks compilation failed.' }
& $checkPath $runtimePath (Join-Path $PSScriptRoot 'diagnostics-checks.json')
if ($LASTEXITCODE -ne 0) { throw 'Diagnostic checks failed.' }
