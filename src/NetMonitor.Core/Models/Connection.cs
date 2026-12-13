using System.Net;

namespace NetMonitor.Core.Models;

public enum NetProtocol { Tcp, Udp }

public enum ConnectionDirection
{
    /// <summary>Bu bilgisayardan dışarıya açılan bağlantı.</summary>
    Outgoing,
    /// <summary>Dışarıdan bu bilgisayara gelen bağlantı.</summary>
    Incoming,
    /// <summary>Gelen bağlantı bekleyen (dinleyen) port.</summary>
    Listening,
    Unknown,
}

/// <summary>Bir anlık görüntüdeki tek bağlantı (platform katmanından gelir).</summary>
public sealed record ConnectionSnapshot(
    NetProtocol Protocol,
    IPAddress LocalAddress,
    int LocalPort,
    IPAddress? RemoteAddress,
    int RemotePort,
    string State,
    int ProcessId,
    ConnectionDirection Direction)
{
    /// <summary>Aynı bağlantıyı anlık görüntüler arasında eşlemek için anahtar.</summary>
    public string Key => $"{Protocol}|{LocalAddress}|{LocalPort}|{RemoteAddress}|{RemotePort}|{ProcessId}";
}

/// <summary>İzleyici tarafından takip edilen, geçmişi olan bağlantı kaydı.</summary>
public sealed class ConnectionRecord
{
    public required string Key { get; init; }
    public required ConnectionSnapshot Snapshot { get; set; }
    public string ProcessName { get; set; } = "";
    public string? ProcessPath { get; set; }
    public DateTimeOffset FirstSeen { get; init; }
    public DateTimeOffset LastSeen { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Uzak adresin sahibi (firma/ASN). Arayüz renklendirmesi için.</summary>
    public IpOwner? Owner { get; set; }

    /// <summary>Uzak adres bir engelleme kuralına takılıyorsa o kural.</summary>
    public BlockRule? MatchedRule { get; set; }
}
