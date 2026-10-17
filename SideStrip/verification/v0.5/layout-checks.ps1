param([switch]$Run)
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$runtime = Join-Path $projectRoot '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$checkDirectory = Join-Path $PSScriptRoot 'layout-checks-runtime'
$executable = Join-Path $checkDirectory 'layout-checks.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Path $checkDirectory -Force | Out-Null
$sources = @('Native.cs', 'SideStrip.cs', 'AppSettings.cs', 'Appearance.cs', 'SettingsForm.cs', 'HardwareSensors.cs', 'Metrics.cs', 'StripLayout.cs', 'DiskMetrics.cs') |
    ForEach-Object { Join-Path $projectRoot $_ }
& $compiler /nologo /target:exe /main:LayoutChecks /platform:x64 /optimize+ /warnaserror+ /utf8output `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    ('/r:' + (Join-Path $runtime 'LibreHardwareMonitorLib.dll')) ('/out:' + $executable) `
    @sources (Join-Path $PSScriptRoot 'layout-checks.cs')
if ($LASTEXITCODE -ne 0) { throw 'Layout checks compilation failed.' }
Get-ChildItem -LiteralPath $runtime -Filter '*.dll' -File | Copy-Item -Destination $checkDirectory -Force
if ($Run) {
    & $executable (Join-Path $PSScriptRoot 'layout-checks.json')
    if ($LASTEXITCODE -ne 0) { throw 'Layout checks failed. See layout-checks.json.' }
}
