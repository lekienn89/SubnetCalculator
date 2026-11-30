using System.ComponentModel;

namespace SubnetCalculator;

/// <summary>Một dòng kết quả (nhãn + giá trị) bind vào giao diện.</summary>
public sealed class ResultRow : INotifyPropertyChanged
{
    /// <summary>Giá trị hiển thị khi chưa có kết quả.</summary>
    public const string Empty = "—";

    private static readonly PropertyChangedEventArgs ValueChangedArgs = new(nameof(Value));
    private string _value = Empty;

    public string Label { get; init; } = "";

    public string Value
    {
        get => _value;
        set
        {
            if (_value == value) return;          // tránh phát sự kiện thừa mỗi lần gõ phím khi đã trống
            _value = value;
            PropertyChanged?.Invoke(this, ValueChangedArgs);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
