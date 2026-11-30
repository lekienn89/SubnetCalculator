using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SubnetCalculator;

public partial class SplitWindow : Window
{
    private readonly bool _v6;
    private readonly ObservableCollection<SplitRow> _rows = new();
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _ready;

    public SplitWindow(bool v6, string ip, string prefix)
    {
        _v6 = v6;
        InitializeComponent();
        ResultGrid.ItemsSource = _rows;

        IpLabel.Text = v6 ? "IPV6 NETWORK" : "IP / MẠNG GỐC";
        MaskLabel.Text = v6 ? "PREFIX LENGTH" : "SUBNET MASK / CIDR";
        SubtitleText.Text = v6
            ? "IPv6  •  Chia đều  •  Enter: chia  •  Esc: đóng"
            : "IPv4  •  Chia đều / VLSM  •  Enter: chia  •  Esc: đóng";
        MaskGridCol.Visibility = v6 ? Visibility.Collapsed : Visibility.Visible;
        BcastCol.Visibility = v6 ? Visibility.Collapsed : Visibility.Visible;
        if (v6)
        {
            KindBar.Visibility = Visibility.Collapsed;     // VLSM theo số host không có nghĩa trong IPv6 (mạng thường là /64)
        }

        IpBox.Text = ip;
        MaskBox.Text = prefix;
        _statusTimer.Tick += (_, _) => { StatusText.Text = ""; _statusTimer.Stop(); };
        _ready = true;
        Loaded += (_, _) => (string.IsNullOrWhiteSpace(ip) ? IpBox : TargetBox).Focus();
    }

    private bool IsVlsm => !_v6 && VlsmRadio.IsChecked == true;

    private void Kind_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        bool vlsm = IsVlsm;
        VlsmPanel.Visibility = vlsm ? Visibility.Visible : Visibility.Collapsed;
        TargetBox.IsEnabled = !vlsm;
        TargetLabel.Opacity = vlsm ? 0.4 : 1;
        NeededCol.Visibility = vlsm ? Visibility.Visible : Visibility.Collapsed;
        ClearResults();
        HideError();
        (vlsm ? ReqBox : TargetBox).Focus();
    }

    private void Input_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready) return;
        ClearResults();
        HideError();
    }

    private void ClearResults()
    {
        _rows.Clear();
        SummaryText.Text = "";
        CopyBtn.IsEnabled = SaveBtn.IsEnabled = false;
    }

    private void HideError()
    {
        ErrorBar.Visibility = Visibility.Collapsed;
        IpBox.Tag = MaskBox.Tag = TargetBox.Tag = ReqBox.Tag = null;
    }

    private void ShowError(SubnetException ex)
    {
        ErrorText.Text = ex.Message;
        ErrorBar.Visibility = Visibility.Visible;
        (ex.Field switch
        {
            ErrorField.Ip => IpBox,
            ErrorField.Mask => MaskBox,
            ErrorField.Split => TargetBox,
            _ => ReqBox,
        }).Tag = "Error";
    }

    private void SetStatus(string text)
    {
        StatusText.Text = text;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void Split_Click(object sender, RoutedEventArgs e) => DoSplit();

    private void DoSplit()
    {
        ClearResults();
        HideError();
        try
        {
            var result = _v6
                ? SplitLogic.SplitEqual6(IpBox.Text, MaskBox.Text, TargetBox.Text)
                : IsVlsm
                    ? SplitLogic.Vlsm4(IpBox.Text, MaskBox.Text, ReqBox.Text)
                    : SplitLogic.SplitEqual4(IpBox.Text, MaskBox.Text, TargetBox.Text);

            foreach (var r in result.Rows) _rows.Add(r);
            SummaryText.Text = result.Summary;
            CopyBtn.IsEnabled = SaveBtn.IsEnabled = _rows.Count > 0;
        }
        catch (SubnetException ex)
        {
            ShowError(ex);
        }
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        IpBox.Clear(); MaskBox.Clear(); TargetBox.Clear(); ReqBox.Clear();
        ClearResults();
        HideError();
        IpBox.Focus();
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (_rows.Count == 0) return;
        bool ok = false;
        for (int attempt = 0; attempt < 4 && !ok; attempt++)
        {
            try { Clipboard.SetText(SplitLogic.ToTsv(_rows)); ok = true; }
            catch (System.Runtime.InteropServices.ExternalException) { System.Threading.Thread.Sleep(40); }
        }
        SetStatus(ok ? "Đã copy bảng (dán thẳng vào Excel được)" : "Không copy được (clipboard đang bị ứng dụng khác sử dụng)");
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_rows.Count == 0) return;
        var dlg = new SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv",
            FileName = "subnets.csv",
            DefaultExt = ".csv",
            AddExtension = true,
            OverwritePrompt = true,
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            // UTF-8 có BOM để Excel hiển thị đúng tiếng Việt
            File.WriteAllText(dlg.FileName, SplitLogic.ToCsv(_rows), new UTF8Encoding(true));
            SetStatus("Đã lưu: " + dlg.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            SetStatus("Không lưu được file: " + ex.Message);
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        // Enter trong ô nhiều dòng (VLSM) là xuống dòng; Ctrl+Enter mới chia
        else if (e.Key == Key.Enter && e.OriginalSource is not Button
                 && (e.OriginalSource != ReqBox || Keyboard.Modifiers.HasFlag(ModifierKeys.Control)))
        { DoSplit(); e.Handled = true; }
    }
}
