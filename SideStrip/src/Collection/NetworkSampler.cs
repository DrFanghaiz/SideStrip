using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

internal sealed class NetworkAdapterInfo
{
    public string Id, Alias, Description;
    public bool IsPhysical, IsUp;
}

internal sealed class NetworkSampler
{
    internal const int RowSize = 1352, FirstRowOffset = 8;
    internal const int LuidOffset = 0, GuidOffset = 12, AliasOffset = 28, DescriptionOffset = 542;
    internal const int TypeOffset = 1128, FlagsOffset = 1152, OperStatusOffset = 1156;
    internal const int InOctetsOffset = 1208, OutOctetsOffset = 1280;

    // netioapi.h: the two WCHAR[257] buffers and remaining fields occupy the gaps in this view.
    [StructLayout(LayoutKind.Explicit, Size = RowSize)]
    internal struct MibIfRow2
    {
        [FieldOffset(LuidOffset)] public ulong InterfaceLuid;
        [FieldOffset(8)] public uint InterfaceIndex;
        [FieldOffset(GuidOffset)] public Guid InterfaceGuid;
        [FieldOffset(AliasOffset)] public ushort Alias;
        [FieldOffset(DescriptionOffset)] public ushort Description;
        [FieldOffset(1056)] public uint PhysicalAddressLength;
        [FieldOffset(1060)] public byte PhysicalAddress;
        [FieldOffset(1092)] public byte PermanentPhysicalAddress;
        [FieldOffset(1124)] public uint Mtu;
        [FieldOffset(TypeOffset)] public uint Type;
        [FieldOffset(1132)] public uint TunnelType;
        [FieldOffset(1136)] public uint MediaType;
        [FieldOffset(1140)] public uint PhysicalMediumType;
        [FieldOffset(1144)] public uint AccessType;
        [FieldOffset(1148)] public uint DirectionType;
        [FieldOffset(FlagsOffset)] public byte InterfaceAndOperStatusFlags;
        [FieldOffset(OperStatusOffset)] public uint OperStatus;
        [FieldOffset(1160)] public uint AdminStatus;
        [FieldOffset(1164)] public uint MediaConnectState;
        [FieldOffset(1168)] public Guid NetworkGuid;
        [FieldOffset(1184)] public uint ConnectionType;
        [FieldOffset(1192)] public ulong TransmitLinkSpeed;
        [FieldOffset(1200)] public ulong ReceiveLinkSpeed;
        [FieldOffset(InOctetsOffset)] public ulong InOctets;
        [FieldOffset(1216)] public ulong InUcastPkts;
        [FieldOffset(1224)] public ulong InNUcastPkts;
        [FieldOffset(1232)] public ulong InDiscards;
        [FieldOffset(1240)] public ulong InErrors;
        [FieldOffset(1248)] public ulong InUnknownProtos;
        [FieldOffset(1256)] public ulong InUcastOctets;
        [FieldOffset(1264)] public ulong InMulticastOctets;
        [FieldOffset(1272)] public ulong InBroadcastOctets;
        [FieldOffset(OutOctetsOffset)] public ulong OutOctets;
        [FieldOffset(1288)] public ulong OutUcastPkts;
        [FieldOffset(1296)] public ulong OutNUcastPkts;
        [FieldOffset(1304)] public ulong OutDiscards;
        [FieldOffset(1312)] public ulong OutErrors;
        [FieldOffset(1320)] public ulong OutUcastOctets;
        [FieldOffset(1328)] public ulong OutMulticastOctets;
        [FieldOffset(1336)] public ulong OutBroadcastOctets;
        [FieldOffset(1344)] public ulong OutQLen;
    }

    [DllImport("iphlpapi.dll")]
    internal static extern uint GetIfTable2(out IntPtr table);
    [DllImport("iphlpapi.dll")]
    internal static extern uint GetIfEntry2(ref MibIfRow2 row);
    [DllImport("iphlpapi.dll")]
    internal static extern void FreeMibTable(IntPtr table);
    [DllImport("iphlpapi.dll")]
    private static extern uint ConvertInterfaceGuidToLuid(ref Guid guid, out ulong luid);

    private static readonly string[] VirtualNames = {
        "vEthernet", "Hyper-V", "WSL", "VMware", "VirtualBox", "TAP-", "Wintun", "WireGuard",
        "Tailscale", "ZeroTier", "Clash", "Mihomo", "Sing-box", "OpenVPN", "VPN", "Virtual",
        "Pseudo", "Loopback", "Bluetooth", "WAN Miniport", "Npcap", "Teredo", "6TO4", "ISATAP", "Kernel Debug"
    };

    private struct Counters
    {
        public ulong Received, Sent;
    }

    private Dictionary<ulong, Counters> previous = new Dictionary<ulong, Counters>();
    private Dictionary<ulong, Counters> next = new Dictionary<ulong, Counters>();
    private Dictionary<string, Counters> previousManaged = new Dictionary<string, Counters>(StringComparer.Ordinal);
    private Dictionary<string, Counters> nextManaged = new Dictionary<string, Counters>(StringComparer.Ordinal);
    private readonly Dictionary<ulong, bool> physicalCache = new Dictionary<ulong, bool>();
    private readonly List<ulong> fastLuids = new List<ulong>(4);
    private long fastLuidsExpires;
    private int fastLuidsGen;
    private static int networkChangeGen;
    private string lastMode, lastAdapterId;
    public int ReadyCount { get; private set; }

    static NetworkSampler()
    {
        try
        {
            NetworkChange.NetworkAddressChanged += delegate { Interlocked.Increment(ref networkChangeGen); };
            NetworkChange.NetworkAvailabilityChanged += delegate { Interlocked.Increment(ref networkChangeGen); };
        }
        catch { }
    }

    private static bool IsEthernetOrWifi(uint type) { return type == 6 || type == 71; }
    private static bool HasPhysicalConnector(byte flags) { return (flags & 0x07) == 0x05; }

    public static bool IsVirtualAdapter(string alias, string description, uint ifType, byte flags)
    {
        if (!IsEthernetOrWifi(ifType) || !HasPhysicalConnector(flags)) return true;
        foreach (string word in VirtualNames)
            if ((alias ?? "").IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (description ?? "").IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        return false;
    }

    public static NetworkAdapterInfo[] ListAdapters()
    {
        var adapters = new List<NetworkAdapterInfo>();
        IntPtr table;
        if (GetIfTable2(out table) == 0)
        {
            try
            {
                int count = Marshal.ReadInt32(table);
                for (int i = 0; i < count; i++)
                {
                    IntPtr row = IntPtr.Add(table, FirstRowOffset + i * RowSize);
                    var data = Marshal.PtrToStructure<MibIfRow2>(row);
                    string alias = Marshal.PtrToStringUni(IntPtr.Add(row, AliasOffset));
                    string description = Marshal.PtrToStringUni(IntPtr.Add(row, DescriptionOffset));
                    adapters.Add(new NetworkAdapterInfo {
                        Id = data.InterfaceGuid.ToString("D"), Alias = alias, Description = description,
                        IsPhysical = !IsVirtualAdapter(alias, description, data.Type, data.InterfaceAndOperStatusFlags),
                        IsUp = data.OperStatus == 1
                    });
                }
            }
            finally { FreeMibTable(table); }
        }
        else
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                adapters.Add(new NetworkAdapterInfo {
                    Id = adapter.Id, Alias = adapter.Name, Description = adapter.Description,
                    IsPhysical = !IsVirtualAdapter(adapter.Name, adapter.Description, (uint)adapter.NetworkInterfaceType, 0x05),
                    IsUp = adapter.OperationalStatus == OperationalStatus.Up
                });
        }
        return adapters.ToArray();
    }

    public void Reset()
    {
        previous.Clear();
        previousManaged.Clear();
        physicalCache.Clear();
        fastLuids.Clear();
        fastLuidsExpires = 0;
        ReadyCount = 0;
    }

    public void Sample(string mode, string adapterId, out long totalRecv, out long totalSent, out int activeCount, out string statusText)
    {
        bool single = mode == "Adapter", physical = mode != "All" && !single;
        if (mode != lastMode || (single && !string.Equals(adapterId, lastAdapterId, StringComparison.OrdinalIgnoreCase)))
            Reset();
        lastMode = mode;
        lastAdapterId = adapterId;
        ulong wantedLuid = 0;
        Guid wantedGuid = Guid.Empty;
        bool byLuid = single && ulong.TryParse(adapterId, NumberStyles.None, CultureInfo.InvariantCulture, out wantedLuid);
        bool byGuid = single && !byLuid && Guid.TryParse(adapterId, out wantedGuid);

        totalRecv = totalSent = 0;
        activeCount = ReadyCount = 0;

        // Fast path: query only cached active physical/single LUID(s) via GetIfEntry2 between 15s full table sweeps.
        long nowTicks = Stopwatch.GetTimestamp();
        int curNetGen = Volatile.Read(ref networkChangeGen);
        if (fastLuids.Count > 0 && nowTicks < fastLuidsExpires && curNetGen == fastLuidsGen)
        {
            previousManaged.Clear();
            next.Clear();
            bool fastOk = true;
            for (int i = 0; i < fastLuids.Count; i++)
            {
                var row = new MibIfRow2 { InterfaceLuid = fastLuids[i] };
                if (GetIfEntry2(ref row) != 0 || row.OperStatus != 1) { fastOk = false; break; }
                AddDelta(row.InterfaceLuid, new Counters { Received = row.InOctets, Sent = row.OutOctets },
                    previous, next, ref totalRecv, ref totalSent);
                activeCount++;
            }
            if (fastOk)
            {
                var swap = previous; previous = next; next = swap;
                statusText = ReadyCount == 0 ? "等待第二次网卡采样" : single ? "所选网卡" :
                    physical ? "活动物理 Ethernet/Wi-Fi 合计" : "活动 Ethernet/Wi-Fi 合计；虚拟网卡可能重复计数";
                return;
            }
            fastLuids.Clear();
        }

        IntPtr table;
        bool native = GetIfTable2(out table) == 0;
        if (native)
        {
            previousManaged.Clear();
            next.Clear();
            fastLuids.Clear();
            try
            {
                int count = Marshal.ReadInt32(table);
                for (int i = 0; i < count; i++)
                {
                    IntPtr row = IntPtr.Add(table, FirstRowOffset + i * RowSize);
                    if (Marshal.ReadInt32(row, OperStatusOffset) != 1) continue;
                    ulong luid = unchecked((ulong)Marshal.ReadInt64(row, LuidOffset));
                    if (single)
                    {
                        if (byLuid ? luid != wantedLuid :
                            byGuid ? Marshal.PtrToStructure<Guid>(IntPtr.Add(row, GuidOffset)) != wantedGuid :
                            !string.Equals(Marshal.PtrToStringUni(IntPtr.Add(row, AliasOffset)), adapterId, StringComparison.OrdinalIgnoreCase))
                            continue;
                    }
                    else
                    {
                        uint type = (uint)Marshal.ReadInt32(row, TypeOffset);
                        if (!IsEthernetOrWifi(type)) continue;
                        if (physical)
                        {
                            bool isPhysical;
                            if (!physicalCache.TryGetValue(luid, out isPhysical))
                            {
                                byte flags = Marshal.ReadByte(row, FlagsOffset);
                                isPhysical = HasPhysicalConnector(flags) && !IsVirtualAdapter(
                                    Marshal.PtrToStringUni(IntPtr.Add(row, AliasOffset)),
                                    Marshal.PtrToStringUni(IntPtr.Add(row, DescriptionOffset)), type, flags);
                                if (physicalCache.Count > 128) physicalCache.Clear();
                                physicalCache[luid] = isPhysical;
                            }
                            if (!isPhysical) continue;
                        }
                    }
                    var counters = new Counters {
                        Received = unchecked((ulong)Marshal.ReadInt64(row, InOctetsOffset)),
                        Sent = unchecked((ulong)Marshal.ReadInt64(row, OutOctetsOffset))
                    };
                    AddDelta(luid, counters, previous, next, ref totalRecv, ref totalSent);
                    fastLuids.Add(luid);
                    activeCount++;
                    if (single) break;
                }
            }
            finally { FreeMibTable(table); }
            fastLuidsGen = curNetGen;
            fastLuidsExpires = nowTicks + 15 * Stopwatch.Frequency;
            var swap = previous; previous = next; next = swap;
        }
        else
        {
            previous.Clear();
            nextManaged.Clear();
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up) continue;
                uint type = (uint)adapter.NetworkInterfaceType;
                if (single)
                {
                    Guid guid;
                    if (byLuid)
                    {
                        ulong luid;
                        if (!Guid.TryParse(adapter.Id, out guid) || ConvertInterfaceGuidToLuid(ref guid, out luid) != 0 || luid != wantedLuid)
                            continue;
                    }
                    else if (byGuid ? !Guid.TryParse(adapter.Id, out guid) || guid != wantedGuid :
                        !string.Equals(adapter.Name, adapterId, StringComparison.OrdinalIgnoreCase))
                        continue;
                }
                else if (!IsEthernetOrWifi(type) || (physical && IsVirtualAdapter(adapter.Name, adapter.Description, type, 0x05)))
                    continue;
                var stats = adapter.GetIPStatistics();
                AddDelta(adapter.Id, new Counters { Received = (ulong)stats.BytesReceived, Sent = (ulong)stats.BytesSent },
                    previousManaged, nextManaged, ref totalRecv, ref totalSent);
                activeCount++;
                if (single) break;
            }
            var swap = previousManaged; previousManaged = nextManaged; nextManaged = swap;
        }
        statusText = activeCount == 0 ? (single ? "所选网卡未连接或不可用" : "未检测到符合条件的活动网卡") :
            ReadyCount == 0 ? "等待第二次网卡采样" : single ? "所选网卡" :
            physical ? "活动物理 Ethernet/Wi-Fi 合计" : "活动 Ethernet/Wi-Fi 合计；虚拟网卡可能重复计数";
        if (!native) statusText += "（Windows 托管接口备用采样）";
    }

    private void AddDelta<TKey>(TKey id, Counters counters, Dictionary<TKey, Counters> before,
        Dictionary<TKey, Counters> after, ref long totalRecv, ref long totalSent)
    {
        Counters prior;
        if (before.TryGetValue(id, out prior) && counters.Received >= prior.Received && counters.Sent >= prior.Sent)
        {
            totalRecv += (long)(counters.Received - prior.Received);
            totalSent += (long)(counters.Sent - prior.Sent);
            ReadyCount++;
        }
        after[id] = counters;
    }

    public static string FirstActiveIPv4() { return IPv4Cache.Get(); }

    private static class IPv4Cache
    {
        private static readonly object Gate = new object();
        private static string address;
        private static long expires;
        private static int generation, cachedGeneration;

        static IPv4Cache()
        {
            NetworkChange.NetworkAddressChanged += delegate { Interlocked.Increment(ref generation); };
        }

        internal static string Get()
        {
            lock (Gate)
            {
                long now = Stopwatch.GetTimestamp();
                int requested = Volatile.Read(ref generation);
                if (now >= expires || requested != cachedGeneration)
                {
                    address = ReadAddress();
                    expires = now + 15 * Stopwatch.Frequency;
                    cachedGeneration = requested;
                }
                return address;
            }
        }

        private static string ReadAddress()
        {
            string fallback = "";
            try
            {
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                        continue;
                    foreach (var unicast in adapter.GetIPProperties().UnicastAddresses)
                    {
                        if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(unicast.Address))
                            continue;
                        string text = unicast.Address.ToString();
                        if (!text.StartsWith("169.254.", StringComparison.Ordinal)) return text;
                        if (fallback.Length == 0) fallback = text;
                    }
                }
            }
            catch (NetworkInformationException) { }
            return fallback;
        }
    }
}
