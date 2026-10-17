param(
    [Parameter(Mandatory)][int]$TargetProcessId,
    [int]$Seconds = 60,
    [string]$OutputName = 'performance'
)
$ErrorActionPreference = 'Stop'
$logicalProcessors = [Environment]::ProcessorCount
$process = Get-Process -Id $TargetProcessId
$watch = [Diagnostics.Stopwatch]::StartNew()
$startCpu = $process.TotalProcessorTime.TotalSeconds
$previousCpu = $startCpu
$previousElapsed = 0.0
$rows = [Collections.Generic.List[object]]::new()
for ($sample = 1; $sample -le $Seconds; $sample++) {
    Start-Sleep -Seconds 1
    $process.Refresh()
    if ($process.HasExited) { throw 'SideStrip exited during measurement.' }
    $elapsed = $watch.Elapsed.TotalSeconds
    $cpuSeconds = $process.TotalProcessorTime.TotalSeconds
    $rows.Add([pscustomobject]@{
        ElapsedSeconds = $elapsed
        CpuPercentMachine = 100 * ($cpuSeconds - $previousCpu) / ($elapsed - $previousElapsed) / $logicalProcessors
        WorkingSetMiB = $process.WorkingSet64 / 1MB
        PrivateBytesMiB = $process.PrivateMemorySize64 / 1MB
        Handles = $process.HandleCount
        Threads = $process.Threads.Count
    })
    $previousCpu = $cpuSeconds
    $previousElapsed = $elapsed
}
$summary = [ordered]@{
    Timestamp = [DateTimeOffset]::Now.ToString('o')
    ProcessId = $TargetProcessId
    DurationSeconds = $previousElapsed
    Samples = $rows.Count
    LogicalProcessors = $logicalProcessors
    AverageCpuPercentMachine = 100 * ($previousCpu - $startCpu) / $previousElapsed / $logicalProcessors
    PeakSampleCpuPercentMachine = ($rows.CpuPercentMachine | Measure-Object -Maximum).Maximum
    AverageWorkingSetMiB = ($rows.WorkingSetMiB | Measure-Object -Average).Average
    PeakWorkingSetMiB = ($rows.WorkingSetMiB | Measure-Object -Maximum).Maximum
    AveragePrivateBytesMiB = ($rows.PrivateBytesMiB | Measure-Object -Average).Average
    PeakPrivateBytesMiB = ($rows.PrivateBytesMiB | Measure-Object -Maximum).Maximum
    InitialHandles = $rows[0].Handles
    FinalHandles = $rows[-1].Handles
    FinalThreads = $rows[-1].Threads
}
$rows | Export-Csv -LiteralPath (Join-Path $PSScriptRoot ($OutputName + '.csv')) -NoTypeInformation -Encoding utf8
$summary | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $PSScriptRoot ($OutputName + '.json')) -Encoding utf8
$summary | ConvertTo-Json
