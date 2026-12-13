using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Models;
using NetMonitor.Core.Net;

namespace NetMonitor.Platform.Windows;

/// <summary>
/// Engelleme kurallarını Windows Defender Güvenlik Duvarı'na netsh ile ekler/kaldırır.
/// Kural adları "NetMonitor_Block_{id}_in" / "_out" biçimindedir ve "NetMonitor" grubunda durur;
/// böylece Windows Güvenlik Duvarı ekranından da görülebilir ve program kendi kurallarını tanır.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class NetshFirewallService : IFirewallService
{
    public const string RulePrefix = "NetMonitor_Block_";
    public const string GroupName = "NetMonitor";

    public bool IsSupported => OperatingSystem.IsWindows();

    private static readonly Lazy<Encoding> OemEncoding = new(() =>
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        }
        catch (Exception) { return Encoding.UTF8; }
    });

    public bool HasRequiredPrivileges
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    public void Apply(BlockRule rule)
    {
        // Aralık metni burada tekrar doğrulanır; netsh'e yalnızca standart biçim gider.
        if (!IpRange.TryParse(rule.Range, out var range))
            throw new FormatException($"Geçersiz aralık: {rule.Range}");

        Remove(rule.Id); // önce eski hali temizle
        var remote = range.ToString();
        if (rule.Direction is BlockDirection.Both or BlockDirection.Inbound)
            AddRule(RuleName(rule.Id, "in"), "in", remote);
        if (rule.Direction is BlockDirection.Both or BlockDirection.Outbound)
            AddRule(RuleName(rule.Id, "out"), "out", remote);
    }

    public void Remove(Guid ruleId)
    {
        foreach (var dir in new[] { "in", "out" })
            RunNetsh(["advfirewall", "firewall", "delete", "rule", $"name={RuleName(ruleId, dir)}"], throwOnError: false);
    }

    public IReadOnlyCollection<Guid> GetAppliedRuleIds()
    {
        var output = RunNetsh(["advfirewall", "firewall", "show", "rule", "name=all"], throwOnError: false);
        var ids = new HashSet<Guid>();
        foreach (Match m in RuleNameRegex().Matches(output))
            if (Guid.TryParseExact(m.Groups[1].Value, "N", out var id)) ids.Add(id);
        return ids;
    }

    public static string RuleName(Guid id, string dir) => $"{RulePrefix}{id:N}_{dir}";

    private static void AddRule(string name, string dir, string remoteIp) =>
        RunNetsh(["advfirewall", "firewall", "add", "rule",
            $"name={name}", $"dir={dir}", "action=block", $"remoteip={remoteIp}",
            "enable=yes", "profile=any", "protocol=any", $"group={GroupName}"], throwOnError: true);

    private static string RunNetsh(string[] args, bool throwOnError)
    {
        var psi = new ProcessStartInfo("netsh.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // netsh konsol (OEM) kod sayfasıyla yazar; Türkçe Windows'ta 857.
            StandardOutputEncoding = OemEncoding.Value,
            StandardErrorEncoding = OemEncoding.Value,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("netsh başlatılamadı.");
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(30_000))
        {
            try { p.Kill(); } catch { }
            throw new TimeoutException("netsh yanıt vermedi.");
        }
        var output = stdout.Result + stderr.Result;
        if (throwOnError && p.ExitCode != 0)
            throw new InvalidOperationException($"Güvenlik duvarı kuralı eklenemedi: {output.Trim()}");
        return output;
    }

    [GeneratedRegex(@"NetMonitor_Block_([0-9a-fA-F]{32})_(?:in|out)")]
    private static partial Regex RuleNameRegex();
}
