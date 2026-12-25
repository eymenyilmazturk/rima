using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("Rima")]
[assembly: AssemblyProduct("Rima")]
[assembly: AssemblyDescription("Mini player with synced lyrics for any music app")]
[assembly: AssemblyCompany("Rima")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace Rima
{
    static class Program
    {
        public static readonly uint Pid = (uint)Process.GetCurrentProcess().Id;
        public static Application App;
        public static Media Media;
        public static BitmapSource Icon;
        static PlayerWindow player;
        static Presence presence;
        static SettingsWindow win;
        static MenuWindow menu;
        static WF.NotifyIcon tray;
        static string lang;
        public const string Url = "https://github.com/eymenyilmazturk/rima";
        public static string Version { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }
        static readonly string Exe = Assembly.GetExecutingAssembly().Location;

        static string lastLog;
        public static void Log(Exception ex)
        {
            if (ex == null || ex.Message == lastLog) return;
            lastLog = ex.Message;
            try
            {
                File.AppendAllText(Path.Combine(Store.Dir, "error.log"), DateTime.Now.ToString("s") + " " + ex + Environment.NewLine);
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (o, e) => Log(e.ExceptionObject as Exception);
            bool first;
            var mutex = new Mutex(true, "Rima.SingleInstance", out first);
            EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, "Rima.Show"),
                            conf = new EventWaitHandle(false, EventResetMode.AutoReset, "Rima.Settings");
            bool settings = Array.IndexOf(args, "--settings") >= 0, hidden = Array.IndexOf(args, "--tray") >= 0;
            var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "Rima.Quit");
            if (Array.IndexOf(args, "--quit") >= 0)
            {
                // used by the installer
                if (!first)
                {
                    quit.Set();
                    try
                    {
                        mutex.WaitOne(8000);
                    }
                    catch (AbandonedMutexException) { }
                }
                return;
            }
            if (!first)
            {
                (settings ? conf : show).Set();
                return;
            }

            Store.Load();
            App = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            App.DispatcherUnhandledException += (o, e) =>
            {
                Log(e.Exception);
                e.Handled = true;
            };
            foreach (var n in new[] { "Theme.xaml", "Skin.xaml" })
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(n))
                    App.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(s));
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
            {
                foreach (var f in BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames)
                    if (Icon == null || f.PixelWidth > Icon.PixelWidth) Icon = f;
            }
            lang = L.Culture.Name;
            Store.Changed += () => App.Dispatcher.BeginInvoke((Action)ApplyLanguage);

            Media = new Media();
            Media.Start();
            tray = new WF.NotifyIcon { Icon = TrayIcon(), Text = "Rima", Visible = true };
            tray.MouseUp += (o, e) =>
            {
                if (e.Button == WF.MouseButtons.Right)
                {
                    POINT p;
                    N.GetCursorPos(out p);
                    ShowMenu(p);
                }
                else if (e.Button == WF.MouseButtons.Left)
                    ShowPlayer();
            };
            SystemEvents.UserPreferenceChanged += (o, e) => App.Dispatcher.BeginInvoke((Action)(() => tray.Icon = TrayIcon()));
            ThreadPool.RegisterWaitForSingleObject(show, (o, t) => App.Dispatcher.BeginInvoke((Action)ShowPlayer), null, -1, false);
            ThreadPool.RegisterWaitForSingleObject(conf, (o, t) => App.Dispatcher.BeginInvoke((Action)ShowSettings), null, -1, false);
            ThreadPool.RegisterWaitForSingleObject(quit, (o, t) => App.Dispatcher.BeginInvoke((Action)Exit), null, -1, false);
            try
            {
                if (Startup) Startup = true;
            }
            catch (Exception e)
            {
                Log(e);
            }
            App.Startup += (o, e) =>
            {
                Build();
                presence = new Presence();
                if (!hidden) ShowPlayer();
                if (settings) ShowSettings();
            };
            App.Run();
            mutex.ReleaseMutex();
        }

        // Two quotation marks joined into a pair of notes: words and music.
        static Icon TrayIcon()
        {
            object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
            bool light = v is int && (int)v == 1;
            int px = Math.Max(16, WF.SystemInformation.SmallIconSize.Width);
            var c = light ? Color.FromArgb(32, 33, 36) : Color.White;
            using (var b = new Bitmap(px, px))
            {
                using (var g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Mark(g, px, c);
                }
                return System.Drawing.Icon.FromHandle(b.GetHicon());
            }
        }
        static void Mark(Graphics g, float size, Color c)
        {
            float u = size / 44;
            using (var b = new SolidBrush(c)) using (
                var p = new Pen(c, 5.4f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                foreach (var at in new[] { new PointF(9, 26.5f), new PointF(31, 22) }) using (var tail = new GraphicsPath())
                    {
                        float x = at.X * u, y = at.Y * u;
                        g.FillEllipse(b, x - 8 * u, y - 8 * u, 16 * u, 16 * u);
                        tail.AddBezier(x + 8 * u, y, x + 8 * u, y + 8.4f * u, x + 3.6f * u, y + 13.6f * u, x - 3.4f * u, y + 15.4f * u);
                        tail.AddBezier(x - 3.4f * u, y + 15.4f * u, x - 5.2f * u, y + 15.9f * u, x - 6.2f * u, y + 13.7f * u, x - 4.6f * u, y + 12.7f * u);
                        tail.AddBezier(x - 4.6f * u, y + 12.7f * u, x - 2 * u, y + 11 * u, x - .6f * u, y + 9.4f * u, x - .2f * u, y + 7.4f * u);
                        tail.CloseFigure();
                        g.FillPath(b, tail);
                    }
                g.DrawLines(p,
                    new[] { new PointF(14.3f * u, 26.5f * u), new PointF(14.3f * u, 10.5f * u), new PointF(36.3f * u, 6 * u), new PointF(36.3f * u, 22 * u) });
            }
        }

        // When the language changes, open windows are rebuilt in the same place.
        static void ApplyLanguage()
        {
            string now = L.Culture.Name;
            if (now == lang) return;
            lang = now;
            if (menu != null)
            {
                menu.Close();
                menu = null;
            }
            if (player != null)
            {
                var p = player;
                player = null;
                p.Close();
                Build();
                presence.Again();
            }
            if (win != null)
            {
                var old = win;
                RECT r;
                N.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(old).Handle, out r);
                win = New(old.PageIndex);
                win.Show();
                N.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(win).Handle, IntPtr.Zero, r.L, r.T, r.W, r.H, 0x14);
                old.Close();
                win.Activate();
            }
        }
        static SettingsWindow New(int at)
        {
            var w = new SettingsWindow(at);
            w.Closed += (o, e) =>
            {
                if (win == w) win = null;
            };
            return w;
        }
        public static void ShowSettings()
        {
            if (win == null) win = New(0);
            win.Show();
            if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal;
            win.Activate();
        }
        static void Build()
        {
            var p = new PlayerWindow();
            player = p;
            p.Closing += (o, e) =>
            {
                if (player == p && !quitting)
                {
                    e.Cancel = true;
                    Dismiss();
                }
            };
            p.Deactivated += (o, e) =>
            {
                if (presence != null) presence.Left();
            };
        }
        public static PlayerWindow Player { get { return player; } }
        public static bool Busy { get { return win != null && win.IsVisible && win.WindowState != WindowState.Minimized || menu != null && menu.IsVisible; } } // the player stays visible while the settings or the menu are open
        public static void ShowPlayer()
        {
            presence.Summon();
        }
        public static void Dismiss()
        {
            presence.Dismiss();
        }
        public static void ShowMenu(POINT p)
        {
            if (menu == null) menu = new MenuWindow();
            menu.Open(p);
        }
        static bool quitting;
        public static void Exit()
        {
            quitting = true;
            tray.Visible = false;
            tray.Dispose();
            Store.Save();
            App.Shutdown();
        }

        // The chosen app; with "all" selected, the first installed music app.
        static string preferred;
        public static string PreferredApp()
        {
            string a = Store.Current.App;
            if (a != "" && a != "*") return a;
            if (preferred == null)
            {
                var l = Apps.Installed();
                preferred = l.Count > 0 ? l[0].Key : "";
            }
            return preferred;
        }
        public static void OpenApp()
        {
            var t = Media.Current;
            Apps.Launch(t != null ? t.App : PreferredApp(), t != null ? t.Aumid : null);
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool Startup
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("Rima") != null;
            }
            set {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value)
                        k.SetValue("Rima", "\"" + Exe + "\" --tray");
                    else
                        k.DeleteValue("Rima", false);
                }
            }
        }
    }
}
