using System.Globalization;
using System.Numerics;
using System.Text;

namespace SubnetCalculator;

/// <summary>Một dòng kết quả chia subnet (mọi giá trị đã định dạng sẵn để hiển thị / xuất CSV).</summary>
public sealed record SplitRow(
    string Name, string Needed, string Subnet, string Mask,
    string First, string Last, string Broadcast, string Hosts);

public sealed record SplitResult(IReadOnlyList<SplitRow> Rows, string Summary);

/// <summary>Chia đều và VLSM cho IPv4, chia đều cho IPv6. Không phụ thuộc WPF.</summary>
public static class SplitLogic
{
    /// <summary>Giới hạn số mạng con trong một lần chia (2^12): chống treo giao diện / cạn bộ nhớ.</summary>
    public const int MaxRows = 4096;
    public const int MaxRequirementLines = 256;
    public const int MaxNameLength = 32;
    public const int MaxRequirementsTextLength = 16 * 1024;
    private const string Dash = "—";

    public static readonly string[] CsvHeader =
        { "Name", "Hosts needed", "Subnet", "Mask", "First usable", "Last usable", "Broadcast", "Usable hosts" };

    // ---------- tham số "chia thành": "4" (số mạng) hoặc "/26" (prefix mới) ----------
    private static int ParseTarget(string text, int prefix, int maxPrefix)
    {
        text = InputGuard.Normalize(text, ErrorField.Split);
        if (text.Length == 0)
            throw new SubnetException("Nhập số mạng con (vd: 4) hoặc prefix mới (vd: /26).", ErrorField.Split);

        bool isPrefix = text[0] == '/';
        var digits = isPrefix ? text[1..] : text;
        if (!InputGuard.AllDigits(digits) || digits.Length > 5)
            throw new SubnetException("Giá trị không hợp lệ. Ví dụ: 4 (chia thành 4 mạng) hoặc /26 (prefix mới).", ErrorField.Split);

        int n = int.Parse(digits, CultureInfo.InvariantCulture);
        int newPrefix;
        if (isPrefix)
        {
            newPrefix = n;
        }
        else
        {
            if (n < 2 || !BitOperations.IsPow2(n))
                throw new SubnetException(
                    $"Số mạng con phải là lũy thừa của 2 (2, 4, 8, 16…). Với {n} hãy dùng {(n < 2 ? 2 : (int)BitOperations.RoundUpToPowerOf2((uint)n))}, " +
                    "hoặc dùng VLSM nếu mỗi mạng cần kích thước khác nhau.", ErrorField.Split);
            newPrefix = prefix + BitOperations.Log2((uint)n);
        }

        if (newPrefix <= prefix || newPrefix > maxPrefix)
            throw new SubnetException(
                $"Prefix mới phải lớn hơn /{prefix} và không quá /{maxPrefix}.", ErrorField.Split);
        if (newPrefix - prefix > 12)
            throw new SubnetException(
                $"Tối đa {MaxRows:N0} mạng con mỗi lần chia (tức prefix mới không quá /{prefix + 12}).", ErrorField.Split);
        return newPrefix;
    }

    // ---------- IPv4 ----------
    private static SplitRow Row4(string name, string needed, uint net, int p)
    {
        uint mask = p == 0 ? 0u : 0xFFFFFFFFu << (32 - p);
        ulong total = 1UL << (32 - p);
        uint bcast = net | ~mask;
        uint first, last; ulong usable;
        if (p == 32)      { first = last = net; usable = 1; }
        else if (p == 31) { first = net; last = bcast; usable = 2; }
        else              { first = net + 1; last = bcast - 1; usable = total - 2; }

        return new SplitRow(name, needed, $"{SubnetLogic.Dot(net)}/{p}", SubnetLogic.Dot(mask),
            SubnetLogic.Dot(first), SubnetLogic.Dot(last),
            p < 31 ? SubnetLogic.Dot(bcast) : Dash,
            usable.ToString("N0", CultureInfo.InvariantCulture));
    }

    private static (uint Network, int Prefix, bool HadHostBits) ParseBase4(string ipText, string maskText)
    {
        (ipText, maskText) = InputGuard.SplitPrefix(ipText, maskText, "Subnet Mask");
        uint ip = SubnetLogic.ParseIp(ipText);
        int prefix = SubnetLogic.ParseMask(maskText);
        uint mask = prefix == 0 ? 0u : 0xFFFFFFFFu << (32 - prefix);
        return (ip & mask, prefix, (ip & ~mask) != 0);
    }

    /// <summary>Chia đều mạng IPv4 thành các mạng con bằng nhau.</summary>
    public static SplitResult SplitEqual4(string ipText, string maskText, string target)
    {
        var (network, prefix, hadHostBits) = ParseBase4(ipText, maskText);
        int newPrefix = ParseTarget(target, prefix, 32);

        int count = 1 << (newPrefix - prefix);
        ulong size = 1UL << (32 - newPrefix);
        var rows = new List<SplitRow>(count);
        for (int i = 0; i < count; i++)
            rows.Add(Row4($"#{i + 1}", "", (uint)(network + (ulong)i * size), newPrefix));

        return new SplitResult(rows,
            $"Mạng gốc {SubnetLogic.Dot(network)}/{prefix} → {count:N0} mạng /{newPrefix}" +
            (hadHostBits ? "  (đã đưa IP về địa chỉ mạng)" : ""));
    }

    /// <summary>VLSM: mạng lớn nhất cấp trước, xếp liền kề và căn đúng biên.</summary>
    public static SplitResult Vlsm4(string ipText, string maskText, string requirements)
    {
        var (network, prefix, hadHostBits) = ParseBase4(ipText, maskText);
        if (prefix > 30)
            throw new SubnetException("Mạng gốc cho VLSM phải có prefix từ /30 trở xuống (vd: /24).", ErrorField.Mask);

        var needs = ParseRequirements(requirements);

        var sized = needs
            .Select((n, i) => (n.Name, n.Hosts, Index: i, Bits: BitOperations.Log2((ulong)(n.Hosts + 1)) + 1)) // 2^Bits >= hosts + 2
            .OrderByDescending(x => x.Bits).ThenBy(x => x.Index)
            .ToList();

        ulong baseSize = 1UL << (32 - prefix);
        ulong cursor = 0;
        var rows = new List<SplitRow>(sized.Count);
        foreach (var x in sized)
        {
            ulong size = 1UL << x.Bits;
            if (cursor + size > baseSize)
                throw new SubnetException(
                    $"Không đủ địa chỉ: mạng \"{x.Name}\" cần khối {size:N0} địa chỉ (/{32 - x.Bits}) " +
                    $"nhưng mạng gốc /{prefix} chỉ còn {baseSize - cursor:N0}.", ErrorField.Requirements);
            rows.Add(Row4(x.Name, x.Hosts.ToString("N0", CultureInfo.InvariantCulture),
                (uint)(network + cursor), 32 - x.Bits));
            cursor += size;
        }

        double pct = cursor * 100.0 / baseSize;
        return new SplitResult(rows,
            $"Mạng gốc {SubnetLogic.Dot(network)}/{prefix}: đã cấp {cursor:N0} / {baseSize:N0} địa chỉ " +
            $"({pct.ToString("0.#", CultureInfo.InvariantCulture)}%), còn trống {baseSize - cursor:N0}" +
            (hadHostBits ? "  (đã đưa IP về địa chỉ mạng)" : ""));
    }

    /// <summary>Mỗi dòng: "Tên: số host" hoặc chỉ "số host". Dòng trống bị bỏ qua.</summary>
    private static List<(string Name, long Hosts)> ParseRequirements(string text)
    {
        text ??= "";
        if (text.Length > MaxRequirementsTextLength)
            throw new SubnetException("Danh sách nhu cầu quá dài.", ErrorField.Requirements);

        var result = new List<(string, long)>();
        int lineNo = 0;
        foreach (var raw in text.Split('\n'))
        {
            lineNo++;
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (result.Count >= MaxRequirementLines)
                throw new SubnetException($"Tối đa {MaxRequirementLines} mạng trong một lần tính VLSM.", ErrorField.Requirements);

            string name, num;
            int colon = line.LastIndexOf(':');
            if (colon >= 0) { name = line[..colon].Trim(); num = line[(colon + 1)..].Trim(); }
            else            { name = ""; num = line; }

            if (!InputGuard.AllDigits(num) || num.Length > 10)
                throw new SubnetException(
                    $"Dòng {lineNo}: số host không hợp lệ. Mẫu đúng: \"Phòng kế toán: 50\" hoặc chỉ \"50\".", ErrorField.Requirements);
            long hosts = long.Parse(num, CultureInfo.InvariantCulture);
            if (hosts < 1 || hosts > 2_147_483_646)
                throw new SubnetException($"Dòng {lineNo}: số host phải từ 1 đến 2.147.483.646.", ErrorField.Requirements);

            if (name.Length == 0) name = $"Mạng {result.Count + 1}";
            if (name.Length > MaxNameLength)
                throw new SubnetException($"Dòng {lineNo}: tên mạng tối đa {MaxNameLength} ký tự.", ErrorField.Requirements);
            if (name.Any(char.IsControl))
                throw new SubnetException($"Dòng {lineNo}: tên mạng chứa ký tự điều khiển.", ErrorField.Requirements);

            result.Add((name, hosts));
        }

        if (result.Count == 0)
            throw new SubnetException("Nhập ít nhất một dòng, vd: \"Phòng kế toán: 50\".", ErrorField.Requirements);
        return result;
    }

    // ---------- IPv6 ----------
    /// <summary>Chia đều mạng IPv6 (VLSM không áp dụng vì không đếm host trong IPv6).</summary>
    public static SplitResult SplitEqual6(string ipText, string prefixText, string target)
    {
        (ipText, prefixText) = InputGuard.SplitPrefix(ipText, prefixText, "Prefix Length");
        UInt128 ip = Ipv6Logic.ParseIp(ipText);
        int prefix = Ipv6Logic.ParsePrefix(prefixText);
        int newPrefix = ParseTarget(target, prefix, 128);

        UInt128 mask = prefix == 0 ? UInt128.Zero : UInt128.MaxValue << (128 - prefix);
        UInt128 network = ip & mask;
        int count = 1 << (newPrefix - prefix);
        UInt128 size = UInt128.One << (128 - newPrefix);

        var rows = new List<SplitRow>(count);
        for (int i = 0; i < count; i++)
        {
            UInt128 net = network + (UInt128)i * size;
            UInt128 last = net + (size - 1);
            rows.Add(new SplitRow($"#{i + 1}", "", $"{Ipv6Logic.Compressed(net)}/{newPrefix}", Dash,
                Ipv6Logic.Compressed(net), Ipv6Logic.Compressed(last), Dash,
                size.ToString("N0", CultureInfo.InvariantCulture)));
        }
        return new SplitResult(rows,
            $"Mạng gốc {Ipv6Logic.Compressed(network)}/{prefix} → {count:N0} mạng /{newPrefix}");
    }

    // ---------- CSV ----------
    /// <summary>CSV (RFC 4180). Ô bắt đầu bằng = + - @ bị vô hiệu hóa để Excel không chạy như công thức (CSV injection).</summary>
    public static string ToCsv(IEnumerable<SplitRow> rows)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(',', CsvHeader.Select(Csv))).Append("\r\n");
        foreach (var r in rows)
            sb.Append(string.Join(',', new[] { r.Name, r.Needed, r.Subnet, r.Mask, r.First, r.Last, r.Broadcast, r.Hosts }.Select(Csv)))
              .Append("\r\n");
        return sb.ToString();
    }

    private static string Csv(string s)
    {
        if (s.Length > 0 && "=+-@\t\r".Contains(s[0])) s = "'" + s;
        if (s.AsSpan().IndexOfAny(",\"\r\n") >= 0) s = "\"" + s.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        return s;
    }

    /// <summary>Dạng TSV để dán thẳng vào Excel.</summary>
    public static string ToTsv(IEnumerable<SplitRow> rows) =>
        string.Join(Environment.NewLine,
            new[] { string.Join('\t', CsvHeader) }.Concat(
                rows.Select(r => string.Join('\t', r.Name.Replace('\t', ' '), r.Needed, r.Subnet, r.Mask, r.First, r.Last, r.Broadcast, r.Hosts))));
}
