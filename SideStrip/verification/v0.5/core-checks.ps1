$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$runtime = Join-Path $projectRoot '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$executable = Join-Path $PSScriptRoot 'core-checks.exe'
$sources = @('Native.cs', 'AppSettings.cs', 'Metrics.cs', 'HardwareSensors.cs') | ForEach-Object { Join-Path $projectRoot $_ }
& $compiler /nologo /target:exe /main:CoreChecks /platform:x64 /optimize+ /warnaserror+ /utf8output `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    ('/r:' + (Join-Path $runtime 'LibreHardwareMonitorLib.dll')) ('/out:' + $executable) `
    $sources (Join-Path $PSScriptRoot 'core-checks.cs')
if ($LASTEXITCODE -ne 0) { throw 'Core checks compilation failed.' }
& $executable (Join-Path $PSScriptRoot 'core-checks.json')
if ($LASTEXITCODE -ne 0) { throw 'Core checks failed. See core-checks.json.' }
