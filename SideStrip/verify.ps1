param([switch]$Perf)

$ErrorActionPreference = 'Stop'
$suites = [ordered]@{
    'v0.4.1' = 'compact-checks'
    'v0.6' = 'settings-checks'
    'v0.7' = 'settings-apply-checks'
    'v0.8' = 'strip-upgrade-checks'
    'v0.9' = 'v24-ui-checks'
}
$passed = $failed = $skipped = $suiteErrors = 0
$verification = Join-Path $PSScriptRoot 'verification'
foreach ($version in $suites.Keys) {
    $name = $suites[$version]
    $script = Join-Path $verification "$version/$name.ps1"
    $report = $null
    try {
        & $script -Run | ForEach-Object { $report = $_ | ConvertFrom-Json }
        if ($null -eq $report) { throw 'The suite returned no check report.' }
    } catch {
        $suiteErrors++
        Write-Host "$version ${name}: $($_.Exception.Message)"
    }
    if ($null -ne $report) {
        $passed += $report.passed
        $failed += $report.failed
        $skipped += $report.skipped
        $total = $report.passed + $report.failed + $report.skipped
        Write-Host "$version ${name}: $($report.passed)/$total passed, $($report.failed) failed, $($report.skipped) skipped"
    }
}

if ($Perf) {
    $runtime = Join-Path $PSScriptRoot '.vendor/LibreHardwareMonitor-0.9.6/runtime'
    $perfDirectory = Join-Path $verification 'perf'
    try {
        $timings = & (Join-Path $perfDirectory 'perf-timing.ps1') -Root $PSScriptRoot -Runtime $runtime -Out (Join-Path $perfDirectory 'perf-build')
        Write-Host "Settings performance probe: $timings"
    } catch {
        $suiteErrors++
        Write-Host "Settings performance probe failed: $($_.Exception.Message)"
    }
    try {
        $timings = & (Join-Path $perfDirectory 'sampling-bench.ps1') -Root $PSScriptRoot -Runtime $runtime -Out (Join-Path $perfDirectory 'perf-build')
        Write-Host "Sampling performance probe: $timings"
    } catch {
        $suiteErrors++
        Write-Host "Sampling performance probe failed: $($_.Exception.Message)"
    }
}

$total = $passed + $failed + $skipped
Write-Host "Total: $passed/$total passed, $failed failed, $skipped skipped, $suiteErrors suite/probe errors"
if ($failed -or $suiteErrors) { exit 1 }
exit 0
