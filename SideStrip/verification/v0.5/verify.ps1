$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
function Read-Result([string]$name) { Get-Content -LiteralPath (Join-Path $PSScriptRoot $name) -Raw | ConvertFrom-Json }
$manifest = Read-Result 'build-manifest.json'
$after = Read-Result 'final-bar.json'
$restored = Read-Result 'restored.json'
$initial = Read-Result 'original-settings.json'
$custom = Read-Result 'custom-settings.json'
$layout = Read-Result 'layout-checks.json'
$performance = Read-Result 'performance-clean.json'
$reports = @('core-checks.json','diagnostics-checks.json','settings-checks.json','layout-checks.json','compact-checks.json','legacy-core-checks.json') | ForEach-Object { Read-Result $_ }
$directPassed = ($reports | Measure-Object -Property Passed -Sum).Sum
$directFailed = ($reports | Measure-Object -Property Failed -Sum).Sum
$bar = $after.Windows | Where-Object Title -eq 'SideStrip — 副屏性能监控'
$sourcesMatch = @($manifest.SourceSHA256 | Where-Object { (Get-FileHash -LiteralPath (Join-Path $root $_.Path)).Hash -ne $_.Hash }).Count -eq 0
$checks = @(
    [pscustomobject]@{Name='最终二进制和源码匹配';Passed=$sourcesMatch -and (Get-FileHash -LiteralPath (Join-Path $root 'bin\SideStrip.exe')).Hash -eq $manifest.BinarySHA256}
    [pscustomobject]@{Name='57项定向与兼容回归检查';Passed=$directPassed -eq 57 -and $directFailed -eq 0}
    [pscustomobject]@{Name='常用7项仍为一行且预览与布局一致';Passed=$layout.evidence[0].rows -eq 1 -and $layout.evidence[0].height -eq 54 -and $layout.evidence[1].rows -eq 2 -and $layout.failed -eq 0}
    [pscustomobject]@{Name='保留用户8项并停靠96px且可见';Passed=$initial.MetricIds.Count -eq 8 -and $bar.Frame.Top -eq 0 -and $bar.Frame.Bottom -eq 96 -and ($after.Monitors | Where-Object DeviceName -eq $initial.MonitorId).Work.Top -eq 96 -and $bar.UncoveredPoints.Count -eq 5 -and @($bar.UncoveredPoints | Where-Object { -not $_ }).Count -eq 0}
    [pscustomobject]@{Name='简称和精度已实机保存';Passed=$custom.MetricStyles.'network.upload'.Label -eq '上行' -and $custom.MetricStyles.'network.upload'.Decimals -eq 2 -and (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'custom-bar.png'))}
    [pscustomobject]@{Name='正常退出归还空间且原始配置逐字节恢复';Passed=$restored.Windows.Count -eq 0 -and ($restored.Monitors | Where-Object DeviceName -eq $initial.MonitorId).Work.Top -eq 0 -and (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'original-settings.json')).Hash -eq (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'final-settings.json')).Hash}
    [pscustomobject]@{Name='最终构建30秒资源抽样完整';Passed=$performance.ProcessId -eq $manifest.ResourceProcessId -and $performance.Samples -eq 30 -and $performance.DurationSeconds -ge 30 -and $performance.AverageWorkingSetMiB -gt 0}
)
$result = [ordered]@{Timestamp=[DateTimeOffset]::Now.ToString('o');DirectPassed=$directPassed;EvidencePassed=@($checks | Where-Object Passed).Count;Failed=$directFailed+@($checks | Where-Object { -not $_.Passed }).Count;Skipped=0;Checks=$checks;Scope='已保存本机证据的核对；不会重新执行桌面、UAC或硬件测试。'}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'results.json') -Encoding utf8
$result | ConvertTo-Json -Depth 6
if ($result.Failed -gt 0) { throw 'SideStrip v0.5 evidence checks failed.' }
