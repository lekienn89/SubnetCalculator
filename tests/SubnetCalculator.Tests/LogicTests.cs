using SubnetCalculator;
using Xunit;

// Giá trị kỳ vọng được sinh độc lập bằng module `ipaddress` của Python (không lấy từ chính mã đang test).
namespace SubnetCalculator.Tests;

public class Ipv4Tests
{
    [Theory]
    //   ip              mask               network          broadcast               first            last             total         usable
    [InlineData("192.168.1.10", "255.255.255.0",   "192.168.1.0",  "192.168.1.255",        "192.168.1.1",   "192.168.1.254", "256",           "254")]
    [InlineData("192.168.1.10", "/24",             "192.168.1.0",  "192.168.1.255",        "192.168.1.1",   "192.168.1.254", "256",           "254")]
    [InlineData("192.168.1.10", "24",              "192.168.1.0",  "192.168.1.255",        "192.168.1.1",   "192.168.1.254", "256",           "254")]
    [InlineData("10.1.2.3",     "/8",              "10.0.0.0",     "10.255.255.255",       "10.0.0.1",      "10.255.255.254","16,777,216",    "16,777,214")]
    [InlineData("172.16.5.4",   "20",              "172.16.0.0",   "172.16.15.255",        "172.16.0.1",    "172.16.15.254", "4,096",         "4,094")]
    [InlineData("192.168.1.77", "/26",             "192.168.1.64", "192.168.1.127",        "192.168.1.65",  "192.168.1.126", "64",            "62")]
    [InlineData("200.1.1.1",    "/30",             "200.1.1.0",    "200.1.1.3",            "200.1.1.1",     "200.1.1.2",     "4",             "2")]
    [InlineData("192.168.1.1",  "/31",             "192.168.1.0",  "192.168.1.1 (n/a)",    "192.168.1.0",   "192.168.1.1",   "2",             "2")]
    [InlineData("8.8.8.8",      "/32",             "8.8.8.8",      "8.8.8.8 (n/a)",        "8.8.8.8",       "8.8.8.8",       "1",             "1")]
    [InlineData("0.0.0.0",      "/0",              "0.0.0.0",      "255.255.255.255",      "0.0.0.1",       "255.255.255.254","4,294,967,296","4,294,967,294")]
    public void Calculate_MatchesOracle(string ip, string mask, string net, string bcast, string first, string last, string total, string usable)
    {
        var r = SubnetLogic.Calculate(ip, mask);
        Assert.Equal(net, r.Network);
        Assert.Equal(bcast, r.Broadcast);
        Assert.Equal(first, r.First);
        Assert.Equal(last, r.Last);
        Assert.Equal(total, r.Total);
        Assert.Equal(usable, r.Usable);
    }

    [Fact]
    public void Calculate_MaskAndWildcardForms()
    {
        var r = SubnetLogic.Calculate("172.16.5.4", "20");
        Assert.Equal("255.255.240.0", r.MaskDec);
        Assert.Equal("0.0.15.255", r.Wildcard);
        Assert.Equal("11111111.11111111.11110000.00000000", r.MaskBin);
        Assert.Equal("/20", r.Cidr);
        Assert.Equal("10101100.00010000.00000101.00000100", r.IpBin);
    }

    [Fact]
    public void Calculate_AcceptsPrefixInIpBox()
    {
        var r = SubnetLogic.Calculate("192.168.1.77/26", "");
        Assert.Equal("192.168.1.64", r.Network);
    }

    [Theory]
    [InlineData("10.0.0.1", "A")]
    [InlineData("172.16.0.1", "B")]
    [InlineData("192.168.0.1", "C")]
    [InlineData("224.0.0.1", "D (Multicast)")]
    [InlineData("250.0.0.1", "E (Reserved)")]
    public void IpClass_Boundaries(string ip, string expected) =>
        Assert.Equal(expected, SubnetLogic.Calculate(ip, "/32").IpClass);

    [Theory]
    [InlineData("8.8.8.8", "Public")]
    [InlineData("10.1.1.1", "Private (RFC 1918)")]
    [InlineData("172.31.255.255", "Private (RFC 1918)")]
    [InlineData("172.32.0.1", "Public")]
    [InlineData("192.168.50.1", "Private (RFC 1918)")]
    [InlineData("100.64.1.1", "Shared Address Space")]
    [InlineData("100.128.0.1", "Public")]
    [InlineData("127.0.0.1", "Loopback")]
    [InlineData("169.254.1.1", "Link-local")]
    [InlineData("0.1.2.3", "This Network")]
    [InlineData("198.19.255.255", "Benchmarking")]
    [InlineData("198.20.0.1", "Public")]
    [InlineData("203.0.113.5", "Documentation")]
    [InlineData("224.0.0.1", "Multicast")]
    [InlineData("240.0.0.1", "Reserved")]
    [InlineData("255.255.255.255", "Limited Broadcast")]
    public void IpType_Classification(string ip, string expectedContains) =>
        Assert.Contains(expectedContains, SubnetLogic.Calculate(ip, "/32").IpType);

    [Theory]
    [InlineData("256.1.1.1", "/24", ErrorField.Ip, "0-255")]
    [InlineData("1.2.3", "/24", ErrorField.Ip, "không hợp lệ")]
    [InlineData("a.b.c.d", "/8", ErrorField.Ip, "không hợp lệ")]
    [InlineData("192.168.001.1", "/24", ErrorField.Ip, "số 0 đứng đầu")]
    [InlineData("2001:db8::1", "/24", ErrorField.Ip, "IPv6")]
    [InlineData("١٢٣.1.1.1", "/24", ErrorField.Ip, "không hợp lệ")]     // chữ số Ả Rập-Ấn Độ phải bị từ chối
    [InlineData("1.1.1.1", "255.0.255.0", ErrorField.Mask, "liên tiếp")]
    [InlineData("1.1.1.1", "/33", ErrorField.Mask, "/0 - /32")]
    [InlineData("1.1.1.1", "", ErrorField.Mask, "Vui lòng")]
    [InlineData("1.1.1.1", "0.0.0.255", ErrorField.Mask, "wildcard")]
    [InlineData("1.1.1.1/24", "255.255.255.0", ErrorField.Ip, "Subnet Mask")]
    [InlineData("1.1.1.1", "255.255.255.000", ErrorField.Mask, "số 0 đứng đầu")]
    [InlineData("1.1.1.1", "255.255.255.256", ErrorField.Mask, "không hợp lệ")]
    [InlineData("1.1.1.1", "/-1", ErrorField.Mask, "không hợp lệ")]
    [InlineData("1.1.1.1", "/", ErrorField.Mask, "không hợp lệ")]
    public void Calculate_RejectsBadInput(string ip, string mask, ErrorField field, string messagePart)
    {
        var ex = Assert.Throws<SubnetException>(() => SubnetLogic.Calculate(ip, mask));
        Assert.Equal(field, ex.Field);
        Assert.Contains(messagePart, ex.Message);
    }

    [Fact]
    public void WildcardHint_SuggestsEquivalentMask()
    {
        var ex = Assert.Throws<SubnetException>(() => SubnetLogic.ParseMask("0.0.0.255"));
        Assert.Contains("255.255.255.0", ex.Message);
        Assert.Contains("/24", ex.Message);
    }

    [Fact]
    public void Calculate_RejectsOversizedInput()
    {
        var huge = new string('1', 5000);
        var ex = Assert.Throws<SubnetException>(() => SubnetLogic.Calculate(huge, "/24"));
        Assert.Contains("quá dài", ex.Message);
        Assert.Throws<SubnetException>(() => SubnetLogic.Calculate("1.1.1.1", huge));
    }
}

public class SharedTests
{
    [Fact]
    public void Ipv4_LabelsAndValuesStayInSync()
    {
        var r = SubnetLogic.Calculate("10.0.0.1", "/8");
        Assert.Equal(SubnetLogic.MainLabels.Length, r.MainValues.Length);
        Assert.Equal(SubnetLogic.ExtraLabels.Length, r.ExtraValues.Length);
        Assert.Equal("10.0.0.0", r.MainValues[0]);      // Network Address đứng đầu
        Assert.Equal("255.0.0.0", r.ExtraValues[0]);    // Subnet Mask (Decimal) đứng đầu
    }

    [Theory]
    [InlineData("1.2.3.4/24", "", "1.2.3.4", "24")]
    [InlineData("  1.2.3.4 ", "/24", "1.2.3.4", "/24")]
    [InlineData("1.2.3.4", "", "1.2.3.4", "")]
    [InlineData("::1/128", "  ", "::1", "128")]
    public void SplitPrefix_Cases(string ip, string prefix, string expectedIp, string expectedPrefix)
    {
        var (a, p) = InputGuard.SplitPrefix(ip, prefix, "X");
        Assert.Equal(expectedIp, a);
        Assert.Equal(expectedPrefix, p);
    }

    [Fact]
    public void SplitPrefix_ConflictThrows() =>
        Assert.Throws<SubnetException>(() => InputGuard.SplitPrefix("1.2.3.4/24", "/16", "Subnet Mask"));

    [Theory]
    [InlineData("123", true)]
    [InlineData("", false)]
    [InlineData("12a", false)]
    [InlineData("\u0661\u0662", false)]      // chữ số Ả Rập-Ấn Độ
    [InlineData("\uFF11\uFF12", false)]      // chữ số full-width
    public void AllDigits_AsciiOnly(string s, bool expected) => Assert.Equal(expected, InputGuard.AllDigits(s));

    [Fact]
    public void ResultRow_RaisesPropertyChangedOnlyOnRealChange()
    {
        var row = new ResultRow { Label = "x" };
        int count = 0;
        row.PropertyChanged += (_, _) => count++;

        row.Value = ResultRow.Empty;       // không đổi
        Assert.Equal(0, count);
        row.Value = "1.2.3.4";             // đổi
        Assert.Equal(1, count);
        row.Value = "1.2.3.4";             // không đổi
        Assert.Equal(1, count);
    }
}

public class Ipv6Tests
{
    // Main[]: 0 Network | 1 Prefix | 2 First Usable | 3 Last | 4 Total | 5 /64 subnets | 6 Type | 7 Compressed
    // Extra[]: 0 Expanded | 1 Expanded Network | 2 Prefix Mask | 3 Interface ID | 4 Anycast | 5 Reverse DNS | 6 CIDR

    [Theory]
    [InlineData("2001:db8:abcd:12::1", "/64", "2001:db8:abcd:12::", "2001:db8:abcd:12::1", "2001:db8:abcd:12:ffff:ffff:ffff:ffff", "18,446,744,073,709,551,616 (2^64)", "ffff:ffff:ffff:ffff::")]
    [InlineData("fe80::1", "/10", "fe80::", "fe80::1", "febf:ffff:ffff:ffff:ffff:ffff:ffff:ffff", "332,306,998,946,228,968,225,951,765,070,086,144 (2^118)", "ffc0::")]
    [InlineData("::1", "128", "::1", "::1", "::1", "1 (2^0)", "ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff")]
    [InlineData("2001:db8::", "/0", "::", "::1", "ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff", "340,282,366,920,938,463,463,374,607,431,768,211,456 (2^128)", "::")]
    [InlineData("fd00:1234:5678::5", "/48", "fd00:1234:5678::", "fd00:1234:5678::1", "fd00:1234:5678:ffff:ffff:ffff:ffff:ffff", "1,208,925,819,614,629,174,706,176 (2^80)", "ffff:ffff:ffff::")]
    [InlineData("2001:db8:1:2:3:4:5:6", "/127", "2001:db8:1:2:3:4:5:6", "2001:db8:1:2:3:4:5:6", "2001:db8:1:2:3:4:5:7", "2 (2^1)", "ffff:ffff:ffff:ffff:ffff:ffff:ffff:fffe")]
    public void Calculate_MatchesOracle(string ip, string prefix, string net, string firstUsable, string last, string total, string mask)
    {
        var r = Ipv6Logic.Calculate(ip, prefix);
        Assert.Equal(net, r.Main[0]);
        Assert.Equal(firstUsable, r.Main[2]);
        Assert.Equal(last, r.Main[3]);
        Assert.Equal(total, r.Main[4]);
        Assert.Equal(mask, r.Extra[2]);
        Assert.Equal(Ipv6Logic.MainLabels.Length, r.Main.Length);
        Assert.Equal(Ipv6Logic.ExtraLabels.Length, r.Extra.Length);
    }

    [Fact]
    public void Calculate_ExpandedAndInterfaceId()
    {
        var r = Ipv6Logic.Calculate("2001:db8:abcd:12::1", "/64");
        Assert.Equal("2001:0db8:abcd:0012:0000:0000:0000:0001", r.Extra[0]);
        Assert.Equal("2001:0db8:abcd:0012:0000:0000:0000:0000", r.Extra[1]);
        Assert.Equal("0000:0000:0000:0001", r.Extra[3]);
        Assert.Equal("1 (2^0)", r.Main[5]);
    }

    [Fact]
    public void Calculate_Subnet64Count()
    {
        Assert.Equal("65,536 (2^16)", Ipv6Logic.Calculate("fd00:1234:5678::5", "/48").Main[5]);
        Assert.StartsWith("n/a", Ipv6Logic.Calculate("2001:db8::1", "/80").Main[5]);
    }

    [Fact]
    public void Calculate_SubnetRouterAnycastIsNotUsable()
    {
        var r = Ipv6Logic.Calculate("2001:db8::1", "/64");
        Assert.NotEqual(r.Main[0], r.Main[2]);                   // first usable != network address
        Assert.Contains("2001:db8::", r.Extra[4]);
        Assert.StartsWith("n/a", Ipv6Logic.Calculate("2001:db8::1", "/127").Extra[4]);   // RFC 6164
    }

    [Fact]
    public void Calculate_ReverseDnsZone()
    {
        Assert.Equal("8.b.d.0.1.0.0.2.ip6.arpa", Ipv6Logic.Calculate("2001:db8::", "/32").Extra[5]);
        Assert.Equal("ip6.arpa", Ipv6Logic.Calculate("2001:db8::", "/0").Extra[5]);
        Assert.Contains("làm tròn", Ipv6Logic.Calculate("2001:db8::", "/30").Extra[5]);
        Assert.Equal("2001:db8::/32", Ipv6Logic.Calculate("2001:db8::", "/32").Extra[6]);
    }

    [Fact]
    public void Calculate_AcceptsAlternativeNotations()
    {
        var a = Ipv6Logic.Calculate("2001:db8::1/64", "");
        var b = Ipv6Logic.Calculate("2001:0DB8:0:0:0:0:0:1", "64");
        var c = Ipv6Logic.Calculate("2001:db8::1%12", "/64");          // zone id bị bỏ qua
        Assert.Equal(a.Main, b.Main);
        Assert.Equal(a.Main, c.Main);
    }

    [Theory]
    [InlineData("::", "Unspecified")]
    [InlineData("::1", "Loopback")]
    [InlineData("::ffff:192.0.2.1", "IPv4-mapped")]
    [InlineData("ff02::1", "Multicast")]
    [InlineData("fe80::1", "Link-local")]
    [InlineData("fc00::1", "Unique Local")]
    [InlineData("fd12:3456::1", "Unique Local")]
    [InlineData("2001:db8::1", "Documentation")]
    [InlineData("2002::1", "6to4")]
    [InlineData("2001::1", "Teredo")]
    [InlineData("2606:4700::1111", "Global Unicast")]
    [InlineData("64:ff9b::808:808", "NAT64")]
    [InlineData("100::1", "Discard")]
    [InlineData("4000::1", "Reserved")]
    public void AddressType_Classification(string ip, string expectedContains) =>
        Assert.Contains(expectedContains, Ipv6Logic.Calculate(ip, "/128").Main[6]);

    [Theory]
    [InlineData("2001:db8::1::2", "/64", ErrorField.Ip)]
    [InlineData("2001:db8::g", "/64", ErrorField.Ip)]
    [InlineData("12345::1", "/64", ErrorField.Ip)]
    [InlineData("192.168.1.1", "/64", ErrorField.Ip)]
    [InlineData("", "/64", ErrorField.Ip)]
    [InlineData("2001:db8::1", "/129", ErrorField.Mask)]
    [InlineData("2001:db8::1", "255.255.255.0", ErrorField.Mask)]
    [InlineData("2001:db8::1", "ffff::", ErrorField.Mask)]
    [InlineData("2001:db8::1", "", ErrorField.Mask)]
    [InlineData("2001:db8::1/64", "/64", ErrorField.Ip)]
    public void Calculate_RejectsBadInput(string ip, string prefix, ErrorField field)
    {
        var ex = Assert.Throws<SubnetException>(() => Ipv6Logic.Calculate(ip, prefix));
        Assert.Equal(field, ex.Field);
    }

    [Fact]
    public void Calculate_Ipv4InIpv6Mode_HintsToSwitch()
    {
        var ex = Assert.Throws<SubnetException>(() => Ipv6Logic.Calculate("192.168.1.1", "/64"));
        Assert.Contains("IPv4", ex.Message);
    }

    [Fact]
    public void Calculate_RejectsOversizedInput()
    {
        var huge = new string('a', 5000);
        Assert.Throws<SubnetException>(() => Ipv6Logic.Calculate(huge, "/64"));
        Assert.Throws<SubnetException>(() => Ipv6Logic.Calculate("::1", huge));
    }
}
