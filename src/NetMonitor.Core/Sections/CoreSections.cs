using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Models;

namespace NetMonitor.Core.Sections;

public sealed class SettingsSection : DataSection<AppSettings>
{
    public override string Key => "settings";
    public override string DisplayName => "Ayarlar";
    protected override AppSettings MergeData(AppSettings existing, AppSettings incoming) => incoming;
}

public sealed class BlockRulesSection : DataSection<BlockRuleSet>
{
    public override string Key => "block-rules";
    public override string DisplayName => "Engelleme kuralları";

    protected override BlockRuleSet MergeData(BlockRuleSet existing, BlockRuleSet incoming)
    {
        var result = new BlockRuleSet { Rules = existing.Rules.Select(r => r.Clone()).ToList() };
        foreach (var rule in incoming.Rules)
        {
            int idx = result.Rules.FindIndex(r => r.Id == rule.Id);
            if (idx >= 0) { result.Rules[idx] = rule.Clone(); continue; }
            bool sameRangeExists = result.Rules.Any(r =>
                string.Equals(r.Range, rule.Range, StringComparison.OrdinalIgnoreCase) && r.Direction == rule.Direction);
            if (!sameRangeExists) result.Rules.Add(rule.Clone());
        }
        return result;
    }
}

public sealed class CompaniesSection : DataSection<CompanySettings>
{
    public override string Key => "companies";
    public override string DisplayName => "Firmalar ve renkler";

    public override CompanySettings CreateDefaultData() => new()
    {
        Companies = DefaultCompanies.Create(),
    };

    protected override CompanySettings MergeData(CompanySettings existing, CompanySettings incoming)
    {
        var result = new CompanySettings
        {
            Companies = existing.Companies.ToList(),
            CustomRanges = existing.CustomRanges.ToList(),
        };
        foreach (var c in incoming.Companies)
        {
            int idx = result.Companies.FindIndex(x => string.Equals(x.Name, c.Name, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) result.Companies[idx] = c; else result.Companies.Add(c);
        }
        foreach (var r in incoming.CustomRanges)
        {
            if (!result.CustomRanges.Any(x => string.Equals(x.Range, r.Range, StringComparison.OrdinalIgnoreCase)))
                result.CustomRanges.Add(r);
        }
        return result;
    }
}

public static class DefaultCompanies
{
    public static List<CompanyStyle> Create() =>
    [
        new() { Name = "Google", Color = "#4285F4", Patterns = ["GOOGLE"] },
        new() { Name = "Microsoft", Color = "#00A4EF", Patterns = ["MICROSOFT", "MSFT"] },
        new() { Name = "Amazon", Color = "#FF9900", Patterns = ["AMAZON", "AWS"] },
        new() { Name = "Cloudflare", Color = "#F38020", Patterns = ["CLOUDFLARE"] },
        new() { Name = "Meta", Color = "#0866FF", Patterns = ["FACEBOOK", "META PLATFORMS"] },
        new() { Name = "Apple", Color = "#A2AAAD", Patterns = ["APPLE"] },
        new() { Name = "Akamai", Color = "#0096D6", Patterns = ["AKAMAI"] },
        new() { Name = "Fastly", Color = "#FF282D", Patterns = ["FASTLY"] },
        new() { Name = "Netflix", Color = "#E50914", Patterns = ["NETFLIX"] },
        new() { Name = "Valve", Color = "#1B2838", Patterns = ["VALVE"] },
        new() { Name = "Discord", Color = "#5865F2", Patterns = ["DISCORD"] },
        new() { Name = "Oracle", Color = "#C74634", Patterns = ["ORACLE"] },
        new() { Name = "Türk Telekom", Color = "#1D3F8F", Patterns = ["TURK TELEKOM", "TTNET", "TURKTELEKOM"] },
        new() { Name = "Turkcell", Color = "#FFC900", Patterns = ["TURKCELL", "SUPERONLINE"] },
        new() { Name = "Vodafone", Color = "#E60000", Patterns = ["VODAFONE"] },
        new() { Name = "Yerel Ağ", Color = "#9E9E9E", Patterns = [] },
    ];
}
