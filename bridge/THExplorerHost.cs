using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace THLinkCenter
{
    internal static class Program
    {
        private const string BRIDGE_VERSION = "1.6";
        private const uint FOS_PICKFOLDERS = 0x00000020;
        private const uint FOS_FORCEFILESYSTEM = 0x00000040;
        private const uint FOS_PATHMUSTEXIST = 0x00000800;
        private const uint FOS_FILEMUSTEXIST = 0x00001000;
        private const uint SIGDN_FILESYSPATH = 0x80058000;

        private const int ASFW_ANY = -1;
        private const int SW_SHOWNORMAL = 1;
        private const int SW_SHOW = 5;
        private const int SW_RESTORE = 9;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint WM_CLOSE = 0x0010;

        private sealed class DialogWatcherState
        {
            public volatile bool Stop;
        }

        // ShellFolderView.SelectItem flags: SVSI_SELECT(1) | SVSI_DESELECTOTHERS(4) | SVSI_ENSUREVISIBLE(8) | SVSI_FOCUSED(16)
        private const int SVSI_SELECT_AND_FOCUS = 29;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int dwProcessId);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int X,
            int Y,
            int cx,
            int cy,
            uint uFlags);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            [In] IntPtr pbc,
            [In] ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItem ppv);

        [ComImport]
        [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialogRCW
        {
        }

        [ComImport]
        [Guid("42f85136-db7e-439c-85f1-e4075d135fc8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialog
        {
            [PreserveSig]
            int Show([In] IntPtr parent);
            void SetFileTypes([In] uint cFileTypes, [In] IntPtr rgFilterSpec);
            void SetFileTypeIndex([In] uint iFileType);
            void GetFileTypeIndex(out uint piFileType);
            void Advise([In, MarshalAs(UnmanagedType.Interface)] object pfde, out uint pdwCookie);
            void Unadvise([In] uint dwCookie);
            void SetOptions([In] uint fos);
            void GetOptions(out uint pfos);
            void SetDefaultFolder([In, MarshalAs(UnmanagedType.Interface)] IShellItem psi);
            void SetFolder([In, MarshalAs(UnmanagedType.Interface)] IShellItem psi);
            void GetFolder([MarshalAs(UnmanagedType.Interface)] out IShellItem ppsi);
            void GetCurrentSelection([MarshalAs(UnmanagedType.Interface)] out IShellItem ppsi);
            void SetFileName([In, MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
            void SetTitle([In, MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
            void SetOkButtonLabel([In, MarshalAs(UnmanagedType.LPWStr)] string pszText);
            void SetFileNameLabel([In, MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
            void GetResult([MarshalAs(UnmanagedType.Interface)] out IShellItem ppsi);
            void AddPlace([In, MarshalAs(UnmanagedType.Interface)] IShellItem psi, int fdap);
            void SetDefaultExtension([In, MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);
            void Close([MarshalAs(UnmanagedType.Error)] int hr);
            void SetClientGuid([In] ref Guid guid);
            void ClearClientData();
            void SetFilter([MarshalAs(UnmanagedType.Interface)] IntPtr pFilter);
        }

        [ComImport]
        [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler([In] IntPtr pbc, [In] ref Guid bhid, [In] ref Guid riid, out IntPtr ppv);
            void GetParent([MarshalAs(UnmanagedType.Interface)] out IShellItem ppsi);
            void GetDisplayName([In] uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            void GetAttributes([In] uint sfgaoMask, out uint psfgaoAttribs);
            void Compare([In, MarshalAs(UnmanagedType.Interface)] IShellItem psi, [In] uint hint, out int piOrder);
        }

        private static string GetSafeMachineName()
        {
            try
            {
                return Environment.MachineName ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static string GetTrackedWindowsFilePath()
        {
            try
            {
                string baseDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "THLinkCenter\\Bridge"
                );
                if (!Directory.Exists(baseDir))
                {
                    Directory.CreateDirectory(baseDir);
                }
                return Path.Combine(baseDir, "tracked_explorer_hwnds.txt");
            }
            catch
            {
                return Path.Combine(Path.GetTempPath(), "th_lc_tracked_explorer_hwnds.txt");
            }
        }

        private static HashSet<long> LoadLiveTrackedExplorerHwnds()
        {
            HashSet<long> live = new HashSet<long>();
            string path = GetTrackedWindowsFilePath();
            if (!File.Exists(path)) return live;

            bool needsPruneWrite = false;
            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = (lines[i] ?? "").Trim();
                    if (string.IsNullOrEmpty(line)) continue;
                    string[] parts = line.Split('|');
                    long val;
                    if (long.TryParse(parts[0], out val) && val != 0)
                    {
                        IntPtr h = new IntPtr(val);
                        if (IsWindow(h) && IsWindowVisible(h) && IsExplorerCabinetWindow(h))
                        {
                            live.Add(val);
                        }
                        else
                        {
                            needsPruneWrite = true;
                        }
                    }
                }
                if (needsPruneWrite)
                {
                    SaveTrackedExplorerHwnds(live);
                }
            }
            catch
            {
            }
            return live;
        }

        private static void SaveTrackedExplorerHwnds(HashSet<long> hwnds)
        {
            try
            {
                string path = GetTrackedWindowsFilePath();
                if (hwnds == null || hwnds.Count == 0)
                {
                    if (File.Exists(path)) File.Delete(path);
                    return;
                }
                List<string> lines = new List<string>(hwnds.Count);
                foreach (long h in hwnds)
                {
                    if (h != 0) lines.Add(h.ToString());
                }
                File.WriteAllLines(path, lines.ToArray(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static void RegisterTrackedExplorerHwnd(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            HashSet<long> live = LoadLiveTrackedExplorerHwnds();
            live.Add(hwnd.ToInt64());
            SaveTrackedExplorerHwnds(live);
        }

        private static List<IntPtr> CollectMatchingOpenExplorerWindows(List<string> configuredFolders)
        {
            HashSet<long> matchedIds = LoadLiveTrackedExplorerHwnds();

            HashSet<string> normConfigured = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (configuredFolders != null)
            {
                for (int i = 0; i < configuredFolders.Count; i++)
                {
                    string nf = NormalizeComparablePath(configuredFolders[i]);
                    if (!string.IsNullOrEmpty(nf)) normConfigured.Add(nf);
                }
            }

            if (normConfigured.Count > 0)
            {
                object shell = null;
                object windows = null;
                try
                {
                    Type shellType = Type.GetTypeFromProgID("Shell.Application");
                    if (shellType != null)
                    {
                        shell = Activator.CreateInstance(shellType);
                        windows = shellType.InvokeMember("Windows", BindingFlags.InvokeMethod, null, shell, null);
                        if (windows != null)
                        {
                            int count = Convert.ToInt32(windows.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, windows, null));
                            for (int i = 0; i < count; i++)
                            {
                                object item = null;
                                try
                                {
                                    item = windows.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, windows, new object[] { i });
                                    if (item == null) continue;
                                    IntPtr hwnd = new IntPtr(Convert.ToInt64(item.GetType().InvokeMember("HWND", BindingFlags.GetProperty, null, item, null)));
                                    if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || !IsExplorerCabinetWindow(hwnd)) continue;

                                    string itemPath = ExtractShellWindowPath(item);
                                    if (!string.IsNullOrEmpty(itemPath))
                                    {
                                        string normItem = NormalizeComparablePath(itemPath);
                                        if (!string.IsNullOrEmpty(normItem) && normConfigured.Contains(normItem))
                                        {
                                            matchedIds.Add(hwnd.ToInt64());
                                        }
                                    }
                                }
                                catch { }
                                finally
                                {
                                    if (item != null && Marshal.IsComObject(item))
                                    {
                                        try { Marshal.FinalReleaseComObject(item); } catch { }
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    if (windows != null && Marshal.IsComObject(windows))
                    {
                        try { Marshal.FinalReleaseComObject(windows); } catch { }
                    }
                    if (shell != null && Marshal.IsComObject(shell))
                    {
                        try { Marshal.FinalReleaseComObject(shell); } catch { }
                    }
                }
            }

            List<IntPtr> result = new List<IntPtr>();
            foreach (long id in matchedIds)
            {
                IntPtr h = new IntPtr(id);
                if (IsWindow(h) && IsWindowVisible(h) && IsExplorerCabinetWindow(h))
                {
                    result.Add(h);
                }
            }
            return result;
        }

        [STAThread]
        private static void Main()
        {
            try
            {
                try { SetProcessDPIAware(); } catch { }
                IntPtr browserHwnd = IntPtr.Zero;
                try { browserHwnd = GetForegroundWindow(); } catch { }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                string machineNameJson = EscapeJsonString(GetSafeMachineName());

                string json = ReadNativeMessage();
                if (string.IsNullOrEmpty(json))
                {
                    WriteNativeMessage("{\"ok\":false,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\",\"error\":\"Empty request\"}");
                    return;
                }

                string action = (ExtractJsonString(json, "action") ?? "").Trim().ToLowerInvariant();

                if (action == "ping")
                {
                    WriteNativeMessage(
                        "{\"ok\":true,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\"," +
                        "\"machineName\":\"" + machineNameJson + "\"," +
                        "\"capabilities\":[\"open_in_explorer\",\"pick_file\",\"pick_folder\",\"open_unc\",\"compact_window\",\"dedup_window\",\"close_explorer\",\"check_paths\",\"picker_align\"]}"
                    );
                    return;
                }

                if (action == "list_tracked_explorer")
                {
                    List<string> cfgFolders = ExtractJsonStringArray(json, "configuredFolders");
                    List<IntPtr> matched = CollectMatchingOpenExplorerWindows(cfgFolders);
                    WriteNativeMessage(
                        "{\"ok\":true,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\"," +
                        "\"count\":" + matched.Count + "}"
                    );
                    return;
                }

                if (action == "close_tracked_explorer")
                {
                    List<string> cfgFolders = ExtractJsonStringArray(json, "configuredFolders");
                    List<IntPtr> matched = CollectMatchingOpenExplorerWindows(cfgFolders);
                    int closed = 0;
                    for (int i = 0; i < matched.Count; i++)
                    {
                        IntPtr h = matched[i];
                        if (h != IntPtr.Zero && IsWindow(h) && IsExplorerCabinetWindow(h))
                        {
                            if (PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero))
                            {
                                closed++;
                            }
                        }
                    }
                    SaveTrackedExplorerHwnds(new HashSet<long>());
                    WriteNativeMessage(
                        "{\"ok\":true,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\"," +
                        "\"closedCount\":" + closed + "}"
                    );
                    return;
                }

                if (action == "check_paths")
                {
                    List<string> rawPaths = ExtractJsonStringArray(json, "paths");
                    StringBuilder arrSb = new StringBuilder();
                    arrSb.Append("[");
                    for (int i = 0; i < rawPaths.Count; i++)
                    {
                        if (i > 0) arrSb.Append(",");
                        string norm = NormalizeWindowsPath(rawPaths[i]);
                        int status = -1;
                        if (!string.IsNullOrEmpty(norm) && !IsUncPath(norm) && Regex.IsMatch(norm, @"^[a-zA-Z]:"))
                        {
                            try
                            {
                                string root = norm.Substring(0, 2) + "\\";
                                if (!Directory.Exists(root))
                                {
                                    status = 0;
                                }
                                else
                                {
                                    status = (File.Exists(norm) || Directory.Exists(norm)) ? 1 : 0;
                                }
                            }
                            catch
                            {
                                status = 0;
                            }
                        }
                        arrSb.Append(status.ToString());
                    }
                    arrSb.Append("]");
                    WriteNativeMessage(
                        "{\"ok\":true,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\"," +
                        "\"machineName\":\"" + machineNameJson + "\"," +
                        "\"results\":" + arrSb.ToString() + "}"
                    );
                    return;
                }

                if (action == "pick_local_path" || action == "pick_file" || action == "pick_folder")
                {
                    string mode = (ExtractJsonString(json, "mode") ?? "").Trim().ToLowerInvariant();
                    if (action == "pick_folder") mode = "folder";
                    bool pickFolder = (mode == "folder");

                    string title = ExtractJsonString(json, "title");
                    string initialRaw = ExtractJsonString(json, "initialPath");
                    string initialDir = ResolveInitialDirectory(initialRaw);
                    string pickSidebarSide = (ExtractJsonString(json, "sidebarSide") ?? "right").Trim().ToLowerInvariant();
                    int pickSidebarWidthPx = ExtractJsonInt(json, "sidebarWidthPx", 0);
                    Rectangle pickerBounds = CalculateCompactExplorerBounds(browserHwnd, pickSidebarSide, pickSidebarWidthPx);

                    string pickedPath = null;
                    DialogWatcherState watcherState = new DialogWatcherState();
                    using (Form owner = CreateTopMostOwnerForm(pickerBounds))
                    {
                        StartModalDialogPositioner(owner.Handle, pickerBounds, watcherState);
                        try
                        {
                            if (pickFolder)
                            {
                                pickedPath = PickFolderModern(owner, title, initialDir);
                            }
                            else
                            {
                                pickedPath = PickFileModern(owner, title, initialDir);
                            }
                        }
                        finally
                        {
                            watcherState.Stop = true;
                        }
                    }

                    if (string.IsNullOrEmpty(pickedPath))
                    {
                        WriteNativeMessage("{\"ok\":false,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\",\"cancelled\":true}");
                        return;
                    }

                    string leafName = GetLeafDisplayName(pickedPath);
                    WriteNativeMessage(
                        "{\"ok\":true,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\",\"cancelled\":false," +
                        "\"machineName\":\"" + machineNameJson + "\"," +
                        "\"isFolder\":" + (pickFolder ? "true" : "false") + "," +
                        "\"path\":\"" + EscapeJsonString(pickedPath) + "\"," +
                        "\"name\":\"" + EscapeJsonString(leafName) + "\"}"
                    );
                    return;
                }

                // Default action: open_in_explorer (Deduplicated + Compact Foreground Window for Files, Folders & LAN/UNC)
                string filePath = NormalizeWindowsPath(ExtractJsonString(json, "filePath"));
                string folderPath = NormalizeWindowsPath(ExtractJsonString(json, "folderPath"));
                string sidebarSide = (ExtractJsonString(json, "sidebarSide") ?? "right").Trim().ToLowerInvariant();
                int sidebarWidthPx = ExtractJsonInt(json, "sidebarWidthPx", 0);

                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    string parentDir = Path.GetDirectoryName(filePath);
                    string childName = Path.GetFileName(filePath);
                    bool reused = OpenOrReuseExplorerCompact(
                        "/select," + FormatExplorerQuotedPath(filePath),
                        parentDir,
                        childName,
                        browserHwnd,
                        sidebarSide,
                        sidebarWidthPx
                    );
                    WriteNativeMessage("{\"ok\":true,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\",\"reused\":" + (reused ? "true" : "false") + ",\"machineName\":\"" + machineNameJson + "\"}");
                    return;
                }

                if (!string.IsNullOrEmpty(filePath) && Directory.Exists(filePath))
                {
                    bool reused = OpenOrReuseExplorerCompact(
                        FormatExplorerQuotedPath(filePath),
                        filePath,
                        null,
                        browserHwnd,
                        sidebarSide,
                        sidebarWidthPx
                    );
                    WriteNativeMessage("{\"ok\":true,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\",\"reused\":" + (reused ? "true" : "false") + ",\"machineName\":\"" + machineNameJson + "\"}");
                    return;
                }

                if (!string.IsNullOrEmpty(folderPath) && Directory.Exists(folderPath))
                {
                    bool reused = OpenOrReuseExplorerCompact(
                        FormatExplorerQuotedPath(folderPath),
                        folderPath,
                        null,
                        browserHwnd,
                        sidebarSide,
                        sidebarWidthPx
                    );
                    WriteNativeMessage("{\"ok\":true,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\",\"reused\":" + (reused ? "true" : "false") + ",\"machineName\":\"" + machineNameJson + "\"}");
                    return;
                }

                if (!string.IsNullOrEmpty(filePath) && !IsUncPath(filePath))
                {
                    string parent = Path.GetDirectoryName(filePath);
                    if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                    {
                        bool reused = OpenOrReuseExplorerCompact(
                            FormatExplorerQuotedPath(parent),
                            parent,
                            null,
                            browserHwnd,
                            sidebarSide,
                            sidebarWidthPx
                        );
                        WriteNativeMessage("{\"ok\":true,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\",\"reused\":" + (reused ? "true" : "false") + ",\"machineName\":\"" + machineNameJson + "\"}");
                        return;
                    }
                }

                // UNC / LAN Network paths (e.g. \\192.168.1.166 bare server root or \\MAYINKT\Hanfimex 2025)
                string uncTarget = IsUncPath(folderPath) ? folderPath : (IsUncPath(filePath) ? filePath : "");
                if (!string.IsNullOrEmpty(uncTarget))
                {
                    bool uncSelectFile = !string.IsNullOrEmpty(filePath) &&
                                         IsUncPath(filePath) &&
                                         !string.Equals(filePath, folderPath, StringComparison.OrdinalIgnoreCase);
                    string explorerArgs = uncSelectFile
                        ? ("/select," + FormatExplorerQuotedPath(filePath))
                        : FormatExplorerQuotedPath(uncTarget);
                    string expectedUncFolder = uncSelectFile ? folderPath : uncTarget;
                    string uncChildName = uncSelectFile ? Path.GetFileName(filePath) : null;

                    bool reused = OpenOrReuseExplorerCompact(
                        explorerArgs,
                        expectedUncFolder,
                        uncChildName,
                        browserHwnd,
                        sidebarSide,
                        sidebarWidthPx
                    );
                    WriteNativeMessage("{\"ok\":true,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\",\"reused\":" + (reused ? "true" : "false") + ",\"machineName\":\"" + machineNameJson + "\"}");
                    return;
                }

                WriteNativeMessage("{\"ok\":false,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\",\"error\":\"Path not found on computer.\"}");
            }
            catch (Exception ex)
            {
                string safeErr = EscapeJsonString(ex.Message ?? "Error");
                WriteNativeMessage("{\"ok\":false,\"bridge\":true,\"version\":\"" + BRIDGE_VERSION + "\",\"error\":\"" + safeErr + "\"}");
            }
        }

        private static bool TryReuseExistingExplorerWindow(
            string expectedFolder,
            string selectFileName,
            Rectangle compactBounds,
            out IntPtr reusedHwnd)
        {
            reusedHwnd = IntPtr.Zero;
            string normTarget = NormalizeComparablePath(expectedFolder);
            if (string.IsNullOrEmpty(normTarget)) return false;

            object shell = null;
            object windows = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) return false;
                shell = Activator.CreateInstance(shellType);
                windows = shellType.InvokeMember("Windows", BindingFlags.InvokeMethod, null, shell, null);
                if (windows == null) return false;

                int count = Convert.ToInt32(windows.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, windows, null));
                for (int i = 0; i < count; i++)
                {
                    object item = null;
                    try
                    {
                        item = windows.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, windows, new object[] { i });
                        if (item == null) continue;

                        IntPtr hwnd = new IntPtr(Convert.ToInt64(item.GetType().InvokeMember("HWND", BindingFlags.GetProperty, null, item, null)));
                        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsExplorerCabinetWindow(hwnd)) continue;

                        string itemPath = ExtractShellWindowPath(item);
                        if (string.IsNullOrEmpty(itemPath)) continue;

                        string normItem = NormalizeComparablePath(itemPath);
                        if (!string.Equals(normItem, normTarget, StringComparison.OrdinalIgnoreCase)) continue;

                        // Found an already-open Explorer window at this exact folder!
                        if (!string.IsNullOrEmpty(selectFileName))
                        {
                            TrySelectFileInShellWindow(item, selectFileName);
                        }

                        ApplyCompactForegroundPlacement(hwnd, compactBounds);
                        RegisterTrackedExplorerHwnd(hwnd);
                        reusedHwnd = hwnd;
                        return true;
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (item != null && Marshal.IsComObject(item))
                        {
                            try { Marshal.FinalReleaseComObject(item); } catch { }
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (windows != null && Marshal.IsComObject(windows))
                {
                    try { Marshal.FinalReleaseComObject(windows); } catch { }
                }
                if (shell != null && Marshal.IsComObject(shell))
                {
                    try { Marshal.FinalReleaseComObject(shell); } catch { }
                }
            }
            return false;
        }

        private static void TrySelectFileInShellWindow(object shellWindowItem, string childFileName)
        {
            if (shellWindowItem == null || string.IsNullOrEmpty(childFileName)) return;
            object doc = null;
            object folder = null;
            object folderItem = null;
            try
            {
                doc = shellWindowItem.GetType().InvokeMember("Document", BindingFlags.GetProperty, null, shellWindowItem, null);
                if (doc == null) return;
                folder = doc.GetType().InvokeMember("Folder", BindingFlags.GetProperty, null, doc, null);
                if (folder == null) return;
                folderItem = folder.GetType().InvokeMember("ParseName", BindingFlags.InvokeMethod, null, folder, new object[] { childFileName });
                if (folderItem == null) return;
                doc.GetType().InvokeMember("SelectItem", BindingFlags.InvokeMethod, null, doc, new object[] { folderItem, SVSI_SELECT_AND_FOCUS });
            }
            catch
            {
            }
            finally
            {
                if (folderItem != null && Marshal.IsComObject(folderItem))
                {
                    try { Marshal.FinalReleaseComObject(folderItem); } catch { }
                }
                if (folder != null && Marshal.IsComObject(folder))
                {
                    try { Marshal.FinalReleaseComObject(folder); } catch { }
                }
                if (doc != null && Marshal.IsComObject(doc))
                {
                    try { Marshal.FinalReleaseComObject(doc); } catch { }
                }
            }
        }

        private static string ExtractShellWindowPath(object item)
        {
            if (item == null) return "";
            string itemPath = "";
            try
            {
                object doc = item.GetType().InvokeMember("Document", BindingFlags.GetProperty, null, item, null);
                if (doc != null)
                {
                    object folder = doc.GetType().InvokeMember("Folder", BindingFlags.GetProperty, null, doc, null);
                    if (folder != null)
                    {
                        object self = folder.GetType().InvokeMember("Self", BindingFlags.GetProperty, null, folder, null);
                        if (self != null)
                        {
                            object pathObj = self.GetType().InvokeMember("Path", BindingFlags.GetProperty, null, self, null);
                            if (pathObj != null) itemPath = pathObj.ToString();
                        }
                    }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(itemPath))
            {
                try
                {
                    object locUrlObj = item.GetType().InvokeMember("LocationURL", BindingFlags.GetProperty, null, item, null);
                    if (locUrlObj != null) itemPath = locUrlObj.ToString();
                }
                catch { }
            }
            return itemPath ?? "";
        }

        private static bool OpenOrReuseExplorerCompact(
            string explorerArgs,
            string expectedFolder,
            string selectFileName,
            IntPtr browserHwnd,
            string sidebarSide,
            int sidebarWidthPx)
        {
            Rectangle compactBounds = CalculateCompactExplorerBounds(browserHwnd, sidebarSide, sidebarWidthPx);
            try { AllowSetForegroundWindow(ASFW_ANY); } catch { }

            // 1. Check if an Explorer window for this exact folder is already open -> reuse & focus it!
            IntPtr existingHwnd;
            if (TryReuseExistingExplorerWindow(expectedFolder, selectFileName, compactBounds, out existingHwnd))
            {
                return true;
            }

            // 2. Otherwise spawn a single new Explorer window and position it in compact foreground bounds
            HashSet<IntPtr> beforeWindows = GetExplorerCabinetWindows();

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = "explorer.exe";
            psi.Arguments = explorerArgs;
            psi.UseShellExecute = true;
            psi.WindowStyle = ProcessWindowStyle.Normal;
            Process.Start(psi);

            IntPtr targetHwnd = IntPtr.Zero;
            bool isNewWindow = false;

            for (int attempt = 0; attempt < 45; attempt++)
            {
                Thread.Sleep(40);

                HashSet<IntPtr> currentWindows = GetExplorerCabinetWindows();
                foreach (IntPtr h in currentWindows)
                {
                    if (!beforeWindows.Contains(h) && IsWindowVisible(h))
                    {
                        targetHwnd = h;
                        isNewWindow = true;
                        break;
                    }
                }
                if (targetHwnd != IntPtr.Zero) break;

                if (attempt >= 3)
                {
                    IntPtr fg = GetForegroundWindow();
                    if (fg != IntPtr.Zero && fg != browserHwnd && IsExplorerCabinetWindow(fg))
                    {
                        targetHwnd = fg;
                        break;
                    }

                    IntPtr matchedByPath = FindExplorerWindowByFolderPath(expectedFolder);
                    if (matchedByPath != IntPtr.Zero)
                    {
                        targetHwnd = matchedByPath;
                        break;
                    }
                }
            }

            if (targetHwnd != IntPtr.Zero && IsWindow(targetHwnd))
            {
                RegisterTrackedExplorerHwnd(targetHwnd);
                if (isNewWindow)
                {
                    Thread.Sleep(35);
                }
                ApplyCompactForegroundPlacement(targetHwnd, compactBounds);
                int[] retryDelays = new int[] { 60, 110 };
                for (int rIdx = 0; rIdx < retryDelays.Length; rIdx++)
                {
                    Thread.Sleep(retryDelays[rIdx]);
                    if (!IsWindow(targetHwnd)) break;
                    bool rectDrifted = HasWindowDriftedFromBounds(targetHwnd, compactBounds);
                    if (rectDrifted || IsZoomed(targetHwnd) || IsIconic(targetHwnd) || GetForegroundWindow() != targetHwnd)
                    {
                        ApplyCompactForegroundPlacement(targetHwnd, compactBounds);
                    }
                }
            }
            return false;
        }

        private static void ApplyCompactForegroundPlacement(IntPtr hwnd, Rectangle bounds)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;

            uint curThread = GetCurrentThreadId();
            IntPtr fgNow = GetForegroundWindow();
            uint dummyPid;
            uint fgThread = fgNow != IntPtr.Zero ? GetWindowThreadProcessId(fgNow, out dummyPid) : 0;
            uint targetThread = GetWindowThreadProcessId(hwnd, out dummyPid);

            bool attachedFg = false;
            bool attachedTarget = false;
            try
            {
                if (fgThread != 0 && fgThread != curThread)
                {
                    attachedFg = AttachThreadInput(curThread, fgThread, true);
                }
                if (targetThread != 0 && targetThread != curThread && targetThread != fgThread)
                {
                    attachedTarget = AttachThreadInput(curThread, targetThread, true);
                }

                if (IsIconic(hwnd) || IsZoomed(hwnd))
                {
                    ShowWindow(hwnd, SW_RESTORE);
                }
                else
                {
                    ShowWindow(hwnd, SW_SHOWNORMAL);
                }

                SetWindowPos(
                    hwnd,
                    HWND_TOPMOST,
                    bounds.X,
                    bounds.Y,
                    bounds.Width,
                    bounds.Height,
                    SWP_SHOWWINDOW
                );
                SetWindowPos(
                    hwnd,
                    HWND_NOTOPMOST,
                    bounds.X,
                    bounds.Y,
                    bounds.Width,
                    bounds.Height,
                    SWP_SHOWWINDOW
                );

                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
            catch
            {
            }
            finally
            {
                if (attachedTarget)
                {
                    try { AttachThreadInput(curThread, targetThread, false); } catch { }
                }
                if (attachedFg)
                {
                    try { AttachThreadInput(curThread, fgThread, false); } catch { }
                }
            }
        }

        private static bool HasWindowDriftedFromBounds(IntPtr hwnd, Rectangle targetBounds)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
            RECT r;
            if (!GetWindowRect(hwnd, out r)) return false;
            int curW = r.Right - r.Left;
            int curH = r.Bottom - r.Top;
            return Math.Abs(r.Left - targetBounds.X) > 20 ||
                   Math.Abs(r.Top - targetBounds.Y) > 20 ||
                   Math.Abs(curW - targetBounds.Width) > 36 ||
                   Math.Abs(curH - targetBounds.Height) > 36;
        }

        private static Rectangle CalculateCompactExplorerBounds(
            IntPtr browserHwnd,
            string sidebarSide,
            int sidebarWidthPx)
        {
            Screen targetScreen = null;
            try
            {
                if (browserHwnd != IntPtr.Zero && IsWindow(browserHwnd))
                {
                    targetScreen = Screen.FromHandle(browserHwnd);
                }
            }
            catch { }

            if (targetScreen == null)
            {
                targetScreen = Screen.PrimaryScreen;
            }

            Rectangle workArea = targetScreen != null
                ? targetScreen.WorkingArea
                : new Rectangle(0, 0, 1366, 768);

            double scale = GetDpiScale(browserHwnd);

            int defaultSidebarPx = Math.Max((int)(380 * scale), (int)(workArea.Width * 0.21));
            int reservePx = sidebarWidthPx > 120
                ? (sidebarWidthPx + (int)(20 * scale))
                : defaultSidebarPx;
            int maxReserve = Math.Max((int)(300 * scale), workArea.Width / 2);
            if (reservePx > maxReserve) reservePx = maxReserve;

            int browserLeft = workArea.Left;
            int browserRight = workArea.Right;
            int browserTop = workArea.Top;
            int browserBottom = workArea.Bottom;
            RECT bRect;
            if (browserHwnd != IntPtr.Zero && GetWindowRect(browserHwnd, out bRect))
            {
                if (bRect.Right - bRect.Left >= (int)(420 * scale))
                {
                    browserLeft = Math.Max(workArea.Left, bRect.Left);
                    browserRight = Math.Min(workArea.Right, bRect.Right);
                    if (browserRight <= browserLeft + (int)(320 * scale))
                    {
                        browserLeft = workArea.Left;
                        browserRight = workArea.Right;
                    }
                }
                if (bRect.Bottom - bRect.Top >= (int)(320 * scale))
                {
                    browserTop = Math.Max(workArea.Top, bRect.Top);
                    browserBottom = Math.Min(workArea.Bottom, bRect.Bottom);
                    if (browserBottom <= browserTop + (int)(240 * scale))
                    {
                        browserTop = workArea.Top;
                        browserBottom = workArea.Bottom;
                    }
                }
            }

            int sidebarBandLeft;
            int sidebarBandRight;
            if (sidebarSide == "left")
            {
                sidebarBandLeft = browserLeft;
                sidebarBandRight = Math.Min(workArea.Right, browserLeft + reservePx);
            }
            else
            {
                sidebarBandRight = browserRight;
                sidebarBandLeft = Math.Max(workArea.Left, browserRight - reservePx);
            }

            int leftSpace = sidebarBandLeft - workArea.Left;
            int rightSpace = workArea.Right - sidebarBandRight;

            int safeLeft;
            int safeWidth;
            if (rightSpace > leftSpace)
            {
                safeLeft = sidebarBandRight;
                safeWidth = rightSpace;
            }
            else
            {
                safeLeft = workArea.Left;
                safeWidth = leftSpace;
            }

            if (safeWidth < (int)(440 * scale))
            {
                safeWidth = Math.Max((int)(440 * scale), workArea.Width - reservePx);
                safeLeft = sidebarSide == "left"
                    ? Math.Min(workArea.Right - safeWidth, workArea.Left + reservePx)
                    : workArea.Left;
            }

            int marginX = (int)(16 * scale);
            int marginY = (int)(20 * scale);

            // Đồng bộ kích thước 960x640 (theo tỷ lệ DPI) giống hệt cửa sổ Google Drive Picker
            int desiredW = (int)(960 * scale);
            int maxAllowedW = Math.Max((int)(460 * scale), safeWidth - marginX * 2);
            int targetW = Math.Min(desiredW, maxAllowedW);

            int desiredH = (int)(640 * scale);
            int maxAllowedH = Math.Max((int)(360 * scale), workArea.Height - marginY * 2);
            int targetH = Math.Min(desiredH, maxAllowedH);

            // Ưu tiên căn giữa theo khung trình duyệt như Google Picker, đồng thời khóa biên không đè lên Sidebar
            int idealX = browserLeft + ((browserRight - browserLeft) - targetW) / 2;
            int minX = safeLeft + marginX;
            int maxX = safeLeft + safeWidth - marginX - targetW;
            int targetX = maxX < minX
                ? (safeLeft + Math.Max(0, (safeWidth - targetW) / 2))
                : Math.Max(minX, Math.Min(idealX, maxX));

            int idealY = browserTop + ((browserBottom - browserTop) - targetH) / 2;
            int minY = workArea.Top + marginY;
            int maxY = workArea.Bottom - marginY - targetH;
            int targetY = maxY < minY
                ? (workArea.Top + Math.Max(0, (workArea.Height - targetH) / 2))
                : Math.Max(minY, Math.Min(idealY, maxY));

            return new Rectangle(targetX, targetY, targetW, targetH);
        }

        private static double GetDpiScale(IntPtr hwnd)
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(hwnd != IntPtr.Zero ? hwnd : IntPtr.Zero))
                {
                    double s = g.DpiX / 96.0;
                    if (s >= 1.0 && s <= 3.5) return s;
                }
            }
            catch { }
            return 1.0;
        }

        private static HashSet<IntPtr> GetExplorerCabinetWindows()
        {
            HashSet<IntPtr> list = new HashSet<IntPtr>();
            try
            {
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    if (IsExplorerCabinetWindow(hWnd))
                    {
                        list.Add(hWnd);
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return list;
        }

        private static bool IsExplorerCabinetWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !IsWindow(hWnd)) return false;
            StringBuilder sb = new StringBuilder(64);
            int len = GetClassName(hWnd, sb, sb.Capacity);
            if (len <= 0) return false;
            string cls = sb.ToString();
            return string.Equals(cls, "CabinetWClass", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cls, "ExploreWClass", StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeComparablePath(string raw)
        {
            string p = NormalizeWindowsPath(raw);
            if (string.IsNullOrEmpty(p)) return "";
            return p.TrimEnd('\\', '/').ToLowerInvariant();
        }

        private static IntPtr FindExplorerWindowByFolderPath(string targetFolder)
        {
            string normTarget = NormalizeComparablePath(targetFolder);
            if (string.IsNullOrEmpty(normTarget)) return IntPtr.Zero;

            object shell = null;
            object windows = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) return IntPtr.Zero;
                shell = Activator.CreateInstance(shellType);
                windows = shellType.InvokeMember("Windows", BindingFlags.InvokeMethod, null, shell, null);
                if (windows == null) return IntPtr.Zero;

                int count = Convert.ToInt32(windows.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, windows, null));
                for (int i = 0; i < count; i++)
                {
                    object item = null;
                    try
                    {
                        item = windows.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, windows, new object[] { i });
                        if (item == null) continue;

                        IntPtr hwnd = new IntPtr(Convert.ToInt64(item.GetType().InvokeMember("HWND", BindingFlags.GetProperty, null, item, null)));
                        if (hwnd == IntPtr.Zero || !IsExplorerCabinetWindow(hwnd)) continue;

                        string itemPath = ExtractShellWindowPath(item);
                        if (!string.IsNullOrEmpty(itemPath))
                        {
                            string normItem = NormalizeComparablePath(itemPath);
                            if (string.Equals(normItem, normTarget, StringComparison.OrdinalIgnoreCase))
                            {
                                return hwnd;
                            }
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (item != null && Marshal.IsComObject(item))
                        {
                            try { Marshal.FinalReleaseComObject(item); } catch { }
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (windows != null && Marshal.IsComObject(windows))
                {
                    try { Marshal.FinalReleaseComObject(windows); } catch { }
                }
                if (shell != null && Marshal.IsComObject(shell))
                {
                    try { Marshal.FinalReleaseComObject(shell); } catch { }
                }
            }
            return IntPtr.Zero;
        }

        private static string NormalizeWindowsPath(string rawPath)
        {
            if (string.IsNullOrEmpty(rawPath)) return "";
            string s = rawPath.Trim().Trim('"', '\'').Trim();
            if (string.IsNullOrEmpty(s)) return "";

            if (s.StartsWith("\\\\file:\\", StringComparison.OrdinalIgnoreCase))
            {
                s = "\\\\" + s.Substring(8).TrimStart('\\', '/');
            }

            if (s.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Uri u;
                    if (Uri.TryCreate(s, UriKind.Absolute, out u) && u.IsFile)
                    {
                        s = u.LocalPath;
                    }
                    else
                    {
                        string unescaped = Uri.UnescapeDataString(s);
                        if (Regex.IsMatch(unescaped, @"^file://(?:localhost)?/+[a-zA-Z]:", RegexOptions.IgnoreCase))
                        {
                            s = Regex.Replace(unescaped, @"^file://(?:localhost)?/+", "", RegexOptions.IgnoreCase).Replace('/', '\\');
                        }
                        else
                        {
                            s = "\\\\" + Regex.Replace(unescaped, @"^file:/+", "", RegexOptions.IgnoreCase).Replace('/', '\\');
                        }
                    }
                }
                catch
                {
                }
            }

            if (s.StartsWith("//") && !Regex.IsMatch(s, @"^//[a-zA-Z]:"))
            {
                s = "\\\\" + s.Substring(2).Replace('/', '\\');
            }
            else if (Regex.IsMatch(s, @"^[a-zA-Z]:"))
            {
                s = s.Replace('/', '\\');
                if (s.Length == 2) s = s + "\\";
            }
            else if (s.StartsWith("\\\\"))
            {
                s = "\\\\" + s.Replace('/', '\\').TrimStart('\\');
            }

            if (s.Length > 3 && !(s.Length == 3 && s[1] == ':' && s[2] == '\\'))
            {
                s = s.TrimEnd('\\');
            }

            return s;
        }

        private static bool IsUncPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            return Regex.IsMatch(path, @"^\\\\[^\\/:*?""<>|\r\n]+");
        }

        private static string FormatExplorerQuotedPath(string winPath)
        {
            if (string.IsNullOrEmpty(winPath)) return "\"\"";
            if (winPath.Length == 3 && winPath[1] == ':' && winPath[2] == '\\')
            {
                return winPath;
            }
            return "\"" + winPath.TrimEnd('\\') + "\"";
        }

        private static Form CreateTopMostOwnerForm(Rectangle targetBounds)
        {
            Form f = new Form();
            f.TopMost = true;
            f.ShowInTaskbar = false;
            f.FormBorderStyle = FormBorderStyle.None;
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(targetBounds.X, targetBounds.Y);
            f.Size = new Size(Math.Max(1, targetBounds.Width), Math.Max(1, targetBounds.Height));
            f.Opacity = 0.0;
            f.Show();
            try { SetForegroundWindow(f.Handle); } catch { }
            f.Activate();
            return f;
        }

        private static void StartModalDialogPositioner(
            IntPtr ownerHwnd,
            Rectangle targetBounds,
            DialogWatcherState state)
        {
            uint currentPid = 0;
            try { currentPid = (uint)Process.GetCurrentProcess().Id; } catch { }
            if (currentPid == 0) return;

            Thread watcher = new Thread(delegate()
            {
                for (int attempt = 0; attempt < 120; attempt++)
                {
                    if (state != null && state.Stop) return;
                    Thread.Sleep(15);

                    IntPtr foundDlg = IntPtr.Zero;
                    try
                    {
                        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                        {
                            if (hWnd == IntPtr.Zero || hWnd == ownerHwnd || !IsWindowVisible(hWnd))
                            {
                                return true;
                            }
                            uint winPid;
                            GetWindowThreadProcessId(hWnd, out winPid);
                            if (winPid != currentPid) return true;

                            StringBuilder sb = new StringBuilder(32);
                            int len = GetClassName(hWnd, sb, sb.Capacity);
                            if (len > 0 && string.Equals(sb.ToString(), "#32770", StringComparison.Ordinal))
                            {
                                foundDlg = hWnd;
                                return false;
                            }
                            return true;
                        }, IntPtr.Zero);
                    }
                    catch { }

                    if (foundDlg != IntPtr.Zero)
                    {
                        SetWindowPos(
                            foundDlg,
                            IntPtr.Zero,
                            targetBounds.X,
                            targetBounds.Y,
                            targetBounds.Width,
                            targetBounds.Height,
                            SWP_NOZORDER | SWP_NOACTIVATE
                        );

                        int[] checks = new int[] { 40, 85 };
                        for (int cIdx = 0; cIdx < checks.Length; cIdx++)
                        {
                            Thread.Sleep(checks[cIdx]);
                            if (state != null && state.Stop) return;
                            if (!IsWindow(foundDlg) || !IsWindowVisible(foundDlg)) return;
                            if (HasWindowDriftedFromBounds(foundDlg, targetBounds))
                            {
                                SetWindowPos(
                                    foundDlg,
                                    IntPtr.Zero,
                                    targetBounds.X,
                                    targetBounds.Y,
                                    targetBounds.Width,
                                    targetBounds.Height,
                                    SWP_NOZORDER | SWP_NOACTIVATE
                                );
                            }
                        }
                        return;
                    }
                }
            });
            watcher.IsBackground = true;
            watcher.Start();
        }

        private static string PickFileModern(Form owner, string title, string initialDir)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.CheckFileExists = true;
                ofd.CheckPathExists = true;
                ofd.DereferenceLinks = true;
                ofd.Multiselect = false;
                ofd.RestoreDirectory = true;
                ofd.Filter = "All files (*.*)|*.*";
                if (!string.IsNullOrEmpty(title))
                {
                    ofd.Title = title;
                }
                if (!string.IsNullOrEmpty(initialDir) && Directory.Exists(initialDir))
                {
                    ofd.InitialDirectory = initialDir;
                }
                DialogResult dr = ofd.ShowDialog(owner);
                if (dr == DialogResult.OK && !string.IsNullOrEmpty(ofd.FileName))
                {
                    return ofd.FileName;
                }
                return null;
            }
        }

        private static string PickFolderModern(Form owner, string title, string initialDir)
        {
            IFileDialog dlg = null;
            try
            {
                dlg = (IFileDialog)(new FileOpenDialogRCW());
                uint options;
                dlg.GetOptions(out options);
                options |= FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST;
                dlg.SetOptions(options);

                if (!string.IsNullOrEmpty(title))
                {
                    dlg.SetTitle(title);
                }

                if (!string.IsNullOrEmpty(initialDir) && Directory.Exists(initialDir))
                {
                    Guid iidShellItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
                    IShellItem folderItem;
                    int hrFolder = SHCreateItemFromParsingName(initialDir, IntPtr.Zero, ref iidShellItem, out folderItem);
                    if (hrFolder == 0 && folderItem != null)
                    {
                        dlg.SetFolder(folderItem);
                    }
                }

                int hr = dlg.Show(owner != null ? owner.Handle : IntPtr.Zero);
                if (hr != 0)
                {
                    return null;
                }

                IShellItem resultItem;
                dlg.GetResult(out resultItem);
                if (resultItem == null) return null;

                string selectedPath;
                resultItem.GetDisplayName(SIGDN_FILESYSPATH, out selectedPath);
                return selectedPath;
            }
            catch
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    fbd.ShowNewFolderButton = true;
                    if (!string.IsNullOrEmpty(title))
                    {
                        fbd.Description = title;
                    }
                    if (!string.IsNullOrEmpty(initialDir) && Directory.Exists(initialDir))
                    {
                        fbd.SelectedPath = initialDir;
                    }
                    DialogResult dr = fbd.ShowDialog(owner);
                    if (dr == DialogResult.OK && !string.IsNullOrEmpty(fbd.SelectedPath))
                    {
                        return fbd.SelectedPath;
                    }
                    return null;
                }
            }
            finally
            {
                if (dlg != null)
                {
                    try { Marshal.FinalReleaseComObject(dlg); } catch { }
                }
            }
        }

        private static string ResolveInitialDirectory(string rawPath)
        {
            string cleaned = NormalizeWindowsPath(rawPath);
            if (string.IsNullOrEmpty(cleaned)) return "";
            try
            {
                if (Directory.Exists(cleaned)) return cleaned;
                if (File.Exists(cleaned))
                {
                    string dir = Path.GetDirectoryName(cleaned);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) return dir;
                }

                string parent = Path.GetDirectoryName(cleaned);
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent)) return parent;
            }
            catch
            {
            }
            return "";
        }

        private static string GetLeafDisplayName(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return "";
            string trimmed = fullPath.TrimEnd('\\', '/');
            if (trimmed.Length == 2 && trimmed[1] == ':')
            {
                return trimmed + "\\";
            }
            try
            {
                string leaf = Path.GetFileName(trimmed);
                if (!string.IsNullOrEmpty(leaf)) return leaf;
            }
            catch
            {
            }
            return fullPath;
        }

        private static string EscapeJsonString(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            StringBuilder sb = new StringBuilder(input.Length + 16);
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.AppendFormat("\\u{0:x4}", (int)c);
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            return sb.ToString();
        }

        private static string ReadNativeMessage()
        {
            Stream stdin = Console.OpenStandardInput();
            byte[] lenBytes = ReadExact(stdin, 4);
            if (lenBytes == null) return null;

            int length = BitConverter.ToInt32(lenBytes, 0);
            if (length <= 0 || length > 10 * 1024 * 1024) return null;

            byte[] msgBytes = ReadExact(stdin, length);
            if (msgBytes == null) return null;

            return Encoding.UTF8.GetString(msgBytes);
        }

        private static byte[] ReadExact(Stream stream, int count)
        {
            byte[] buffer = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int read = stream.Read(buffer, offset, count - offset);
                if (read <= 0) return null;
                offset += read;
            }
            return buffer;
        }

        private static void WriteNativeMessage(string json)
        {
            byte[] msgBytes = Encoding.UTF8.GetBytes(json);
            byte[] lenBytes = BitConverter.GetBytes(msgBytes.Length);
            Stream stdout = Console.OpenStandardOutput();
            stdout.Write(lenBytes, 0, 4);
            stdout.Write(msgBytes, 0, msgBytes.Length);
            stdout.Flush();
        }

        private static int ExtractJsonInt(string json, string key, int defaultValue)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+)");
            if (!m.Success) return defaultValue;
            int parsed;
            if (int.TryParse(m.Groups[1].Value, out parsed)) return parsed;
            return defaultValue;
        }

        private static string UnescapeRawJsonToken(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            StringBuilder sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == '\\' && i + 1 < raw.Length)
                {
                    char next = raw[++i];
                    switch (next)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 < raw.Length)
                            {
                                string hex = raw.Substring(i + 1, 4);
                                int code;
                                if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out code))
                                {
                                    sb.Append((char)code);
                                    i += 4;
                                }
                            }
                            break;
                        default:
                            sb.Append(next);
                            break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static string ExtractJsonString(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
            if (!m.Success) return "";
            return UnescapeRawJsonToken(m.Groups[1].Value);
        }

        private static List<string> ExtractJsonStringArray(string json, string key)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrEmpty(json)) return list;
            Match arrMatch = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\\[([\\s\\S]*?)\\]");
            if (!arrMatch.Success) return list;
            string inner = arrMatch.Groups[1].Value;
            MatchCollection items = Regex.Matches(inner, "\"((?:\\\\.|[^\"\\\\])*)\"");
            for (int i = 0; i < items.Count; i++)
            {
                list.Add(UnescapeRawJsonToken(items[i].Groups[1].Value));
            }
            return list;
        }
    }
}
