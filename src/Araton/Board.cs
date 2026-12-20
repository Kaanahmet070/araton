using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Araton
{
    public interface IBoard
    {
        /// <summary>Writes the zones. One colour means the whole keyboard.</summary>
        void Show(Rgb[] zones);
        /// <summary>Light on, and Control Center's own sleep timer out of the way while Araton draws.</summary>
        void Take();
        /// <summary>Gives the keyboard back. With keepColor the last colour stays, otherwise Control Center's returns.</summary>
        void GiveBack(bool keepColor);
    }

    public sealed class DemoBoard : IBoard
    {
        public void Show(Rgb[] zones) { }
        public void Take() { }
        public void GiveBack(bool keepColor) { }
    }

    /// <summary>The keyboard light of Clevo-built laptops, through the library that Control Center installs.
    ///
    /// The same library also drives the fans and power modes. Every value that leaves this class is built by
    /// <see cref="Packet"/>, which can only make keyboard light commands. Keep it that way.</summary>
    public sealed class Board : IBoard
    {
        public static class Packet
        {
            public const int Light = 103, Misc = 121;
            public const uint LightOn = 0xE007F001, LightOff = 0xE0003001;

            public static uint Color(int zone, Rgb c)
            {
                if (zone < 0 || zone > 2) throw new ArgumentOutOfRangeException(nameof(zone));
                return 0xF0000000u | (uint)zone << 24 | (uint)c.B << 16 | (uint)c.R << 8 | c.G;
            }
            /// <summary>Control Center's timer that turns the keyboard light off. 0 = never.</summary>
            public static uint Sleep(int seconds) =>
                seconds <= 0 ? 0x18000000u : 0x18000000u | (uint)Math.Max(5, Math.Min(3600, seconds)) << 8 | 0xFF;
        }

        /// <summary>What Control Center remembers about the keyboard light.</summary>
        public struct Stored { public Rgb[] Colors; public bool Lit; public int SleepSeconds; }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetData(int command, byte[] data, int length);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ReadSettings(int page, int offset, int length, byte[] data);
        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryEx(string file, IntPtr zero, uint flags);
        [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true)] static extern IntPtr GetProcAddress(IntPtr lib, string name);

        readonly SetData set;
        readonly ReadSettings read;

        public static string FindLibrary()
        {
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string found = new[] { "ControlCenter", @"ControlCenter\DCHU", @"ControlCenter\AppInstall" }
                .Select(f => Path.Combine(programs, f, "InsydeDCHU.dll")).FirstOrDefault(File.Exists);
            if (found != null) return found;
            try  // newer packages only leave it next to the driver
            {
                return Directory.GetDirectories(Path.Combine(Environment.SystemDirectory, @"DriverStore\FileRepository"), "acpibridge*")
                    .Select(d => Path.Combine(d, "InsydeDCHU.dll")).FirstOrDefault(File.Exists);
            }
            catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { return null; }
        }

        /// <summary>The firmware device Clevo laptops have. Without it the library has nothing to talk to.</summary>
        public static bool HasDevice()
        {
            foreach (string id in new[] { "CLV0001", "CLV0002" })
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\ACPI\" + id))
                    if (k != null) return true;
            return false;
        }

        public Board(string library)
        {
            const uint besideIt = 0x100, system32 = 0x800;  // never search the current folder or PATH
            IntPtr lib = LoadLibraryEx(library, IntPtr.Zero, besideIt | system32);
            if (lib == IntPtr.Zero) throw new Win32Exception();
            set = Get<SetData>(lib, "SetDCHU_Data");
            read = Get<ReadSettings>(lib, "ReadAppSettings");
        }
        static T Get<T>(IntPtr lib, string name) where T : Delegate
        {
            IntPtr p = GetProcAddress(lib, name);
            if (p == IntPtr.Zero) throw new EntryPointNotFoundException(name);
            return Marshal.GetDelegateForFunctionPointer<T>(p);
        }

        void Send(int command, uint value) => set(command, BitConverter.GetBytes(value), 4);

        byte[] Read(int offset, int length)
        {
            byte[] b = new byte[length];
            read(2, offset, length, b);
            return b;
        }

        public Stored ReadStored()
        {
            byte[] t = Read(36, 4);
            int seconds = t[1] * 3600 + t[2] * 60 + t[3];
            Rgb[] c = new[] { 81, 85, 89 }.Select(at => { byte[] b = Read(at, 3); return new Rgb(b[0], b[1], b[2]); }).ToArray();
            return new Stored { Colors = c, Lit = Read(84, 1)[0] != 0, SleepSeconds = t[0] == 1 && t[2] < 60 && t[3] < 60 ? seconds : 0 };
        }

        public void Show(Rgb[] zones)
        {
            for (int z = 0; z < zones.Length; z++) Send(Packet.Light, Packet.Color(z, zones[z]));
        }
        public void Take()
        {
            Send(Packet.Misc, Packet.Sleep(0));
            Send(Packet.Light, Packet.LightOn);
        }
        public void GiveBack(bool keepColor)
        {
            Stored s = ReadStored();
            if (!keepColor)
            {
                Show(s.Colors);
                if (!s.Lit) Send(Packet.Light, Packet.LightOff);
            }
            Send(Packet.Misc, Packet.Sleep(s.SleepSeconds));
        }
    }
}
