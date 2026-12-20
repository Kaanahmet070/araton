using System;

namespace Araton
{
    /// <summary>An amount of light per channel, 0..1 and linear: twice the number is twice the light.
    /// Colours people pick are sRGB; <see cref="Tone"/> converts between the two.</summary>
    public struct Light : IEquatable<Light>
    {
        public double R, G, B;
        public Light(double r, double g, double b) { R = r; G = g; B = b; }
        public static Light operator *(Light c, double v) => new Light(c.R * v, c.G * v, c.B * v);
        public static Light operator +(Light a, Light b) => new Light(a.R + b.R, a.G + b.G, a.B + b.B);
        public static Light Mix(Light a, Light b, double w) => a * (1 - w) + b * w;
        public static readonly Light Off = new Light();

        /// <summary>From LED values 0..255.</summary>
        public static Light Led(double r, double g, double b) => new Light(r / 255, g / 255, b / 255);

        public static Light Hue(double h, double s = 1)
        {
            double K(double n)
            {
                double k = (n + h * 6) % 6;
                if (k < 0) k += 6;
                return 1 - s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1));
            }
            return new Light(K(5), K(3), K(1));
        }
        public bool Equals(Light o) => R == o.R && G == o.G && B == o.B;
        public override bool Equals(object o) => o is Light l && Equals(l);
        public override int GetHashCode() => (R, G, B).GetHashCode();
    }

    /// <summary>A colour as people write it: #RRGGBB.</summary>
    public struct Rgb : IEquatable<Rgb>
    {
        public byte R, G, B;
        public Rgb(byte r, byte g, byte b) { R = r; G = g; B = b; }
        public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
        public static bool TryParse(string s, out Rgb c)
        {
            c = new Rgb();
            s = (s ?? "").Trim().TrimStart('#');
            if (s.Length == 3) s = string.Concat(s[0], s[0], s[1], s[1], s[2], s[2]);
            if (s.Length != 6 || !int.TryParse(s, System.Globalization.NumberStyles.AllowHexSpecifier,
                    System.Globalization.CultureInfo.InvariantCulture, out int v)) return false;
            c = new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
            return true;
        }
        public static Rgb Parse(string s) => TryParse(s, out Rgb c) ? c : throw new FormatException(s);
        public bool Equals(Rgb o) => R == o.R && G == o.G && B == o.B;
        public override bool Equals(object o) => o is Rgb c && Equals(c);
        public override int GetHashCode() => R << 16 | G << 8 | B;

        public static Rgb FromHsv(double h, double s, double v)
        {
            Light l = Light.Hue(h - Math.Floor(h), s) * v;
            return new Rgb(Byte(l.R * 255), Byte(l.G * 255), Byte(l.B * 255));
        }
        public void ToHsv(out double h, out double s, out double v)
        {
            double r = R / 255.0, g = G / 255.0, b = B / 255.0, max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
            v = max; s = max == 0 ? 0 : d / max;
            h = d == 0 ? 0 : max == r ? ((g - b) / d + 6) % 6 / 6 : max == g ? ((b - r) / d + 2) / 6 : ((r - g) / d + 4) / 6;
        }
        internal static byte Byte(double v) => (byte)Math.Max(0, Math.Min(255, Math.Round(v)));
    }

    /// <summary>How screen colours become LED values. Without the curve, every mid-tone looks washed out on LEDs.</summary>
    public sealed class Tone
    {
        public readonly double Curve, Red, Green, Blue;
        public Tone(double curve, double red, double green, double blue) { Curve = curve; Red = red; Green = green; Blue = blue; }

        public Light ToLight(Rgb c) => new Light(Math.Pow(c.R / 255.0, Curve), Math.Pow(c.G / 255.0, Curve), Math.Pow(c.B / 255.0, Curve));

        public Rgb ToScreen(Light l)
        {
            double P(double v) => Math.Pow(Math.Max(0, Math.Min(1, v)), 1 / Curve) * 255;
            return new Rgb(Rgb.Byte(P(l.R)), Rgb.Byte(P(l.G)), Rgb.Byte(P(l.B)));
        }

        /// <summary>The bytes for the LEDs. A light that is on never rounds down to nothing.</summary>
        public Rgb ToLeds(Light l)
        {
            double r = l.R * Red, g = l.G * Green, b = l.B * Blue, max = Math.Max(r, Math.Max(g, b));
            if (max > 0.0005 && max < 1 / 255.0) { double k = 1 / 255.0 / max; r *= k; g *= k; b *= k; }
            return new Rgb(Rgb.Byte(r * 255), Rgb.Byte(g * 255), Rgb.Byte(b * 255));
        }
    }
}
