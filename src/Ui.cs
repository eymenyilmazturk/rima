using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Rima
{
    static class Ui
    {
        public static object Res(string k)
        {
            return Application.Current.FindResource(k);
        }
        public static Brush Br(string k)
        {
            return (Brush)Res(k);
        }
        public static Style St(string k)
        {
            return (Style)Res(k);
        }
        public static TextBlock Txt(string t, double size, Brush brush, bool semi = false)
        {
            return new TextBlock { Text = t, FontSize = size, Foreground = brush, FontWeight = semi ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap };
        }
        public static CheckBox Switch(string name, Func<Settings, bool> get, Action<Settings, bool> set, List<Action> sync)
        {
            var c = new CheckBox { Style = St("Switch"), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(c, name);
            RoutedEventHandler h = (o, e) =>
            {
                bool v = c.IsChecked == true;
                if (get(Store.Current) != v) Store.Update(s => set(s, v));
            };
            c.Checked += h;
            c.Unchecked += h;
            sync.Add(() =>
            {
                bool v = get(Store.Current);
                if (c.IsChecked != v) c.IsChecked = v;
            });
            return c;
        }
        public static Button IconButton(string name, object content, double size, Action run)
        {
            var b = new Button { Style = St("Ico"), Width = size, Height = size, Content = content, ToolTip = name };
            AutomationProperties.SetName(b, name);
            b.Click += (o, e) => run();
            return b;
        }
        public static void Rename(FrameworkElement e, string name)
        {
            if ((e.ToolTip as string) == name) return;
            e.ToolTip = name;
            AutomationProperties.SetName(e, name);
        }
        public static TextBlock Glyph(string g, double size)
        {
            return new TextBlock { Text = g, FontFamily = (FontFamily)Res("Icons"), FontSize = size };
        }

        // Icons with softly rounded corners: the outline has the fill's color and round joins.
        public static FrameworkElement Draw(string data, double h, double round = 1.8)
        {
            var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(data), Stretch = Stretch.Uniform, Height = h, StrokeThickness = round,
                StrokeLineJoin = PenLineJoin.Round };
            var src = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1);
            p.SetBinding(Shape.FillProperty, new Binding("Foreground") { RelativeSource = src });
            p.SetBinding(Shape.StrokeProperty, new Binding("Foreground") { RelativeSource = src });
            return p;
        }
        public const string Play = "M0,0 L14,8.5 L0,17 Z", Pause = "M0,0 H4 V17 H0 Z M9,0 H13 V17 H9 Z", Next = "M0,0 L10,6.5 L0,13 Z M11,0 L21,6.5 L11,13 Z",
                            Prev = "M10,0 L0,6.5 L10,13 Z M21,0 L11,6.5 L21,13 Z";

        // ---- App icon (the one in the Start menu) ----
        [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IImageFactory
        {
            [PreserveSig]
            int GetImage(SIZE s, int flags, out IntPtr bmp);
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string n, IntPtr ctx, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
        public static ImageSource AppIcon(string key, string aumid)
        {
            string id = Apps.LaunchId(key) ?? aumid;
            if (string.IsNullOrEmpty(id)) return null;
            ImageSource r;
            if (icons.TryGetValue(id, out r)) return r;
            try
            {
                var iid = typeof(IImageFactory).GUID;
                object o;
                IntPtr h;
                if (SHCreateItemFromParsingName("shell:AppsFolder\\" + id, IntPtr.Zero, ref iid, out o) == 0 &&
                    ((IImageFactory)o).GetImage(new SIZE { W = 64, H = 64 }, 4, out h) == 0)
                {
                    try
                    {
                        var b = Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        b.Freeze();
                        r = b;
                    }
                    finally
                    {
                        N.DeleteObject(h);
                    }
                }
            }
            catch { }
            icons[id] = r;
            return r;
        }

        // ---- Cover ----
        public static BitmapSource Decode(byte[] d)
        {
            if (d == null) return null;
            try
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.StreamSource = new MemoryStream(d);
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                b.EndInit();
                b.Freeze();
                return b;
            }
            catch
            {
                return null;
            }
        }

        // Blurred, darkened backdrop made from the cover. Computed at 48x48 and stretched; white text stays readable on any cover.
        public static BitmapSource Backdrop(BitmapSource art)
        {
            const int n = 48;
            var px = new double[n * n * 3];
            var raw = new byte[n * n * 4];
            if (art != null)
            {
                var t = new TransformedBitmap(
                    new FormatConvertedBitmap(art, PixelFormats.Bgr32, null, 0), new ScaleTransform((double)n / art.PixelWidth, (double)n / art.PixelHeight));
                int w = t.PixelWidth, h = t.PixelHeight;
                var q = new byte[w * h * 4];
                t.CopyPixels(q, w * 4, 0);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        int s = (Math.Min(y, h - 1) * w + Math.Min(x, w - 1)) * 4, d = (y * n + x) * 3;
                        for (int c = 0; c < 3; c++) px[d + c] = q[s + c];
                    }
                for (int pass = 0; pass < 3; pass++)
                {
                    Box(px, n, 3, n * 3, 6);
                    Box(px, n, n * 3, 3, 6);
                }
            }
            else
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        int d = (y * n + x) * 3;
                        double v = 62 - 26.0 * y / n;
                        px[d] = v * 1.08;
                        px[d + 1] = v;
                        px[d + 2] = v * .97;
                    }
            for (int i = 0; i < n * n; i++)
            {
                double b = px[i * 3], g = px[i * 3 + 1], r = px[i * 3 + 2], l = .114 * b + .587 * g + .299 * r;
                b = l + (b - l) * 1.35;
                g = l + (g - l) * 1.35;
                r = l + (r - l) * 1.35;
                double k = (24 + l * .27) / Math.Max(12, l);
                raw[i * 4] = By(b * k);
                raw[i * 4 + 1] = By(g * k);
                raw[i * 4 + 2] = By(r * k);
                raw[i * 4 + 3] = 255;
            }
            var o = BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgr32, null, raw, n * 4);
            o.Freeze();
            return o;
        }
        static byte By(double v)
        {
            return (byte)Math.Max(0, Math.Min(255, v));
        }
        static void Box(double[] p, int n, int step, int line, int rad)
        {
            var t = new double[n];
            for (int a = 0; a < n; a++)
                for (int c = 0; c < 3; c++)
                {
                    int o = a * line + c;
                    for (int i = 0; i < n; i++)
                    {
                        double s = 0;
                        for (int k = -rad; k <= rad; k++) s += p[o + Math.Max(0, Math.Min(n - 1, i + k)) * step];
                        t[i] = s / (2 * rad + 1);
                    }
                    for (int i = 0; i < n; i++) p[o + i * step] = t[i];
                }
        }
    }

    // Thin bar that jumps to a click and follows the mouse while pressed. The value is applied on release (or from the keyboard).
    sealed class Scrub : Slider
    {
        public event Action<double, bool> Moved;
        public bool Dragging;
        bool mute;
        public Scrub(string name)
        {
            Style = Ui.St("Bar");
            Minimum = 0;
            Maximum = 1;
            SmallChange = .02;
            LargeChange = .1;
            AutomationProperties.SetName(this, name);
        }
        public void Set(double v)
        {
            if (Dragging) return;
            mute = true;
            Value = double.IsNaN(v) ? 0 : v;
            mute = false;
        }
        void From(MouseEventArgs e)
        {
            mute = true;
            Value = Math.Max(0, Math.Min(1, e.GetPosition(this).X / Math.Max(1, ActualWidth)));
            mute = false;
        }
        void Fire(bool done)
        {
            var m = Moved;
            if (m != null) m(Value, done);
        }
        protected override void OnValueChanged(double a, double b)
        {
            base.OnValueChanged(a, b);
            if (!mute) Fire(true);
        }
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Dragging = true;
            CaptureMouse();
            From(e);
            Fire(false);
            e.Handled = true;
        }
        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            if (Dragging)
            {
                From(e);
                Fire(false);
                e.Handled = true;
            }
        }
        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!Dragging) return;
            From(e);
            Dragging = false;
            ReleaseMouseCapture();
            Fire(true);
            e.Handled = true;
        }
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            Dragging = false;
            base.OnLostMouseCapture(e);
        }
    }

    // Menu shown when right-clicking the tray icon or the player.
    sealed class MenuWindow : Window
    {
        readonly List<Action> sync = new List<Action>();
        readonly TextBlock app, what, openText;
        readonly Image icon;
        readonly Button open;
        public MenuWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            Title = "Rima";
            SizeToContent = SizeToContent.Height;
            Width = 292;
            FontFamily = (FontFamily)Ui.Res("Font");
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = Top = -10000;
            var p = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(10, 8, 10, 10) };
            icon = new Image { Width = 28, Height = 28, Margin = new Thickness(0, 0, 10, 0) };
            head.Children.Add(icon);
            var names = new StackPanel();
            app = Ui.Txt("", 14, Ui.Br("Text"), true);
            what = Ui.Txt("", 12, Ui.Br("Sub"));
            what.TextWrapping = TextWrapping.NoWrap;
            what.TextTrimming = TextTrimming.CharacterEllipsis;
            names.Children.Add(app);
            names.Children.Add(what);
            head.Children.Add(names);
            p.Children.Add(head);
            p.Children.Add(Line());
            p.Children.Add(Item(L.T("Çaları göster", "Show player"), "\uE8A7", () => Program.ShowPlayer()));
            var seg = new UniformGrid { Rows = 1 };
            foreach (var q in new[] { "mini|" + L.T("Küçük", "Small"), "cover|" + L.T("Orta", "Medium"), "lyrics|" + L.T("Sözler", "Lyrics") })
            {
                string id = q.Split('|')[0];
                var r = new RadioButton { Style = Ui.St("Seg"), Content = q.Split('|')[1], GroupName = "menuview" };
                r.Checked += (o, e) =>
                {
                    if (Store.Current.View != id) Store.Update(s => s.View = id);
                };
                sync.Add(() => r.IsChecked = Store.Current.View == id);
                seg.Children.Add(r);
            }
            p.Children.Add(new Border { Background = Ui.Br("Nav"), CornerRadius = new CornerRadius(8), Padding = new Thickness(3),
                Margin = new Thickness(8, 4, 8, 6), Child = seg });
            p.Children.Add(Toggle(L.T("Her zaman üstte", "Always on top"), s => s.Topmost, (s, v) => s.Topmost = v));
            p.Children.Add(Line());
            open = Item("", "\uE8D6", () => Program.OpenApp());
            openText = (TextBlock)((StackPanel)open.Content).Children[1];
            p.Children.Add(open);
            p.Children.Add(Item(L.T("Ayarlar", "Settings"), "\uE713", () => Program.ShowSettings()));
            p.Children.Add(Item(L.T("Çıkış", "Quit"), "\uE7E8", () => Program.Exit()));
            Content =
                new Border { Margin = new Thickness(14), CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromRgb(0x24, 0x25, 0x29)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x3C, 0x3E, 0x44)), BorderThickness = new Thickness(1), Padding = new Thickness(5),
                    Child = p, Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = .45, Direction = 270 } };
            Deactivated += (o, e) => Hide();
            KeyDown += (o, e) =>
            {
                if (e.Key == Key.Escape) Hide();
            };
            Store.Changed += () => Dispatcher.BeginInvoke((Action)Sync);
        }
        static UIElement Line()
        {
            return new Border { Height = 1, Background = new SolidColorBrush(Color.FromRgb(0x38, 0x3A, 0x3F)), Margin = new Thickness(6, 4, 6, 4) };
        }
        void Sync()
        {
            foreach (var a in sync) a();
        }
        UIElement Toggle(string text, Func<Settings, bool> get, Action<Settings, bool> set)
        {
            var sw = Ui.Switch(text, get, set, sync);
            sw.IsHitTestVisible = false;
            sw.Focusable = false;
            var g = new DockPanel();
            DockPanel.SetDock(sw, Dock.Right);
            g.Children.Add(sw);
            g.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Style = Ui.St("MenuItem"), Content = g };
            AutomationProperties.SetName(b, text);
            b.Click += (o, e) =>
            {
                bool v = !get(Store.Current);
                Store.Update(s => set(s, v));
            };
            return b;
        }
        Button Item(string text, string glyph, Action run)
        {
            var g = new StackPanel { Orientation = Orientation.Horizontal };
            var i = Ui.Glyph(glyph, 15);
            i.Width = 26;
            i.VerticalAlignment = VerticalAlignment.Center;
            i.Foreground = Ui.Br("Sub");
            g.Children.Add(i);
            g.Children.Add(new TextBlock { Text = text });
            var b = new Button { Style = Ui.St("MenuItem"), Content = g };
            AutomationProperties.SetName(b, text);
            b.Click += (o, e) =>
            {
                Hide();
                run();
            };
            return b;
        }
        public void Open(POINT p)
        {
            Sync();
            var t = Program.Media.Current;
            string key = t != null ? t.App : Program.PreferredApp(), nm = key == "" ? "" : Apps.NameOf(key);
            app.Text = nm == "" ? "Rima" : nm;
            what.Text = t == null ? L.T("Bir şey çalmıyor", "Nothing playing") : t.Title + (t.Artist == "" ? "" : ", " + t.Artist);
            icon.Source = key == "" ? null : Ui.AppIcon(key, t == null ? null : t.Aumid);
            icon.Visibility = icon.Source == null ? Visibility.Collapsed : Visibility.Visible;
            open.Visibility = key == "" ? Visibility.Collapsed : Visibility.Visible;
            openText.Text = L.Tr ? nm + " uygulamasını aç" : "Open " + nm;
            AutomationProperties.SetName(open, openText.Text);
            var h = new WindowInteropHelper(this).EnsureHandle();
            N.SetWindowPos(h, IntPtr.Zero, p.X - 50, p.Y - 50, 0, 0, 0x15);
            Show();
            UpdateLayout(); // move to the right display first so the DPI settles
            var mi = new MONITORINFOEX();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
            N.GetMonitorInfo(N.MonitorFromPoint(p, 2), ref mi);
            RECT r;
            N.GetWindowRect(h, out r);
            int m = r.W * 14 / 292, x = p.X - r.W / 2, y = p.Y - r.H + m - 6;
            if (y < mi.Work.T - m) y = p.Y - m + 6;
            x = Math.Max(mi.Work.L - m + 6, Math.Min(mi.Work.R - r.W + m - 6, x));
            y = Math.Max(mi.Work.T - m, Math.Min(mi.Work.B - r.H + m - 6, y));
            N.SetWindowPos(h, (IntPtr)(-1), x, y, 0, 0, 0x11);
            N.SetForegroundWindow(h);
            Activate();
        }
    }

    sealed class SettingsWindow : Window
    {
        readonly List<Action> sync = new List<Action>();
        readonly List<StackPanel> pages = new List<StackPanel>();
        readonly StackPanel nav = new StackPanel { Margin = new Thickness(10, 0, 10, 0) };
        readonly ScrollViewer scroll;
        readonly TextBlock title, status;
        readonly Ellipse dot;
        readonly Action onChange;
        StackPanel cur;
        public int PageIndex
        {
            get
            {
                for (int i = 0; i < nav.Children.Count; i++)
                    if (((RadioButton)nav.Children[i]).IsChecked == true) return i;
                return 0;
            }
        }

        public SettingsWindow(int page)
        {
            Title = L.T("Rima Ayarları", "Rima Settings");
            Width = 820;
            Height = 600;
            MinWidth = 720;
            MinHeight = 460;
            Background = Ui.Br("Bg");
            FontFamily = (FontFamily)Ui.Res("Font");
            FontSize = 14;
            Foreground = Ui.Br("Text");
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Icon = Program.Icon;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            SourceInitialized += (o, e) =>
            {
                int on = 1, c = 0x001F1C1B;
                var h = new WindowInteropHelper(this).Handle;
                N.DwmSetWindowAttribute(h, 20, ref on, 4);
                N.DwmSetWindowAttribute(h, 35, ref c, 4);
                Center(h);
            };
            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(212) });
            root.ColumnDefinitions.Add(new ColumnDefinition());
            Content = root;

            var side = new DockPanel { Background = Ui.Br("Nav"), LastChildFill = false };
            root.Children.Add(side);
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(22, 22, 12, 22) };
            brand.Children.Add(new Image { Source = Program.Icon, Width = 28, Height = 28, Margin = new Thickness(0, 0, 11, 0) });
            brand.Children.Add(new TextBlock { Text = "Rima", FontSize = 21, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)Ui.Res("Display"),
                VerticalAlignment = VerticalAlignment.Center });
            DockPanel.SetDock(brand, Dock.Top);
            side.Children.Add(brand);
            DockPanel.SetDock(nav, Dock.Top);
            side.Children.Add(nav);
            var foot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(22, 0, 10, 20) };
            dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 5, 9, 0), VerticalAlignment = VerticalAlignment.Top };
            status = Ui.Txt("", 12.5, Ui.Br("Sub"));
            status.MaxWidth = 160;
            foot.Children.Add(dot);
            foot.Children.Add(status);
            DockPanel.SetDock(foot, Dock.Bottom);
            side.Children.Add(foot);

            scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false };
            Grid.SetColumn(scroll, 1);
            root.Children.Add(scroll);
            var body = new StackPanel { Margin = new Thickness(32, 22, 32, 28), MaxWidth = 680 };
            scroll.Content = body;
            title = new TextBlock { FontSize = 22, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)Ui.Res("Display"),
                Margin = new Thickness(0, 0, 0, 12) };
            body.Children.Add(title);
            Page(body, L.T("Görünüm", "Appearance"), "\uE790");
            Look();
            Page(body, L.T("Davranış", "Behavior"), "\uE7C4");
            Behavior();
            Page(body, L.T("Şarkı sözleri", "Lyrics"), "\uE8D6");
            LyricsPage();
            Page(body, L.T("Genel", "General"), "\uE713");
            General();
            ((RadioButton)nav.Children[page]).IsChecked = true;

            onChange = () => Dispatcher.BeginInvoke((Action)Sync);
            Store.Changed += onChange;
            Program.Media.Changed += onChange;
            Sync();
            Closed += (o, e) =>
            {
                Store.Changed -= onChange;
                Program.Media.Changed -= onChange;
            };
        }
        static void Center(IntPtr h)
        {
            foreach (var m in MonitorItem.All())
                if (m.Primary)
                {
                    N.SetWindowPos(h, IntPtr.Zero, m.Work.L + 10, m.Work.T + 10, 0, 0, 0x15);
                    int w = (int)Math.Min(m.Work.W * .94, 820 * m.Scale), q = (int)Math.Min(m.Work.H * .92, 600 * m.Scale);
                    N.SetWindowPos(h, IntPtr.Zero, m.Work.L + (m.Work.W - w) / 2, m.Work.T + (m.Work.H - q) / 2, w, q, 0x14);
                }
        }
        void Sync()
        {
            foreach (var a in sync) a();
            var t = Program.Media.Current;
            dot.Fill = t != null && t.Playing ? Ui.Br("Accent") : Ui.Br("Edge");
            string nm = t == null ? "" : Apps.NameOf(t.App);
            status.Text = t == null   ? L.T("Bir şey çalmıyor", "Nothing playing")
                          : t.Playing ? nm + L.T(", çalıyor", ", playing")
                                      : nm + L.T(", duraklatıldı", ", paused");
        }

        // ---- Pages ----
        void Look()
        {
            Head(L.T("Boyut", "Size"));
            var g = new UniformGrid { Rows = 1, Margin = new Thickness(-4, 0, -4, 12) };
            cur.Children.Add(g);
            foreach (var p in new[] { "mini|" + L.T("Küçük", "Small"), "cover|" + L.T("Orta", "Medium"), "lyrics|" + L.T("Sözler", "Lyrics") })
            {
                string id = p.Split('|')[0], nm = p.Split('|')[1];
                var s = new StackPanel();
                s.Children.Add(Sketch(id));
                s.Children.Add(new TextBlock { Text = nm, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 1) });
                var r =
                    new RadioButton { Style = Ui.St("Tile"), Content = s, GroupName = "view", Padding = new Thickness(8, 16, 8, 9), Margin = new Thickness(4) };
                AutomationProperties.SetName(r, nm);
                r.Checked += (o, e) =>
                {
                    if (Store.Current.View != id) Store.Update(q => q.View = id);
                };
                sync.Add(() => r.IsChecked = Store.Current.View == id);
                g.Children.Add(r);
            }
            Toggle(L.T("Hareketli arka plan", "Moving background"),
                L.T("Söz ekranında kapak renkleri yavaşça döner. Pilde kendiliğinden durur.",
                    "Cover colors drift slowly behind the lyrics. Stops by itself on battery."),
                s => s.Motion, (s, v) => s.Motion = v);
        }

        // Small drawings for the size options
        static UIElement Sketch(string id)
        {
            var c = new Canvas { Width = 74, Height = 118, ClipToBounds = true };
            double h = id == "mini" ? 24 : 118, top = (118 - h) / 2;
            Action<double, double, double, double, double, Brush, double> add = (x, y, w, q, rad, b, op) =>
            {
                var e = new Border { Width = w, Height = q, CornerRadius = new CornerRadius(rad), Background = b, Opacity = op };
                Canvas.SetLeft(e, x);
                Canvas.SetTop(e, top + y);
                c.Children.Add(e);
            };
            Brush ac = Ui.Br("Accent"), wh = Brushes.White;
            add(0, 0, 74, h, 6, new SolidColorBrush(Color.FromRgb(0x45, 0x48, 0x50)), 1);
            if (id == "mini")
            {
                add(4, 4, 16, 16, 3, ac, 1);
                add(25, 6, 30, 4, 2, wh, .95);
                add(25, 14, 20, 3, 1.5, wh, .5);
            }
            else if (id == "cover")
            {
                add(7, 7, 60, 60, 4, ac, 1);
                add(7, 75, 40, 4, 2, wh, .95);
                add(7, 83, 26, 3, 1.5, wh, .5);
                add(7, 92, 60, 2, 1, wh, .4);
                for (int i = 0; i < 3; i++) add(20 + i * 14, 100, 6, 6, 3, wh, .9);
            }
            else
            {
                add(7, 7, 13, 13, 3, ac, 1);
                add(24, 9, 26, 3, 1.5, wh, .8);
                add(24, 15, 18, 3, 1.5, wh, .4);
                add(7, 34, 44, 6, 3, wh, 1);
                double[] w = { 56, 38, 50, 30 };
                for (int i = 0; i < 4; i++) add(7, 50 + i * 15, w[i], 6, 3, wh, .4 - i * .07);
            }
            return c;
        }

        void Behavior()
        {
            Head(L.T("Kendiliğinden gizle", "Hide automatically"));
            Toggle(L.T("Müzik çalmıyorken", "When nothing is playing"),
                L.T("Şarkı durunca birkaç saniye içinde kaybolur, yeniden başlayınca aynı yerde belirir.",
                    "Disappears a few seconds after the music stops and returns to the same spot when it starts again."),
                s => s.HideIdle, (s, v) => s.HideIdle = v);
            var cov = Toggle(L.T("Üstüne pencere gelince", "When a window covers it"),
                L.T("Yarısından fazlası kapanınca gizlenir, önü açılınca geri gelir. İğneliyken çalar hep üstte durduğu için geçerli değildir.",
                    "Hides when more than half is covered and returns when the space is clear. Doesn't apply while pinned, since the player stays on top."),
                s => s.HideCovered, (s, v) => s.HideCovered = v);
            sync.Add(() => cov.Opacity = Store.Current.Topmost ? .5 : 1);
            Toggle(L.T("Aynı ekranda tam ekran uygulama açılınca", "When an app goes full screen on the same display"),
                L.T("Film ya da oyun sırasında iğneli olsa bile gizlenir.", "Hides during films and games, even while pinned."), s => s.HideFull,
                (s, v) => s.HideFull = v);
            Head(L.T("Pencere", "Window"));
            Toggle(L.T("Her zaman üstte", "Always on top"), L.T("Çalardaki iğne düğmesiyle aynıdır.", "Same as the pin button on the player."), s => s.Topmost,
                (s, v) => s.Topmost = v);
        }

        void LyricsPage()
        {
            Toggle(L.T("Sözleri internetten getir", "Get lyrics online"),
                L.T("Şarkı adı, sanatçı, albüm ve süre lrclib.net adresine gönderilir.", "Sends the song title, artist, album and duration to lrclib.net."),
                s => s.Online, (s, v) => s.Online = v);
            Range(L.T("Yazı boyutu", "Text size"), null, 16, 40, 1, s => s.LyricSize, (s, v) => s.LyricSize = v, v => v.ToString("0"));
            Range(L.T("Zamanlama", "Timing"),
                L.T("Sözler geç geliyorsa artır, erken geliyorsa azalt.", "Increase if lyrics arrive late, decrease if they arrive early."), -3, 3, .1,
                s => s.LyricOffset, (s, v) => s.LyricOffset = v, v => (v > .04 ? "+" : "") + v.ToString("0.0", L.Culture) + L.T(" sn", " s"));
            Toggle(L.T("Uzak satırları bulanıklaştır", "Blur distant lines"), null, s => s.Blur, (s, v) => s.Blur = v);
        }

        void General()
        {
            var c = new ComboBox { Width = 250 };
            bool mute = false;
            Action load = () =>
            {
                mute = true;
                c.Items.Clear();
                foreach (var k in AppList())
                {
                    var it = new ComboBoxItem { Content = AppItem(k.Key, k.Value), Tag = k.Key };
                    AutomationProperties.SetName(it, k.Value);
                    c.Items.Add(it);
                    if (k.Key == Store.Current.App) c.SelectedItem = it;
                }
                mute = false;
            };
            c.DropDownOpened += (o, e) => load();
            load();
            c.SelectionChanged += (o, e) =>
            {
                var it = c.SelectedItem as ComboBoxItem;
                if (!mute && it != null) Store.Update(s => s.App = (string)it.Tag);
            };
            Row(L.T("Müzik uygulaması", "Music app"),
                L.T("Yalnızca burada seçilen gösterilir. \"Müzik uygulamaları\" tarayıcıdaki sesleri dışarıda bırakır.",
                    "Only this is shown. \"Music apps\" leaves out sound from web browsers."),
                c);
            var g = new UniformGrid { Rows = 1 };
            string[] lb = { L.T("Otomatik", "Automatic"), "Türkçe", "English" }, vl = { "", "tr", "en" };
            for (int i = 0; i < 3; i++)
            {
                string v = vl[i];
                var r = new RadioButton { Style = Ui.St("Seg"), Content = lb[i], GroupName = "lang" };
                r.Checked += (o, e) =>
                {
                    if (Store.Current.Lang != v) Store.Update(s => s.Lang = v);
                };
                sync.Add(() => r.IsChecked = Store.Current.Lang == v);
                g.Children.Add(r);
            }
            Row(L.T("Dil", "Language"), null,
                new Border { Background = Ui.Br("Nav"), CornerRadius = new CornerRadius(8), Padding = new Thickness(3), Child = g });
            var st = new CheckBox { Style = Ui.St("Switch"), IsChecked = Program.Startup };
            RoutedEventHandler sh = (o, e) =>
            {
                try
                {
                    if (Program.Startup != (st.IsChecked == true)) Program.Startup = st.IsChecked == true;
                }
                catch (Exception ex)
                {
                    Program.Log(ex);
                }
            };
            st.Checked += sh;
            st.Unchecked += sh;
            Row(L.T("Windows ile başlat", "Start with Windows"),
                L.T("Arka planda açılır, müzik başlayınca görünür.", "Starts in the background and appears when music plays."), st);
            var gh = new Button { Style = Ui.St("Plain"), Content = "GitHub" };
            AutomationProperties.SetName(gh, "GitHub");
            gh.Click += (o, e) =>
            {
                try
                {
                    System.Diagnostics.Process.Start(Program.Url);
                }
                catch (Exception ex)
                {
                    Program.Log(ex);
                }
            };
            Row(L.T("Sürüm ", "Version ") + Program.Version, L.T("Açık kaynaklı, MIT lisanslı.", "Open source under the MIT license."), gh);
        }
        static List<KeyValuePair<string, string>> AppList()
        {
            var l = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("", L.T("Müzik uygulamaları", "Music apps")) };
            var keys = new List<string>();
            foreach (var a in Apps.Installed()) keys.Add(a.Key);
            foreach (var a in Apps.WithSound())
                if (!keys.Contains(a.Key)) keys.Add(a.Key);
            var t = Program.Media.Current;
            if (t != null && !keys.Contains(t.App)) keys.Add(t.App);
            string sel = Store.Current.App;
            if (sel != "" && sel != "*" && !keys.Contains(sel)) keys.Add(sel);
            foreach (var k in keys) l.Add(new KeyValuePair<string, string>(k, Apps.NameOf(k)));
            l.Add(new KeyValuePair<string, string>("*", L.T("Her şey", "Everything")));
            return l;
        }
        static UIElement AppItem(string key, string name)
        {
            var t = Program.Media.Current;
            var src = key == "" || key == "*" ? null : Ui.AppIcon(key, t != null && t.App == key ? t.Aumid : null);
            FrameworkElement im;
            if (src != null)
                im = new Image { Source = src, Width = 20, Height = 20 };
            else
            {
                var q = Ui.Glyph(key == "*" ? "\uE774" : "\uE8D6", 15);
                q.Width = 20;
                q.TextAlignment = TextAlignment.Center;
                im = q;
            }
            im.Margin = new Thickness(0, 0, 10, 0);
            im.VerticalAlignment = VerticalAlignment.Center;
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(im);
            p.Children.Add(
                new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 180 });
            return p;
        }

        // ---- Builders ----
        void Page(Panel body, string name, string icon)
        {
            var p = new StackPanel { Visibility = Visibility.Collapsed };
            pages.Add(p);
            body.Children.Add(p);
            cur = p;
            var r = new RadioButton { Style = Ui.St("NavItem"), Content = name, Tag = icon, GroupName = "nav" };
            r.Checked += (o, e) =>
            {
                foreach (var q in pages) q.Visibility = q == p ? Visibility.Visible : Visibility.Collapsed;
                title.Text = name;
                scroll.ScrollToTop();
            };
            nav.Children.Add(r);
        }
        void Head(string t)
        {
            var h = Ui.Txt(t, 14.5, Ui.Br("Text"), true);
            h.Margin = new Thickness(0, cur.Children.Count == 0 ? 2 : 26, 0, 6);
            cur.Children.Add(h);
        }
        FrameworkElement Row(string name, string desc, FrameworkElement control)
        {
            var g = new Grid { MinHeight = 52 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 9, 24, 9) };
            s.Children.Add(Ui.Txt(name, 14, Ui.Br("Text")));
            if (desc != null)
            {
                var d = Ui.Txt(desc, 12.5, Ui.Br("Sub"));
                d.Margin = new Thickness(0, 2, 0, 0);
                s.Children.Add(d);
            }
            g.Children.Add(s);
            Grid.SetColumn(control, 1);
            control.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(control);
            AutomationProperties.SetName(control, name);
            var b = new Border { Child = g, BorderBrush = Ui.Br("Line"), BorderThickness = new Thickness(0, 0, 0, 1) };
            cur.Children.Add(b);
            return b;
        }
        FrameworkElement Toggle(string name, string desc, Func<Settings, bool> get, Action<Settings, bool> set)
        {
            return Row(name, desc, Ui.Switch(name, get, set, sync));
        }
        void Range(
            string name, string desc, double min, double max, double step, Func<Settings, double> get, Action<Settings, double> set, Func<double, string> fmt)
        {
            var sl = new Slider { Minimum = min, Maximum = max, Width = 180, SmallChange = step, LargeChange = step * 5,
                VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(sl, name);
            var v0 = new TextBlock { Width = 62, TextAlignment = TextAlignment.Right, Foreground = Ui.Br("Sub"), FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center };
            bool mute = true;
            sl.ValueChanged += (o, e) =>
            {
                double v = Math.Round(sl.Value / step) * step;
                v0.Text = fmt(v);
                if (!mute) Store.Update(s => set(s, v));
            };
            sync.Add(() =>
            {
                double v = get(Store.Current);
                if (!sl.IsMouseCaptureWithin)
                {
                    mute = true;
                    sl.Value = v;
                }
                v0.Text = fmt(v);
                mute = false;
            });
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(sl);
            p.Children.Add(v0);
            Row(name, desc, p);
        }
    }
}
