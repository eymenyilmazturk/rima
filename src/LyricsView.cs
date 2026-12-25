using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Rima
{
    // Scrolling lyrics: the active line is bright, distant ones are dimmer and slightly blurred. Clicking a line seeks to it.
    sealed class LyricsView : Grid
    {
        sealed class Row
        {
            public LyricLine L;
            public FrameworkElement El;
            public TranslateTransform Tr;
            public double Y, H;
            public BlurEffect Fx;
            public Ellipse[] Dots;
            public double Op = -1, Rad = -1;
        }
        readonly List<Row> rows = new List<Row>();
        readonly Canvas canvas = new Canvas();
        readonly TranslateTransform scroll = new TranslateTransform();
        readonly TextBlock note;
        LyricDoc doc;
        int active = -2;
        double manual;
        DateTime manualUntil;
        double size = 24, total;
        bool canSeek;
        public event Action<double> Seek;
        const double TopPad = 14, BottomPad = 30;

        public LyricsView()
        {
            ClipToBounds = true;
            Background = Brushes.Transparent;
            canvas.RenderTransform = scroll;
            Children.Add(canvas);
            note = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Opacity = .7, TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(30), FontFamily = (FontFamily)Application.Current.FindResource("Display") };
            Children.Add(note);
            SizeChanged += (o, e) =>
            {
                if (e.WidthChanged) Measure();
                Go(false);
                Fade(gone);
            };
            MouseWheel += (o, e) =>
            {
                if (doc == null || rows.Count == 0) return;
                if (DateTime.UtcNow > manualUntil) manual = -scroll.Y;
                manual = Math.Max(-TopPad, Math.Min(Math.Max(-TopPad, total - ActualHeight * .6), manual - e.Delta * .6));
                manualUntil = DateTime.UtcNow.AddSeconds(doc.Synced ? 3.5 : 1e6);
                Go(true);
                e.Handled = true;
            };
        }

        // Lyrics fade out softly at the top and bottom edges.
        double gone; // height taken up by the controls below
        public void Fade(double covered)
        {
            gone = covered;
            double h = ActualHeight;
            if (h < 10) return;
            var g = new GradientStopCollection { new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Black, Math.Min(.4, 46 / h)),
                new GradientStop(Colors.Black, Math.Max(.45, 1 - (gone + 70) / h)), new GradientStop(Colors.Transparent, Math.Max(.46, 1 - gone / h)) };
            var b = new LinearGradientBrush(g, new Point(0, 0), new Point(0, h)) { MappingMode = BrushMappingMode.Absolute };
            b.Freeze();
            OpacityMask = b;
        }

        public void Message(string text)
        {
            note.Text = text;
            note.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        public void Show(LyricDoc d, double fontSize, bool seekable)
        {
            bool same = d == doc && fontSize == size;
            canSeek = seekable;
            foreach (var r in rows) r.El.Cursor = canSeek && doc != null && doc.Synced ? Cursors.Hand : null;
            if (same) return;
            if (d != doc)
            {
                manualUntil = DateTime.MinValue;
                manual = -TopPad;
            }
            doc = d;
            size = fontSize;
            rows.Clear();
            canvas.Children.Clear();
            active = -2;
            if (d == null || d.State != LyricState.Ready) return;
            var face = (FontFamily)Application.Current.FindResource("Display");
            double fs = d.Synced ? size : size * .72;
            foreach (var l in d.Lines)
            {
                var r = new Row { L = l, Tr = new TranslateTransform() };
                if (l.Gap && d.Synced)
                {
                    var p = new StackPanel { Orientation = Orientation.Horizontal, Height = size * 1.3 };
                    r.Dots = new Ellipse[3];
                    for (int i = 0; i < 3; i++)
                    {
                        r.Dots[i] = new Ellipse { Width = size * .42, Height = size * .42, Fill = Brushes.White, Opacity = .3,
                            Margin = new Thickness(0, 0, size * .3, 0) };
                        p.Children.Add(r.Dots[i]);
                    }
                    r.El = p;
                }
                else
                {
                    var t = new TextBlock { Text = l.Gap ? " " : l.Text, TextWrapping = TextWrapping.Wrap, FontFamily = face, FontSize = fs,
                        FontWeight = d.Synced ? FontWeights.Bold : FontWeights.SemiBold, Foreground = Brushes.White, LineHeight = fs * (d.Synced ? 1.22 : 1.45),
                        LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
                    r.El = t;
                    if (d.Synced)
                    {
                        var hit = l;
                        t.Background = Brushes.Transparent;
                        t.MouseLeftButtonUp += (o, e) =>
                        {
                            if (!canSeek) return;
                            manualUntil = DateTime.MinValue;
                            var s = Seek;
                            if (s != null) s(hit.T);
                            e.Handled = true;
                        };
                        if (canSeek) t.Cursor = Cursors.Hand;
                    }
                }
                r.El.RenderTransform = r.Tr;
                r.El.Opacity = d.Synced ? 0 : .92;
                canvas.Children.Add(r.El);
                rows.Add(r);
            }
            Measure();
            Go(false);
        }

        void Measure()
        {
            double w = Math.Max(50, ActualWidth - 44), y = 0, gap = doc != null && doc.Synced ? size * .72 : 0;
            foreach (var r in rows)
            {
                r.El.Width = w;
                r.El.Measure(new Size(w, double.PositiveInfinity));
                r.H = r.El.DesiredSize.Height;
                r.Y = y;
                Canvas.SetLeft(r.El, 22);
                Canvas.SetTop(r.El, y);
                y += r.H + gap;
            }
            total = y;
        }

        public void Tick(double pos)
        {
            if (doc == null || !doc.Synced || rows.Count == 0) return;
            int i = -1;
            for (int k = 0; k < rows.Count && rows[k].L.T <= pos; k++) i = k;
            if (i >= 0 && rows[i].Dots != null)
            {
                var r = rows[i];
                double f = Math.Max(0, Math.Min(1, (pos - r.L.T) / Math.Max(.5, r.L.End - r.L.T)));
                for (int k = 0; k < 3; k++) r.Dots[k].Opacity = .28 + .72 * Math.Max(0, Math.Min(1, f * 3 - k));
            }
            if (i != active)
            {
                active = i;
                Go(true);
            }
            else if (manualUntil != DateTime.MinValue && DateTime.UtcNow > manualUntil)
            {
                manualUntil = DateTime.MinValue;
                Go(true);
            }
        }

        public string ActiveText { get { return active >= 0 && active < rows.Count ? rows[active].L.Text : ""; } }

        void Go(bool animate)
        {
            if (doc == null || rows.Count == 0 || ActualHeight < 10) return;
            bool free = DateTime.UtcNow < manualUntil;
            animate &= IsVisible && SystemParameters.ClientAreaAnimation;
            int a = Math.Max(0, Math.Min(rows.Count - 1, active));
            double target = free || !doc.Synced ? manual : rows[a].Y - Math.Max(TopPad, (ActualHeight - BottomPad) * .24), delta = -target - scroll.Y;
            scroll.Y = -target;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                double top = r.Y - target, from = r.Tr.Y - delta;
                bool near = top < ActualHeight + 60 && top + r.H > -60 || top + from < ActualHeight + 60 && top + from + r.H > -60;
                if (animate && near && Math.Abs(from) > .5 && Math.Abs(from) < ActualHeight * 1.5)
                {
                    // Lines slide in from top to bottom with small delays.
                    double wait = free ? 0 : Math.Max(0, Math.Min(8, i - a + 1)) * 34, dur = free ? 160 : 620;
                    var k = new DoubleAnimationUsingKeyFrames();
                    k.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    if (wait > 0) k.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(wait))));
                    k.KeyFrames.Add(new SplineDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(wait + dur)), new KeySpline(.22, .9, .24, 1)));
                    r.Tr.BeginAnimation(TranslateTransform.YProperty, k);
                }
                else
                {
                    r.Tr.BeginAnimation(TranslateTransform.YProperty, null);
                    r.Tr.Y = 0;
                }
                if (!doc.Synced) continue;
                int d = Math.Abs(i - active);
                double op = i == active      ? 1
                            : r.Dots != null ? 0
                            : free           ? .6
                            : active < 0     ? .5
                                             : Math.Max(.2, .5 - .05 * (d - 1)),
                       rad = !Store.Current.Blur || free || d == 0 || active < 0 || r.Dots != null || !near ? 0 : Math.Min(4.5, .7 + d * .75);
                if (op != r.Op)
                {
                    r.Op = op;
                    if (animate && near)
                        r.El.BeginAnimation(OpacityProperty, new DoubleAnimation(op, TimeSpan.FromMilliseconds(i == active ? 260 : 420)));
                    else
                    {
                        r.El.BeginAnimation(OpacityProperty, null);
                        r.El.Opacity = op;
                    }
                }
                if (rad == r.Rad) continue;
                r.Rad = rad;
                if (rad == 0)
                {
                    r.El.Effect = null;
                    r.Fx = null;
                }
                else if (r.Fx != null)
                    r.Fx.Radius = rad;
                else
                {
                    r.Fx = new BlurEffect { RenderingBias = RenderingBias.Performance, Radius = rad };
                    r.El.Effect = r.Fx;
                }
            }
        }
    }
}
