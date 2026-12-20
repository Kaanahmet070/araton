using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace Araton
{
    public sealed class EffectOptions
    {
        public double Speed { get; set; } = 1;
        public string[] Colors { get; set; }
    }

    public sealed class Settings
    {
        public string Language { get; set; } = "";         // "" = as Windows
        public bool On { get; set; } = true;
        public bool EffectMode { get; set; }
        public string[] Colors { get; set; } = { "#FF7A1A", "#FF7A1A", "#FF7A1A" };  // left, middle, right
        public string Effect { get; set; } = "blend";
        public Dictionary<string, EffectOptions> Options { get; set; } = new Dictionary<string, EffectOptions>();
        public double Brightness { get; set; } = 1;
        public string[] Saved { get; set; } = { "#FF7A1A", "#FFB36B", "#FF4F7B", "#B46CFF", "#4D7CFF", "#2FD3C9", "#7BE08A", "#FFE9D2" };
        public int IdleSeconds { get; set; }               // 0 = never turn off
        public int Zones { get; set; }                     // 0 = not asked yet, 1 or 3
        public double Curve { get; set; } = 1.8;
        public double Red { get; set; } = 1;
        public double Green { get; set; } = 1;
        public double Blue { get; set; } = 1;
        public bool TrayHintShown { get; set; }

        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Araton");
        static string FilePath => Path.Combine(Folder, "settings.json");

        public EffectOptions For(Effect e)
        {
            if (!Options.TryGetValue(e.Id, out EffectOptions o)) Options[e.Id] = o = new EffectOptions();
            if (o.Colors == null) o.Colors = e.Colors.ToArray();
            return o;
        }
        public Tone Tone() => new Tone(Curve, Red, Green, Blue);
        public Settings Copy() => FromJson(ToJson());
        public string ToJson() => new JavaScriptSerializer().Serialize(this);

        /// <summary>Accepts anything; whatever is missing or makes no sense becomes the default.</summary>
        public static Settings FromJson(string json)
        {
            Settings s = null, d = new Settings();
            try { s = new JavaScriptSerializer().Deserialize<Settings>(json); } catch (Exception) { }
            if (s == null) return d;
            double In(double v, double lo, double hi, double other) => double.IsNaN(v) ? other : Math.Max(lo, Math.Min(hi, v));
            string[] Good(string[] c) => (c ?? new string[0]).Where(x => Rgb.TryParse(x, out _)).Select(x => Rgb.Parse(x).ToString()).ToArray();

            s.Colors = Good(s.Colors);
            if (s.Colors.Length != 3) s.Colors = d.Colors;
            s.Saved = s.Saved == null ? d.Saved : Good(s.Saved).Take(24).ToArray();
            s.Effect = Effects.Get(s.Effect).Id;
            s.Brightness = In(s.Brightness, 0.05, 1, 1);
            s.Curve = In(s.Curve, 1, 2.6, d.Curve);
            s.Red = In(s.Red, 0.3, 1, 1);
            s.Green = In(s.Green, 0.3, 1, 1);
            s.Blue = In(s.Blue, 0.3, 1, 1);
            s.IdleSeconds = s.IdleSeconds <= 0 ? 0 : Math.Max(10, Math.Min(3600, s.IdleSeconds));
            if (s.Zones != 1 && s.Zones != 3) s.Zones = 0;
            if (s.Language != "tr" && s.Language != "en") s.Language = "";
            Dictionary<string, EffectOptions> known = new Dictionary<string, EffectOptions>();
            foreach (Effect e in Effects.All)
                if (s.Options != null && s.Options.TryGetValue(e.Id, out EffectOptions o) && o != null)
                {
                    o.Speed = In(o.Speed, Effects.MinSpeed, Effects.MaxSpeed, 1);
                    o.Colors = Good(o.Colors);
                    int fewest = e.MaxColors > 2 ? 1 : e.Colors.Length;
                    if (o.Colors.Length < fewest || o.Colors.Length > e.MaxColors) o.Colors = e.Colors.ToArray();
                    known[e.Id] = o;
                }
            s.Options = known;
            return s;
        }

        public static Settings Load()
        {
            for (int attempt = 0; ; attempt++)
                try { return FromJson(File.ReadAllText(FilePath)); }
                catch (Exception x) when (x is FileNotFoundException || x is DirectoryNotFoundException) { return new Settings(); }
                catch (Exception x)
                {
                    // a virus scanner or backup may hold the file for a moment
                    if (attempt < 10) { System.Threading.Thread.Sleep(100); continue; }
                    Log.Write("settings not read: " + x.Message);
                    try { File.Copy(FilePath, FilePath + ".bad", true); } catch (Exception) { }
                    return new Settings();
                }
        }
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string fresh = FilePath + ".new";
                File.WriteAllText(fresh, ToJson());
                if (File.Exists(FilePath)) File.Replace(fresh, FilePath, null); else File.Move(fresh, FilePath);
            }
            catch (Exception x) { Log.Write("settings not saved: " + x.Message); }
        }
    }

    public static class Log
    {
        static readonly object Gate = new object();
        public static void Write(string text)
        {
            lock (Gate)
                try
                {
                    Directory.CreateDirectory(Settings.Folder);
                    FileInfo f = new FileInfo(Path.Combine(Settings.Folder, "araton.log"));
                    if (f.Exists && f.Length > 200_000) f.Delete();
                    File.AppendAllText(f.FullName, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}");
                }
                catch (Exception) { }
        }
    }
}
