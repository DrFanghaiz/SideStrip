$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'build-manifest.json') -Raw | ConvertFrom-Json
$baseline = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'baseline.json') -Raw | ConvertFrom-Json
$docked = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'final-bar.json') -Raw | ConvertFrom-Json
$visibility = @(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'visibility.json') -Raw | ConvertFrom-Json)
$restored = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'restored.json') -Raw | ConvertFrom-Json
$performance = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'bar-performance.json') -Raw | ConvertFrom-Json
$settingsPerformance = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'settings-performance.json') -Raw | ConvertFrom-Json
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'measured-settings.json') -Raw | ConvertFrom-Json
$baseMonitor = $baseline.Monitors | Where-Object DeviceName -eq $config.MonitorId
$dockedMonitor = $docked.Monitors | Where-Object DeviceName -eq $config.MonitorId
$bar = $docked.Windows | Where-Object Title -eq 'SideStrip — 副屏性能监控'
$hash = (Get-FileHash -LiteralPath (Join-Path $projectRoot 'bin\SideStrip.exe')).Hash
$sourceMatch = @($manifest.SourceSHA256 | Where-Object {
    (Get-FileHash -LiteralPath (Join-Path $projectRoot (Split-Path -Leaf $_.Path))).Hash -ne $_.Hash
}).Count -eq 0
$primaryBefore = ($baseline.Monitors | Where-Object Primary).Work | ConvertTo-Json -Compress
$primaryDuring = ($docked.Monitors | Where-Object Primary).Work | ConvertTo-Json -Compress
$visibleCount = @($visibility | Where-Object {
    $entry = $_.Windows | Where-Object Title -eq 'SideStrip — 副屏性能监控'
    $entry.ProcessId -eq $bar.ProcessId -and $entry.UncoveredPoints.Count -eq 5 -and
        @($entry.UncoveredPoints | Where-Object { -not $_ }).Count -eq 0
}).Count
$allRestored = @($baseline.Monitors | Where-Object {
    $before = $_
    $after = $restored.Monitors | Where-Object DeviceName -eq $before.DeviceName
    ($after.Work | ConvertTo-Json -Compress) -ne ($before.Work | ConvertTo-Json -Compress)
}).Count -eq 0
$parseErrorsFound = @(
    foreach($script in @((Join-Path $projectRoot 'build.ps1'),(Join-Path $PSScriptRoot 'ui-checks.ps1'),
        (Join-Path $PSScriptRoot '..\measure.ps1'),$PSCommandPath)) {
        $tokens = $null
        $parseErrors = $null
        [void][Management.Automation.Language.Parser]::ParseFile($script,[ref]$tokens,[ref]$parseErrors)
        $parseErrors
    }
)
$checks = @(
    [pscustomobject]@{ Name='最终 EXE 和六个源文件绑定到构建清单'; Passed=$hash -eq $manifest.BinarySHA256 -and $sourceMatch }
    [pscustomobject]@{ Name='四个相关 PowerShell 脚本语法'; Passed=$parseErrorsFound.Count -eq 0 }
    [pscustomobject]@{ Name='副屏预留正确且主屏工作区不变'; Passed=$primaryBefore -eq $primaryDuring -and $dockedMonitor.Work.Top -eq $bar.Frame.Bottom -and $bar.Frame.Top -eq $baseMonitor.Work.Top -and $bar.Frame.Bottom -gt $bar.Frame.Top }
    [pscustomobject]@{ Name='连续30个采样中横条5个命中点全部可见'; Passed=$visibility.Count -eq 30 -and $visibleCount -eq 30 }
    [pscustomobject]@{ Name='配置持久化四指标和一秒刷新'; Passed=$config.IntervalMs -eq 1000 -and $config.ShowCpu -and $config.ShowGpu -and $config.ShowMemory -and $config.ShowNetwork }
    [pscustomobject]@{ Name='正常退出恢复全部显示器工作区'; Passed=$allRestored -and @($restored.Windows | Where-Object Title -in @('SideStrip — 副屏性能监控','SideStrip 设置')).Count -eq 0 }
    [pscustomobject]@{ Name='两组资源采样完整且对应同一最终进程'; Passed=$performance.Samples -eq 60 -and $performance.DurationSeconds -ge 60 -and $settingsPerformance.Samples -eq 30 -and $settingsPerformance.DurationSeconds -ge 30 -and $performance.ProcessId -eq $bar.ProcessId -and $settingsPerformance.ProcessId -eq $bar.ProcessId -and $performance.AverageWorkingSetMiB -gt 0 -and $settingsPerformance.AverageWorkingSetMiB -gt 0 }
)
$result = [ordered]@{
    Timestamp=[DateTimeOffset]::Now.ToString('o')
    BinarySHA256=$hash
    Passed=@($checks | Where-Object Passed).Count
    Failed=@($checks | Where-Object { -not $_.Passed }).Count
    Skipped=1
    SkippedChecks=@('本轮未重新操作浏览器最大化；之前用户已验证，通过工作区与可见性复核布局机制。')
    Checks=$checks
    Scope='重放本机保存证据，不代表其他机器验收；浏览器最大化复测不在本次记录中。'
}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'results.json') -Encoding utf8
$result | ConvertTo-Json -Depth 6
if($result.Failed -gt 0){throw 'Acceptance evidence checks failed.'}
