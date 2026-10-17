$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
function Read-Result([string]$name){Get-Content -LiteralPath (Join-Path $PSScriptRoot $name) -Raw | ConvertFrom-Json}
$manifest=Read-Result 'build-manifest.json'
$reports=@('settings-checks.json','core-checks.json','layout-checks.json','compact-checks.json','manifest-check.json') | ForEach-Object {Read-Result $_}
$directPassed=($reports|Measure-Object -Property Passed -Sum).Sum
$directFailed=($reports|Measure-Object -Property Failed -Sum).Sum
$launch=Read-Result 'launch.json';$token=Read-Result 'token.json'
$barSnapshot=Read-Result 'bar-live.json';$settingsSnapshot=Read-Result 'settings-live.json';$beforeStart=Read-Result 'before-start.json'
$bar=$barSnapshot.Windows|Where-Object Title -eq 'SideStrip — 副屏性能监控'
$settingsWindow=$settingsSnapshot.Windows|Where-Object Title -eq 'SideStrip 设置'
$saved=Read-Result 'settings-after.json'
$performance=Read-Result 'performance-settings-open.json'
$sourcesMatch=@($manifest.SourceSHA256|Where-Object {(Get-FileHash -LiteralPath (Join-Path $root $_.Path)).Hash -ne $_.Hash}).Count -eq 0
$checks=@(
    [pscustomobject]@{Name='最终源码和二进制匹配';Passed=$sourcesMatch -and (Get-FileHash -LiteralPath (Join-Path $root 'bin\SideStrip.exe')).Hash -eq $manifest.BinarySHA256 -and $launch.BinarySHA256 -eq $manifest.BinarySHA256}
    [pscustomobject]@{Name='39项定向检查';Passed=$directPassed -eq 39 -and $directFailed -eq 0}
    [pscustomobject]@{Name='普通启动自动获得管理员令牌';Passed=-not $launch.LauncherElevated -and -not $launch.ExplicitRunAsVerb -and $token.IsElevated -and $token.Responding -and $token.ProcessId -eq $launch.ProcessId}
    [pscustomobject]@{Name='用户配置逐字节保持';Passed=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'settings-before.json')).Hash -eq (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'settings-after.json')).Hash}
    [pscustomobject]@{Name='真实设置窗口为760乘720DIP';Passed=$settingsWindow.ProcessId -eq $launch.ProcessId -and ($settingsWindow.Bounds.Right-$settingsWindow.Bounds.Left) -eq 1140 -and ($settingsWindow.Bounds.Bottom-$settingsWindow.Bounds.Top) -eq 1080}
    [pscustomobject]@{Name='8项横条停靠96px且持续可见';Passed=$saved.MetricIds.Count -eq 8 -and $bar.ProcessId -eq $launch.ProcessId -and $bar.Frame.Bottom -eq 96 -and ($barSnapshot.Monitors|Where-Object DeviceName -eq $saved.MonitorId).Work.Top -eq 96 -and $bar.UncoveredPoints.Count -eq 5 -and @($bar.UncoveredPoints|Where-Object {-not $_}).Count -eq 0}
    [pscustomobject]@{Name='旧实例退出释放工作区';Passed=($beforeStart.Monitors|Where-Object DeviceName -eq $saved.MonitorId).Work.Top -eq 0}
    [pscustomobject]@{Name='设置打开状态资源抽样完整';Passed=$performance.ProcessId -eq $launch.ProcessId -and $performance.Samples -eq 30 -and $performance.DurationSeconds -ge 30 -and $performance.AverageWorkingSetMiB -gt 0}
)
$result=[ordered]@{Timestamp=[DateTimeOffset]::Now.ToString('o');DirectPassed=$directPassed;EvidencePassed=@($checks|Where-Object Passed).Count;Failed=$directFailed+@($checks|Where-Object {-not $_.Passed}).Count;Skipped=0;Checks=$checks;Scope='核对本轮保存证据；不会重新操作桌面或请求UAC。'}
$result|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $PSScriptRoot 'results.json') -Encoding utf8
$result|ConvertTo-Json -Depth 5
if($result.Failed){throw 'v0.6 evidence verification failed.'}
