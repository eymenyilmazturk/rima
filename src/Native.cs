using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Rima
{
    [StructLayout(LayoutKind.Sequential)]
    struct POINT
    {
        public int X, Y;
        public POINT(int x, int y)
        {
            X = x;
            Y = y;
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct SIZE
    {
        public int W, H;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct RECT
    {
        public int L, T, R, B;
        public int W { get { return R - L; } }
        public int H { get { return B - T; } }
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int cbSize;
        public RECT Monitor, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Desc;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Key;
    }

    delegate bool EnumProc(IntPtr h, IntPtr l);
    delegate bool MonProc(IntPtr mon, IntPtr dc, ref RECT r, IntPtr l);

    static class N
    {
        const string U = "user32.dll", G = "gdi32.dll", K = "kernel32.dll";
        [DllImport(U, SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport(U)]
        public static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport(U)]
        public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport(U)]
        public static extern bool IsWindowVisible(IntPtr h);
        [DllImport(U)]
        public static extern bool IsIconic(IntPtr h);
        [DllImport(U)]
        public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport(U)]
        public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport(U)]
        public static extern IntPtr GetForegroundWindow();
        [DllImport(U)]
        public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport(U, CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport(U)]
        public static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint f);
        [DllImport(U)]
        public static extern bool GetCursorPos(out POINT p);
        [DllImport(U)]
        public static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr r, MonProc p, IntPtr l);
        [DllImport(U, CharSet = CharSet.Unicode)]
        public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFOEX i);
        [DllImport(U, CharSet = CharSet.Unicode)]
        public static extern bool EnumDisplayDevices(string d, int n, ref DISPLAY_DEVICE dd, int f);
        [DllImport(U)]
        public static extern IntPtr MonitorFromPoint(POINT p, uint f);
        [DllImport("shcore.dll")]
        public static extern int GetDpiForMonitor(IntPtr m, int t, out uint x, out uint y);
        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int cb);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
        public static extern int DwmGetWindowRect(IntPtr h, int a, out RECT v, int cb);
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int cb);
        [DllImport(G)]
        public static extern bool DeleteDC(IntPtr dc);
        [DllImport(G)]
        public static extern bool DeleteObject(IntPtr o);
        [DllImport(G, CharSet = CharSet.Unicode)]
        public static extern IntPtr CreateDC(string d, string n, string o, IntPtr p);
        [DllImport(G)]
        public static extern int GetDeviceCaps(IntPtr dc, int i);
        [DllImport(K)]
        public static extern bool CloseHandle(IntPtr h);

        public static string ClassOf(IntPtr h)
        {
            var s = new StringBuilder(128);
            GetClassName(h, s, 128);
            return s.ToString();
        }
    }

    sealed class MonitorItem
    {
        public string Id, Device;
        public RECT Bounds, Work;
        public bool Primary;
        public double Scale;
        public int Hz, Number;
        public string Label { get { return L.T("Ekran ", "Display ") + Number + ", " + Bounds.W + "×" + Bounds.H + (Primary ? L.T(" (ana ekran)", " (main)") : ""); } }

        public static List<MonitorItem> All()
        {
            var list = new List<MonitorItem>();
            N.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, ref RECT r, IntPtr l) {
                var mi = new MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
                if (!N.GetMonitorInfo(m, ref mi)) return true;
                var it = new MonitorItem { Device = mi.Device, Bounds = mi.Monitor, Work = mi.Work, Primary = (mi.Flags & 1) != 0, Id = mi.Device };
                var dd = new DISPLAY_DEVICE();
                dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                if (N.EnumDisplayDevices(mi.Device, 0, ref dd, 1) && !string.IsNullOrEmpty(dd.Id)) it.Id = dd.Id;
                uint dx, dy;
                it.Scale = N.GetDpiForMonitor(m, 0, out dx, out dy) == 0 ? dx / 96.0 : 1;
                IntPtr d = N.CreateDC(mi.Device, null, null, IntPtr.Zero);
                it.Hz = d != IntPtr.Zero ? N.GetDeviceCaps(d, 116) : 60;
                if (d != IntPtr.Zero) N.DeleteDC(d);
                if (it.Hz < 24) it.Hz = 60;
                int num;
                it.Number = int.TryParse(mi.Device.Replace(@"\\.\DISPLAY", ""), out num) ? num : list.Count + 1;
                list.Add(it);
                return true;
            }, IntPtr.Zero);
            return list;
        }
    }
}
