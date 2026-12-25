using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Rima
{
    // Three fixed sizes: a small strip, a medium view with the cover, and a lyrics view exactly as large. All share one width.
    sealed class PlayerWindow : Window
    {
        const double W = 340, BigH = 540, MiniH = 104, ControlsH = 206;
        readonly Grid root = new Grid { ClipToBounds = true },
                      back = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                      art = new Grid { VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true }, full = new Grid(), mini = new Grid(),
                      header = new Grid(), empty = new Grid();
        readonly StackPanel bottom = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(22, 0, 22, 14) },
                            names = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        readonly LyricsView lyr = new LyricsView();
        readonly Border winButtons;
        readonly Image[] bk = { new Image(), new Image() }, cv = { new Image(), new Image() };
        int bi, ci;
        readonly Border thumb = Round(8), miniArt = new Border();
        readonly RotateTransform spin = new RotateTransform();
        readonly TextBlock title = T(19, true, 1), artist = T(14.5, false, .78), hTitle = T(15, true, 1), hArtist = T(13, false, .76), mTitle = T(14, true, 1),
                           mArtist = T(12.5, false, .78), tNow = T(11, false, .72), tLeft = T(11, false, .72), emptyText = T(17, true, .92), noArt;
        readonly Scrub pos = new Scrub(L.T("Şarkıdaki konum", "Song position")), vol = new Scrub(L.T("Sistem sesi", "System volume"));
        readonly Grid volRow = new Grid { Margin = new Thickness(10, 0, 10, 0) };
        readonly Border miniFill = new Border { Background = Brushes.White, Opacity = .9, HorizontalAlignment = HorizontalAlignment.Left };
        readonly Button play, prev, next, shuffle, repeat, lyricBtn, more, mPlay, mPrev, mNext, emptyOpen, pin, mPin, shrink;
        readonly StackPanel emptyBox;
        readonly DispatcherTimer tick = new DispatcherTimer(DispatcherPriority.Render);
        DispatcherTimer idle;
        readonly DispatcherTimer volTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; // follows changes made elsewhere
        Track now;
        LyricDoc doc;
        string lyricKey = "", artKey = "?";
        string view;
        bool compact, hover, spinning, playIcon = true, volBusy;
        DateTime volAt, scrubAt;
        int loadSeq;

        static TextBlock T(double size, bool semi, double op)
        {
            return new TextBlock { FontSize = size, FontWeight = semi ? FontWeights.SemiBold : FontWeights.Normal, Opacity = op, Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
        }
        static Border Round(double r)
        {
            return new Border { CornerRadius = new CornerRadius(r) };
        }

        public PlayerWindow()
        {
            Title = "Rima";
            ShowInTaskbar = false;
            Icon = Program.Icon;
            var s = Store.Current;
            view = s.View;
            Width = W;
            Height = HeightOf(view);
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1C, 0x1F));
            FontFamily = (FontFamily)Ui.Res("Font");
            Foreground = Brushes.White;
            UseLayoutRounding = true;
            Topmost = s.Topmost;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(0),
                GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            SourceInitialized += (o, e) => Placed();
            Content = root;

            // Backdrop and cover
            back.RenderTransformOrigin = new Point(.5, .5);
            back.RenderTransform = spin;
            foreach (var i in bk)
            {
                i.Stretch = Stretch.Fill;
                RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.Linear);
                back.Children.Add(i);
            }
            root.Children.Add(back);
            foreach (var i in cv)
            {
                i.Stretch = Stretch.UniformToFill;
                i.HorizontalAlignment = HorizontalAlignment.Center;
                i.VerticalAlignment = VerticalAlignment.Center;
                RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
                art.Children.Add(i);
            }
            noArt = Ui.Glyph("\uE8D6", 84);
            noArt.Foreground = Brushes.White;
            noArt.Opacity = .22;
            noArt.HorizontalAlignment = HorizontalAlignment.Center;
            noArt.VerticalAlignment = VerticalAlignment.Center;
            art.Children.Add(noArt);
            art.OpacityMask = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.Black, 0), new GradientStop(Colors.Black, .7),
                new GradientStop(Color.FromArgb(120, 0, 0, 0), .87), new GradientStop(Colors.Transparent, 1) },
                90);
            root.Children.Add(art);

            // Header of the lyrics view
            header.Margin = new Thickness(18, 18, 78, 0);
            header.Height = 50;
            header.VerticalAlignment = VerticalAlignment.Top;
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition());
            thumb.Width = thumb.Height = 50;
            thumb.Margin = new Thickness(0, 0, 12, 0);
            RenderOptions.SetBitmapScalingMode(thumb, BitmapScalingMode.HighQuality);
            header.Children.Add(thumb);
            var hs = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            hs.Children.Add(hTitle);
            hs.Children.Add(hArtist);
            Grid.SetColumn(hs, 1);
            header.Children.Add(hs);
            lyr.Margin = new Thickness(0, 76, 0, 0);
            lyr.Seek += t => Program.Media.Seek(Math.Max(0, t - Store.Current.LyricOffset));
            full.Children.Add(lyr);
            full.Children.Add(header);

            // Bottom section
            title.FontFamily = (FontFamily)Ui.Res("Display");
            names.Children.Add(title);
            names.Children.Add(artist);
            bottom.Children.Add(names);
            bottom.Children.Add(pos);
            var times = new DockPanel { Margin = new Thickness(0, -3, 0, 4) };
            DockPanel.SetDock(tLeft, Dock.Right);
            times.Children.Add(tLeft);
            times.Children.Add(tNow);
            bottom.Children.Add(times);
            pos.Moved += (v, done) =>
            {
                if (now == null) return;
                tNow.Text = Clock(v * now.Dur);
                tLeft.Text = "-" + Clock(now.Dur - v * now.Dur);
                if (done) Program.Media.Seek(v * now.Dur);
            };
            var bar = new Grid { Height = 52 };
            for (int i = 0; i < 5; i++)
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 0 || i == 4 ? new GridLength(38) : new GridLength(1, GridUnitType.Star) });
            shuffle = Ui.IconButton(L.T("Karışık çal", "Shuffle"), Ui.Glyph("\uE8B1", 15), 34, () => Program.Media.Shuffle());
            prev = Ui.IconButton(L.T("Önceki", "Previous"), Ui.Draw(Ui.Prev, 17), 44, () => Program.Media.Prev());
            play = Ui.IconButton(L.T("Çal", "Play"), Ui.Draw(Ui.Play, 25), 48, () => Program.Media.Toggle());
            next = Ui.IconButton(L.T("Sonraki", "Next"), Ui.Draw(Ui.Next, 17), 44, () => Program.Media.Next());
            repeat = Ui.IconButton(L.T("Yinele", "Repeat"), Ui.Glyph("\uE8EE", 15), 34, () => Program.Media.Repeat());
            int n = 0;
            foreach (var b in new[] { shuffle, prev, play, next, repeat })
            {
                Grid.SetColumn(b, n++);
                bar.Children.Add(b);
            }
            bottom.Children.Add(bar);
            var low = new DockPanel { Margin = new Thickness(-6, 4, -6, 0) };
            lyricBtn = Ui.IconButton(L.T("Şarkı sözleri", "Lyrics"), Quote(), 34, () => Store.Update(q => q.ShowLyrics = !q.ShowLyrics));
            more = Ui.IconButton(L.T("Menü", "Menu"), Ui.Glyph("\uE712", 16), 34,
                () =>
                {
                    var p = more.PointToScreen(new Point(17, 0));
                    Program.ShowMenu(new POINT((int)p.X, (int)p.Y));
                });
            shrink = Ui.IconButton(L.T("Küçük görünüm", "Small view"), Ui.Glyph("\uE73F", 14), 34, () => Store.Update(q => q.View = "mini"));
            DockPanel.SetDock(lyricBtn, Dock.Left);
            DockPanel.SetDock(more, Dock.Right);
            DockPanel.SetDock(shrink, Dock.Right);
            low.Children.Add(lyricBtn);
            low.Children.Add(more);
            low.Children.Add(shrink);
            volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            volRow.ColumnDefinitions.Add(new ColumnDefinition());
            volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var v0 = Ui.Glyph("\uE992", 14);
            var v1 = Ui.Glyph("\uE995", 14);
            v0.Opacity = v1.Opacity = .7;
            v0.VerticalAlignment = v1.VerticalAlignment = VerticalAlignment.Center;
            vol.Margin = new Thickness(8, 0, 8, 0);
            Grid.SetColumn(vol, 1);
            Grid.SetColumn(v1, 2);
            volRow.Children.Add(v0);
            volRow.Children.Add(vol);
            volRow.Children.Add(v1);
            low.Children.Add(volRow);
            bottom.Children.Add(low);
            vol.Moved += (v, done) => SetVolume((float)v);
            full.Children.Add(bottom);
            root.Children.Add(full);

            // Small strip: cover on the left, title and window buttons on top, playback below. Every button has its own spot.
            mini.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(MiniH) });
            mini.ColumnDefinitions.Add(new ColumnDefinition());
            RenderOptions.SetBitmapScalingMode(miniArt, BitmapScalingMode.HighQuality);
            mini.Children.Add(miniArt);
            var mg = new Grid { Margin = new Thickness(14, 9, 8, 8) };
            mg.ColumnDefinitions.Add(new ColumnDefinition());
            mg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mg.RowDefinitions.Add(new RowDefinition());
            mg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(mg, 1);
            mini.Children.Add(mg);
            var ms = new StackPanel { Margin = new Thickness(0, 2, 8, 0) };
            ms.Children.Add(mTitle);
            ms.Children.Add(mArtist);
            mg.Children.Add(ms);
            mPin = Ui.IconButton(L.T("Her zaman üstte", "Always on top"), Ui.Glyph("\uE718", 12), 24, Pin);
            var mClose = Ui.IconButton(L.T("Kapat (tepsiden yeniden açılır)", "Close (reopen from the tray)"), Ui.Glyph("\uE8BB", 10), 24, Program.Dismiss);
            var mw = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            mw.Children.Add(mPin);
            mw.Children.Add(mClose);
            Grid.SetColumn(mw, 1);
            mg.Children.Add(mw);
            mPrev = Ui.IconButton(L.T("Önceki", "Previous"), Ui.Draw(Ui.Prev, 13), 34, () => Program.Media.Prev());
            mPlay = Ui.IconButton(L.T("Çal", "Play"), Ui.Draw(Ui.Play, 19), 34, () => Program.Media.Toggle());
            mNext = Ui.IconButton(L.T("Sonraki", "Next"), Ui.Draw(Ui.Next, 13), 34, () => Program.Media.Next());
            var grow = Ui.IconButton(L.T("Büyüt", "Expand"), Ui.Glyph("\uE740", 13), 30, () => Store.Update(q => q.View = q.Big));
            var mb = new DockPanel { LastChildFill = false, Margin = new Thickness(-8, 0, 0, 0) };
            DockPanel.SetDock(grow, Dock.Right);
            mb.Children.Add(grow);
            mPlay.Margin = new Thickness(4, 0, 4, 0);
            mb.Children.Add(mPrev);
            mb.Children.Add(mPlay);
            mb.Children.Add(mNext);
            Grid.SetRow(mb, 1);
            Grid.SetColumnSpan(mb, 2);
            mg.Children.Add(mb);
            var line =
                new Grid { Height = 3, VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)) };
            line.Children.Add(miniFill);
            Grid.SetColumn(line, 1);
            mini.Children.Add(line);
            root.Children.Add(mini);

            // Empty state
            var es = emptyBox = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(26, 0, 26, 0) };
            emptyText.TextWrapping = TextWrapping.Wrap;
            emptyText.TextAlignment = TextAlignment.Center;
            es.Children.Add(emptyText);
            emptyOpen = new Button { Style = Ui.St("Plain"), Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255)) };
            emptyOpen.Click += (o, e) => Program.OpenApp();
            es.Children.Add(emptyOpen);
            empty.Children.Add(es);
            root.Children.Add(empty);

            // Window buttons in the medium and lyrics views: only while the mouse is over the window
            pin = Ui.IconButton(L.T("Her zaman üstte", "Always on top"), Ui.Glyph("\uE718", 12), 26, Pin);
            var close = Ui.IconButton(L.T("Kapat (tepsiden yeniden açılır)", "Close (reopen from the tray)"), Ui.Glyph("\uE8BB", 10), 26, Program.Dismiss);
            var wb = new StackPanel { Orientation = Orientation.Horizontal };
            wb.Children.Add(pin);
            wb.Children.Add(close);
            winButtons = new Border { Child = wb, CornerRadius = new CornerRadius(13), HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 10, 0), Opacity = 0, IsHitTestVisible = false };
            root.Children.Add(winButtons);

            foreach (var b in new[] { prev, play, next, mPrev, mPlay, mNext })
            {
                // their purpose is obvious; don't let a tooltip cover them
                b.Style = Ui.St("IcoPlay");
                b.ToolTip = null;
            }
            Input();
            SizeChanged += (o, e) => Arrange();
            LocationChanged += (o, e) => Remember();
            IsVisibleChanged += (o, e) =>
            {
                if (IsVisible)
                {
                    volTick.Start();
                    ReadVolume();
                }
                else
                {
                    volTick.Stop();
                    Hover(false);
                }
                Wake();
            };
            StateChanged += (o, e) =>
            {
                if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
                Wake();
            };
            Program.Media.Changed += OnMedia;
            Store.Changed += OnStore;
            Closed += (o, e) =>
            {
                Program.Media.Changed -= OnMedia;
                Store.Changed -= OnStore;
                tick.Stop();
                volTick.Stop();
            };
            tick.Tick += (o, e) => Tick();
            volTick.Tick += (o, e) => ReadVolume();
            Refresh();
            Arrange();
        }

        // A triangle's center of mass sits to the left; nudged right so it looks centered.
        static FrameworkElement Icon2(bool playing, double h)
        {
            var d = Ui.Draw(playing ? Ui.Pause : Ui.Play, h, playing ? 2.2 : 1.8);
            if (!playing) d.Margin = new Thickness(h * .12, 0, 0, 0);
            return d;
        }

        // Quotation marks in a speech bubble: the lyrics button
        static FrameworkElement Quote()
        {
            var g = new Grid { Width = 21, Height = 19 };
            var src = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1);
            var o = new Path {
                Data = Geometry.Parse(
                    "M4,1 H17 A3.2,3.2 0 0 1 20.2,4.2 V11.4 A3.2,3.2 0 0 1 17,14.6 H10 L6.2,18 V14.6 H4 A3.2,3.2 0 0 1 0.8,11.4 V4.2 A3.2,3.2 0 0 1 4,1 Z"),
                StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round
            };
            o.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = src });
            var q = new Path {
                Data = Geometry.Parse(
                    "M6.4,5.2 H9.4 V8 Q9.4,10.2 7,10.7 V9.4 Q8,9 8,8.2 H6.4 Z M11.8,5.2 H14.8 V8 Q14.8,10.2 12.4,10.7 V9.4 Q13.4,9 13.4,8.2 H11.8 Z")
            };
            q.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = src });
            g.Children.Add(o);
            g.Children.Add(q);
            return g;
        }

        // ---- Window ----
        static double HeightOf(string v)
        {
            return v == "mini" ? MiniH : BigH;
        }
        static void Pin()
        {
            Store.Update(q => q.Topmost = !q.Topmost);
        }
        public IntPtr Handle { get { return new WindowInteropHelper(this).EnsureHandle(); } }
        void Placed()
        {
            var h = new WindowInteropHelper(this).Handle;
            int corner = 2, none = -2, dark = 1;
            N.DwmSetWindowAttribute(h, 33, ref corner, 4);
            N.DwmSetWindowAttribute(h, 34, ref none, 4);
            N.DwmSetWindowAttribute(h, 20, ref dark, 4);
            var s = Store.Current;
            MonitorItem m = null, main = null;
            foreach (var i in MonitorItem.All())
            {
                if (i.Primary) main = i;
                if (s.X != int.MinValue && s.X + 60 > i.Bounds.L && s.X + 60 < i.Bounds.R && s.Y + 20 > i.Bounds.T && s.Y + 20 < i.Bounds.B) m = i;
            }
            bool known = m != null;
            if (m == null) m = main;
            if (m == null) return;
            int w = (int)Math.Round(W * m.Scale), q = (int)Math.Round(HeightOf(view) * m.Scale), x = known ? s.X : m.Work.R - w - (int)(24 * m.Scale),
                y = known ? s.Y : m.Work.B - q - (int)(24 * m.Scale);
            N.SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x15);
            N.SetWindowPos(h, IntPtr.Zero, x, y, w, q, 0x14);
        }
        // When the size changes, the edge nearest the screen border stays put and the window never leaves the screen.
        void Resize(string v)
        {
            view = v;
            RECT r;
            var h = Handle;
            if (!N.GetWindowRect(h, out r)) return;
            int cx = (r.L + r.R) / 2, cy = (r.T + r.B) / 2;
            MonitorItem m = null;
            foreach (var i in MonitorItem.All())
                if (m == null || i.Primary && !In(m, cx, cy) || In(i, cx, cy)) m = i;
            if (m == null) return;
            int w = (int)Math.Round(W * m.Scale), q = (int)Math.Round(HeightOf(v) * m.Scale);
            if (q == r.H && w == r.W) return;
            int y = cy > (m.Work.T + m.Work.B) / 2 ? r.B - q : r.T;
            y = Math.Max(m.Work.T, Math.Min(Math.Max(m.Work.T, m.Work.B - q), y));
            N.SetWindowPos(h, IntPtr.Zero, r.L, y, w, q, 0x14);
        }
        static bool In(MonitorItem m, int x, int y)
        {
            return x >= m.Bounds.L && x < m.Bounds.R && y >= m.Bounds.T && y < m.Bounds.B;
        }
        void Remember()
        {
            if (WindowState != WindowState.Normal || !IsLoaded) return;
            if (idle == null)
            {
                idle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                idle.Tick += (o, e) =>
                {
                    idle.Stop();
                    RECT r;
                    if (WindowState == WindowState.Normal && N.GetWindowRect(Handle, out r) && r.L > -30000)
                        Store.Update(
                            s =>
                            {
                                s.X = r.L;
                                s.Y = r.T;
                            },
                            false);
                };
            }
            idle.Stop();
            idle.Start();
        }

        void Input()
        {
            Point? from = null;
            root.Background = Brushes.Transparent;
            MouseLeftButtonDown += (o, e) =>
            { from = e.GetPosition(this); };
            MouseLeftButtonUp += (o, e) => from = null;
            MouseMove += (o, e) =>
            {
                if (from == null || e.LeftButton != MouseButtonState.Pressed)
                {
                    from = null;
                    return;
                }
                var d = e.GetPosition(this) - from.Value;
                if (Math.Abs(d.X) + Math.Abs(d.Y) < 5) return;
                from = null;
                try
                {
                    DragMove();
                }
                catch (InvalidOperationException) { }
            };
            MouseRightButtonUp += (o, e) =>
            {
                POINT p;
                N.GetCursorPos(out p);
                Program.ShowMenu(p);
                e.Handled = true;
            };
            MouseEnter += (o, e) => Hover(true);
            MouseLeave += (o, e) => Hover(false);
            KeyDown += (o, e) =>
            {
                if (Keyboard.FocusedElement is Button && e.Key == Key.Space) return;
                var m = Program.Media;
                var c = m.Current;
                switch (e.Key)
                {
                case Key.Space:
                    m.Toggle();
                    break;
                case Key.L:
                    Store.Update(s => s.ShowLyrics = !s.ShowLyrics);
                    break;
                case Key.M:
                    Store.Update(s => s.View = s.View == "mini" ? s.Big : "mini");
                    break;
                case Key.Right:
                    if (c == null || Keyboard.FocusedElement is Scrub) return;
                    m.Seek(Math.Min(c.Dur, c.Now + 5));
                    break;
                case Key.Left:
                    if (c == null || Keyboard.FocusedElement is Scrub) return;
                    m.Seek(Math.Max(0, c.Now - 5));
                    break;
                case Key.MediaNextTrack:
                case Key.N:
                    m.Next();
                    break;
                case Key.P:
                    m.Prev();
                    break;
                default:
                    return;
                }
                e.Handled = true;
            };
            GotKeyboardFocus += (o, e) =>
            {
                if (InputManager.Current.MostRecentInputDevice is KeyboardDevice) Hover(true);
            };
        }
        static void FadeTo(UIElement u, double v, int ms)
        {
            u.IsHitTestVisible = v > 0;
            u.BeginAnimation(OpacityProperty, new DoubleAnimation(v, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? ms : 0)));
        }
        void Hover(bool on)
        {
            if (hover == on) return;
            hover = on;
            Controls();
            if (on) ReadVolume();
        }

        // In the lyrics view the controls appear with the mouse, and the lyrics make room for them.
        void Controls()
        {
            bool lyrics = Store.Current.ShowLyrics && now != null, showBottom = now != null && (!lyrics || hover);
            FadeTo(winButtons, hover && (!compact || now == null) ? 1 : 0, 160);
            FadeTo(bottom, showBottom ? 1 : 0, 200);
            if (hover)
                lyr.Fade(lyrics ? 158 : 0);
            else
            {
                var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
                later.Tick += (o, e) =>
                {
                    later.Stop();
                    if (!hover) lyr.Fade(0);
                };
                later.Start();
            }
        }

        void Arrange()
        {
            double w = ActualWidth > 0 ? ActualWidth : Width, h = ActualHeight > 0 ? ActualHeight : Height;
            compact = view == "mini";
            bool lyrics = Store.Current.ShowLyrics && now != null, has = now != null;
            art.Height = Math.Max(0, h - ControlsH + 18);
            art.Visibility = has && !lyrics && !compact ? Visibility.Visible : Visibility.Collapsed;
            header.Visibility = lyr.Visibility = lyrics ? Visibility.Visible : Visibility.Collapsed;
            names.Visibility = lyrics ? Visibility.Collapsed : Visibility.Visible;
            full.Visibility = has && !compact ? Visibility.Visible : Visibility.Collapsed;
            mini.Visibility = has && compact ? Visibility.Visible : Visibility.Collapsed;
            empty.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            emptyBox.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            emptyText.FontSize = compact ? 14 : 17;
            emptyText.TextAlignment = compact ? TextAlignment.Left : TextAlignment.Center;
            emptyBox.Margin = compact ? new Thickness(18, 0, 80, 0) : new Thickness(26, 0, 26, 0);
            emptyOpen.Margin = new Thickness(0, compact ? 8 : 14, 0, 0);
            emptyOpen.HorizontalAlignment = emptyBox.HorizontalAlignment;
            winButtons.Background = has && !lyrics ? new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)) : null;
            double side = Math.Ceiling(Math.Sqrt(w * w + h * h)) + 4;
            bool turn = lyrics && !compact;
            foreach (var i in bk)
            {
                i.Width = turn ? side : w;
                i.Height = turn ? side : h;
            }
            back.Margin = turn ? new Thickness(-(side - w) / 2 - 2, -(side - h) / 2 - 2, -(side - w) / 2 - 2, -(side - h) / 2 - 2) : new Thickness(0);
            Controls();
            Remember();
            Spin();
        }

        void Spin()
        {
            bool on = !compact && now != null && now.Playing && Store.Current.ShowLyrics && Store.Current.Motion && IsVisible &&
                      WindowState != WindowState.Minimized && SystemParameters.PowerLineStatus != PowerLineStatus.Offline &&
                      SystemParameters.ClientAreaAnimation;
            if (!Store.Current.ShowLyrics || compact)
            {
                spin.BeginAnimation(RotateTransform.AngleProperty, null);
                spin.Angle = 0;
                spinning = false;
                return;
            }
            if (on == spinning) return;
            spinning = on;
            double a = spin.Angle % 360;
            if (!on)
            {
                spin.BeginAnimation(RotateTransform.AngleProperty, null);
                spin.Angle = a;
                return;
            }
            var d = new DoubleAnimation(a, a + 360, TimeSpan.FromSeconds(95)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(d, 20);
            spin.BeginAnimation(RotateTransform.AngleProperty, d);
        }

        // ---- Data ----
        bool pending;
        void OnMedia()
        {
            if (pending) return;
            pending = true;
            Dispatcher.BeginInvoke((Action)(() =>
            {
                pending = false;
                Refresh();
            }));
        }
        void OnStore()
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                Topmost = Store.Current.Topmost;
                if (view != Store.Current.View) Resize(Store.Current.View);
                lyr.Show(doc, Store.Current.LyricSize, now != null && now.CanSeek);
                Refresh();
                Arrange();
            }));
        }

        void Refresh()
        {
            var t = Program.Media.Current;
            bool had = now != null;
            now = t;
            var s = Store.Current;
            pin.Tag = mPin.Tag = s.Topmost ? "on" : null;
            lyricBtn.Tag = s.ShowLyrics ? "on" : null;
            if (t == null)
            {
                string key = Program.PreferredApp(), nm = key == "" ? "" : Apps.NameOf(key);
                emptyText.Text =
                    s.App == "" || s.App == "*" ? L.T("Şu an bir şey çalmıyor", "Nothing is playing") : nm + L.T(" şu an çalmıyor", " isn't playing");
                emptyOpen.Visibility = key == "" ? Visibility.Collapsed : Visibility.Visible;
                emptyOpen.Content = L.Tr ? nm + " uygulamasını aç" : "Open " + nm;
                AutomationProperties.SetName(emptyOpen, (string)emptyOpen.Content);
                if (artKey != "")
                {
                    artKey = "";
                    Cover(null);
                }
                Title = "Rima";
                lyricKey = "";
                doc = null;
                if (had) Arrange();
                Wake();
                return;
            }
            title.Text = hTitle.Text = mTitle.Text = t.Title;
            artist.Text = hArtist.Text = mArtist.Text = t.Artist;
            title.ToolTip = t.Title;
            artist.ToolTip = t.Artist + (t.Album == "" ? "" : "\n" + t.Album);
            artist.Visibility = hArtist.Visibility = t.Artist == "" ? Visibility.Collapsed : Visibility.Visible;
            Title = t.Artist == "" ? t.Title : t.Title + " · " + t.Artist;
            string ak = t.ArtId + "|" + (t.Art == null ? "-" : "+");
            if (ak != artKey)
            {
                artKey = ak;
                Cover(Ui.Decode(t.Art));
            }
            if (playIcon == t.Playing)
            {
                playIcon = !t.Playing;
                play.Content = Icon2(t.Playing, 25);
                mPlay.Content = Icon2(t.Playing, 18);
            }
            string pn = t.Playing ? L.T("Duraklat", "Pause") : L.T("Çal", "Play");
            AutomationProperties.SetName(play, pn);
            AutomationProperties.SetName(mPlay, pn);
            play.IsEnabled = mPlay.IsEnabled = t.CanPlay;
            prev.IsEnabled = mPrev.IsEnabled = t.CanPrev;
            next.IsEnabled = mNext.IsEnabled = t.CanNext;
            pos.IsEnabled = t.CanSeek && t.Dur > 0;
            shuffle.Visibility = t.CanShuffle ? Visibility.Visible : Visibility.Hidden;
            repeat.Visibility = t.CanRepeat ? Visibility.Visible : Visibility.Hidden;
            shuffle.Tag = t.Shuffle ? "on" : null;
            repeat.Tag = t.Repeat > 0 ? "on" : null;
            ((TextBlock)repeat.Content).Text = t.Repeat == 1 ? "\uE8ED" : "\uE8EE";
            LoadLyrics(t);
            if (!had)
            {
                Arrange();
                ReadVolume();
            }
            else
                Spin();
            Wake();
            Tick();
        }

        void Cover(BitmapSource b)
        {
            noArt.Visibility = b == null ? Visibility.Visible : Visibility.Collapsed;
            Brush br = b == null ? (Brush) new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)) : new ImageBrush(b) { Stretch = Stretch.UniformToFill };
            thumb.Background = br;
            miniArt.Background = br;
            bi = Swap(bk, bi, Ui.Backdrop(b));
            ci = Swap(cv, ci, b);
        }
        // The old picture stays in place while the new one fades in on top.
        static int Swap(Image[] im, int i, BitmapSource b)
        {
            int j = 1 - i;
            var d = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 420 : 0);
            im[j].Source = b;
            Panel.SetZIndex(im[j], 1);
            Panel.SetZIndex(im[i], 0);
            var old = im[i];
            var a = new DoubleAnimation(0, 1, d);
            var now = im[j];
            a.Completed += (o, e) =>
            {
                if (Panel.GetZIndex(now) == 1) old.Source = null;
            };
            now.BeginAnimation(OpacityProperty, a);
            if (b == null) old.BeginAnimation(OpacityProperty, new DoubleAnimation(0, d));
            return j;
        }

        async void LoadLyrics(Track t)
        {
            var s = Store.Current;
            if (!s.ShowLyrics) return;
            string key = t.Key + s.Online;
            if (key == lyricKey) return;
            lyricKey = key;
            int seq = ++loadSeq;
            doc = null;
            lyr.Show(null, s.LyricSize, false);
            if (!s.Online)
            {
                lyr.Message(L.T("Sözler ayarlardan kapatılmış", "Lyrics are turned off in settings"));
                return;
            }
            lyr.Message(L.T("Sözler aranıyor", "Looking for lyrics"));
            await Task.Delay(500);
            if (seq != loadSeq) return; // don't ask for songs that are skipped quickly
            var cur = Program.Media.Current;
            if (cur != null && cur.Key == t.Key) t = cur;
            var d = await Lyrics.Find(t);
            if (seq != loadSeq) return;
            doc = d;
            lyr.Message(d.State == LyricState.Ready          ? ""
                        : d.State == LyricState.Instrumental ? L.T("Bu parça sözsüz", "This track is instrumental")
                        : d.State == LyricState.Error
                            ? L.T("Sözlere ulaşılamadı. İnternet bağlantını kontrol et.", "Could not load lyrics. Check your connection.")
                            : L.T("Bu şarkının sözleri bulunamadı", "No lyrics found for this song"));
            lyr.Show(d, Store.Current.LyricSize, t.CanSeek);
            Wake();
            Tick();
            if (d.State == LyricState.Error)
            {
                await Task.Delay(15000);
                if (seq == loadSeq)
                {
                    lyricKey = "";
                    if (now != null) LoadLyrics(now);
                }
            }
        }

        // ---- Time ----
        void Wake()
        {
            bool on = IsVisible && WindowState != WindowState.Minimized && now != null && now.Playing;
            tick.Interval = TimeSpan.FromMilliseconds(Store.Current.ShowLyrics && doc != null && doc.Synced ? 80 : 250);
            if (on && !tick.IsEnabled)
                tick.Start();
            else if (!on)
                tick.Stop();
            Spin();
        }
        static string Clock(double s)
        {
            if (double.IsNaN(s) || s < 0) s = 0;
            int t = (int)s;
            return t >= 3600 ? string.Format("{0}:{1:00}:{2:00}", t / 3600, t / 60 % 60, t % 60) : string.Format("{0}:{1:00}", t / 60, t % 60);
        }
        void Tick()
        {
            var t = now;
            if (t == null) return;
            double p = t.Now;
            var s = Store.Current;
            if (s.ShowLyrics && doc != null) lyr.Tick(p + s.LyricOffset + .18);
            if ((DateTime.UtcNow - scrubAt).TotalMilliseconds < 200 && t.Playing) return;
            scrubAt = DateTime.UtcNow;
            double f = t.Dur > 0 ? p / t.Dur : 0;
            miniFill.Width = Math.Max(0, f * (W - MiniH));
            if (pos.Dragging) return;
            pos.Set(f);
            tNow.Text = t.Dur > 0 ? Clock(p) : "";
            tLeft.Text = t.Dur > 0 ? "-" + Clock(t.Dur - p) : "";
        }

        // ---- System volume ----
        async void ReadVolume()
        {
            if (!IsVisible || compact || vol.Dragging || volBusy || (DateTime.UtcNow - volAt).TotalSeconds < .6) return;
            float v = await Task.Run(() => SystemVolume.Get());
            volRow.Visibility = v < 0 ? Visibility.Hidden : Visibility.Visible;
            if (v >= 0 && !vol.Dragging && !volBusy) vol.Set(v);
        }
        float volWant = -1;
        async void SetVolume(float v)
        {
            volAt = DateTime.UtcNow;
            volWant = v;
            if (volBusy) return;
            volBusy = true;
            while (volWant >= 0)
            {
                float x = volWant;
                volWant = -1;
                await Task.Run(() => SystemVolume.Set(x));
            }
            volAt = DateTime.UtcNow;
            volBusy = false;
        }
    }
}
