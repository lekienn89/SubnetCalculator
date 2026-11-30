using SubnetCalculator;
using Xunit;

// Giá trị kỳ vọng được sinh độc lập bằng module `ipaddress` của Python.
namespace SubnetCalculator.Tests;

public class SplitTests
{
    [Fact]
    public void Equal4_ByPrefix_Gives4Networks()
    {
        var r = SplitLogic.SplitEqual4("192.168.0.0", "/24", "/26");
        Assert.Equal(new[] { "192.168.0.0/26", "192.168.0.64/26", "192.168.0.128/26", "192.168.0.192/26" },
            r.Rows.Select(x => x.Subnet));
        Assert.Equal("192.168.0.1", r.Rows[0].First);
        Assert.Equal("192.168.0.62", r.Rows[0].Last);
        Assert.Equal("192.168.0.63", r.Rows[0].Broadcast);
        Assert.Equal("62", r.Rows[0].Hosts);
        Assert.Equal("255.255.255.192", r.Rows[0].Mask);
    }

    [Fact]
    public void Equal4_ByCount_MatchesByPrefix()
    {
        var a = SplitLogic.SplitEqual4("192.168.0.77/24", "", "4");   // IP có host bit → tự về địa chỉ mạng
        var b = SplitLogic.SplitEqual4("192.168.0.0", "24", "/26");
        Assert.Equal(b.Rows.Select(x => x.Subnet), a.Rows.Select(x => x.Subnet));
    }

    [Fact]
    public void Equal4_Slash31_UsesRfc3021()
    {
        var r = SplitLogic.SplitEqual4("10.0.0.0", "/30", "/31");
        Assert.Equal(new[] { "10.0.0.0/31", "10.0.0.2/31" }, r.Rows.Select(x => x.Subnet));
        Assert.Equal("10.0.0.0", r.Rows[0].First);
        Assert.Equal("10.0.0.1", r.Rows[0].Last);
        Assert.Equal("2", r.Rows[0].Hosts);
    }

    [Theory]
    [InlineData("3")]            // không phải lũy thừa của 2
    [InlineData("1")]
    [InlineData("0")]
    [InlineData("")]
    [InlineData("/24")]          // không lớn hơn prefix gốc
    [InlineData("/16")]
    [InlineData("/33")]
    [InlineData("8192")]         // quá giới hạn 4096
    [InlineData("/37")]
    [InlineData("abc")]
    [InlineData("-4")]
    [InlineData("٤")]            // chữ số Unicode
    [InlineData("99999999")]
    public void Equal4_RejectsBadTarget(string target)
    {
        var ex = Assert.Throws<SubnetException>(() => SplitLogic.SplitEqual4("192.168.0.0", "/24", target));
        Assert.Equal(ErrorField.Split, ex.Field);
    }

    [Fact]
    public void Equal4_LimitIs4096()
    {
        Assert.Equal(4096, SplitLogic.SplitEqual4("10.0.0.0", "/8", "/20").Rows.Count);
        Assert.Throws<SubnetException>(() => SplitLogic.SplitEqual4("10.0.0.0", "/8", "/21"));
    }

    [Fact]
    public void Vlsm4_AllocatesLargestFirstAligned()
    {
        var r = SplitLogic.Vlsm4("192.168.0.0", "/24", "D: 2\nA: 100\nB: 50\nC: 25");
        Assert.Equal(new[] { "A", "B", "C", "D" }, r.Rows.Select(x => x.Name));
        Assert.Equal(new[] { "192.168.0.0/25", "192.168.0.128/26", "192.168.0.192/27", "192.168.0.224/30" },
            r.Rows.Select(x => x.Subnet));
        Assert.Equal("192.168.0.1", r.Rows[0].First);
        Assert.Equal("192.168.0.126", r.Rows[0].Last);
        Assert.Equal("192.168.0.127", r.Rows[0].Broadcast);
        Assert.Equal("126", r.Rows[0].Hosts);
        Assert.Equal("100", r.Rows[0].Needed);
        Assert.Equal("192.168.0.225", r.Rows[3].First);
        Assert.Equal("192.168.0.226", r.Rows[3].Last);
    }

    [Fact]
    public void Vlsm4_UnnamedLinesGetDefaultNames_AndBlankLinesIgnored()
    {
        var r = SplitLogic.Vlsm4("10.0.0.0", "/24", "50\r\n\r\n10\r\n");
        Assert.Equal(2, r.Rows.Count);
        Assert.Equal("Mạng 1", r.Rows[0].Name);
        Assert.Equal("10.0.0.0/26", r.Rows[0].Subnet);
        Assert.Equal("10.0.0.64/28", r.Rows[1].Subnet);
    }

    [Theory]
    [InlineData(62, "/26")]
    [InlineData(63, "/25")]   // 63 + 2 = 65 > 64
    [InlineData(1, "/30")]
    [InlineData(2, "/30")]
    [InlineData(254, "/24")]
    [InlineData(255, "/23")]
    public void Vlsm4_PrefixForHosts(int hosts, string expectedSuffix)
    {
        var r = SplitLogic.Vlsm4("10.0.0.0", "/16", hosts.ToString());
        Assert.EndsWith(expectedSuffix, r.Rows[0].Subnet);
    }

    [Fact]
    public void Vlsm4_RejectsWhenNotEnoughSpace()
    {
        var ex = Assert.Throws<SubnetException>(() => SplitLogic.Vlsm4("192.168.0.0", "/24", "A: 200\nB: 200"));
        Assert.Equal(ErrorField.Requirements, ex.Field);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n  ")]
    [InlineData("A: 0")]
    [InlineData("A: -5")]
    [InlineData("A: x")]
    [InlineData("A:")]
    [InlineData("A: 99999999999")]
    [InlineData("A: ١٢")]
    public void Vlsm4_RejectsBadRequirements(string req)
    {
        var ex = Assert.Throws<SubnetException>(() => SplitLogic.Vlsm4("10.0.0.0", "/16", req));
        Assert.Equal(ErrorField.Requirements, ex.Field);
    }

    [Fact]
    public void Vlsm4_RejectsTooManyLinesAndLongNames()
    {
        var many = string.Join("\n", Enumerable.Repeat("1", SplitLogic.MaxRequirementLines + 1));
        Assert.Throws<SubnetException>(() => SplitLogic.Vlsm4("10.0.0.0", "/8", many));
        Assert.Throws<SubnetException>(() => SplitLogic.Vlsm4("10.0.0.0", "/8", new string('x', 33) + ": 5"));
        Assert.Throws<SubnetException>(() => SplitLogic.Vlsm4("10.0.0.0", "/8", new string('1', 20000)));
    }

    [Fact]
    public void Vlsm4_RejectsBaseSmallerThanSlash30()
    {
        var ex = Assert.Throws<SubnetException>(() => SplitLogic.Vlsm4("10.0.0.0", "/31", "1"));
        Assert.Equal(ErrorField.Mask, ex.Field);
    }

    [Fact]
    public void Equal6_Splits32Into34()
    {
        var r = SplitLogic.SplitEqual6("2001:db8::", "/32", "/34");
        Assert.Equal(new[] { "2001:db8::/34", "2001:db8:4000::/34", "2001:db8:8000::/34", "2001:db8:c000::/34" },
            r.Rows.Select(x => x.Subnet));
        Assert.Equal("2001:db8:3fff:ffff:ffff:ffff:ffff:ffff", r.Rows[0].Last);
        Assert.Equal("2001:db8:ffff:ffff:ffff:ffff:ffff:ffff", r.Rows[3].Last);
    }

    [Fact]
    public void Equal6_ByCount_AndLimits()
    {
        Assert.Equal(16, SplitLogic.SplitEqual6("2001:db8::/48", "", "16").Rows.Count);
        Assert.Throws<SubnetException>(() => SplitLogic.SplitEqual6("2001:db8::", "/48", "/61"));   // > 4096
        Assert.Throws<SubnetException>(() => SplitLogic.SplitEqual6("2001:db8::", "/48", "/129"));
        Assert.Throws<SubnetException>(() => SplitLogic.SplitEqual6("192.168.0.0", "/48", "4"));
    }

    [Fact]
    public void Equal6_ReachesSlash128()
    {
        var r = SplitLogic.SplitEqual6("2001:db8::", "/126", "/128");
        Assert.Equal(4, r.Rows.Count);
        Assert.Equal("2001:db8::3/128", r.Rows[3].Subnet);
        Assert.Equal("1", r.Rows[3].Hosts);
    }

    [Fact]
    public void Csv_EscapesAndNeutralizesFormulas()
    {
        var rows = new[]
        {
            new SplitRow("=HYPERLINK(\"x\")", "5", "10.0.0.0/24", "255.255.255.0", "10.0.0.1", "10.0.0.254", "10.0.0.255", "254"),
            new SplitRow("a,b", "", "10.0.1.0/24", "255.255.255.0", "10.0.1.1", "10.0.1.254", "10.0.1.255", "254"),
        };
        var csv = SplitLogic.ToCsv(rows);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Name,Hosts needed,Subnet,Mask,First usable,Last usable,Broadcast,Usable hosts", lines[0]);
        Assert.StartsWith("\"'=HYPERLINK(\"\"x\"\")\",5,", lines[1]);
        Assert.StartsWith("\"a,b\",,10.0.1.0/24", lines[2]);
    }
}
