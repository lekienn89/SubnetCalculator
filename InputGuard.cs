namespace SubnetCalculator;

/// <summary>Kiểm tra / chuẩn hóa dữ liệu nhập dùng chung cho IPv4 và IPv6.</summary>
internal static class InputGuard
{
    /// <summary>Giới hạn độ dài dữ liệu nhập (chống dán chuỗi quá lớn); IPv6 dài nhất ~45 ký tự + zone id.</summary>
    public const int MaxInputLength = 64;

    /// <summary>Cắt khoảng trắng và từ chối chuỗi quá dài.</summary>
    public static string Normalize(string? text, ErrorField field)
    {
        text = (text ?? "").Trim();
        if (text.Length > MaxInputLength)
            throw new SubnetException($"Dữ liệu nhập quá dài (tối đa {MaxInputLength} ký tự).", field);
        return text;
    }

    /// <summary>Chỉ chấp nhận chữ số ASCII 0-9 (không nhận chữ số Unicode như "١٢٣").</summary>
    public static bool AllDigits(string s)
    {
        if (s.Length == 0) return false;
        foreach (var c in s)
            if (c < '0' || c > '9') return false;
        return true;
    }

    /// <summary>
    /// Cho phép nhập "địa chỉ/prefix" ngay ở ô địa chỉ khi ô prefix để trống.
    /// Nếu cả hai cùng có dữ liệu thì báo lỗi rõ ràng thay vì đoán ý người dùng.
    /// </summary>
    public static (string Address, string Prefix) SplitPrefix(string address, string prefix, string prefixBoxName)
    {
        address = address.Trim();
        int slash = address.IndexOf('/');
        if (slash < 0) return (address, prefix);

        if (!string.IsNullOrWhiteSpace(prefix))
            throw new SubnetException(
                $"Ô địa chỉ đã có \"/prefix\" nhưng ô {prefixBoxName} cũng có dữ liệu. " +
                $"Hãy bỏ phần \"/…\" ở ô địa chỉ hoặc để trống ô {prefixBoxName}.",
                ErrorField.Ip);

        return (address[..slash], address[(slash + 1)..]);
    }
}
