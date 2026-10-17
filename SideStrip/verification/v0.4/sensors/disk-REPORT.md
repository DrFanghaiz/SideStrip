# Windows PDH disk collector

Date: 2026-10-14. Production file: `DiskMetrics.cs`.
SHA-256: `879AB4156EF92CA6F0F6FC041F0D9AEB99B0FBF9E1D9B4914B87CFC4136945EB`.

## Validation

- C# 5, x64, `/warnaserror+` build: passed.
- Ordinary desktop probe, `Elevated=false`: **7 passed, 0 failed, 0 skipped**.
- `PhysicalDisk` returned physical instance `0 C: D: E:` and `_Total`, each with eight metrics (16 entries).
- Query construction: **337.6316 ms**. Reads: **15.5543 ms** initially, then **0.3096 / 0.2930 ms**. These are isolated probe timings, not whole-application CPU measurements.
- Last sample: 1,166,518.59 B/s write rate, 92.93 write IOPS, 0.09 ms average write latency, 1.34% activity. The read rate was a valid zero.

The sandbox run could not access the PhysicalDisk object (`PDH 0xC0000BC8`). Its capability checks returned 2 passed / 5 failed; the module returned null and the explicit error code for every unavailable metric. The ordinary desktop run resolved the environment limitation without administrator mode, changing `diskperf`, permissions or system settings. Both outputs are retained as `disk-results.json` and `disk-results-desktop.json`.

Commands from the SideStrip directory:

```powershell
# Builds and runs; use an ordinary desktop shell for hardware acceptance.
& '.\verification\v0.4\sensors\disk-checks.ps1'

# The completed acceptance run used the compiled probe directly:
& '.\verification\v0.4\sensors\disk-probe.exe' '.\verification\v0.4\sensors\disk-results-desktop.json'
```

## Integration and semantics

`new DiskMetrics()` opens one PDH query and caches eight wildcard counter handles. `Read()` collects current data. `Dispose()` closes the query and its counters. There is no timer, thread, history cache or dependency. Only create/read this module when disk metrics are selected or an explicit discovery is requested. The app supplies the agreed `MetricInfo` class; the probe's copy is test-only.

| ID suffix | English PhysicalDisk counter | Returned unit |
|---|---|---|
| `read` | Disk Read Bytes/sec | B/s |
| `write` | Disk Write Bytes/sec | B/s |
| `read_iops` | Disk Reads/sec | IOPS |
| `write_iops` | Disk Writes/sec | IOPS |
| `queue` | Current Disk Queue Length | request count |
| `read_latency` | Avg. Disk sec/Read | ms (seconds × 1000) |
| `write_latency` | Avg. Disk sec/Write | ms (seconds × 1000) |
| `active` | % Idle Time | % (100 − idle rate) |

- IDs are `pdh:disk:<URI-escaped instance>:<suffix>`; `Device` retains the original instance label. Instance identities follow Windows performance counters and may change after disk/partition reconfiguration. They are not hardware serial numbers.
- First-read differential values are null with “等待第二次采样”; instantaneous queue depth can be available immediately.
- Native array item layout is correct for the x64 build. Both the function return and each value's `CStatus` are checked; only VALID_DATA or NEW_DATA values are displayed. Missing, non-finite and failed values remain null with a reason/code.
- `_Total` is the Windows aggregate instance. Rates/IOPS are the provider's totals. Its activity is **100 minus the provider's `_Total` idle counter**, not the busiest disk and not a claim of equivalence to Task Manager's overall activity. `% Disk Time` is never used. A computed activity outside 0–100% is unavailable rather than silently clamped.
- Queue depth is an instantaneous count that includes requests already being serviced. Average latency comes from the native interval counter; a zero returned when no operations occurred is not evidence of an actual zero-latency I/O.
- No disk workload was generated. Hardware hotplug, counter reset and configurations containing multiple physical disks were not runtime-tested.

Official sources: [language-neutral PDH counters](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhaddenglishcounterw), [wildcard formatted arrays](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhgetformattedcounterarrayw), [counter status validation](https://learn.microsoft.com/en-us/windows/win32/perfctrs/checking-pdh-interface-return-values), [PhysicalDisk counter definitions](https://learn.microsoft.com/en-us/previous-versions/aa394308%28v%3Dvs.85%29).
