using System;
using System.Collections;
using System.Collections.Generic;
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

    /// <summary>Music, the screen and the like can flash as fast as they want. This lets one zone brighten again
    /// only while there were fewer than three flashes in the last second, the limit for photosensitive people.</summary>
    public sealed class FlashGuard
    {
        public const double Step = 0.1;
        readonly Queue<double> falls = new Queue<double>();
        double now, low = 1, high;
        bool up;

        public static double Luminance(Light l) => 0.2126 * l.R + 0.7152 * l.G + 0.0722 * l.B;
        public Light Pass(Light l, double dt)
        {
            now += dt;
            while (falls.Count > 0 && falls.Peek() < now - 1.05) falls.Dequeue();
            double y = Luminance(l);
            if (up)
            {
                high = Math.Max(high, y);
                if (y < high - Step) { up = false; low = y; falls.Enqueue(now); }
                return l;
            }
            low = Math.Min(low, y);
            if (y <= low + Step) return l;
            if (falls.Count >= 3) return l * ((low + Step * 0.99) / y);
            up = true;
            high = y;
            return l;
        }
    }

    /// <summary>Turns settings into frames. Has no clock and no hardware of its own, so tests can run it.</summary>
    public sealed class Mixer
    {
        const double FadeSeconds = 0.45;
        Settings s = new Settings();
        Effect effect = Effects.All[0];
        Light[] colors = new Light[0], still = new Light[3], from = new Light[3], last = new Light[3];
        double phase, fade = 1, awake = 1, speed = 1;
        string look = "";
        readonly FlashGuard[] guards = { new FlashGuard(), new FlashGuard(), new FlashGuard() };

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

        /// <summary>The plain colours, awake, for all three channels: what may stay behind when Araton leaves.</summary>
        public static Rgb[] Resting(Settings s)
        {
            Tone tone = s.Tone();
            double level = Math.Pow(s.Brightness, tone.Curve);
            return Enumerable.Range(0, 3).Select(z => tone.ToLeds(tone.ToLight(Rgb.Parse(s.Colors[s.Zones == 3 ? z : 1])) * level)).ToArray();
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
                if (s.On && s.EffectMode && effect.Needs != Needs.Nothing) c = guards[z].Pass(c, dt);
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
        volatile bool away;
        volatile int answer;
        volatile Status status = Status.Starting;
        volatile string problem = "";
        IBoard board;
        Socket port;

        public Status Status => status;
        public string Problem => problem;
        public Light[] Shown => shown;
        public int Answer => answer;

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

        /// <summary>Another Windows user is at the keyboard: let go until this one is back.</summary>
        public void Away(bool yes)
        {
            away = yes;
            changed.Set();
        }

        bool Open()
        {
            if (demo) { board = new DemoBoard(); status = Status.Demo; return true; }
            if (!Board.HasDevice()) { status = Status.NoDevice; return false; }
            string[] libraries = Board.FindLibraries();
            if (libraries.Length == 0) { status = Status.NoControlCenter; return false; }
            if (port == null)
            {
                Socket p = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ExclusiveAddressUse = true, Blocking = false };
                try { p.Bind(new IPEndPoint(IPAddress.Loopback, Port)); port = p; }
                catch (SocketException) { p.Close(); status = Status.GlimtBusy; return false; }
            }
            board = Board.Open(libraries);
            board.Take();
            answer = board.Answer;
            if (answer != Board.Packet.Light) Log.Write("the library answered " + answer);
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
                        if (!away && Open()) Draw(ref current);
                        if (away)
                        {
                            Release(current);
                            port?.Close();
                            port = null;
                            status = Status.Starting;
                        }
                    }
                    catch (Exception x)
                    {
                        problem = x.Message;
                        status = Status.Failed;
                        Log.Write("keyboard: " + x);
                        Release(current);
                    }
                    quit.WaitOne(away ? 500 : 3000);
                }
            }
            finally
            {
                lock (gate) current = pending ?? current;
                Release(current);
                port?.Close();
            }
        }
        void Release(Settings s)
        {
            IBoard b = board;
            board = null;
            s = s ?? new Settings();
            // the last frame may be a test colour, half a fade or the dark of an unused computer, so write the colour anew
            try { b?.GiveBack(Mixer.Resting(s), s.On && !s.EffectMode); } catch (Exception x) { Log.Write("giving the keyboard back: " + x.Message); }
        }

        void Draw(ref Settings current)
        {
            Mixer mixer = new Mixer();
            if (current != null) mixer.Use(current);
            Rgb[] written = null;
            bool tested = false;
            Queue<double> again = new Queue<double>();  // when to take the keyboard once more
            Light[] signal = null;
            double signalAt = -9, overlay = 0, wroteAt = 0, before = 0;
            Stopwatch clock = Stopwatch.StartNew();
            DateTime wall = DateTime.UtcNow;
            using (Sensors sensors = new Sensors(!demo))
                while (!quit.WaitOne(0) && !away)
                {
                    double now = clock.Elapsed.TotalSeconds, dt = Math.Min(0.25, now - before);
                    before = now;
                    if ((DateTime.UtcNow - wall).TotalSeconds > 5)  // the computer slept: the keyboard forgot, and may not listen at once
                    {
                        again.Clear();
                        foreach (double wait in new[] { 0, 2, 6, 15.0 }) again.Enqueue(now + wait);
                    }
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
                    // switching on here also helps after the light was turned off with the Fn keys
                    bool take = testing != null && !tested || next != null && next.On && current != null && !current.On;
                    if (again.Count > 0 && again.Peek() <= now) { again.Dequeue(); take = true; }
                    if (take) { board.Take(); written = null; }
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
                    else if (zones == 1 && !tested) leds = new[] { leds[1] };  // single-zone keyboards listen to the first channel
                    tested = testing != null;  // the first frame after a test goes to all three, or its colours would stay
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
