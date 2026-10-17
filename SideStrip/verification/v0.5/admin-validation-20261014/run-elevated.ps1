$ErrorActionPreference = 'Stop'
$evidenceDirectory = $PSScriptRoot
$projectDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
try {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]::new($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'The validation process did not receive an administrator token.'
    }
    $runtimeDirectory = Join-Path $projectDirectory '.vendor\LibreHardwareMonitor-0.9.6\runtime'
    & (Join-Path $evidenceDirectory 'checks.exe') $runtimeDirectory (Join-Path $evidenceDirectory 'elevated')
    if ($LASTEXITCODE -ne 0) { throw ('Elevated sensor checks failed with exit code ' + $LASTEXITCODE) }
    [ordered]@{Timestamp=[DateTimeOffset]::Now.ToString('o');Administrator=$true;User=$identity.Name;PreviousProcessId=25788} |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidenceDirectory 'ready.json') -Encoding utf8
    $previousProcess = Get-Process -Id 25788 -ErrorAction SilentlyContinue
    if ($null -ne $previousProcess) {
        try {
            if (-not $previousProcess.WaitForExit(180000)) { throw 'The original SideStrip did not exit within three minutes; no second instance was started.' }
        } finally { $previousProcess.Dispose() }
    }
    $replacement = Start-Process -FilePath (Join-Path $projectDirectory 'bin\SideStrip.exe') -WindowStyle Normal -PassThru
    [ordered]@{Timestamp=[DateTimeOffset]::Now.ToString('o');Administrator=$true;ProcessId=$replacement.Id;Path=$replacement.Path} |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidenceDirectory 'restarted.json') -Encoding utf8
    $replacement.Dispose()
    $identity.Dispose()
} catch {
    $_ | Out-String | Set-Content -LiteralPath (Join-Path $evidenceDirectory 'failure.txt') -Encoding utf8
    exit 1
}
