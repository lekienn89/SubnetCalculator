# Subnet Calculator

Công cụ tính subnet **offline** cho Windows, hỗ trợ **IPv4 và IPv6**. Viết bằng C# / WPF (.NET 8), không dùng thư viện bên thứ ba.

## Tính năng

- **Tính subnet IPv4:** nhập IP + subnet mask (`255.255.255.0`, `/24` hoặc `24`) hoặc `IP/prefix`. Kết quả: Network, Broadcast, First/Last usable, tổng số host, host khả dụng, IP Class, Binary mask, Wildcard mask, loại địa chỉ (Private, CGNAT, Loopback, Link-local…). Hỗ trợ /31 (RFC 3021) và /32.
- **Tính IPv6:** prefix 0–128, dạng rút gọn/đầy đủ, số mạng /64, loại địa chỉ, Subnet-Router anycast, reverse DNS (`ip6.arpa`).
- **Chia subnet:**
  - Chia đều theo số mạng (lũy thừa của 2) hoặc theo prefix mới (IPv4 và IPv6, tối đa 4.096 mạng mỗi lần).
  - **VLSM** cho IPv4: nhập nhu cầu host cho từng mạng, chương trình cấp mạng lớn trước và căn đúng biên.
  - Copy bảng (dán thẳng vào Excel) hoặc lưu CSV.
- Kiểm tra dữ liệu nhập chặt chẽ, báo lỗi rõ ràng, tự xóa kết quả cũ khi chỉnh dữ liệu.
- Giao diện gọn, chọn chế độ IPv4/IPv6, nhớ lựa chọn lần trước.

## Tải về

Bản chạy sẵn (một file `.exe`, tự chứa .NET, không cần cài thêm) nằm ở mục **Releases**. Đối chiếu SHA-256 trong file `.sha256.txt` đi kèm.

## Tự build

Cần [.NET SDK 8 trở lên](https://dotnet.microsoft.com/download) trên Windows.

```bat
build_and_log.bat   :: đóng gói publish\ (1 file) và publish-folder\ (dạng thư mục), ghi build_log.txt
run_tests.bat       :: chạy bộ kiểm thử xUnit, ghi test_log.txt
sign_exe.bat <thumbprint>  :: (tùy chọn) ký số exe bằng chứng thư của bạn
```

Hoặc dùng trực tiếp:

```bat
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
dotnet test tests\SubnetCalculator.Tests
```

## Cấu trúc

| Thư mục / file | Nội dung |
|---|---|
| `SubnetLogic.cs`, `Ipv6Logic.cs`, `SplitLogic.cs`, `InputGuard.cs` | Logic thuần, không phụ thuộc WPF |
| `MainWindow.*`, `SplitWindow.*`, `App.*` | Giao diện WPF |
| `tests/SubnetCalculator.Tests` | Kiểm thử xUnit; giá trị kỳ vọng được sinh độc lập bằng module `ipaddress` của Python |

## Bảo mật

- Parse chặt: chỉ chữ số ASCII, không chấp nhận số 0 đứng đầu, giới hạn độ dài dữ liệu nhập.
- Xuất CSV vô hiệu hóa ô bắt đầu bằng `=`, `+`, `-`, `@` (chống CSV injection).
- Lỗi không lường trước được ghi vào `%LOCALAPPDATA%\SubnetCalculator\error.log`.
- Bản phát hành chưa được ký số; hãy đối chiếu SHA-256.

## Giấy phép

GPL-3.0 — xem [LICENSE](LICENSE).
