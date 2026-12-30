using System;
using System.Runtime.InteropServices;
using System.Text;

namespace EdgeDock;

public static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X,
            Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int L,
            T,
            R,
            B;
        public int W => R - L;
        public int H => B - T;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor,
            rcWork;
        public int dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ACCENT
    {
        public int State,
            Flags;
        public uint Color;
        public int Anim;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WCAD
    {
        public int Attr;
        public IntPtr Data;
        public int Size;
    }

    [DllImport("user32")]
    public static extern bool GetCursorPos(out POINT p);

    [DllImport("user32")]
    public static extern short GetAsyncKeyState(int k);

    [DllImport("user32")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32")]
    public static extern bool SetForegroundWindow(IntPtr h);

    [DllImport("user32")]
    static extern bool AttachThreadInput(int a, int b, bool on);

    [DllImport("kernel32")]
    static extern int GetCurrentThreadId();

    [DllImport("user32")]
    static extern bool BringWindowToTop(IntPtr h);

    /// <summary>Передать фокус окну, даже если система считает активным другое приложение.</summary>
    public static void ForceForeground(IntPtr h)
    {
        if (SetForegroundWindow(h) && GetForegroundWindow() == h)
            return;
        int me = GetCurrentThreadId(),
            other = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        bool on = other != 0 && other != me && AttachThreadInput(me, other, true);
        try
        {
            BringWindowToTop(h);
            SetForegroundWindow(h);
        }
        finally
        {
            if (on)
                AttachThreadInput(me, other, false);
        }
    }

    [DllImport("user32")]
    public static extern bool IsWindow(IntPtr h);

    [DllImport("user32")]
    public static extern bool IsWindowVisible(IntPtr h);

    [DllImport("user32")]
    public static extern bool IsIconic(IntPtr h);

    [DllImport("user32")]
    public static extern bool IsZoomed(IntPtr h);

    [DllImport("user32")]
    public static extern bool GetWindowRect(IntPtr h, out RECT r);

    [DllImport("user32")]
    public static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr h, StringBuilder s, int n);

    [DllImport("user32")]
    public static extern int GetWindowLong(IntPtr h, int i);

    [DllImport("user32")]
    public static extern int SetWindowLong(IntPtr h, int i, int v);

    [DllImport("user32")]
    public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);

    [DllImport("user32")]
    public static extern IntPtr MonitorFromPoint(POINT p, int f);

    [DllImport("user32")]
    public static extern IntPtr MonitorFromWindow(IntPtr h, int f);

    [DllImport("user32")]
    public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);

    [DllImport("user32")]
    public static extern int SetWindowRgn(IntPtr h, IntPtr r, bool redraw);

    [DllImport("gdi32")]
    public static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);

    [DllImport("gdi32")]
    public static extern bool DeleteObject(IntPtr o);

    [DllImport("user32")]
    public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);

    [DllImport("user32")]
    public static extern bool UnregisterHotKey(IntPtr h, int id);

    [DllImport("user32")]
    public static extern bool DestroyIcon(IntPtr h);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    public static extern int PrivateExtractIcons(
        string f,
        int idx,
        int cx,
        int cy,
        IntPtr[] icons,
        int[] ids,
        int n,
        int flags
    );

    [DllImport("user32")]
    static extern int SetWindowCompositionAttribute(IntPtr h, ref WCAD d);

    [DllImport("dwmapi")]
    public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);

    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    public static extern int GetPrivateProfileString(string s, string k, string d, StringBuilder b, int n, string f);

    [DllImport("kernel32")]
    static extern IntPtr OpenProcess(int a, bool i, int pid);

    [DllImport("kernel32")]
    static extern bool CloseHandle(IntPtr h);

    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder b, ref int n);

    [DllImport("user32")]
    static extern IntPtr GetDC(IntPtr h);

    [DllImport("user32")]
    static extern int ReleaseDC(IntPtr h, IntPtr dc);

    [DllImport("gdi32")]
    static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32")]
    static extern bool DeleteDC(IntPtr dc);

    [DllImport("gdi32")]
    static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);

    [DllImport("gdi32")]
    static extern IntPtr SelectObject(IntPtr dc, IntPtr o);

    [DllImport("gdi32")]
    static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int op);

    public static void SetAccent(IntPtr h, bool on)
    {
        // Win11: акрил, Win10: обычное размытие (акрил там тормозит)
        int state =
            !on ? 0
            : Environment.OSVersion.Version.Build >= 22000 ? 4
            : 3;
        var a = new ACCENT { State = state, Color = 0x01000000 };
        int sz = Marshal.SizeOf(a);
        var p = Marshal.AllocHGlobal(sz);
        try
        {
            Marshal.StructureToPtr(a, p, false);
            var d = new WCAD
            {
                Attr = 19,
                Data = p,
                Size = sz,
            };
            SetWindowCompositionAttribute(h, ref d);
        }
        catch (EntryPointNotFoundException) { }
        finally
        {
            Marshal.FreeHGlobal(p);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Name;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Text;
        public int Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Id;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Key;
    }

    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string dev, int i, ref DISPLAY_DEVICE d, int flags);

    /// <summary>Постоянный идентификатор монитора: номер \\.\DISPLAYn после перезагрузки может смениться.</summary>
    public static string MonitorId(string device)
    {
        var d = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
        return EnumDisplayDevices(device, 0, ref d, 1) && !string.IsNullOrEmpty(d.Id) ? d.Id : device;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor,
            rcWork;
        public int dwFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }

    delegate bool MonitorProc(IntPtr mon, IntPtr dc, IntPtr rect, IntPtr data);

    [DllImport("user32")]
    static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc cb, IntPtr data);

    [DllImport("user32", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)]
    static extern bool GetMonitorInfoEx(IntPtr m, ref MONITORINFOEX i);

    public record struct Mon(IntPtr Handle, RECT Bounds, bool Primary, string Device);

    /// <summary>Экраны прямо сейчас, без кэша, который держит Screen.AllScreens.</summary>
    public static System.Collections.Generic.List<Mon> Monitors()
    {
        var l = new System.Collections.Generic.List<Mon>();
        MonitorProc cb = (m, _, _, _) =>
        {
            var i = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfoEx(m, ref i))
                l.Add(new(m, i.rcMonitor, (i.dwFlags & 1) != 0, i.Device ?? ""));
            return true;
        };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, cb, IntPtr.Zero);
        GC.KeepAlive(cb);
        return l;
    }

    public static bool TryInfo(IntPtr mon, out MONITORINFO i)
    {
        i = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        return mon != IntPtr.Zero && GetMonitorInfo(mon, ref i);
    }

    /// <summary>Переносит окно на нужный монитор, чтобы дальше действовал его масштаб.</summary>
    public static void ToMonitor(IntPtr h, IntPtr mon, MONITORINFO i)
    {
        if (h != IntPtr.Zero && MonitorFromWindow(h, 2) != mon)
            SetWindowPos(h, IntPtr.Zero, i.rcWork.L, i.rcWork.T, 0, 0, 0x15);
    }

    public static MONITORINFO Primary()
    {
        var i = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(MonitorFromPoint(new POINT(), 1), ref i);
        return i;
    }

    public static MONITORINFO InfoOf(IntPtr mon)
    {
        var i = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(mon, ref i);
        return i;
    }

    public static string ProcessPath(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out int pid);
        var h = OpenProcess(0x1000, false, pid);
        if (h == IntPtr.Zero)
            return "";
        try
        {
            var b = new StringBuilder(1024);
            int n = 1024;
            return QueryFullProcessImageName(h, 0, b, ref n) ? b.ToString() : "";
        }
        finally
        {
            CloseHandle(h);
        }
    }

    public static string ClassOf(IntPtr h)
    {
        var b = new StringBuilder(128);
        GetClassName(h, b, 128);
        return b.ToString();
    }

    /// <summary>Снимок участка экрана; вызывающий удаляет HBITMAP.</summary>
    public static IntPtr Capture(int x, int y, int w, int h)
    {
        var s = GetDC(IntPtr.Zero);
        var m = CreateCompatibleDC(s);
        var b = CreateCompatibleBitmap(s, w, h);
        var o = SelectObject(m, b);
        BitBlt(m, 0, 0, w, h, s, x, y, 0x00CC0020);
        SelectObject(m, o);
        DeleteDC(m);
        ReleaseDC(IntPtr.Zero, s);
        return b;
    }

    // ---- Shell ----
    [StructLayout(LayoutKind.Sequential)]
    public struct SIZE
    {
        public int cx,
            cy;
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(SIZE size, int flags, out IntPtr hbm);
    }

    [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = true)]
    public static extern int SHCreateItemFromParsingName(
        string p,
        IntPtr bc,
        [MarshalAs(UnmanagedType.LPStruct)] Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory o
    );

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink { }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder f, int n, IntPtr fd, int flags);
        void GetIDList(out IntPtr p);
        void SetIDList(IntPtr p);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetHotkey(out short k);
        void SetHotkey(short k);
        void GetShowCmd(out int c);
        void SetShowCmd(int c);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n, out int i);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, int r);
        void Resolve(IntPtr h, int f);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
    }

    public static (string target, string icon, int index) ReadLink(string lnk)
    {
        object o = null;
        try
        {
            o = new ShellLink();
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)o).Load(lnk, 0);
            var l = (IShellLinkW)o;
            var p = new StringBuilder(1024);
            var i = new StringBuilder(1024);
            l.GetPath(p, 1024, IntPtr.Zero, 0);
            l.GetIconLocation(i, 1024, out int idx);
            return (
                Environment.ExpandEnvironmentVariables(p.ToString()),
                Environment.ExpandEnvironmentVariables(i.ToString()),
                idx
            );
        }
        catch
        {
            return ("", "", 0);
        }
        finally
        {
            if (o != null)
                Marshal.ReleaseComObject(o);
        }
    }

    public static void CreateLink(string lnk, string target)
    {
        var o = new ShellLink();
        try
        {
            var l = (IShellLinkW)o;
            l.SetPath(target);
            var dir = System.IO.Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir))
                l.SetWorkingDirectory(dir);
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)o).Save(lnk, true);
        }
        finally
        {
            Marshal.ReleaseComObject(o);
        }
    }
}
