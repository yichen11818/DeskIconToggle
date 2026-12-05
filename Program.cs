// ============================================================================
//  桌面图标一键显隐  DeskIconToggle  (纯 Win32 原生版 / 无 WinForms)
//
//  · 启动即把桌面图标全部隐藏
//  · 只有你配置的鼠标键（左/中/右 + 可选 Ctrl/Alt/Shift）点桌面，才显示图标
//  · 图标已显示时点桌面空白 → 切回隐藏；点在图标上 → 让你正常用图标
//  · 显示后 N 秒自动回落隐藏（可关）
//  · explorer 重启 / 图标被手动恢复 → 自动重新隐藏
//  · 全部配置走托盘右键菜单，配置存 config.ini
//  · 常驻内存约 6~9 MB，无 WinForms / 无 GDI+ 托管控件
// ============================================================================
using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DeskIconToggle
{
    // ------------------------------------------------------------------ 配置
    internal sealed class Config
    {
        public bool BtnLeft;                     // 触发键可多选
        public bool BtnMiddle = true;
        public bool BtnRight;
        public bool ModCtrl;
        public bool ModAlt;
        public bool ModShift;
        public bool DesktopOnly = true;          // 只响应桌面上的点击
        public bool BlankOnly = true;            // 显示态下点在图标上不触发
        public int AutoHideSec = 8;              // 0 = 不自动
        public bool StartHidden = true;          // 启动即隐藏
        public bool KeepHidden = true;           // 被恢复后重新隐藏

        public static string ConfigPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.ini"); }
        }

        public void Load()
        {
            try
            {
                if (!File.Exists(ConfigPath)) { Save(); return; }
                foreach (string raw in File.ReadAllLines(ConfigPath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim().ToLowerInvariant();
                    string v = line.Substring(i + 1).Trim();
                    switch (k)
                    {
                        // 老格式（v1.0.1 及以前）：单选，读进来转成多选状态
                        case "triggerbutton":
                            v = v.ToLowerInvariant();
                            BtnLeft = BtnMiddle = BtnRight = false;
                            if (v == "left") BtnLeft = true;
                            else if (v == "right") BtnRight = true;
                            else BtnMiddle = true;
                            break;
                        // 新格式：三个键各自独立开关
                        case "btnleft": BtnLeft = v == "1"; break;
                        case "btnmiddle": BtnMiddle = v == "1"; break;
                        case "btnright": BtnRight = v == "1"; break;
                        case "modctrl": ModCtrl = v == "1"; break;
                        case "modalt": ModAlt = v == "1"; break;
                        case "modshift": ModShift = v == "1"; break;
                        case "desktoponly": DesktopOnly = v == "1"; break;
                        case "blankonly": BlankOnly = v == "1"; break;
                        case "autohidesec": { int n; if (int.TryParse(v, out n) && n >= 0 && n <= 3600) AutoHideSec = n; } break;
                        case "starthidden": StartHidden = v == "1"; break;
                        case "keephidden": KeepHidden = v == "1"; break;
                    }
                }
            }
            catch { }
        }

        public void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# DeskIconToggle 配置（也可用托盘右键菜单改）");
                sb.AppendLine("# 触发键可多选：1=启用，0=关闭");
                sb.AppendLine("BtnLeft=" + (BtnLeft ? 1 : 0));
                sb.AppendLine("BtnMiddle=" + (BtnMiddle ? 1 : 0));
                sb.AppendLine("BtnRight=" + (BtnRight ? 1 : 0));
                sb.AppendLine("ModCtrl=" + (ModCtrl ? 1 : 0));
                sb.AppendLine("ModAlt=" + (ModAlt ? 1 : 0));
                sb.AppendLine("ModShift=" + (ModShift ? 1 : 0));
                sb.AppendLine("DesktopOnly=" + (DesktopOnly ? 1 : 0));
                sb.AppendLine("BlankOnly=" + (BlankOnly ? 1 : 0));
                sb.AppendLine("AutoHideSec=" + AutoHideSec);
                sb.AppendLine("StartHidden=" + (StartHidden ? 1 : 0));
                sb.AppendLine("KeepHidden=" + (KeepHidden ? 1 : 0));
                File.WriteAllText(ConfigPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>触发键文字，例如 "中键+右键"</summary>
        public string ButtonText
        {
            get
            {
                string b = "";
                if (BtnLeft) b += "左键+";
                if (BtnMiddle) b += "中键+";
                if (BtnRight) b += "右键+";
                if (b.Length == 0) b = "无（仅热键）";
                else b = b.Substring(0, b.Length - 1);

                string m = "";
                if (ModCtrl) m += "Ctrl+";
                if (ModAlt) m += "Alt+";
                if (ModShift) m += "Shift+";
                if (m.Length > 0) m = m.Substring(0, m.Length - 1) + " + ";
                return m + b;
            }
        }

        /// <summary>这个鼠标键是否被设为触发键</summary>
        public bool IsTrigger(string button)
        {
            if (button == "left") return BtnLeft;
            if (button == "middle") return BtnMiddle;
            if (button == "right") return BtnRight;
            return false;
        }
    }

    // ------------------------------------------------------------------ 日志
    /// <summary>设置环境变量 DESKICON_DEBUG=1 才会写日志，平时零开销</summary>
    internal static class Log
    {
        static readonly bool on = Environment.GetEnvironmentVariable("DESKICON_DEBUG") == "1";
        static readonly string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "debug.log");
        static readonly object gate = new object();

        public static bool On { get { return on; } }

        public static void W(string s)
        {
            if (!on) return;
            try
            {
                lock (gate)
                    File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ Win32
    internal static class N
    {
        public const int WH_MOUSE_LL = 14;
        public const int WM_LBUTTONDOWN = 0x0201, WM_RBUTTONDOWN = 0x0204, WM_MBUTTONDOWN = 0x0207;
        public const int WM_APP = 0x8000;
        public const int WM_COMMAND = 0x0111, WM_DESTROY = 0x0002, WM_CLOSE = 0x0010;
        public const int WM_ENDSESSION = 0x0016, WM_NULL = 0x0000;
        public const int WM_CONTEXTMENU = 0x007B, WM_RBUTTONUP = 0x0205, WM_LBUTTONUP = 0x0202;

        public const int SW_HIDE = 0, SW_SHOW = 5;
        public const int LVM_FIRST = 0x1000, LVM_HITTEST = LVM_FIRST + 18;
        public const uint LVHT_ONITEMICON = 0x0002, LVHT_ONITEMLABEL = 0x0004, LVHT_ONITEMSTATEICON = 0x0008;
        public const uint LVHT_ONITEM = LVHT_ONITEMICON | LVHT_ONITEMLABEL | LVHT_ONITEMSTATEICON;
        public const uint GA_ROOT = 2;

        public const uint PROCESS_VM_OPERATION = 0x0008, PROCESS_VM_READ = 0x0010, PROCESS_VM_WRITE = 0x0020, PROCESS_QUERY_INFORMATION = 0x0400;
        public const uint MEM_COMMIT = 0x1000, MEM_RESERVE = 0x2000, MEM_RELEASE = 0x8000, PAGE_READWRITE = 0x04;

        public const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12;

        // 菜单标志
        public const uint MF_STRING = 0x0000, MF_POPUP = 0x0010, MF_SEPARATOR = 0x0800;
        public const uint MF_CHECKED = 0x0008, MF_UNCHECKED = 0x0000, MF_GRAYED = 0x0001;
        public const uint TPM_RIGHTBUTTON = 0x0002, TPM_BOTTOMALIGN = 0x0020, TPM_LEFTALIGN = 0x0000;
        public const uint TPM_RETURNCMD = 0x0100;   // 必须加，否则返回值是 TRUE 而不是菜单项 ID

        // 托盘
        public const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2;
        public const uint NIF_MESSAGE = 0x01, NIF_ICON = 0x02, NIF_TIP = 0x04, NIF_STATE = 0x08, NIF_INFO = 0x10;
        public const uint NIIF_INFO = 0x01;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int x; public int y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt; public int mouseData; public int flags; public int time; public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct LVHITTESTINFO
        {
            public POINT pt; public uint flags; public int iItem; public int iSubItem; public int iGroup;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct NOTIFYICONDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uID;
            public uint uFlags;
            public uint uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
            public uint dwState;
            public uint dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
            public uint uVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
            public uint dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int left, top, right, bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct ICONINFO
        {
            public bool fIcon; public int xHotspot; public int yHotspot;
            public IntPtr hbmMask; public IntPtr hbmColor;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSG
        {
            public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam;
            public uint time; public POINT pt; public uint lPrivate;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WNDCLASSEX
        {
            public uint cbSize;
            public uint style;
            public WndProcDelegate lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public string lpszMenuName;
            public string lpszClassName;
            public IntPtr hIconSm;
        }

        public delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr CreateWindowEx(int exStyle, string cls, string name, int style,
            int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")]
        public static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        public static extern bool DestroyWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern bool GetMessage(out MSG msg, IntPtr hWnd, uint min, uint max);
        [DllImport("user32.dll")]
        public static extern bool TranslateMessage(ref MSG msg);
        [DllImport("user32.dll")]
        public static extern IntPtr DispatchMessage(ref MSG msg);
        [DllImport("user32.dll")]
        public static extern void PostQuitMessage(int code);
        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")]
        public static extern void PostThreadMessage(uint tid, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();
        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
        [DllImport("user32.dll")]
        public static extern IntPtr SetFocus(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern IntPtr SetActiveWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
        [DllImport("user32.dll")]
        public static extern bool SwitchToThisWindow(IntPtr hWnd, bool altTab);
        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        public const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_SHIFT = 0x0004, MOD_NOREPEAT = 0x4000;
        public const int WM_HOTKEY = 0x0312;
        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
        [DllImport("user32.dll")]
        public static extern bool SetTimer(IntPtr hWnd, IntPtr id, uint ms, IntPtr proc);
        [DllImport("user32.dll")]
        public static extern bool KillTimer(IntPtr hWnd, IntPtr id);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string name);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string cls, string win);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string win);
        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT pt);
        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT rc);
        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool AppendMenu(IntPtr hMenu, uint flags, IntPtr id, string text);
        [DllImport("user32.dll")]
        public static extern bool DestroyMenu(IntPtr hMenu);
        [DllImport("user32.dll")]
        public static extern int TrackPopupMenuEx(IntPtr hMenu, uint flags, int x, int y, IntPtr hWnd, IntPtr tpm);
        [DllImport("user32.dll")]
        public static extern bool SetMenuDefaultItem(IntPtr hMenu, uint item, uint byPos);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern bool Shell_NotifyIcon(uint msg, ref NOTIFYICONDATA data);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bits, byte[] bitsPtr);
        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateSolidBrush(uint color);
        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr hdc);
        [DllImport("user32.dll")]
        public static extern int FillRect(IntPtr hdc, ref RECT rc, IntPtr brush);
        [DllImport("gdi32.dll")]
        public static extern bool Ellipse(IntPtr hdc, int l, int t, int r, int b);
        [DllImport("gdi32.dll")]
        public static extern IntPtr GetStockObject(int i);

        [DllImport("user32.dll")]
        public static extern IntPtr CreateIconIndirect(ref ICONINFO info);
        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr VirtualAllocEx(IntPtr hProc, IntPtr addr, IntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool VirtualFreeEx(IntPtr hProc, IntPtr addr, IntPtr size, uint type);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteProcessMemory(IntPtr hProc, IntPtr addr, byte[] buf, IntPtr size, out IntPtr written);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadProcessMemory(IntPtr hProc, IntPtr addr, byte[] buf, IntPtr size, out IntPtr read);
        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr h);
        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    }

    // ------------------------------------------------------------ 桌面图标控制
    internal static class Desk
    {
        static IntPtr cached;

        public static IntPtr ListView()
        {
            if (cached != IntPtr.Zero && N.IsWindow(cached)) return cached;
            cached = Resolve();
            return cached;
        }

        static IntPtr Resolve()
        {
            IntPtr pm = N.FindWindow("Progman", null);
            IntPtr dv = IntPtr.Zero;
            if (pm != IntPtr.Zero) dv = N.FindWindowEx(pm, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (dv == IntPtr.Zero)
            {
                IntPtr host = IntPtr.Zero;
                N.EnumWindows(delegate (IntPtr h, IntPtr l)
                {
                    if (N.FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) { host = h; return false; }
                    return true;
                }, IntPtr.Zero);
                if (host != IntPtr.Zero) dv = N.FindWindowEx(host, IntPtr.Zero, "SHELLDLL_DefView", null);
            }
            if (dv == IntPtr.Zero) return IntPtr.Zero;
            return N.FindWindowEx(dv, IntPtr.Zero, "SysListView32", null);
        }

        public static bool IsVisible()
        {
            IntPtr lv = ListView();
            if (lv == IntPtr.Zero) return true;
            return N.IsWindowVisible(lv);
        }

        public static bool SetVisible(bool visible)
        {
            IntPtr lv = ListView();
            if (lv == IntPtr.Zero) return false;
            N.ShowWindow(lv, visible ? N.SW_SHOW : N.SW_HIDE);
            return true;
        }

        /// <summary>该屏幕坐标是否落在某个桌面图标上</summary>
        public static bool OnIcon(int x, int y)
        {
            IntPtr lv = ListView();
            if (lv == IntPtr.Zero) return false;
            // 屏幕坐标 → ListView 客户区坐标（副屏在左/上方时两者有偏移）
            N.RECT wr;
            int cx = x, cy = y;
            if (N.GetWindowRect(lv, out wr)) { cx = x - wr.left; cy = y - wr.top; }

            uint pid;
            N.GetWindowThreadProcessId(lv, out pid);
            if (pid == 0) return false;

            IntPtr hProc = N.OpenProcess(N.PROCESS_VM_OPERATION | N.PROCESS_VM_READ | N.PROCESS_VM_WRITE | N.PROCESS_QUERY_INFORMATION, false, pid);
            if (hProc == IntPtr.Zero) return false;

            int size = Marshal.SizeOf(typeof(N.LVHITTESTINFO));
            IntPtr remote = IntPtr.Zero;
            try
            {
                remote = N.VirtualAllocEx(hProc, IntPtr.Zero, (IntPtr)size, N.MEM_COMMIT | N.MEM_RESERVE, N.PAGE_READWRITE);
                if (remote == IntPtr.Zero) return false;

                N.LVHITTESTINFO info = new N.LVHITTESTINFO();
                info.pt.x = cx; info.pt.y = cy;

                byte[] buf = new byte[size];
                IntPtr local = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(info, local, false);
                    Marshal.Copy(local, buf, 0, size);
                }
                finally { Marshal.FreeHGlobal(local); }

                IntPtr wrote;
                if (!N.WriteProcessMemory(hProc, remote, buf, (IntPtr)size, out wrote)) return false;

                N.SendMessage(lv, N.LVM_HITTEST, IntPtr.Zero, remote);

                byte[] outBuf = new byte[size];
                IntPtr got;
                if (!N.ReadProcessMemory(hProc, remote, outBuf, (IntPtr)size, out got)) return false;

                IntPtr lb = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.Copy(outBuf, 0, lb, size);
                    N.LVHITTESTINFO res = (N.LVHITTESTINFO)Marshal.PtrToStructure(lb, typeof(N.LVHITTESTINFO));
                    return res.iItem >= 0 && (res.flags & N.LVHT_ONITEM) != 0;
                }
                finally { Marshal.FreeHGlobal(lb); }
            }
            catch { return false; }
            finally
            {
                if (remote != IntPtr.Zero) N.VirtualFreeEx(hProc, remote, IntPtr.Zero, N.MEM_RELEASE);
                N.CloseHandle(hProc);
            }
        }

        /// <summary>该屏幕坐标是否点在桌面上</summary>
        public static bool IsDesktopPoint(int x, int y)
        {
            N.POINT p = new N.POINT();
            p.x = x; p.y = y;
            IntPtr h = N.WindowFromPoint(p);
            if (h == IntPtr.Zero) return false;

            StringBuilder sb = new StringBuilder(256);
            N.GetClassName(h, sb, sb.Capacity);
            string c = sb.ToString();
            if (c == "Progman" || c == "WorkerW" || c == "SysListView32" || c == "SHELLDLL_DefView") return true;

            IntPtr root = N.GetAncestor(h, N.GA_ROOT);
            if (root == IntPtr.Zero || root == h) return false;
            sb.Length = 0;
            N.GetClassName(root, sb, sb.Capacity);
            c = sb.ToString();
            return c == "Progman" || c == "WorkerW" || c == "SHELLDLL_DefView";
        }
    }

    // ------------------------------------------------------------------ 主程序
    internal sealed class App
    {
        // --- 菜单命令 ID ---
        const int ID_SHOW = 1001, ID_HIDE = 1002;
        const int ID_BTN_LEFT = 1010, ID_BTN_MID = 1011, ID_BTN_RIGHT = 1012;
        const int ID_MOD_CTRL = 1020, ID_MOD_ALT = 1021, ID_MOD_SHIFT = 1022;
        const int ID_OPT_DESKTOP = 1030, ID_OPT_BLANK = 1031, ID_OPT_START = 1032, ID_OPT_KEEP = 1033;
        const int ID_AUTO_BASE = 1040;   // 1040..1046 → 0/3/5/8/12/20/30 秒
        const int ID_AUTOSTART = 1050;
        const int ID_EXIT = 1100;

        static readonly int[] AutoValues = new int[] { 0, 3, 5, 8, 12, 20, 30 };

        const uint TIMER_AUTOHIDE = 1;
        const uint TIMER_GUARD = 2;

        readonly Config cfg = new Config();
        readonly IntPtr hwnd;
        IntPtr hHook;
        N.LowLevelMouseProc hookProc;       // 必须留字段，否则被 GC 回收导致崩溃
        N.WndProcDelegate wndProc;          // 同上
        IntPtr iconOn, iconOff;
        uint WM_TASKBARCREATED;
        bool userWantsShown;
        int lastState = -1;

        public App(IntPtr hwnd_)
        {
            hwnd = hwnd_;
            cfg.Load();
            iconOn = MakeIcon(true);
            iconOff = MakeIcon(false);
            AddTray();

            N.SetTimer(hwnd, (IntPtr)TIMER_GUARD, 2000, IntPtr.Zero);

            if (cfg.StartHidden) ApplyHidden(false);
            Refresh();

            InstallHook();
            InstallHotKey();
            ShowFirstRunTip();
            Log.W("AppCtx ready. hook=" + hHook + " button=" + cfg.ButtonText
                  + " desktopOnly=" + cfg.DesktopOnly + " blankOnly=" + cfg.BlankOnly
                  + " autoHide=" + cfg.AutoHideSec + " startHidden=" + cfg.StartHidden);
        }

        const int ID_HOTKEY_TOGGLE = 1;
        const uint HOTKEY_VK_D = 0x44;

        void InstallHotKey()
        {
            // Ctrl+Alt+D 全局切换：托盘图标被系统折叠时也能用
            bool ok = N.RegisterHotKey(hwnd, ID_HOTKEY_TOGGLE,
                N.MOD_CONTROL | N.MOD_ALT | N.MOD_NOREPEAT, HOTKEY_VK_D);
            Log.W("RegisterHotKey Ctrl+Alt+D => " + ok + " err=" + Marshal.GetLastWin32Error());
        }

        // ---------------- 托盘 ----------------
        void AddTray()
        {
            N.NOTIFYICONDATA d = NewNid();
            d.uFlags = N.NIF_MESSAGE | N.NIF_ICON | N.NIF_TIP;
            d.uCallbackMessage = N.WM_APP + 1;
            d.hIcon = iconOff;
            d.szTip = "桌面图标显隐";
            N.Shell_NotifyIcon(N.NIM_ADD, ref d);
        }

        /// <summary>首次运行弹一次气泡，告诉用户触发方式和退出位置</summary>
        void ShowFirstRunTip()
        {
            try
            {
                string flag = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".tip_shown");
                if (File.Exists(flag)) return;

                N.NOTIFYICONDATA d = NewNid();
                d.uFlags = N.NIF_INFO;
                d.szInfoTitle = "桌面图标显隐已在运行";
                d.szInfo = "中键点桌面空白 → 显示图标。" +
                           "本图标可能在任务栏 ^ 折叠区里，右键它可设置或退出。" +
                           "也可以用全局热键 Ctrl+Alt+D 直接切换。";
                d.dwInfoFlags = N.NIIF_INFO;
                N.Shell_NotifyIcon(N.NIM_MODIFY, ref d);
                File.WriteAllText(flag, "1");
            }
            catch { }
        }

        N.NOTIFYICONDATA NewNid()
        {
            N.NOTIFYICONDATA d = new N.NOTIFYICONDATA();
            d.cbSize = Marshal.SizeOf(typeof(N.NOTIFYICONDATA));
            d.hWnd = hwnd;
            d.uID = 1;
            d.szTip = "";
            d.szInfo = "";
            d.szInfoTitle = "";
            return d;
        }

        void RemoveTray()
        {
            N.NOTIFYICONDATA d = NewNid();
            N.Shell_NotifyIcon(N.NIM_DELETE, ref d);
        }

        void Refresh()
        {
            bool vis = Desk.IsVisible();
            int s = vis ? 1 : 0;
            if (s == lastState) return;
            lastState = s;

            N.NOTIFYICONDATA d = NewNid();
            d.uFlags = N.NIF_ICON | N.NIF_TIP;
            d.hIcon = vis ? iconOn : iconOff;
            string tip = vis ? "桌面图标显隐 — 已显示" : "桌面图标显隐 — 已隐藏（" + cfg.ButtonText + "）";
            if (tip.Length > 120) tip = tip.Substring(0, 120);
            d.szTip = tip;
            N.Shell_NotifyIcon(N.NIM_MODIFY, ref d);
        }

        void ForceRefresh() { lastState = -1; Refresh(); }

        // ---------------- 菜单 ----------------
        void ShowMenu()
        {
            IntPtr menu = N.CreatePopupMenu();
            try
            {
                bool vis = Desk.IsVisible();

                N.AppendMenu(menu, N.MF_STRING | N.MF_GRAYED, (IntPtr)0, vis ? "状态：图标已显示" : "状态：图标已隐藏");
                N.AppendMenu(menu, N.MF_SEPARATOR, (IntPtr)0, null);
                N.AppendMenu(menu, N.MF_STRING, (IntPtr)ID_SHOW, "显示桌面图标");
                N.AppendMenu(menu, N.MF_STRING, (IntPtr)ID_HIDE, "隐藏桌面图标");
                N.AppendMenu(menu, N.MF_SEPARATOR, (IntPtr)0, null);

                // 触发键（可多选）
                IntPtr mBtn = N.CreatePopupMenu();
                N.AppendMenu(mBtn, Flag(cfg.BtnLeft) | N.MF_STRING, (IntPtr)ID_BTN_LEFT, "左键");
                N.AppendMenu(mBtn, Flag(cfg.BtnMiddle) | N.MF_STRING, (IntPtr)ID_BTN_MID, "中键");
                N.AppendMenu(mBtn, Flag(cfg.BtnRight) | N.MF_STRING, (IntPtr)ID_BTN_RIGHT, "右键");
                N.AppendMenu(menu, N.MF_POPUP, mBtn, "触发键（可多选）");

                // 修饰键（可多选）
                IntPtr mMod = N.CreatePopupMenu();
                N.AppendMenu(mMod, Flag(cfg.ModCtrl) | N.MF_STRING, (IntPtr)ID_MOD_CTRL, "Ctrl");
                N.AppendMenu(mMod, Flag(cfg.ModAlt) | N.MF_STRING, (IntPtr)ID_MOD_ALT, "Alt");
                N.AppendMenu(mMod, Flag(cfg.ModShift) | N.MF_STRING, (IntPtr)ID_MOD_SHIFT, "Shift");
                N.AppendMenu(menu, N.MF_POPUP, mMod, "需同时按住（可多选）");

                // 选项
                IntPtr mOpt = N.CreatePopupMenu();
                N.AppendMenu(mOpt, Flag(cfg.DesktopOnly) | N.MF_STRING, (IntPtr)ID_OPT_DESKTOP, "只对桌面上的点击生效");
                N.AppendMenu(mOpt, Flag(cfg.BlankOnly) | N.MF_STRING, (IntPtr)ID_OPT_BLANK, "点在图标上不触发隐藏");
                N.AppendMenu(mOpt, N.MF_SEPARATOR, (IntPtr)0, null);
                N.AppendMenu(mOpt, Flag(cfg.StartHidden) | N.MF_STRING, (IntPtr)ID_OPT_START, "启动时隐藏图标");
                N.AppendMenu(mOpt, Flag(cfg.KeepHidden) | N.MF_STRING, (IntPtr)ID_OPT_KEEP, "被恢复后自动重新隐藏");
                N.AppendMenu(menu, N.MF_POPUP, mOpt, "选项");

                // 自动隐藏
                IntPtr mAuto = N.CreatePopupMenu();
                for (int i = 0; i < AutoValues.Length; i++)
                {
                    string label = AutoValues[i] == 0 ? "不自动（再按一次收起）" : AutoValues[i] + " 秒";
                    N.AppendMenu(mAuto, Flag(cfg.AutoHideSec == AutoValues[i]) | N.MF_STRING, (IntPtr)(ID_AUTO_BASE + i), label);
                }
                N.AppendMenu(menu, N.MF_POPUP, mAuto, "显示后自动隐藏");

                N.AppendMenu(menu, N.MF_SEPARATOR, (IntPtr)0, null);
                N.AppendMenu(menu, Flag(IsAutoStart()) | N.MF_STRING, (IntPtr)ID_AUTOSTART, "开机自动启动");
                N.AppendMenu(menu, N.MF_SEPARATOR, (IntPtr)0, null);
                N.AppendMenu(menu, N.MF_STRING, (IntPtr)ID_EXIT, "退出");

                N.POINT pt;
                N.GetCursorPos(out pt);
                BringToForeground();

                int cmd = N.TrackPopupMenuEx(menu, N.TPM_RIGHTBUTTON | N.TPM_LEFTALIGN | N.TPM_RETURNCMD, pt.x, pt.y, hwnd, IntPtr.Zero);
                N.PostMessage(hwnd, N.WM_NULL, IntPtr.Zero, IntPtr.Zero);
                Log.W("menu cmd=" + cmd);
                if (cmd > 0) OnCommand(cmd);
            }
            finally { N.DestroyMenu(menu); }
        }

        static uint Flag(bool on) { return on ? N.MF_CHECKED : N.MF_UNCHECKED; }

        /// <summary>把消息窗口临时提到前台，否则 TrackPopupMenu 的菜单会立刻消失</summary>
        void BringToForeground()
        {
            try
            {
                IntPtr fg = N.GetForegroundWindow();
                uint fgPid;
                uint fgThread = fg == IntPtr.Zero ? 0 : N.GetWindowThreadProcessId(fg, out fgPid);
                uint myThread = N.GetCurrentThreadId();
                bool attached = false;
                if (fgThread != 0 && fgThread != myThread)
                    attached = N.AttachThreadInput(myThread, fgThread, true);

                N.SetForegroundWindow(hwnd);
                N.SetActiveWindow(hwnd);
                N.SetFocus(hwnd);

                // 仍然不是前台时：模拟一次 Alt 键（系统因此发放前台权限），再切换
                if (N.GetForegroundWindow() != hwnd)
                {
                    N.keybd_event(0x12 /*VK_MENU*/, 0, 0, IntPtr.Zero);
                    N.SwitchToThisWindow(hwnd, false);
                    N.SetForegroundWindow(hwnd);
                    N.keybd_event(0x12, 0, 2 /*KEYUP*/, IntPtr.Zero);
                }

                if (attached) N.AttachThreadInput(myThread, fgThread, false);
            }
            catch { }
        }

        void OnCommand(int id)
        {
            switch (id)
            {
                case ID_SHOW: ShowTemporary(); break;
                case ID_HIDE: ApplyHidden(true); break;
                case ID_BTN_LEFT: cfg.BtnLeft = !cfg.BtnLeft; cfg.Save(); ForceRefresh(); break;
                case ID_BTN_MID: cfg.BtnMiddle = !cfg.BtnMiddle; cfg.Save(); ForceRefresh(); break;
                case ID_BTN_RIGHT: cfg.BtnRight = !cfg.BtnRight; cfg.Save(); ForceRefresh(); break;
                case ID_MOD_CTRL: cfg.ModCtrl = !cfg.ModCtrl; cfg.Save(); ForceRefresh(); break;
                case ID_MOD_ALT: cfg.ModAlt = !cfg.ModAlt; cfg.Save(); ForceRefresh(); break;
                case ID_MOD_SHIFT: cfg.ModShift = !cfg.ModShift; cfg.Save(); ForceRefresh(); break;
                case ID_OPT_DESKTOP: cfg.DesktopOnly = !cfg.DesktopOnly; cfg.Save(); ForceRefresh(); break;
                case ID_OPT_BLANK: cfg.BlankOnly = !cfg.BlankOnly; cfg.Save(); ForceRefresh(); break;
                case ID_OPT_START: cfg.StartHidden = !cfg.StartHidden; cfg.Save(); ForceRefresh(); break;
                case ID_OPT_KEEP: cfg.KeepHidden = !cfg.KeepHidden; cfg.Save(); ForceRefresh(); break;
                case ID_AUTOSTART: ToggleAutoStart(); ForceRefresh(); break;
                case ID_EXIT: ExitApp(); break;
                default:
                    if (id >= ID_AUTO_BASE && id < ID_AUTO_BASE + AutoValues.Length)
                    {
                        cfg.AutoHideSec = AutoValues[id - ID_AUTO_BASE];
                        cfg.Save();
                        ForceRefresh();
                    }
                    break;
            }
        }

        // ---------------- 显隐 ----------------
        void ApplyHidden(bool byUser)
        {
            userWantsShown = false;
            N.KillTimer(hwnd, (IntPtr)TIMER_AUTOHIDE);
            Desk.SetVisible(false);
            ForceRefresh();
        }

        void ShowTemporary()
        {
            userWantsShown = true;
            Desk.SetVisible(true);
            ForceRefresh();
            N.KillTimer(hwnd, (IntPtr)TIMER_AUTOHIDE);
            if (cfg.AutoHideSec > 0)
                N.SetTimer(hwnd, (IntPtr)TIMER_AUTOHIDE, (uint)(cfg.AutoHideSec * 1000), IntPtr.Zero);
        }

        void ToggleFromPoint(int x, int y)
        {
            bool vis = Desk.IsVisible();
            Log.W("ToggleFromPoint @" + x + "," + y + " vis=" + vis);
            if (vis)
            {
                bool onIcon = cfg.BlankOnly && Desk.OnIcon(x, y);
                Log.W("  blankOnly=" + cfg.BlankOnly + " onIcon=" + onIcon);
                if (onIcon) return;   // 点在图标上 → 交给资源管理器
                ApplyHidden(true);
                Log.W("  -> HIDDEN");
            }
            else
            {
                ShowTemporary();
                Log.W("  -> VISIBLE");
            }
        }

        // ---------------- 钩子 ----------------
        void InstallHook()
        {
            hookProc = HookProc;
            // 低级鼠标钩子的回调在本进程内执行，hMod 传当前 exe 模块句柄即可
            hHook = N.SetWindowsHookEx(N.WH_MOUSE_LL, hookProc, N.GetModuleHandle(null), 0);
            if (hHook == IntPtr.Zero)
            {
                Log.W("SetWindowsHookEx(exe) 失败 err=" + Marshal.GetLastWin32Error() + "，改用 NULL 模块句柄重试");
                hHook = N.SetWindowsHookEx(N.WH_MOUSE_LL, hookProc, IntPtr.Zero, 0);
            }
            Log.W("InstallHook => " + hHook + " err=" + Marshal.GetLastWin32Error());
        }

        static bool Down(int vk) { return (N.GetAsyncKeyState(vk) & 0x8000) != 0; }

        IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0)
                {
                    int msg = (int)wParam;
                    string btn = null;
                    if (msg == N.WM_LBUTTONDOWN) btn = "left";
                    else if (msg == N.WM_RBUTTONDOWN) btn = "right";
                    else if (msg == N.WM_MBUTTONDOWN) btn = "middle";

                    if (btn != null && cfg.IsTrigger(btn))
                    {
                        if (cfg.ModCtrl == Down(N.VK_CONTROL) &&
                            cfg.ModAlt == Down(N.VK_MENU) &&
                            cfg.ModShift == Down(N.VK_SHIFT))
                        {
                            N.MSLLHOOKSTRUCT ms = (N.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(N.MSLLHOOKSTRUCT));
                            int x = ms.pt.x, y = ms.pt.y;
                            bool onDesk = Desk.IsDesktopPoint(x, y);
                            Log.W("hit " + btn + " @" + x + "," + y + " onDesk=" + onDesk);
                            if (!cfg.DesktopOnly || onDesk)
                            {
                                // 投递到 UI 线程处理，保证钩子回调尽快返回（系统对 LL 钩子有超时惩罚）
                                N.PostMessage(hwnd, N.WM_APP + 2, (IntPtr)x, (IntPtr)y);
                            }
                        }
                    }
                }
            }
            catch { }
            return N.CallNextHookEx(hHook, nCode, wParam, lParam);
        }

        // ---------------- 消息 ----------------
        public IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr w, IntPtr l)
        {
            try
            {
                if (msg == N.WM_APP + 1)          // 托盘图标事件
                {
                    int ev = (int)(l.ToInt64() & 0xFFFF);
                    if (ev == N.WM_RBUTTONUP || ev == N.WM_CONTEXTMENU)
                    {
                        ShowMenu();
                        return IntPtr.Zero;
                    }
                    if (ev == N.WM_LBUTTONUP)
                    {
                        if (Desk.IsVisible()) ApplyHidden(true); else ShowTemporary();
                        return IntPtr.Zero;
                    }
                    return IntPtr.Zero;
                }
                if (msg == N.WM_APP + 2)          // 钩子命中
                {
                    Log.W("WM_APP+2 toggle @" + w.ToInt64() + "," + l.ToInt64());
                    ToggleFromPoint((int)w.ToInt64(), (int)l.ToInt64());
                    return IntPtr.Zero;
                }
                if (msg == N.WM_APP + 3)          // 外部 exit 命令
                {
                    Log.W("收到 exit 请求，退出");
                    ExitApp();
                    return IntPtr.Zero;
                }
                if (msg == (uint)N.WM_HOTKEY)     // 全局热键切换
                {
                    Log.W("热键触发");
                    if (Desk.IsVisible()) ApplyHidden(true); else ShowTemporary();
                    return IntPtr.Zero;
                }
                if (msg == 0x0113)                // WM_TIMER
                {
                    if (w.ToInt64() == TIMER_AUTOHIDE)
                    {
                        N.KillTimer(hwnd, (IntPtr)TIMER_AUTOHIDE);
                        if (!Desk.IsVisible()) { /* 已隐藏 */ }
                        else { ApplyHidden(false); }
                    }
                    else if (w.ToInt64() == TIMER_GUARD)
                    {
                        Guard();
                    }
                    return IntPtr.Zero;
                }
                if (msg == N.WM_ENDSESSION)       // 关机/注销：把图标还原，别留后遗症
                {
                    Desk.SetVisible(true);
                    return IntPtr.Zero;
                }
                if (msg == N.WM_DESTROY)
                {
                    N.PostQuitMessage(0);
                    return IntPtr.Zero;
                }
                if (WM_TASKBARCREATED != 0 && msg == WM_TASKBARCREATED)
                {
                    AddTray();                    // explorer 重启后恢复托盘图标
                    ForceRefresh();
                    return IntPtr.Zero;
                }
            }
            catch { }
            return N.DefWindowProc(hWnd, msg, w, l);
        }

        void Guard()
        {
            try
            {
                if (!cfg.KeepHidden) return;
                if (userWantsShown) return;
                IntPtr lv = Desk.ListView();
                if (lv == IntPtr.Zero) return;
                if (N.IsWindowVisible(lv)) N.ShowWindow(lv, N.SW_HIDE);
                Refresh();
            }
            catch { }
        }

        // ---------------- 自启动 ----------------
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string AppName = "DeskIconToggle";

        static bool IsAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                    return k != null && k.GetValue(AppName) != null;
            }
            catch { return false; }
        }

        void ToggleAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (IsAutoStart()) k.DeleteValue(AppName, false);
                    else k.SetValue(AppName, "\"" + Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DeskIconToggle.exe") + "\"");
                }
            }
            catch { }
        }

        // ---------------- 退出 ----------------
        void ExitApp()
        {
            Cleanup();
            N.DestroyWindow(hwnd);
        }

        public void Cleanup()
        {
            try { if (hHook != IntPtr.Zero) N.UnhookWindowsHookEx(hHook); } catch { }
            hHook = IntPtr.Zero;
            try { N.UnregisterHotKey(hwnd, ID_HOTKEY_TOGGLE); } catch { }
            try { N.KillTimer(hwnd, (IntPtr)TIMER_AUTOHIDE); N.KillTimer(hwnd, (IntPtr)TIMER_GUARD); } catch { }
            try { RemoveTray(); } catch { }
            try { if (iconOn != IntPtr.Zero) N.DestroyIcon(iconOn); } catch { }
            try { if (iconOff != IntPtr.Zero) N.DestroyIcon(iconOff); } catch { }
            iconOn = iconOff = IntPtr.Zero;
            // 退出时还原图标，避免留下"看不见图标"的后遗症
            try { Desk.SetVisible(true); } catch { }
        }

        public void SetTaskbarCreatedMsg(uint m) { WM_TASKBARCREATED = m; }

        // ---------------- 图标（GDI 手绘，无 GDI+） ----------------
        static IntPtr MakeIcon(bool visible)
        {
            const int SZ = 16;
            IntPtr screen = N.GetDC(IntPtr.Zero);
            IntPtr mem = N.CreateCompatibleDC(screen);
            IntPtr color = N.CreateCompatibleBitmap(screen, SZ, SZ);
            IntPtr oldBmp = N.SelectObject(mem, color);

            N.RECT rc;
            rc.left = 0; rc.top = 0; rc.right = SZ; rc.bottom = SZ;
            IntPtr bg = N.CreateSolidBrush(0x00000000);
            N.FillRect(mem, ref rc, bg);
            N.DeleteObject(bg);

            uint col = visible ? (uint)0x0043A02E : (uint)0x00808080; // COLORREF: 0x00BBGGRR
            IntPtr br = N.CreateSolidBrush(col);
            IntPtr oldBr = N.SelectObject(mem, br);
            IntPtr oldPen = N.SelectObject(mem, N.GetStockObject(8 /*NULL_PEN*/));
            N.Ellipse(mem, 1, 1, SZ - 1, SZ - 1);
            N.SelectObject(mem, oldPen);
            N.SelectObject(mem, oldBr);
            N.DeleteObject(br);

            N.SelectObject(mem, oldBmp);
            N.DeleteDC(mem);
            N.ReleaseDC(IntPtr.Zero, screen);

            // 掩码位图：圆外设 1（透明），圆内 0（不透明）
            int stride = ((SZ + 15) / 16) * 2;   // 单色位图行按 2 字节对齐
            byte[] maskBits = new byte[stride * SZ];
            for (int y = 0; y < SZ; y++)
            {
                for (int x = 0; x < SZ; x++)
                {
                    double dx = x - SZ / 2.0 + 0.5;
                    double dy = y - SZ / 2.0 + 0.5;
                    bool inside = (dx * dx + dy * dy) <= 45.0;   // 半径 ~6.7
                    if (!inside)
                        maskBits[y * stride + (x >> 3)] |= (byte)(0x80 >> (x & 7));
                }
            }
            IntPtr mask = N.CreateBitmap(SZ, SZ, 1, 1, maskBits);

            N.ICONINFO ii = new N.ICONINFO();
            ii.fIcon = true;
            ii.hbmMask = mask;
            ii.hbmColor = color;
            IntPtr icon = N.CreateIconIndirect(ref ii);

            N.DeleteObject(color);
            N.DeleteObject(mask);
            return icon;
        }
    }

    // ------------------------------------------------------------------ 入口
    internal static class Program
    {
        const string CLS = "DeskIconToggleWnd";
        // 静态持有，防止委托被 GC 回收后原生回调悬空
        static N.WndProcDelegate keepWndProc;
        static System.Threading.Mutex keepMutex;

        /// <summary>找到已运行实例的消息窗口（按窗口类名，比 FindWindow 可靠）</summary>
        static IntPtr FindAppWindow()
        {
            IntPtr found = IntPtr.Zero;
            N.EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                StringBuilder sb = new StringBuilder(256);
                N.GetClassName(h, sb, sb.Capacity);
                if (sb.ToString() == CLS) { found = h; return false; }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        [STAThread]
        static int Main(string[] args)
        {
            try { N.SetProcessDPIAware(); } catch { }

            // 命令行模式（不常驻，执行完即退）
            if (args.Length > 0)
            {
                string a = args[0].ToLowerInvariant().TrimStart('-', '/');
                if (a == "hide") { Desk.SetVisible(false); return 0; }
                if (a == "show") { Desk.SetVisible(true); return 0; }
                if (a == "toggle") { Desk.SetVisible(!Desk.IsVisible()); return 0; }
                if (a == "status") return Desk.IsVisible() ? 1 : 0;
                if (a == "exit" || a == "quit" || a == "stop")
                {
                    // 通知正在运行的实例退出（不依赖托盘图标，托盘被系统折叠时也能退）
                    IntPtr h = FindAppWindow();
                    if (h == IntPtr.Zero) return 0;
                    N.PostMessage(h, (uint)(N.WM_APP + 3), IntPtr.Zero, IntPtr.Zero);
                    for (int i = 0; i < 40; i++)
                    {
                        System.Threading.Thread.Sleep(100);
                        if (FindAppWindow() == IntPtr.Zero) return 0;
                    }
                    return 1;   // 超时未退出
                }
            }

            // 单实例
            bool created;
            using (System.Threading.Mutex mutex = new System.Threading.Mutex(true, "DeskIconToggle_Native_5b2e", out created))
            {
                if (!created) return 0;

                App app = null;
                N.WndProcDelegate proc = delegate (IntPtr h, uint m, IntPtr w, IntPtr l)
                {
                    // WM_CREATE/WM_NCCREATE 会早于 App 构造到达，必须挡住
                    App a = app;
                    if (a == null) return N.DefWindowProc(h, m, w, l);
                    try { return a.WndProc(h, m, w, l); }
                    catch { return N.DefWindowProc(h, m, w, l); }
                };
                keepWndProc = proc;

                IntPtr hInst = N.GetModuleHandle(null);
                N.WNDCLASSEX wc = new N.WNDCLASSEX();
                wc.cbSize = (uint)Marshal.SizeOf(typeof(N.WNDCLASSEX));
                wc.lpfnWndProc = proc;
                wc.hInstance = hInst;
                wc.lpszClassName = CLS;
                wc.style = 0;

                if (N.RegisterClassEx(ref wc) == 0) return 1;

                // 隐藏的消息窗口（HWND_MESSAGE 父窗口 = -3）
                IntPtr hwnd = N.CreateWindowEx(0, CLS, "DeskIconToggle", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, hInst, IntPtr.Zero);
                if (hwnd == IntPtr.Zero) return 1;

                uint tbCreated = N.RegisterWindowMessage("TaskbarCreated");
                try
                {
                    app = new App(hwnd);
                }
                catch (Exception ex)
                {
                    try { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.txt"), DateTime.Now + "\r\n" + ex.ToString()); } catch { }
                    return 3;
                }
                app.SetTaskbarCreatedMsg(tbCreated);

                N.MSG msg;
                while (N.GetMessage(out msg, IntPtr.Zero, 0, 0))
                {
                    N.TranslateMessage(ref msg);
                    N.DispatchMessage(ref msg);
                }

                app.Cleanup();
            }
            return 0;
        }
    }
}








