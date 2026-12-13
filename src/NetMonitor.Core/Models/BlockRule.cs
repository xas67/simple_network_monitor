using System.Net;
using NetMonitor.Core.Net;

namespace NetMonitor.Core.Models;

public enum BlockDirection { Both, Inbound, Outbound }

/// <summary>Bir IP adresini veya aralığını engelleyen kural.</summary>
public sealed class BlockRule
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>"1.2.3.4", "1.2.3.0/24" veya "1.2.3.4-1.2.3.99" biçiminde.</summary>
    public string Range { get; set; } = "";

    public BlockDirection Direction { get; set; } = BlockDirection.Both;
    public bool Enabled { get; set; } = true;
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;

    /// <summary>Süreli engelleme. Boşsa süresiz.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    public bool IsExpired(DateTimeOffset now) => ExpiresAt is { } e && e <= now;
    public bool IsEffective(DateTimeOffset now) => Enabled && !IsExpired(now);

    public bool TryGetRange(out IpRange range) => IpRange.TryParse(Range, out range);

    public bool Matches(IPAddress address) => TryGetRange(out var r) && r.Contains(address);

    public BlockRule Clone() => (BlockRule)MemberwiseClone();
}

public sealed class BlockRuleSet
{
    public List<BlockRule> Rules { get; set; } = new();
}
