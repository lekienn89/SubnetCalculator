using System.Globalization;
using System.Numerics;

namespace SubnetCalculator;

/// <summary>Trường dữ liệu gây lỗi, để giao diện tô đỏ đúng ô.</summary>
public enum ErrorField { Ip, Mask, Split, Requirements }

/// <summary>Lỗi dữ liệu đầu vào; Message hiển thị thẳng cho người dùng.</summary>
public sealed class SubnetException : Exception
{
    public ErrorField Field { get; }
    public SubnetException(string message, ErrorField field) : base(message) { Field = field; }
}

public sealed record SubnetResult(
    string Network, string Broadcast, string First, string Last,
    string Total, string Usable, string IpClass, string MaskBin,
    string MaskDec, string Cidr, string Wildcard, string IpBin, string IpType)
{
    /// <summary>Giá trị khớp thứ tự với <see cref="SubnetLogic.MainLabels"/>.</summary>
    public string[] MainValues => new[] { Network, Broadcast, First, Last, Total, Usable, IpClass, MaskBin };

    /// <summary>Giá trị khớp thứ tự với <see cref="SubnetLogic.ExtraLabels"/>.</summary>
    public string[] ExtraValues => new[] { MaskDec, Cidr, Wildcard, IpBin, IpType };
}

/// <summary>Logic tính toán IPv4, không phụ thuộc WPF.</summary>
public static class SubnetLogic
{
    public static readonly string[] MainLabels =
    {
        "Network Address", "Broadcast Address", "First Usable Host", "Last Usable Host",
        "Total Number of Hosts", "Number of Usable Hosts", "IP Class", "Binary Subnet Mask",
    };

    public static readonly string[] ExtraLabels =
    {
        "Subnet Mask (Decimal)", "CIDR Notation", "Wildcard Mask", "Binary IP Address", "IP Type",
    };

    // ---------- parse ----------
    private enum QuadError { None, Format, Octet, LeadingZero }

    /// <summary>Parse "a.b.c.d" chặt chẽ: đúng 4 octet, chỉ chữ số ASCII, 0-255, không số 0 đứng đầu (tránh mơ hồ bát phân).</summary>
    private static QuadError TryParseQuad(string text, out uint value)
    {
        value = 0;
        var parts = text.Split('.');
        if (parts.Length != 4) return QuadError.Format;
        foreach (var p in parts)
            if (!InputGuard.AllDigits(p)) return QuadError.Format;

        foreach (var p in parts)
        {
            if (p.Length > 3 || int.Parse(p, CultureInfo.InvariantCulture) > 255) return QuadError.Octet;
            if (p.Length > 1 && p[0] == '0') return QuadError.LeadingZero;
            value = (value << 8) | uint.Parse(p, CultureInfo.InvariantCulture);
        }
        return QuadError.None;
    }

    public static uint ParseIp(string text)
    {
        text = InputGuard.Normalize(text, ErrorField.Ip);
        if (text.Contains(':'))
            throw new SubnetException("Đây có vẻ là địa chỉ IPv6. Hãy chuyển sang chế độ IPv6 ở góc trên bên phải.", ErrorField.Ip);

        return TryParseQuad(text, out var value) switch
        {
            QuadError.None => value,
            QuadError.Octet => throw new SubnetException("Mỗi octet của IP phải nằm trong khoảng 0-255.", ErrorField.Ip),
            QuadError.LeadingZero => throw new SubnetException("Không dùng số 0 đứng đầu trong octet (vd: viết 1 thay vì 001).", ErrorField.Ip),
            _ => throw new SubnetException("Địa chỉ IP không hợp lệ. Ví dụ đúng: 192.168.1.10", ErrorField.Ip),
        };
    }

    /// <summary>Nhận "255.255.255.0", "/24" hoặc "24" → prefix length 0-32.</summary>
    public static int ParseMask(string text)
    {
        text = InputGuard.Normalize(text, ErrorField.Mask);
        if (text.Length == 0)
            throw new SubnetException("Vui lòng nhập Subnet Mask (vd: 255.255.255.0 hoặc /24).", ErrorField.Mask);

        var cidr = text.StartsWith('/') ? text[1..] : text;
        if (InputGuard.AllDigits(cidr))
        {
            if (cidr.Length > 2 || int.Parse(cidr, CultureInfo.InvariantCulture) > 32)
                throw new SubnetException("CIDR phải nằm trong khoảng /0 - /32.", ErrorField.Mask);
            return int.Parse(cidr, CultureInfo.InvariantCulture);
        }

        var quad = TryParseQuad(text, out uint v);
        if (quad == QuadError.LeadingZero)
            throw new SubnetException("Subnet Mask không dùng số 0 đứng đầu trong octet (vd: viết 0 thay vì 000).", ErrorField.Mask);
        if (quad != QuadError.None)
            throw new SubnetException("Subnet Mask không hợp lệ. Ví dụ: 255.255.255.0 hoặc /24", ErrorField.Mask);

        uint inv = ~v;                       // mask hợp lệ: các bit 1 liên tiếp ⇔ ~mask = 0...01...1
        if ((inv & (inv + 1)) != 0)
        {
            // Dạng 0...01...1 là wildcard mask (kiểu Cisco ACL): gợi ý subnet mask tương ứng
            if ((v & (v + 1)) == 0)
                throw new SubnetException(
                    $"Đây là wildcard mask. Subnet Mask tương ứng là {Dot(inv)} (/{BitOperations.PopCount(inv)}).",
                    ErrorField.Mask);
            throw new SubnetException("Subnet Mask không hợp lệ: các bit 1 phải liên tiếp (vd 255.255.254.0).", ErrorField.Mask);
        }
        return BitOperations.PopCount(v);
    }

    // ---------- format / classify ----------
    public static string IpClass(uint ip)
    {
        uint first = ip >> 24;
        if (first < 128) return "A";
        if (first < 192) return "B";
        if (first < 224) return "C";
        if (first < 240) return "D (Multicast)";
        return "E (Reserved)";
    }

    internal static string Dot(uint v) =>
        $"{v >> 24}.{(v >> 16) & 255}.{(v >> 8) & 255}.{v & 255}";

    private static string Bin(uint v) =>
        string.Join('.', Shifts.Select(s => Convert.ToString((v >> s) & 255, 2).PadLeft(8, '0')));

    private static readonly int[] Shifts = { 24, 16, 8, 0 };

    /// <summary>Phân loại theo IANA IPv4 Special-Purpose Address Registry (các dải thường gặp).</summary>
    private static string IpType(uint ip)
    {
        static bool In(uint addr, uint net, int prefix) => (addr >> (32 - prefix)) == (net >> (32 - prefix));
        static uint A(uint a, uint b, uint c, uint d) => (a << 24) | (b << 16) | (c << 8) | d;

        if (ip == 0xFFFFFFFFu)                 return "Limited Broadcast (255.255.255.255)";
        if (In(ip, A(0, 0, 0, 0), 8))          return "This Network (0.0.0.0/8)";
        if (In(ip, A(10, 0, 0, 0), 8) || In(ip, A(172, 16, 0, 0), 12) || In(ip, A(192, 168, 0, 0), 16))
                                               return "Private (RFC 1918)";
        if (In(ip, A(100, 64, 0, 0), 10))      return "Shared Address Space - CGNAT (100.64.0.0/10)";
        if (In(ip, A(127, 0, 0, 0), 8))        return "Loopback (127.0.0.0/8)";
        if (In(ip, A(169, 254, 0, 0), 16))     return "Link-local (169.254.0.0/16)";
        if (In(ip, A(192, 0, 0, 0), 24))       return "IETF Protocol Assignments (192.0.0.0/24)";
        if (In(ip, A(192, 0, 2, 0), 24) || In(ip, A(198, 51, 100, 0), 24) || In(ip, A(203, 0, 113, 0), 24))
                                               return "Documentation (TEST-NET)";
        if (In(ip, A(198, 18, 0, 0), 15))      return "Benchmarking (198.18.0.0/15)";
        if (In(ip, A(224, 0, 0, 0), 4))        return "Multicast (224.0.0.0/4)";
        if (In(ip, A(240, 0, 0, 0), 4))        return "Reserved - Class E (240.0.0.0/4)";
        return "Public";
    }

    // ---------- calculate ----------
    public static SubnetResult Calculate(string ipText, string maskText)
    {
        (ipText, maskText) = InputGuard.SplitPrefix(ipText, maskText, "Subnet Mask");

        uint ip = ParseIp(ipText);
        int prefix = ParseMask(maskText);

        uint mask = prefix == 0 ? 0u : 0xFFFFFFFFu << (32 - prefix);
        uint net = ip & mask;
        uint bcast = net | ~mask;
        ulong total = 1UL << (32 - prefix);

        ulong usable; uint first, last;
        if (prefix == 32)      { usable = 1; first = last = net; }                 // host route
        else if (prefix == 31) { usable = 2; first = net; last = bcast; }          // RFC 3021
        else                   { usable = total - 2; first = net + 1; last = bcast - 1; }

        var fmt = CultureInfo.InvariantCulture;
        return new SubnetResult(
            Network: Dot(net),
            Broadcast: prefix < 31 ? Dot(bcast) : Dot(bcast) + " (n/a)",
            First: Dot(first),
            Last: Dot(last),
            Total: total.ToString("N0", fmt),
            Usable: usable.ToString("N0", fmt),
            IpClass: IpClass(ip),
            MaskBin: Bin(mask),
            MaskDec: Dot(mask),
            Cidr: "/" + prefix,
            Wildcard: Dot(~mask),
            IpBin: Bin(ip),
            IpType: IpType(ip));
    }
}
