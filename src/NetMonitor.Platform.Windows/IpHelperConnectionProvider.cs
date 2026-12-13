using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Models;

namespace NetMonitor.Platform.Windows;

/// <summary>
/// Windows IP Helper API (GetExtendedTcpTable / GetExtendedUdpTable) ile tüm TCP/UDP bağlantılarını
/// ve sahibi olan işlemin PID'sini okur. Sürücü veya ek kurulum gerektirmez.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class IpHelperConnectionProvider : IConnectionProvider
{
    private const int AF_INET = 2;
    private const int AF_INET6 = 23;
    private const int TCP_TABLE_OWNER_PID_ALL = 5;
    private const int UDP_TABLE_OWNER_PID = 1;
    private const int ERROR_INSUFFICIENT_BUFFER = 122;
    private const uint MIB_TCP_STATE_LISTEN = 2;

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int pdwSize, bool bOrder, int ulAf, int tableClass, uint reserved = 0);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedUdpTable(IntPtr pUdpTable, ref int pdwSize, bool bOrder, int ulAf, int tableClass, uint reserved = 0);

    public bool IsSupported => OperatingSystem.IsWindows();

    public IReadOnlyList<ConnectionSnapshot> GetConnections()
    {
        var tcp = new List<RawTcp>();
        ReadTable(true, AF_INET, buf => ParseTcp4(buf, tcp));
        ReadTable(true, AF_INET6, buf => ParseTcp6(buf, tcp));

        // Dinlenen portlar: yerel portu dinlenen bir porta eşit olan bağlantı "gelen" bağlantıdır.
        var listeningPorts = tcp.Where(t => t.State == MIB_TCP_STATE_LISTEN).Select(t => t.LocalPort).ToHashSet();

        var result = new List<ConnectionSnapshot>(tcp.Count + 64);
        foreach (var t in tcp)
        {
            ConnectionDirection dir = t.State == MIB_TCP_STATE_LISTEN
                ? ConnectionDirection.Listening
                : listeningPorts.Contains(t.LocalPort) ? ConnectionDirection.Incoming : ConnectionDirection.Outgoing;
            result.Add(new ConnectionSnapshot(NetProtocol.Tcp, t.Local, t.LocalPort,
                t.State == MIB_TCP_STATE_LISTEN ? null : t.Remote, t.RemotePort,
                TcpStateName(t.State), (int)t.Pid, dir));
        }

        // UDP bağlantısızdır; Windows yalnızca yerel uç noktayı verir.
        ReadTable(false, AF_INET, buf => ParseUdp4(buf, result));
        ReadTable(false, AF_INET6, buf => ParseUdp6(buf, result));
        return result;
    }

    private readonly record struct RawTcp(IPAddress Local, int LocalPort, IPAddress Remote, int RemotePort, uint State, uint Pid);

    private static void ReadTable(bool tcp, int af, Action<IntPtr> parse)
    {
        int size = 0;
        uint rc = tcp
            ? GetExtendedTcpTable(IntPtr.Zero, ref size, true, af, TCP_TABLE_OWNER_PID_ALL)
            : GetExtendedUdpTable(IntPtr.Zero, ref size, true, af, UDP_TABLE_OWNER_PID);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            if (size <= 0) size = 4096;
            size += 4096; // çağrılar arasında tablo büyüyebilir
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                rc = tcp
                    ? GetExtendedTcpTable(buffer, ref size, true, af, TCP_TABLE_OWNER_PID_ALL)
                    : GetExtendedUdpTable(buffer, ref size, true, af, UDP_TABLE_OWNER_PID);
                if (rc == 0) { parse(buffer); return; }
                if (rc != ERROR_INSUFFICIENT_BUFFER) return; // örn. IPv6 kapalı
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    private static int Port(uint raw) => (int)(((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF));

    private static void ParseTcp4(IntPtr table, List<RawTcp> list)
    {
        int count = Marshal.ReadInt32(table);
        IntPtr row = table + 4;
        const int rowSize = 24;
        for (int i = 0; i < count; i++, row += rowSize)
        {
            uint state = (uint)Marshal.ReadInt32(row, 0);
            uint local = (uint)Marshal.ReadInt32(row, 4);
            uint lport = (uint)Marshal.ReadInt32(row, 8);
            uint remote = (uint)Marshal.ReadInt32(row, 12);
            uint rport = (uint)Marshal.ReadInt32(row, 16);
            uint pid = (uint)Marshal.ReadInt32(row, 20);
            list.Add(new RawTcp(new IPAddress(local), Port(lport), new IPAddress(remote), Port(rport), state, pid));
        }
    }

    private static void ParseTcp6(IntPtr table, List<RawTcp> list)
    {
        int count = Marshal.ReadInt32(table);
        IntPtr row = table + 4;
        const int rowSize = 56;
        var buf = new byte[16];
        for (int i = 0; i < count; i++, row += rowSize)
        {
            Marshal.Copy(row, buf, 0, 16);
            var local = new IPAddress(buf);
            uint lport = (uint)Marshal.ReadInt32(row, 20);
            Marshal.Copy(row + 24, buf, 0, 16);
            var remote = new IPAddress(buf);
            uint rport = (uint)Marshal.ReadInt32(row, 44);
            uint state = (uint)Marshal.ReadInt32(row, 48);
            uint pid = (uint)Marshal.ReadInt32(row, 52);
            list.Add(new RawTcp(local, Port(lport), remote, Port(rport), state, pid));
        }
    }

    private static void ParseUdp4(IntPtr table, List<ConnectionSnapshot> list)
    {
        int count = Marshal.ReadInt32(table);
        IntPtr row = table + 4;
        const int rowSize = 12;
        for (int i = 0; i < count; i++, row += rowSize)
        {
            uint local = (uint)Marshal.ReadInt32(row, 0);
            uint lport = (uint)Marshal.ReadInt32(row, 4);
            uint pid = (uint)Marshal.ReadInt32(row, 8);
            list.Add(new ConnectionSnapshot(NetProtocol.Udp, new IPAddress(local), Port(lport), null, 0, "", (int)pid, ConnectionDirection.Listening));
        }
    }

    private static void ParseUdp6(IntPtr table, List<ConnectionSnapshot> list)
    {
        int count = Marshal.ReadInt32(table);
        IntPtr row = table + 4;
        const int rowSize = 28;
        var buf = new byte[16];
        for (int i = 0; i < count; i++, row += rowSize)
        {
            Marshal.Copy(row, buf, 0, 16);
            uint lport = (uint)Marshal.ReadInt32(row, 20);
            uint pid = (uint)Marshal.ReadInt32(row, 24);
            list.Add(new ConnectionSnapshot(NetProtocol.Udp, new IPAddress(buf), Port(lport), null, 0, "", (int)pid, ConnectionDirection.Listening));
        }
    }

    public static string TcpStateName(uint state) => state switch
    {
        1 => "KAPALI",
        2 => "DİNLİYOR",
        3 => "SYN GÖNDERİLDİ",
        4 => "SYN ALINDI",
        5 => "BAĞLI",
        6 => "FIN_WAIT1",
        7 => "FIN_WAIT2",
        8 => "CLOSE_WAIT",
        9 => "KAPANIYOR",
        10 => "LAST_ACK",
        11 => "TIME_WAIT",
        12 => "SİLİNİYOR",
        _ => state.ToString(),
    };
}
