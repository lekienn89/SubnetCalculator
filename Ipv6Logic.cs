using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Numerics;

namespace SubnetCalculator;

/// <summary>Kết quả IPv6: mảng giá trị khớp thứ tự với <see cref="Ipv6Logic.MainLabels"/> / <see cref="Ipv6Logic.ExtraLabels"/>.</summary>
public sealed record Ipv6Result(string[] Main, string[] Extra);

/// <summary>Logic tính toán IPv6 (128-bit, dùng UInt128 / BigInteger), không phụ thuộc WPF.</summary>
public static class Ipv6Logic
{
    public static readonly string[] MainLabels =
    {
        "Network Address", "Prefix Length", "First Usable Address", "Last Address",
        "Total Addresses", "Number of /64 Subnets", "Address Type", "Compressed Address",
    };

    public static readonly string[] ExtraLabels =
    {
        "Expanded Address", "Expanded Network", "Prefix Mask", "Interface Identifier",
        "Subnet-Router Anycast", "Reverse DNS Zone", "CIDR Notation",
    };

    // ---------- parse ----------
    public static UInt128 ParseIp(string text)
    {
        text = InputGuard.Normalize(text, ErrorField.Ip);
        if (text.Length == 0)
            throw new SubnetException("Vui lòng nhập địa chỉ IPv6 (vd: 2001:db8::1).", ErrorField.Ip);

        var zone = text.IndexOf('%');            // bỏ zone id của link-local (fe80::1%12)
        if (zone >= 0) text = text[..zone];

        if (!text.Contains(':'))
            throw new SubnetException(
                text.Contains('.')
                    ? "Đây là địa chỉ IPv4. Hãy chuyển sang chế độ IPv4 ở góc trên bên phải."
                    : "Địa chỉ IPv6 không hợp lệ. Ví dụ đúng: 2001:db8::1",
                ErrorField.Ip);

        if (!IPAddress.TryParse(text, out var ip) || ip.AddressFamily != AddressFamily.InterNetworkV6)
            throw new SubnetException(
                "Địa chỉ IPv6 không hợp lệ. Mỗi nhóm tối đa 4 ký tự hex (0-9, a-f), chỉ dùng \"::\" một lần.",
                ErrorField.Ip);

        Span<byte> bytes = stackalloc byte[16];
        if (!ip.TryWriteBytes(bytes, out int written) || written != 16)
            throw new SubnetException("Địa chỉ IPv6 không hợp lệ.", ErrorField.Ip);
        return BinaryPrimitives.ReadUInt128BigEndian(bytes);
    }

    /// <summary>Nhận "/64" hoặc "64" → 0-128.</summary>
    public static int ParsePrefix(string text)
    {
        text = InputGuard.Normalize(text, ErrorField.Mask);
        if (text.Length == 0)
            throw new SubnetException("Vui lòng nhập Prefix length (vd: /64).", ErrorField.Mask);

        if (text.Contains('.') || text.Contains(':'))
            throw new SubnetException("IPv6 dùng prefix length (vd: /64), không dùng subnet mask dạng địa chỉ.", ErrorField.Mask);

        var digits = text.StartsWith('/') ? text[1..] : text;
        if (!InputGuard.AllDigits(digits) || digits.Length > 3 || int.Parse(digits, CultureInfo.InvariantCulture) > 128)
            throw new SubnetException("Prefix length phải là số trong khoảng /0 - /128.", ErrorField.Mask);

        return int.Parse(digits, CultureInfo.InvariantCulture);
    }

    // ---------- format ----------
    /// <summary>Dạng rút gọn (RFC 5952) do .NET sinh ra.</summary>
    internal static string Compressed(UInt128 v)
    {
        Span<byte> bytes = stackalloc byte[16];
        BinaryPrimitives.WriteUInt128BigEndian(bytes, v);
        return new IPAddress(bytes).ToString();
    }

    /// <summary>32 ký tự hex thường, không dấu ':'.</summary>
    private static string Hex32(UInt128 v) => v.ToString("x32", CultureInfo.InvariantCulture);

    /// <summary>Chèn ':' sau mỗi 4 ký tự hex.</summary>
    private static string Colonize(string hex) =>
        string.Join(':', hex.Chunk(4).Select(c => new string(c)));

    private static string Expanded(UInt128 v) => Colonize(Hex32(v));

    private static string AddressType(UInt128 ip)
    {
        ushort top = (ushort)(ip >> 112);
        if (ip == UInt128.Zero) return "Unspecified (::)";
        if (ip == UInt128.One) return "Loopback (::1)";
        if ((ip >> 32) == 0xFFFFu) return "IPv4-mapped (::ffff:0:0/96)";
        if ((ip >> 32) == ((UInt128)0x0064FF9BUL << 64)) return "NAT64 Well-Known Prefix (64:ff9b::/96)";
        if ((ip >> 64) == 0x0100000000000000UL) return "Discard-Only (100::/64)";
        if ((top >> 8) == 0xFF) return "Multicast (ff00::/8)";
        if ((top & 0xFFC0) == 0xFE80) return "Link-local Unicast (fe80::/10)";
        if ((top & 0xFE00) == 0xFC00) return "Unique Local - Private (fc00::/7)";
        if ((ip >> 96) == 0x20010DB8u) return "Documentation (2001:db8::/32)";
        if ((ip >> 96) == 0x20010000u) return "Teredo (2001::/32)";
        if (top == 0x2002) return "6to4 (2002::/16)";
        if ((top & 0xE000) == 0x2000) return "Global Unicast - Public (2000::/3)";
        return "Reserved / Unassigned";
    }

    // ---------- calculate ----------
    public static Ipv6Result Calculate(string ipText, string prefixText)
    {
        (ipText, prefixText) = InputGuard.SplitPrefix(ipText, prefixText, "Prefix Length");

        UInt128 ip = ParseIp(ipText);
        int prefix = ParsePrefix(prefixText);

        UInt128 mask = prefix == 0 ? UInt128.Zero : UInt128.MaxValue << (128 - prefix);   // shift 128 sẽ bị quấn vòng nên xử lý riêng
        UInt128 net = ip & mask;
        UInt128 last = net | ~mask;

        int hostBits = 128 - prefix;
        var total = BigInteger.Pow(2, hostBits);
        var inv = CultureInfo.InvariantCulture;

        string subnets64 = prefix <= 64
            ? BigInteger.Pow(2, 64 - prefix).ToString("N0", inv) + $" (2^{64 - prefix})"
            : "n/a (prefix dài hơn /64)";

        int nibbles = prefix / 4;
        var netHex = Hex32(net);
        string reverse = nibbles == 0
            ? "ip6.arpa"
            : string.Join('.', Enumerable.Reverse(netHex[..nibbles])) + ".ip6.arpa"
              + (prefix % 4 != 0 ? $"  (làm tròn xuống /{nibbles * 4})" : "");

        // IPv6 không có broadcast. Địa chỉ đầu (interface ID = 0) là Subnet-Router anycast (RFC 4291 §2.6.1)
        // nên không gán cho máy; riêng /127 (RFC 6164) và /128 thì cả hai/duy nhất địa chỉ đều dùng được.
        bool anycastReserved = prefix <= 126;
        UInt128 firstUsable = anycastReserved ? net + UInt128.One : net;

        var main = new[]
        {
            Compressed(net),
            "/" + prefix,
            Compressed(firstUsable),
            Compressed(last),
            total.ToString("N0", inv) + $" (2^{hostBits})",
            subnets64,
            AddressType(ip),
            Compressed(ip),
        };

        var extra = new[]
        {
            Expanded(ip),
            Expanded(net),
            Compressed(mask),
            Colonize(Hex32(ip)[16..]),                                     // Interface Identifier: 64 bit thấp
            anycastReserved ? Compressed(net) + "  (không gán cho máy)" : "n/a (/127, /128 - RFC 6164)",
            reverse,
            Compressed(net) + "/" + prefix,
        };

        return new Ipv6Result(main, extra);
    }
}
