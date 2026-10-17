$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$runtime = Join-Path $projectRoot '.vendor\LibreHardwareMonitor-0.9.6\runtime'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$settingsPath = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'SideStrip\settings.json'
$settingsSnapshot = Join-Path $PSScriptRoot 'ui-performance-settings.json'
Copy-Item -LiteralPath $settingsPath -Destination $settingsSnapshot
$inputs = @('Native.cs','SideStrip.cs','AppSettings.cs','Appearance.cs','HardwareSensors.cs')
$sources = @()
foreach ($inputFile in $inputs) {
    $copy = Join-Path $PSScriptRoot ('ui-performance-' + $inputFile)
    Copy-Item -LiteralPath (Join-Path $projectRoot $inputFile) -Destination $copy
    $sources += $copy
}
$sourceA = Join-Path $PSScriptRoot 'ui-performance-SettingsForm-A.cs'
$sourceB = Join-Path $PSScriptRoot 'ui-performance-SettingsForm-B.cs'
Copy-Item -LiteralPath (Join-Path $projectRoot 'SettingsForm.cs') -Destination $sourceA
$original = [IO.File]::ReadAllText($sourceA)
$methodStart = $original.IndexOf('private void ConfigureCombo(')
$methodEnd = $original.IndexOf('private void ConfigureSwitch(', $methodStart)
if ($methodStart -lt 0 -or $methodEnd -lt 0) { throw 'ConfigureCombo source bounds not found.' }
$method = $original.Substring($methodStart, $methodEnd - $methodStart)
$lines = [regex]::Matches($method, '(?m)^.*control\.Region = new Region\(path\);\r?\n')
if ($lines.Count -ne 1) { throw 'Expected exactly one ComboBox Region assignment.' }
$modified = $original.Remove($methodStart + $lines[0].Index, $lines[0].Length)
[IO.File]::WriteAllText($sourceB, $modified, [Text.UTF8Encoding]::new($false))
$provenance = [ordered]@{
    Difference = $lines[0].Value.Trim()
    Sources = @($sources + $sourceA + $sourceB | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 | Select-Object Path,Hash })
    Settings = (Get-Content -LiteralPath $settingsSnapshot -Raw | ConvertFrom-Json)
}
$provenance | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'ui-performance-inputs.json') -Encoding utf8
foreach ($variant in @('A','B')) {
    $formSource = if ($variant -eq 'A') { $sourceA } else { $sourceB }
    $probe = Join-Path $PSScriptRoot ('ui-performance-' + $variant + '.exe')
    $output = Join-Path $PSScriptRoot ('ui-performance-' + $variant + '.json')
    & $compiler /nologo /target:winexe /main:UiPerformanceProbe /platform:x64 /optimize+ /warnaserror+ /langversion:5 `
        /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
        ('/r:' + (Join-Path $runtime 'LibreHardwareMonitorLib.dll')) ('/out:' + $probe) `
        $sources $formSource (Join-Path $PSScriptRoot 'ui-performance-probe.cs')
    if ($LASTEXITCODE -ne 0) { throw ('UI performance probe compilation failed: ' + $variant) }
    $arguments = '"{0}" "{1}" "{2}" "{3}"' -f $variant,$runtime,$output,$settingsSnapshot
    $process = Start-Process -FilePath $probe -ArgumentList $arguments -WindowStyle Normal -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw ('UI performance probe failed: ' + $variant + '; see ' + $output) }
    Get-Content -LiteralPath $output -Raw
}
