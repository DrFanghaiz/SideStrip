# v0.4 hardware collector verification

Date: 2026-10-14, ordinary desktop session, `Elevated=false`.

`HardwareSensors.cs` SHA-256:
`DB637898B822F711D6FA7F3DD4084DFDB9D2F9466918B3B20AC07C31265163AA`

## Result

- C# 5 compilation with `/warnaserror+`: passed.
- `checks.ps1` followed by a normal desktop run of `checks.exe`: **12 passed, 0 failed, 0 skipped**.
- Final machine catalogue: **110 sensors; 89 finite, 21 unavailable**. The JSON preserves every raw sensor identifier, name, hardware name, type, unit, and current nullable value.
- A warm explicit discovery took **433.9873 ms**, including restoring the selected groups. One all-group update took **11.5193 ms**. These are probe timings, not SideStrip CPU or memory benchmarks.
- The separate fresh inventory run opened all hardware groups in **1.7846 s**. It read all groups in **12.2991 / 8.7992 ms**. See `inventory-desktop.json`.

| Group | Sensors | Finite readings |
|---|---:|---:|
| CPU | 39 | 18 |
| GPU | 40 | 40 |
| Memory | 6 | 6 |
| Network | 25 | 25 |
| Storage, Motherboard, Cooler, PSU, Battery, PowerMonitor | 0 | 0 |

The motherboard name was detected, but no motherboard sensors were listed. Zero catalogue entries mean that this session did not expose sensors; they do not prove that a physical device such as storage is absent. CPU temperature and several CPU power/clock readings remain unavailable. The monitor must distinguish disabled groups, absent sensor IDs, and present sensors whose value is null.

## Implemented contract

- Preserve the old constructor and CPU/GPU summary fields. `Sensors` supplies generic readings; `EnabledGroups` identifies what was sampled.
- `Configure(groups)` changes LHM group switches on the same `Computer`; it does not reopen it on each sample or group change. The first nonempty configuration opens the computer once.
- GPU discovery enables CPU enumeration because LHM needs it for Intel GPUs. Unselected CPU is not updated or returned.
- `Discover()` temporarily enables all ten groups, reads recursively, then restores the selected groups. Treat its values as a discovery snapshot, not live values for disabled metrics.
- Read parent and child hardware recursively. Preserve LHM sensor IDs, including distinct sensors with identical display names.
- Set every discovered sensor's `ValuesTimeWindow` to zero, including sensors appearing during `Update()`. The checks confirmed **zero history duration and zero retained history samples**.
- Construct, configure, discover, read and dispose on the existing sampling worker. No worker, timer, service, driver installation, fan-control calls or privilege request was added by the wrapper.
- Hidden-bar pause remains the caller's responsibility: do not call `Read()` while hidden. Sampling exceptions propagate to the caller.

## Coverage and units

Local reflection confirmed 14 hardware types, 21 sensor types and ten group switches in the pinned LHM 0.9.6 assembly. Generic units follow [the official `SensorType` definition](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/ISensor.cs):

| Types | Units |
|---|---|
| Voltage, Current, Power | V, A, W |
| Clock, Frequency | MHz, Hz |
| Temperature, Fan, Flow | °C, RPM, L/h |
| Load, Control, Level, Humidity | % |
| Data, SmallData | GiB, MiB (binary values) |
| Throughput | B/s |
| TimeSpan, Timing | s, ns |
| Energy, Noise, Conductivity | mWh, dBA, µS/cm |
| Factor | dimensionless |

The one intentional semantic specialization is AMD `Fullscreen FPS`: unit `FPS`, status explicitly names AMD's driver full-screen counter. Its raw zero is preserved, with a warning that zero may mean no statistics are available; it must not be presented as proof that an arbitrary game or window is rendering at zero frames per second. The upstream initialization sentinel `-1` is unavailable. This behavior follows [the pinned AMD GPU implementation](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/Gpu/AmdGpu.cs).

Cross-brand/window/game FPS and frame-time measurements would require an additional collector such as PresentMon or RTSS; none was added. Ping/latency needs an explicit target and active network measurement. This collector does not supply application/process rankings.

## Verification commands and limits

Build and sandbox check:

```powershell
& '.\verification\v0.4\sensors\checks.ps1'
```

Desktop check (the calling shell is outside the application sandbox, without `RunAs`):

```powershell
& '.\verification\v0.4\sensors\checks.exe' '.\.vendor\LibreHardwareMonitor-0.9.6\runtime' '.\verification\v0.4\sensors'
```

Checks cover disabled groups, legacy/generic GPU agreement, stable IDs, group switching, discovery restoration on the same `Computer`, finite/null status, AMD FPS scope, all unit mappings, no retained history, removal of stale readings and a missing explicit GPU ID. Sensor fidelity beyond what the hardware driver returns, other hardware/brands, physical hotplug, sleep/resume and administrator-mode CPU-temperature behavior were not exercised by this probe.

Sources for dynamic group configuration and history semantics: [Computer.cs](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/Computer.cs), [Sensor.cs](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/Sensor.cs). Dependencies and their licenses are unchanged.
