# KeyWin11 Lati

Ứng dụng bàn phím ảo **chuẩn vật lý 87 phím (Tenkeyless / TKL ANSI)** dành cho **Windows 11**, được thiết kế để thay thế bàn phím cảm ứng mặc định (`TabTip.exe`) trên tablet / màn hình cảm ứng và hỗ trợ thao tác chuột.

## Tính năng chính

- **Layout chuẩn vật lý 87 phím (TKL ANSI)**:
  - Đủ 6 hàng chuẩn: `Esc` + `F1–F12` + `PrtSc / ScrLk / Pause` (16 phím), hàng số + `Backspace` + `Ins/Home/PgUp` (17 phím), hàng QWERTY + `Del/End/PgDn` (17 phím), hàng Home + `Caps/Enter` (13 phím), hàng Shift + `↑` (13 phím), hàng Modifier + `Space` + `← ↓ →` (11 phím).
  - Tỉ lệ độ rộng từng phím đúng chuẩn cơ học (khối chính `15.0u` + cụm điều hướng `3.0u`).
- **Không bao giờ cướp focus cửa sổ (`WS_EX_NOACTIVATE` + `WM_MOUSEACTIVATE -> MA_NOACTIVATE`)**:
  - Chạm/click gõ trực tiếp vào Notepad, trình duyệt, VS Code, Terminal, Explorer… mà không mất con trỏ soạn thảo.
- **Gửi phím chuẩn phần cứng (`SendInput` + ScanCode)**:
  - Hoạt động mượt với tổ hợp phím Windows (`Ctrl+C/V`, `Alt+Tab`, `Win+R`, `Win+V`, `Ctrl+Shift+Esc`) và bộ gõ tiếng Việt (Windows Telex/VNI, UniKey, EVKey).
- **Hỗ trợ cảm ứng đa điểm + phím bổ trợ thông minh**:
  - Giữ `Shift`/`Ctrl`/`Alt`/`Win` bằng 1 ngón và chạm phím khác để bấm tổ hợp.
  - Chạm 1 lần để **Latch** (áp dụng cho phím tiếp theo), chạm 2 lần để **Lock** (giữ sáng đến khi chạm lại).
  - Riêng phím `Win`: chạm 1 lần để ghép tổ hợp (`Win+R`, `Win+V`...), chạm lần 2 để mở Start Menu.
- **Tự động hiện/ẩn theo ô nhập liệu (Windows UI Automation)**:
  - Tự hiện khi chạm/focus vào ô văn bản, tự ẩn khi thoát ô nhập liệu (có debounce chống nhấp nháy).
- **Tích hợp thay thế Touch Keyboard mặc định Windows 11**:
  - Có tùy chọn tắt/khôi phục tự bật của `TabTip.exe` trong menu khay hệ thống (`HKCU\Software\Microsoft\TabletTip\1.7`).
  - Hỗ trợ chế độ **Gắn đáy màn hình (Docked)** / **Nổi tự do kéo thả & đổi kích thước (Float)**, nút nổi mở nhanh cho tablet, tự đồng bộ **Dark/Light mode Windows 11** và **Khởi động cùng Windows**.

## Cách build & chạy

Yêu cầu: Windows 11 + [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
# Chạy unit tests
dotnet test

# Chạy ứng dụng
dotnet run --project src\KeyWin11Lati\KeyWin11Lati.csproj

# Đóng gói bản Release (single-file / framework-dependent)
dotnet publish src\KeyWin11Lati\KeyWin11Lati.csproj -c Release -r win-x64 --self-contained false
```

## Lưu ý kỹ thuật khi gõ vào cửa sổ quyền Admin / UAC

Theo cơ chế bảo mật UIPI của Windows 11, một ứng dụng chạy ở mức quyền thường (`asInvoker`) không thể gửi phím vào cửa sổ đang chạy với quyền Administrator (như PowerShell Admin hoặc Task Manager). Để hỗ trợ gõ vào cửa sổ Admin trong bản phát hành:

1. Đổi `uiAccess="true"` trong `src\KeyWin11Lati\app.manifest`.
2. Ký số (code-sign) file `KeyWin11Lati.exe` bằng chứng chỉ tin cậy trên máy (`Trusted Root Certification Authorities`).
3. Cài đặt file thực thi vào thư mục bảo vệ như `C:\Program Files\KeyWin11Lati\`.
