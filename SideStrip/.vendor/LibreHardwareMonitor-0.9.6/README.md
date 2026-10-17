# LibreHardwareMonitor 0.9.6 for SideStrip

This directory contains the unmodified .NET Framework 4.7.2 library from the
[official v0.9.6 release](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/tag/v0.9.6).
SideStrip consumes it from C# 5 on .NET Framework 4.8, x64.

The release archive SHA-256 matches the digest published by the GitHub release API:
`086d9f1b5a99e643edc2cfaaac16051685b551e4c5ac0b32a57c58c0e529c001`.
`provenance.json` records the archive URL, assembly identities, file sizes and hashes.

## Deployment

Compile against `runtime/LibreHardwareMonitorLib.dll`. Copy all nine `runtime/*.dll`
files next to `SideStrip.exe`. Their combined size is **2,934,528 bytes (2.799 MiB)**.
The archive is retained for provenance and is not a runtime dependency.
The library itself does not require the LibreHardwareMonitor desktop application.

Retain this file, `LICENSE`, `THIRD-PARTY-NOTICES.txt`, `PawnIO-modules-COPYING`,
and the `licenses/` directory when distributing these dependencies.

| Component | Package version | License / source |
|---|---:|---|
| LibreHardwareMonitorLib | 0.9.6 | MPL-2.0; root `LICENSE`; [tagged source](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6) |
| DiskInfoToolkit | 1.1.2 | MPL-2.0; root `LICENSE`; [source](https://github.com/Blacktempel/DiskInfoToolkit) |
| RAMSPDToolkit-NDD | 1.4.2 | MPL-2.0; root `LICENSE`; [source](https://github.com/Blacktempel/RAMSPDToolkit) |
| BlackSharp.Core | 1.0.7 | MPL-2.0; root `LICENSE`; [source](https://github.com/Blacktempel/BlackSharp) |
| HidSharp | 2.6.4 | Exact upstream license in `licenses/hidsharp-2.6.4-LICENSE.txt` |
| System.Memory | 4.6.3 | MIT; `licenses/dotnet-maintenance-packages-LICENSE` |
| System.Buffers | 4.6.1 | MIT; `licenses/dotnet-maintenance-packages-LICENSE` |
| System.Numerics.Vectors | 4.6.1 | MIT; `licenses/dotnet-maintenance-packages-LICENSE` |
| System.Runtime.CompilerServices.Unsafe | 6.1.2 | MIT; `licenses/dotnet-maintenance-packages-LICENSE` |

Package `.nuspec` files and HidSharp's license were extracted from the corresponding
official NuGet packages at `https://api.nuget.org/v3-flatcontainer/`. The Microsoft
MIT license was retrieved from the [official package repository](https://github.com/dotnet/maintenance-packages/blob/main/LICENSE).
The upstream third-party notice and embedded PawnIO module license are preserved
without changes. PawnIO modules are developed in the official
[PawnIO.Modules source repository](https://github.com/namazso/PawnIO.Modules).

## Sampling contract

`HardwareSensors.cs` owns one `Computer` instance. Construct, `Read`, and `Dispose`
on the same worker thread, and dispose the old instance before creating another.
The wrapper adds no thread, lock, timer, UI or external process.

- CPU temperature prefers `CPU Package`, `Package`, `Core (Tctl/Tdie)`, `Core (Tdie)`,
  `Core (Tctl)`, then `Core Max`. The status names the selected sensor. For multiple
  readable CPUs, it returns the highest selected temperature and states that rule.
- Empty GPU ID selects the first GPU enumerated by LHM. An explicit missing ID
  returns unavailable; it never silently selects a different GPU.
- GPU load uses the selected GPU's `GPU Core`. If it has no valid reading, the
  highest available `D3D ...` engine load is used and explicitly identified in
  `GpuStatus`. This is a different metric; engine loads and multiple GPUs are not
  added together.
- GPU temperature uses `GPU Core` only; hotspot/memory temperature is not substituted.
- Unavailable, disabled and non-finite readings stay null with a status. A valid
  zero load remains zero. Exceptions from the library propagate to the caller.
- LHM 0.9.6 requires CPU enumeration for Intel GPU discovery, so GPU mode enables
  the CPU group too. When CPU temperature is disabled, CPU updates and the returned
  CPU temperature remain disabled.

## Permissions and host verification

The library's `PawnIo.LoadModuleFromResource` opens an existing PawnIO device; it
does not install or elevate a driver. The wrapper never calls fan-control APIs.
No driver, service configuration, ACL or system permission was changed.

On 2026-10-14, the ordinary desktop session reported `Elevated=false` and PawnIO
2.2.0.0 installed. The AMD Radeon RX 5600 XT exposed GPU Core load and temperature.
The Intel Core i5-12400F exposed CPU temperature sensors with null values; the
module reports this limitation explicitly. Installation detection alone does not
prove that the current process can read CPU temperature, and administrator-mode
behaviour was not tested.

See `verification/v0.2/sensor-inventory.json` and `sensor-module-results.json` in
the project for actual samples. `sensor-verify.ps1` builds with C# 5 and warnings
as errors, then runs five targeted cases. Intel/NVIDIA hardware, multiple physical
GPUs, the D3D fallback and readable CPU-temperature paths were not exercised on
this single-GPU host.
