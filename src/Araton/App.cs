using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Araton
{
    /// <summary>Araton.exe            open the window (or bring the running one forward)
    /// Araton.exe --tray      start next to the clock, without a window
    /// Araton.exe --quit      close the running one and wait for it (used by the installer)
    /// Araton.exe --demo      no keyboard needed, nothing is sent and nothing is saved
    /// Araton.exe --shot f.png [color|effects|settings|test] [tr|en] [one|three] [effect]   picture of the window, for the README</summary>
    public sealed class App : Application
    {
        public const string Site = "https://github.com/Kaanahmet070/araton";
        public static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public Settings Settings { get; private set; }
        public Engine Engine { get; private set; }
        public bool Leaving { get; private set; }
        bool demo;
        MainWindow window;
        Forms.NotifyIcon tray;
        Forms.ToolStripMenuItem power, effects;
        readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };

        [DllImport("user32")] static extern bool AllowSetForegroundWindow(int process);

        [STAThread]
        static int Main(string[] args)
        {
            string a = args.FirstOrDefault() ?? "";
            if (a == "--shot") return new App { demo = true }.Shoot(args);
            if (a == "--demo") { new App { demo = true }.Start(false, null, null); return 0; }

            using (Mutex one = new Mutex(false, @"Local\AratonApp"))
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AratonShow"))
            using (EventWaitHandle quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AratonQuit"))
            {
                bool first = Take(one, 0);
                if (a == "--quit")
                {
                    if (!first) { quit.Set(); first = Take(one, 8000); }
                    if (first) one.ReleaseMutex();
                    return first ? 0 : 1;
                }
                if (!first)
                {
                    if (a != "--tray") { AllowSetForegroundWindow(-1); show.Set(); }
                    return 0;
                }
                try { new App().Start(a == "--tray", show, quit); }
                finally { one.ReleaseMutex(); }
            }
            return 0;
        }
        static bool Take(Mutex m, int wait)
        {
            try { return m.WaitOne(wait); } catch (AbandonedMutexException) { return true; }
        }

        void Prepare(Settings s)
        {
            Settings = s;
            T.Turkish = s.Language == "" ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" : s.Language == "tr";
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Araton;component/Theme.xaml", UriKind.Relative) });
            DispatcherUnhandledException += (o, e) => { Log.Write("window: " + e.Exception); e.Handled = true; };
        }
        void Start(bool hidden, WaitHandle show, WaitHandle quit)
        {
            Prepare(demo ? new Settings() : Settings.Load());
            Engine = new Engine(Settings, demo);
            save.Tick += (s, e) => SaveNow();
            window = new MainWindow(this);
            BuildTray();
            if (show != null)
            {
                ThreadPool.RegisterWaitForSingleObject(show, (s, t) => Dispatcher.BeginInvoke(new Action(Reveal)), null, -1, false);
                ThreadPool.RegisterWaitForSingleObject(quit, (s, t) => Dispatcher.BeginInvoke(new Action(Leave)), null, -1, true);
            }
            SessionEnding += (s, e) => { Leaving = true; SaveNow(); tray.Dispose(); Engine.Dispose(); };
            SystemEvents.SessionSwitch += SessionSwitched;
            if (!hidden) Reveal();
            Run();
        }
        void SessionSwitched(object o, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.ConsoleDisconnect || e.Reason == SessionSwitchReason.RemoteDisconnect) Engine.Away(true);
            if (e.Reason == SessionSwitchReason.ConsoleConnect || e.Reason == SessionSwitchReason.RemoteConnect) Engine.Away(false);
        }
        public void Reveal()
        {
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }
        public void Leave()
        {
            if (Leaving) return;
            Leaving = true;
            SaveNow();
            tray.Visible = false;
            tray.Dispose();
            SystemEvents.SessionSwitch -= SessionSwitched;
            window.Close();
            Engine.Dispose();
            Shutdown();
        }

        /// <summary>The settings object was edited: light it now, write it to disk when the hand rests.</summary>
        public void Changed()
        {
            Engine.Apply(Settings);
            save.Stop();
            save.Start();
        }
        void SaveNow()
        {
            if (!save.IsEnabled) return;
            save.Stop();
            if (!demo) Settings.Save();
        }
        public void SetLanguage(string language)
        {
            Settings.Language = language;
            Changed();
            if (T.Turkish == (language == "tr")) return;
            T.Turkish = language == "tr";
            MainWindow old = window;
            window = new MainWindow(this) { WindowStartupLocation = WindowStartupLocation.Manual, Left = old.Left, Top = old.Top, Width = old.Width, Height = old.Height };
            window.ShowTab("settings");
            window.Show();
            Leaving = true;  // really close the old one, not hide it
            old.Close();
            Leaving = false;
            tray.Dispose();
            BuildTray();
        }

        // ---------------------------------------------------------------- next to the clock
        void BuildTray()
        {
            power = new Forms.ToolStripMenuItem(T.S("Işık açık", "Light on"));
            power.Click += (s, e) => { Settings.On = !Settings.On; FromTray(); };
            effects = new Forms.ToolStripMenuItem(T.S("Efekt", "Effect"));
            foreach (Effect f in Effects.All)
            {
                Forms.ToolStripMenuItem m = new Forms.ToolStripMenuItem(T.S(f.NameTr, f.NameEn)) { Tag = f.Id };
                m.Click += (s, e) => { Settings.Effect = f.Id; Settings.EffectMode = Settings.On = true; FromTray(); };
                effects.DropDownItems.Add(m);
            }
            Forms.ToolStripMenuItem still = new Forms.ToolStripMenuItem(T.S("Düz renk", "Plain colour"));
            still.Click += (s, e) => { Settings.EffectMode = false; Settings.On = true; FromTray(); };
            Forms.ToolStripMenuItem open = new Forms.ToolStripMenuItem(T.S("Araton'u aç", "Open Araton"));
            open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
            open.Click += (s, e) => Reveal();
            Forms.ToolStripMenuItem leave = new Forms.ToolStripMenuItem(T.S("Programı kapat", "Quit Araton"));
            leave.Click += (s, e) => Leave();
            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            menu.Items.AddRange(new Forms.ToolStripItem[] { open, new Forms.ToolStripSeparator(), power, still, effects, new Forms.ToolStripSeparator(), leave });
            menu.Opening += (s, e) =>
            {
                power.Checked = Settings.On;
                still.Checked = !Settings.EffectMode;
                foreach (Forms.ToolStripMenuItem m in effects.DropDownItems) m.Checked = Settings.EffectMode && (string)m.Tag == Settings.Effect;
            };
            using (Stream icon = GetResourceStream(new Uri("/Araton;component/araton.ico", UriKind.Relative)).Stream)
                tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize), Text = "Araton", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) Reveal(); };
            tray.BalloonTipClicked += (s, e) => Reveal();
        }
        void FromTray()
        {
            Changed();
            window.Refresh();
        }
        public void TrayHint()
        {
            if (Settings.TrayHintShown) return;
            Settings.TrayHintShown = true;
            Changed();
            tray.ShowBalloonTip(6000, "Araton", T.S("Araton saatin yanında çalışmaya devam ediyor. Kapatmak için simgesine sağ tıkla.", "Araton is still running next to the clock. Right-click its icon to quit."), Forms.ToolTipIcon.None);
        }

        // ---------------------------------------------------------------- start with Windows
        public bool StartsWithWindows
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue("Araton") != null;
            }
            set
            {
                if (demo) return;
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                        if (value) k.SetValue("Araton", $"\"{Assembly.GetExecutingAssembly().Location}\" --tray");
                        else k.DeleteValue("Araton", false);
                }
                catch (Exception x) when (x is UnauthorizedAccessException || x is System.Security.SecurityException || x is IOException) { Log.Write("start with Windows: " + x.Message); }
            }
        }

        // ---------------------------------------------------------------- what a bug report needs, and nothing personal
        public string Report()
        {
            string Bios(string name)
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS")) return k?.GetValue(name) as string ?? "?";
            }
            StringBuilder b = new StringBuilder();
            b.AppendLine($"Araton {Version}, {Environment.OSVersion.Version}");
            b.AppendLine($"Laptop: {Bios("SystemManufacturer")} / {Bios("SystemProductName")} / {Bios("BaseBoardProduct")}");
            b.AppendLine($"BIOS: {Bios("BIOSVersion")}");
            b.AppendLine($"Status: {Engine.Status} {Engine.Problem}".TrimEnd());
            b.AppendLine($"Clevo device: {(Board.HasDevice() ? "yes" : "no")}, library: {Board.FindLibraries().FirstOrDefault() ?? "no"}, answer: {Engine.Answer}, zones: {Settings.Zones}");
            return b.ToString();
        }

        // ---------------------------------------------------------------- pictures for the README
        int Shoot(string[] a)
        {
            Settings s = new Settings { Zones = a.Contains("three") ? 3 : 1, Language = a.Contains("en") ? "en" : "tr" };
            if (s.Zones == 3) s.Colors = new[] { "#FF5A1F", "#E33BC8", "#3D6BFF" };
            string id = Effects.All.Select(e => e.Id).FirstOrDefault(a.Contains);
            if (id != null) { s.Effect = id; s.EffectMode = true; }
            Prepare(s);
            Engine = new Engine(Settings, true);
            window = new MainWindow(this) { Left = -4000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false };
            window.ShowTab(a.Contains("settings") ? "settings" : a.Contains("effects") ? "effects" : "color");
            if (a.Contains("small")) { window.Width = window.MinWidth; window.Height = window.MinHeight; }
            window.Show();
            if (a.Contains("test")) window.StartTest();
            DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            t.Tick += (o, e) =>
            {
                t.Stop();
                FrameworkElement page = (FrameworkElement)window.Content;
                RenderTargetBitmap r = new RenderTargetBitmap((int)(page.ActualWidth * 1.5), (int)(page.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
                r.Render(page);
                PngBitmapEncoder png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(r));
                using (FileStream f = File.Create(a[1])) png.Save(f);
                Leaving = true;
                window.Close();
                Engine.Dispose();
                Shutdown();
            };
            t.Start();
            return Run();
        }
    }
}
