# TH Link Center — Windows File Explorer Bridge (v1.5)

Bộ cầu nối Native Messaging (`com.th.linkcenter.explorer`) giúp tiện ích **TH Link Center** mở trực tiếp thư mục máy tính, đường dẫn mạng nội bộ (LAN/UNC) bằng khung Windows File Explorer thu gọn và chọn tệp/thư mục ngay từ Sidebar.

* **[Tải bộ cài đặt nhanh (TH-LinkCenter-Bridge-Setup.zip)](https://github.com/thiladogroup/th-link-center/releases/latest/download/TH-LinkCenter-Bridge-Setup.zip)**

## Hướng dẫn cài đặt ( Tiếng Việt )
1. Tải và giải nén tệp `TH-LinkCenter-Bridge-Setup.zip` ra một thư mục trên máy tính.
2. Nhấp đúp chạy tệp **`Cai-dat-Mo-File-Explorer.bat`** (không yêu cầu quyền Quản trị viên / Admin).
3. Trình cài đặt tự động biên dịch `THExplorerHost.cs` bằng trình biên dịch `.NET Framework 4` có sẵn trên Windows vào `%LOCALAPPDATA%\THLinkCenter\Bridge\` và đăng ký kết nối với tiện ích.

---

## Overview & Security Transparency ( English — For Reviewers & IT )
This folder contains the full, auditable source code for the optional Windows Native Messaging host (`com.th.linkcenter.explorer`) used by the **TH Link Center** browser extension:

- **`THExplorerHost.cs`**: Pure C# (.NET Framework 4) stdio host. It makes **no external network requests** and runs strictly on-demand when invoked by the extension to open local/UNC paths in `explorer.exe`, close tracked Explorer windows, or open native Windows file/folder pickers.
- **`setup-explorer-host.ps1` & `Cai-dat-Mo-File-Explorer.bat`**: Compiles `THExplorerHost.cs` locally using Windows built-in `csc.exe` into `%LOCALAPPDATA%\THLinkCenter\Bridge\` and registers the host under `HKCU\Software\...\NativeMessagingHosts` (current user scope only, no Administrator privileges required).
