// Runs without a keyboard and without any test framework:  dotnet run --project tests
using System;
using System.Collections.Generic;
using System.Linq;
using Araton;

static class Program
{
    static int failed;
    static void Check(string what, bool ok) { if (!ok) failed++; Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); }
    static double Max(Light l) => Math.Max(l.R, Math.Max(l.G, l.B));
    static Light[] Default(Effect e) => e.Colors.Select(c => new Settings().Tone().ToLight(Rgb.Parse(c))).ToArray();

    static int Main()
    {
        Packets();
        Colours();
        EffectRules();
        SettingsSurvive();
        MixerFades();
        Guard();
        Signals();
        Check("a screen of one colour gives that colour", Near(Sensors.Average(Enumerable.Repeat(new byte[] { 0, 0, 255, 0 }, 48 * 27).SelectMany(x => x).ToArray(), 48, 27, 0, 16), new Light(1, 0, 0)));
        Console.WriteLine(failed == 0 ? "all good" : failed + " failed");
        return failed == 0 ? 0 : 1;
    }
    static bool Near(Light a, Light b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 0.001;

    /// <summary>The library also drives fans: these words must be exactly the known keyboard light commands.</summary>
    static void Packets()
    {
        Check("only commands 103 and 121", Board.Packet.Light == 103 && Board.Packet.Misc == 121);
        Check("zone, blue, red, green", Board.Packet.Color(0, new Rgb(0x11, 0x22, 0x33)) == 0xF0331122 && Board.Packet.Color(2, new Rgb(0x11, 0x22, 0x33)) == 0xF2331122);
        bool threw = false;
        try { Board.Packet.Color(3, new Rgb()); } catch (ArgumentOutOfRangeException) { threw = true; }
        Check("no fourth zone", threw);
        Check("sleep timer", Board.Packet.Sleep(0) == 0x18000000 && Board.Packet.Sleep(30) == 0x18001EFF && Board.Packet.Sleep(int.MaxValue) == 0x180E10FF && Board.Packet.Sleep(-5) == 0x18000000);
    }
    static void Colours()
    {
        Check("colour codes", Rgb.Parse("#f80").Equals(new Rgb(255, 136, 0)) && Rgb.Parse(" 0A0b0C ").ToString() == "#0A0B0C" && !Rgb.TryParse("#12345", out _) && !Rgb.TryParse("zzzzzz", out _) && !Rgb.TryParse(null, out _) && !Rgb.TryParse("+12345", out _));
        bool same = true;
        Random r = new Random(1);
        for (int i = 0; i < 2000; i++)
        {
            Rgb c = new Rgb((byte)r.Next(256), (byte)r.Next(256), (byte)r.Next(256));
            c.ToHsv(out double h, out double s, out double v);
            same &= Rgb.FromHsv(h, s, v).Equals(c) && new Settings().Tone().ToScreen(new Settings().Tone().ToLight(c)).Equals(c);
        }
        Check("every colour survives the round trips", same);
        Tone t = new Settings().Tone();
        HashSet<Rgb> tones = new HashSet<Rgb>(Enumerable.Range(0, 1000).Select(i => t.ToLeds(t.ToLight(Rgb.FromHsv(i / 1000.0, 0.6, 1)))));
        Check($"a trip around the hues gives many LED colours ({tones.Count})", tones.Count > 450);
        Check("white is full, black is off, faint light is not lost", t.ToLeds(new Light(1, 1, 1)).Equals(new Rgb(255, 255, 255)) && t.ToLeds(Light.Off).Equals(new Rgb()) && t.ToLeds(new Light(0.001, 0, 0)).R == 1);
    }
    static void EffectRules()
    {
        Check("effect names are unique", Effects.All.Select(e => e.Id).Distinct().Count() == Effects.All.Length);
        foreach (Effect e in Effects.All)
        {
            Light[] c = Default(e);
            bool sane = true, moves = false;
            double seen = 0, jump = 0;
            int flashes = 0, worst = 0;
            Queue<double> rises = new Queue<double>();
            double low = 1; bool up = false; double high = 0;
            Light before = e.At(0, 0.5, c, Effects.Sample(0)), first = before;
            const double frame = 1 / 30.0;
            for (int i = 1; i < 30 * 240; i++)
            {
                double t = i * frame;
                foreach (double p in new[] { 0, 0.5, 1 })
                {
                    Light l = e.At(t * Effects.MaxSpeed, p, c, Effects.Sample(t));
                    sane &= new[] { l.R, l.G, l.B }.All(v => !double.IsNaN(v) && v >= -1e-9 && v <= 1 + 1e-9);
                    seen = Math.Max(seen, Max(l));
                }
                Light n = e.At(t, 0.5, c, Effects.Sample(t));
                moves |= !Near(n, first);
                jump = Math.Max(jump, Math.Max(Math.Abs(n.R - before.R), Math.Max(Math.Abs(n.G - before.G), Math.Abs(n.B - before.B))));
                before = n;
                // flashes as WCAG counts them: luminance up and down again by a tenth, at the highest speed
                Light q = e.At(t * Effects.MaxSpeed, 0.5, c, Effects.Sample(t));
                double y = 0.2126 * q.R + 0.7152 * q.G + 0.0722 * q.B;
                if (!up) { low = Math.Min(low, y); if (y > low + 0.1) { up = true; high = y; } }
                else { high = Math.Max(high, y); if (y < high - 0.1) { up = false; low = y; rises.Enqueue(t); flashes++; } }
                while (rises.Count > 0 && rises.Peek() < t - 1) rises.Dequeue();
                worst = Math.Max(worst, rises.Count);
            }
            Check($"{e.Id}: stays in range, lights up, moves", sane && seen > 0.15 && moves);
            if (e.Needs == Needs.Nothing) Check($"{e.Id}: no jump between frames ({jump:0.00}), at most 3 flashes a second ({worst})", jump < 0.45 && worst <= 3);
        }
        Check("negative and huge times are fine", Effects.All.All(e => { e.At(-5, 0, Default(e), new Inputs()); e.At(1e7, 1, Default(e), new Inputs()); return true; }));
        Effect blend = Effects.Get("blend"), breathe = Effects.Get("breathe");
        Check("blend and breath take one to six colours", Enumerable.Range(1, 6).All(n => { Light[] c = Enumerable.Repeat(new Light(1, 0, 0), n).ToArray(); blend.At(33, 0, c, null); breathe.At(33, 0, c, null); return true; }));
        Check("an unknown effect becomes the first", Effects.Get("nope") == Effects.All[0] && Effects.Get(null) == Effects.All[0]);
    }
    static void SettingsSurvive()
    {
        Check("broken files give the defaults", new[] { "", "null", "{", "[]", "5", "{\"Colors\":5}" }.All(j => Settings.FromJson(j).Colors.Length == 3));
        Settings s = Settings.FromJson("{\"Colors\":[\"x\",null],\"Saved\":[\"#123456\",\"nope\"],\"Brightness\":-4,\"Curve\":99,\"Red\":0,\"Zones\":7,\"IdleSeconds\":1,\"Effect\":\"?\",\"Language\":\"xx\",\"Options\":{\"blend\":{\"Speed\":900,\"Colors\":[]},\"heart\":null,\"gone\":{}}}");
        Check("nonsense is repaired", s.Colors.Length == 3 && s.Saved.Length == 1 && s.Brightness == 0.05 && s.Curve == 2.6 && s.Red == 0.3 && s.Zones == 0 && s.IdleSeconds == 10 && s.Effect == "blend" && s.Language == ""
            && s.For(Effects.Get("blend")).Speed == Effects.MaxSpeed && s.For(Effects.Get("blend")).Colors.Length == 3 && !s.Options.ContainsKey("gone"));
        s.For(Effects.Get("rain")).Colors = new[] { "#010203", "#040506" };
        s.Saved = new string[0];
        Settings c = s.Copy();
        Check("copies keep everything and share nothing", c.ToJson() == s.ToJson() && c.Saved.Length == 0 && !ReferenceEquals(c.Options["rain"], s.Options["rain"]));
    }
    static void MixerFades()
    {
        Settings s = new Settings { Colors = new[] { "#FF0000", "#FF0000", "#FF0000" }, Zones = 1 };
        Mixer m = new Mixer();
        Inputs none = new Inputs();
        void Run(double seconds, double idle = 0) { for (int i = 0; i < seconds * 30; i++) last = m.Frame(1 / 30.0, none, idle); }
        m.Use(s.Copy());
        Light start = m.Frame(1 / 30.0, none, 0)[1];
        Run(1);
        Check("a new look fades in", start.R < 0.2 && Near(last[1], new Light(1, 0, 0)) && !m.Moving);
        s.Colors[1] = "#00FF00";
        m.Use(s.Copy());
        Check("a dragged colour follows at once", Near(m.Frame(1 / 30.0, none, 0)[1], new Light(0, 1, 0)));
        Check("one zone means one colour", Near(m.Frame(1 / 30.0, none, 0)[0], new Light(0, 1, 0)));
        s.Zones = 3;
        m.Use(s.Copy());
        Check("three zones keep their own colours", Near(m.Frame(1 / 30.0, none, 0)[0], new Light(1, 0, 0)));
        s.IdleSeconds = 60;
        m.Use(s.Copy());
        Run(3, 61);
        Check("sleeps when unused", Max(last[1]) == 0 && !m.Moving);
        Run(1, 0);
        Check("wakes when touched", Max(last[1]) > 0.99);
        Check("the colour left behind is the awake one", m.Tone.ToLeds(last[1]).Equals(Mixer.Resting(s)[1]) && Mixer.Resting(s).Length == 3);
        Check("an empty Control Center memory is noticed", !new Board.Stored { Colors = new Rgb[3] }.Known && new Board.Stored { Colors = new[] { new Rgb(), new Rgb(0, 0, 1), new Rgb() } }.Known);
        s.On = false;
        m.Use(s.Copy());
        Run(1);
        Check("off is off", Max(last[0]) == 0 && !m.Moving);
        s.On = true; s.EffectMode = true; s.Effect = "aurora";
        m.Use(s.Copy());
        Run(1);
        Check("effects keep moving", m.Moving && Max(last[1]) > 0.01);
    }
    static Light[] last;
    /// <summary>Whatever comes in, at most three flashes a second go out.</summary>
    static void Guard()
    {
        Random r = new Random(7);
        foreach ((string name, Func<double, double> wave) in new (string, Func<double, double>)[] {
            ("beats, 2 a second", t => Math.Exp(-5 * (t * 2 % 1))), ("beats, 6 a second", t => Math.Exp(-5 * (t * 6 % 1))),
            ("strobe, 13 a second", t => t * 13 % 1 < 0.5 ? 1 : 0), ("noise", t => r.NextDouble()) })
        {
            FlashGuard g = new FlashGuard();
            List<double> falls = new List<double>();
            double low = 1, high = 0, most = 0; bool up = false; int worst = 0;
            for (int i = 0; i < 30 * 60; i++)
            {
                double t = i / 30.0, v = wave(t), y = FlashGuard.Luminance(g.Pass(new Light(v, v, v), 1 / 30.0));
                most = Math.Max(most, y);
                if (!up) { low = Math.Min(low, y); if (y > low + 0.1) { up = true; high = y; } }
                else { high = Math.Max(high, y); if (y < high - 0.1) { up = false; low = y; falls.Add(t); } }
                worst = Math.Max(worst, falls.Count(f => f > t - 1));
            }
            Check($"{name}: {worst} flashes a second get through", worst <= 3 && worst >= 2 && most > 0.8);
        }
    }
    static void Signals()
    {
        Light[] s = Engine.ParseSignal("{\"cmd\": \"signal\", \"colors\": [[255, 0, 0], [0, 999, 0], [0, 0, 127.5]]}");
        Check("Glimt signals are read", s != null && s[0].R == 1 && s[1].G == 1 && Math.Abs(s[2].B - 0.5) < 0.001);
        Check("anything else is ignored", new[] { "", "{}", "[]", "{\"cmd\":\"end\"}", "{\"cmd\":\"signal\"}", "{\"cmd\":\"signal\",\"colors\":[1,2,3]}", "{\"cmd\":\"signal\",\"colors\":[[1],[2],[3]]}", "{\"cmd\":\"quit\"}" }.All(j => Engine.ParseSignal(j) == null));
    }
}
