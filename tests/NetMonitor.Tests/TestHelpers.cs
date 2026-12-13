using System.Net;
using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Models;
using NetMonitor.Core.Sections;
using NetMonitor.Core.Services;
using NetMonitor.Storage;

namespace NetMonitor.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nmtest-" + Guid.NewGuid().ToString("N"));
    public TempDir() => Directory.CreateDirectory(Path);
    public string File(string name) => System.IO.Path.Combine(Path, name);
    public void Dispose() { try { Directory.Delete(Path, true); } catch { } }
}

public sealed class FakeClock : IClock
{
    public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
}

public sealed class FakeFirewall : IFirewallService
{
    public Dictionary<Guid, BlockRule> Applied { get; } = new();
    public bool IsSupported => true;
    public bool HasRequiredPrivileges { get; set; } = true;
    public void Apply(BlockRule rule) => Applied[rule.Id] = rule.Clone();
    public void Remove(Guid ruleId) => Applied.Remove(ruleId);
    public IReadOnlyCollection<Guid> GetAppliedRuleIds() => Applied.Keys.ToList();
}

public sealed class FakeProcesses : IProcessInfoProvider
{
    public (string Name, string? Path) GetProcessInfo(int processId) => ($"proc{processId}", null);
}

public sealed class FakeOwners : IIpOwnerLookup
{
    public IpOwner Lookup(IPAddress address) => new("Test");
}

/// <summary>Testler için bağımsız bir depo + çekirdek servisler.</summary>
public sealed class TestEnv : IDisposable
{
    public TempDir Dir { get; } = new();
    public FakeClock Clock { get; } = new();
    public FakeFirewall Firewall { get; } = new();
    public SettingsSection SettingsSection { get; } = new();
    public BlockRulesSection RulesSection { get; } = new();
    public CompaniesSection CompaniesSection { get; } = new();
    public FileDataLocation Location { get; }
    public JsonDataStore Store { get; }

    public TestEnv(params IDataSection[] extra)
    {
        Location = new FileDataLocation(Dir.File("bootstrap/location.json"), Dir.File("data"));
        Store = new JsonDataStore(Location, new IDataSection[] { SettingsSection, RulesSection, CompaniesSection }.Concat(extra));
    }

    public BlockListService CreateBlockList() => new(Store, RulesSection, Firewall, Clock);

    public void Dispose() => Dir.Dispose();
}
