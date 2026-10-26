param([switch]$Run)
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$runtime = Join-Path $projectRoot '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$checkDirectory = Join-Path $PSScriptRoot 'compact-checks-runtime'
$executable = Join-Path $checkDirectory 'compact-checks.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Path $checkDirectory -Force | Out-Null
$sources = @('Native.cs', 'SideStrip.cs', 'AppSettings.cs', 'Appearance.cs', 'SettingsForm.cs', 'SettingsControls.cs', 'HardwareSensors.cs', 'Metrics.cs', 'StripLayout.cs', 'DiskMetrics.cs') |
    ForEach-Object { Join-Path $projectRoot $_ }
& $compiler /nologo /target:exe /main:CompactChecks /platform:x64 /optimize+ /warnaserror+ /utf8output `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    ('/r:' + (Join-Path $runtime 'LibreHardwareMonitorLib.dll')) ('/out:' + $executable) `
    @sources (Join-Path $PSScriptRoot 'compact-checks.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compact checks compilation failed.' }
Get-ChildItem -LiteralPath $runtime -Filter '*.dll' -File | Copy-Item -Destination $checkDirectory -Force
if ($Run) {
    & $executable (Join-Path $PSScriptRoot 'compact-checks.json') (Join-Path $PSScriptRoot 'compact-worst-values-synthetic.png')
    if ($LASTEXITCODE -ne 0) { throw 'Compact checks failed. See compact-checks.json.' }
}
