$ErrorActionPreference = 'Stop'
$projectDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$executablePath = Join-Path ([IO.Path]::GetTempPath()) ('SideStrip-layout-checks-' + [Guid]::NewGuid().ToString('N') + '.exe')
try {
    & $compilerPath /nologo /target:exe /platform:x64 /optimize+ /warnaserror+ /utf8output `
        /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll `
        ('/out:' + $executablePath) (Join-Path $projectDirectory 'StripLayout.cs') (Join-Path $PSScriptRoot 'layout-checks.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Layout checks compilation failed.' }
    & $executablePath | Tee-Object -FilePath (Join-Path $PSScriptRoot 'layout-checks.json')
    if ($LASTEXITCODE -ne 0) { throw 'Layout checks failed; see the JSON results above.' }
}
finally {
    if (Test-Path -LiteralPath $executablePath) { Remove-Item -LiteralPath $executablePath }
}
