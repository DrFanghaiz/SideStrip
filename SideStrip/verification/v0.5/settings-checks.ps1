$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$runtime = Join-Path $projectRoot '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path $PSScriptRoot 'settings-build'
$executable = Join-Path $output 'settings-checks.exe'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$sources = @('Native.cs', 'SideStrip.cs', 'StripLayout.cs', 'AppSettings.cs', 'Appearance.cs', 'SettingsForm.cs', 'HardwareSensors.cs', 'Metrics.cs', 'DiskMetrics.cs') | ForEach-Object { Join-Path $projectRoot $_ }
& $compiler /nologo /target:exe /main:SettingsChecks /platform:x64 /optimize+ /warnaserror+ /utf8output `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    ('/r:' + (Join-Path $runtime 'LibreHardwareMonitorLib.dll')) ('/out:' + $executable) `
    $sources (Join-Path $PSScriptRoot 'settings-checks.cs')
if ($LASTEXITCODE -ne 0) { throw 'Settings checks compilation failed.' }
Get-ChildItem -LiteralPath $runtime -Filter '*.dll' -File | Copy-Item -Destination $output -Force
& $executable (Join-Path $PSScriptRoot 'settings-checks.json')
if ($LASTEXITCODE -ne 0) { throw 'Settings checks failed. See settings-checks.json.' }
