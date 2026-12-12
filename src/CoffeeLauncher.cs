// Coffee Launcher - a small, offline launcher for the VODKA compatibility layer (github.com/skuza-oss/vodka, GPL-3.0).
// "Coffee and Vodka": it compiles every shader and pipeline it can before the game starts, which can take long enough
// to go and make a coffee.
//
// What it does: lets you pick the game folder and vodka.exe (from vodka's official release, or one you built), pick a
// monitor mode (made with CRT monitors in mind) and vodka's settings, checks the PC for the usual causes of crashes
// ("Check my PC"), suggests settings for the graphics card's video memory, optionally pre-compiles every shader and
// pipeline, switches the monitor to the chosen mode, starts vodka.exe with exactly those settings, shows its log (with
// a plain-English guess when it crashes), and switches the monitor back when the game ends.
//
// What it never does (by design, check the code):
//  - no network code at all: it downloads nothing, checks for no updates, sends nothing;
//  - it never asks for administrator rights, except the two buttons on the Safety tab that say so;
//  - it changes a Windows setting only when you press a button that says so: "Use the NVIDIA card for vodka.exe"
//    writes the same per-user value as Windows Settings > Display > Graphics (no administrator rights needed);
//  - it starts only vodka.exe (with explicit arguments, no command shell; "Check my PC" runs "vodka.exe nvprofile"
//    to see whether the NVIDIA profile is set), plus taskkill.exe to stop it, netsh.exe for the optional firewall
//    rule, Notepad for the mode list and Explorer for the logs folder;
//  - it changes the monitor mode only temporarily (ChangeDisplaySettingsEx with CDS_FULLSCREEN, never saved),
//    and only to a mode Windows already offers for that monitor;
//  - it refuses to start a vodka.exe whose SHA-256 differs from the one you marked as trusted;
//  - it turns vodka's "mods" folder loader off (LARP_NO_MODS=1) unless you untick that.
//
// Build: build.cmd (C# compiler from Visual Studio 2022 or the one in Windows' .NET Framework; no downloads).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CoffeeLauncher
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "/selftest") return SelfTest.Run(args[1]);
            // /checkpc out.txt [vodka.exe] [game folder]: the "Check my PC" report as text, without the window.
            if (args.Length >= 2 && args[0] == "/checkpc") return SelfTest.CheckPc(args[1], args.Length > 2 ? args[2] : "", args.Length > 3 ? args[3] : "");
            // /shots folder [vodka.exe]: draws the setup helper's pages and every tab into PNG files, off-screen and
            // without taking the keyboard focus (for checking the layout).
            if (args.Length >= 2 && args[0] == "/shots") { MainForm.ShotDir = args[1]; MainForm.ShotVodka = args.Length > 2 ? args[2] : null; }
            // No Application.EnableVisualStyles() on purpose: plain classic Windows controls.
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }
    }

    /// <summary>key=value settings file beside the launcher.</summary>
    sealed class Ini
    {
        readonly string path;
        readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Ini(string path)
        {
            this.path = path;
            if (!File.Exists(path)) return;
            foreach (var line in File.ReadAllLines(path))
            {
                var t = line.Trim();
                if (t.Length == 0 || t.StartsWith("#") || t.StartsWith(";")) continue;
                int eq = t.IndexOf('=');
                if (eq > 0) values[t.Substring(0, eq).Trim()] = t.Substring(eq + 1).Trim();
            }
        }
        public string Get(string key, string fallback) { string v; return values.TryGetValue(key, out v) ? v : fallback; }
        public void Set(string key, string value) { values[key] = value ?? ""; }
        public void Save()
        {
            var sb = new StringBuilder("# Coffee Launcher settings (plain text; safe to edit while the launcher is closed)\r\n");
            foreach (var kv in values.OrderBy(k => k.Key)) sb.Append(kv.Key).Append('=').Append(kv.Value).Append("\r\n");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }
    }

    /// <summary>One monitor mode from monitor_modes.txt.</summary>
    sealed class MonitorMode
    {
        public string Name = "", Note = "";
        public int W, H, Hz;
        public string Size { get { return W + "x" + H; } }
        public override string ToString()
        {
            if (W == 0) return Name;
            return Hz == 0 ? string.Format("{0,-10} {1,5} x {2,-5} (game size only)", Name, W, H)
                           : string.Format("{0,-10} {1,5} x {2,-5} @ {3,3} Hz", Name, W, H, Hz);
        }

        public const string FileName = "monitor_modes.txt";
        const string DefaultText =
            "# Coffee Launcher monitor modes, one per line:   name | width | height | refresh (Hz) | note\r\n" +
            "# The launcher switches the monitor to the picked mode while you play and back afterwards.\r\n" +
            "# Windows must already offer the mode: make it once as a custom resolution (NVIDIA Control Panel >\r\n" +
            "# Change resolution > Customize, timing GTF) or with CRU. Lines starting with # are ignored.\r\n" +
            "# Refresh 0 = only set the game's size and leave the monitor as it is.\r\n" +
            "#\r\n" +
            "# Example: a 21-inch CRT (HP P1130 / Sony CPD-G520) through a DisplayPort-to-VGA adapter, GTF timings, all\r\n" +
            "# under the monitor's 130 kHz limit. Change or delete these lines for your own monitor.\r\n" +
            "2.4k GTFC | 2400 | 1800 |  60 | 112 kHz, 364 MHz pixel clock\r\n" +
            "2.3k 70Hz | 2304 | 1728 |  60 | 112 kHz, 364 MHz pixel clock\r\n" +
            "True 2.0k | 2048 | 1536 |  80 | 129 kHz, 358 MHz pixel clock\r\n" +
            "2.0k FHD+ | 1920 | 1440 |  85 | 128 kHz, 335 MHz pixel clock\r\n" +
            "1.8k GTFC | 1792 | 1344 |  90 | 127 kHz, 310 MHz pixel clock\r\n" +
            "1.6k UXGA | 1600 | 1200 | 100 | 127 kHz, 276 MHz pixel clock\r\n" +
            "1.4k GTFC | 1440 | 1080 | 110 | 127 kHz, 248 MHz pixel clock\r\n" +
            "1.3k GTFC | 1344 | 1008 | 120 | 130 kHz, 237 MHz pixel clock\r\n" +
            "1.1k GTFC | 1100 |  825 | 144 | 129 kHz, 193 MHz pixel clock\r\n" +
            "1.0k XGA  | 1024 |  768 | 150 | 126 kHz, 175 MHz pixel clock\r\n" +
            "0.9k GTFC |  920 |  690 | 170 | 129 kHz, 162 MHz pixel clock\r\n" +
            "0.8k SVGA |  800 |  600 | 170 | 113 kHz, 122 MHz pixel clock\r\n" +
            "0.64k VGA |  640 |  480 | 170 |  90 kHz, 60 MHz pixel clock\r\n" +
            "#\r\n" +
            "# Standard widescreen sizes (vodka's own list), game size only: for a laptop screen or any widescreen monitor.\r\n" +
            "4K 16:10   | 3840 | 2400 | 0 | 16:10\r\n" +
            "4K UHD     | 3840 | 2160 | 0 | 16:9\r\n" +
            "WQXGA      | 2560 | 1600 | 0 | 16:10\r\n" +
            "1440p      | 2560 | 1440 | 0 | 16:9\r\n" +
            "WUXGA      | 1920 | 1200 | 0 | 16:10\r\n" +
            "1080p      | 1920 | 1080 | 0 | 16:9\r\n" +
            "WSXGA+     | 1680 | 1050 | 0 | 16:10\r\n" +
            "936p       | 1664 |  936 | 0 | 16:9\r\n" +
            "WXGA       | 1280 |  800 | 0 | 16:10\r\n" +
            "720p       | 1280 |  720 | 0 | 16:9\r\n";

        public static List<MonitorMode> Load(string dir)
        {
            var path = Path.Combine(dir, FileName);
            var list = new List<MonitorMode> { new MonitorMode { Name = "(vodka's default size, monitor left as it is)" } };
            try
            {
                if (!File.Exists(path)) File.WriteAllText(path, DefaultText, new UTF8Encoding(false));
                foreach (var line in File.ReadAllLines(path))
                {
                    var t = line.Trim();
                    if (t.Length == 0 || t.StartsWith("#")) continue;
                    var f = t.Split('|').Select(x => x.Trim()).ToArray();
                    int w, h, hz;
                    if (f.Length < 4 || !int.TryParse(f[1], out w) || !int.TryParse(f[2], out h) || !int.TryParse(f[3], out hz)) continue;
                    if (w < 320 || h < 200 || (hz != 0 && hz < 24)) continue;
                    list.Add(new MonitorMode { Name = f[0], W = w, H = h, Hz = hz, Note = f.Length > 4 ? f[4] : "" });
                }
            }
            catch { }
            return list;
        }
    }

    /// <summary>One of vodka's settings, passed as an environment variable. Choice "auto" passes nothing.</summary>
    sealed class Opt
    {
        public readonly string Key, Label, Env, Default, Hint;
        public readonly string[] Choices;
        public ComboBox Box;
        public Opt(string key, string label, string env, string def, string hint, params string[] choices)
        { Key = key; Label = label; Env = env; Default = def; Hint = hint; Choices = choices; }
        public string Value { get { return Box != null && Box.SelectedItem != null ? (string)Box.SelectedItem : Default; } }
    }

    /// <summary>Read-only facts about this PC, plus the one per-user graphics setting Coffee writes when asked.</summary>
    static class SysInfo
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }

        [DllImport("kernel32.dll")] public static extern uint SetErrorMode(uint mode);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

        /// <summary>Whether the file starts like a Windows program ("MZ"); a damaged download does not.</summary>
        public static bool IsProgram(string path)
        {
            try
            {
                using (var s = File.OpenRead(path))
                    return s.Length > 64 && s.ReadByte() == 'M' && s.ReadByte() == 'Z';
            }
            catch { return false; }
        }

        /// <summary>The Microsoft Visual C++ runtime files vodka.exe needs, that are in neither Windows' System32
        /// folder nor vodka's own folder.</summary>
        public static List<string> MissingVcRuntime(string vodkaDir)
        {
            return new[] { "vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll" }
                .Where(f => !File.Exists(Path.Combine(Environment.SystemDirectory, f)) && (vodkaDir == null || !File.Exists(Path.Combine(vodkaDir, f))))
                .ToList();
        }
        [DllImport("kernel32.dll")] static extern bool IsProcessorFeaturePresent(int feature);
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

        public static double RamGB()
        {
            var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            return GlobalMemoryStatusEx(ref m) ? m.ullTotalPhys / 1073741824.0 : 0;
        }

        /// <summary>PF_AVX2_INSTRUCTIONS_AVAILABLE (40): vodka.exe is built for x86-64-v3, which needs AVX2.</summary>
        public static bool HasAvx2() { return IsProcessorFeaturePresent(40); }

        /// <summary>1 = on the charger, 0 = on battery, -1 = no battery (a desktop) or unknown.</summary>
        public static int OnCharger()
        {
            SYSTEM_POWER_STATUS s;
            if (!GetSystemPowerStatus(out s) || s.BatteryFlag == 255 || (s.BatteryFlag & 128) != 0) return -1;
            return s.ACLineStatus == 1 ? 1 : s.ACLineStatus == 0 ? 0 : -1;
        }

        /// <summary>Free space in GB on the drive that holds path (it need not exist yet); -1 if unknown.</summary>
        public static double FreeGB(string path)
        {
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))).AvailableFreeSpace / 1073741824.0; }
            catch { return -1; }
        }

        public sealed class Adapter { public string Name = "", Driver = "", Vendor = ""; }

        /// <summary>The graphics chips Windows has now (WMI Win32_VideoController). Only real PCI devices: virtual
        /// displays (remote desktop, VR headsets, screen capture) are left out.</summary>
        public static List<Adapter> Adapters()
        {
            var r = new List<Adapter>();
            try
            {
                using (var q = new System.Management.ManagementObjectSearcher("SELECT Name, PNPDeviceID, DriverVersion FROM Win32_VideoController"))
                using (var all = q.Get())
                    foreach (System.Management.ManagementBaseObject o in all)
                    {
                        var id = Convert.ToString(o["PNPDeviceID"]).ToUpperInvariant();
                        if (!id.StartsWith(@"PCI\")) continue;
                        r.Add(new Adapter
                        {
                            Name = Convert.ToString(o["Name"]),
                            Driver = Convert.ToString(o["DriverVersion"]),
                            Vendor = id.Contains("VEN_10DE") ? "NVIDIA" : id.Contains("VEN_1002") ? "AMD" : id.Contains("VEN_8086") ? "Intel" : "other",
                        });
                    }
            }
            catch { }
            return r;
        }

        /// <summary>Windows' driver version ("32.0.15.9200") in NVIDIA's form (592.00); 0 if it is not one.</summary>
        public static double NvidiaVersion(string windowsVersion)
        {
            var p = (windowsVersion ?? "").Split('.');
            if (p.Length != 4) return 0;
            var digits = p[2] + p[3].PadLeft(4, '0');
            int v;
            if (digits.Length < 5 || !int.TryParse(digits.Substring(digits.Length - 5), out v)) return 0;
            return v / 100.0;
        }

        /// <summary>The graphics card with the most dedicated video memory, as its driver records it in the display
        /// adapters' class key (a QWORD). Only cards Windows has now count, when that list can be read.</summary>
        public static void DetectGpu(out long bytes, out string name)
        {
            bytes = 0; name = "unknown graphics card";
            var present = new HashSet<string>(Adapters().Select(a => a.Name), StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls == null) return;
                    foreach (var sub in cls.GetSubKeyNames())
                    {
                        if (sub.Length != 4) continue;
                        try
                        {
                            using (var k = cls.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                var desc = Convert.ToString(k.GetValue("DriverDesc"));
                                if (present.Count > 0 && !present.Contains(desc)) continue;
                                object q = k.GetValue("HardwareInformation.qwMemorySize");
                                long b = q is long ? (long)q : (q is byte[] && ((byte[])q).Length >= 8 ? BitConverter.ToInt64((byte[])q, 0) : 0);
                                if (b == 0)
                                {
                                    object d = k.GetValue("HardwareInformation.MemorySize");
                                    b = d is int ? (long)(uint)(int)d : (d is byte[] && ((byte[])d).Length >= 4 ? BitConverter.ToUInt32((byte[])d, 0) : 0);
                                }
                                if (b > bytes) { bytes = b; name = desc; }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        /// <summary>Windows' page file (registry PagingFiles): "none", "managed" (Windows sizes it; drives = where),
        /// "custom" (maxMB = the largest maximum) or "unknown". The same reading as vodka's own launcher.</summary>
        public static string PageFile(out long maxMB, out List<string> drives)
        {
            maxMB = 0; drives = new List<string>();
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management"))
                {
                    if (k == null) return "unknown";
                    var entries = ((k.GetValue("PagingFiles") as string[]) ?? new string[0]).Select(e => e.Trim()).Where(e => e.Length > 0).ToList();
                    if (entries.Count == 0) return "none";
                    bool managed = false, auto = false;
                    foreach (var e in entries)
                    {
                        var parts = e.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        var sizes = parts.Skip(1).Select(p => { long v; return long.TryParse(p, out v) ? v : -1; }).Where(v => v >= 0).ToList();
                        if (e.StartsWith("?") || sizes.Count == 0 || sizes.All(v => v == 0))
                        {
                            managed = true;
                            if (e.StartsWith("?")) auto = true; else AddDrive(drives, e);
                        }
                        else maxMB = Math.Max(maxMB, sizes[sizes.Count - 1]);
                    }
                    if (!managed) return "custom";
                    if (auto) foreach (var e in (k.GetValue("ExistingPageFiles") as string[]) ?? new string[0]) AddDrive(drives, e);
                    if (drives.Count == 0) AddDrive(drives, Environment.GetEnvironmentVariable("SystemDrive") ?? "C:");
                    return "managed";
                }
            }
            catch { return "unknown"; }
        }

        static void AddDrive(List<string> drives, string entry)
        {
            var t = entry.Trim();
            if (t.StartsWith(@"\??\")) t = t.Substring(4);
            if (t.Length < 2 || !char.IsLetter(t[0]) || t[1] != ':') return;
            var d = char.ToUpperInvariant(t[0]) + ":";
            if (!drives.Contains(d)) drives.Add(d);
        }

        /// <summary>Hardware-accelerated GPU scheduling: 2 = on, 1 = off, 0 = not set.</summary>
        public static int Hags()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers"))
                {
                    var v = k == null ? null : k.GetValue("HwSchMode");
                    return v is int ? (int)v : 0;
                }
            }
            catch { return 0; }
        }

        const string GpuPrefsKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

        /// <summary>Whether Windows' per-app graphics setting for exe is "High performance".</summary>
        public static bool HighPerformanceGpu(string exe)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(GpuPrefsKey))
                {
                    var v = k == null ? null : k.GetValue(Path.GetFullPath(exe)) as string;
                    return v != null && v.Contains("GpuPreference=2");
                }
            }
            catch { return false; }
        }

        /// <summary>The same as Windows Settings > System > Display > Graphics > vodka.exe > High performance
        /// (per user, no administrator rights). Other values Windows keeps for the program stay as they are.</summary>
        public static void SetHighPerformanceGpu(string exe)
        {
            var full = Path.GetFullPath(exe);
            using (var k = Registry.CurrentUser.CreateSubKey(GpuPrefsKey))
            {
                var old = k.GetValue(full) as string ?? "";
                var keep = old.Split(';').Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("GpuPreference=", StringComparison.OrdinalIgnoreCase));
                k.SetValue(full, string.Join(";", keep.Concat(new[] { "GpuPreference=2" })) + ";", RegistryValueKind.String);
            }
        }

        public static HashSet<string> RunningNames()
        {
            var r = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses())
            {
                try { r.Add(p.ProcessName); } catch { }
                finally { p.Dispose(); }
            }
            return r;
        }
    }

    /// <summary>Settings suggested for the graphics card's video memory.</summary>
    sealed class Suggestion
    {
        public string Console = "series-s", Texture = "full", RayTracing = "hardware", UpscalerMode = "quality", Fps = "30", Summary = "", Why = "";
        public int KeptMips, BudgetMB;

        /// <summary>vodka's own advice (Series S below 11 GB, textures two levels down below 7 GB), plus a lighter
        /// step for 4 GB cards, which vodka's advice does not cover.</summary>
        public static Suggestion For(long gpuBytes)
        {
            var s = new Suggestion();
            long mb = gpuBytes / 1048576;
            double gb = gpuBytes / 1073741824.0;
            // Leave room for Windows' desktop, web browsers and overlays, which share the card.
            s.BudgetMB = mb > 1024 ? (int)((mb - 768) / 128 * 128) : 0;
            if (mb <= 0)
            {
                s.Texture = "1 level down"; s.RayTracing = "off"; s.KeptMips = 256;
                s.Why = "The video memory size could not be read, so these are safe middle settings.";
            }
            else if (gb < 5)
            {
                s.Texture = "2 levels down"; s.RayTracing = "off"; s.UpscalerMode = "performance"; s.KeptMips = 128;
                s.Why = "4 GB is less than vodka was tested with (6 to 8 GB). These are the lightest settings: textures look soft and crashes are still possible.";
            }
            else if (gb < 7)
            {
                s.Texture = "2 levels down"; s.RayTracing = "off"; s.KeptMips = 256;
                s.Why = "vodka's own advice below 7 GB: Series S with textures two levels down (stops textures staying blurry or black). Ray tracing off saves more memory.";
            }
            else if (gb < 11) s.Why = "vodka's own advice for 7 to 10 GB: the lighter Series S preset.";
            else
            {
                s.Console = "series-x"; s.Fps = "60";
                s.Why = "Plenty of video memory: the full Series X preset.";
            }
            s.Summary = string.Format("{0}, textures {1}, ray tracing {2}, upscaler {3}, {4} fps cap",
                s.Console == "series-s" ? "Series S" : "Series X", s.Texture, s.RayTracing, s.UpscalerMode, s.Fps);
            return s;
        }
    }

    /// <summary>Which output sizes a vodka.exe takes as LARP_RESOLUTION.</summary>
    static class SizeSupport
    {
        /// <summary>vodka's own sizes (crates/larp-game/src/settings.rs).</summary>
        public static readonly string[] Stock = { "3840x2400", "3840x2160", "2560x1600", "2560x1440", "1920x1200", "1920x1080", "1680x1050", "1664x936", "1280x800", "1280x720" };
        static string cacheKey;
        static readonly Dictionary<string, bool> cache = new Dictionary<string, bool>();

        /// <summary>One of vodka's own sizes, or one a patched build adds (its "WxH" text is then inside the exe;
        /// vodka's own source has no such text for any other size).</summary>
        public static bool Knows(string exe, string size)
        {
            if (Array.IndexOf(Stock, size) >= 0) return true;
            try
            {
                var fi = new FileInfo(exe);
                if (!fi.Exists) return false;
                var key = fi.FullName + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
                lock (cache)
                {
                    if (key != cacheKey) { cache.Clear(); cacheKey = key; }
                    bool known;
                    if (!cache.TryGetValue(size, out known))
                    {
                        known = Contains(File.ReadAllBytes(fi.FullName), Encoding.ASCII.GetBytes(size));
                        cache[size] = known;
                    }
                    return known;
                }
            }
            catch { return false; }
        }

        static bool Contains(byte[] hay, byte[] needle)
        {
            int n = needle.Length, last = hay.Length - n;
            byte first = needle[0];
            for (int i = 0; i <= last; i++)
            {
                if (hay[i] != first) continue;
                int j = 1;
                while (j < n && hay[i + j] == needle[j]) j++;
                if (j == n) return true;
            }
            return false;
        }

        /// <summary>What in vodka's ultrawide\uw-options.ini stops "use the main monitor's own size"; null if nothing.
        /// (The file is made on the first start with Ultrawide on, with auto_res = true and res_x/res_y empty.)</summary>
        public static string UltrawideIniProblem(string exe)
        {
            try
            {
                var path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe)), "ultrawide", "uw-options.ini");
                if (!File.Exists(path)) return null;
                string resx = null, resy = null, auto = null;
                foreach (var raw in File.ReadAllLines(path))
                {
                    var line = raw;
                    int c = line.IndexOf("//");
                    if (c >= 0) line = line.Substring(0, c);
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    var k = line.Substring(0, eq).Trim().ToLowerInvariant();
                    var v = line.Substring(eq + 1).Trim();
                    if (k == "res_x") resx = v; else if (k == "res_y") resy = v; else if (k == "auto_res") auto = v.ToLowerInvariant();
                }
                if (!string.IsNullOrEmpty(resx) || !string.IsNullOrEmpty(resy))
                    return "res_x / res_y are filled in in " + path + ", so the game uses " + resx + " x " + resy + " instead of the monitor's size. Empty both lines to use the monitor's size.";
                if (auto != null && auto != "true" && auto != "1" && auto != "yes" && auto != "on")
                    return "auto_res is off in " + path + ". Set auto_res = true so the game uses the monitor's size.";
            }
            catch { }
            return null;
        }
    }

    /// <summary>One line of the "Check my PC" report.</summary>
    sealed class CheckItem
    {
        public const int Heading = -1, Ok = 0, Note = 1, Warn = 2, Bad = 3;
        public readonly int Level;
        public readonly string Title, Text, Fix;
        public CheckItem(int level, string title, string text, string fix) { Level = level; Title = title; Text = text; Fix = fix; }
    }

    /// <summary>What "Check my PC" looks at: the launcher's current choices.</summary>
    sealed class CheckInput
    {
        public string VodkaExe = "", GameDir = "", GameExe, CacheDir = "", Console = "series-s", Texture = "full", RayTracing = "hardware", TrustedHash = "", GpuName = "";
        public bool RequireTrusted = true, NoMods = true, SwitchMode = true, RunNvProfile = true;
        public Screens.Monitor Monitor;
        public MonitorMode Mode;
        public long GpuBytes;
    }

    /// <summary>The usual causes of crashes and slow frame rates, after vodka's own launcher's "PC Setup" page,
    /// written for people who are not computer experts. Reads only; changes nothing.</summary>
    static class PcCheck
    {
        static readonly string[,] Overlays = { { "rtss", "RivaTuner Statistics Server" }, { "msiafterburner", "MSI Afterburner" } };
        static readonly string[,] Remappers =
        {
            { "ds4windows", "DS4Windows" }, { "dsx", "DSX" }, { "rewasd", "reWASD" }, { "rewasdengine", "reWASD" },
            { "x360ce", "x360ce" }, { "joytokey", "JoyToKey" }, { "antimicrox", "AntiMicroX" },
        };
        static readonly string[,] Browsers =
        {
            { "chrome", "Chrome" }, { "msedge", "Edge" }, { "firefox", "Firefox" }, { "opera", "Opera" }, { "brave", "Brave" }, { "vivaldi", "Vivaldi" },
        };
        /// <summary>vodka's own launcher asks for this NVIDIA driver or newer.</summary>
        const double MinNvidiaDriver = 572.16;
        const string PageFileHow = "Press the Windows key, type 'advanced system settings' and open it > Performance: Settings... > Advanced tab > " +
                                   "Virtual memory: Change... > tick 'Automatically manage paging file size for all drives' > OK, then restart Windows.";

        static List<string> Running(string[,] list, HashSet<string> procs)
        {
            var r = new List<string>();
            for (int i = 0; i < list.GetLength(0); i++) if (procs.Contains(list[i, 0]) && !r.Contains(list[i, 1])) r.Add(list[i, 1]);
            return r;
        }

        static int TextureRank(string t) { return t == "2 levels down" ? 2 : t == "1 level down" ? 1 : 0; }

        public static List<CheckItem> Run(CheckInput c, out bool gpuFixAvailable)
        {
            gpuFixAvailable = false;
            var r = new List<CheckItem>();
            Action<string> head = t => r.Add(new CheckItem(CheckItem.Heading, t, "", null));
            Action<int, string, string, string> add = (l, t, x, f) => r.Add(new CheckItem(l, t, x, f));
            const int OK = CheckItem.Ok, NOTE = CheckItem.Note, WARN = CheckItem.Warn, BAD = CheckItem.Bad;

            // ---- files ----
            head("Files");
            bool haveVodka = c.VodkaExe.Length > 0 && File.Exists(c.VodkaExe);
            bool trusted = false;
            if (!haveVodka)
                add(BAD, "vodka.exe", "Not picked yet, or the file is gone.", "Get vodka (README.txt, step 1), then pick vodka.exe in the Setup helper or on the Play tab.");
            else if (!SysInfo.IsProgram(c.VodkaExe))
            {
                add(BAD, "vodka.exe", "This file is not a Windows program, so the download is probably damaged or incomplete: " + c.VodkaExe,
                    "Download vodka-win64.zip again, check its fingerprint (README.txt, step 1) and unzip it again.");
                haveVodka = false;
            }
            else
            {
                var vdir = Path.GetDirectoryName(Path.GetFullPath(c.VodkaExe));
                string hash = "";
                try { hash = MainForm.Sha256(c.VodkaExe); } catch { }
                trusted = hash.Length > 0 && string.Equals(hash, c.TrustedHash, StringComparison.OrdinalIgnoreCase);
                if (trusted) add(OK, "vodka.exe", "Found and marked as trusted: " + c.VodkaExe, null);
                else if (c.RequireTrusted)
                    add(WARN, "vodka.exe", "Found, but not marked as trusted yet, so Coffee will not start it: " + c.VodkaExe,
                        "If it came from the official vodka release page or you built it yourself, press 'Trust the current vodka.exe' on the Safety tab.");
                else add(NOTE, "vodka.exe", "Found (the trust check is turned off on the Safety tab): " + c.VodkaExe, null);

                if (vdir.IndexOf("Program Files", StringComparison.OrdinalIgnoreCase) >= 0)
                    add(WARN, "vodka's folder", "vodka is inside Program Files, where programs may not write files. vodka writes its settings next to vodka.exe.",
                        "Move the whole vodka folder somewhere else, for example C:\\Games\\vodka (then pick vodka.exe again).");
                if (c.GameDir.Length > 0 && Directory.Exists(c.GameDir) &&
                    (vdir + "\\").StartsWith(Path.GetFullPath(c.GameDir).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    add(WARN, "vodka's folder", "vodka is inside the game folder. vodka's authors ask for a folder outside it.",
                        "Move the whole vodka folder out of the game folder (then pick vodka.exe again).");

                var core = Path.Combine(vdir, "D3D12", "D3D12Core.dll");
                if (!File.Exists(core))
                    add(BAD, "DirectX 12 runtime", "D3D12\\D3D12Core.dll is missing next to vodka.exe. vodka cannot start without this Microsoft file.",
                        "Run vodka's runtime script once (README.txt, step 2).");
                else
                {
                    var sig = MainForm.Signer(core);
                    bool ms = sig.StartsWith("(signed:") && sig.Contains("Microsoft");
                    add(ms ? OK : BAD, "DirectX 12 runtime", "D3D12\\D3D12Core.dll " + sig, ms ? null : "Delete the D3D12 folder next to vodka.exe and run vodka's runtime script again.");
                }

                var shaders = Path.Combine(vdir, "shader-replace");
                int nShaders = Directory.Exists(shaders) ? Directory.GetFiles(shaders).Length : 0;
                if (nShaders == 0)
                    add(BAD, "Shader files", "The shader-replace folder next to vodka.exe is missing or empty.",
                        "Unzip the whole vodka download into one folder, shader-replace folder included.");
                else add(OK, "Shader files", nShaders + " files in the shader-replace folder.", null);

                if (Directory.Exists(Path.Combine(vdir, "dlss"))) add(OK, "DLSS", "The dlss folder is there, so the 'auto' upscaler uses NVIDIA DLSS.", null);
                else add(NOTE, "DLSS", "There is no dlss folder next to vodka.exe, so the 'auto' upscaler uses AMD FSR instead. DLSS usually looks better on NVIDIA cards.",
                         "Run vodka's runtime script with DLSS (README.txt, step 2).");

                var mods = Path.Combine(vdir, "mods");
                if (Directory.Exists(mods) && Directory.GetFiles(mods).Length > 0)
                    add(c.NoMods ? NOTE : WARN, "Mods folder",
                        c.NoMods ? "There are files in vodka's mods folder, but Coffee keeps vodka's mod loader turned off."
                                 : "There are files in vodka's mods folder and they WILL be loaded. Mods can do anything on your PC.",
                        c.NoMods ? null : "Only keep mods you trust, or tick the mods option on the Safety tab.");
            }

            if (c.GameExe == null)
                add(BAD, "Game", MainForm.GameExeName + " was not found in the game folder or one folder below it" + (c.GameDir.Length > 0 ? " (" + c.GameDir + ")." : "."),
                    "Pick the folder of your own copy of the game in the Setup helper or on the Play tab.");
            else
            {
                var gdir = Path.GetDirectoryName(c.GameExe);
                var missing = new[] { "appdata0.rpf", @"data\ttdb\graphics\ttdb_graphics.ttpf" }.Where(f => !File.Exists(Path.Combine(gdir, f))).ToList();
                if (missing.Count == 0) add(OK, "Game", "Found, with the files it checks at start: " + c.GameExe, null);
                else add(BAD, "Game", "Found, but these files are missing next to it: " + string.Join(", ", missing) + ".", "The copy of the game is incomplete: copy the game files again.");
            }

            // ---- this computer ----
            head("This computer");
            if (!Environment.Is64BitOperatingSystem) add(BAD, "Windows", "This is 32-bit Windows. vodka needs 64-bit Windows 10 or 11.", null);
            bool avx2 = SysInfo.HasAvx2();
            add(avx2 ? OK : WARN, "Processor", avx2 ? "Has AVX2, which vodka needs."
                : "Windows says this processor has no AVX2. vodka needs it (most processors from 2015 or later have it); without it vodka.exe closes at once.", null);

            double ram = SysInfo.RamGB();
            if (ram > 0)
                add(ram < 15 ? WARN : OK, "Memory (RAM)", string.Format("{0:0} GB.", ram) + (ram < 15 ? " The game needs 16 GB or more." : ""),
                    ram < 15 ? "Close every other program while playing, and keep the page file on 'System managed'." : null);

            long maxMB; List<string> pfDrives;
            var pf = SysInfo.PageFile(out maxMB, out pfDrives);
            long wantedMB = Math.Max(36L * 1024 - (long)(ram * 1024), 16L * 1024);
            if (pf == "managed")
            {
                double best = pfDrives.Select(d => SysInfo.FreeGB(d + "\\")).DefaultIfEmpty(-1).Max();
                if (best >= 0 && best < 20)
                    add(WARN, "Page file", string.Format("Windows manages its size, but only {0:0.0} GB is free on {1}. Windows needs about 20 GB free there to grow it, or the game can crash with 'os error 1455'.",
                        best, string.Join("/", pfDrives)), "Free up space on that drive.");
                else add(OK, "Page file", "Windows manages its size (the best setting).", null);
            }
            else if (pf == "custom")
            {
                if (maxMB >= wantedMB) add(OK, "Page file", string.Format("Set by hand, up to {0:0} GB: big enough.", maxMB / 1024.0), null);
                else add(BAD, "Page file", string.Format("Set by hand and small (up to {0:0} GB). The game and the shader compiler can crash when Windows runs out of memory.", maxMB / 1024.0), PageFileHow);
            }
            else if (pf == "none") add(BAD, "Page file", "Turned off. The game needs one: crashes with 'os error 1455' are likely.", PageFileHow);
            else add(NOTE, "Page file", "Could not be read.", null);

            var vc = SysInfo.MissingVcRuntime(haveVodka ? Path.GetDirectoryName(Path.GetFullPath(c.VodkaExe)) : null);
            if (vc.Count == 0) add(OK, "Visual C++ runtime", "Microsoft's Visual C++ runtime, which vodka.exe needs, is installed.", null);
            else add(BAD, "Visual C++ runtime", "Missing: " + string.Join(", ", vc) + ". vodka.exe cannot start without Microsoft's Visual C++ runtime.",
                     "Install the 'Visual C++ Redistributable' for x64 from Microsoft (search for 'latest Visual C++ Redistributable downloads'; the file is VC_redist.x64.exe).");

            int ac = SysInfo.OnCharger();
            if (ac == 0) add(WARN, "Power", "This laptop is running on battery. On battery the graphics card runs much slower, so the game stutters.", "Plug in the charger before playing.");
            else if (ac == 1) add(OK, "Power", "Plugged in.", null);

            var cache = c.CacheDir.Length > 0 ? c.CacheDir : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "larp", "cache");
            double free = SysInfo.FreeGB(cache);
            if (free >= 0)
                add(free < 20 ? WARN : OK, "Disk space", string.Format("{0:0} GB free on the drive of vodka's shader cache ({1}).", free, cache) + (free < 20 ? " Keep at least 20 GB free there." : ""),
                    free < 20 ? "Free up space, or pick a cache folder on another drive (Play tab)." : null);

            // ---- graphics card ----
            head("Graphics card");
            var adapters = SysInfo.Adapters();
            var nv = adapters.FirstOrDefault(a => a.Vendor == "NVIDIA");
            double gb = c.GpuBytes / 1073741824.0;
            string mem = c.GpuBytes > 0 ? string.Format("{0:0.0} GB of video memory", gb) : "video memory size unknown";
            if (nv == null)
            {
                bool amd = adapters.Any(a => a.Vendor == "AMD");
                add(BAD, "Graphics card", (adapters.Count > 0 ? string.Join(", ", adapters.Select(a => a.Name)) : c.GpuName) +
                    ". vodka is made and tested for NVIDIA RTX cards only" + (amd ? "; AMD cards often crash in their shader compiler." : "."), null);
            }
            else if (nv.Name.IndexOf("RTX", StringComparison.OrdinalIgnoreCase) < 0)
                add(WARN, "Graphics card", nv.Name + ", " + mem + ". vodka needs an NVIDIA RTX card (the game uses ray tracing hardware), so this one may not work.", null);
            else add(OK, "Graphics card", nv.Name + ", " + mem + ".", null);

            var sug = Suggestion.For(c.GpuBytes);
            bool fits = (c.Console == sug.Console || c.Console == "series-s") && TextureRank(c.Texture) >= TextureRank(sug.Texture) &&
                        (sug.RayTracing == "hardware" || c.RayTracing == "off");
            add(fits ? OK : WARN, "Settings for your video memory",
                (fits ? "Your settings fit the suggestion for this card (" : "Suggested for this card: ") + sug.Summary + (fits ? ")." : ". ") + (fits ? "" : sug.Why),
                fits ? null : "Press 'Use the suggested settings' on the Graphics tab.");

            if (nv != null)
            {
                double v = SysInfo.NvidiaVersion(nv.Driver);
                if (v > 0)
                    add(v >= MinNvidiaDriver ? OK : WARN, "NVIDIA driver", string.Format("Version {0:0.00}.", v) +
                        (v >= MinNvidiaDriver ? "" : string.Format(" Older than {0:0.00}: an update gives fewer driver crashes (and DLSS frame generation).", MinNvidiaDriver)),
                        v >= MinNvidiaDriver ? null : "Install the newest driver from nvidia.com/drivers or the NVIDIA app.");

                if (adapters.Count >= 2 && haveVodka)
                {
                    if (SysInfo.HighPerformanceGpu(c.VodkaExe)) add(OK, "Graphics chip for vodka.exe", "Windows runs vodka.exe on the 'High performance' chip (the NVIDIA card).", null);
                    else
                    {
                        gpuFixAvailable = true;
                        add(WARN, "Graphics chip for vodka.exe", "This PC has more than one graphics chip (" + string.Join(" and ", adapters.Select(a => a.Name)) +
                            "). Windows may run the game on the weaker built-in one, which is very slow or crashes with error 0xC0000409.",
                            "Press 'Use the NVIDIA card for vodka.exe' (no administrator rights needed). It is the same as Windows Settings > System > Display > Graphics > vodka.exe > High performance.");
                    }
                }

                int hags = SysInfo.Hags();
                add(hags == 2 ? OK : NOTE, "GPU scheduling", hags == 2 ? "Hardware-accelerated GPU scheduling is on."
                    : "Hardware-accelerated GPU scheduling is off. It only matters if you want frame generation.",
                    hags == 2 ? null : "For frame generation: Windows Settings > System > Display > Graphics > (Advanced or 'Change default') graphics settings > " +
                                       "turn on Hardware-accelerated GPU scheduling, then restart Windows.");

                if (haveVodka && c.RunNvProfile)
                {
                    if (!trusted && c.RequireTrusted) add(NOTE, "NVIDIA shader-heap profile", "Not checked yet: trust vodka.exe first (Safety tab).", null);
                    else
                    {
                        int code = MainForm.RunQuiet(c.VodkaExe, "nvprofile", 20000);
                        if (code == 0) add(OK, "NVIDIA shader-heap profile", "Set for this vodka.exe (fewer driver resets, error 0x887A0005).", null);
                        else if (code == 2)
                            add(WARN, "NVIDIA shader-heap profile", "Not set: the driver keeps its small default shader memory (512 MB), and cards with 8 GB or less can hit driver resets (error 0x887A0005).",
                                "Press 'Apply NVIDIA shader-heap profile' on the Safety tab (Windows asks for administrator approval). Do it again if you move vodka.exe.");
                        else if (code != 3) add(NOTE, "NVIDIA shader-heap profile", "Could not be checked (vodka.exe nvprofile ended with code " + code + ").", null);
                    }
                }
            }

            // ---- other programs ----
            head("Other programs");
            var procs = SysInfo.RunningNames();
            var ov = Running(Overlays, procs);
            add(ov.Count == 0 ? OK : NOTE, "Overlays", ov.Count == 0 ? "None of the known troublemakers are running."
                : string.Join(", ", ov) + " is running. Its overlay can cost frames or crash frame generation.", ov.Count == 0 ? null : "Close it if you have problems.");
            var rm = Running(Remappers, procs);
            add(rm.Count == 0 ? OK : WARN, "Controller remappers", rm.Count == 0 ? "None running."
                : string.Join(", ", rm) + " is running. It can swap buttons or send each press twice; vodka reads Xbox and PlayStation controllers by itself.",
                rm.Count == 0 ? null : "Close it while playing.");
            var br = Running(Browsers, procs);
            if (br.Count > 0 && c.GpuBytes > 0 && gb < 9)
                add(NOTE, "Web browsers", string.Join(", ", br) + " is open. Browsers use video memory too, which a card with 8 GB or less needs for the game.", "Close the browser while playing.");

            // ---- monitor ----
            var m = c.Mode;
            if (m != null && m.W > 0)
            {
                head("Monitor");
                var mon = c.Monitor;
                bool switching = c.SwitchMode && m.Hz > 0 && mon != null;
                if (switching)
                {
                    int hz;
                    if (Screens.Has(mon.Device, m.W, m.H, m.Hz, out hz)) add(OK, "Monitor mode", string.Format("Windows offers {0} x {1} @ {2} Hz on {3}.", m.W, m.H, hz, mon.Name), null);
                    else add(BAD, "Monitor mode", string.Format("Windows does not offer {0} x {1} @ {2} Hz on {3} yet.", m.W, m.H, m.Hz, mon.Name),
                             "Make it once as a custom resolution (README.txt, 'CRT and custom monitor modes'), then press Refresh on the Display tab.");
                    if (!mon.Primary)
                        add(WARN, "Main display", "The game opens on the main display, and that is not the monitor you picked.",
                            "Press Windows key + P and pick 'Second screen only', or make it the main display in Windows Settings > System > Display.");
                }
                if (haveVodka)
                {
                    if (SizeSupport.Knows(c.VodkaExe, m.Size)) add(OK, "Game size", "This vodka.exe knows " + m.Size + ".", null);
                    else if (switching)
                    {
                        add(NOTE, "Game size", "This vodka.exe has no " + m.Size + " in its list, so Coffee turns on vodka's Ultrawide mode, which runs the game at the main monitor's own size (not yet tested at 4:3).", null);
                        var problem = SizeSupport.UltrawideIniProblem(c.VodkaExe);
                        if (problem != null) add(WARN, "Ultrawide options", problem, null);
                    }
                    else add(WARN, "Game size", "This vodka.exe has no " + m.Size + " in its list, so the game will use vodka's default size.",
                             "Tick 'Switch the monitor to this mode' on the Display tab (Coffee then uses vodka's Ultrawide mode), or pick another size.");
                }
            }
            return r;
        }

        public static string Format(List<CheckItem> items)
        {
            var sb = new StringBuilder();
            int bad = items.Count(i => i.Level == CheckItem.Bad), warn = items.Count(i => i.Level == CheckItem.Warn);
            sb.AppendLine("Coffee Launcher - Check my PC, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            sb.AppendLine(bad == 0 && warn == 0 ? "Everything looks fine."
                : string.Format("{0} problem(s) and {1} warning(s). Fix the PROBLEM lines first; each one says how.", bad, warn));
            foreach (var i in items)
            {
                if (i.Level == CheckItem.Heading) { sb.AppendLine(); sb.AppendLine("== " + i.Title + " =="); continue; }
                var tag = i.Level == CheckItem.Ok ? "OK       " : i.Level == CheckItem.Note ? "NOTE     " : i.Level == CheckItem.Warn ? "WARNING  " : "PROBLEM  ";
                sb.AppendLine(tag + i.Title + ": " + i.Text);
                if (!string.IsNullOrEmpty(i.Fix)) sb.AppendLine("         How to fix: " + i.Fix);
            }
            return sb.ToString();
        }
    }

    /// <summary>Plain-English guesses at why vodka.exe stopped, after vodka's own launcher's list.</summary>
    static class CrashHelp
    {
        public static string Explain(string step, int code, string tail, string console, string upscalerMode)
        {
            uint hex = unchecked((uint)code);
            var t = (tail ?? "").ToLowerInvariant();
            bool brewing = step == "prepare-shaders";
            if (t.Contains("os error 1455") || t.Contains("paging file is too small") || t.Contains("llvm error: out of memory"))
                return "Windows ran out of memory (error 1455): the page file is too small, or its drive is too full. Set the page file to " +
                       "'System managed', keep at least 20 GB free on that drive, close other programs and restart Windows. 'Check my PC' shows how.";
            if (t.Contains("panicked at") || code == 101)
                return "vodka stopped on an internal error of its own (a bug in vodka, not a problem with your PC). Try again; if it keeps " +
                       "happening, get the newest vodka and report it to vodka's authors with the newest file from Coffee's logs folder.";
            if (hex == 0x887A0005 || hex == 0x887A0006 || t.Contains("0x887a0005") || t.Contains("0x887a0006") || t.Contains("device_removed") || t.Contains("device removed"))
                return "The graphics driver reset (error 0x887A0005, 'device removed'). Press 'Apply NVIDIA shader-heap profile' on the Safety tab, " +
                       "use the suggested settings on the Graphics tab, and close web browsers and overlays. On a laptop, plug in the charger.";
            switch (hex)
            {
                case 0xC0000005:
                    return brewing
                        ? "Brewing crashed (error 0xC0000005). Press 'Brew now' again: finished shaders are kept, so it carries on where it stopped. " +
                          "If it keeps crashing, update the NVIDIA driver, set the page file to 'System managed' and close other programs."
                        : "vodka crashed (error 0xC0000005, a memory access error). Turn frame generation off, close overlays (RivaTuner, Afterburner), " +
                          "set the page file to 'System managed', and take out any mods.";
                case 0xC0000409:
                    return "vodka stopped with error 0xC0000409. This usually means the graphics card ran out of video memory, the game ran on the " +
                           "wrong graphics chip (laptops), or Windows ran out of memory. Run 'Check my PC', press 'Use the NVIDIA card for vodka.exe' " +
                           "if it is offered, use the suggested settings on the Graphics tab, and set the page file to 'System managed'.";
                case 0x80000003:
                    if (console == "series-s" && upscalerMode == "native")
                        return "The game stopped (error 0x80000003) because the Series S preset cannot use the 'native' upscaler mode. " +
                               "Pick 'quality' or 'performance' on the Graphics tab.";
                    return "The game stopped on one of its own checks (error 0x80000003), usually because game files are missing or damaged. " +
                           "'Check my PC' looks for the files it needs; if those are there, copy the game files again.";
                case 0xE06D7363:
                    return "The game or a graphics component (the driver, frame generation) stopped with an error (0xE06D7363). " +
                           "Turn frame generation off and update the NVIDIA driver.";
                case 78:
                    return "Your graphics card does not support DirectX 12 ray tracing (DXR), which the game needs: an NVIDIA RTX 20 series card or newer.";
                case 0xC0000135:
                    return "vodka.exe could not start because a file it needs is missing (error 0xC0000135). Usually that is Microsoft's Visual C++ " +
                           "runtime: install the 'Visual C++ Redistributable' for x64 (VC_redist.x64.exe) from Microsoft. 'Check my PC' shows what is missing.";
                case 0xC000007B:
                    return "vodka.exe could not start because one of its files is damaged or the wrong kind (error 0xC000007B). Unzip vodka again " +
                           "into an empty folder, run its runtime script again, and reinstall the x64 Visual C++ Redistributable.";
            }
            return string.Format("vodka.exe stopped with code {0} (0x{1:X8}). The last lines in the Log tab usually say why; 'Check my PC' looks for the usual causes.", code, hex);
        }
    }

    /// <summary>Monitors and their modes (user32 display functions).</summary>
    static class Screens
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields;
            public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplayDevices(string device, uint devNum, ref DISPLAY_DEVICE dd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string device, int modeNum, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE dm, IntPtr hwnd, uint flags, IntPtr param);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "ChangeDisplaySettingsExW", ExactSpelling = true)]
        static extern int ChangeDisplaySettingsExNull(string device, IntPtr dm, IntPtr hwnd, uint flags, IntPtr param);

        const int ENUM_CURRENT_SETTINGS = -1;
        const int DM_PELSWIDTH = 0x80000, DM_PELSHEIGHT = 0x100000, DM_DISPLAYFREQUENCY = 0x400000;
        public const uint CDS_TEST = 0x2, CDS_FULLSCREEN = 0x4;

        public sealed class Monitor
        {
            public string Device = "", Name = "";
            public bool Primary;
            public int W, H, Hz;
            public override string ToString()
            {
                return string.Format("{0}: {1}{2}  (now {3} x {4} @ {5} Hz)", Device.Replace(@"\\.\", ""), Name, Primary ? ", main display" : "", W, H, Hz);
            }
        }

        static DEVMODE NewMode() { var dm = new DEVMODE(); dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)); return dm; }

        public static int DevModeSize { get { return Marshal.SizeOf(typeof(DEVMODE)); } }

        public static List<Monitor> List()
        {
            var r = new List<Monitor>();
            for (uint i = 0; i < 32; i++)
            {
                var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
                if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                if ((dd.StateFlags & 0x1) == 0) continue; // not part of the desktop
                var m = new Monitor { Device = dd.DeviceName, Primary = (dd.StateFlags & 0x4) != 0, Name = dd.DeviceString };
                var mon = new DISPLAY_DEVICE { cb = dd.cb };
                if (EnumDisplayDevices(dd.DeviceName, 0, ref mon, 0) && !string.IsNullOrEmpty(mon.DeviceString)) m.Name = mon.DeviceString;
                Current(dd.DeviceName, out m.W, out m.H, out m.Hz);
                r.Add(m);
            }
            return r;
        }

        public static bool Current(string device, out int w, out int h, out int hz)
        {
            var dm = NewMode();
            bool ok = EnumDisplaySettings(device, ENUM_CURRENT_SETTINGS, ref dm);
            w = ok ? dm.dmPelsWidth : 0; h = ok ? dm.dmPelsHeight : 0; hz = ok ? dm.dmDisplayFrequency : 0;
            return ok;
        }

        public static int CountModes(string device)
        {
            int n = 0;
            for (int i = 0; i < 20000; i++) { var dm = NewMode(); if (!EnumDisplaySettings(device, i, ref dm)) break; n++; }
            return n;
        }

        /// <summary>Whether Windows offers w x h at hz (1 Hz either way allowed) on the display; foundHz is the closest.</summary>
        public static bool Has(string device, int w, int h, int hz, out int foundHz)
        {
            foundHz = 0;
            for (int i = 0; i < 20000; i++)
            {
                var dm = NewMode();
                if (!EnumDisplaySettings(device, i, ref dm)) break;
                if (dm.dmPelsWidth != w || dm.dmPelsHeight != h) continue;
                int d = Math.Abs(dm.dmDisplayFrequency - hz);
                if (d <= 1 && (foundHz == 0 || d < Math.Abs(foundHz - hz))) foundHz = dm.dmDisplayFrequency;
            }
            return foundHz != 0;
        }

        /// <summary>Switches (or with CDS_TEST only tests) the display's mode. 0 = done.</summary>
        public static int Set(string device, int w, int h, int hz, uint flags)
        {
            var dm = NewMode();
            if (!EnumDisplaySettings(device, ENUM_CURRENT_SETTINGS, ref dm)) return -1;
            dm.dmPelsWidth = w; dm.dmPelsHeight = h; dm.dmDisplayFrequency = hz;
            dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY;
            return ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, flags, IntPtr.Zero);
        }

        /// <summary>Back to the mode saved in Windows' settings (undoes a CDS_FULLSCREEN switch).</summary>
        public static int Restore(string device) { return ChangeDisplaySettingsExNull(device, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero); }

        public static string Explain(int code)
        {
            switch (code)
            {
                case 0: return "done";
                case 1: return "Windows wants a restart for it";
                case -1: return "the display driver refused the mode";
                case -2: return "the mode is not supported";
                case -3: return "could not write the settings";
                case -4: return "bad flags";
                case -5: return "bad parameter";
                case -6: return "not possible with this display layout";
                default: return "code " + code;
            }
        }
    }

    /// <summary>/selftest out.txt: lists monitors and modes, tests (CDS_TEST, nothing changes) the current mode.</summary>
    static class SelfTest
    {
        public static int Run(string outFile)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Coffee Launcher self test " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("DEVMODE size " + Screens.DevModeSize + " (expected 220)");
            var modes = MonitorMode.Load(AppDomain.CurrentDomain.BaseDirectory);
            sb.AppendLine("monitor_modes.txt: " + (modes.Count - 1) + " modes");
            var exeBeside = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "vodka.exe");
            foreach (var m in modes.Skip(1)) sb.AppendLine("  " + m + "   size known to the vodka.exe beside this launcher: " + SizeSupport.Knows(exeBeside, m.Size));
            foreach (var s in Screens.List())
            {
                sb.AppendLine("monitor " + s + ", " + Screens.CountModes(s.Device) + " modes listed by Windows");
                sb.AppendLine("  CDS_TEST of the current mode: " + Screens.Explain(Screens.Set(s.Device, s.W, s.H, s.Hz, Screens.CDS_TEST)));
                foreach (var m in modes.Skip(1)) { int hz; sb.AppendLine("  has " + m.Size + "@" + m.Hz + ": " + (Screens.Has(s.Device, m.W, m.H, m.Hz, out hz) ? "yes (" + hz + " Hz)" : "no")); }
            }
            File.WriteAllText(outFile, sb.ToString());
            return 0;
        }

        /// <summary>/checkpc: the "Check my PC" report for the primary monitor and the 1344 x 1008 example mode,
        /// with the trust check off, plus the suggestions per card size and sample crash explanations.</summary>
        public static int CheckPc(string outFile, string exe, string gameDir)
        {
            long bytes; string name;
            SysInfo.DetectGpu(out bytes, out name);
            var c = new CheckInput { VodkaExe = exe, GameDir = gameDir, RequireTrusted = false, GpuBytes = bytes, GpuName = name };
            c.GameExe = MainForm.FindGameExeIn(gameDir);
            c.Monitor = Screens.List().FirstOrDefault(m => m.Primary);
            c.Mode = MonitorMode.Load(AppDomain.CurrentDomain.BaseDirectory).FirstOrDefault(m => m.W == 1344 && m.H == 1008);
            bool fix;
            var items = PcCheck.Run(c, out fix);
            var sb = new StringBuilder(PcCheck.Format(items));
            sb.AppendLine().AppendLine("Detected: " + name + ", " + bytes + " bytes. GPU fix button enabled: " + fix);
            if (exe.Length > 0)
                sb.AppendLine("Size test: knows 1344x1008 = " + SizeSupport.Knows(exe, "1344x1008") + ", knows 1920x1080 = " + SizeSupport.Knows(exe, "1920x1080") +
                              ", knows 640x480 = " + SizeSupport.Knows(exe, "640x480") + "; Ultrawide ini: " + (SizeSupport.UltrawideIniProblem(exe) ?? "no problem"));
            foreach (var gb in new[] { 0, 4, 6, 8, 10, 12, 16, 24 })
            {
                var s = Suggestion.For((long)gb << 30);
                sb.AppendLine(string.Format("  {0,2} GB -> {1} | budget {2} MB, kept mips {3} | {4}", gb, s.Summary, s.BudgetMB, s.KeptMips, s.Why));
            }
            sb.AppendLine("Crash help samples:");
            foreach (var code in new[] { unchecked((int)0xC0000409), unchecked((int)0xC0000005), unchecked((int)0x887A0005), unchecked((int)0x80000003), unchecked((int)0xE06D7363), 78, 101, 5 })
                sb.AppendLine("  run 0x" + unchecked((uint)code).ToString("X8") + ": " + CrashHelp.Explain("run", code, "", "series-s", "quality"));
            sb.AppendLine("  brew 0xC0000005: " + CrashHelp.Explain("prepare-shaders", unchecked((int)0xC0000005), "", "series-s", "quality"));
            sb.AppendLine("  run 0x80000003 native: " + CrashHelp.Explain("run", unchecked((int)0x80000003), "", "series-s", "native"));
            sb.AppendLine("  text 1455: " + CrashHelp.Explain("run", 1, "Error: os error 1455", "series-s", "quality"));
            sb.AppendLine("  text panic: " + CrashHelp.Explain("run", unchecked((int)0xC0000409), "thread 'main' panicked at src/x.rs", "series-s", "quality"));
            File.WriteAllText(outFile, sb.ToString());
            return 0;
        }
    }

    /// <summary>A form that, when Quiet, appears without taking the keyboard focus.</summary>
    sealed class QuietForm : Form
    {
        public bool Quiet;
        protected override bool ShowWithoutActivation { get { return Quiet; } }
    }

    sealed class MainForm : Form
    {
        public const string GameExeName = "game_scarlett_master.exe";
        internal static string ShotDir, ShotVodka;
        protected override bool ShowWithoutActivation { get { return ShotDir != null; } }
        TabControl tabs;

        static readonly string[] DrawScale = { "20%", "30%", "40%", "50%", "60%", "70%", "80%", "90%", "100%", "125%", "150%" };
        static readonly string[] Density = { "0%", "10%", "25%", "40%", "50%", "65%", "75%", "85%", "100%", "125%", "150%" };
        static readonly string[] Sharpen = { "off", "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8", "0.9", "1" };

        readonly Opt[] displayOpts =
        {
            new Opt("DisplayMode", "Window mode", "LARP_DISPLAY_MODE", "borderless", "Borderless fills the monitor. Alt+Enter toggles.", "borderless", "windowed"),
            new Opt("FrameRate", "Frame-rate cap", "LARP_FRAME_RATE", "30", "Frames per second the game aims for.", "20", "30", "40", "60"),
            new Opt("Hdr", "HDR10", "LARP_HDR", "off", "Leave off on a CRT.", "off", "on"),
        };
        readonly Opt[] graphicsOpts =
        {
            new Opt("Upscaler", "Upscaler", "LARP_UPSCALER", "auto", "auto = DLSS if found, else FSR.", "auto", "off", "dlss", "fsr", "xess"),
            new Opt("UpscalerMode", "Upscaler mode", "LARP_UPSCALER_SCALE", "performance", "Render size: quality .67, balanced .58, perf. .5", "native", "ultra quality", "quality", "balanced", "performance", "ultra performance"),
            new Opt("Sharpening", "Sharpening", "LARP_SHARPENING", "0.2", "Strength on the upscaled picture.", Sharpen),
            new Opt("Sharpener", "DLSS sharpener", "LARP_SHARPENER", "rcas", "AMD RCAS (default) or AMD CAS.", "rcas", "cas"),
            new Opt("RayTracing", "Ray tracing", "LARP_RT", "hardware", "off saves video memory and time.", "hardware", "off"),
            new Opt("RayReconstruction", "Ray Reconstruction", "LARP_RR", "off", "DLSS denoiser, needs nvngx_dlssd.dll.", "off", "on"),
            new Opt("FrameGeneration", "Frame generation", "LARP_FRAME_GENERATION", "off", "Adds lag; poor below 60 fps.", "off", "2x", "3x", "4x"),
            new Opt("FrameGenerator", "Frame generator", "LARP_FRAME_GENERATOR", "auto", "DLSS needs RTX 40/50. FSR: any card.", "auto", "dlss", "fsr", "xess"),
            new Opt("Reflex", "NVIDIA Reflex", "LARP_REFLEX", "on", "Less input lag. boost = max clocks.", "off", "on", "boost"),
            new Opt("TextureDetail", "Texture detail", "LARP_TEXTURE_DETAIL", "full", "Each step down: ~3/4 less texture memory.", "full", "1 level down", "2 levels down"),
        };
        readonly Opt[] effectOpts =
        {
            new Opt("DepthOfField", "Depth of field", "LARP_DEPTH_OF_FIELD", "on", "off = everything stays sharp.", "on", "off"),
            new Opt("Vignette", "Vignette", "LARP_VIGNETTE", "on", "off = corners not darkened.", "on", "off"),
            new Opt("AimVignette", "Aim/speed vignette", "LARP_AIM_VIGNETTE", "on", "off = no dark edge when aiming.", "on", "off"),
            new Opt("DarkEdges", "Dark screen edges", "LARP_DARK_EDGES", "on", "If square blocks show, turn back on.", "on", "off"),
            new Opt("HeatHaze", "Heat haze", "LARP_HEAT_HAZE", "on", "off = no heat shimmer.", "on", "off"),
            new Opt("FirstPerson", "First-person view", "LARP_FIRST_PERSON", "off", "F7 also toggles it in game.", "off", "on"),
        };
        readonly Opt[] worldOpts =
        {
            new Opt("DrawScale", "Draw distance", "LARP_DRAW_SCALE", "100%", "Lower = fewer draw calls (CPU).", DrawScale),
            new Opt("CrowdDensity", "Crowd density", "LARP_CROWD_DENSITY", "100%", "Lower = less CPU work.", Density),
            new Opt("TrafficDensity", "Traffic density", "LARP_TRAFFIC_DENSITY", "100%", "Lower = less CPU work.", Density),
        };
        IEnumerable<Opt> AllOpts { get { return displayOpts.Concat(graphicsOpts).Concat(effectOpts).Concat(worldOpts); } }
        Opt OptByKey(string key) { return AllOpts.First(o => o.Key == key); }

        readonly string appDir = AppDomain.CurrentDomain.BaseDirectory;
        readonly Ini ini;
        readonly string logDir;

        TextBox gameDir, vodkaExe, cacheDir, logBox, checkReport;
        Label status, gpuInfo, modeInfo, pacing, trustedHash;
        CheckBox prepareFirst, switchMode, waitPipelines, hideBanner, noMods, requireTrusted;
        Button playBtn, prepareBtn, stopBtn, fixGpuBtn;
        TabPage checkTab;
        bool checkedOnce, userStopped;
        /// <summary>The last lines vodka.exe printed, for the crash explanation.</summary>
        readonly Queue<string> recent = new Queue<string>();
        ComboBox console, monitorBox, modeBox;
        NumericUpDown cardBudget, streamBudget, keptMips;
        List<MonitorMode> modes;

        Process running;
        StreamWriter logFile;
        string switchedDevice;
        long gpuBytes;
        string gpuName = "unknown GPU";

        public MainForm()
        {
            ini = new Ini(Path.Combine(appDir, "CoffeeLauncher.ini"));
            logDir = Path.Combine(appDir, "logs");
            Text = "Coffee Launcher (for VODKA)";
            Font = new Font("Microsoft Sans Serif", 8.25f);
            ClientSize = new Size(660, 580);
            MinimumSize = new Size(640, 480);
            SysInfo.DetectGpu(out gpuBytes, out gpuName);

            if (ShotDir != null) { StartPosition = FormStartPosition.Manual; Location = new Point(-10000, -10000); ShowInTaskbar = false; }
            tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(BuildPlayTab());
            tabs.TabPages.Add(BuildCheckTab());
            tabs.TabPages.Add(BuildDisplayTab());
            tabs.TabPages.Add(BuildGraphicsTab());
            tabs.TabPages.Add(BuildEffectsTab());
            tabs.TabPages.Add(BuildSafetyTab());
            tabs.TabPages.Add(BuildLogTab());
            Controls.Add(tabs);

            LoadSettings();
            RefreshStatus();
            UpdateDisplayInfo();
            FormClosing += OnClosing;
            tabs.SelectedIndexChanged += (s, e) => { if (tabs.SelectedTab == checkTab && !checkedOnce) RunCheck(); };
            // First start: walk through the three setup steps.
            Shown += (s, e) =>
            {
                if (ShotDir != null) BeginInvoke(new Action(RenderShots));
                else if (ini.Get("FirstRunDone", "0") != "1") ShowSetupHelper(true);
            };
        }

        static void SaveShot(Control c, string file)
        {
            using (var b = new Bitmap(c.Width, c.Height))
            {
                c.DrawToBitmap(b, new Rectangle(0, 0, c.Width, c.Height));
                b.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        /// <summary>/shots: the setup helper's pages, then every tab, drawn into PNG files; then closes.</summary>
        void RenderShots()
        {
            Directory.CreateDirectory(ShotDir);
            ShowSetupHelper(true);
            for (int i = 0; i < tabs.TabCount; i++)
            {
                tabs.SelectedIndex = i;
                Application.DoEvents();
                SaveShot(this, Path.Combine(ShotDir, string.Format("tab_{0}.png", i)));
            }
            Close();
        }

        // ---------- UI construction ----------
        static Label L(string text, int x, int y, int w) { return new Label { Text = text, Left = x, Top = y + 3, Width = w, AutoSize = false }; }
        static Label Hint(string text, int x, int y, int w) { return new Label { Text = text, Left = x, Top = y + 3, Width = w, ForeColor = SystemColors.GrayText }; }
        static ComboBox Combo(int x, int y, int w, params string[] items)
        {
            var c = new ComboBox { Left = x, Top = y, Width = w, DropDownStyle = ComboBoxStyle.DropDownList };
            c.Items.AddRange(items); if (items.Length > 0) c.SelectedIndex = 0; return c;
        }
        static NumericUpDown Num(int x, int y, int max) { return new NumericUpDown { Left = x, Top = y, Width = 90, Minimum = 0, Maximum = max, Increment = 128 }; }
        static GroupBox Group(string text, int y, int h) { return new GroupBox { Text = text, Left = 8, Top = y, Width = 630, Height = h }; }

        /// <summary>One row per option: label, drop-down, hint. Returns the next free y.</summary>
        int AddRows(Control parent, Opt[] opts, int y)
        {
            foreach (var o in opts)
            {
                parent.Controls.Add(L(o.Label, 10, y, 130));
                o.Box = Combo(145, y, 140, o.Choices);
                parent.Controls.Add(o.Box);
                parent.Controls.Add(Hint(o.Hint, 295, y, 325));
                y += 25;
            }
            return y;
        }

        TabPage BuildPlayTab()
        {
            var p = new TabPage("Play") { AutoScroll = true };
            var g = Group("Files", 6, 118);
            g.Controls.Add(L("Game folder", 10, 20, 120));
            gameDir = new TextBox { Left = 135, Top = 20, Width = 400 };
            var gb = new Button { Text = "Browse...", Left = 542, Top = 19, Width = 78, Height = 23 };
            gb.Click += (s, e) => { var d = PickFolder("Pick the folder the game was installed to"); if (d != null) { gameDir.Text = d; RefreshStatus(); } };
            g.Controls.Add(L("vodka.exe", 10, 48, 120));
            vodkaExe = new TextBox { Left = 135, Top = 48, Width = 400 };
            var vb = new Button { Text = "Browse...", Left = 542, Top = 47, Width = 78, Height = 23 };
            vb.Click += (s, e) =>
            {
                using (var f = new OpenFileDialog { Filter = "vodka.exe|vodka.exe|Programs|*.exe", Title = "Pick vodka.exe" })
                    if (f.ShowDialog(this) == DialogResult.OK) { vodkaExe.Text = f.FileName; RefreshStatus(); UpdateDisplayInfo(); checkedOnce = false; }
            };
            g.Controls.Add(L("Cache folder", 10, 76, 120));
            cacheDir = new TextBox { Left = 135, Top = 76, Width = 400 };
            var cb = new Button { Text = "Browse...", Left = 542, Top = 75, Width = 78, Height = 23 };
            cb.Click += (s, e) => { var d = PickFolder("Folder for vodka's shader and pipeline cache (several GB, an SSD is best)"); if (d != null) cacheDir.Text = d; };
            g.Controls.Add(Hint("Empty = vodka's default (%LOCALAPPDATA%\\larp\\cache). An SSD loads faster.", 135, 97, 480));
            g.Controls.AddRange(new Control[] { gameDir, gb, vodkaExe, vb, cacheDir, cb });
            p.Controls.Add(g);

            prepareFirst = new CheckBox { Text = "Brew first: compile every shader and pipeline before the game starts (go get a coffee)", Left = 12, Top = 132, Width = 620, Checked = true };
            p.Controls.Add(prepareFirst);
            p.Controls.Add(Hint("Only runs when vodka.exe, the game or a picture effect changed. The compiled pipelines go to the disk cache\r\n" +
                                "and are released again, so they do not fill your graphics card's memory.", 30, 152, 600));
            p.Controls[p.Controls.Count - 1].Height = 30;

            prepareBtn = new Button { Text = "Brew now", Left = 12, Top = 190, Width = 110, Height = 30 };
            playBtn = new Button { Text = "Play", Left = 130, Top = 190, Width = 110, Height = 30, Font = new Font(Font, FontStyle.Bold) };
            stopBtn = new Button { Text = "Stop", Left = 248, Top = 190, Width = 90, Height = 30, Enabled = false };
            var helper = new Button { Text = "Setup helper...", Left = 346, Top = 190, Width = 110, Height = 30 };
            prepareBtn.Click += (s, e) => StartVodka(true, false);
            playBtn.Click += (s, e) => StartVodka(prepareFirst.Checked, true);
            stopBtn.Click += (s, e) => StopVodka();
            helper.Click += (s, e) => ShowSetupHelper(false);
            p.Controls.AddRange(new Control[] { prepareBtn, playBtn, stopBtn, helper });

            status = new Label { Left = 12, Top = 230, Width = 625, Height = 290, Font = new Font("Courier New", 8.25f), BorderStyle = BorderStyle.Fixed3D, BackColor = SystemColors.Window };
            p.Controls.Add(status);
            return p;
        }

        TabPage BuildDisplayTab()
        {
            var p = new TabPage("Display") { AutoScroll = true };
            var g = Group("Monitor", 6, 182);
            g.Controls.Add(L("Monitor", 10, 20, 70));
            monitorBox = new ComboBox { Left = 85, Top = 20, Width = 450, DropDownStyle = ComboBoxStyle.DropDownList };
            var rf = new Button { Text = "Refresh", Left = 542, Top = 19, Width = 78, Height = 23 };
            rf.Click += (s, e) => { FillMonitors(ini.Get("Monitor", "")); UpdateDisplayInfo(); };
            g.Controls.Add(L("Mode", 10, 48, 70));
            modeBox = new ComboBox { Left = 85, Top = 48, Width = 450, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Courier New", 8.25f) };
            var ed = new Button { Text = "Edit list...", Left = 542, Top = 47, Width = 78, Height = 23 };
            ed.Click += (s, e) => EditModes();
            modeInfo = Hint("", 85, 74, 535); modeInfo.Height = 44;
            switchMode = new CheckBox { Text = "Switch the monitor to this mode while playing (switched back when the game closes)", Left = 10, Top = 122, Width = 610, Checked = true };
            g.Controls.Add(Hint("Tip: make the CRT the main display (Windows key + P > Second screen only) so the game opens on it.", 10, 146, 610));
            g.Controls.AddRange(new Control[] { monitorBox, rf, modeBox, ed, modeInfo, switchMode });
            p.Controls.Add(g);
            switchMode.CheckedChanged += (s, e) => UpdateDisplayInfo();

            var g2 = Group("Picture output", 194, 136);
            int y = AddRows(g2, displayOpts, 20);
            pacing = new Label { Left = 10, Top = y + 4, Width = 610, Height = 28, Font = new Font(Font, FontStyle.Bold) };
            g2.Controls.Add(pacing);
            p.Controls.Add(g2);

            modeBox.SelectedIndexChanged += (s, e) => UpdateDisplayInfo();
            monitorBox.SelectedIndexChanged += (s, e) => UpdateDisplayInfo();
            OptByKey("FrameRate").Box.SelectedIndexChanged += (s, e) => UpdateDisplayInfo();
            return p;
        }

        TabPage BuildGraphicsTab()
        {
            var p = new TabPage("Graphics") { AutoScroll = true };
            gpuInfo = new Label { Left = 12, Top = 8, Width = 410, Height = 18, Font = new Font(Font, FontStyle.Bold) };
            gpuInfo.Text = gpuBytes > 0 ? string.Format("{0}, {1:0.0} GB video memory", gpuName, gpuBytes / 1073741824.0) : gpuName + ", video memory size unknown";
            var rec = new Button { Text = "Use the suggested settings", Left = 430, Top = 4, Width = 205, Height = 23 };
            rec.Click += (s, e) => ApplyRecommended();
            var sug = Suggestion.For(gpuBytes);
            var sugLabel = Hint("Suggested for this card: " + sug.Summary + ".\r\n" + sug.Why, 12, 26, 620);
            sugLabel.Height = 44;
            p.Controls.AddRange(new Control[] { gpuInfo, rec, sugLabel });

            var g = Group("Video memory", 76, 128);
            g.Controls.Add(L("Console preset", 10, 20, 130)); console = Combo(145, 20, 140, "series-s", "series-x"); g.Controls.Add(console);
            g.Controls.Add(Hint("Series S needs less memory and is lighter.", 295, 20, 325));
            g.Controls.Add(L("VRAM budget (MB)", 10, 45, 130)); cardBudget = Num(145, 45, 32768); g.Controls.Add(cardBudget);
            g.Controls.Add(Hint("0 = whole card. vodka acts as if the card had only this.", 245, 45, 375));
            g.Controls.Add(L("Streaming target (MB)", 10, 70, 130)); streamBudget = Num(145, 70, 32768); g.Controls.Add(streamBudget);
            g.Controls.Add(Hint("0 = game default. Lower drops detail sooner.", 245, 70, 375));
            g.Controls.Add(L("Kept mip cache (MB)", 10, 95, 130)); keptMips = Num(145, 95, 4096); g.Controls.Add(keptMips);
            g.Controls.Add(Hint("0 = automatic (128-512 MB).", 245, 95, 375));
            p.Controls.Add(g);

            var g2 = Group("Upscaling and effects", 208, 322);
            int y = AddRows(g2, graphicsOpts, 20);
            waitPipelines = new CheckBox { Text = "Wait for every pipeline while playing (no pop-in, can hitch)", Left = 10, Top = y + 2, Width = 610 };
            hideBanner = new CheckBox { Text = "Hide the 'Compiling pipelines' banner", Left = 10, Top = y + 24, Width = 610 };
            g2.Controls.AddRange(new Control[] { waitPipelines, hideBanner });
            p.Controls.Add(g2);
            return p;
        }

        TabPage BuildEffectsTab()
        {
            var p = new TabPage("Effects and world") { AutoScroll = true };
            var g = Group("Picture effects (turning these off is experimental; a change re-brews the shaders)", 6, 180);
            AddRows(g, effectOpts, 20);
            p.Controls.Add(g);
            var g2 = Group("World (live, saves processor time)", 192, 105);
            AddRows(g2, worldOpts, 20);
            p.Controls.Add(g2);
            return p;
        }

        TabPage BuildSafetyTab()
        {
            var p = new TabPage("Safety") { AutoScroll = true };
            int y = 12;
            noMods = new CheckBox { Text = "Turn off vodka's 'mods' folder loader (LARP_NO_MODS=1). Mods run with full access to your PC.", Left = 12, Top = y, Width = 625, Checked = true }; y += 26;
            requireTrusted = new CheckBox { Text = "Refuse to start a vodka.exe that differs from the trusted one below", Left = 12, Top = y, Width = 625, Checked = true }; y += 26;
            trustedHash = new Label { Left = 12, Top = y, Width = 625, Height = 32, Font = new Font("Courier New", 8.25f) }; y += 36;
            var trust = new Button { Text = "Trust the current vodka.exe", Left = 12, Top = y, Width = 200, Height = 25 };
            trust.Click += (s, e) => TrustCurrent();
            p.Controls.AddRange(new Control[] { noMods, requireTrusted, trustedHash, trust }); y += 44;

            p.Controls.Add(new Label { Text = "Optional, each asks Windows for administrator approval:", Left = 12, Top = y, Width = 625, Font = new Font(Font, FontStyle.Bold) }); y += 24;
            var fw = new Button { Text = "Block vodka.exe in Windows Firewall", Left = 12, Top = y, Width = 250, Height = 25 };
            fw.Click += (s, e) => FirewallBlock();
            p.Controls.Add(fw);
            p.Controls.Add(Hint("Extra safety: vodka already blocks the game's network calls.", 270, y + 2, 365)); y += 32;
            var nv = new Button { Text = "Apply NVIDIA shader-heap profile", Left = 12, Top = y, Width = 250, Height = 25 };
            nv.Click += (s, e) => NvProfile();
            p.Controls.Add(nv);
            p.Controls.Add(Hint("Runs 'vodka.exe nvprofile' once: fewer crashes on small cards.", 270, y + 2, 365)); y += 44;

            p.Controls.Add(new Label
            {
                Left = 12, Top = y, Width = 625, Height = 120, ForeColor = SystemColors.GrayText,
                Text = "This launcher has no network code: it never downloads, updates or sends anything.\r\n" +
                       "It starts vodka.exe directly (no command shell) with only the LARP_ settings shown in this window;\r\n" +
                       "any LARP_ variables already set on your PC are removed first.\r\n" +
                       "It changes the monitor mode only while playing and never saves it.\r\n" +
                       "Logs are written to the 'logs' folder beside this launcher.\r\n\r\n" +
                       "VODKA is GPL-3.0 software by skuza and contributors. Coffee Launcher is an independent front end."
            });
            return p;
        }

        TabPage BuildLogTab()
        {
            var p = new TabPage("Log");
            logBox = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Font = new Font("Courier New", 8.25f), BackColor = SystemColors.Window };
            var open = new Button { Text = "Open logs folder", Dock = DockStyle.Bottom, Height = 26 };
            open.Click += (s, e) => { Directory.CreateDirectory(logDir); Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), Quote(logDir)) { UseShellExecute = false }); };
            p.Controls.Add(logBox); p.Controls.Add(open);
            return p;
        }

        TabPage BuildCheckTab()
        {
            checkTab = new TabPage("Check my PC");
            var bar = new Panel { Dock = DockStyle.Top, Height = 34 };
            var run = new Button { Text = "Check now", Left = 6, Top = 5, Width = 100, Height = 25 };
            run.Click += (s, e) => RunCheck();
            fixGpuBtn = new Button { Text = "Use the NVIDIA card for vodka.exe", Left = 112, Top = 5, Width = 230, Height = 25, Enabled = false };
            fixGpuBtn.Click += (s, e) => { if (UseNvidiaFor(vodkaExe.Text.Trim())) RunCheck(); };
            var copy = new Button { Text = "Copy report", Left = 348, Top = 5, Width = 100, Height = 25 };
            copy.Click += (s, e) => { if (checkReport.Text.Length > 0) Clipboard.SetText(checkReport.Text); };
            bar.Controls.AddRange(new Control[] { run, fixGpuBtn, copy });
            checkReport = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font("Courier New", 8.25f), BackColor = SystemColors.Window,
                Text = "Press 'Check now'. Coffee looks for the usual causes of crashes and slow frame rates. Nothing changes unless you press a fix button.",
            };
            checkTab.Controls.Add(checkReport); checkTab.Controls.Add(bar);
            return checkTab;
        }

        string PickFolder(string title, IWin32Window owner = null)
        {
            using (var f = new FolderBrowserDialog { Description = title, ShowNewFolderButton = true })
                return f.ShowDialog(owner ?? this) == DialogResult.OK ? f.SelectedPath : null;
        }

        // ---------- monitor ----------
        void FillMonitors(string wanted)
        {
            monitorBox.Items.Clear();
            foreach (var m in Screens.List()) monitorBox.Items.Add(m);
            int pick = -1;
            for (int i = 0; i < monitorBox.Items.Count; i++)
            {
                var m = (Screens.Monitor)monitorBox.Items[i];
                if (m.Device == wanted) { pick = i; break; }
                if (pick < 0 && m.Primary) pick = i;
            }
            if (pick < 0 && monitorBox.Items.Count > 0) pick = 0;
            if (pick >= 0) monitorBox.SelectedIndex = pick;
        }

        void FillModes(string wanted)
        {
            modes = MonitorMode.Load(appDir);
            modeBox.Items.Clear();
            foreach (var m in modes) modeBox.Items.Add(m);
            int i = modes.FindIndex(m => m.Name == wanted);
            modeBox.SelectedIndex = i >= 0 ? i : 0;
        }

        MonitorMode SelectedMode() { return modeBox.SelectedItem as MonitorMode; }
        Screens.Monitor SelectedMonitor() { return monitorBox.SelectedItem as Screens.Monitor; }

        void EditModes()
        {
            var path = Path.Combine(appDir, MonitorMode.FileName);
            MonitorMode.Load(appDir); // makes the file if it is missing
            try
            {
                using (var n = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe"), Quote(path)) { UseShellExecute = false }))
                    n.WaitForExit();
            }
            catch (Exception ex) { Log("Could not open Notepad: " + ex.Message); }
            var keep = SelectedMode() != null ? SelectedMode().Name : "";
            FillModes(keep);
            UpdateDisplayInfo();
        }

        void UpdateDisplayInfo()
        {
            if (modeInfo == null || pacing == null) return;
            var m = SelectedMode();
            var s = SelectedMonitor();
            int fps; int.TryParse(OptByKey("FrameRate").Value, out fps);
            if (m == null || m.W == 0)
            {
                modeInfo.Text = "vodka uses its default size; the monitor is not switched.";
                pacing.Text = s != null && fps > 0 ? PacingText(s.Hz, fps) : "";
                return;
            }
            var t = new StringBuilder(m.Note);
            int hz;
            if (m.Hz == 0) t.Append(t.Length > 0 ? ".  " : "").Append("Game size only: the monitor stays in its current mode (the picture is fitted with bars if the shape differs).");
            else if (s != null) t.Append(t.Length > 0 ? ".  " : "").Append(Screens.Has(s.Device, m.W, m.H, m.Hz, out hz)
                ? "Windows offers this mode on that monitor."
                : "Windows does NOT offer this mode on that monitor yet (make it as a custom resolution).");
            var exe = vodkaExe.Text.Trim();
            if (exe.Length > 0 && File.Exists(exe) && !SizeSupport.Knows(exe, m.Size))
                t.Append(m.Hz > 0 && switchMode.Checked
                    ? "\r\nThis vodka.exe does not list " + m.Size + ", so Coffee turns on vodka's Ultrawide mode: the game uses the main monitor's own size."
                    : "\r\nThis vodka.exe does not list " + m.Size + ": the game will use vodka's default size.");
            modeInfo.Text = t.ToString();
            int refresh = m.Hz > 0 ? m.Hz : (s != null ? s.Hz : 0);
            pacing.Text = fps > 0 ? PacingText(refresh, fps) : "";
        }

        static string PacingText(int hz, int fps)
        {
            if (hz <= 0) return "";
            if (hz % fps == 0) return string.Format("Frame pacing: even. Each frame is shown for {0} refreshes ({1} Hz / {2} fps).", hz / fps, hz, fps);
            var even = new[] { 20, 30, 40, 60 }.Where(c => hz % c == 0).Select(c => c.ToString()).ToArray();
            return string.Format("Frame pacing: uneven ({0} Hz / {1} fps), may judder. Even caps at {0} Hz: {2}.", hz, fps,
                even.Length > 0 ? string.Join(", ", even) : "none, pick a 60, 80, 120 Hz... mode");
        }

        bool SwitchMonitor()
        {
            var m = SelectedMode();
            var s = SelectedMonitor();
            if (!switchMode.Checked || m == null || m.W == 0 || m.Hz == 0 || s == null) return true;
            int w, h, now;
            if (Screens.Current(s.Device, out w, out h, out now) && w == m.W && h == m.H && Math.Abs(now - m.Hz) <= 1)
            { Log(string.Format("Monitor {0} is already at {1} x {2} @ {3} Hz.", s.Device, w, h, now)); return true; }
            int hz;
            if (!Screens.Has(s.Device, m.W, m.H, m.Hz, out hz))
            {
                Log(string.Format("Windows does not offer {0} x {1} @ {2} Hz on {3}.", m.W, m.H, m.Hz, s.Device));
                return MessageBox.Show(this, string.Format("Windows does not offer {0} x {1} @ {2} Hz on {3} ({4}).\r\n\r\n" +
                    "Make it once as a custom resolution: NVIDIA Control Panel > Display > Change resolution > Customize\r\n" +
                    "(timing: GTF), or with CRU. Then press Refresh on the Display tab.\r\n\r\nPlay anyway without switching the monitor?",
                    m.W, m.H, m.Hz, s.Device, s.Name), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
            }
            int r = Screens.Set(s.Device, m.W, m.H, hz, Screens.CDS_FULLSCREEN);
            Log(string.Format("Switching {0} to {1} x {2} @ {3} Hz: {4}", s.Device, m.W, m.H, hz, Screens.Explain(r)));
            if (r != 0)
                return MessageBox.Show(this, "The monitor could not be switched (" + Screens.Explain(r) + ").\r\n\r\nPlay anyway?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
            switchedDevice = s.Device;
            return true;
        }

        void RestoreMonitor()
        {
            if (switchedDevice == null) return;
            int r = Screens.Restore(switchedDevice);
            Log("Monitor " + switchedDevice + " switched back: " + Screens.Explain(r));
            switchedDevice = null;
        }

        // ---------- settings ----------
        static void Pick(ComboBox c, string value) { int i = c.Items.IndexOf(value); if (i >= 0) c.SelectedIndex = i; }
        static decimal Clamp(NumericUpDown n, string v) { decimal d; return decimal.TryParse(v, out d) ? Math.Max(n.Minimum, Math.Min(n.Maximum, d)) : 0; }

        void LoadSettings()
        {
            var besideVodka = Path.Combine(appDir, "vodka.exe");
            gameDir.Text = ini.Get("GameDir", "");
            vodkaExe.Text = ini.Get("VodkaExe", File.Exists(besideVodka) ? besideVodka : "");
            cacheDir.Text = ini.Get("CacheDir", "");
            prepareFirst.Checked = ini.Get("PrepareFirst", "1") == "1";
            FillMonitors(ini.Get("Monitor", ""));
            FillModes(ini.Get("MonitorMode", ""));
            switchMode.Checked = ini.Get("SwitchMode", "1") == "1";
            Pick(console, ini.Get("Console", "series-s"));
            foreach (var o in AllOpts) { o.Box.SelectedIndex = Math.Max(0, o.Box.Items.IndexOf(o.Default)); Pick(o.Box, ini.Get(o.Key, o.Default)); }
            cardBudget.Value = Clamp(cardBudget, ini.Get("CardBudgetMB", "0"));
            streamBudget.Value = Clamp(streamBudget, ini.Get("StreamBudgetMB", "0"));
            keptMips.Value = Clamp(keptMips, ini.Get("KeptMipsMB", "0"));
            waitPipelines.Checked = ini.Get("WaitPipelines", "0") == "1";
            hideBanner.Checked = ini.Get("HideBanner", "0") == "1";
            noMods.Checked = ini.Get("NoMods", "1") == "1";
            requireTrusted.Checked = ini.Get("RequireTrusted", "1") == "1";
            ShowTrusted();
        }

        void SaveSettings()
        {
            ini.Set("GameDir", gameDir.Text.Trim()); ini.Set("VodkaExe", vodkaExe.Text.Trim()); ini.Set("CacheDir", cacheDir.Text.Trim());
            ini.Set("PrepareFirst", prepareFirst.Checked ? "1" : "0");
            ini.Set("Monitor", SelectedMonitor() != null ? SelectedMonitor().Device : "");
            ini.Set("MonitorMode", SelectedMode() != null ? SelectedMode().Name : "");
            ini.Set("SwitchMode", switchMode.Checked ? "1" : "0");
            ini.Set("Console", (string)console.SelectedItem);
            foreach (var o in AllOpts) ini.Set(o.Key, o.Value);
            ini.Set("CardBudgetMB", cardBudget.Value.ToString()); ini.Set("StreamBudgetMB", streamBudget.Value.ToString()); ini.Set("KeptMipsMB", keptMips.Value.ToString());
            ini.Set("WaitPipelines", waitPipelines.Checked ? "1" : "0"); ini.Set("HideBanner", hideBanner.Checked ? "1" : "0");
            ini.Set("NoMods", noMods.Checked ? "1" : "0"); ini.Set("RequireTrusted", requireTrusted.Checked ? "1" : "0");
            ini.Set("FirstRunDone", "1");
            try { ini.Save(); } catch (Exception ex) { Log("Could not save settings: " + ex.Message); }
        }

        /// <summary>The settings Suggestion.For gives for this card's video memory (never applied without asking).</summary>
        void ApplyRecommended()
        {
            var s = Suggestion.For(gpuBytes);
            cardBudget.Value = Math.Min(cardBudget.Maximum, s.BudgetMB);
            Pick(console, s.Console);
            Pick(OptByKey("TextureDetail").Box, s.Texture);
            Pick(OptByKey("RayTracing").Box, s.RayTracing);
            Pick(OptByKey("UpscalerMode").Box, s.UpscalerMode);
            Pick(OptByKey("FrameRate").Box, s.Fps);
            Pick(OptByKey("Upscaler").Box, "auto");
            Pick(OptByKey("Reflex").Box, "on");
            Pick(OptByKey("FrameGeneration").Box, "off");
            Pick(OptByKey("Hdr").Box, "off");
            keptMips.Value = Math.Min(keptMips.Maximum, s.KeptMips);
            // On cards up to 8 GB: the 1344 x 1008 @ 120 Hz CRT mode from the example list, if this monitor offers it
            // (light on the card, and 30 or 40 fps divide 120 Hz evenly).
            var mon = SelectedMonitor();
            int hz;
            if (mon != null && modes != null && gpuBytes > 0 && gpuBytes < 9L * 1073741824)
            {
                int i = modes.FindIndex(m => m.W == 1344 && m.H == 1008 && m.Hz > 0);
                if (i >= 0 && Screens.Has(mon.Device, 1344, 1008, modes[i].Hz, out hz)) modeBox.SelectedIndex = i;
            }
            UpdateDisplayInfo();
            checkedOnce = false;
            Log("Suggested settings used for " + gpuName + " (" + (gpuBytes / 1048576) + " MB): " + s.Summary + ".");
        }

        // ---------- checks ----------
        /// <summary>The game's exe in dir or one folder below it; null if none.</summary>
        internal static string FindGameExeIn(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            var direct = Path.Combine(dir, GameExeName);
            if (File.Exists(direct)) return direct;
            try
            {
                foreach (var sub in Directory.GetDirectories(dir))
                {
                    var p = Path.Combine(sub, GameExeName);
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
            return null;
        }

        string FindGameExe() { return FindGameExeIn(gameDir.Text.Trim()); }

        internal static string Sha256(string path)
        {
            using (var s = File.OpenRead(path))
            using (var h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "");
        }

        void ShowTrusted()
        {
            var t = ini.Get("TrustedVodkaSha256", "");
            trustedHash.Text = t.Length == 0 ? "No trusted vodka.exe yet. Pick it on the Play tab, then press the button below." : "Trusted vodka.exe SHA-256:\r\n" + t;
        }

        void TrustCurrent()
        {
            var exe = vodkaExe.Text.Trim();
            if (!File.Exists(exe)) { MessageBox.Show(this, "Pick vodka.exe first.", Text); return; }
            var h = Sha256(exe);
            if (MessageBox.Show(this, "Trust this file from now on?\r\n\r\n" + exe + "\r\nSHA-256 " + h +
                "\r\n\r\nOnly do this for a vodka.exe from the official vodka release page, or one you built yourself.", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            ini.Set("TrustedVodkaSha256", h); SaveSettings(); ShowTrusted(); RefreshStatus();
            Log("Trusted vodka.exe " + h);
        }

        void RefreshStatus()
        {
            var sb = new StringBuilder();
            var game = FindGameExe();
            sb.AppendLine(game != null ? "[ok] game: " + game : "[--] game: " + GameExeName + " not found in the game folder (or one level below)");
            var exe = vodkaExe.Text.Trim();
            if (File.Exists(exe))
            {
                var vdir = Path.GetDirectoryName(exe);
                sb.AppendLine("[ok] vodka.exe: " + exe);
                var core = Path.Combine(vdir, "D3D12", "D3D12Core.dll");
                sb.AppendLine(File.Exists(core) ? "[ok] D3D12\\D3D12Core.dll " + Signer(core) : "[--] D3D12\\D3D12Core.dll missing beside vodka.exe (Agility SDK 1.620.2)");
                var shaders = Path.Combine(vdir, "shader-replace");
                sb.AppendLine(Directory.Exists(shaders) ? "[ok] shader-replace: " + Directory.GetFiles(shaders).Length + " files" : "[--] shader-replace folder missing beside vodka.exe");
                sb.AppendLine(Directory.Exists(Path.Combine(vdir, "dlss")) ? "[ok] dlss folder found (DLSS)" : "[..] no dlss folder beside vodka.exe: upscaler 'auto' uses FSR or the game's own");
                var mods = Path.Combine(vdir, "mods");
                if (Directory.Exists(mods) && Directory.GetFiles(mods).Length > 0) sb.AppendLine("[!!] a 'mods' folder with files exists beside vodka.exe" + (noMods.Checked ? " (loader turned off)" : " - IT WILL BE LOADED"));
                if (ini.Get("TrustedVodkaSha256", "").Length == 0) sb.AppendLine("[--] vodka.exe not marked as trusted yet (Safety tab)");
            }
            else sb.AppendLine("[--] vodka.exe: not found");
            sb.AppendLine();
            sb.AppendLine(string.Format("GPU: {0}, {1:0.0} GB", gpuName, gpuBytes / 1073741824.0));
            var m = SelectedMode();
            if (m != null && m.W > 0) sb.AppendLine("Mode: " + m.Name + ", " + m.W + " x " + m.H + " @ " + m.Hz + " Hz");
            status.Text = sb.ToString();
        }

        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, ref WINTRUST_DATA data);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WINTRUST_FILE_INFO { public uint cbStruct; public string pcwszFilePath; public IntPtr hFile; public IntPtr pgKnownSubject; }
        [StructLayout(LayoutKind.Sequential)]
        struct WINTRUST_DATA
        {
            public uint cbStruct; public IntPtr pPolicyCallbackData; public IntPtr pSIPClientData; public uint dwUIChoice; public uint fdwRevocationChecks;
            public uint dwUnionChoice; public IntPtr pFile; public uint dwStateAction; public IntPtr hWVTStateData; public IntPtr pwszURLReference;
            public uint dwProvFlags; public uint dwUIContext; public IntPtr pSignatureSettings;
        }

        /// <summary>"(signed: subject)" if Windows accepts the file's Authenticode signature, else a warning.</summary>
        internal static string Signer(string path)
        {
            var fi = new WINTRUST_FILE_INFO { cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)), pcwszFilePath = path };
            IntPtr pfi = Marshal.AllocHGlobal(Marshal.SizeOf(fi));
            try
            {
                Marshal.StructureToPtr(fi, pfi, false);
                // WTD_UI_NONE=2, WTD_REVOKE_NONE=0, WTD_CHOICE_FILE=1, WTD_CACHE_ONLY_URL_RETRIEVAL=0x1000 (no network)
                var d = new WINTRUST_DATA { cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)), dwUIChoice = 2, dwUnionChoice = 1, pFile = pfi, dwProvFlags = 0x1000 };
                int r = WinVerifyTrust(IntPtr.Zero, new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"), ref d);
                string subject = "";
                try { subject = System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(path).Subject; } catch { }
                var cn = subject.Split(',').Select(x => x.Trim()).FirstOrDefault(x => x.StartsWith("CN=")) ?? subject;
                return r == 0 ? "(signed: " + cn + ")" : "(SIGNATURE NOT VALID, code 0x" + r.ToString("X8") + ")";
            }
            finally { Marshal.FreeHGlobal(pfi); }
        }

        // ---------- running vodka ----------
        static string Quote(string a) { return "\"" + a.Replace("\"", "\\\"") + "\""; }

        void Log(string line)
        {
            if (logBox == null) return;
            if (InvokeRequired) { BeginInvoke(new Action<string>(Log), line); return; }
            var stamped = DateTime.Now.ToString("HH:mm:ss") + "  " + line;
            logBox.AppendText(stamped + Environment.NewLine);
            if (logFile != null) { try { logFile.WriteLine(stamped); logFile.Flush(); } catch { } }
        }

        Dictionary<string, string> LayerEnvironment()
        {
            var env = new Dictionary<string, string>();
            if (noMods.Checked) env["LARP_NO_MODS"] = "1";
            var m = SelectedMode();
            if (m != null && m.W > 0)
            {
                // A size this vodka.exe lists goes in as LARP_RESOLUTION. Any other size (an official vodka with a 4:3
                // CRT mode): vodka's built-in Ultrawide mode, which runs the game at the main monitor's own size, which
                // the monitor switch has just set.
                if (SizeSupport.Knows(vodkaExe.Text.Trim(), m.Size)) env["LARP_RESOLUTION"] = m.Size;
                else if (m.Hz > 0 && switchMode.Checked) env["LARP_ULTRAWIDE"] = "1";
            }
            foreach (var o in AllOpts) if (o.Value != "auto") env[o.Env] = o.Value;
            if (keptMips.Value > 0) env["LARP_KEPT_MIPS_MB"] = keptMips.Value.ToString();
            if (waitPipelines.Checked) env["LARP_WAIT_PIPELINES"] = "1";
            if (hideBanner.Checked) env["LARP_HIDE_PIPELINE_BANNER"] = "1";
            var vdir = Path.GetDirectoryName(vodkaExe.Text.Trim());
            // Both are folders vodka searches for the upscaler/frame-generation libraries.
            if (Directory.Exists(Path.Combine(vdir, "dlss"))) env["LARP_DLSS_PATH"] = Path.Combine(vdir, "dlss");
            if (Directory.Exists(Path.Combine(vdir, "fsr"))) env["LARP_FSR_PATH"] = Path.Combine(vdir, "fsr");
            // NVIDIA Streamline (vodka's runtime script, component Streamline): DLSS frame generation goes through it.
            if (Directory.Exists(Path.Combine(vdir, "streamline"))) env["LARP_STREAMLINE_DIR"] = Path.Combine(vdir, "streamline");
            if (cacheDir.Text.Trim().Length > 0) env["LARP_CACHE_DIR"] = cacheDir.Text.Trim();
            var game = FindGameExe();
            if (game != null) env["LARP_GAME_DIR"] = Path.GetDirectoryName(game);
            return env;
        }

        /// <summary>What the brewed cache depends on: vodka.exe, the game exe, the console, and the effects vodka
        /// translates the shaders with.</summary>
        string PreparedKey(string exeHash, string game)
        {
            var fi = new FileInfo(game);
            var fx = string.Join(",", effectOpts.Where(o => o.Key != "FirstPerson").Select(o => o.Value));
            return exeHash + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks + "|" + (string)console.SelectedItem + "|" + fx;
        }

        void StartVodka(bool prepare, bool play)
        {
            if (running != null) { MessageBox.Show(this, "vodka.exe is already running.", Text); return; }
            SaveSettings(); RefreshStatus();
            var exe = vodkaExe.Text.Trim();
            var game = FindGameExe();
            if (!File.Exists(exe)) { MessageBox.Show(this, "Pick your vodka.exe first.", Text); return; }
            if (!SysInfo.IsProgram(exe)) { MessageBox.Show(this, "This vodka.exe is not a Windows program: the download is probably damaged. Download and unzip vodka again.", Text); return; }
            if (game == null) { MessageBox.Show(this, "The game folder does not contain " + GameExeName + ".", Text); return; }
            var hash = Sha256(exe);
            var trusted = ini.Get("TrustedVodkaSha256", "");
            if (requireTrusted.Checked && !string.Equals(hash, trusted, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "This vodka.exe is not the one you trusted.\r\n\r\nSHA-256 now:     " + hash + "\r\nTrusted SHA-256: " +
                    (trusted.Length == 0 ? "(none yet)" : trusted) + "\r\n\r\nIf you rebuilt it yourself, trust it on the Safety tab.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Directory.CreateDirectory(logDir);
            logFile = new StreamWriter(Path.Combine(logDir, "vodka-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log"), false, new UTF8Encoding(false));
            Log("vodka.exe SHA-256 " + hash);

            var steps = new List<string[]>();
            var key = PreparedKey(hash, game);
            if (prepare && (!play || ini.Get("PreparedKey", "") != key))
            {
                steps.Add(new[] { "prepare-shaders", Path.GetDirectoryName(game), "--pipelines" });
                Log("Brewing shaders and pipelines. The first time this takes a long while: go get a coffee.");
            }
            else if (prepare) Log("Already brewed for this vodka.exe, game and effects; skipping.");
            if (play)
            {
                var args = new List<string> { "run", game, "--execute", "--console", (string)console.SelectedItem };
                if (cardBudget.Value > 0) { args.Add("--card-budget"); args.Add(cardBudget.Value.ToString()); }
                if (streamBudget.Value > 0) { args.Add("--stream-budget"); args.Add(streamBudget.Value.ToString()); }
                steps.Add(args.ToArray());
            }
            if (steps.Count == 0) { Log("Nothing to do."); return; }
            RunSteps(exe, steps, 0, key);
        }

        void RunSteps(string exe, List<string[]> steps, int index, string key)
        {
            if (index >= steps.Count) { Finish("All steps finished."); return; }
            var args = steps[index];
            if (args[0] == "run" && !SwitchMonitor()) { Finish("Not started."); return; }
            var psi = new ProcessStartInfo(exe)
            {
                Arguments = string.Join(" ", args.Select(Quote)),
                WorkingDirectory = Path.GetDirectoryName(exe),
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            // Only our LARP_ settings reach vodka: drop any inherited ones first.
            foreach (var k in psi.EnvironmentVariables.Keys.Cast<string>().Where(k => k.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase)).ToList())
                psi.EnvironmentVariables.Remove(k);
            var env = LayerEnvironment();
            foreach (var kv in env) psi.EnvironmentVariables[kv.Key] = kv.Value;
            Log("Starting: vodka.exe " + psi.Arguments);
            Log("Settings: " + string.Join(" ", env.Select(kv => kv.Key + "=" + kv.Value)));
            lock (recent) recent.Clear();
            userStopped = false;
            DataReceivedEventHandler onLine = (s, e) =>
            {
                if (e.Data == null) return;
                lock (recent) { recent.Enqueue(e.Data); while (recent.Count > 400) recent.Dequeue(); }
                Log(e.Data);
            };
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += onLine;
            p.ErrorDataReceived += onLine;
            p.Exited += (s, e) =>
            {
                int code = -1; try { code = p.ExitCode; } catch { }
                BeginInvoke(new Action(() =>
                {
                    Log(string.Format("vodka.exe {0} exited with code {1}", args[0], code));
                    running = null;
                    if (args[0] == "run") RestoreMonitor();
                    if (args[0] == "prepare-shaders" && code == 0) { ini.Set("PreparedKey", key); SaveSettings(); }
                    if (code == 0) RunSteps(exe, steps, index + 1, key);
                    else
                    {
                        if (!userStopped) ExplainCrash(args[0], code);
                        Finish(userStopped ? "Stopped." : "Stopped after an error (see the log).");
                    }
                }));
            };
            try { p.Start(); }
            catch (Exception ex)
            {
                Log("Could not start vodka.exe: " + ex.Message);
                if (args[0] == "run") RestoreMonitor();
                Finish("Start failed."); return;
            }
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            running = p;
            playBtn.Enabled = prepareBtn.Enabled = false; stopBtn.Enabled = true;
        }

        void Finish(string why)
        {
            Log(why);
            playBtn.Enabled = prepareBtn.Enabled = true; stopBtn.Enabled = false;
            if (logFile != null) { logFile.Dispose(); logFile = null; }
        }

        void StopVodka()
        {
            var p = running;
            if (p == null) return;
            Log("Stopping vodka.exe (and anything it started)...");
            userStopped = true;
            try
            {
                using (var k = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/PID " + p.Id + " /T /F") { UseShellExecute = false, CreateNoWindow = true }))
                    k.WaitForExit(10000);
            }
            catch (Exception ex) { Log("Stop failed: " + ex.Message); }
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (running != null && MessageBox.Show(this, "vodka.exe is still running. Close the launcher anyway?\r\n(The monitor mode is switched back now.)",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) { e.Cancel = true; return; }
            SaveSettings();
            RestoreMonitor();
        }

        // ---------- Check my PC, crash help, setup helper ----------
        CheckInput MakeCheckInput(string exe, string dir, string trustedHashOverride)
        {
            return new CheckInput
            {
                VodkaExe = exe ?? "", GameDir = dir ?? "", GameExe = FindGameExeIn(dir), CacheDir = cacheDir.Text.Trim(),
                Console = (string)console.SelectedItem ?? "series-s", Texture = OptByKey("TextureDetail").Value, RayTracing = OptByKey("RayTracing").Value,
                TrustedHash = trustedHashOverride ?? ini.Get("TrustedVodkaSha256", ""), RequireTrusted = requireTrusted.Checked, NoMods = noMods.Checked,
                SwitchMode = switchMode.Checked, Monitor = SelectedMonitor(), Mode = SelectedMode(), GpuBytes = gpuBytes, GpuName = gpuName,
                RunNvProfile = running == null,
            };
        }

        void RunCheck()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                bool fix;
                var items = PcCheck.Run(MakeCheckInput(vodkaExe.Text.Trim(), gameDir.Text.Trim(), null), out fix);
                checkReport.Text = PcCheck.Format(items);
                fixGpuBtn.Enabled = fix;
                checkedOnce = true;
                Log(string.Format("Check my PC: {0} problem(s), {1} warning(s).", items.Count(i => i.Level == CheckItem.Bad), items.Count(i => i.Level == CheckItem.Warn)));
            }
            finally { Cursor = Cursors.Default; }
        }

        bool UseNvidiaFor(string exe)
        {
            if (!File.Exists(exe)) { MessageBox.Show(this, "Pick vodka.exe first.", Text); return false; }
            try
            {
                SysInfo.SetHighPerformanceGpu(exe);
                Log("Windows graphics setting for " + exe + ": High performance (the NVIDIA card).");
                return true;
            }
            catch (Exception ex) { MessageBox.Show(this, "Could not change the setting: " + ex.Message, Text); return false; }
        }

        /// <summary>Runs vodka.exe with one argument, hidden and without any LARP_ settings; its exit code, or -1.</summary>
        internal static int RunQuiet(string exe, string arg, int timeoutMs)
        {
            if (!SysInfo.IsProgram(exe)) return -1;
            // No Windows error boxes for this hidden run (SEM_FAILCRITICALERRORS | SEM_NOOPENFILEERRORBOX).
            uint oldMode = SysInfo.SetErrorMode(0x8001);
            try
            {
                var psi = new ProcessStartInfo(exe, arg)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(exe)),
                };
                foreach (var k in psi.EnvironmentVariables.Keys.Cast<string>().Where(k => k.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase)).ToList())
                    psi.EnvironmentVariables.Remove(k);
                using (var p = Process.Start(psi))
                {
                    p.OutputDataReceived += (s, e) => { };
                    p.ErrorDataReceived += (s, e) => { };
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return -1; }
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch { return -1; }
            finally { SysInfo.SetErrorMode(oldMode); }
        }

        void ExplainCrash(string step, int code)
        {
            string tail;
            lock (recent) tail = string.Join("\n", recent.ToArray());
            var why = CrashHelp.Explain(step, code, tail, (string)console.SelectedItem, OptByKey("UpscalerMode").Value);
            Log("WHAT PROBABLY WENT WRONG: " + why);
            MessageBox.Show(this, why + "\r\n\r\n(This is also in the Log tab. 'Check my PC' looks for the usual causes.)", Text + " - vodka stopped",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /// <summary>Three steps: where vodka is, where the game is, Check my PC (with the suggested settings).</summary>
        void ShowSetupHelper(bool firstRun)
        {
            using (var f = new QuietForm { Quiet = ShotDir != null })
            {
                f.Text = "Coffee Launcher - setup helper";
                f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = false;
                f.StartPosition = FormStartPosition.CenterParent; f.Font = Font; f.ClientSize = new Size(600, 480);
                var mono = new Font("Courier New", 8.25f);
                var title = new Label { Left = 12, Top = 10, Width = 576, Height = 20, Font = new Font(Font, FontStyle.Bold) };
                var pages = new Panel[3];
                for (int i = 0; i < pages.Length; i++) { pages[i] = new Panel { Left = 12, Top = 36, Width = 576, Height = 396 }; f.Controls.Add(pages[i]); }
                var back = new Button { Text = "< Back", Left = 336, Top = 444, Width = 80, Height = 26 };
                var next = new Button { Text = "Next >", Left = 422, Top = 444, Width = 80, Height = 26 };
                var cancel = new Button { Text = "Cancel", Left = 508, Top = 444, Width = 80, Height = 26, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { title, back, next, cancel });
                f.CancelButton = cancel;

                // Step 1: vodka
                pages[0].Controls.Add(new Label
                {
                    Left = 0, Top = 0, Width = 576, Height = 150,
                    Text = "vodka is the free program that actually runs the game on a PC. Coffee Launcher only sets it up and starts it. " +
                           "Neither of them includes the game: you need your own copy.\r\n\r\n" +
                           "No vodka yet?\r\n" +
                           "  1. Download vodka-win64.zip from the Releases page of github.com/skuza-oss/vodka.\r\n" +
                           "  2. Unzip it into its own folder, for example C:\\Games\\vodka (not inside the game folder).\r\n" +
                           "  3. Run its runtime script once, to add Microsoft's DirectX 12 files and DLSS (README.txt, step 2).\r\n\r\n" +
                           "Then press Browse and pick vodka.exe in that folder.",
                });
                var wExe = new TextBox { Left = 0, Top = 156, Width = 480, Text = vodkaExe.Text };
                var wExeBtn = new Button { Text = "Browse...", Left = 488, Top = 155, Width = 88, Height = 23 };
                var wExeStatus = new Label { Left = 0, Top = 186, Width = 576, Height = 100, Font = mono, BorderStyle = BorderStyle.Fixed3D, BackColor = SystemColors.Window };
                var wTrust = new CheckBox
                {
                    Left = 0, Top = 294, Width = 576, Height = 48,
                    Text = "Trust this vodka.exe. Tick this only if it came from the official vodka release page or you built it yourself. " +
                           "Coffee remembers the file's fingerprint (SHA-256) and will not start it if the file ever changes.",
                };
                pages[0].Controls.AddRange(new Control[] { wExe, wExeBtn, wExeStatus, wTrust });
                string wHash = "";
                Action showExe = () =>
                {
                    var exe = wExe.Text.Trim();
                    wHash = "";
                    var sb = new StringBuilder();
                    if (exe.Length == 0 || !File.Exists(exe)) sb.AppendLine("[--] no vodka.exe picked yet");
                    else
                    {
                        var d = Path.GetDirectoryName(Path.GetFullPath(exe));
                        try { wHash = Sha256(exe); } catch { }
                        sb.AppendLine("[ok] vodka.exe found");
                        sb.AppendLine(File.Exists(Path.Combine(d, "D3D12", "D3D12Core.dll")) ? "[ok] DirectX 12 runtime (D3D12 folder)" : "[--] DirectX 12 runtime missing: run vodka's runtime script (README step 2)");
                        sb.AppendLine(Directory.Exists(Path.Combine(d, "shader-replace")) ? "[ok] shader-replace folder" : "[--] shader-replace folder missing: unzip the whole vodka download");
                        sb.AppendLine(Directory.Exists(Path.Combine(d, "dlss")) ? "[ok] DLSS (dlss folder)" : "[..] no DLSS: optional, FSR is used instead");
                        sb.AppendLine("SHA-256 " + wHash);
                    }
                    wExeStatus.Text = sb.ToString();
                    wTrust.Enabled = wHash.Length > 0;
                    if (wHash.Length > 0 && string.Equals(wHash, ini.Get("TrustedVodkaSha256", ""), StringComparison.OrdinalIgnoreCase)) wTrust.Checked = true;
                };
                wExeBtn.Click += (s, e) =>
                {
                    using (var o = new OpenFileDialog { Filter = "vodka.exe|vodka.exe|Programs|*.exe", Title = "Pick vodka.exe" })
                        if (o.ShowDialog(f) == DialogResult.OK) { wExe.Text = o.FileName; wTrust.Checked = false; showExe(); }
                };
                wExe.Leave += (s, e) => showExe();

                // Step 2: the game
                pages[1].Controls.Add(new Label
                {
                    Left = 0, Top = 0, Width = 576, Height = 70,
                    Text = "Pick the folder of your own copy of the game: the folder that holds " + GameExeName + " (Coffee also looks one folder below it).\r\n\r\n" +
                           "Tip: the game and vodka's shader cache load much faster from an SSD.",
                });
                var wGame = new TextBox { Left = 0, Top = 76, Width = 480, Text = gameDir.Text };
                var wGameBtn = new Button { Text = "Browse...", Left = 488, Top = 75, Width = 88, Height = 23 };
                var wGameStatus = new Label { Left = 0, Top = 106, Width = 576, Height = 44, Font = mono, BorderStyle = BorderStyle.Fixed3D, BackColor = SystemColors.Window };
                pages[1].Controls.AddRange(new Control[] { wGame, wGameBtn, wGameStatus });
                Action showGame = () =>
                {
                    var g = FindGameExeIn(wGame.Text.Trim());
                    if (g == null) { wGameStatus.Text = "[--] " + GameExeName + " not found there"; return; }
                    wGameStatus.Text = "[ok] " + g + "\r\n" + (File.Exists(Path.Combine(Path.GetDirectoryName(g), "appdata0.rpf"))
                        ? "[ok] appdata0.rpf" : "[--] appdata0.rpf missing: the copy of the game is incomplete");
                };
                wGameBtn.Click += (s, e) => { var d = PickFolder("Pick the folder of your copy of the game", f); if (d != null) { wGame.Text = d; showGame(); } };
                wGame.Leave += (s, e) => showGame();

                // Step 3: Check my PC and the suggested settings
                pages[2].Controls.Add(new Label
                {
                    Left = 0, Top = 0, Width = 576, Height = 30,
                    Text = "Coffee now checks the usual causes of crashes and slow frame rates. Nothing on your PC changes unless you press a button.",
                });
                var wReport = new TextBox { Left = 0, Top = 32, Width = 576, Height = 236, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = mono, BackColor = SystemColors.Window };
                var wAgain = new Button { Text = "Check again", Left = 0, Top = 274, Width = 100, Height = 25 };
                var wFix = new Button { Text = "Use the NVIDIA card for vodka.exe", Left = 106, Top = 274, Width = 230, Height = 25, Enabled = false };
                var sug = Suggestion.For(gpuBytes);
                var wSuggestText = new Label
                {
                    Left = 0, Top = 306, Width = 576, Height = 56,
                    Text = string.Format("Suggested for {0} ({1}): {2}.\r\n{3}", gpuName,
                        gpuBytes > 0 ? string.Format("{0:0.0} GB of video memory", gpuBytes / 1073741824.0) : "video memory unknown", sug.Summary, sug.Why),
                };
                var wSuggest = new CheckBox { Left = 0, Top = 366, Width = 576, Text = "Use the suggested settings (you can change them later on the Graphics tab)", Checked = firstRun };
                pages[2].Controls.AddRange(new Control[] { wReport, wAgain, wFix, wSuggestText, wSuggest });
                Action check = () =>
                {
                    f.Cursor = Cursors.WaitCursor;
                    try
                    {
                        var input = MakeCheckInput(wExe.Text.Trim(), wGame.Text.Trim(), wTrust.Checked && wHash.Length > 0 ? wHash : null);
                        if (wSuggest.Checked) { input.Console = sug.Console; input.Texture = sug.Texture; input.RayTracing = sug.RayTracing; }
                        bool fix;
                        wReport.Text = PcCheck.Format(PcCheck.Run(input, out fix));
                        wFix.Enabled = fix;
                    }
                    finally { f.Cursor = Cursors.Default; }
                };
                wAgain.Click += (s, e) => check();
                wFix.Click += (s, e) => { if (UseNvidiaFor(wExe.Text.Trim())) check(); };

                int page = 0;
                var names = new[] { "where is vodka?", "where is the game?", "check my PC" };
                Action show = () =>
                {
                    for (int i = 0; i < pages.Length; i++) pages[i].Visible = i == page;
                    title.Text = string.Format("Step {0} of {1}: {2}", page + 1, pages.Length, names[page]);
                    back.Enabled = page > 0;
                    next.Text = page == pages.Length - 1 ? "Finish" : "Next >";
                    if (page == pages.Length - 1) check();
                };
                back.Click += (s, e) => { page--; show(); };
                next.Click += (s, e) =>
                {
                    if (page < pages.Length - 1) { page++; show(); }
                    else f.DialogResult = DialogResult.OK;
                };
                if (ShotDir != null)
                {
                    // /shots: draw each page off-screen, change nothing.
                    if (ShotVodka != null) wExe.Text = ShotVodka;
                    showExe(); showGame();
                    f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-10000, -10000);
                    f.Show(this);
                    for (int i = 0; i < pages.Length; i++)
                    {
                        page = i; show(); Application.DoEvents();
                        SaveShot(f, Path.Combine(ShotDir, string.Format("helper_{0}.png", i + 1)));
                    }
                    f.Close();
                    return;
                }
                showExe(); showGame(); show();
                if (f.ShowDialog(this) != DialogResult.OK) { Log("Setup helper closed without changes."); return; }

                vodkaExe.Text = wExe.Text.Trim();
                gameDir.Text = wGame.Text.Trim();
                if (wTrust.Checked && wHash.Length > 0) { ini.Set("TrustedVodkaSha256", wHash); Log("Trusted vodka.exe " + wHash); }
                if (wSuggest.Checked) ApplyRecommended();
                SaveSettings(); ShowTrusted(); RefreshStatus(); UpdateDisplayInfo();
                checkedOnce = false;
                Log("Setup helper finished.");
                MessageBox.Show(this, "Setup done.\r\n\r\n" +
                    "Using a CRT, or another monitor with its own modes? Pick the monitor and the mode on the Display tab.\r\n\r\n" +
                    "Then press Play. The first start brews (compiles) every shader, which takes a long time once: go and make a coffee. " +
                    "Later starts skip that.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        // ---------- optional admin actions ----------
        void RunElevated(string file, string args, string what)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }))
                {
                    p.WaitForExit();
                    Log(what + ": exit code " + p.ExitCode);
                    MessageBox.Show(this, what + (p.ExitCode == 0 ? ": done." : ": exit code " + p.ExitCode + " (see the log)."), Text);
                }
            }
            catch (System.ComponentModel.Win32Exception) { Log(what + ": cancelled at the Windows prompt."); }
        }

        void FirewallBlock()
        {
            var exe = vodkaExe.Text.Trim();
            if (!File.Exists(exe)) { MessageBox.Show(this, "Pick vodka.exe first.", Text); return; }
            var netsh = Path.Combine(Environment.SystemDirectory, "netsh.exe");
            // Two rules (out and in), named so they are easy to find and remove in Windows Defender Firewall.
            RunElevated(netsh, "advfirewall firewall add rule name=\"Coffee Launcher - block vodka.exe (out)\" dir=out action=block program=" + Quote(exe) + " enable=yes", "Firewall rule (outbound)");
            RunElevated(netsh, "advfirewall firewall add rule name=\"Coffee Launcher - block vodka.exe (in)\" dir=in action=block program=" + Quote(exe) + " enable=yes", "Firewall rule (inbound)");
        }

        void NvProfile()
        {
            var exe = vodkaExe.Text.Trim();
            if (!File.Exists(exe)) { MessageBox.Show(this, "Pick vodka.exe first.", Text); return; }
            var hash = Sha256(exe);
            if (requireTrusted.Checked && !string.Equals(hash, ini.Get("TrustedVodkaSha256", ""), StringComparison.OrdinalIgnoreCase))
            { MessageBox.Show(this, "Trust this vodka.exe first (Safety tab).", Text); return; }
            RunElevated(exe, "nvprofile", "NVIDIA profile (vodka.exe nvprofile)");
        }
    }
}
