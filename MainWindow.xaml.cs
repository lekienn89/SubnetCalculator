using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace SubnetCalculator;

public partial class MainWindow : Window
{
    private const string Empty = ResultRow.Empty;

    private enum IpMode { V4, V6 }

    private readonly ObservableCollection<ResultRow> _main = new();
    private readonly ObservableCollection<ResultRow> _extra = new();
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private IpMode _mode = IpMode.V4;
    private bool _initializing = true;
    private IntPtr _lastMonitor = IntPtr.Zero;

    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SubnetCalculator", "mode.txt");

    public MainWindow()
    {
        InitializeComponent();
        MainList.ItemsSource = _main;
        ExtraList.ItemsSource = _extra;

        // Nhớ chế độ lần dùng trước (mặc định IPv4)
        var mode = LoadMode();
        (mode == IpMode.V6 ? Ipv6Radio : Ipv4Radio).IsChecked = true;
        ApplyMode(mode, persist: false);
        _initializing = false;

        _statusTimer.Tick += (_, _) => { StatusText.Text = ""; _statusTimer.Stop(); };
        // Không bao giờ cao hơn vùng làm việc của CHÍNH màn hình đang chứa cửa sổ (trừ taskbar); nội dung dài hơn sẽ cuộn
        SourceInitialized += (_, _) => UpdateMaxHeight();
        LocationChanged += (_, _) => UpdateMaxHeight();
        Loaded += (_, _) => IpBox.Focus();
    }

    // ---------- chế độ IPv4 / IPv6 ----------
    private static IpMode LoadMode()
    {
        try { return File.ReadAllText(SettingsPath).Trim() == "v6" ? IpMode.V6 : IpMode.V4; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return IpMode.V4; }
    }

    private void SaveMode()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, _mode == IpMode.V6 ? "v6" : "v4");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { /* không lưu được thì thôi, không ảnh hưởng chức năng */ }
    }

    private void ApplyMode(IpMode mode, bool persist = true)
    {
        _mode = mode;
        bool v6 = mode == IpMode.V6;

        IpLabel.Text = v6 ? "IPV6 ADDRESS" : "IP ADDRESS";
        MaskLabel.Text = v6 ? "PREFIX LENGTH" : "SUBNET MASK / CIDR";
        MaskCol.Width = new GridLength(v6 ? 100 : 150);
        SubtitleText.Text = v6
            ? "IPv6  •  Enter: tính  •  Esc: ẩn kết quả"
            : "IPv4  •  Enter: tính  •  Esc: ẩn kết quả";
        IpBox.ToolTip = v6
            ? "Ví dụ: 2001:db8::1 hoặc 2001:db8::1/64"
            : "Ví dụ: 192.168.1.10 hoặc 192.168.1.10/24";
        MaskBox.ToolTip = v6
            ? "Ví dụ: /64 hoặc 64"
            : "Ví dụ: 255.255.255.0, /24 hoặc 24";

        _main.Clear();
        _extra.Clear();
        foreach (var l in v6 ? Ipv6Logic.MainLabels : SubnetLogic.MainLabels) _main.Add(new ResultRow { Label = l });
        foreach (var l in v6 ? Ipv6Logic.ExtraLabels : SubnetLogic.ExtraLabels) _extra.Add(new ResultRow { Label = l });

        HideError();
        if (persist) SaveMode();                 // chỉ ghi file khi người dùng chủ động đổi chế độ
    }

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        ApplyMode(ReferenceEquals(sender, Ipv6Radio) ? IpMode.V6 : IpMode.V4);
    }

    // ---------- helpers ----------
    private IEnumerable<ResultRow> AllRows => _main.Concat(_extra);

    private void ClearResults()
    {
        foreach (var r in AllRows) r.Value = Empty;
    }

    private void FillResults(string[] main, string[] extra)
    {
        for (int i = 0; i < main.Length && i < _main.Count; i++) _main[i].Value = main[i];
        for (int i = 0; i < extra.Length && i < _extra.Count; i++) _extra[i].Value = extra[i];
    }

    private void HideError()
    {
        ErrorBar.Visibility = Visibility.Collapsed;
        IpBox.Tag = null;
        MaskBox.Tag = null;
    }

    private void ShowError(SubnetException ex)
    {
        ErrorText.Text = ex.Message;
        ErrorBar.Visibility = Visibility.Visible;
        (ex.Field == ErrorField.Ip ? IpBox : MaskBox).Tag = "Error";
    }

    private void SetStatus(string text)
    {
        StatusText.Text = text;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    /// <summary>Copy vào clipboard, thử lại vài lần nếu clipboard đang bị app khác giữ. Trả về false nếu thất bại.</summary>
    private static bool CopyText(string text)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            try { Clipboard.SetText(text); return true; }
            catch (System.Runtime.InteropServices.ExternalException) { System.Threading.Thread.Sleep(40); }
        }
        return false;
    }

    // ---------- events ----------
    // Xóa kết quả cũ + lỗi ngay khi người dùng chỉnh dữ liệu
    private void Input_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        ClearResults();
        HideError();
    }

    private void Calculate_Click(object sender, RoutedEventArgs e) => Calculate();

    private void Calculate()
    {
        ClearResults();
        HideError();
        try
        {
            if (_mode == IpMode.V6)
            {
                var r6 = Ipv6Logic.Calculate(IpBox.Text, MaskBox.Text);
                FillResults(r6.Main, r6.Extra);
            }
            else
            {
                var r = SubnetLogic.Calculate(IpBox.Text, MaskBox.Text);
                FillResults(r.MainValues, r.ExtraValues);
            }
        }
        catch (SubnetException ex)
        {
            ShowError(ex);
        }
    }

    private void Reset_Click(object sender, RoutedEventArgs e) => Reset();

    private void Reset()
    {
        IpBox.Clear();
        MaskBox.Clear();
        ClearResults();
        HideError();
        IpBox.Focus();
    }

    private void CopyRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string v } && v != Empty)
        {
            SetStatus(CopyText(v) ? "Đã copy: " + v : "Không copy được (clipboard đang bị ứng dụng khác sử dụng)");
        }
    }

    private void CopyAll_Click(object sender, RoutedEventArgs e)
    {
        var ok = CopyText(string.Join(Environment.NewLine, AllRows.Select(r => $"{r.Label}: {r.Value}")));
        SetStatus(ok ? "Đã copy tất cả kết quả" : "Không copy được (clipboard đang bị ứng dụng khác sử dụng)");
    }

    private void OpenSplit_Click(object sender, RoutedEventArgs e)
    {
        // Chuyển sẵn dữ liệu đang nhập sang cửa sổ chia subnet
        var win = new SplitWindow(_mode == IpMode.V6, IpBox.Text.Trim(), MaskBox.Text.Trim()) { Owner = this };
        win.ShowDialog();
    }

    // ---------- vị trí / kích thước theo màn hình hiện tại ----------
    /// <summary>Vùng làm việc (trừ taskbar) của màn hình đang chứa cửa sổ, đơn vị DIP.</summary>
    private Rect GetWorkAreaDips(out IntPtr monitor)
    {
        monitor = IntPtr.Zero;
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
                var info = new NativeMethods.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>() };
                if (monitor != IntPtr.Zero && NativeMethods.GetMonitorInfo(monitor, ref info))
                {
                    var dpi = VisualTreeHelper.GetDpi(this);
                    var r = info.rcWork;
                    return new Rect(
                        r.Left / dpi.DpiScaleX, r.Top / dpi.DpiScaleY,
                        (r.Right - r.Left) / dpi.DpiScaleX, (r.Bottom - r.Top) / dpi.DpiScaleY);
                }
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or DllNotFoundException or EntryPointNotFoundException)
        {
            /* rơi về màn hình chính */
        }
        return SystemParameters.WorkArea;
    }

    /// <summary>LocationChanged bắn liên tục khi kéo cửa sổ → chỉ tính lại khi đổi sang màn hình khác.</summary>
    private void UpdateMaxHeight()
    {
        var wa = GetWorkAreaDips(out var monitor);
        if (monitor != IntPtr.Zero && monitor == _lastMonitor) return;
        _lastMonitor = monitor;
        MaxHeight = wa.Height;
    }

    // Mở rộng "Thông tin thêm" làm cửa sổ cao lên: kéo lên nếu bị tràn đáy màn hình (đúng màn hình đang dùng)
    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!IsLoaded) return;
        var wa = GetWorkAreaDips(out _);
        if (Top + ActualHeight > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - ActualHeight);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Enter trên một nút thì để nút đó tự xử lý (tránh Enter trên "Clear" lại chạy Calculate)
        if (e.Key == Key.Enter && e.OriginalSource is not Button) { Calculate(); e.Handled = true; }
        // Esc chỉ ẩn kết quả/lỗi, KHÔNG xóa dữ liệu đã nhập (xóa hết dùng nút Clear / Reset)
        else if (e.Key == Key.Escape) { ClearResults(); HideError(); e.Handled = true; }
    }
}
