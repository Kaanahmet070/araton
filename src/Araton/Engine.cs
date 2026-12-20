using System;
using System.Collections;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Araton
{
    public enum Status { Starting, Running, Demo, NoControlCenter, NoDevice, GlimtBusy, Failed }

    /// <summary>Turns settings into frames. Has no clock and no hardware of its own, so tests can run it.</summary>
    public sealed class Mixer
    {
        const double FadeSeconds = 0.45;
        Settings s = new Settings();
        Effect effect = Effects.All[0];
        Light[] colors = new Light[0], still = new Light[3], from = new Light[3], last = new Light[3];
        double phase, fade = 1, awake = 1, speed = 1;
        string look = "";

        public Tone Tone { get; private set; } = new Settings().Tone();
        public Needs Needs => s.On && s.EffectMode ? effect.Needs : Needs.Nothing;
        public bool Moving => fade < 1 || awake > 0 && (awake < 1 || s.On && s.EffectMode);

        public void Use(Settings next)
        {
            s = next;
            Tone = s.Tone();
            effect = Effects.Get(s.Effect);
            EffectOptions o = s.For(effect);
            speed = o.Speed;
            colors = o.Colors.Select(c => Tone.ToLight(Rgb.Parse(c))).ToArray();
            still = s.Colors.Select(c => Tone.ToLight(Rgb.Parse(c))).ToArray();
            string now = !s.On ? "off" : s.EffectMode ? effect.Id : "still";
            if (now == look) return;  // dragging a colour or slider must follow the hand; only a new look fades in
            look = now;
            from = (Light[])last.Clone();
            fade = 0;
            if (s.EffectMode) phase = 0;
        }

        public Light[] Frame(double dt, Inputs inputs, double idle)
        {
            phase += dt * speed;
            fade = Math.Min(1, fade + dt / FadeSeconds);
            bool asleep = s.IdleSeconds > 0 && idle > s.IdleSeconds;
            awake = asleep ? Math.Max(0, awake - dt / 1.5) : Math.Min(1, awake + dt / 0.3);
            // brightness is set by eye, so it goes through the same curve as colours
            double level = Math.Pow(s.Brightness, Tone.Curve) * Effects.Ease(awake);
            Light[] f = new Light[3];
            for (int z = 0; z < 3; z++)
            {
                double place = s.Zones == 3 ? z / 2.0 : 0.5;
                Light c = !s.On ? Light.Off : s.EffectMode ? effect.At(phase, place, colors, inputs) : still[s.Zones == 3 ? z : 1];
                f[z] = fade < 1 ? Light.Mix(from[z], c * level, Effects.Ease(fade)) : c * level;
            }
            last = f;
            return f;
        }
    }

    /// <summary>The only thread that touches the keyboard.</summary>
    public sealed class Engine : IDisposable
    {
        // Glimt (github.com/Kaanahmet070/glimt) can light the same keyboard. Whoever holds this local port draws.
        // While that is Araton, Glimt's short signals arrive here and are shown on top.
        public const int Port = 47825;

        readonly bool demo;
        readonly Thread thread;
        readonly ManualResetEvent quit = new ManualResetEvent(false);
        readonly AutoResetEvent changed = new AutoResetEvent(false);
        readonly object gate = new object();
        Settings pending;
        Rgb[] test;
        DateTime testUntil;
        volatile Light[] shown = new Light[3];
        volatile bool keepColor;
        volatile Status status = Status.Starting;
        volatile string problem = "";
        IBoard board;
        Socket port;

        public Status Status => status;
        public string Problem => problem;
        public Light[] Shown => shown;

        public Engine(Settings s, bool demo)
        {
            this.demo = demo;
            Apply(s);
            thread = new Thread(Run) { IsBackground = true, Name = "light" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }
        public void Apply(Settings s)
        {
            Settings copy = s.Copy();
            lock (gate) pending = copy;
            keepColor = s.On && !s.EffectMode;
            changed.Set();
        }
        /// <summary>Red, green and blue on the three channels for a while, to find out how many zones there are.</summary>
        public void Test(double seconds)
        {
            lock (gate)
            {
                test = new[] { new Rgb(255, 0, 0), new Rgb(0, 255, 0), new Rgb(0, 0, 255) };
                testUntil = DateTime.UtcNow.AddSeconds(seconds);
            }
            changed.Set();
        }
        public void EndTest()
        {
            lock (gate) test = null;
            changed.Set();
        }

        bool Open()
        {
            if (demo) { board = new DemoBoard(); status = Status.Demo; return true; }
            if (!Board.HasDevice()) { status = Status.NoDevice; return false; }
            string library = Board.FindLibrary();
            if (library == null) { status = Status.NoControlCenter; return false; }
            if (port == null)
            {
                Socket p = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ExclusiveAddressUse = true, Blocking = false };
                try { p.Bind(new IPEndPoint(IPAddress.Loopback, Port)); port = p; }
                catch (SocketException) { p.Close(); status = Status.GlimtBusy; return false; }
            }
            board = new Board(library);
            board.Take();
            status = Status.Running;
            return true;
        }

        void Run()
        {
            Settings current = null;
            try
            {
                while (!quit.WaitOne(0))
                {
                    try
                    {
                        if (Open()) { Draw(ref current); return; }
                    }
                    catch (Exception x)
                    {
                        problem = x.Message;
                        status = Status.Failed;
                        Log.Write("keyboard: " + x);
                        Release(false);
                    }
                    quit.WaitOne(3000);
                }
            }
            finally
            {
                Release(keepColor);
                port?.Close();
            }
        }
        void Release(bool keep)
        {
            IBoard b = board;
            board = null;
            try { b?.GiveBack(keep); } catch (Exception x) { Log.Write("giving the keyboard back: " + x.Message); }
        }

        void Draw(ref Settings current)
        {
            Mixer mixer = new Mixer();
            if (current != null) mixer.Use(current);
            Rgb[] written = null;
            Light[] signal = null;
            double signalAt = -9, overlay = 0, wroteAt = 0, before = 0;
            Stopwatch clock = Stopwatch.StartNew();
            DateTime wall = DateTime.UtcNow;
            using (Sensors sensors = new Sensors(!demo))
                while (!quit.WaitOne(0))
                {
                    double now = clock.Elapsed.TotalSeconds, dt = Math.Min(0.25, now - before);
                    before = now;
                    if ((DateTime.UtcNow - wall).TotalSeconds > 5) { board.Take(); written = null; }  // the computer slept: the keyboard forgot
                    wall = DateTime.UtcNow;

                    Settings next;
                    Rgb[] testing;
                    lock (gate)
                    {
                        next = pending;
                        pending = null;
                        if (wall > testUntil) test = null;
                        testing = test;
                    }
                    if (next != null) mixer.Use(current = next);
                    sensors.OneZone = current == null || current.Zones != 3;
                    if (Listen(ref signal)) signalAt = now;
                    sensors.Update(mixer.Needs, now, dt);
                    Light[] f = mixer.Frame(dt, sensors.Now, demo ? 0 : Sensors.IdleSeconds());
                    Rgb[] leds = f.Select(mixer.Tone.ToLeds).ToArray();

                    bool signalling = signal != null && now - signalAt < 1;
                    overlay = signalling ? Math.Min(1, overlay + dt / 0.25) : Math.Max(0, overlay - dt / 0.7);
                    if (overlay > 0)
                    {
                        double w = Effects.Ease(overlay);
                        Light[] on = signal;
                        f = f.Select((c, i) => Light.Mix(c, on[i], w)).ToArray();
                        leds = leds.Select((c, i) => Bytes(Light.Mix(Light.Led(c.R, c.G, c.B), on[i], w))).ToArray();
                    }
                    int zones = current != null && current.Zones == 3 ? 3 : 1;
                    if (testing != null)
                    {
                        leds = testing;
                        f = testing.Select(c => Light.Led(c.R, c.G, c.B)).ToArray();
                    }
                    else if (zones == 1) leds = new[] { leds[1] };  // single-zone keyboards listen to the first channel
                    shown = f;

                    // write what changed; now and then everything, because Control Center may have written in between
                    if (written == null || !written.SequenceEqual(leds) || now - wroteAt > 10)
                    {
                        board.Show(leds);
                        written = leds;
                        wroteAt = now;
                    }
                    bool busy = mixer.Moving || overlay > 0;
                    double frame = !busy ? 0.1 : zones == 3 ? 1 / 16.0 : 1 / 30.0;  // one zone takes the firmware about 5 ms
                    double left = frame - (clock.Elapsed.TotalSeconds - now);
                    changed.WaitOne((int)Math.Max(4, left * 1000));
                    double least = 0.02 - (clock.Elapsed.TotalSeconds - now);  // a dragged slider must not flood the firmware
                    if (least > 0) Thread.Sleep((int)(least * 1000) + 1);
                }
        }
        static Rgb Bytes(Light l) => new Rgb(Rgb.Byte(l.R * 255), Rgb.Byte(l.G * 255), Rgb.Byte(l.B * 255));

        bool Listen(ref Light[] signal)
        {
            if (port == null) return false;
            bool got = false;
            byte[] buffer = new byte[2048];
            for (int i = 0; i < 20 && port.Available > 0; i++)
                try
                {
                    Light[] s = ParseSignal(Encoding.UTF8.GetString(buffer, 0, port.Receive(buffer)));
                    if (s != null) { signal = s; got = true; }
                }
                catch (SocketException) { }  // longer than the buffer: not from Glimt
            return got;
        }
        /// <summary>{"cmd": "signal", "colors": [[r,g,b], [r,g,b], [r,g,b]]}, or null for anything else.</summary>
        public static Light[] ParseSignal(string json)
        {
            try
            {
                IDictionary m = new JavaScriptSerializer().DeserializeObject(json) as IDictionary;
                if (m == null || !"signal".Equals(m["cmd"]) || !(m["colors"] is object[] c) || c.Length != 3) return null;
                return c.Select(z =>
                {
                    double[] v = ((object[])z).Select(n => Effects.Clamp(Convert.ToDouble(n, System.Globalization.CultureInfo.InvariantCulture) / 255)).ToArray();
                    return new Light(v[0], v[1], v[2]);
                }).ToArray();
            }
            catch (Exception) { return null; }
        }

        public void Dispose()
        {
            quit.Set();
            changed.Set();
            thread.Join(3000);
        }
    }
}
