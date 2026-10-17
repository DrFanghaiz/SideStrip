param([switch]$Render)

$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$runtime = Join-Path $projectRoot '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$checkDirectory = Join-Path $PSScriptRoot 'settings-checks-runtime'
New-Item -ItemType Directory -Path $checkDirectory -Force | Out-Null
$sources = @('Native.cs', 'Appearance.cs', 'AppSettings.cs', 'SettingsForm.cs', 'Metrics.cs', 'HardwareSensors.cs') | ForEach-Object { Join-Path $projectRoot $_ }
$executable = Join-Path $checkDirectory 'settings-checks.exe'
# Some shared Appearance controls are intentionally not exercised by this narrow settings build.
& $compiler /nologo /target:exe /main:SettingsChecks /platform:x64 /optimize+ /warnaserror+ /nowarn:0649 /utf8output `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    ('/r:' + (Join-Path $runtime 'LibreHardwareMonitorLib.dll')) ('/out:' + $executable) `
    $sources (Join-Path $PSScriptRoot 'settings-checks.cs')
if ($LASTEXITCODE -ne 0) { throw 'Settings checks compilation failed.' }
Get-ChildItem -LiteralPath $runtime -Filter '*.dll' -File | Copy-Item -Destination $checkDirectory -Force
$checkArguments = @((Join-Path $PSScriptRoot 'settings-checks.json'))
if ($Render) { $checkArguments += '--render' }
& $executable @checkArguments
if ($LASTEXITCODE -ne 0) { throw 'Settings checks failed. See settings-checks.json.' }
