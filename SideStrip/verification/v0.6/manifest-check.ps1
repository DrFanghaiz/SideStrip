param([string]$Executable=(Join-Path $PSScriptRoot '..\..\bin\SideStrip.exe'))
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
public static class SideStripManifestReader {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
    [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr FindResource(IntPtr module,IntPtr name,IntPtr type);
    [DllImport("kernel32.dll",SetLastError=true)] static extern uint SizeofResource(IntPtr module,IntPtr resource);
    [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr LoadResource(IntPtr module,IntPtr resource);
    [DllImport("kernel32.dll")] static extern IntPtr LockResource(IntPtr resource);
    [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
    public static string Read(string path) {
        var module=LoadLibraryEx(path,IntPtr.Zero,0x22);
        if(module==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
        try {
            var resource=FindResource(module,new IntPtr(1),new IntPtr(24));
            if(resource==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
            var bytes=new byte[SizeofResource(module,resource)];
            Marshal.Copy(LockResource(LoadResource(module,resource)),bytes,0,bytes.Length);
            return Encoding.UTF8.GetString(bytes).TrimEnd('\0');
        } finally {FreeLibrary(module);}
    }
}
'@
$xmlText=[SideStripManifestReader]::Read([IO.Path]::GetFullPath($Executable))
$manifest=[xml]$xmlText
$privileges=$manifest.SelectSingleNode("//*[local-name()='requestedExecutionLevel']")
$checks=@(
    [pscustomobject]@{Name='Executable embeds requireAdministrator';Passed=$privileges.level -eq 'requireAdministrator'}
    [pscustomobject]@{Name='No UIAccess bypass requested';Passed=$privileges.uiAccess -eq 'false'}
)
$result=[ordered]@{Executable=[IO.Path]::GetFullPath($Executable);SHA256=(Get-FileHash -LiteralPath $Executable).Hash;Passed=@($checks|Where-Object Passed).Count;Failed=@($checks|Where-Object {-not $_.Passed}).Count;Skipped=0;Checks=$checks;Scope='Reads PE manifest resource without executing the binary.'}
$xmlText | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'embedded.manifest.xml') -Encoding utf8
$result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest-check.json') -Encoding utf8
$result | ConvertTo-Json -Depth 4
if($result.Failed){throw 'Embedded manifest validation failed.'}
