using System;
using System.Runtime.InteropServices;

namespace Araton
{
    /// <summary>Fills Inputs for the live effects. Reads levels only: no keys, no audio content, no stored pictures.</summary>
    public sealed class Sensors : IDisposable
    {
        public readonly Inputs Now = new Inputs();
        readonly bool live;
        /// <summary>The whole screen becomes one colour, for keyboards that can only show one.</summary>
        public bool OneZone = true;
        public Sensors(bool live) { this.live = live; }

        public void Update(Needs needs, double time, double dt)
        {
            if (!live)
            {
                Inputs s = Effects.Sample(time);
                Now.Sound = s.Sound; Now.Cpu = s.Cpu; Now.CpuPhase = s.CpuPhase; Now.Touch = s.Touch;
                Now.Battery = 0.7; Now.Hour = s.Hour; Now.Screen = s.Screen;
                return;
            }
            switch (needs)
            {
                case Needs.Sound: Sound(time, dt); break;
                case Needs.Cpu: Cpu(time, dt); break;
                case Needs.Touch: Touch(dt); break;
                case Needs.Battery: Battery(); break;
                case Needs.Clock: Now.Hour = DateTime.Now.TimeOfDay.TotalHours; break;
                case Needs.Screen: Screen(time, dt); break;
            }
        }

        // ---- someone is using the computer
        struct LastInput { public uint Size, Tick; }
        [DllImport("user32")] static extern bool GetLastInputInfo(ref LastInput info);
        uint lastTick;
        double hold;

        public static double IdleSeconds()
        {
            LastInput i = new LastInput { Size = 8 };
            return GetLastInputInfo(ref i) ? unchecked((uint)Environment.TickCount - i.Tick) / 1000.0 : 0;
        }
        void Touch(double dt)
        {
            LastInput i = new LastInput { Size = 8 };
            GetLastInputInfo(ref i);
            if (lastTick != 0 && i.Tick != lastTick) hold = 0.12;
            lastTick = i.Tick;
            hold -= dt;
            Now.Touch = hold > 0 ? Math.Min(1, Now.Touch + dt / 0.09) : Now.Touch * Math.Exp(-dt * 1.7);
        }

        // ---- processor
        [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        long idleBefore, totalBefore;
        double cpuAt = -9, cpuTarget;

        void Cpu(double time, double dt)
        {
            if (time - cpuAt > 0.7 && GetSystemTimes(out long idle, out long kernel, out long user))
            {
                long total = kernel + user;  // kernel time already contains idle time
                if (totalBefore != 0 && total > totalBefore) cpuTarget = Effects.Clamp(1 - (idle - idleBefore) / (double)(total - totalBefore));
                idleBefore = idle; totalBefore = total; cpuAt = time;
            }
            Now.Cpu += (cpuTarget - Now.Cpu) * (1 - Math.Exp(-dt * 1.2));
            Now.CpuPhase += dt * (0.2 + Now.Cpu);
        }

        // ---- battery
        [StructLayout(LayoutKind.Sequential)] struct Power { public byte Ac, Flag, Percent, Saver; public int Left, Full; }
        [DllImport("kernel32")] static extern bool GetSystemPowerStatus(out Power p);

        void Battery()
        {
            if (!GetSystemPowerStatus(out Power p) || p.Percent > 100) return;
            Now.Battery = p.Percent / 100.0;
            Now.Charging = p.Flag != 255 && (p.Flag & 8) != 0;
        }

        // ---- how loud it is now
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceEnumerator
        {
            void NotUsed();
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice { [PreserveSig] int Activate(ref Guid id, int context, IntPtr zero, [MarshalAs(UnmanagedType.IUnknown)] out object made); }
        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMeter { [PreserveSig] int GetPeakValue(out float peak); }
        IMeter meter;
        double meterAt = -9, loudest = 0.2;

        static void Free(object com) { if (com != null) Marshal.ReleaseComObject(com); }
        static IMeter OpenMeter()
        {
            object all = null; IDevice speaker = null;
            try
            {
                all = new DeviceEnumerator();
                if (((IDeviceEnumerator)all).GetDefaultAudioEndpoint(0, 1, out speaker) != 0) return null;
                Guid id = typeof(IMeter).GUID;
                return speaker.Activate(ref id, 1, IntPtr.Zero, out object made) == 0 ? (IMeter)made : null;
            }
            catch (Exception x) when (x is COMException || x is InvalidCastException) { return null; }
            finally { Free(speaker); Free(all); }
        }
        void Sound(double time, double dt)
        {
            if (time - meterAt > 4) { Free(meter); meter = OpenMeter(); meterAt = time; }  // the default speaker may have changed
            float v = 0;
            if (meter != null && meter.GetPeakValue(out v) != 0) v = 0;
            loudest = Math.Max(Math.Max(v, loudest * Math.Pow(0.93, dt)), 0.03);  // quiet music fills the range too
            double target = Math.Pow(v / loudest, 1.6);
            Now.Sound = target > Now.Sound ? target : Math.Max(target, Now.Sound - dt * 2.6);
        }

        // ---- the main screen, shrunk to 48 x 27 and averaged per third
        const int W = 48, H = 27;
        [StructLayout(LayoutKind.Sequential)]
        struct BitmapInfo { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important, Mask; }
        [DllImport("user32")] static extern IntPtr GetDC(IntPtr w);
        [DllImport("user32")] static extern int ReleaseDC(IntPtr w, IntPtr dc);
        [DllImport("user32")] static extern int GetSystemMetrics(int i);
        [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32")] static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo i, uint use, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32")] static extern bool StretchBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int x2, int y2, int w2, int h2, int op);
        IntPtr memory, bitmap, old, bits;
        double screenAt = -9;
        readonly byte[] pixels = new byte[W * H * 4];
        readonly Light[] seen = new Light[3];

        void Screen(double time, double dt)
        {
            if (time - screenAt > 0.1) { screenAt = time; Grab(); }
            double k = 1 - Math.Exp(-dt * 6);
            for (int i = 0; i < 3; i++) Now.Screen[i] = Light.Mix(Now.Screen[i], seen[i], k);
        }
        void Grab()
        {
            IntPtr desk = GetDC(IntPtr.Zero);
            if (desk == IntPtr.Zero) return;
            try
            {
                if (memory == IntPtr.Zero)
                {
                    memory = CreateCompatibleDC(desk);
                    BitmapInfo i = new BitmapInfo { Size = 40, Width = W, Height = -H, Planes = 1, Bits = 32 };
                    bitmap = CreateDIBSection(memory, ref i, 0, out bits, IntPtr.Zero, 0);
                    old = SelectObject(memory, bitmap);
                    SetStretchBltMode(memory, 3);
                }
                // fails on the lock screen: the last colours stay
                if (bits == IntPtr.Zero || !StretchBlt(memory, 0, 0, W, H, desk, 0, 0, GetSystemMetrics(0), GetSystemMetrics(1), 0x00CC0020)) return;
                Marshal.Copy(bits, pixels, 0, pixels.Length);
            }
            finally { ReleaseDC(IntPtr.Zero, desk); }
            for (int z = 0; z < 3; z++) seen[z] = OneZone ? Average(pixels, W, H, 0, W) : Average(pixels, W, H, z * W / 3, (z + 1) * W / 3);
        }
        /// <summary>The colour a person would name: vivid pixels count more than grey ones. BGRA in, linear light out.</summary>
        public static Light Average(byte[] bgra, int w, int h, int x0, int x1)
        {
            Light sum = Light.Off;
            double weight = 0;
            for (int y = 0; y < h; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = (y * w + x) * 4;
                    double b = bgra[i] / 255.0, g = bgra[i + 1] / 255.0, r = bgra[i + 2] / 255.0;
                    double v = 0.05 + Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
                    sum += new Light(Math.Pow(r, 2.2), Math.Pow(g, 2.2), Math.Pow(b, 2.2)) * v;
                    weight += v;
                }
            return sum * (1 / weight);
        }

        public void Dispose()
        {
            Free(meter);
            meter = null;
            if (memory == IntPtr.Zero) return;
            SelectObject(memory, old);
            DeleteObject(bitmap);
            DeleteDC(memory);
            memory = IntPtr.Zero;
        }
    }
}
