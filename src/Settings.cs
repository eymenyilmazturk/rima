using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;

namespace Rima
{
    sealed class Settings
    {
        public string Lang = "";
        public string App = "";                      // empty = music apps (no browsers), * = everything, otherwise a single app
        public string View = "cover", Big = "cover"; // mini | cover | lyrics; Big = the view to return to from mini
        public bool Topmost = false, HideIdle = true, HideCovered = true, HideFull = true;
        public bool Online = true, Motion = true, Blur = true;
        public bool ShowLyrics
        {
            get
            {
                return View == "lyrics";
            }
            set {
                View = value ? "lyrics" : "cover";
            }
        }
        public double LyricSize = 22, LyricOffset = 0; // seconds; positive values show lyrics earlier
        public int X = int.MinValue, Y = int.MinValue;

        public Settings Clone()
        {
            return (Settings)MemberwiseClone();
        }
        static double Cl(double v, double a, double b)
        {
            return double.IsNaN(v) ? a : Math.Max(a, Math.Min(b, v));
        }
        public void Sanitize()
        {
            LyricSize = Cl(LyricSize, 16, 40);
            LyricOffset = Cl(LyricOffset, -3, 3);
            if (View != "mini" && View != "lyrics") View = "cover";
            if (View != "mini")
                Big = View;
            else if (Big != "lyrics")
                Big = "cover";
        }
    }

    static class Store
    {
        public static volatile Settings Current = new Settings();
        public static event Action Changed;
        public static bool FirstRun;
        static readonly object gate = new object();
        static Timer saver;
        static string path;
        public static readonly string Dir = PickDir();

        // Portable if settings.ini sits next to the exe; otherwise settings live in %APPDATA%.
        static string PickDir()
        {
            string here = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            try
            {
                string p = Path.Combine(here, "settings.ini");
                if (File.Exists(p))
                {
                    using (new FileStream(p, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) {}
                    return here;
                }
            }
            catch { }
            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rima");
            try
            {
                Directory.CreateDirectory(d);
            }
            catch { }
            return d;
        }

        public static void Load()
        {
            path = Path.Combine(Dir, "settings.ini");
            var s = new Settings();
            var lines = new string[0];
            try
            {
                lines = File.ReadAllLines(path, Encoding.UTF8);
            }
            catch { }
            FirstRun = lines.Length == 0;
            foreach (var line in lines)
            {
                int i = line.IndexOf('=');
                if (i < 1) continue;
                var f = typeof(Settings).GetField(line.Substring(0, i).Trim());
                if (f == null) continue;
                try
                {
                    f.SetValue(s, Convert.ChangeType(line.Substring(i + 1).Trim(), f.FieldType, CultureInfo.InvariantCulture));
                }
                catch { }
            }
            s.Sanitize();
            Current = s;
            saver = new Timer(delegate { Save(); }, null, Timeout.Infinite, Timeout.Infinite);
        }
        public static void Update(Action<Settings> change, bool notify = true)
        {
            lock (gate)
            {
                var s = Current.Clone();
                change(s);
                s.Sanitize();
                Current = s;
            }
            if (saver != null) saver.Change(600, Timeout.Infinite);
            var c = Changed;
            if (notify && c != null) c();
        }
        public static void Save()
        {
            lock (gate)
            {
                var sb = new StringBuilder();
                foreach (var f in typeof(Settings).GetFields())
                    sb.AppendLine(f.Name + "=" + Convert.ToString(f.GetValue(Current), CultureInfo.InvariantCulture));
                try
                {
                    string t = path + ".tmp";
                    File.WriteAllText(t, sb.ToString(), Encoding.UTF8);
                    if (File.Exists(path))
                        File.Replace(t, path, null);
                    else
                        File.Move(t, path);
                }
                catch { }
            }
        }
    }
}
