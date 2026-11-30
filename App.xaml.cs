using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace SubnetCalculator;

public partial class App : Application
{
    public App()
    {
        // Lỗi ngoài dự kiến: ghi log (loại lỗi, thông điệp của framework và stack; không ghi dữ liệu người dùng nhập) và báo gọn, không văng chương trình
        DispatcherUnhandledException += OnUiException;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => WriteLog(e.ExceptionObject as Exception);
    }

    private void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteLog(e.Exception);
        e.Handled = true;
        MessageBox.Show(
            "Đã xảy ra lỗi không mong muốn. Bạn có thể tiếp tục sử dụng; chi tiết kỹ thuật đã được ghi vào:\n" + LogPath,
            "Subnet Calculator", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SubnetCalculator", "error.log");

    private static void WriteLog(Exception? ex)
    {
        if (ex is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            var sb = new System.Text.StringBuilder();
            sb.Append('[').Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).AppendLine("]");
            // Chuỗi ngoại lệ lồng nhau (loại + thông điệp của framework) để chẩn đoán đủ nguyên nhân gốc
            for (var e = ex; e is not null; e = e.InnerException)
                sb.Append(e.GetType().FullName).Append(": ").AppendLine(e.Message);
            sb.AppendLine(ex.StackTrace).AppendLine();
            File.AppendAllText(LogPath, sb.ToString());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { /* không ghi được log thì bỏ qua */ }
    }
}
