$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
function Read-Evidence([string]$name) { Get-Content -LiteralPath (Join-Path $PSScriptRoot $name) -Raw | ConvertFrom-Json }
$manifest = Read-Evidence 'build-manifest.json'
$baseline = Read-Evidence 'before-launch.json'
$compact = Read-Evidence 'final-compact.json'
$all = Read-Evidence 'final-all-bar.json'
$settings = Read-Evidence 'final-settings-all.json'
$restored = Read-Evidence 'final-restored.json'
$visibility = @(Read-Evidence 'visibility.json')
$normalPerformance = Read-Evidence 'bar-performance.json'
$allPerformance = Read-Evidence 'all-performance.json'
$selection = Read-Evidence 'settings-all.json'
$beforeOrder = Read-Evidence 'settings-multirow.json'
$afterOrder = Read-Evidence 'settings-reordered.json'
$monitorId = $selection.MonitorId
$normalBar = $compact.Windows | Where-Object Title -eq 'SideStrip — 副屏性能监控'
$allBar = $all.Windows | Where-Object Title -eq 'SideStrip — 副屏性能监控'
$settingsWindow = $settings.Windows | Where-Object Title -eq 'SideStrip 设置'
$monitor = $settings.Monitors | Where-Object DeviceName -eq $monitorId
$sourceMatches = @($manifest.SourceSHA256 | Where-Object {
    (Get-FileHash -LiteralPath (Join-Path $projectRoot $_.Path)).Hash -ne $_.Hash
}).Count -eq 0
$suites = @('core-checks.json','layout-checks.json','settings-checks.json','sensors\checks-results.json','sensors\disk-results-desktop.json') | ForEach-Object { Read-Evidence $_ }
$suitePass = ($suites | Measure-Object -Property Passed -Sum).Sum
$suiteFail = ($suites | Measure-Object -Property Failed -Sum).Sum
$parseErrorsFound = @(
    foreach ($script in @('build.ps1','verification\measure.ps1','verification\v0.4\core-checks.ps1','verification\v0.4\layout-checks.ps1','verification\v0.4\settings-checks.ps1','verification\v0.4\verify.ps1')) {
        $tokens = $null; $parseErrors = $null
        [void][Management.Automation.Language.Parser]::ParseFile((Join-Path $projectRoot $script),[ref]$tokens,[ref]$parseErrors)
        $parseErrors
    }
)
$basePrimary = ($baseline.Monitors | Where-Object Primary).Work | ConvertTo-Json -Compress
$normalPrimary = ($compact.Monitors | Where-Object Primary).Work | ConvertTo-Json -Compress
$allPrimary = ($all.Monitors | Where-Object Primary).Work | ConvertTo-Json -Compress
$fullyRestored = @($baseline.Monitors | Where-Object {
    $before = $_
    $after = $restored.Monitors | Where-Object DeviceName -eq $before.DeviceName
    ($before.Work | ConvertTo-Json -Compress) -ne ($after.Work | ConvertTo-Json -Compress)
}).Count -eq 0
$stableVisible = @($visibility | Where-Object {
    $bar = $_.Windows | Where-Object Title -eq 'SideStrip — 副屏性能监控'
    $bar.ProcessId -eq $manifest.NormalMetricsProcessId -and $bar.Frame.Bottom -eq 96 -and
        $bar.UncoveredPoints.Count -eq 5 -and @($bar.UncoveredPoints | Where-Object { -not $_ }).Count -eq 0
}).Count
$checks = @(
    [pscustomobject]@{Name='EXE及生产源文件对应最终构建';Passed=$sourceMatches -and (Get-FileHash -LiteralPath (Join-Path $projectRoot 'bin\SideStrip.exe')).Hash -eq $manifest.BinarySHA256}
    [pscustomobject]@{Name='52项定向检查通过';Passed=$suitePass -eq 52 -and $suiteFail -eq 0}
    [pscustomobject]@{Name='相关PowerShell脚本语法';Passed=$parseErrorsFound.Count -eq 0}
    [pscustomobject]@{Name='原7项选择两行且主屏工作区不变';Passed=$normalBar.ProcessId -eq $manifest.NormalMetricsProcessId -and $normalBar.Frame.Top -eq 0 -and $normalBar.Frame.Bottom -eq 96 -and ($compact.Monitors | Where-Object DeviceName -eq $monitorId).Work.Top -eq 96 -and $basePrimary -eq $normalPrimary}
    [pscustomobject]@{Name='164项全部保存并展开32行';Passed=$selection.MetricIds.Count -eq 164 -and @($selection.MetricIds | Select-Object -Unique).Count -eq 164 -and $allBar.ProcessId -eq $manifest.AllMetricsProcessId -and $allBar.Frame.Bottom -eq 1356 -and ($all.Monitors | Where-Object DeviceName -eq $monitorId).Work.Top -eq 1356 -and $basePrimary -eq $allPrimary}
    [pscustomobject]@{Name='连续30秒布局稳定且5点可见';Passed=$visibility.Count -eq 30 -and $stableVisible -eq 30}
    [pscustomobject]@{Name='删除及排序后保存有序ID';Passed=$beforeOrder.MetricIds.Count -eq 35 -and $afterOrder.MetricIds.Count -eq 34 -and $beforeOrder.MetricIds[-1] -eq 'pdh:disk:_Total:active' -and $afterOrder.MetricIds[-2] -eq 'pdh:disk:_Total:write_latency' -and $afterOrder.MetricIds[-1] -eq 'pdh:disk:_Total:read_latency' -and $afterOrder.MetricIds -notcontains 'pdh:disk:_Total:active'}
    [pscustomobject]@{Name='全量布局的设置窗口完整位于屏内';Passed=$settingsWindow.ProcessId -eq $manifest.AllMetricsProcessId -and $settingsWindow.Frame.Left -ge $monitor.Bounds.Left -and $settingsWindow.Frame.Right -le $monitor.Bounds.Right -and $settingsWindow.Frame.Top -ge $monitor.Bounds.Top -and $settingsWindow.Frame.Bottom -le $monitor.Bounds.Bottom}
    [pscustomobject]@{Name='正常退出恢复全部工作区';Passed=$fullyRestored -and @($restored.Windows).Count -eq 0}
    [pscustomobject]@{Name='两组实测完整并对应最终构建进程';Passed=$normalPerformance.ProcessId -eq $manifest.NormalMetricsProcessId -and $normalPerformance.Samples -eq 60 -and $normalPerformance.DurationSeconds -ge 60 -and $normalPerformance.AverageWorkingSetMiB -gt 0 -and $allPerformance.ProcessId -eq $manifest.AllMetricsProcessId -and $allPerformance.Samples -eq 30 -and $allPerformance.DurationSeconds -ge 30 -and $allPerformance.AverageWorkingSetMiB -gt 0}
)
$result = [ordered]@{
    Timestamp=[DateTimeOffset]::Now.ToString('o')
    BinarySHA256=$manifest.BinarySHA256
    DirectChecksPassed=$suitePass
    EvidenceChecksPassed=@($checks | Where-Object Passed).Count
    Failed=@($checks | Where-Object { -not $_.Passed }).Count + $suiteFail
    Skipped=1
    SkippedChecks=@('本轮未重新操作浏览器最大化；已检查工作区和横条可见性，浏览器最大化沿用此前用户确认。')
    Checks=$checks
    Scope='重放本机保存的证据；不是在其他机器重新运行桌面验收。'
}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'results.json') -Encoding utf8
$result | ConvertTo-Json -Depth 6
if ($result.Failed -gt 0) { throw 'v0.4 acceptance evidence failed.' }
