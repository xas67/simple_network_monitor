using System.Net;
using NetMonitor.Core.Net;

namespace NetMonitor.Tests;

public class IpRangeTests
{
    [Theory]
    [InlineData("1.2.3.4", "1.2.3.4")]
    [InlineData("10.0.0.0/8", "10.0.0.0/8")]
    [InlineData("10.1.2.3/8", "10.0.0.0/8")]
    [InlineData("1.2.3.10-1.2.3.20", "1.2.3.10-1.2.3.20")]
    [InlineData("1.2.3.20-1.2.3.10", "1.2.3.10-1.2.3.20")]
    [InlineData("192.168.1.0-192.168.1.255", "192.168.1.0/24")]
    [InlineData("0.0.0.0/0", "0.0.0.0/0")]
    [InlineData("2001:db8::/32", "2001:db8::/32")]
    [InlineData("::ffff:8.8.8.8", "8.8.8.8")]
    [InlineData(" 8.8.4.4 ", "8.8.4.4")]
    public void Parses_and_normalizes(string input, string expected) =>
        Assert.Equal(expected, IpRange.Parse(input).ToString());

    [Theory]
    [InlineData("")]
    [InlineData("1.2.3")]
    [InlineData("1.2.3.4/33")]
    [InlineData("1.2.3.4-::1")]
    [InlineData("abc")]
    [InlineData("1.2.3.4/-1")]
    [InlineData("1.2.3.4; del")]
    public void Rejects_invalid(string input) => Assert.False(IpRange.TryParse(input, out _));

    [Fact]
    public void Contains_works_for_v4_and_v6()
    {
        var r = IpRange.Parse("142.250.0.0/15");
        Assert.True(r.Contains(IPAddress.Parse("142.251.255.255")));
        Assert.False(r.Contains(IPAddress.Parse("142.252.0.0")));
        Assert.True(r.Contains(IPAddress.Parse("::ffff:142.250.1.1")));
        Assert.False(r.Contains(IPAddress.Parse("2001:db8::1")));

        var v6 = IpRange.Parse("2a00:1450::/32");
        Assert.True(v6.Contains(IPAddress.Parse("2a00:1450:4017:80b::200e")));
        Assert.False(v6.Contains(IPAddress.Parse("2a00:1451::1")));
    }

    [Fact]
    public void Local_addresses_are_detected()
    {
        Assert.True(IpClassifier.IsLocal(IPAddress.Parse("192.168.1.10")));
        Assert.True(IpClassifier.IsLocal(IPAddress.Parse("fe80::1")));
        Assert.False(IpClassifier.IsLocal(IPAddress.Parse("8.8.8.8")));
    }
}
