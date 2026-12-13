using System.IO.Compression;
using System.Net;
using NetMonitor.Core.Models;
using NetMonitor.Core.Services;
using NetMonitor.IpInfo;

namespace NetMonitor.Tests;

public class BlockListTests
{
    [Fact]
    public void Adding_rule_persists_and_applies_to_firewall()
    {
        using var env = new TestEnv();
        var svc = env.CreateBlockList();

        var rule = svc.Add("203.0.113.5-203.0.113.9", note: "test");

        Assert.True(env.Firewall.Applied.ContainsKey(rule.Id));
        Assert.Single(env.Store.Load(env.RulesSection).Rules);
        Assert.NotNull(svc.FindMatch(IPAddress.Parse("203.0.113.7")));
        Assert.Null(svc.FindMatch(IPAddress.Parse("203.0.113.10")));
    }

    [Fact]
    public void Disabling_and_removing_takes_rule_off_firewall()
    {
        using var env = new TestEnv();
        var svc = env.CreateBlockList();
        var rule = svc.Add("8.8.8.8");

        svc.SetEnabled(rule.Id, false);
        Assert.Empty(env.Firewall.Applied);

        svc.SetEnabled(rule.Id, true);
        Assert.Single(env.Firewall.Applied);

        svc.Remove(rule.Id);
        Assert.Empty(env.Firewall.Applied);
        Assert.Empty(svc.Rules);
    }

    [Fact]
    public void Timed_rule_expires()
    {
        using var env = new TestEnv();
        var svc = env.CreateBlockList();
        svc.Add("8.8.8.8", duration: TimeSpan.FromHours(1));
        Assert.Single(env.Firewall.Applied);

        env.Clock.Now += TimeSpan.FromMinutes(61);
        svc.CheckExpirations();

        Assert.Empty(env.Firewall.Applied);
        Assert.Null(svc.FindMatch(IPAddress.Parse("8.8.8.8")));
        Assert.Single(svc.Rules); // kural geçmişte kalır, silinmez
    }

    [Fact]
    public void Missing_privileges_reported_without_crash()
    {
        using var env = new TestEnv();
        env.Firewall.HasRequiredPrivileges = false;
        var svc = env.CreateBlockList();
        svc.Add("8.8.8.8");
        Assert.NotEmpty(svc.LastErrors);
        Assert.Single(svc.Rules);
    }

    [Fact]
    public void Invalid_range_is_rejected()
    {
        using var env = new TestEnv();
        Assert.Throws<FormatException>(() => env.CreateBlockList().Add("1.2.3.4 & calc"));
    }

    [Fact]
    public void Startup_sync_restores_rules_and_removes_orphans()
    {
        using var env = new TestEnv();
        env.Store.Save(env.RulesSection, new BlockRuleSet { Rules = [new BlockRule { Range = "1.1.1.1" }] });
        var orphan = Guid.NewGuid();
        env.Firewall.Applied[orphan] = new BlockRule { Id = orphan, Range = "9.9.9.9" };

        env.CreateBlockList().Sync();

        Assert.DoesNotContain(orphan, env.Firewall.Applied.Keys);
        Assert.Single(env.Firewall.Applied);
    }
}

public class ConnectionMonitorTests
{
    private static ConnectionSnapshot Tcp(string remote, int port, int pid = 100) =>
        new(NetProtocol.Tcp, IPAddress.Parse("192.168.1.2"), 50000 + port, IPAddress.Parse(remote), port, "BAĞLI", pid, ConnectionDirection.Outgoing);

    private sealed class Provider : NetMonitor.Core.Abstractions.IConnectionProvider
    {
        public List<ConnectionSnapshot> Items { get; set; } = new();
        public bool IsSupported => true;
        public IReadOnlyList<ConnectionSnapshot> GetConnections() => Items;
    }

    [Fact]
    public void Detects_new_and_closed_connections_and_marks_blocked()
    {
        using var env = new TestEnv();
        var blocks = env.CreateBlockList();
        blocks.Add("1.1.1.1");
        var settings = new SettingsService(env.Store, env.SettingsSection);
        var monitor = new ConnectionMonitor(new Provider(), new FakeProcesses(), new FakeOwners(), blocks, settings, env.Clock);
        ConnectionsUpdatedEventArgs? last = null;
        monitor.Updated += (_, e) => last = e;

        monitor.Process([Tcp("1.1.1.1", 443), Tcp("8.8.8.8", 53)]);
        Assert.Equal(2, last!.Added.Count);
        Assert.NotNull(last.All.Single(r => r.Snapshot.RemoteAddress!.ToString() == "1.1.1.1").MatchedRule);
        Assert.Equal("proc100", last.All[0].ProcessName);

        env.Clock.Now += TimeSpan.FromSeconds(2);
        monitor.Process([Tcp("8.8.8.8", 53)]);
        Assert.Single(last.Closed);
        Assert.Equal(2, last.All.Count); // kapanan bir süre listede kalır

        env.Clock.Now += TimeSpan.FromSeconds(60);
        monitor.Process([Tcp("8.8.8.8", 53)]);
        Assert.Single(last.All);
        Assert.Equal(2, monitor.History.Count);
    }

    [Fact]
    public void Listening_and_loopback_hidden_by_default()
    {
        using var env = new TestEnv();
        var settings = new SettingsService(env.Store, env.SettingsSection);
        var monitor = new ConnectionMonitor(new Provider(), new FakeProcesses(), new FakeOwners(), env.CreateBlockList(), settings, env.Clock);
        ConnectionsUpdatedEventArgs? last = null;
        monitor.Updated += (_, e) => last = e;

        monitor.Process(
        [
            Tcp("127.0.0.1", 80),
            new(NetProtocol.Tcp, IPAddress.Any, 445, null, 0, "DİNLİYOR", 4, ConnectionDirection.Listening),
            Tcp("8.8.8.8", 443),
        ]);
        Assert.Single(last!.All);

        settings.Update(s => { s.ShowListening = true; s.ShowLoopback = true; });
        monitor.Process([Tcp("127.0.0.1", 80), new(NetProtocol.Tcp, IPAddress.Any, 445, null, 0, "DİNLİYOR", 4, ConnectionDirection.Listening)]);
        Assert.Equal(2, last.All.Count(r => r.IsActive));
    }
}

public class IpInfoTests
{
    private static (IpOwnerLookup Lookup, AsnDatabaseManager Asn, CompanySettingsService Companies, TestEnv Env) Create()
    {
        var env = new TestEnv();
        var companies = new CompanySettingsService(env.Store, env.CompaniesSection);
        var asn = new AsnDatabaseManager(env.Store, new SettingsService(env.Store, env.SettingsSection));
        return (new IpOwnerLookup(companies, asn), asn, companies, env);
    }

    [Fact]
    public void Builtin_ranges_work_without_database()
    {
        var (lookup, _, _, env) = Create();
        using var _e = env;
        Assert.Equal("Google", lookup.Lookup(IPAddress.Parse("8.8.8.8")).Company);
        Assert.Equal("Cloudflare", lookup.Lookup(IPAddress.Parse("2606:4700::1111")).Company);
        Assert.Equal("Yerel Ağ", lookup.Lookup(IPAddress.Parse("192.168.0.5")).Company);
        Assert.Equal("Bilinmiyor", lookup.Lookup(IPAddress.Parse("203.0.113.1")).Company);
    }

    [Fact]
    public void Asn_database_and_custom_ranges_take_priority()
    {
        var (lookup, asn, companies, env) = Create();
        using var _e = env;
        Directory.CreateDirectory(asn.Folder);
        using (var fs = File.Create(Path.Combine(asn.Folder, AsnDatabaseManager.FileV4)))
        using (var gz = new GZipStream(fs, CompressionLevel.Fastest))
        using (var w = new StreamWriter(gz))
        {
            w.WriteLine("8.8.8.0\t8.8.8.255\t15169\tUS\tGOOGLE - Google LLC");
            w.WriteLine("203.0.113.0\t203.0.113.255\t64500\tTR\tORNEK-AS - Örnek Bilişim A.Ş.");
            w.WriteLine("198.51.100.0\t198.51.100.255\t0\tNone\tNot routed");
        }
        asn.Load();

        var g = lookup.Lookup(IPAddress.Parse("8.8.8.8"));
        Assert.Equal("Google", g.Company);
        Assert.Equal(15169, g.Asn);
        Assert.Equal("US", g.Country);
        Assert.Equal("Örnek Bilişim A.Ş.", lookup.Lookup(IPAddress.Parse("203.0.113.9")).Company);

        companies.Update(c => c.CustomRanges.Add(new CustomRange { Range = "203.0.113.0/28", Company = "Ofisim" }));
        Assert.Equal("Ofisim", lookup.Lookup(IPAddress.Parse("203.0.113.9")).Company);
        Assert.Equal("Örnek Bilişim A.Ş.", lookup.Lookup(IPAddress.Parse("203.0.113.200")).Company);
    }

    [Fact]
    public void Range_table_picks_most_specific_match()
    {
        var table = new RangeTable<string>(
        [
            (NetMonitor.Core.Net.IpRange.Parse("10.0.0.0/8"), "genis"),
            (NetMonitor.Core.Net.IpRange.Parse("10.1.0.0/16"), "dar"),
            (NetMonitor.Core.Net.IpRange.Parse("11.0.0.0/8"), "baska"),
        ]);
        Assert.True(table.TryFind(IPAddress.Parse("10.1.2.3"), out var v, out _));
        Assert.Equal("dar", v);
        Assert.True(table.TryFind(IPAddress.Parse("10.2.0.1"), out v, out _));
        Assert.Equal("genis", v);
        Assert.False(table.TryFind(IPAddress.Parse("12.0.0.1"), out _, out _));
    }

    [Fact]
    public void Company_colors_are_stable_and_configurable()
    {
        var styles = new[] { new CompanyStyle { Name = "Google", Color = "#4285f4" } };
        Assert.Equal("#4285F4", CompanyColors.For("google", styles));
        var generated = CompanyColors.For("Bilinmeyen Firma", styles);
        Assert.True(CompanyColors.IsValidHex(generated));
        Assert.Equal(generated, CompanyColors.For("Bilinmeyen Firma", styles));
    }
}
