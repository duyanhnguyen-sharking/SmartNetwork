# Giám sát mạng nội bộ

Ứng dụng Blazor Server trên .NET 8, sử dụng SQL Server để lưu danh mục thiết bị, lịch sử Ping và phiếu sự cố.

| Thư mục | Nội dung |
| --- | --- |
| `VS22/` | Solution `SmartNetwork.sln` và mã nguồn web |
| `SQL/` | `Database.sql` tạo bảng và dữ liệu minh họa |

## Chạy bằng Visual Studio 2022

1. Cài .NET 8 SDK và workload **ASP.NET and web development** trong Visual Studio 2022.
2. Mở `VS22/SmartNetwork.sln`.
3. Mặc định ứng dụng kết nối SQL Server LocalDB `(localdb)\MSSQLLocalDB` bằng tài khoản Windows. Nếu dùng SQL Server riêng, tạo tệp `VS22/appsettings.Local.json` như ví dụ dưới đây rồi điền tên instance của máy bạn.
4. Chọn cấu hình **LAN** và bấm **Ctrl + F5**. Trên máy chạy web, mở `http://localhost:5000/login`.
5. Với cơ sở dữ liệu mới, tạo quản trị viên đầu tiên từ localhost, dùng mật khẩu ít nhất 12 ký tự.

```json
{
  "ConnectionStrings": {
    "SmartNetwork": "Server=.\\MSSQLSERVER01;Database=SmartNetworkMidterm;Integrated Security=true;TrustServerCertificate=true"
  }
}
```

`appsettings.Local.json` chỉ dùng trên máy của bạn và được Git bỏ qua. Tài khoản Windows chạy ứng dụng cần quyền tạo cơ sở dữ liệu khi khởi tạo từ đầu, hoặc quyền tạo và cập nhật các đối tượng trong cơ sở dữ liệu đã được cấp sẵn.

## Xem phần SQL trong SSMS

Khi chạy lần đầu, ứng dụng tạo cơ sở dữ liệu và thực thi `SQL/Database.sql` nếu tài khoản được cấp quyền. Trong SSMS, kết nối cùng instance bằng **Windows Authentication**, làm mới mục **Databases**, rồi mở **SmartNetworkMidterm → Tables**. Bạn có thể mở riêng `SQL/Database.sql` để đọc cấu trúc, các bước cập nhật và dữ liệu minh họa.

## Đưa lên GitHub

Dùng thư mục chứa README này làm thư mục gốc của kho Git. Trong Visual Studio, vào **Git → Create Git Repository**, chọn **GitHub**, kiểm tra **Local path** trỏ tới thư mục gốc chứa cả `VS22/` và `SQL/`, rồi dùng **Create and Push** khi đã chọn tài khoản và chế độ hiển thị. Bắt đầu bằng **Private** nếu kho chỉ dành cho nhóm hoặc giảng viên.

Bản đưa lên GitHub gồm mã nguồn và kịch bản SQL. Cấu hình riêng, thư mục sinh ra khi build và tệp sao lưu cơ sở dữ liệu được bỏ qua.
