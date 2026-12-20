using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Araton
{
    /// <summary>Turkish and English side by side: {a:T 'Renk', 'Colour'} in XAML, T.S("Renk", "Colour") in code.</summary>
    public sealed class T : MarkupExtension
    {
        public static bool Turkish = true;
        readonly string text;
        public T(string tr, string en) { text = S(tr, en); }
        public override object ProvideValue(IServiceProvider p) => text;
        public static string S(string tr, string en) => Turkish ? tr : en;
    }

    static class Paint
    {
        public static Color Of(Rgb c) => Color.FromRgb(c.R, c.G, c.B);
        public static SolidColorBrush Brush(Rgb c) { SolidColorBrush b = new SolidColorBrush(Of(c)); b.Freeze(); return b; }
        public static Brush Res(string key) => (Brush)Application.Current.FindResource(key);
    }

    /// <summary>The keyboard as light: dark caps on a glowing deck, so the colour shows in the gaps and in the letters.</summary>
    public sealed class KeyboardView : FrameworkElement
    {
        const double U = 40, Gap = 5, KeyWidth = 18.5 * U, KeyHeight = 6 * U - 8, Pad = 12, Halo = 34;
        const double FullWidth = KeyWidth + 2 * (Pad + Halo), FullHeight = KeyHeight + 2 * (Pad + Halo);

        static readonly string[] Rows = {  // label*width; "_" leaves a space; keys are 1 wide unless told otherwise
            "Esc F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 Prt Del _*.5 Home End PgUp",
            "\" 1 2 3 4 5 6 7 8 9 0 * - ⌫*2 _*.5 Num / *",
            "Tab*1.5 Q W E R T Y U I O P Ğ Ü ,*1.5 _*.5 7 8 9",
            "Caps*1.75 A S D F G H J K L Ş İ Enter*2.25 _*.5 4 5 6",
            "Shift*1.25 < Z X C V B N M Ö Ç . Shift*1.75 ▲ _*.5 1 2 3",
            "Ctrl*1.25 Fn ⊞ Alt ~*5.75 AltGr Ctrl ◀ ▼ ▶ _*.5 0*2 ,",
        };
        static readonly Geometry Caps, Legends;

        static KeyboardView()
        {
            GeometryGroup caps = new GeometryGroup { FillRule = FillRule.Nonzero }, text = new GeometryGroup { FillRule = FillRule.Nonzero };
            Typeface face = new Typeface("Bahnschrift, Segoe UI Symbol, Segoe UI");
            for (int r = 0; r < Rows.Length; r++)
            {
                double x = 0, y = r == 0 ? 0 : r * U - 8, h = r == 0 ? U - 8 : U;  // the top row is lower, as on the real one
                foreach (string key in Rows[r].Split(' '))
                {
                    int star = key.IndexOf('*', 1);
                    string label = star > 0 ? key.Substring(0, star) : key;
                    double w = star > 0 ? double.Parse(key.Substring(star + 1), CultureInfo.InvariantCulture) : 1;
                    if (label != "_")
                    {
                        Rect cap = new Rect(x * U + Gap / 2, y + Gap / 2, w * U - Gap, h - Gap);
                        caps.Children.Add(new RectangleGeometry(cap, 4, 4));
                        if (label != "~")
                        {
                            FormattedText f = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, label.Length > 1 ? 9.5 : 14, Brushes.White, 1);
                            text.Children.Add(f.BuildGeometry(new Point(cap.X + (cap.Width - f.Width) / 2, cap.Y + (cap.Height - f.Height) / 2)));
                        }
                    }
                    else caps.Children.Add(new RectangleGeometry(new Rect(x * U + Gap / 2, y - 1, w * U - Gap, h + 2)));  // the bar before the number pad
                    x += w;
                }
            }
            caps.Freeze();
            text.Freeze();
            Caps = caps; Legends = text;
        }

        static readonly Brush Cap = Paint.Brush(new Rgb(0x1D, 0x1E, 0x20)), Deck = Paint.Brush(new Rgb(0x13, 0x14, 0x15));
        Rgb[] zones = new Rgb[3];
        int selected = -1;

        public KeyboardView()
        {
            AutomationProperties.SetName(this, T.S("Klavyenin şu anki ışığı", "The keyboard's light right now"));
        }
        /// <summary>Screen colours, left to right.</summary>
        public void Set(Rgb[] next, int select)
        {
            if (zones.SequenceEqual(next) && select == selected) return;
            zones = next; selected = select;
            InvalidateVisual();
        }
        protected override Size MeasureOverride(Size room)
        {
            double w = double.IsInfinity(room.Width) ? FullWidth : room.Width;
            double h = Math.Min(310, w * FullHeight / FullWidth);
            return new Size(w, double.IsInfinity(room.Height) ? h : Math.Min(h, room.Height));
        }
        Brush Across(byte alpha, Func<Rgb, Rgb> change)
        {
            Color C(int i) { Rgb c = change(zones[i]); return Color.FromArgb(alpha, c.R, c.G, c.B); }
            Brush b;
            if (zones[0].Equals(zones[1]) && zones[1].Equals(zones[2])) b = new SolidColorBrush(C(1));
            else
            {
                GradientStopCollection s = new GradientStopCollection();
                foreach ((double at, int z) in new[] { (0, 0), (0.27, 0), (0.37, 1), (0.6, 1), (0.7, 2), (1, 2) }) s.Add(new GradientStop(C(z), at));
                b = new LinearGradientBrush(s, 0) { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(KeyWidth, 0) };
            }
            b.Freeze();
            return b;
        }
        /// <summary>Letters stay readable when the light is off, without tinting the colour when it is on.</summary>
        static Rgb Legend(Rgb c)
        {
            double dark = 1 - Math.Max(c.R, Math.Max(c.G, c.B)) / 255.0;
            byte Lift(byte v) => Rgb.Byte(v + 112 * dark + (255 - v) * 0.22 * (1 - dark));  // deep blue letters need the lift
            return new Rgb(Lift(c.R), Lift(c.G), Lift(c.B));
        }
        protected override void OnRender(DrawingContext g)
        {
            double k = Math.Min(ActualWidth / FullWidth, ActualHeight / FullHeight);
            g.PushTransform(new MatrixTransform(k, 0, 0, k, (ActualWidth - KeyWidth * k) / 2, (Pad + Halo) * k));
            Rect deck = new Rect(-Pad, -Pad, KeyWidth + 2 * Pad, KeyHeight + 2 * Pad);
            Brush halo = Across(9, c => c);
            for (int i = 11; i > 0; i--)
            {
                Rect r = Rect.Inflate(deck, i * 3, i * 3);
                g.DrawRoundedRectangle(halo, null, r, 14 + i * 3, 14 + i * 3);
            }
            g.DrawRoundedRectangle(Deck, null, deck, 14, 14);
            g.DrawRoundedRectangle(Across(225, c => c), null, new Rect(0, 0, KeyWidth, KeyHeight), 6, 6);
            g.DrawGeometry(Cap, null, Caps);
            g.DrawGeometry(Across(255, Legend), null, Legends);
            if (selected >= 0)
                g.DrawRoundedRectangle(Paint.Res("Ink"), null, new Rect(selected * KeyWidth / 3 + 6, KeyHeight + Pad + 6, KeyWidth / 3 - 12, 3), 1.5, 1.5);
            g.Pop();
        }
    }

    /// <summary>What the light will do over the next seconds, left to right. One row per zone.</summary>
    public sealed class EffectStrip : FrameworkElement
    {
        const int Columns = 150;
        const double Seconds = 12;
        WriteableBitmap image;

        public void Draw(Effect e, Settings s)
        {
            int rows = s.Zones == 3 ? 3 : 1;
            Tone tone = s.Tone();
            EffectOptions o = s.For(e);
            Light[] colors = o.Colors.Select(c => tone.ToLight(Rgb.Parse(c))).ToArray();
            int[] px = new int[Columns * rows];
            double touch = 0;
            for (int x = 0; x < Columns; x++)
            {
                double t = x * Seconds / Columns;
                Inputs sample = Effects.Sample(t);
                touch = sample.Touch = Math.Max(sample.Touch, touch * 0.8);
                for (int z = 0; z < rows; z++)
                {
                    Rgb c = tone.ToScreen(e.At(t * o.Speed, rows == 3 ? z / 2.0 : 0.5, colors, sample));
                    px[z * Columns + x] = c.R << 16 | c.G << 8 | c.B;
                }
            }
            image = new WriteableBitmap(Columns, rows, 96, 96, PixelFormats.Bgr32, null);
            image.WritePixels(new Int32Rect(0, 0, Columns, rows), px, Columns * 4, 0);
            image.Freeze();
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext g)
        {
            if (image == null) return;
            RenderOptions.SetBitmapScalingMode(this, image.PixelHeight == 1 ? BitmapScalingMode.Linear : BitmapScalingMode.NearestNeighbor);
            Rect r = new Rect(0, 0, ActualWidth, ActualHeight);
            g.PushClip(new RectangleGeometry(r, 4, 4));
            g.DrawImage(image, r);
            g.Pop();
        }
    }

    /// <summary>Every hue from left to right, every tint from vivid to white from top to bottom, with nothing skipped.</summary>
    public sealed class ColorField : FrameworkElement
    {
        static readonly BitmapSource Picture = Make();
        double hue, tint = 1;
        public event Action<Rgb> Picked;

        public ColorField()
        {
            Focusable = true;
            Cursor = Cursors.Cross;
            FocusVisualStyle = (Style)Application.Current.FindResource("Focus");
            AutomationProperties.SetName(this, T.S("Renk alanı. Ok tuşlarıyla gez.", "Colour field. Move with the arrow keys."));
        }
        static BitmapSource Make()
        {
            const int w = 360, h = 101;
            int[] px = new int[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Rgb c = Rgb.FromHsv(x / (double)(w - 1) * 0.99999, 1 - y / (double)(h - 1), 1);
                    px[y * w + x] = c.R << 16 | c.G << 8 | c.B;
                }
            BitmapSource b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
            b.Freeze();
            return b;
        }
        public void Set(Rgb c)
        {
            c.ToHsv(out double h, out double s, out _);
            if (s > 0.001) hue = h;  // white has no hue: stay where the hand was
            tint = s;
            InvalidateVisual();
        }
        void Pick(double h, double s)
        {
            hue = Effects.Clamp(h); tint = Effects.Clamp(s);
            InvalidateVisual();
            Picked?.Invoke(Rgb.FromHsv(Math.Min(hue, 0.99999), tint, 1));
        }
        void Pick(Point p) => Pick(p.X / Math.Max(1, ActualWidth), 1 - p.Y / Math.Max(1, ActualHeight));
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { CaptureMouse(); Focus(); Pick(e.GetPosition(this)); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Pick(e.GetPosition(this)); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
        protected override void OnKeyDown(KeyEventArgs e)
        {
            double n = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 0.05 : 0.005;
            if (e.Key == Key.Left) Pick(hue - n, tint);
            else if (e.Key == Key.Right) Pick(hue + n, tint);
            else if (e.Key == Key.Up) Pick(hue, tint + n * 2);
            else if (e.Key == Key.Down) Pick(hue, tint - n * 2);
            else return;
            e.Handled = true;
        }
        protected override void OnRender(DrawingContext g)
        {
            Rect r = new Rect(0, 0, ActualWidth, ActualHeight);
            g.PushClip(new RectangleGeometry(r, 8, 8));
            g.DrawImage(Picture, r);
            g.Pop();
            Point p = new Point(hue * ActualWidth, (1 - tint) * ActualHeight);
            g.DrawEllipse(Paint.Brush(Rgb.FromHsv(Math.Min(hue, 0.99999), tint, 1)), new Pen(Brushes.Black, 5), p, 10, 10);
            g.DrawEllipse(null, new Pen(Brushes.White, 2.5), p, 10, 10);
        }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
        sealed class Peer : FrameworkElementAutomationPeer, IValueProvider
        {
            readonly ColorField f;
            public Peer(ColorField f) : base(f) { this.f = f; }
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
            protected override string GetClassNameCore() => nameof(ColorField);
            public override object GetPattern(PatternInterface p) => p == PatternInterface.Value ? this : base.GetPattern(p);
            public bool IsReadOnly => false;
            public string Value => Rgb.FromHsv(Math.Min(f.hue, 0.99999), f.tint, 1).ToString();
            public void SetValue(string v) { if (Rgb.TryParse(v, out Rgb c)) { f.Set(c); f.Picked?.Invoke(c); } }
        }
    }

    /// <summary>The field, the code and the three channels of one colour.</summary>
    public sealed class ColorEditor : Grid
    {
        readonly ColorField field = new ColorField { Height = 170 };
        readonly TextBox code = new TextBox { Width = 110, MaxLength = 7, FontFamily = (FontFamily)Application.Current.FindResource("Caps"), FontSize = 16 };
        readonly Border sample = new Border { Width = 58, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 10, 0) };
        readonly Slider[] channels = new Slider[3];
        readonly TextBlock[] numbers = new TextBlock[3];
        Rgb color;
        bool setting;
        public event Action<Rgb> Picked;
        public Rgb Color => color;

        public ColorEditor() : this(false) { }
        public ColorEditor(bool stacked)
        {
            StackPanel side = new StackPanel();
            StackPanel top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            top.Children.Add(sample);
            top.Children.Add(code);
            side.Children.Add(top);
            AutomationProperties.SetName(code, T.S("Renk kodu", "Colour code"));
            string[] names = { T.S("Kırmızı", "Red"), T.S("Yeşil", "Green"), T.S("Mavi", "Blue") };
            for (int i = 0; i < 3; i++)
            {
                DockPanel row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                TextBlock name = new TextBlock { Text = names[i], Width = 58, VerticalAlignment = VerticalAlignment.Center };
                numbers[i] = new TextBlock { Width = 36, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                channels[i] = new Slider { Maximum = 255, SmallChange = 1, LargeChange = 10 };
                AutomationProperties.SetName(channels[i], names[i]);
                channels[i].ValueChanged += (s, e) => { if (!setting) Choose(new Rgb(Rgb.Byte(channels[0].Value), Rgb.Byte(channels[1].Value), Rgb.Byte(channels[2].Value)), true); };
                DockPanel.SetDock(name, Dock.Left); DockPanel.SetDock(numbers[i], Dock.Right);
                row.Children.Add(name); row.Children.Add(numbers[i]); row.Children.Add(channels[i]);
                side.Children.Add(row);
            }
            if (stacked)
            {
                RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                SetRow(side, 1); side.Margin = new Thickness(0, 14, 0, 0);
            }
            else
            {
                ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(310) });
                SetColumn(side, 1); side.Margin = new Thickness(28, 0, 10, 0);
            }
            Children.Add(field);
            Children.Add(side);
            field.Picked += c => Choose(c, false);
            code.KeyDown += (s, e) => { if (e.Key == Key.Enter) { Typed(); e.Handled = true; } };
            code.LostKeyboardFocus += (s, e) => Typed();
        }
        void Typed()
        {
            if (Rgb.TryParse(code.Text, out Rgb c) && !c.Equals(color)) Choose(c, true); else code.Text = color.ToString();
        }
        void Choose(Rgb c, bool moveField)
        {
            Show(c, moveField);
            Picked?.Invoke(c);
        }
        public void Set(Rgb c) => Show(c, true);
        void Show(Rgb c, bool moveField)
        {
            color = c;
            setting = true;
            if (moveField) field.Set(c);
            sample.Background = Paint.Brush(c);
            code.Text = c.ToString();
            byte[] v = { c.R, c.G, c.B };
            for (int i = 0; i < 3; i++)
            {
                channels[i].Value = v[i];
                numbers[i].Text = v[i].ToString();
                Rgb With(byte n) => new Rgb(i == 0 ? n : c.R, i == 1 ? n : c.G, i == 2 ? n : c.B);
                channels[i].Background = new LinearGradientBrush(Paint.Of(With(0)), Paint.Of(With(255)), 0);
            }
            setting = false;
        }
    }

    /// <summary>A round colour button; right-click or Delete removes it where that is allowed.</summary>
    public sealed class Swatch : Button
    {
        public Swatch(string content, Brush fill, string name, string tip)
        {
            Margin = new Thickness(0, 0, 8, 8);
            Foreground = Paint.Res("Ink");
            Cursor = Cursors.Hand;
            FocusVisualStyle = (Style)Application.Current.FindResource("Focus");
            ToolTip = tip;
            ToolTipService.SetShowOnDisabled(this, true);
            IsEnabledChanged += (s, e) => Opacity = IsEnabled ? 1 : 0.45;
            AutomationProperties.SetName(this, name);
            AutomationProperties.SetHelpText(this, tip);
            FrameworkElementFactory box = new FrameworkElementFactory(typeof(Border));
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            box.SetValue(WidthProperty, 40.0); box.SetValue(HeightProperty, 40.0);
            box.SetValue(Border.BackgroundProperty, fill ?? Brushes.Transparent);
            box.SetValue(Border.BorderThicknessProperty, new Thickness(fill == null ? 1 : 0));
            box.SetValue(Border.BorderBrushProperty, Paint.Res("Edge"));
            FrameworkElementFactory text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetValue(TextBlock.TextProperty, content); text.SetValue(TextBlock.FontSizeProperty, 20.0);
            text.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center); text.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            box.AppendChild(text);
            Template = new ControlTemplate(typeof(Button)) { VisualTree = box };
        }
        public void OnRemove(Action remove)
        {
            MenuItem item = new MenuItem { Header = T.S("Bu rengi sil", "Remove this colour"), InputGestureText = "Delete" };
            item.Click += (s, e) => remove();
            ContextMenu = new ContextMenu { Items = { item } };
            KeyDown += (s, e) => { if (e.Key == Key.Delete) { e.Handled = true; remove(); } };
        }
    }
}
