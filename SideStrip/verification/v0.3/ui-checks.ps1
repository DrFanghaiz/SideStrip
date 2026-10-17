param(
    [switch]$Run,
    [string]$OutputPath = (Join-Path $PSScriptRoot 'ui-checks-results.json')
)
$ErrorActionPreference = 'Stop'
$projectDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sensorRuntime = Join-Path $projectDirectory '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$executablePath = Join-Path $PSScriptRoot 'ui-checks.exe'
$sourceFiles = @('Native.cs', 'SideStrip.cs', 'AppSettings.cs', 'Appearance.cs', 'SettingsForm.cs', 'HardwareSensors.cs') |
    ForEach-Object { Join-Path $projectDirectory $_ }
& $compilerPath /nologo /target:exe /main:UiChecks /platform:x64 /optimize+ /warnaserror+ /utf8output `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    ('/r:' + (Join-Path $sensorRuntime 'LibreHardwareMonitorLib.dll')) `
    ('/out:' + $executablePath) @sourceFiles (Join-Path $PSScriptRoot 'ui-checks.cs')
if ($LASTEXITCODE -ne 0) { throw 'UI checks compilation failed.' }
Get-Item -LiteralPath $executablePath | Select-Object FullName, Length
if ($Run) {
    & $executablePath ([IO.Path]::GetFullPath($OutputPath))
    if ($LASTEXITCODE -ne 0) { throw ('UI checks failed. Read ' + $OutputPath) }
    Get-Content -LiteralPath $OutputPath -Raw
}
