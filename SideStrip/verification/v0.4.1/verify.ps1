$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
function Read-Result([string]$name) { Get-Content -LiteralPath (Join-Path $PSScriptRoot $name) -Raw | ConvertFrom-Json }
$manifest = Read-Result 'build-manifest.json'
$before = Read-Result 'before-update.json'
$after = Read-Result 'final-bar.json'
$eight = Read-Result 'eight-metrics.json'
$initial = Read-Result 'settings.json'
$final = Read-Result 'final-settings.json'
$eightSettings = Read-Result 'eight-settings.json'
$compactChecks = Read-Result 'compact-checks.json'
$coreChecks = Read-Result 'core-checks.json'
$performance = Read-Result 'performance-clean.json'
$bar = $after.Windows | Where-Object Title -eq 'SideStrip — 副屏性能监控'
$oldBar = $before.Windows | Where-Object Title -eq 'SideStrip — 副屏性能监控'
$eightBar = $eight.Windows | Where-Object Title -eq 'SideStrip — 副屏性能监控'
$sourceMatch = @($manifest.SourceSHA256 | Where-Object { (Get-FileHash -LiteralPath (Join-Path $root $_.Path)).Hash -ne $_.Hash }).Count -eq 0
$checks = @(
    [pscustomobject]@{Name='最终二进制和源码匹配';Passed=$sourceMatch -and (Get-FileHash -LiteralPath (Join-Path $root 'bin\SideStrip.exe')).Hash -eq $manifest.BinarySHA256}
    [pscustomobject]@{Name='20项定向检查';Passed=$coreChecks.passed -eq 12 -and $compactChecks.passed -eq 8 -and $coreChecks.failed -eq 0 -and $compactChecks.failed -eq 0}
    [pscustomobject]@{Name='真实七项由96px降为54px且全部可见';Passed=$oldBar.Frame.Bottom -eq 96 -and $bar.Frame.Bottom -eq 54 -and $bar.Frame.Top -eq 0 -and ($after.Monitors | Where-Object DeviceName -eq $final.MonitorId).Work.Top -eq 54 -and $bar.UncoveredPoints.Count -eq 5 -and @($bar.UncoveredPoints | Where-Object { -not $_ }).Count -eq 0}
    [pscustomobject]@{Name='第八项换行并预留96px工作区';Passed=$eightSettings.MetricIds.Count -eq 8 -and $eightSettings.MetricIds[-1] -eq 'memory.available' -and $eightBar.Frame.Bottom -eq 96 -and ($eight.Monitors | Where-Object DeviceName -eq $final.MonitorId).Work.Top -eq 96}
    [pscustomobject]@{Name='原七项选择和其他偏好完整恢复';Passed=$final.MetricIds.Count -eq 7 -and ($initial | ConvertTo-Json -Compress) -eq ($final | ConvertTo-Json -Compress)}
    [pscustomobject]@{Name='重新启动后的资源抽样完整';Passed=$performance.ProcessId -eq $manifest.ResourceProcessId -and $performance.Samples -eq 30 -and $performance.DurationSeconds -ge 30 -and $performance.AverageWorkingSetMiB -gt 0}
)
$result = [ordered]@{
    Timestamp=[DateTimeOffset]::Now.ToString('o'); DirectPassed=$coreChecks.passed+$compactChecks.passed;
    EvidencePassed=@($checks | Where-Object Passed).Count;
    Failed=@($checks | Where-Object { -not $_.Passed }).Count; Skipped=0;
    Checks=$checks; Scope='本机已保存证据的重放，不会重新操作桌面。外部设计扫描器启动失败另见报告。'
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'results.json') -Encoding utf8
$result | ConvertTo-Json -Depth 5
if ($result.Failed -gt 0) { throw 'Compact layout evidence checks failed.' }
