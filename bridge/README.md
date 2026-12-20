# TH Link Center — Windows File Explorer Bridge (v1.6)

Bộ cầu nối Native Messaging (`com.th.linkcenter.explorer`) giúp tiện ích **TH Link Center** mở trực tiếp thư mục máy tính, đường dẫn mạng nội bộ (LAN/UNC) và hộp thoại chọn tệp/thư mục tại khung chuẩn `960×640` bên cạnh Sidebar (không đè lên thanh điều khiển).

* **[Tải bộ cài đặt nhanh (TH-LinkCenter-Bridge-Setup.zip)](https://github.com/thiladogroup/th-link-center/releases/latest/download/TH-LinkCenter-Bridge-Setup.zip)**

## Điểm mới trong bản Bridge v1.6
- Đồng bộ kích thước và vị trí của hộp thoại **Chọn tệp / Chọn thư mục (`#32770`)** và cửa sổ **Windows File Explorer (`explorer.exe`)** về cùng khung `960×640` giống cửa sổ Google Drive Picker, tự động chừa khoảng trống cho thanh Sidebar (cả bên phải lẫn bên trái).

## Hướng dẫn cài đặt / cập nhật ( Tiếng Việt )
1. Tải và giải nén tệp `TH-LinkCenter-Bridge-Setup.zip` ra một thư mục trên máy tính.
2. Nhấp đúp chạy tệp **`Cai-dat-Mo-File-Explorer.bat`** (không yêu cầu quyền Quản trị viên / Admin).
3. Trình cài đặt tự động dừng tiến trình cũ (nếu có), biên dịch `THExplorerHost.cs` (v1.6) bằng `.NET Framework 4` có sẵn trên Windows vào `%LOCALAPPDATA%\THLinkCenter\Bridge\` và kết nối ngay với tiện ích.

---

## Overview & Security Transparency ( English — For Reviewers & IT )
This folder contains the full, auditable source code for the optional Windows Native Messaging host (`com.th.linkcenter.explorer`) used by the **TH Link Center** browser extension:

- **`THExplorerHost.cs` (v1.6)**: Pure C# (.NET Framework 4) stdio host. Makes **no external network requests** and runs strictly on-demand when invoked by the extension to open local/UNC paths in `explorer.exe`, close tracked Explorer windows, or open native Windows file/folder pickers positioned cleanly beside the browser Side Panel.
- **`setup-explorer-host.ps1` & `Cai-dat-Mo-File-Explorer.bat`**: Compiles `THExplorerHost.cs` locally using Windows built-in `csc.exe` into `%LOCALAPPDATA%\THLinkCenter\Bridge\` and registers the host under `HKCU\Software\...\NativeMessagingHosts` (current user scope only, no Administrator privileges required).
