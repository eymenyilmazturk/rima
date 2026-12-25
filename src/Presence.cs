using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Rima
{
    // Decides when the player is visible: on screen while music plays and nothing covers it, hidden otherwise.
    sealed class Presence
    {
        readonly DispatcherTimer tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
        bool summoned, dismissed, covered;
        int coverTicks;
        DateTime played = DateTime.MinValue, summonedAt;
        const double IdleAfter = 4; // seconds; no flicker between songs

        public Presence()
        {
            // when it opens by itself, don't cover the window being worked in
            N.SetWindowPos(Program.Player.Handle, (IntPtr)1, 0, 0, 0, 0, 0x13);
            tick.Tick += (o, e) => Update();
            tick.Start();
        }
        public void Again()
        {
            Update();
        }
        public void Left()
        {
            summoned = false;
        }
        public void Dismiss()
        {
            dismissed = true;
            summoned = false;
            Program.Player.Hide();
        }
        public void Summon()
        {
            dismissed = covered = false;
            coverTicks = 0;
            var w = Program.Player;
            w.ShowActivated = true;
            w.Show();
            if (w.WindowState == System.Windows.WindowState.Minimized) w.WindowState = System.Windows.WindowState.Normal;
            N.SetWindowPos(w.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x03);
            N.SetForegroundWindow(w.Handle);
            w.Activate();
            summoned = true;
            summonedAt = DateTime.UtcNow;
        }

        void Update()
        {
            var w = Program.Player;
            if (w == null) return;
            var s = Store.Current;
            var t = Program.Media.Current;
            var now = DateTime.UtcNow;
            if (t != null && t.Playing) played = now;
            if (summoned && !w.IsActive && (now - summonedAt).TotalSeconds > 10) summoned = false; // don't stay open if focus never arrived
            if (dismissed) return;
            IntPtr h = w.Handle;
            RECT r;
            if (!N.GetWindowRect(h, out r)) return;
            POINT p;
            N.GetCursorPos(out p);
            bool over = w.IsVisible && p.X >= r.L && p.X < r.R && p.Y >= r.T && p.Y < r.B,
                 wanted = !s.HideIdle || (now - played).TotalSeconds < IdleAfter || summoned || over && w.IsMouseOver || Program.Busy;
            if (wanted)
            {
                bool c = s.HideCovered && !s.Topmost && Coverage(h, r) > (covered ? .4 : .5) || s.HideFull && Fullscreen(r);
                coverTicks = c ? coverTicks + 1 : 0;
                covered = c && (covered || coverTicks >= 2);
                wanted = !covered;
            }
            if (wanted == w.IsVisible) return;
            if (wanted)
            {
                w.ShowActivated = false;
                w.Show();
            }
            else
                w.Hide();
        }

        static bool Shell(string c)
        {
            return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" || c == "Windows.UI.Core.CoreWindow" ||
                   c == "XamlExplorerHostIslandWindow";
        }

        static bool Fullscreen(RECT me)
        {
            IntPtr h = N.GetForegroundWindow();
            RECT r;
            if (h == IntPtr.Zero || !N.GetWindowRect(h, out r) || (N.GetWindowLong(h, -16) & 0x00C00000) == 0x00C00000 || Shell(N.ClassOf(h))) return false;
            uint pid;
            N.GetWindowThreadProcessId(h, out pid);
            if (pid == Program.Pid) return false;
            int cl;
            if (N.DwmGetWindowAttribute(h, 14, out cl, 4) == 0 && cl != 0) return false;
            var mi = new MONITORINFOEX();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (!N.GetMonitorInfo(N.MonitorFromPoint(new POINT((me.L + me.R) / 2, (me.T + me.B) / 2), 2), ref mi)) return false;
            return r.L <= mi.Monitor.L && r.T <= mi.Monitor.T && r.R >= mi.Monitor.R && r.B >= mi.Monitor.B;
        }

        // How much of the player do the windows in front of it cover? Goes from front to back and stops at our own window.
        const int G = 10;
        static readonly bool[] grid = new bool[G * G];
        static double Coverage(IntPtr me, RECT w)
        {
            Array.Clear(grid, 0, grid.Length);
            int hit = 0;
            N.EnumWindows(
                (h, l) =>
                {
                    if (h == me) return false;
                    if (!N.IsWindowVisible(h) || N.IsIconic(h)) return true;
                    RECT r;
                    if (N.DwmGetWindowRect(h, 9, out r, 16) != 0 && !N.GetWindowRect(h, out r)) return true;
                    if (r.L >= w.R || r.R <= w.L || r.T >= w.B || r.B <= w.T || r.W < 40 || r.H < 40) return true;
                    int ex = N.GetWindowLong(h, -20);
                    if ((ex & 0x20) != 0) return true; // click-through screen overlays
                    uint pid;
                    N.GetWindowThreadProcessId(h, out pid);
                    if (pid == Program.Pid) return true;
                    int cl;
                    if (N.DwmGetWindowAttribute(h, 14, out cl, 4) == 0 && cl != 0) return true; // another virtual desktop / suspended app
                    if ((ex & 0x80000) != 0)
                    {
                        uint k, fl;
                        byte a;
                        if (N.GetLayeredWindowAttributes(h, out k, out a, out fl) && (fl & 2) != 0 && a < 40) return true;
                    }
                    if (Shell(N.ClassOf(h))) return true;
                    for (int y = 0; y < G; y++)
                    {
                        int py = w.T + (int)((y + .5) * w.H / G);
                        if (py < r.T || py >= r.B) continue;
                        for (int x = 0; x < G; x++)
                        {
                            int px = w.L + (int)((x + .5) * w.W / G);
                            if (px >= r.L && px < r.R && !grid[y * G + x])
                            {
                                grid[y * G + x] = true;
                                hit++;
                            }
                        }
                    }
                    return hit < G * G;
                },
                IntPtr.Zero);
            return hit / (double)(G * G);
        }
    }
}
