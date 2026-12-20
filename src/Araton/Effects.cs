using System;
using System.Collections.Generic;
using System.Linq;

namespace Araton
{
    /// <summary>What the live effects react to. Filled by Sensors, or with sample values for the previews.</summary>
    public sealed class Inputs
    {
        public double Sound, Cpu, CpuPhase, Touch, Battery = 1, Hour = 12;
        public bool Charging;
        public Light[] Screen = new Light[3];
    }

    public enum Needs { Nothing, Sound, Cpu, Touch, Battery, Clock, Screen }

    public sealed class Effect
    {
        public string Id, NameTr, NameEn, AboutTr, AboutEn;
        public Needs Needs;
        public bool HasSpeed = true;
        /// <summary>Colours people can change; empty when the effect brings its own.</summary>
        public string[] Colors = new string[0];
        public int MaxColors;
        /// <summary>phase (seconds x speed), place (0 left, 0.5 middle, 1 right), colours, live inputs. Must be a pure function.</summary>
        public Func<double, double, Light[], Inputs, Light> At;
    }

    public static class Effects
    {
        public const double MinSpeed = 0.25, MaxSpeed = 2.5;  // no effect may flash more than 3 times a second at MaxSpeed
        const double Tau = 2 * Math.PI;

        public static double Clamp(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
        public static double Ease(double x) { x = Clamp(x); return x * x * (3 - 2 * x); }
        static double Frac(double x) => x - Math.Floor(x);
        static double Swell(double x, double sharp = 1.5) => Math.Pow(0.5 + 0.5 * Math.Cos(Tau * x), sharp);
        static double FromMiddle(double p) => Math.Abs(p - 0.5) * 2;

        static double Random(long n, int seed)
        {
            unchecked
            {
                ulong h = (ulong)n * 0x9E3779B97F4A7C15UL + (ulong)seed * 0xC2B2AE3D27D4EB4FUL;
                h = (h ^ h >> 30) * 0xBF58476D1CE4E5B9UL; h = (h ^ h >> 27) * 0x94D049BB133111EBUL; h ^= h >> 31;
                return (h >> 11) / (double)(1UL << 53);
            }
        }
        static double Noise(double x, int seed)
        {
            double i = Math.Floor(x), a = Random((long)i, seed);
            return a + (Random((long)i + 1, seed) - a) * Ease(x - i);
        }
        static Light Ramp(double x, params Light[] c)  // 0..1 over the list
        {
            x = Clamp(x) * (c.Length - 1);
            int i = Math.Min((int)x, c.Length - 2);
            return Light.Mix(c[i], c[i + 1], x - i);
        }

        static Light Blend(double t, double p, Light[] c, Inputs s)
        {
            double x = t / 4 + p * 0.5; long i = (long)Math.Floor(x);
            Light At(long n) => c[(int)((n % c.Length + c.Length) % c.Length)];
            return Light.Mix(At(i), At(i + 1), Ease((x - i) * 1.25 - 0.125));
        }
        static Light Breathe(double t, double p, Light[] c, Inputs s)
        {
            double n = Math.Floor(t / 4.8), x = t / 4.8 - n;
            double v = x < 0.46 ? Ease(x / 0.42) : 1 - Ease((x - 0.46) / 0.54);
            return c[(int)(((long)n % c.Length + c.Length) % c.Length)] * Math.Pow(0.08 + 0.92 * v, 2);
        }
        static Light Rainbow(double t, double p, Light[] c, Inputs s) => Light.Hue(Frac(t / 14 - p * 0.32));
        static Light Aurora(double t, double p, Light[] c, Inputs s)
        {
            double x = t / 5 + 40, z = p * 2, a = Noise(x + z * 0.45, 1), b = Noise(x * 0.7 + z * 0.6, 2);
            Light l = Light.Mix(Light.Mix(Light.Led(0, 255, 90), Light.Led(0, 170, 200), a), Light.Led(130, 0, 255), Ease(b * 1.5 - 0.55));
            return l * (0.22 + 0.78 * Noise(x * 1.3 + z * 0.8, 3));
        }
        static Light Ocean(double t, double p, Light[] c, Inputs s)
        {
            double v = 0.55 * Swell(p * 0.44 - t / 6, 1) + 0.45 * Swell(p * 0.62 + t / 9.5, 1);
            return Light.Mix(Light.Led(0, 12, 110), Light.Led(0, 210, 220), Math.Pow(v, 1.5));
        }
        static Light Fire(double t, double p, Light[] c, Inputs s)
        {
            int z = (int)Math.Round(p * 2);
            double v = 0.6 * Noise(t * 1.1, z + 10) + 0.4 * Noise(t * 2.2, z + 20);
            return Light.Mix(Light.Led(255, 22, 0), Light.Led(255, 105, 8), v) * (0.22 + 0.78 * v);
        }
        static Light Sunset(double t, double p, Light[] c, Inputs s) =>
            Ramp(0.5 - 0.5 * Math.Cos(Tau * (t / 26 + p * 0.12)), Light.Led(255, 120, 12), Light.Led(255, 45, 4), Light.Led(225, 8, 50), Light.Led(90, 0, 130));
        static Light Wave(double t, double p, Light[] c, Inputs s) => Light.Mix(c[1], c[0], Swell(FromMiddle(p) * 0.36 - t / 2.8));
        static Light Heart(double t, double p, Light[] c, Inputs s)
        {
            double x = Frac(t / 1.9 - FromMiddle(p) * 0.05);
            double Beat(double at) => Ease((x - at) / 0.11) * (1 - Ease((x - at - 0.11) / 0.3));
            return c[0] * (0.04 + 0.96 * Math.Max(Beat(0.04), 0.6 * Beat(0.32)));
        }
        static Light Rain(double t, double p, Light[] c, Inputs s)
        {
            double x = t / 1.7 + p * 0.74, i = Math.Floor(x), f = x - i, strong = Random((long)i, 5 + (int)Math.Round(p * 2));
            double v = strong > 0.3 ? Ease(f / 0.22) * (1 - Ease((f - 0.22) / 0.75)) * (0.35 + 0.65 * strong) : 0;
            return Light.Mix(c[1], c[0], v);
        }
        static Light Storm(double t, double p, Light[] c, Inputs s)
        {
            Light sky = Light.Mix(Light.Led(4, 6, 45), Light.Led(22, 10, 80), Noise(t / 3 + p, 31));
            double i = Math.Floor(t / 5), at = t - i * 5 - 0.5 - 2.5 * Random((long)i, 33);  // one lightning every 5 seconds: a flash and its echo
            double Flash(double a, double power) => at < a ? 0 : power * Ease((at - a) / 0.08) * Math.Exp(-(at - a) * 3.2);
            double v = Math.Max(Flash(0, 1), Flash(0.9, 0.55)) * (0.7 + 0.3 * Random((long)i, 34 + (int)Math.Round(p * 2)));
            return Light.Mix(sky, Light.Led(190, 210, 255), v);
        }
        static Light Scan(double t, double p, Light[] c, Inputs s)
        {
            double at = 0.5 - 0.5 * Math.Cos(t * 2);
            return c[0] * (0.03 + 0.97 * Math.Exp(-Math.Pow((p - at) / 0.28, 2)));
        }
        static Light Party(double t, double p, Light[] c, Inputs s)
        {
            double x = t / 0.95, i = Math.Floor(x);
            Light Pick(double n) => Light.Hue(Frac(n * 0.381966 + p * 0.3));  // golden angle: neighbours always differ clearly
            return Light.Mix(Pick(i), Pick(i + 1), Ease((x - i) * 2.5 - 1.5));
        }
        static Light Touch(double t, double p, Light[] c, Inputs s) => Light.Mix(c[1], c[0], Ease(s.Touch - FromMiddle(p) * 0.25 * (1 - s.Touch)));
        static Light Music(double t, double p, Light[] c, Inputs s)
        {
            double v = Clamp(s.Sound - FromMiddle(p) * 0.35 * (1 - s.Sound));
            return Light.Mix(c[1], c[0], v) * (0.05 + 0.95 * v);
        }
        static Light Screen(double t, double p, Light[] c, Inputs s) => s.Screen[(int)Math.Round(p * 2)];
        static Light Cpu(double t, double p, Light[] c, Inputs s)
        {
            Light l = Ramp(s.Cpu / 0.95, Light.Led(0, 70, 255), Light.Led(0, 255, 60), Light.Led(255, 130, 0), Light.Led(255, 0, 0));
            return l * (0.35 + 0.65 * Swell(s.CpuPhase - FromMiddle(p) * 0.12, 1));
        }
        static Light Battery(double t, double p, Light[] c, Inputs s)
        {
            Light l = Ramp(s.Battery, Light.Led(255, 0, 0), Light.Led(255, 60, 0), Light.Led(190, 190, 0), Light.Led(0, 255, 40));
            return l * (s.Charging ? 0.3 + 0.7 * Swell(t / 4, 1) : 1);
        }
        static readonly (double Hour, Light Sky)[] Sky = {
            (0, Light.Led(30, 0, 90)), (5.5, Light.Led(60, 0, 110)), (7, Light.Led(255, 80, 30)), (9, Light.Led(255, 190, 110)), (13, Light.Led(255, 225, 190)),
            (17, Light.Led(255, 170, 70)), (19, Light.Led(255, 60, 20)), (20.5, Light.Led(150, 0, 120)), (22, Light.Led(40, 0, 110)), (24, Light.Led(30, 0, 90)) };
        static Light Day(double t, double p, Light[] c, Inputs s)
        {
            double h = ((s.Hour + (p - 0.5) * 1.4) % 24 + 24) % 24;
            int i = 1; while (i < Sky.Length - 1 && Sky[i].Hour < h) i++;
            return Light.Mix(Sky[i - 1].Sky, Sky[i].Sky, Ease((h - Sky[i - 1].Hour) / (Sky[i].Hour - Sky[i - 1].Hour)));
        }

        public static readonly Effect[] All = {
            new Effect { Id = "blend", NameTr = "Geçiş", NameEn = "Blend", AboutTr = "Seçtiğin renkler ara tonlardan geçerek birbirine akar.", AboutEn = "Your colours melt into each other through every tone in between.",
                Colors = new[] { "#FF3D00", "#C800FF", "#0066FF" }, MaxColors = 6, At = Blend },
            new Effect { Id = "breathe", NameTr = "Nefes", NameEn = "Breath", AboutTr = "Sakin bir nefes gibi parlar ve söner. Birden fazla renk seçersen sırayla gelirler.", AboutEn = "Glows and fades like calm breathing. Pick several colours and they take turns.",
                Colors = new[] { "#00A2FF" }, MaxColors = 6, At = Breathe },
            new Effect { Id = "rainbow", NameTr = "Gökkuşağı", NameEn = "Rainbow", AboutTr = "Bütün renkler, atlamadan sırayla.", AboutEn = "Every colour in turn, with no jumps.", At = Rainbow },
            new Effect { Id = "aurora", NameTr = "Kuzey ışıkları", NameEn = "Northern lights", AboutTr = "Yeşil, turkuaz ve mor yavaşça karışır.", AboutEn = "Green, turquoise and violet slowly mix.", At = Aurora },
            new Effect { Id = "ocean", NameTr = "Okyanus", NameEn = "Ocean", AboutTr = "Koyu maviden turkuaza gidip gelir.", AboutEn = "Tides from deep blue to turquoise.", At = Ocean },
            new Effect { Id = "sunset", NameTr = "Gün batımı", NameEn = "Sunset", AboutTr = "Turuncudan kırmızıya, oradan mora iner.", AboutEn = "Sinks from orange through red into violet.", At = Sunset },
            new Effect { Id = "fire", NameTr = "Şömine", NameEn = "Fireplace", AboutTr = "Kor gibi kıpırdayan sıcak ışık.", AboutEn = "Warm light that stirs like embers.", At = Fire },
            new Effect { Id = "wave", NameTr = "Dalga", NameEn = "Wave", AboutTr = "Bir renk diğerinin içinden kabarıp çekilir.", AboutEn = "One colour swells out of the other and draws back.",
                Colors = new[] { "#00C8FF", "#001478" }, MaxColors = 2, At = Wave },
            new Effect { Id = "heart", NameTr = "Kalp atışı", NameEn = "Heartbeat", AboutTr = "Çift vuruşlu nabız.", AboutEn = "A double pulse.", Colors = new[] { "#FF0028" }, MaxColors = 1, At = Heart },
            new Effect { Id = "rain", NameTr = "Yağmur", NameEn = "Rain", AboutTr = "Rastgele düşen damlalar.", AboutEn = "Drops that fall at random.", Colors = new[] { "#8CDCFF", "#000F50" }, MaxColors = 2, At = Rain },
            new Effect { Id = "storm", NameTr = "Fırtına", NameEn = "Storm", AboutTr = "Gece mavisi gökyüzü, arada bir şimşek.", AboutEn = "A night-blue sky with lightning now and then.", At = Storm },
            new Effect { Id = "scan", NameTr = "Tarama", NameEn = "Scanner", AboutTr = "Soldan sağa gidip gelen ışık. Tek bölgeli klavyede yanıp söner.", AboutEn = "A light that sweeps left and right. Pulses on single-zone keyboards.", Colors = new[] { "#FF0000" }, MaxColors = 1, At = Scan },
            new Effect { Id = "party", NameTr = "Parti", NameEn = "Party", AboutTr = "Canlı renkler arasında tempolu geçiş.", AboutEn = "Steps between vivid colours to a beat.", At = Party },
            new Effect { Id = "touch", NameTr = "Dokunuş", NameEn = "Touch", AboutTr = "Yazdıkça ve fareyi oynattıkça parlar. Hangi tuşa bastığını okumaz.", AboutEn = "Glows as you type or move the mouse. Never reads which key.",
                Needs = Needs.Touch, HasSpeed = false, Colors = new[] { "#FF50D2", "#1E0050" }, MaxColors = 2, At = Touch },
            new Effect { Id = "music", NameTr = "Müzik", NameEn = "Music", AboutTr = "Çalan sesin şiddetini izler. Ses kaydetmez.", AboutEn = "Follows how loud the sound is. Records nothing.",
                Needs = Needs.Sound, HasSpeed = false, Colors = new[] { "#FF00A0", "#0050FF" }, MaxColors = 2, At = Music },
            new Effect { Id = "screen", NameTr = "Ekran", NameEn = "Screen", AboutTr = "Ana ekrandaki renkleri klavyeye taşır. Görüntü kaydedilmez.", AboutEn = "Brings the colours of your main screen to the keyboard. Nothing is saved.",
                Needs = Needs.Screen, HasSpeed = false, At = Screen },
            new Effect { Id = "cpu", NameTr = "İşlemci", NameEn = "Processor", AboutTr = "Boşta mavi, yük arttıkça kırmızı ve daha hızlı.", AboutEn = "Blue when idle, redder and faster under load.", Needs = Needs.Cpu, HasSpeed = false, At = Cpu },
            new Effect { Id = "battery", NameTr = "Pil", NameEn = "Battery", AboutTr = "Doluyken yeşil, azaldıkça kırmızı. Şarjda nefes alır.", AboutEn = "Green when full, red when low. Breathes while charging.", Needs = Needs.Battery, HasSpeed = false, At = Battery },
            new Effect { Id = "day", NameTr = "Günün saati", NameEn = "Time of day", AboutTr = "Şafak, gündüz, gün batımı ve gece renkleri.", AboutEn = "Dawn, daylight, sunset and night.", Needs = Needs.Clock, HasSpeed = false, At = Day },
        };
        static readonly Dictionary<string, Effect> ById = All.ToDictionary(e => e.Id);
        public static Effect Get(string id) => id != null && ById.TryGetValue(id, out Effect e) ? e : All[0];

        /// <summary>Sample inputs, so that effects which follow sound or load can show something in their preview.</summary>
        public static Inputs Sample(double t)
        {
            Inputs s = new Inputs
            {
                Sound = Math.Pow(Noise(t * 2.4, 51), 1.5) * (0.5 + 0.5 * Swell(t / 1.1, 3)), Cpu = 0.5 - 0.5 * Math.Cos(t / 1.3), CpuPhase = t * 0.5,
                Touch = Math.Exp(-Frac(t / 1.6) * 3) * (Random((long)Math.Floor(t / 1.6), 52) > 0.25 ? 1 : 0.2),
                Battery = Frac(t / 8), Hour = t * 3 % 24,
            };
            for (int i = 0; i < 3; i++) s.Screen[i] = Light.Hue(Noise(t / 2 + i * 0.4, 53), 0.4 + 0.5 * Noise(t, 54)) * (0.2 + 0.8 * Noise(t * 1.2, 55));
            return s;
        }
    }
}
