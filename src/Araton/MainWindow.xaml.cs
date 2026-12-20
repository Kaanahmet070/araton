using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Araton
{
    public partial class MainWindow : Window
    {
        readonly App app;
        readonly Dictionary<string, (RadioButton Tile, EffectStrip Strip)> tiles = new Dictionary<string, (RadioButton, EffectStrip)>();
        readonly DispatcherTimer screen = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        bool filling = true, testing;
        int zone = -1;
        Status? told;
        DateTime testSent;

        Settings S => app.Settings;
        static string Tr(string tr, string en) => T.S(tr, en);

        public MainWindow(App app)
        {
            this.app = app;
            InitializeComponent();
            Picker.Picked += PickColor;
            BuildIdle();
            BuildEffects();
            Refresh();
            screen.Tick += (s, e) => Tick();
            IsVisibleChanged += (s, e) => { screen.IsEnabled = IsVisible; told = null; if (!IsVisible) { StopTest(); ShowPage(); } };
            SourceInitialized += (s, e) => DarkTitle();
            SizeChanged += (s, e) => Keys.MaxHeight = Math.Max(140, ActualHeight * (ActualHeight < 720 ? 0.25 : 0.38));
            Height = Math.Min(Height, SystemParameters.WorkArea.Height - 16);  // high scaling leaves little room
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.F1) { Open(App.Site); e.Handled = true; }
                if (e.Key == Key.Escape && testing) { StopTest(); ShowPage(); e.Handled = true; }
            };
        }

        [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr w, int what, ref int value, int size);
        void DarkTitle()
        {
            int on = 1, color = 0x2B2826;  // BGR of the Desk colour; Windows 10 ignores it
            IntPtr h = new WindowInteropHelper(this).Handle;
            DwmSetWindowAttribute(h, 20, ref on, 4);
            DwmSetWindowAttribute(h, 35, ref color, 4);
        }
        protected override void OnClosing(CancelEventArgs e)
        {
            if (!app.Leaving) { e.Cancel = true; Hide(); app.TrayHint(); }
            base.OnClosing(e);
        }

        // ---------------------------------------------------------------- live picture and status
        void Tick()
        {
            if (WindowState == WindowState.Minimized) return;
            Tone tone = S.Tone();
            Keys.Set(app.Engine.Shown.Select(tone.ToScreen).ToArray(), S.Zones == 3 && !S.EffectMode && ColorPage.IsVisible ? zone : -1);
            if (testing && (DateTime.UtcNow - testSent).TotalSeconds > 1) { testSent = DateTime.UtcNow; app.Engine.Test(2.5); }
            if (told != app.Engine.Status) { told = app.Engine.Status; Tell(); }
        }
        void Say(string head, string text, params (string Text, Action Act)[] buttons)
        {
            BannerHead.Text = head; BannerText.Text = text;
            Banner.Visibility = Visibility.Visible;
            BannerButtons.Children.Clear();
            foreach ((string name, Action act) in buttons)
            {
                Button b = new Button { Content = name, Background = Paint.Res("Hover"), Margin = new Thickness(0, 3, 0, 3) };
                b.Click += (s, e) => act();
                BannerButtons.Children.Add(b);
            }
        }
        bool CanTest => app.Engine.Status == Status.Running || app.Engine.Status == Status.Demo;
        void Tell()
        {
            TestButton.IsEnabled = CanTest;
            TestNote.Visibility = CanTest ? Visibility.Collapsed : Visibility.Visible;
            switch (app.Engine.Status)
            {
                case Status.NoDevice:
                    Say(Tr("Bu bilgisayarın klavyesi desteklenmiyor", "This computer's keyboard is not supported"),
                        Tr("Araton, Clevo tabanlı Monster modellerinde çalışır. Bu bilgisayarda o donanım yok. Renklere ve efektlere burada yine de bakabilirsin.",
                           "Araton works on Monster models built by Clevo. This computer does not have that hardware. You can still look at the colours and effects here."),
                        (Tr("Desteklenen modeller", "Supported models"), () => Open(App.Site + "#modeller")));
                    break;
                case Status.NoControlCenter:
                    Say(Tr("Control Center kurulu değil", "Control Center is not installed"),
                        Tr("Araton klavyeye Control Center'ın sürücüsüyle ulaşır. Monster destek sayfasında modelini bul, Control Center'ı kur. Araton kendiliğinden bağlanır.",
                           "Araton reaches the keyboard through Control Center's driver. Find your model on Monster's support page and install Control Center. Araton then connects by itself."),
                        (Tr("Destek sayfasını aç", "Open support page"), () => Open("https://support.monsternotebook.com/tr/")));
                    break;
                case Status.GlimtBusy:
                    Say(Tr("Klavyeyi şu an başka bir program yönetiyor", "Another program is using the keyboard right now"),
                        Tr("Glimt açıksa laptop klavyesi efektini kapat. Bu bilgisayarın başka bir kullanıcısında Araton açıksa onu kapat. Araton birkaç saniye içinde devralır.",
                           "If Glimt is open, turn off its laptop keyboard effect. If another user of this computer has Araton open, close that one. Araton takes over within seconds."));
                    break;
                case Status.Failed:
                    Say(Tr("Klavyeye ulaşılamadı", "The keyboard could not be reached"),
                        Tr("Araton birkaç saniyede bir yeniden dener. Düzelmezse bilgisayarı yeniden başlat. Ayrıntı: ", "Araton tries again every few seconds. If that does not help, restart the computer. Detail: ") + app.Engine.Problem);
                    break;
                default:
                    Banner.Visibility = Visibility.Collapsed;
                    break;
            }
            if (app.Engine.Status == Status.Running && S.Zones == 0) StartTest();
            else if (app.Engine.Status != Status.Running && app.Engine.Status != Status.Demo && testing) { StopTest(); ShowPage(); }
        }

        // ---------------------------------------------------------------- filling the window from the settings
        public void Refresh()
        {
            filling = true;
            Power.IsChecked = S.On;
            Power.Content = S.On ? Tr("Işık açık", "Light on") : Tr("Işık kapalı", "Light off");
            Bright.Value = S.Brightness;
            BrightText.Text = Percent(S.Brightness);
            ZoneRow.Visibility = S.Zones == 3 ? Visibility.Visible : Visibility.Collapsed;
            if (S.Zones != 3) zone = -1;
            Picker.Set(Rgb.Parse(S.Colors[zone < 0 ? 1 : zone]));
            FillSaved();
            foreach (Effect e in Effects.All)
            {
                tiles[e.Id].Tile.IsChecked = S.EffectMode && e.Id == S.Effect;
                tiles[e.Id].Strip.Draw(e, S);
            }
            FillEffect();
            FillPlaying();

            Startup.IsChecked = app.StartsWithWindows;
            foreach (RadioButton b in IdleRow.Children) b.IsChecked = (int)b.Tag == S.IdleSeconds;
            OneZone.IsChecked = S.Zones == 1;
            ThreeZones.IsChecked = S.Zones == 3;
            Turkish.IsChecked = T.Turkish;
            English.IsChecked = !T.Turkish;
            Curve.Value = S.Curve; Red.Value = S.Red; Green.Value = S.Green; Blue.Value = S.Blue;
            TuneTexts();
            CopyReport.Content = CopyText;
            AboutText.Text = Tr($"Araton {App.Version}. İnternete bağlanmaz, veri toplamaz. Monster Notebook ile bağlantısı yoktur.",
                $"Araton {App.Version}. Never goes online, collects nothing. Not affiliated with Monster Notebook.");
            if (!testing && ColorTab.IsChecked != true && EffectTab.IsChecked != true && SettingsTab.IsChecked != true)
                (S.EffectMode ? EffectTab : ColorTab).IsChecked = true;
            filling = false;
            ShowPage();
        }
        static string Number(double v) => v.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo(T.Turkish ? "tr-TR" : "en-GB"));
        static string Percent(double v) => T.Turkish ? $"%{v * 100:0}" : $"{v * 100:0}%";
        void Change(Action change)
        {
            if (filling) return;
            change();
            app.Changed();
        }

        void TabChecked(object s, RoutedEventArgs e) { if (!filling) ShowPage(); }
        void ShowPage()
        {
            Visibility On(bool v) => v && !testing ? Visibility.Visible : Visibility.Collapsed;
            Header.Visibility = On(true);
            Tabs.Visibility = On(true);
            ColorPage.Visibility = On(ColorTab.IsChecked == true);
            EffectPage.Visibility = On(EffectTab.IsChecked == true);
            SettingsPage.Visibility = On(SettingsTab.IsChecked == true);
            Keys.Visibility = On(true);  // during the test only the real keyboard should be looked at
            Wizard.Visibility = testing ? Visibility.Visible : Visibility.Collapsed;
            WizardCancel.Visibility = S.Zones != 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        public void ShowTab(string name)
        {
            (name == "settings" ? SettingsTab : name == "effects" ? EffectTab : ColorTab).IsChecked = true;
        }

        void PowerClick(object s, RoutedEventArgs e) => Change(() => { S.On = Power.IsChecked == true; Refresh(); });
        void BrightChanged(object s, RoutedPropertyChangedEventArgs<double> e) => Change(() =>
        {
            S.Brightness = Math.Round(Bright.Value, 2);
            S.On = true; Power.IsChecked = true; Power.Content = Tr("Işık açık", "Light on");
            BrightText.Text = Percent(S.Brightness);
        });

        // ---------------------------------------------------------------- one colour
        void PickColor(Rgb c) => Change(() =>
        {
            for (int z = 0; z < 3; z++) if (zone < 0 || zone == z) S.Colors[z] = c.ToString();
            Lit(false);
            FillPlus(c);
        });
        void Lit(bool effect)
        {
            S.EffectMode = effect;
            S.On = true;
            Power.IsChecked = true;
            Power.Content = Tr("Işık açık", "Light on");
            bool before = filling;
            filling = true;
            foreach (Effect e in Effects.All) tiles[e.Id].Tile.IsChecked = effect && e.Id == S.Effect;
            filling = before;
            FillPlaying();
        }
        void FillPlaying()
        {
            Effect e = Effects.Get(S.Effect);
            Playing.Visibility = S.EffectMode ? Visibility.Visible : Visibility.Collapsed;
            Playing.Text = Tr($"Şu an {e.NameTr} efekti seçili. Renk seçersen klavye düz renge geçer.", $"The {e.NameEn} effect is on. Picking a colour switches to plain colour.");
        }
        void ZoneChecked(object s, RoutedEventArgs e)
        {
            if (filling) return;
            zone = int.Parse((string)((RadioButton)s).Tag);
            filling = true;
            Picker.Set(Rgb.Parse(S.Colors[zone < 0 ? 1 : zone]));
            filling = false;
            FillPlus(Picker.Color);
        }
        Swatch plus;
        void FillPlus(Rgb c)
        {
            bool full = S.Saved.Length >= 24, has = S.Saved.Contains(c.ToString());
            plus.IsEnabled = !full && !has;
            string tip = has ? Tr("Bu renk zaten kayıtlı", "Already saved") : full ? Tr("En çok 24 renk kaydedilir. Yer açmak için birini sil.", "Up to 24 colours. Remove one to make room.") : Tr("Bu rengi kaydet", "Save this colour");
            plus.ToolTip = tip;
            AutomationProperties.SetHelpText(plus, tip);
        }
        void FillSaved()
        {
            SavedRow.Children.Clear();
            foreach (string code in S.Saved)
            {
                Rgb c = Rgb.Parse(code);
                Swatch b = new Swatch("", Paint.Brush(c), code, Tr($"{code}. Silmek için sağ tıkla ya da Delete tuşuna bas.", $"{code}. Right-click or press Delete to remove."));
                b.Click += (s, e) => { Picker.Set(c); PickColor(c); };
                b.OnRemove(() => Change(() => { S.Saved = S.Saved.Where(x => x != code).ToArray(); FillSaved(); }));
                SavedRow.Children.Add(b);
            }
            string add = Tr("Bu rengi kaydet", "Save this colour");
            plus = new Swatch("+", null, add, add);
            plus.Click += (s, e) => Change(() =>
            {
                string code = Picker.Color.ToString();
                if (!S.Saved.Contains(code)) S.Saved = S.Saved.Concat(new[] { code }).ToArray();
                FillSaved();
            });
            SavedRow.Children.Add(plus);
            FillPlus(Picker.Color);
        }

        // ---------------------------------------------------------------- effects
        void BuildEffects()
        {
            foreach (Effect e in Effects.All)
            {
                EffectStrip strip = new EffectStrip { Height = 30, Margin = new Thickness(0, 0, 0, 7) };
                StackPanel box = new StackPanel { Width = double.NaN };
                box.Children.Add(strip);
                string name = Tr(e.NameTr, e.NameEn);
                box.Children.Add(new TextBlock { Text = name });
                RadioButton tile = new RadioButton { Content = box, GroupName = "Effect", Margin = new Thickness(0, 0, 10, 10), Style = TileStyle() };
                AutomationProperties.SetName(tile, name);
                AutomationProperties.SetHelpText(tile, Tr(e.AboutTr, e.AboutEn));
                tile.Click += (s, a) => Change(() => { S.Effect = e.Id; Lit(true); FillEffect(); });
                // arrow keys move the choice in a radio group without a click
                tile.Checked += (s, a) => { if (!filling && (S.Effect != e.Id || !S.EffectMode)) Change(() => { S.Effect = e.Id; Lit(true); FillEffect(); }); };
                EffectGrid.Children.Add(tile);
                tiles[e.Id] = (tile, strip);
            }
        }
        static Style tileStyle;
        static Style TileStyle()
        {
            if (tileStyle != null) return tileStyle;
            Style s = new Style(typeof(RadioButton));
            FrameworkElementFactory box = new FrameworkElementFactory(typeof(Border), "B");
            box.SetValue(Border.BackgroundProperty, Paint.Res("Raised"));
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            box.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            box.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            box.SetValue(Border.PaddingProperty, new Thickness(8, 8, 8, 7));
            box.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            ControlTemplate t = new ControlTemplate(typeof(RadioButton)) { VisualTree = box };
            Trigger over = new Trigger { Property = IsMouseOverProperty, Value = true };
            over.Setters.Add(new Setter(Border.BackgroundProperty, Paint.Res("Hover"), "B"));
            Trigger on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            on.Setters.Add(new Setter(Border.BorderBrushProperty, Paint.Res("Ink"), "B"));
            t.Triggers.Add(over);
            t.Triggers.Add(on);
            s.Setters.Add(new Setter(TemplateProperty, t));
            s.Setters.Add(new Setter(ForegroundProperty, Paint.Res("Ink")));
            s.Setters.Add(new Setter(CursorProperty, Cursors.Hand));
            s.Setters.Add(new Setter(FocusVisualStyleProperty, Application.Current.FindResource("Focus")));
            s.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            return tileStyle = s;
        }
        void FillEffect()
        {
            bool before = filling;
            filling = true;
            Effect e = Effects.Get(S.Effect);
            EffectOptions o = S.For(e);
            EffectName.Text = Tr(e.NameTr, e.NameEn);
            EffectAbout.Text = Tr(e.AboutTr, e.AboutEn);
            SpeedRow.Visibility = e.HasSpeed ? Visibility.Visible : Visibility.Collapsed;
            Speed.Value = Math.Log(o.Speed, 2);
            SpeedText.Text = Number(o.Speed) + "×";
            EffectColors.Visibility = e.MaxColors > 0 ? Visibility.Visible : Visibility.Collapsed;
            EffectReset.Visibility = e.HasSpeed || e.MaxColors > 0 ? Visibility.Visible : Visibility.Collapsed;
            EffectSwatches.Children.Clear();
            bool list = e.MaxColors > 2;
            for (int i = 0; i < o.Colors.Length; i++)
            {
                int at = i;
                string code = o.Colors[i];
                bool removable = list && o.Colors.Length > 1;
                Swatch b = new Swatch("", Paint.Brush(Rgb.Parse(code)), Tr($"{i + 1}. renk, {code}", $"Colour {i + 1}, {code}"),
                    removable ? Tr("Değiştirmek için tıkla, silmek için sağ tıkla ya da Delete tuşuna bas", "Click to change, right-click or press Delete to remove") : Tr("Değiştirmek için tıkla", "Click to change"));
                b.Click += (s, a) => EditColor(b, e, at);
                if (removable) b.OnRemove(() => Change(() => { o.Colors = o.Colors.Where((c, n) => n != at).ToArray(); EffectChanged(e); }));
                EffectSwatches.Children.Add(b);
            }
            if (list && o.Colors.Length < e.MaxColors)
            {
                string add = Tr("Renk ekle", "Add a colour");
                Swatch plus = new Swatch("+", null, add, add);
                plus.Click += (s, a) => Change(() =>
                {
                    Rgb.Parse(o.Colors.Last()).ToHsv(out double h, out double sat, out _);
                    o.Colors = o.Colors.Concat(new[] { Rgb.FromHsv(h + 0.17, Math.Max(sat, 0.7), 1).ToString() }).ToArray();
                    EffectChanged(e);
                    EditColor((Swatch)EffectSwatches.Children[o.Colors.Length - 1], e, o.Colors.Length - 1);
                });
                EffectSwatches.Children.Add(plus);
            }
            filling = before;
        }
        void EffectChanged(Effect e)
        {
            Lit(true);
            tiles[e.Id].Strip.Draw(e, S);
            FillEffect();
        }
        void EditColor(Swatch from, Effect e, int at)
        {
            ColorEditor editor = new ColorEditor(true) { Width = 280 };
            editor.Set(Rgb.Parse(S.For(e).Colors[at]));
            Popup p = new Popup
            {
                PlacementTarget = from, Placement = PlacementMode.Left, StaysOpen = false, AllowsTransparency = true,
                Child = new Border { Background = Paint.Res("Raised"), BorderBrush = Paint.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(16), Child = editor },
            };
            System.Windows.Documents.TextElement.SetForeground(p.Child, Paint.Res("Ink"));
            bool changed = false;
            editor.Picked += c => Change(() =>
            {
                S.For(e).Colors[at] = c.ToString();
                Lit(true);
                changed = true;
                tiles[e.Id].Strip.Draw(e, S);
            });
            p.PreviewKeyDown += (s, a) => { if (a.Key == Key.Escape) { p.IsOpen = false; a.Handled = true; } };
            p.Closed += (s, a) =>
            {
                if (changed && S.Effect == e.Id) FillEffect();
                if (at < EffectSwatches.Children.Count) EffectSwatches.Children[at].Focus();
            };
            p.IsOpen = true;
            editor.Children[0].Focus();
        }
        void SpeedChanged(object s, RoutedPropertyChangedEventArgs<double> a) => Change(() =>
        {
            Effect e = Effects.Get(S.Effect);
            EffectOptions o = S.For(e);
            o.Speed = Math.Round(Math.Max(Effects.MinSpeed, Math.Min(Effects.MaxSpeed, Math.Pow(2, Speed.Value))), 2);
            SpeedText.Text = Number(o.Speed) + "×";
            Lit(true);
            tiles[e.Id].Strip.Draw(e, S);
        });
        void EffectResetClick(object s, RoutedEventArgs a) => Change(() => { S.Options.Remove(S.Effect); EffectChanged(Effects.Get(S.Effect)); });

        // ---------------------------------------------------------------- settings
        void BuildIdle()
        {
            foreach ((int seconds, string text) in new[] { (0, Tr("Hiçbir zaman", "Never")), (30, Tr("30 saniye", "30 seconds")), (60, Tr("1 dakika", "1 minute")), (300, Tr("5 dakika", "5 minutes")), (900, Tr("15 dakika", "15 minutes")) })
            {
                RadioButton b = new RadioButton { Content = text, Tag = seconds, GroupName = "Idle", Style = (Style)FindResource("Choice") };
                b.Checked += (s, e) => Change(() => S.IdleSeconds = seconds);
                IdleRow.Children.Add(b);
            }
        }
        void StartupClick(object s, RoutedEventArgs e)
        {
            app.StartsWithWindows = Startup.IsChecked == true;
            Startup.IsChecked = app.StartsWithWindows;
        }
        void ZonesClick(object s, RoutedEventArgs e) => Change(() => { S.Zones = int.Parse((string)((RadioButton)s).Tag); Refresh(); });
        void LanguageClick(object s, RoutedEventArgs e) => app.SetLanguage((string)((RadioButton)s).Tag);
        void TuneTexts()
        {
            CurveText.Text = Number(Curve.Value);
            RedText.Text = Percent(Red.Value); GreenText.Text = Percent(Green.Value); BlueText.Text = Percent(Blue.Value);
        }
        void TuneChanged(object s, RoutedPropertyChangedEventArgs<double> e) => Change(() =>
        {
            S.Curve = Math.Round(Curve.Value, 2);
            S.Red = Math.Round(Red.Value, 2); S.Green = Math.Round(Green.Value, 2); S.Blue = Math.Round(Blue.Value, 2);
            TuneTexts();
        });
        void TuneResetClick(object s, RoutedEventArgs e) => Change(() =>
        {
            Settings d = new Settings();
            S.Curve = d.Curve; S.Red = d.Red; S.Green = d.Green; S.Blue = d.Blue;
            Refresh();
        });
        static string CopyText => Tr("Bilgisayar bilgilerini kopyala", "Copy computer details");
        void CopyReportClick(object s, RoutedEventArgs e) => Copy(CopyReport);
        void Copy(Button b)
        {
            try
            {
                Clipboard.SetDataObject(app.Report(), true);
                b.Content = Tr("Kopyalandı", "Copied");
            }
            catch (ExternalException) { b.Content = Tr("Kopyalanamadı, yeniden dene", "Not copied, try again"); }
        }
        void GitHubClick(object s, RoutedEventArgs e) => Open(App.Site);
        void QuitClick(object s, RoutedEventArgs e) => app.Leave();
        static void Open(string url)
        {
            try { System.Diagnostics.Process.Start(url); } catch (Exception x) { Log.Write("browser: " + x.Message); }
        }

        // ---------------------------------------------------------------- one zone or three?
        public void StartTest()
        {
            testing = true;
            testSent = DateTime.MinValue;
            Banner.Visibility = Visibility.Collapsed;
            ShowPage();
            Dispatcher.BeginInvoke(new Action(() => WizardFirst.Focus()), DispatcherPriority.Input);
        }
        void StopTest()
        {
            if (!testing) return;
            testing = false;
            app.Engine.EndTest();
        }
        void TestClick(object s, RoutedEventArgs e)
        {
            if (CanTest) StartTest();
        }
        void WizardCancelClick(object s, RoutedEventArgs e)
        {
            StopTest();
            ShowPage();
        }
        void WizardClick(object s, RoutedEventArgs e)
        {
            int answer = int.Parse((string)((Button)s).Tag);
            StopTest();
            Change(() => S.Zones = answer != 0 ? answer : S.Zones == 0 ? 1 : S.Zones);
            if (answer != 0) ColorTab.IsChecked = true;
            Refresh();
            if (answer != 0) return;
            SettingsTab.IsChecked = true;
            Say(Tr("Klavyen renk komutlarına yanıt vermedi", "Your keyboard did not answer the colour commands"),
                Tr("Önce Fn tuşlarıyla klavye ışığını açıp yeniden dene. Yine olmazsa klavyen yalnızca beyaz ışıklı ya da tuş başına RGB olabilir; Araton bu türleri henüz desteklemiyor. Bilgisayar bilgilerini kopyalayıp GitHub sayfasında paylaşırsan destek eklemeye yardımcı olur.",
                   "First turn the keyboard light on with the Fn keys and try again. If that does not help, your keyboard may be white-only or per-key RGB, which Araton does not support yet. Copying the computer details and sharing them on the GitHub page helps add support."),
                (Tr("Yeniden dene", "Try again"), StartTest),
                (CopyText, () => Copy((Button)BannerButtons.Children[1])));
        }
    }
}
