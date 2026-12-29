using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace GamingDisplayController
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length == 0)
                {
                    return PrintUsage();
                }

                string command = args[0].ToLowerInvariant();
                if (command == "status")
                {
                    bool json = args.Any(delegate(string value) { return value.Equals("--json", StringComparison.OrdinalIgnoreCase); });
                    Console.WriteLine(Controller.GetStatus(json));
                    return 0;
                }

                if (command == "validate")
                {
                    Console.WriteLine(Controller.ValidateEnvironment());
                    return 0;
                }

                if (command == "set-cap" && args.Length >= 2)
                {
                    int limit;
                    if (!int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out limit) || limit < 1 || limit > 1000)
                    {
                        throw new ArgumentException("Frame limit must be an integer from 1 through 1000.");
                    }
                    RtssManager.SetLimit(limit);
                    Console.WriteLine("RTSS global frame limit: " + limit);
                    return 0;
                }

                if (command == "validate-stream-request")
                {
                    StreamRequest request = StreamRequest.FromEnvironment();
                    Console.WriteLine(request.ClientName + ": " + request.Width + "x" + request.Height + "@" + request.Fps + " HDR=" + request.Hdr);
                    return 0;
                }

                if (command == "set" && args.Length >= 2)
                {
                    return Controller.RunLocked(delegate
                    {
                        return Controller.SetMode(ParseMode(args[1]), true, "explicit-command");
                    });
                }

                if (command == "stream-start")
                {
                    return Controller.RunLocked(Controller.StreamStart);
                }

                if (command == "stream-end" || command == "restore-lg")
                {
                    return Controller.RunLocked(Controller.StreamEnd);
                }

                if (command == "reapply")
                {
                    return Controller.RunLocked(Controller.Reapply);
                }

                if (command == "tray")
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.Run(new TrayApplicationContext());
                    return 0;
                }

                return PrintUsage();
            }
            catch (Exception ex)
            {
                Logger.Error("Unhandled error", ex);
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        internal static DisplayMode ParseMode(string value)
        {
            string normalized = value.Trim().ToLowerInvariant();
            if (normalized == "c6h" || normalized == "tv-c6h") return DisplayMode.C6H;
            if (normalized == "tv" || normalized == "loft" || normalized == "lg" || normalized == "cx" || normalized == "c2") return DisplayMode.Tv;
            if (normalized == "alienware" || normalized == "aw" || normalized == "monitor") return DisplayMode.Alienware;
            if (normalized == "alienware-native" || normalized == "monitor-native" || normalized == "monitor-5k2k") return DisplayMode.Alienware;
            if (normalized == "alienware-330" || normalized == "monitor-330") return DisplayMode.Alienware330;
            if (normalized == "alienware-4k" || normalized == "monitor-4k") return DisplayMode.Alienware4K;
            if (normalized == "vdd" || normalized == "virtual") return DisplayMode.Vdd;
            throw new ArgumentException("Unknown display mode: " + value);
        }

        private static int PrintUsage()
        {
            Console.WriteLine("Gaming Display Controller");
            Console.WriteLine("  status [--json]");
            Console.WriteLine("  validate");
            Console.WriteLine("  set-cap <fps>");
            Console.WriteLine("  validate-stream-request");
            Console.WriteLine("  set monitor|monitor-330|monitor-4k|c6h|loft|tv|vdd");
            Console.WriteLine("  alienware: native 5K2K/165; alienware-330: manual 1080p UW/330; alienware-4k: centered 4K/165");
            Console.WriteLine("  stream-start");
            Console.WriteLine("  stream-end");
            Console.WriteLine("  restore-lg");
            Console.WriteLine("  reapply");
            Console.WriteLine("  tray");
            return 2;
        }
    }

    internal enum DisplayMode
    {
        Tv,
        Alienware,
        Vdd,
        Stream,
        Transition,
        Alienware330,
        Alienware4K,
        C6H
    }

    internal sealed class TvProfile
    {
        // Direct HDMI on 9800X3D_4090. Check the product ID in status --json on other installations.
        internal const string C6HProductId = "GSM84CD";
        internal static readonly TvProfile Loft = new TvProfile("TV", 120);
        internal static readonly TvProfile C6H = new TvProfile("C6H", 165);
        internal const int Width = 3840;
        internal const int Height = 2160;
        internal readonly string Identity;
        internal readonly int Refresh;
        internal int Limit { get { return Refresh - 3; } }

        private TvProfile(string identity, int refresh)
        {
            Identity = identity;
            Refresh = refresh;
        }

        internal static TvProfile ForMode(DisplayMode mode)
        {
            if (mode == DisplayMode.Tv) return Loft;
            if (mode == DisplayMode.C6H) return C6H;
            return null;
        }
    }

    internal sealed class MonitorProfile
    {
        internal const string NativeProductId = "DELA2F9";
        internal const string DualProductId = "DELA2FA";
        public readonly int Width;
        public readonly int Height;
        public readonly int Refresh;
        public readonly int Limit;

        private MonitorProfile(int width, int height, int refresh, int limit)
        {
            Width = width; Height = height; Refresh = refresh; Limit = limit;
        }

        public static bool IsMonitor(DisplayMode mode)
        {
            return mode == DisplayMode.Alienware || mode == DisplayMode.Alienware330 || mode == DisplayMode.Alienware4K;
        }

        public static MonitorProfile Get(DisplayMode mode)
        {
            if (mode == DisplayMode.Alienware) return new MonitorProfile(5120, 2160, 165, 162);
            if (mode == DisplayMode.Alienware330) return new MonitorProfile(2560, 1080, 330, 327);
            if (mode == DisplayMode.Alienware4K) return new MonitorProfile(3840, 2160, 165, 162);
            throw new ArgumentException("Not an Alienware profile: " + mode);
        }
    }

    internal sealed class ControllerState
    {
        public DisplayMode Mode = DisplayMode.Alienware;
        public DisplayMode TransitionDestination = DisplayMode.Alienware;
        public bool AwaitingMonitor;
        public string StreamClient = "";
        public int StreamWidth;
        public int StreamHeight;
        public int StreamFps;
        public bool StreamHdr;
        public DateTime StreamStartedUtc = DateTime.MinValue;
        public bool SawSunshineUdp;

        public ControllerState Clone()
        {
            return (ControllerState)MemberwiseClone();
        }

        internal ControllerState ForProfile(DisplayMode mode, bool awaitingMonitor = false)
        {
            ControllerState completed = Clone();
            completed.Mode = mode; completed.TransitionDestination = mode;
            completed.AwaitingMonitor = mode == DisplayMode.Vdd && awaitingMonitor;
            if (mode != DisplayMode.Stream) completed.ClearStreamMetadata();
            return completed;
        }

        public void ClearStreamMetadata()
        {
            StreamClient = "";
            StreamWidth = 0;
            StreamHeight = 0;
            StreamFps = 0;
            StreamHdr = false;
            StreamStartedUtc = DateTime.MinValue;
            SawSunshineUdp = false;
        }

        public static ControllerState Load()
        {
            ControllerState state = new ControllerState();
            string path = Paths.StateFile;
            if (!File.Exists(path)) return state;

            return Parse(File.ReadAllLines(path));
        }

        internal static ControllerState Parse(IEnumerable<string> lines)
        {
            ControllerState state = new ControllerState();
            foreach (string rawLine in lines)
            {
                int separator = rawLine.IndexOf('=');
                if (separator <= 0) continue;
                string key = rawLine.Substring(0, separator).Trim();
                string value = rawLine.Substring(separator + 1).Trim();
                if (key.Equals("Mode", StringComparison.OrdinalIgnoreCase))
                {
                    DisplayMode parsed;
                    if (Enum.TryParse<DisplayMode>(value, true, out parsed)) state.Mode = parsed;
                }
                else if (key.Equals("TransitionDestination", StringComparison.OrdinalIgnoreCase))
                {
                    DisplayMode parsed;
                    if (Enum.TryParse<DisplayMode>(value, true, out parsed)) state.TransitionDestination = parsed;
                }
                else if (key.Equals("StreamClient", StringComparison.OrdinalIgnoreCase)) state.StreamClient = value;
                else if (key.Equals("AwaitingMonitor", StringComparison.OrdinalIgnoreCase)) bool.TryParse(value, out state.AwaitingMonitor);
                else if (key.Equals("StreamWidth", StringComparison.OrdinalIgnoreCase)) int.TryParse(value, out state.StreamWidth);
                else if (key.Equals("StreamHeight", StringComparison.OrdinalIgnoreCase)) int.TryParse(value, out state.StreamHeight);
                else if (key.Equals("StreamFps", StringComparison.OrdinalIgnoreCase)) int.TryParse(value, out state.StreamFps);
                else if (key.Equals("StreamHdr", StringComparison.OrdinalIgnoreCase)) bool.TryParse(value, out state.StreamHdr);
                else if (key.Equals("StreamStartedUtc", StringComparison.OrdinalIgnoreCase)) DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out state.StreamStartedUtc);
                else if (key.Equals("SawSunshineUdp", StringComparison.OrdinalIgnoreCase)) bool.TryParse(value, out state.SawSunshineUdp);
            }
            return state;
        }

        public void Save()
        {
            Directory.CreateDirectory(Paths.DataDirectory);
            string[] lines = new string[]
            {
                "Mode=" + Mode,
                "TransitionDestination=" + TransitionDestination,
                "AwaitingMonitor=" + AwaitingMonitor,
                "StreamClient=" + StreamClient,
                "StreamWidth=" + StreamWidth.ToString(CultureInfo.InvariantCulture),
                "StreamHeight=" + StreamHeight.ToString(CultureInfo.InvariantCulture),
                "StreamFps=" + StreamFps.ToString(CultureInfo.InvariantCulture),
                "StreamHdr=" + StreamHdr.ToString(CultureInfo.InvariantCulture),
                "StreamStartedUtc=" + StreamStartedUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
                "SawSunshineUdp=" + SawSunshineUdp.ToString(CultureInfo.InvariantCulture)
            };
            string temporary = Paths.StateFile + ".tmp";
            File.WriteAllLines(temporary, lines, Encoding.UTF8);
            if (File.Exists(Paths.StateFile)) File.Delete(Paths.StateFile);
            File.Move(temporary, Paths.StateFile);
        }
    }

    internal static class Paths
    {
        // Sunshine preparation commands and the interactive tray can run under
        // different Windows accounts. Keep one state/log location beside the
        // deployed executable so both contexts observe the same controller state.
        public static readonly string DataDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
        public static readonly string StateFile = Path.Combine(DataDirectory, "state.ini");
        public static readonly string LogFile = Path.Combine(DataDirectory, "controller.log");
        public const string RtssDirectory = @"C:\Program Files (x86)\RivaTuner Statistics Server";
        public static readonly string RtssExecutable = Path.Combine(RtssDirectory, "RTSS.exe");
#if RTSS_X86
        public static readonly string RtssHooks = Path.Combine(RtssDirectory, "RTSSHooks.dll");
#else
        public static readonly string RtssHooks = Path.Combine(RtssDirectory, "RTSSHooks64.dll");
#endif
    }

    internal static class Logger
    {
        private static readonly object Sync = new object();

        public static void Info(string message) { Write("INFO", message, null); }
        public static void Warning(string message) { Write("WARN", message, null); }
        public static void Error(string message, Exception error) { Write("ERROR", message, error); }

        private static void Write(string level, string message, Exception error)
        {
            try
            {
                lock (Sync)
                {
                    Directory.CreateDirectory(Paths.DataDirectory);
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " [" + level + "] " + message;
                    if (error != null) line += Environment.NewLine + error;
                    File.AppendAllText(Paths.LogFile, line + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    internal sealed class DisplayTarget
    {
        public NativeMethods.DISPLAYCONFIG_PATH_INFO Path;
        public string FriendlyName;
        public string DevicePath;
        public string GdiName;
        public bool Active;
        public bool Available;
        public bool HdrQuerySucceeded;
        public bool HdrSupported;
        public bool HdrEnabled;
        public int Width;
        public int Height;
        public int RefreshRate;

        public DisplayMode? HardwareMonitorMode
        {
            get
            {
                string upper = (DevicePath ?? "").ToUpperInvariant();
                if (upper.Contains("DISPLAY#" + MonitorProfile.NativeProductId + "#")) return DisplayMode.Alienware;
                if (upper.Contains("DISPLAY#" + MonitorProfile.DualProductId + "#")) return DisplayMode.Alienware330;
                return null;
            }
        }

        public string Identity
        {
            get
            {
                string upper = (DevicePath ?? "").ToUpperInvariant();
                if (upper.Contains("DISPLAY#MTT1337")) return "VDD";
                // AW3926QW native and DisplayPort DUAL expose different EDIDs.
                // Keep exact product boundaries; the retired AW3423DW stays excluded.
                if (HardwareMonitorMode.HasValue) return "Alienware";
                // Match the direct C6H before the older LG and soundbar routes.
                if (upper.Contains("DISPLAY#" + TvProfile.C6HProductId + "#")) return TvProfile.C6H.Identity;
                if (upper.Contains("DISPLAY#GSM") || upper.Contains("DISPLAY#SAM721B") ||
                    (FriendlyName ?? "").IndexOf("LG", StringComparison.OrdinalIgnoreCase) >= 0) return TvProfile.Loft.Identity;
                return "Other";
            }
        }
    }

    // This follows the user's physical OSD choice only while a monitor profile is
    // already selected. It never selects a monitor from TV/VDD/Stream recovery.
    internal sealed class MonitorHardwareTracker
    {
        private DisplayMode? pendingMode;
        private string pendingDevice;
        private DateTime pendingSince;
        private DateTime nextAttempt;

        internal static DisplayMode? FindMode(ControllerState state, IEnumerable<DisplayTarget> displays)
        {
            if (state == null || !MonitorProfile.IsMonitor(state.Mode)) return null;
            List<DisplayTarget> active = displays.Where(delegate(DisplayTarget d) { return d.Active && d.Identity == "Alienware"; }).ToList();
            if (active.Count != 1) return null;
            DisplayTarget target = active[0];
            DisplayMode? observed = target.HardwareMonitorMode;
            if (!target.Available || !target.HdrQuerySucceeded || !target.HdrSupported || !observed.HasValue || observed.Value == state.Mode)
                return null;
            // Centered 4K shares the native EDID; seeing that EDID must not cancel
            // its explicit selection. A real native->DUAL hardware change can.
            if (state.Mode == DisplayMode.Alienware4K && observed.Value == DisplayMode.Alienware) return null;
            MonitorProfile profile = MonitorProfile.Get(observed.Value);
            bool geometry = target.Width == profile.Width && target.Height == profile.Height;
            // The native EDID can remember a previously selected centered-4K desktop.
            // Returning from DUAL still chooses stock/native, never automatic 4K.
            if (observed.Value == DisplayMode.Alienware && target.Width == 3840 && target.Height == 2160) geometry = true;
            if (!geometry || Math.Abs(target.RefreshRate - profile.Refresh) > 1) return null;
            return observed;
        }

        internal DisplayMode? Observe(ControllerState state, IList<DisplayTarget> displays, DateTime now, out bool pending)
        {
            DisplayMode? candidate = FindMode(state, displays);
            pending = candidate.HasValue;
            if (!pending)
            {
                pendingMode = null; pendingDevice = null;
                return null;
            }
            string device = displays.First(delegate(DisplayTarget d) { return d.Active && d.Identity == "Alienware"; }).DevicePath;
            if (pendingMode != candidate || pendingDevice != device || now < pendingSince)
            {
                pendingMode = candidate; pendingDevice = device; pendingSince = now; nextAttempt = now;
                return null;
            }
            if (now - pendingSince < TimeSpan.FromSeconds(2) || now < nextAttempt) return null;
            nextAttempt = now.AddSeconds(6);
            return candidate;
        }
    }

    internal static class DisplayRecovery
    {
        internal static bool NativeMonitorAvailable(IEnumerable<DisplayTarget> displays)
        {
            return displays.Any(delegate(DisplayTarget d) {
                return d.Available && d.HardwareMonitorMode == DisplayMode.Alienware;
            });
        }

        internal static bool IsAwaitingMonitor(ControllerState state)
        {
            return state.Mode == DisplayMode.Vdd && state.AwaitingMonitor;
        }

        public static int Restore(Func<DisplayMode, bool> available, Func<DisplayMode, int> apply)
        {
            foreach (DisplayMode mode in new DisplayMode[] { DisplayMode.Alienware, DisplayMode.Vdd })
            {
                if (!available(mode)) continue;
                if (apply(mode) == 0) return 0;
            }
            return 10;
        }
    }

    internal sealed class MonitorReturnTracker
    {
        private string pending;
        private DateTime since;
        private DateTime nextAttempt;

        internal bool Observe(ControllerState state, IList<DisplayTarget> displays, DateTime now)
        {
            if (!DisplayRecovery.IsAwaitingMonitor(state)) { pending = null; return false; }
            bool native = DisplayRecovery.NativeMonitorAvailable(displays);
            string candidate = native ? "native" : Controller.IsTopologyCorrect(state, displays) ? null : "virtual";
            if (candidate == null) { pending = null; return false; }
            if (pending != candidate || now < since)
            {
                pending = candidate; since = now; nextAttempt = now;
                return false;
            }
            if (now - since < TimeSpan.FromSeconds(native ? 2 : 5) || now < nextAttempt) return false;
            nextAttempt = now.AddSeconds(6);
            return true;
        }
    }

    internal static class Controller
    {
        public static int RunLocked(Func<int> action)
        {
            using (Mutex mutex = new Mutex(false, @"Local\GamingDisplayController.Operation"))
            {
                if (!mutex.WaitOne(TimeSpan.FromSeconds(30)))
                {
                    Console.Error.WriteLine("Display controller is busy.");
                    return 20;
                }
                try { return action(); }
                finally { mutex.ReleaseMutex(); }
            }
        }

        public static string ValidateEnvironment()
        {
            StringBuilder output = new StringBuilder();
            List<DisplayTarget> displays = DisplayManager.EnumerateAllTargets();
            output.AppendLine("DisplayConfig query: PASS");
            try
            {
                DisplayManager.ValidateCurrentConfiguration();
                output.AppendLine("Current topology round-trip validation: PASS");
            }
            catch (Exception ex)
            {
                output.AppendLine("Current topology round-trip validation: FAIL (" + ex.Message + ")");
            }
            foreach (string identity in new string[] { TvProfile.Loft.Identity, TvProfile.C6H.Identity, "Alienware", "VDD" })
            {
                bool available = displays.Any(delegate(DisplayTarget d) { return d.Identity == identity && d.Available; });
                output.AppendLine(identity + " target available: " + available);
                if (!available)
                {
                    output.AppendLine(identity + "-only topology validation: SKIP (not available)");
                    continue;
                }
                try
                {
                    DisplayManager.ValidateOnly(identity);
                    output.AppendLine(identity + "-only topology validation: PASS");
                }
                catch (Exception ex)
                {
                    output.AppendLine(identity + "-only topology validation: FAIL (" + ex.Message + ")");
                }
            }
            output.AppendLine("RTSS installed: " + (File.Exists(Paths.RtssExecutable) && File.Exists(Paths.RtssHooks)));
            output.AppendLine("State directory writable: " + CanWriteDataDirectory());
            return output.ToString().TrimEnd();
        }

        private static bool CanWriteDataDirectory()
        {
            try
            {
                Directory.CreateDirectory(Paths.DataDirectory);
                string file = Path.Combine(Paths.DataDirectory, "write-test.tmp");
                File.WriteAllText(file, "ok");
                File.Delete(file);
                return true;
            }
            catch { return false; }
        }

        public static string GetStatus(bool json)
        {
            ControllerState state = ControllerState.Load();
            List<DisplayTarget> displays = DisplayManager.EnumerateAllTargets();
            if (!json)
            {
                StringBuilder text = new StringBuilder();
                text.AppendLine("Controller state: " + state.Mode);
                if (state.AwaitingMonitor) text.AppendLine("Recovery target: native Alienware (waiting; virtual display is temporary)");
                if (state.Mode == DisplayMode.Stream)
                {
                    text.AppendLine("Stream: " + state.StreamClient + " " + state.StreamWidth + "x" + state.StreamHeight + "@" + state.StreamFps + " HDR=" + state.StreamHdr);
                }
                foreach (DisplayTarget display in displays.Where(delegate(DisplayTarget d) { return d.Active || d.Available; }))
                {
                    text.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "{0,-10} active={1,-5} available={2,-5} gdi={3,-12} mode={4}x{5}@{6} HDR={7}/{8} name={9}",
                        display.Identity, display.Active, display.Available, display.GdiName ?? "-", display.Width, display.Height, display.RefreshRate,
                        display.HdrQuerySucceeded ? display.HdrSupported.ToString() : "?",
                        display.HdrQuerySucceeded ? display.HdrEnabled.ToString() : "?",
                        display.FriendlyName));
                    text.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "           path source={0}:{1} target={2}:{3} sourceMode=0x{4:X8} targetMode=0x{5:X8} flags=0x{6:X8}",
                        display.Path.sourceInfo.adapterId, display.Path.sourceInfo.id,
                        display.Path.targetInfo.adapterId, display.Path.targetInfo.id,
                        display.Path.sourceInfo.modeInfoIdx, display.Path.targetInfo.modeInfoIdx, display.Path.flags));
                }
                return text.ToString().TrimEnd();
            }

            StringBuilder result = new StringBuilder();
            result.Append("{\"state\":\"").Append(EscapeJson(state.Mode.ToString())).Append("\",\"awaitingMonitor\":")
                .Append(state.AwaitingMonitor ? "true" : "false").Append(",\"displays\":[");
            bool first = true;
            foreach (DisplayTarget display in displays.Where(delegate(DisplayTarget d) { return d.Active || d.Available; }))
            {
                if (!first) result.Append(',');
                first = false;
                result.Append("{\"identity\":\"").Append(EscapeJson(display.Identity)).Append("\"");
                result.Append(",\"active\":").Append(display.Active ? "true" : "false");
                result.Append(",\"available\":").Append(display.Available ? "true" : "false");
                result.Append(",\"gdi\":\"").Append(EscapeJson(display.GdiName ?? "")).Append("\"");
                result.Append(",\"width\":").Append(display.Width);
                result.Append(",\"height\":").Append(display.Height);
                result.Append(",\"refresh\":").Append(display.RefreshRate);
                result.Append(",\"hdrSupported\":").Append(display.HdrQuerySucceeded ? (display.HdrSupported ? "true" : "false") : "null");
                result.Append(",\"hdrEnabled\":").Append(display.HdrQuerySucceeded ? (display.HdrEnabled ? "true" : "false") : "null");
                result.Append(",\"name\":\"").Append(EscapeJson(display.FriendlyName ?? "")).Append("\"");
                result.Append(",\"devicePath\":\"").Append(EscapeJson(display.DevicePath ?? "")).Append("\"}");
            }
            result.Append("]}");
            return result.ToString();
        }

        private static string EscapeJson(string value)
        {
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        public static int SetMode(DisplayMode mode, bool persist, string reason, bool awaitingMonitor = false)
        {
            if (mode == DisplayMode.Stream || mode == DisplayMode.Transition) throw new ArgumentException("Use stream-start for Stream mode.");

            int width;
            int height;
            int refresh;
            int limit;
            bool hdr;
            string identity;
            switch (mode)
            {
                case DisplayMode.Tv:
                case DisplayMode.C6H:
                    TvProfile tv = TvProfile.ForMode(mode);
                    identity = tv.Identity; width = TvProfile.Width; height = TvProfile.Height;
                    refresh = tv.Refresh; limit = tv.Limit; hdr = true;
                    // Selecting an unplugged TV must not trigger a reset of the current display.
                    try
                    {
                        if (!DisplayManager.EnumerateAllTargets().Any(d => d.Identity == identity && (d.Available || d.Active)))
                            throw new InvalidOperationException(identity + " is not connected.");
                    }
                    catch (Exception ex)
                    {
                        Logger.Error("Cannot select " + identity + ". The current display was left unchanged.", ex);
                        Console.Error.WriteLine(ex.Message);
                        return 10;
                    }
                    break;
                case DisplayMode.Alienware:
                case DisplayMode.Alienware330:
                case DisplayMode.Alienware4K:
                    MonitorProfile profile = MonitorProfile.Get(mode);
                    identity = "Alienware"; width = profile.Width; height = profile.Height;
                    refresh = profile.Refresh; limit = profile.Limit; hdr = true; break;
                case DisplayMode.Vdd:
                    identity = "VDD"; width = 1920; height = 1080; refresh = 120; limit = 120; hdr = false; break;
                default:
                    throw new ArgumentOutOfRangeException("mode");
            }

            return ApplyProfile(mode, identity, width, height, refresh, hdr, limit, persist, reason, awaitingMonitor);
        }

        internal static bool SnapshotMatchesState(ActiveDisplayConfiguration snapshot, ControllerState state)
        {
            if (snapshot == null || snapshot.Identity != DesiredIdentity(state.Mode)) return false;
            int width, height, refresh;
            bool hdr;
            if (MonitorProfile.IsMonitor(state.Mode))
            {
                MonitorProfile profile = MonitorProfile.Get(state.Mode);
                width = profile.Width; height = profile.Height; refresh = profile.Refresh; hdr = true;
            }
            else if (TvProfile.ForMode(state.Mode) != null)
            {
                width = TvProfile.Width; height = TvProfile.Height; refresh = TvProfile.ForMode(state.Mode).Refresh; hdr = true;
            }
            else if (state.Mode == DisplayMode.Stream || state.Mode == DisplayMode.Vdd)
            {
                width = state.Mode == DisplayMode.Stream ? state.StreamWidth : 1920;
                height = state.Mode == DisplayMode.Stream ? state.StreamHeight : 1080;
                refresh = state.Mode == DisplayMode.Stream ? state.StreamFps : 120;
                hdr = state.Mode == DisplayMode.Stream && state.StreamHdr;
            }
            else return false;
            try
            {
                int sourceIndex, targetIndex;
                snapshot.GetModeIndexes(out sourceIndex, out targetIndex);
                NativeMethods.DISPLAYCONFIG_SOURCE_MODE source = snapshot.Modes[sourceIndex].sourceMode;
                NativeMethods.DISPLAYCONFIG_RATIONAL rate = snapshot.Modes[targetIndex].targetMode.targetVideoSignalInfo.vSyncFreq;
                NativeMethods.DISPLAYCONFIG_RATIONAL pathRate = snapshot.Paths[0].targetInfo.refreshRate;
                if (source.width != width || source.height != height || snapshot.Hdr != hdr || rate.Denominator == 0 ||
                    pathRate.Denominator == 0 || Math.Abs((double)rate.Numerator / rate.Denominator - refresh) > 1 ||
                    Math.Abs((double)pathRate.Numerator / pathRate.Denominator - refresh) > 1) return false;
                if (state.Mode == DisplayMode.Alienware4K) snapshot.RequireCentered4K(false);
                return true;
            }
            catch (InvalidOperationException) { return false; }
        }

        private static int ApplyProfile(DisplayMode finalMode, string identity, int width, int height, int refresh, bool hdr, int limit, bool persist, string reason, bool awaitingMonitor = false)
        {
            ControllerState original = ControllerState.Load();
            // Source/target separation and scaling need an exact snapshot for rollback.
            // Capture before persisting Transition or making any display changes.
            ActiveDisplayConfiguration originalConfiguration = null;
            if (finalMode == DisplayMode.Alienware4K || original.Mode == DisplayMode.Alienware4K)
            {
                try { originalConfiguration = DisplayManager.CaptureActiveConfiguration(); }
                catch (Exception snapshotError)
                {
                    Logger.Error("Could not capture scaling rollback snapshot", snapshotError);
                    if (finalMode == DisplayMode.Alienware4K)
                    {
                        Console.Error.WriteLine("Centered 4K requires a valid rollback snapshot; no transition was started.");
                        return 10;
                    }
                    // A disappeared optional monitor must not prevent TV/VDD recovery.
                    // Its profile remains the best-effort rollback if a snapshot is unavailable.
                }
            }
            if (originalConfiguration != null && !SnapshotMatchesState(originalConfiguration, original))
            {
                Logger.Warning("Actual display configuration does not match the saved original profile; exact snapshot rollback is unavailable.");
                if (finalMode == DisplayMode.Alienware4K)
                {
                    Console.Error.WriteLine("Select/reapply a standard profile before centered 4K; no transition was started.");
                    return 10;
                }
                originalConfiguration = null;
            }
            ControllerState transition = original.Clone();
            transition.Mode = DisplayMode.Transition;
            transition.TransitionDestination = finalMode;
            transition.AwaitingMonitor = awaitingMonitor;
            transition.Save();
            Logger.Info("Transition requested: " + identity + " " + width + "x" + height + "@" + refresh + " HDR=" + hdr + " reason=" + reason);

            try
            {
                DisplayManager.ActivateOnly(identity);
                if (MonitorProfile.IsMonitor(finalMode) || finalMode == DisplayMode.C6H)
                    DisplayManager.RequireAdvertisedMode(identity,
                        finalMode == DisplayMode.Alienware4K ? 5120 : width, height, refresh);
                DisplayManager.SetActiveMode(identity, finalMode == DisplayMode.Alienware4K ? 5120 : width, height, refresh);
                DisplayManager.SetHdr(identity, hdr);
                ActiveDisplayConfiguration centeredConfiguration = null;
                if (finalMode == DisplayMode.Alienware4K)
                    centeredConfiguration = DisplayManager.ApplyCentered4K();
                if (finalMode == DisplayMode.Alienware4K)
                    DisplayManager.VerifyCentered4K(centeredConfiguration);
                else
                    DisplayManager.Verify(identity, width, height, refresh, hdr, TimeSpan.FromSeconds(6));

                try
                {
                    RtssManager.SetLimit(limit);
                }
                catch (Exception capError)
                {
                    // A frame-cap failure must not strand the machine in an otherwise
                    // healthy display transition. It is reported and retried when the
                    // profile is next applied.
                    Logger.Error("Display transition succeeded, but RTSS cap failed", capError);
                    Console.Error.WriteLine("Warning: display profile is active, but RTSS cap failed: " + capError.Message);
                }

                ControllerState completed = ControllerState.Load().ForProfile(finalMode, awaitingMonitor);
                if (persist) completed.Save();
                Logger.Info("Transition verified: " + finalMode);
                Console.WriteLine("Active profile: " + finalMode + " (" + width + "x" + height + "@" + refresh + ", HDR=" + hdr + ", cap=" + limit + ")");
                return 0;
            }
            catch (Exception ex)
            {
                Logger.Error("Transition failed: " + finalMode, ex);
                BestEffortRestore(original, originalConfiguration);
                Console.Error.WriteLine("Failed to apply " + finalMode + ": " + ex.Message);
                return 10;
            }
        }

        private static void BestEffortRestore(ControllerState original, ActiveDisplayConfiguration originalConfiguration)
        {
            try
            {
                string identity;
                int width;
                int height;
                int refresh;
                int limit;
                bool hdr;

                if (MonitorProfile.IsMonitor(original.Mode))
                {
                    MonitorProfile profile = MonitorProfile.Get(original.Mode);
                    identity = "Alienware"; width = profile.Width; height = profile.Height;
                    refresh = profile.Refresh; limit = profile.Limit; hdr = true;
                }
                else if (original.Mode == DisplayMode.Vdd || original.Mode == DisplayMode.Stream)
                {
                    identity = "VDD";
                    width = original.StreamWidth > 0 ? original.StreamWidth : 1920;
                    height = original.StreamHeight > 0 ? original.StreamHeight : 1080;
                    refresh = original.StreamFps > 0 ? original.StreamFps : 120;
                    limit = refresh;
                    hdr = original.Mode == DisplayMode.Stream && original.StreamHdr;
                }
                else
                {
                    TvProfile tv = TvProfile.ForMode(original.Mode);
                    if (tv == null) throw new InvalidOperationException("No rollback profile for " + original.Mode);
                    identity = tv.Identity; width = TvProfile.Width; height = TvProfile.Height;
                    refresh = tv.Refresh; limit = tv.Limit; hdr = true;
                }

                if (originalConfiguration != null)
                    DisplayManager.RestoreConfiguration(originalConfiguration);
                else
                {
                    DisplayManager.ActivateOnly(identity);
                    DisplayManager.SetActiveMode(identity, original.Mode == DisplayMode.Alienware4K ? 5120 : width, height, refresh);
                    DisplayManager.SetHdr(identity, hdr);
                    if (original.Mode == DisplayMode.Alienware4K) DisplayManager.ApplyCentered4K();
                    DisplayManager.Verify(identity, width, height, refresh, hdr, TimeSpan.FromSeconds(6));
                    if (original.Mode == DisplayMode.Alienware4K) DisplayManager.VerifyCentered4K();
                }
                try { RtssManager.SetLimit(limit); }
                catch (Exception capError) { Logger.Error("RTSS rollback cap failed", capError); }
                original.Save();
                Logger.Info("Rollback verified: " + original.Mode);
            }
            catch (Exception rollbackError)
            {
                original.Save();
                Logger.Error("Rollback failed; saved the last known controller state", rollbackError);
            }
        }

        public static int StreamStart()
        {
            ControllerState state = ControllerState.Load();
            if (state.Mode == DisplayMode.Stream)
            {
                Console.Error.WriteLine("A streaming display mode is already active.");
                return 21;
            }

            StreamRequest request;
            try { request = StreamRequest.FromEnvironment(); }
            catch (Exception ex)
            {
                Logger.Error("Invalid stream request", ex);
                Console.Error.WriteLine(ex.Message);
                return 22;
            }

            Logger.Info("Stream request: profile=" + request.ClientName + " mode=" + request.Width + "x" + request.Height + "@" + request.Fps + " HDR=" + request.Hdr);
            int result = ApplyProfile(DisplayMode.Stream, "VDD", request.Width, request.Height, request.Fps, request.Hdr, request.Fps, false, "sunshine:" + request.ClientName);
            if (result != 0)
            {
                Logger.Warning("Stream setup failed; restoring an available display.");
                RestoreAvailableDisplay("stream-start-rollback");
                return result;
            }

            ControllerState streaming = ControllerState.Load();
            streaming.Mode = DisplayMode.Stream;
            streaming.AwaitingMonitor = false;
            streaming.TransitionDestination = DisplayMode.Stream;
            streaming.StreamClient = request.ClientName;
            streaming.StreamWidth = request.Width;
            streaming.StreamHeight = request.Height;
            streaming.StreamFps = request.Fps;
            streaming.StreamHdr = request.Hdr;
            streaming.StreamStartedUtc = DateTime.UtcNow;
            streaming.SawSunshineUdp = false;
            streaming.Save();
            return 0;
        }

        public static int StreamEnd()
        {
            Logger.Info("Stream end requested; restoring native Alienware, or temporary VDD while waiting for it, after settle delay.");
            Thread.Sleep(3000);
            return RestoreAvailableDisplay("stream-end");
        }

        private static int RestoreAvailableDisplay(string reason)
        {
            // All automatic recovery targets native Alienware. Establish a temporary
            // VDD rollback state first, so failed recovery can never reselect a powered-off
            // HDMI endpoint or restore a finished Stream state. This intent survives reboot.
            ControllerState waiting = ControllerState.Load().ForProfile(DisplayMode.Vdd, true);
            waiting.Save();
            Logger.Info("Recovery target is native Alienware; VDD is temporary; TV is manual-only. reason=" + reason);
            int result = DisplayRecovery.Restore(
                delegate(DisplayMode mode)
                {
                    string identity = DesiredIdentity(mode);
                    List<DisplayTarget> displays = DisplayManager.EnumerateAllTargets();
                    bool available = mode == DisplayMode.Alienware ? DisplayRecovery.NativeMonitorAvailable(displays) :
                        displays.Any(delegate(DisplayTarget d) { return d.Identity == identity && d.Available; });
                    if (!available) Logger.Warning("Recovery skipped unavailable display: " + identity);
                    return available;
                },
                delegate(DisplayMode mode)
                {
                    int applied = SetMode(mode, true, reason, mode == DisplayMode.Vdd);
                    if (applied != 0) Logger.Warning("Recovery could not apply " + mode + "; trying the next display.");
                    return applied;
                });

            if (result != 0)
            {
                ControllerState.Load().ForProfile(DisplayMode.Vdd, true).Save();
                Logger.Warning("Recovery could not activate monitor or VDD; retaining pending native-monitor target for retry.");
            }
            return result;
        }

        public static int RetryPendingMonitor()
        {
            try
            {
                ControllerState state = ControllerState.Load();
                if (!DisplayRecovery.IsAwaitingMonitor(state)) return 0;
                List<DisplayTarget> displays = DisplayManager.EnumerateAllTargets();
                if (DisplayRecovery.NativeMonitorAvailable(displays))
                {
                    if (SetMode(DisplayMode.Alienware, true, "pending-monitor-return") == 0) return 0;
                    Logger.Warning("Native monitor return could not be applied yet; retaining temporary VDD and retry intent.");
                }
                // Recheck after a failed activation. Do not repeatedly reset an already
                // correct virtual output, or abandon the target when the monitor is off.
                state = ControllerState.Load();
                if (DisplayRecovery.IsAwaitingMonitor(state) && !IsTopologyCorrect(state))
                    SetMode(DisplayMode.Vdd, true, "pending-monitor-safety", true);
                return 0; // Waiting/retrying is expected, not a repeating failure balloon.
            }
            catch (Exception ex)
            {
                Logger.Error("Pending native-monitor recovery will retry", ex);
                return 0;
            }
        }

        public static int Reapply()
        {
            ControllerState state = ControllerState.Load();
            if (DisplayRecovery.IsAwaitingMonitor(state)) return RetryPendingMonitor();
            if (state.Mode == DisplayMode.Stream)
            {
                return ApplyProfile(DisplayMode.Stream, "VDD", state.StreamWidth, state.StreamHeight, state.StreamFps, state.StreamHdr, state.StreamFps, true, "reapply");
            }
            if (state.Mode == DisplayMode.Transition)
            {
                Logger.Warning("Incomplete transition found; restoring an available display.");
                return RestoreAvailableDisplay("transition-recovery");
            }
            return SetMode(state.Mode, true, "reapply");
        }

        public static int SyncMonitorHardwareMode(DisplayMode expected)
        {
            // RunLocked is held by the tray worker. Recheck fresh state here so
            // an observation queued before a TV/stream/manual-4K selection is harmless.
            try
            {
                ControllerState state = ControllerState.Load();
                List<DisplayTarget> displays = DisplayManager.EnumerateAllTargets();
                if (MonitorHardwareTracker.FindMode(state, displays) != expected) return 0;
                MonitorProfile profile = MonitorProfile.Get(expected);
                Logger.Info("Monitor hardware mode synchronization requested: " + state.Mode + " -> " + expected);
                if (displays.Count(delegate(DisplayTarget d) { return d.Active; }) != 1)
                    DisplayManager.ActivateOnly("Alienware");
                displays = DisplayManager.EnumerateAllTargets();
                if (MonitorHardwareTracker.FindMode(state, displays) != expected) return 0;
                DisplayTarget target = displays.Single(delegate(DisplayTarget d) { return d.Active && d.Identity == "Alienware"; });
                if (target.Width != profile.Width || target.Height != profile.Height || Math.Abs(target.RefreshRate - profile.Refresh) > 1)
                {
                    DisplayManager.RequireAdvertisedMode("Alienware", profile.Width, profile.Height, profile.Refresh);
                    DisplayManager.SetActiveMode("Alienware", profile.Width, profile.Height, profile.Refresh);
                    target = DisplayManager.EnumerateAllTargets().Single(delegate(DisplayTarget d) { return d.Active && d.Identity == "Alienware"; });
                }
                if (target.HardwareMonitorMode != expected || !target.HdrQuerySucceeded || !target.HdrSupported)
                    throw new InvalidOperationException("Monitor hardware/HDR state changed during synchronization.");
                if (!target.HdrEnabled) DisplayManager.SetHdr("Alienware", true);
                DisplayManager.Verify("Alienware", profile.Width, profile.Height, profile.Refresh, true, TimeSpan.FromSeconds(6));
                // Save the new preference only after the cap is read back correctly.
                RtssManager.SetLimit(profile.Limit);
                state.Mode = expected; state.TransitionDestination = expected;
                state.ClearStreamMetadata(); state.Save();
                Logger.Info("Monitor hardware mode synchronized: " + expected + " " + profile.Width + "x" + profile.Height +
                    "@" + profile.Refresh + " HDR=True cap=" + profile.Limit);
                return 0;
            }
            catch (Exception ex)
            {
                // The OSD now owns the hardware mode: forcing the old profile back
                // could request a timing it no longer supports. Keep it visible and
                // retry synchronization after the observation cooldown instead.
                Logger.Error("Monitor hardware mode synchronization failed", ex);
                return 10;
            }
        }

        public static int WatchdogRecover()
        {
            ControllerState state = ControllerState.Load();
            if (DisplayRecovery.IsAwaitingMonitor(state)) return RetryPendingMonitor();
            if (state.Mode == DisplayMode.Transition)
            {
                return RestoreAvailableDisplay("stale-transition-watchdog");
            }

            // The timer may have queued this action during a slow HDR transition.
            // Recheck under the operation lock instead of reapplying a completed switch.
            List<DisplayTarget> displays = DisplayManager.EnumerateAllTargets();
            if (MonitorHardwareTracker.FindMode(state, displays).HasValue) return 0;
            if (IsTopologyCorrect(state, displays)) return 0;

            string desired = DesiredIdentity(state.Mode);
            if (TvProfile.ForMode(state.Mode) != null || desired == "Alienware")
            {
                bool available = DisplayManager.EnumerateAllTargets().Any(delegate(DisplayTarget d) { return d.Identity == desired && d.Available; });
                if (!available)
                {
                    Logger.Warning(desired + " path was unavailable for five seconds; restoring an available display.");
                    return RestoreAvailableDisplay("selected-physical-path-unavailable");
                }
            }
            return Reapply();
        }

        internal static string DesiredIdentity(DisplayMode mode)
        {
            TvProfile tv = TvProfile.ForMode(mode);
            if (tv != null) return tv.Identity;
            if (MonitorProfile.IsMonitor(mode)) return "Alienware";
            if (mode == DisplayMode.Vdd || mode == DisplayMode.Stream) return "VDD";
            return "";
        }

        public static bool IsTopologyCorrect(ControllerState state)
        {
            return IsTopologyCorrect(state, DisplayManager.EnumerateAllTargets());
        }

        internal static bool IsTopologyCorrect(ControllerState state, IEnumerable<DisplayTarget> displays)
        {
            string desired = DesiredIdentity(state.Mode);
            if (desired.Length == 0) return true;
            List<DisplayTarget> active = displays.Where(delegate(DisplayTarget d) { return d.Active; }).ToList();
            return active.Count == 1 && active[0].Identity == desired;
        }
    }

    internal sealed class StreamRequest
    {
        public string ClientName;
        public int Width;
        public int Height;
        public int Fps;
        public bool Hdr;

        public static StreamRequest FromEnvironment()
        {
            StreamRequest request = new StreamRequest();
            request.ClientName = Environment.GetEnvironmentVariable("SUNSHINE_CLIENT_NAME") ?? "";
            int width;
            int height;
            int fps;
            bool hdr;
            if (!int.TryParse(Environment.GetEnvironmentVariable("SUNSHINE_CLIENT_WIDTH"), NumberStyles.Integer, CultureInfo.InvariantCulture, out width)) throw new InvalidOperationException("Sunshine did not provide a valid client width.");
            if (!int.TryParse(Environment.GetEnvironmentVariable("SUNSHINE_CLIENT_HEIGHT"), NumberStyles.Integer, CultureInfo.InvariantCulture, out height)) throw new InvalidOperationException("Sunshine did not provide a valid client height.");
            double fpsValue;
            if (!double.TryParse(Environment.GetEnvironmentVariable("SUNSHINE_CLIENT_FPS"), NumberStyles.Float, CultureInfo.InvariantCulture, out fpsValue)) throw new InvalidOperationException("Sunshine did not provide a valid client FPS.");
            fps = (int)Math.Round(fpsValue);
            string hdrValue = (Environment.GetEnvironmentVariable("SUNSHINE_CLIENT_HDR") ?? "false").Trim();
            hdr = hdrValue.Equals("true", StringComparison.OrdinalIgnoreCase) || hdrValue.Equals("1", StringComparison.OrdinalIgnoreCase) || hdrValue.Equals("enabled", StringComparison.OrdinalIgnoreCase) || hdrValue.Equals("on", StringComparison.OrdinalIgnoreCase);

            bool supportedResolution = (width == 1920 && height == 1080) || (width == 3840 && height == 2160);
            bool supportedFps = fps == 60 || fps == 90 || fps == 120;
            if (!supportedResolution || !supportedFps)
            {
                throw new InvalidOperationException("Unsupported Sunshine client request: " + width + "x" + height + "@" + fps + ". Expected 1080p or 4K at 60, 90, or 120 FPS.");
            }

            if (request.ClientName.Length == 0)
            {
                request.ClientName = width == 3840 && height == 2160 ? "4K client" : hdr ? "1080p HDR client" : "1080p SDR client";
            }

            request.Width = width;
            request.Height = height;
            request.Fps = fps;
            request.Hdr = hdr;
            return request;
        }
    }

    internal sealed class ActiveDisplayConfiguration
    {
        public NativeMethods.DISPLAYCONFIG_PATH_INFO[] Paths;
        public NativeMethods.DISPLAYCONFIG_MODE_INFO[] Modes;
        public string Identity;
        public bool Hdr;
        // Read-only vendor confirmation when NVIDIA reports CCD identity scaling
        // for a smaller desktop inside its native scanout (observed with DSC).
        public uint? NvidiaScaling;

        public ActiveDisplayConfiguration Clone()
        {
            return new ActiveDisplayConfiguration
            {
                Paths = (NativeMethods.DISPLAYCONFIG_PATH_INFO[])Paths.Clone(),
                Modes = (NativeMethods.DISPLAYCONFIG_MODE_INFO[])Modes.Clone(),
                Identity = Identity, Hdr = Hdr, NvidiaScaling = NvidiaScaling
            };
        }

        internal void GetModeIndexes(out int sourceIndex, out int targetIndex)
        {
            if (Paths == null || Paths.Length != 1 || Modes == null)
                throw new InvalidOperationException("Expected one active display configuration.");
            NativeMethods.DISPLAYCONFIG_PATH_INFO path = Paths[0];
            if ((path.flags & NativeMethods.DISPLAYCONFIG_PATH_ACTIVE) == 0 || !path.targetInfo.targetAvailable ||
                (path.flags & NativeMethods.DISPLAYCONFIG_PATH_SUPPORT_VIRTUAL_MODE) != 0)
                throw new InvalidOperationException("Expected an available, active, non-virtual-aware path.");
            if (path.sourceInfo.modeInfoIdx >= Modes.Length || path.targetInfo.modeInfoIdx >= Modes.Length)
                throw new InvalidOperationException("Display configuration contains invalid mode indexes.");
            sourceIndex = (int)path.sourceInfo.modeInfoIdx;
            targetIndex = (int)path.targetInfo.modeInfoIdx;
            NativeMethods.DISPLAYCONFIG_MODE_INFO source = Modes[sourceIndex];
            NativeMethods.DISPLAYCONFIG_MODE_INFO target = Modes[targetIndex];
            if (source.infoType != 1 || target.infoType != 2 || source.id != path.sourceInfo.id ||
                target.id != path.targetInfo.id || !source.adapterId.Equals(path.sourceInfo.adapterId) ||
                !target.adapterId.Equals(path.targetInfo.adapterId))
                throw new InvalidOperationException("Mode entries do not belong to the active path.");
        }

        internal static bool Is165Hz(NativeMethods.DISPLAYCONFIG_RATIONAL rate)
        {
            return rate.Denominator != 0 && Math.Abs((double)rate.Numerator / rate.Denominator - 165) <= 1;
        }

        internal void RequireCentered4K(bool requireNativeSource)
        {
            int sourceIndex, targetIndex;
            GetModeIndexes(out sourceIndex, out targetIndex);
            NativeMethods.DISPLAYCONFIG_SOURCE_MODE source = Modes[sourceIndex].sourceMode;
            NativeMethods.DISPLAYCONFIG_VIDEO_SIGNAL_INFO signal = Modes[targetIndex].targetMode.targetVideoSignalInfo;
            uint expectedWidth = requireNativeSource ? 5120U : 3840U;
            if (Identity != "Alienware" || !Hdr || source.width != expectedWidth || source.height != 2160 ||
                signal.activeSize.cx != 5120 || signal.activeSize.cy != 2160 || !Is165Hz(signal.vSyncFreq) ||
                !Is165Hz(Paths[0].targetInfo.refreshRate))
                throw new InvalidOperationException("Expected AW3926QW native 5K2K/165 signal and the requested desktop size.");
            if (!requireNativeSource && (source.position.x != 0 || source.position.y != 0 ||
                Paths[0].targetInfo.rotation != 1 || !HasConfirmedCentering()))
                throw new InvalidOperationException("Driver did not retain unscaled centered 4K output; refusing stretched 4K.");
        }

        private bool HasConfirmedCentering()
        {
            return Paths[0].targetInfo.scaling == NativeMethods.DISPLAYCONFIG_SCALING_CENTERED ||
                (Paths[0].targetInfo.scaling == 1 && NvidiaScaling == NvidiaDisplayQuery.GpuCentered);
        }

        private bool HasSameScaling(ActiveDisplayConfiguration other)
        {
            if (Paths[0].targetInfo.scaling == other.Paths[0].targetInfo.scaling)
                return NvidiaScaling == other.NvidiaScaling;
            // Only the exact 4K/native/HDR geometry may equate CCD CENTERED with
            // NVIDIA-confirmed GPU no-scaling. Never normalize arbitrary modes.
            try { RequireCentered4K(false); other.RequireCentered4K(false); return true; }
            catch (InvalidOperationException) { return false; }
        }

        internal ActiveDisplayConfiguration CreateCentered4K()
        {
            RequireCentered4K(true);
            ActiveDisplayConfiguration centered = Clone();
            int sourceIndex, targetIndex;
            centered.GetModeIndexes(out sourceIndex, out targetIndex);
            NativeMethods.DISPLAYCONFIG_MODE_INFO source = centered.Modes[sourceIndex];
            source.sourceMode.width = 3840;
            source.sourceMode.height = 2160;
            source.sourceMode.position.x = 0;
            source.sourceMode.position.y = 0;
            centered.Modes[sourceIndex] = source;
            NativeMethods.DISPLAYCONFIG_PATH_INFO path = centered.Paths[0];
            path.targetInfo.scaling = NativeMethods.DISPLAYCONFIG_SCALING_CENTERED;
            centered.Paths[0] = path;
            centered.NvidiaScaling = null;
            return centered;
        }

        internal ActiveDisplayConfiguration CreateRestoreRequest()
        {
            ActiveDisplayConfiguration request = Clone();
            if (Paths[0].targetInfo.scaling == 1 && NvidiaScaling == NvidiaDisplayQuery.GpuCentered)
            {
                RequireCentered4K(false);
                request.Paths[0].targetInfo.scaling = NativeMethods.DISPLAYCONFIG_SCALING_CENTERED;
                request.NvidiaScaling = null;
            }
            return request;
        }

        internal bool HasSamePresentation(ActiveDisplayConfiguration other)
        {
            int source, target, otherSource, otherTarget;
            GetModeIndexes(out source, out target);
            other.GetModeIndexes(out otherSource, out otherTarget);
            NativeMethods.DISPLAYCONFIG_PATH_INFO a = Paths[0];
            NativeMethods.DISPLAYCONFIG_PATH_INFO b = other.Paths[0];
            return Identity == other.Identity && Hdr == other.Hdr &&
                a.sourceInfo.adapterId.Equals(b.sourceInfo.adapterId) && a.sourceInfo.id == b.sourceInfo.id &&
                a.targetInfo.adapterId.Equals(b.targetInfo.adapterId) && a.targetInfo.id == b.targetInfo.id &&
                a.targetInfo.outputTechnology == b.targetInfo.outputTechnology &&
                (a.flags & NativeMethods.DISPLAYCONFIG_PATH_BOOST_REFRESH_RATE) == (b.flags & NativeMethods.DISPLAYCONFIG_PATH_BOOST_REFRESH_RATE) &&
                a.targetInfo.rotation == b.targetInfo.rotation && HasSameScaling(other) &&
                a.targetInfo.refreshRate.Equals(b.targetInfo.refreshRate) &&
                a.targetInfo.scanLineOrdering == b.targetInfo.scanLineOrdering &&
                Modes[source].sourceMode.Equals(other.Modes[otherSource].sourceMode) &&
                Modes[target].targetMode.targetVideoSignalInfo.Equals(other.Modes[otherTarget].targetMode.targetVideoSignalInfo);
        }
    }

    // Read-only subset of NVIDIA's public NVAPI. No vendor display settings are written.
    // ABI references: NVIDIA/nvapi nvapi.h and nvapi_interface.h (MIT licensed).
    internal static class NvidiaDisplayQuery
    {
        public const uint GpuCentered = 3; // NV_SCALING_GPU_SCANOUT_TO_NATIVE
#if RTSS_X86
        private const string Library = "nvapi.dll";
#else
        private const string Library = "nvapi64.dll";
#endif
        [DllImport(Library, EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr QueryInterface(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Initialize();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        private delegate int GetDisplayId(string name, out uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetConfig(ref uint count, IntPtr paths);

        [StructLayout(LayoutKind.Sequential)] internal struct PathInfo
        {
            public uint Version, SourceId, TargetCount;
            public IntPtr Targets, Source;
            public uint Flags;
            public IntPtr Adapter;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct TargetInfo
        {
            public uint DisplayId;
            public IntPtr Details;
            public uint TargetId;
        }
        // NV_TIMING is 96 bytes. Its unused fields are retained as zeroed padding.
        [StructLayout(LayoutKind.Explicit, Size = 128)] internal struct AdvancedTargetInfo
        {
            [FieldOffset(0)] public uint Version;
            [FieldOffset(4)] public uint Rotation;
            [FieldOffset(8)] public uint Scaling;
        }
        private sealed class Functions
        {
            public readonly GetDisplayId DisplayId;
            public readonly GetConfig Config;
            public Functions()
            {
                Check(Function<Initialize>(0x0150e828)(), "initialize");
                DisplayId = Function<GetDisplayId>(0xae457190);
                Config = Function<GetConfig>(0x11abccf8);
            }
        }
        private static readonly Lazy<Functions> Api = new Lazy<Functions>(delegate { return new Functions(); });
        private static T Function<T>(uint id) where T : class
        {
            IntPtr function = QueryInterface(id);
            if (function == IntPtr.Zero) throw new InvalidOperationException("Required NVIDIA query is unavailable.");
            return (T)(object)Marshal.GetDelegateForFunctionPointer(function, typeof(T));
        }
        private static void Check(int code, string operation)
        {
            if (code != 0) throw new InvalidOperationException("NVIDIA " + operation + " query failed: " + code);
        }
        public static uint GetScaling(string gdiName)
        {
            try { return ReadScaling(gdiName); }
            catch (DllNotFoundException ex) { throw new InvalidOperationException("NVIDIA scaling verification is unavailable.", ex); }
            catch (EntryPointNotFoundException ex) { throw new InvalidOperationException("NVIDIA scaling query is unavailable.", ex); }
            catch (BadImageFormatException ex) { throw new InvalidOperationException("NVIDIA API architecture mismatch.", ex); }
        }
        private static uint ReadScaling(string gdiName)
        {
            if (string.IsNullOrEmpty(gdiName)) throw new InvalidOperationException("NVIDIA scaling query requires an active GDI display.");
            Functions api = Api.Value;
            uint displayId;
            Check(api.DisplayId(gdiName, out displayId), "display identity");
            uint count = 0;
            Check(api.Config(ref count, IntPtr.Zero), "path count");
            if (count == 0 || count > 64) throw new InvalidOperationException("Unexpected NVIDIA path count.");
            uint capacity = count;
            int pathSize = Marshal.SizeOf(typeof(PathInfo)), targetSize = Marshal.SizeOf(typeof(TargetInfo));
            List<IntPtr> allocations = new List<IntPtr>();
            try
            {
                IntPtr paths = Marshal.AllocHGlobal(pathSize * (int)capacity);
                allocations.Add(paths);
                for (int i = 0; i < capacity; i++)
                    Marshal.StructureToPtr(new PathInfo { Version = (uint)pathSize | (2U << 16) }, IntPtr.Add(paths, i * pathSize), false);
                Check(api.Config(ref count, paths), "path sizes");
                if (count > capacity) throw new InvalidOperationException("NVIDIA topology changed during query.");
                uint[] targetCapacities = new uint[count];
                for (int i = 0; i < count; i++)
                {
                    IntPtr slot = IntPtr.Add(paths, i * pathSize);
                    PathInfo path = (PathInfo)Marshal.PtrToStructure(slot, typeof(PathInfo));
                    if (path.TargetCount > 64) throw new InvalidOperationException("Unexpected NVIDIA target count.");
                    targetCapacities[i] = path.TargetCount;
                    path.Source = IntPtr.Zero;
                    path.Targets = Marshal.AllocHGlobal(targetSize * (int)path.TargetCount);
                    allocations.Add(path.Targets);
                    for (int j = 0; j < path.TargetCount; j++)
                    {
                        IntPtr details = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(AdvancedTargetInfo)));
                        allocations.Add(details);
                        Marshal.StructureToPtr(new AdvancedTargetInfo { Version = 128U | (1U << 16) }, details, false);
                        Marshal.StructureToPtr(new TargetInfo { Details = details }, IntPtr.Add(path.Targets, j * targetSize), false);
                    }
                    Marshal.StructureToPtr(path, slot, false);
                }
                uint populatedCount = count;
                Check(api.Config(ref count, paths), "scaling");
                if (count > populatedCount) throw new InvalidOperationException("NVIDIA topology changed during scaling query.");
                for (int i = 0; i < count; i++)
                {
                    PathInfo path = (PathInfo)Marshal.PtrToStructure(IntPtr.Add(paths, i * pathSize), typeof(PathInfo));
                    if (path.TargetCount > targetCapacities[i]) throw new InvalidOperationException("NVIDIA target count changed during query.");
                    for (int j = 0; j < path.TargetCount; j++)
                    {
                        TargetInfo target = (TargetInfo)Marshal.PtrToStructure(IntPtr.Add(path.Targets, j * targetSize), typeof(TargetInfo));
                        if ((path.Flags & 1) == 0 && target.DisplayId == displayId && target.Details != IntPtr.Zero)
                            return ((AdvancedTargetInfo)Marshal.PtrToStructure(target.Details, typeof(AdvancedTargetInfo))).Scaling;
                    }
                }
                throw new InvalidOperationException("Active NVIDIA display was not found for scaling verification.");
            }
            finally { foreach (IntPtr allocation in allocations) Marshal.FreeHGlobal(allocation); }
        }
    }

    internal static class DisplayManager
    {
        public static ActiveDisplayConfiguration CaptureActiveConfiguration()
        {
            // Paths and mode indexes must come from the same query. Omitting virtual awareness
            // deliberately uses the full 32-bit modeInfoIdx rather than packed 16-bit indexes.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                uint pathCount, modeCount;
                int code = NativeMethods.GetDisplayConfigBufferSizes(NativeMethods.QDC_ONLY_ACTIVE_PATHS, out pathCount, out modeCount);
                if (code != 0) throw new Win32Exception(code, "Could not size active display snapshot.");
                NativeMethods.DISPLAYCONFIG_PATH_INFO[] paths = new NativeMethods.DISPLAYCONFIG_PATH_INFO[pathCount];
                NativeMethods.DISPLAYCONFIG_MODE_INFO[] modes = new NativeMethods.DISPLAYCONFIG_MODE_INFO[modeCount];
                code = NativeMethods.QueryDisplayConfig(NativeMethods.QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
                if (code == 122) continue; // topology changed between allocation and query
                if (code != 0) throw new Win32Exception(code, "Could not capture active display configuration.");
                Array.Resize(ref paths, (int)pathCount);
                Array.Resize(ref modes, (int)modeCount);
                ActiveDisplayConfiguration result = new ActiveDisplayConfiguration { Paths = paths, Modes = modes };
                int sourceIndex, targetIndex;
                result.GetModeIndexes(out sourceIndex, out targetIndex);
                DisplayTarget target = new DisplayTarget { Path = paths[0] };
                GetTargetName(paths[0].targetInfo.adapterId, paths[0].targetInfo.id, out target.FriendlyName, out target.DevicePath);
                ReadHdr(target);
                if (!target.HdrQuerySucceeded) throw new InvalidOperationException("Could not capture HDR state for rollback.");
                result.Identity = target.Identity;
                result.Hdr = target.HdrEnabled;
                if (result.Identity == "Alienware" && modes[sourceIndex].sourceMode.width == 3840 &&
                    modes[sourceIndex].sourceMode.height == 2160 && paths[0].targetInfo.scaling == 1)
                    result.NvidiaScaling = NvidiaDisplayQuery.GetScaling(GetSourceName(paths[0].sourceInfo.adapterId, paths[0].sourceInfo.id));
                return result;
            }
            throw new InvalidOperationException("Display topology did not settle while capturing a rollback snapshot.");
        }

        private static void ApplyConfiguration(ActiveDisplayConfiguration configuration)
        {
            int sourceIndex, targetIndex;
            configuration.GetModeIndexes(out sourceIndex, out targetIndex);
            uint flags = NativeMethods.SDC_USE_SUPPLIED_DISPLAY_CONFIG;
            // Do not allow Windows to silently substitute another resolution/timing.
            int code = NativeMethods.SetDisplayConfigWithModes((uint)configuration.Paths.Length, configuration.Paths,
                (uint)configuration.Modes.Length, configuration.Modes, flags | NativeMethods.SDC_VALIDATE);
            if (code != 0) throw new Win32Exception(code, "Driver rejected exact source/target/scaling configuration.");
            code = NativeMethods.SetDisplayConfigWithModes((uint)configuration.Paths.Length, configuration.Paths,
                (uint)configuration.Modes.Length, configuration.Modes, flags | NativeMethods.SDC_APPLY | NativeMethods.SDC_SAVE_TO_DATABASE);
            if (code != 0) throw new Win32Exception(code, "Could not apply exact source/target/scaling configuration.");
        }

        public static ActiveDisplayConfiguration ApplyCentered4K()
        {
            // HDR and target timing can settle after the GDI mode call returns. Never
            // promote a transient SDR/native-mode snapshot into the expected 4K state.
            ActiveDisplayConfiguration native = WaitForConfiguration(CaptureActiveConfiguration,
                delegate(ActiveDisplayConfiguration value) { value.RequireCentered4K(true); }, TimeSpan.FromSeconds(6));
            ActiveDisplayConfiguration expected = native.CreateCentered4K();
            ApplyConfiguration(expected);
            return expected;
        }

        public static void VerifyCentered4K(ActiveDisplayConfiguration expected = null)
        {
            WaitForConfiguration(CaptureActiveConfiguration, delegate(ActiveDisplayConfiguration actual)
            {
                actual.RequireCentered4K(false);
                if (expected != null && !expected.HasSamePresentation(actual))
                    throw new InvalidOperationException("Driver changed the requested centered desktop or native signal timings.");
            }, TimeSpan.FromSeconds(6));
        }

        internal static ActiveDisplayConfiguration WaitForConfiguration(Func<ActiveDisplayConfiguration> capture,
            Action<ActiveDisplayConfiguration> verify, TimeSpan timeout, Action wait = null)
        {
            Stopwatch timer = Stopwatch.StartNew();
            Exception last = null;
            do
            {
                try
                {
                    ActiveDisplayConfiguration current = capture();
                    verify(current);
                    return current;
                }
                catch (InvalidOperationException ex) { last = ex; }
                catch (Win32Exception ex) { last = ex; }
                if (timer.Elapsed >= timeout) break;
                if (wait == null) Thread.Sleep(100); else wait();
            } while (timer.Elapsed < timeout);
            throw new InvalidOperationException("Timed out waiting for the exact source/target/HDR/scaling configuration.", last);
        }

        public static void RestoreConfiguration(ActiveDisplayConfiguration original)
        {
            ApplyConfiguration(original.CreateRestoreRequest());
            SetHdr(original.Identity, original.Hdr);
            WaitForConfiguration(CaptureActiveConfiguration, delegate(ActiveDisplayConfiguration actual)
            {
                if (!original.HasSamePresentation(actual))
                    throw new InvalidOperationException("Original source, target signal, HDR or scaling was not restored exactly.");
            }, TimeSpan.FromSeconds(6));
        }

        public static void RequireAdvertisedMode(string identity, int width, int height, int refresh)
        {
            DisplayTarget target = EnumerateAllTargets().FirstOrDefault(delegate(DisplayTarget d) { return d.Active && d.Identity == identity; });
            if (target == null || string.IsNullOrEmpty(target.GdiName)) throw new InvalidOperationException("No active monitor for mode discovery.");
            for (int index = 0; index < 4096; index++)
            {
                NativeMethods.DEVMODE mode = new NativeMethods.DEVMODE();
                mode.dmSize = (short)Marshal.SizeOf(typeof(NativeMethods.DEVMODE));
                if (!NativeMethods.EnumDisplaySettings(target.GdiName, index, ref mode)) break;
                if (mode.dmPelsWidth == width && mode.dmPelsHeight == height && Math.Abs(mode.dmDisplayFrequency - refresh) <= 1) return;
            }
            if (identity == TvProfile.C6H.Identity)
                throw new InvalidOperationException("LG C6H does not advertise 4K at 165 Hz. Check Game Optimizer > 165Hz Mode on the PC input.");
            throw new InvalidOperationException("Monitor does not advertise " + width + "x" + height + "@" + refresh +
                ". Select the appropriate monitor hardware mode first (330 Hz needs Dell Other Modes); no custom timing was created.");
        }

        public static void ValidateCurrentConfiguration()
        {
            uint pathCount;
            uint modeCount;
            uint queryFlags = NativeMethods.QDC_ONLY_ACTIVE_PATHS | NativeMethods.QDC_VIRTUAL_MODE_AWARE;
            int code = NativeMethods.GetDisplayConfigBufferSizes(queryFlags, out pathCount, out modeCount);
            if (code != 0) throw new Win32Exception(code, "GetDisplayConfigBufferSizes failed (error " + code + ")");
            NativeMethods.DISPLAYCONFIG_PATH_INFO[] paths = new NativeMethods.DISPLAYCONFIG_PATH_INFO[pathCount];
            NativeMethods.DISPLAYCONFIG_MODE_INFO[] modes = new NativeMethods.DISPLAYCONFIG_MODE_INFO[modeCount];
            code = NativeMethods.QueryDisplayConfig(queryFlags, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (code != 0) throw new Win32Exception(code, "QueryDisplayConfig failed (error " + code + ")");
            uint setFlags = NativeMethods.SDC_VALIDATE | NativeMethods.SDC_USE_SUPPLIED_DISPLAY_CONFIG | NativeMethods.SDC_VIRTUAL_MODE_AWARE;
            code = NativeMethods.SetDisplayConfigWithModes(pathCount, paths, modeCount, modes, setFlags);
            if (code != 0) throw new Win32Exception(code, "SetDisplayConfig round trip failed (error " + code + ")");
        }

        public static List<DisplayTarget> EnumerateAllTargets()
        {
            uint pathCount;
            uint modeCount;
            uint queryFlags = NativeMethods.QDC_ALL_PATHS;
            int code = NativeMethods.GetDisplayConfigBufferSizes(queryFlags, out pathCount, out modeCount);
            if (code != 0) throw new Win32Exception(code, "GetDisplayConfigBufferSizes failed");
            NativeMethods.DISPLAYCONFIG_PATH_INFO[] paths = new NativeMethods.DISPLAYCONFIG_PATH_INFO[pathCount];
            NativeMethods.DISPLAYCONFIG_MODE_INFO[] modes = new NativeMethods.DISPLAYCONFIG_MODE_INFO[modeCount];
            code = NativeMethods.QueryDisplayConfig(queryFlags, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (code != 0) throw new Win32Exception(code, "QueryDisplayConfig failed");

            Dictionary<string, DisplayTarget> unique = new Dictionary<string, DisplayTarget>(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < pathCount; index++)
            {
                NativeMethods.DISPLAYCONFIG_PATH_INFO path = paths[index];
                string friendly;
                string devicePath;
                GetTargetName(path.targetInfo.adapterId, path.targetInfo.id, out friendly, out devicePath);
                string key = path.targetInfo.adapterId.ToString() + ":" + path.targetInfo.id;
                DisplayTarget existing;
                bool active = (path.flags & NativeMethods.DISPLAYCONFIG_PATH_ACTIVE) != 0;
                if (!unique.TryGetValue(key, out existing) || (active && !existing.Active))
                {
                    DisplayTarget target = new DisplayTarget();
                    target.Path = path;
                    target.FriendlyName = friendly;
                    target.DevicePath = devicePath;
                    target.Active = active;
                    target.Available = path.targetInfo.targetAvailable;
                    if (active)
                    {
                        target.GdiName = GetSourceName(path.sourceInfo.adapterId, path.sourceInfo.id);
                        ReadCurrentMode(target);
                        ReadHdr(target);
                    }
                    unique[key] = target;
                }
            }
            return unique.Values.OrderBy(delegate(DisplayTarget d) { return d.Identity; }).ThenBy(delegate(DisplayTarget d) { return d.FriendlyName; }).ToList();
        }

        public static void ActivateOnly(string identity)
        {
            NativeMethods.DISPLAYCONFIG_PATH_INFO[] supplied = BuildOnlyPath(identity);

            uint validateFlags = NativeMethods.SDC_VALIDATE | NativeMethods.SDC_USE_SUPPLIED_DISPLAY_CONFIG | NativeMethods.SDC_ALLOW_CHANGES;
            int code = NativeMethods.SetDisplayConfig(1, supplied, 0, IntPtr.Zero, validateFlags);
            if (code != 0) throw new Win32Exception(code, "Windows rejected the proposed " + identity + "-only topology (error " + code + ")");

            uint applyFlags = NativeMethods.SDC_APPLY | NativeMethods.SDC_USE_SUPPLIED_DISPLAY_CONFIG | NativeMethods.SDC_SAVE_TO_DATABASE | NativeMethods.SDC_ALLOW_CHANGES;
            code = NativeMethods.SetDisplayConfig(1, supplied, 0, IntPtr.Zero, applyFlags);
            if (code != 0) throw new Win32Exception(code, "Failed to activate only " + identity + " (error " + code + ")");
            WaitForOnly(identity, TimeSpan.FromSeconds(6));
        }

        public static void ValidateOnly(string identity)
        {
            NativeMethods.DISPLAYCONFIG_PATH_INFO[] supplied = BuildOnlyPath(identity);
            uint flags = NativeMethods.SDC_VALIDATE | NativeMethods.SDC_USE_SUPPLIED_DISPLAY_CONFIG | NativeMethods.SDC_ALLOW_CHANGES;
            int code = NativeMethods.SetDisplayConfig(1, supplied, 0, IntPtr.Zero, flags);
            if (code != 0) throw new Win32Exception(code, "Windows rejected the proposed " + identity + "-only topology (error " + code + ")");
        }

        private static NativeMethods.DISPLAYCONFIG_PATH_INFO[] BuildOnlyPath(string identity)
        {
            List<DisplayTarget> all = EnumerateAllTargets();
            DisplayTarget selected = all.FirstOrDefault(delegate(DisplayTarget d) { return d.Identity == identity && d.Active; });
            if (selected == null) selected = all.FirstOrDefault(delegate(DisplayTarget d) { return d.Identity == identity && d.Available; });
            if (selected == null) throw new InvalidOperationException(identity + " display path is not available.");

            NativeMethods.DISPLAYCONFIG_PATH_INFO path = selected.Path;
            path.flags = NativeMethods.DISPLAYCONFIG_PATH_ACTIVE;
            path.sourceInfo.modeInfoIdx = NativeMethods.DISPLAYCONFIG_PATH_MODE_IDX_INVALID;
            path.targetInfo.modeInfoIdx = NativeMethods.DISPLAYCONFIG_PATH_MODE_IDX_INVALID;
            return new NativeMethods.DISPLAYCONFIG_PATH_INFO[] { path };
        }

        private static void WaitForOnly(string identity, TimeSpan timeout)
        {
            Stopwatch timer = Stopwatch.StartNew();
            Exception last = null;
            while (timer.Elapsed < timeout)
            {
                try
                {
                    List<DisplayTarget> active = EnumerateAllTargets().Where(delegate(DisplayTarget d) { return d.Active; }).ToList();
                    if (active.Count == 1 && active[0].Identity == identity) return;
                }
                catch (Exception ex) { last = ex; }
                Thread.Sleep(250);
            }
            if (last != null) throw new InvalidOperationException("Timed out waiting for " + identity + " topology.", last);
            throw new InvalidOperationException("Timed out waiting for " + identity + " topology.");
        }

        public static void SetActiveMode(string identity, int width, int height, int refresh)
        {
            DisplayTarget target = EnumerateAllTargets().FirstOrDefault(delegate(DisplayTarget d) { return d.Active && d.Identity == identity; });
            if (target == null || string.IsNullOrEmpty(target.GdiName)) throw new InvalidOperationException("Active " + identity + " source has no GDI display name.");

            NativeMethods.DEVMODE mode = new NativeMethods.DEVMODE();
            mode.dmSize = (short)Marshal.SizeOf(typeof(NativeMethods.DEVMODE));
            if (!NativeMethods.EnumDisplaySettings(target.GdiName, NativeMethods.ENUM_CURRENT_SETTINGS, ref mode)) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read current mode for " + identity);
            mode.dmPelsWidth = width;
            mode.dmPelsHeight = height;
            mode.dmDisplayFrequency = refresh;
            mode.dmFields = NativeMethods.DM_PELSWIDTH | NativeMethods.DM_PELSHEIGHT | NativeMethods.DM_DISPLAYFREQUENCY;
            int code = NativeMethods.ChangeDisplaySettingsEx(target.GdiName, ref mode, IntPtr.Zero, NativeMethods.CDS_UPDATEREGISTRY, IntPtr.Zero);
            if (code != NativeMethods.DISP_CHANGE_SUCCESSFUL) throw new InvalidOperationException("ChangeDisplaySettingsEx failed for " + identity + " with code " + code);
        }

        public static void SetHdr(string identity, bool enabled)
        {
            // General Windows advanced-color enablement only. This does not select or
            // verify HDR10 versus Dolby Vision; those remain per-display Windows/OSD choices.
            DisplayTarget target = EnumerateAllTargets().FirstOrDefault(delegate(DisplayTarget d) { return d.Active && d.Identity == identity; });
            if (target == null) throw new InvalidOperationException("Cannot set HDR because " + identity + " is not active.");
            NativeMethods.DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE packet = new NativeMethods.DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE();
            packet.header.type = NativeMethods.DISPLAYCONFIG_DEVICE_INFO_SET_ADVANCED_COLOR_STATE;
            packet.header.size = (uint)Marshal.SizeOf(typeof(NativeMethods.DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE));
            packet.header.adapterId = target.Path.targetInfo.adapterId;
            packet.header.id = target.Path.targetInfo.id;
            packet.enableAdvancedColor = enabled ? 1U : 0U;
            int code = NativeMethods.DisplayConfigSetDeviceInfo(ref packet);
            if (code != 0) throw new Win32Exception(code, "Failed to set HDR=" + enabled + " on " + identity);
        }

        public static void Verify(string identity, int width, int height, int refresh, bool hdr, TimeSpan timeout)
        {
            Stopwatch timer = Stopwatch.StartNew();
            string last = "";
            while (timer.Elapsed < timeout)
            {
                List<DisplayTarget> active = EnumerateAllTargets().Where(delegate(DisplayTarget d) { return d.Active; }).ToList();
                if (active.Count == 1 && active[0].Identity == identity)
                {
                    DisplayTarget target = active[0];
                    bool modeMatches = target.Width == width && target.Height == height && Math.Abs(target.RefreshRate - refresh) <= 1;
                    bool hdrMatches = target.HdrQuerySucceeded && target.HdrSupported && target.HdrEnabled == hdr;
                    if (modeMatches && hdrMatches) return;
                    last = "mode=" + target.Width + "x" + target.Height + "@" + target.RefreshRate + " HDRQuery=" + target.HdrQuerySucceeded + " HDRSupported=" + target.HdrSupported + " HDREnabled=" + target.HdrEnabled;
                }
                else last = "active display count=" + active.Count;
                Thread.Sleep(300);
            }
            throw new InvalidOperationException("Verification failed for " + identity + ": " + last);
        }

        private static void GetTargetName(NativeMethods.LUID adapter, uint id, out string friendly, out string devicePath)
        {
            NativeMethods.DISPLAYCONFIG_TARGET_DEVICE_NAME name = new NativeMethods.DISPLAYCONFIG_TARGET_DEVICE_NAME();
            name.header.type = NativeMethods.DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME;
            name.header.size = (uint)Marshal.SizeOf(typeof(NativeMethods.DISPLAYCONFIG_TARGET_DEVICE_NAME));
            name.header.adapterId = adapter;
            name.header.id = id;
            int code = NativeMethods.DisplayConfigGetDeviceInfo(ref name);
            if (code != 0)
            {
                friendly = "";
                devicePath = "";
                return;
            }
            friendly = name.monitorFriendlyDeviceName ?? "";
            devicePath = name.monitorDevicePath ?? "";
        }

        private static string GetSourceName(NativeMethods.LUID adapter, uint id)
        {
            NativeMethods.DISPLAYCONFIG_SOURCE_DEVICE_NAME name = new NativeMethods.DISPLAYCONFIG_SOURCE_DEVICE_NAME();
            name.header.type = NativeMethods.DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME;
            name.header.size = (uint)Marshal.SizeOf(typeof(NativeMethods.DISPLAYCONFIG_SOURCE_DEVICE_NAME));
            name.header.adapterId = adapter;
            name.header.id = id;
            int code = NativeMethods.DisplayConfigGetDeviceInfo(ref name);
            return code == 0 ? name.viewGdiDeviceName : "";
        }

        private static void ReadCurrentMode(DisplayTarget target)
        {
            if (string.IsNullOrEmpty(target.GdiName)) return;
            NativeMethods.DEVMODE mode = new NativeMethods.DEVMODE();
            mode.dmSize = (short)Marshal.SizeOf(typeof(NativeMethods.DEVMODE));
            if (NativeMethods.EnumDisplaySettings(target.GdiName, NativeMethods.ENUM_CURRENT_SETTINGS, ref mode))
            {
                target.Width = mode.dmPelsWidth;
                target.Height = mode.dmPelsHeight;
                target.RefreshRate = mode.dmDisplayFrequency;
            }
        }

        private static void ReadHdr(DisplayTarget target)
        {
            NativeMethods.DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO packet = new NativeMethods.DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO();
            packet.header.type = NativeMethods.DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO;
            packet.header.size = (uint)Marshal.SizeOf(typeof(NativeMethods.DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO));
            packet.header.adapterId = target.Path.targetInfo.adapterId;
            packet.header.id = target.Path.targetInfo.id;
            int code = NativeMethods.DisplayConfigGetDeviceInfo(ref packet);
            target.HdrQuerySucceeded = code == 0;
            if (code == 0)
            {
                target.HdrSupported = (packet.value & 1U) != 0;
                target.HdrEnabled = (packet.value & 2U) != 0;
            }
        }
    }

    internal static class RtssManager
    {
        public static void SetLimit(int limit)
        {
            if (!File.Exists(Paths.RtssExecutable) || !File.Exists(Paths.RtssHooks)) throw new FileNotFoundException("RTSS is not installed at the expected location.");
            Process running = Process.GetProcessesByName("RTSS").FirstOrDefault();
            if (running == null)
            {
                ProcessStartInfo start = new ProcessStartInfo(Paths.RtssExecutable);
                start.WorkingDirectory = Paths.RtssDirectory;
                start.UseShellExecute = true;
                start.WindowStyle = ProcessWindowStyle.Minimized;
                Process.Start(start);
                Stopwatch timer = Stopwatch.StartNew();
                while (timer.Elapsed < TimeSpan.FromSeconds(8) && Process.GetProcessesByName("RTSS").Length == 0) Thread.Sleep(200);
                if (Process.GetProcessesByName("RTSS").Length == 0) throw new InvalidOperationException("RTSS did not start.");
            }

            IntPtr value = Marshal.AllocHGlobal(4);
            try
            {
                NativeMethods.RtssLoadProfile("");
                Marshal.WriteInt32(value, limit);
                if (!NativeMethods.RtssSetProfileProperty("FramerateLimit", value, 4)) throw new InvalidOperationException("RTSS rejected the frame limit.");
                NativeMethods.RtssSaveProfile("");
                NativeMethods.RtssUpdateProfiles();

                NativeMethods.RtssLoadProfile("");
                Marshal.WriteInt32(value, -1);
                if (!NativeMethods.RtssGetProfileProperty("FramerateLimit", value, 4)) throw new InvalidOperationException("Could not verify the RTSS frame limit.");
                int actual = Marshal.ReadInt32(value);
                if (actual != limit) throw new InvalidOperationException("RTSS frame limit verification failed: expected " + limit + ", found " + actual);
            }
            finally { Marshal.FreeHGlobal(value); }
        }
    }

    internal sealed class TrayApplicationContext : ApplicationContext
    {
        private readonly NotifyIcon icon;
        private readonly Icon trayIcon;
        private readonly System.Windows.Forms.Timer timer;
        private readonly Mutex singleton;
        private DateTime topologyWrongSince = DateTime.MinValue;
        private readonly MonitorHardwareTracker hardwareTracker = new MonitorHardwareTracker();
        private readonly MonitorReturnTracker returnTracker = new MonitorReturnTracker();

        public TrayApplicationContext()
        {
            bool created;
            singleton = new Mutex(true, @"Local\GamingDisplayController.Tray", out created);
            if (!created)
            {
                singleton.Dispose();
                ExitThread();
                return;
            }

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Alienware native 5K2K / 165 Hz", null, delegate { RunFromTray(DisplayMode.Alienware); });
            menu.Items.Add("Alienware ultrawide / 330 Hz (manual)", null, delegate { RunFromTray(DisplayMode.Alienware330); });
            menu.Items.Add("Alienware centered 4K / 165 Hz (manual)", null, delegate { RunFromTray(DisplayMode.Alienware4K); });
            menu.Items.Add("LG C6H 77\u2033 / 4K 165 Hz", null, delegate { RunFromTray(DisplayMode.C6H); });
            menu.Items.Add("Loft TV (LG CX / C2) / 4K 120 Hz", null, delegate { RunFromTray(DisplayMode.Tv); });
            menu.Items.Add("Virtual display only", null, delegate { RunFromTray(DisplayMode.Vdd); });
            menu.Items.Add("Reapply current lock", null, delegate { RunAction(Controller.Reapply); });
            menu.Items.Add("Show status", null, delegate { MessageBox.Show(Controller.GetStatus(false), "Gaming Display Controller"); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit controller", null, delegate { ExitThread(); });

            trayIcon = LoadTrayIcon();
            icon = new NotifyIcon();
            icon.Icon = trayIcon;
            icon.Text = "Gaming Display Controller";
            icon.ContextMenuStrip = menu;
            icon.Visible = true;

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 2000;
            timer.Tick += OnTimer;
            timer.Start();

            Logger.Info("Tray controller started.");
        }

        private static Icon LoadTrayIcon()
        {
            try
            {
                using (Stream stream = typeof(TrayApplicationContext).Assembly.GetManifestResourceStream("GamingDisplayController.TrayIcon"))
                {
                    if (stream != null)
                    {
                        using (Icon embedded = new Icon(stream, new Size(32, 32)))
                        {
                            return (Icon)embedded.Clone();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Could not load the custom tray icon; using the Windows fallback icon", ex);
            }

            return (Icon)SystemIcons.Application.Clone();
        }

        private void RunFromTray(DisplayMode mode)
        {
            RunAction(delegate { return Controller.SetMode(mode, true, "tray"); });
        }

        private void RunAction(Func<int> action)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                int result = Controller.RunLocked(action);
                if (result != 0 && icon != null)
                {
                    icon.ShowBalloonTip(5000, "Display switch failed", "See " + Paths.LogFile, ToolTipIcon.Error);
                }
            });
        }

        private void OnTimer(object sender, EventArgs args)
        {
            try
            {
                ControllerState state = ControllerState.Load();
                icon.Text = state.AwaitingMonitor ? "Display Controller - waiting for Alienware" : "Gaming Display Controller";
                if (state.Mode == DisplayMode.Transition)
                {
                    if (topologyWrongSince == DateTime.MinValue) topologyWrongSince = DateTime.UtcNow;
                    if (DateTime.UtcNow - topologyWrongSince > TimeSpan.FromSeconds(10))
                    {
                        topologyWrongSince = DateTime.MinValue;
                        RunAction(Controller.WatchdogRecover);
                    }
                    return;
                }

                List<DisplayTarget> displays = DisplayManager.EnumerateAllTargets();
                if (DisplayRecovery.IsAwaitingMonitor(state))
                {
                    topologyWrongSince = DateTime.MinValue;
                    if (returnTracker.Observe(state, displays, DateTime.UtcNow)) RunAction(Controller.RetryPendingMonitor);
                    return;
                }
                returnTracker.Observe(state, displays, DateTime.UtcNow);
                bool hardwarePending;
                DisplayMode? synchronize = hardwareTracker.Observe(state, displays, DateTime.UtcNow, out hardwarePending);
                if (hardwarePending)
                {
                    // Give a stable OSD choice priority over reapplying a now stale
                    // monitor timing. Automatic recovery uses the native-monitor target.
                    topologyWrongSince = DateTime.MinValue;
                    if (synchronize.HasValue)
                    {
                        DisplayMode selected = synchronize.Value;
                        RunAction(delegate { return Controller.SyncMonitorHardwareMode(selected); });
                    }
                    return;
                }
                bool correct = Controller.IsTopologyCorrect(state, displays);
                if (!correct)
                {
                    if (topologyWrongSince == DateTime.MinValue) topologyWrongSince = DateTime.UtcNow;
                    if (DateTime.UtcNow - topologyWrongSince > TimeSpan.FromSeconds(5))
                    {
                        topologyWrongSince = DateTime.MinValue;
                        RunAction(Controller.WatchdogRecover);
                    }
                }
                else topologyWrongSince = DateTime.MinValue;

                // Sunshine owns session lifetime and reliably runs stream-end on
                // Moonlight disconnect. The tray only enforces the saved display
                // topology and explicit hardware choices; inferring a session from Sunshine's background UDP
                // sockets can produce false positives or false restores.
            }
            catch (Exception ex) { Logger.Error("Tray watchdog error", ex); }
        }

        protected override void ExitThreadCore()
        {
            if (timer != null) timer.Dispose();
            if (icon != null) { icon.Visible = false; icon.Dispose(); }
            if (trayIcon != null) trayIcon.Dispose();
            if (singleton != null) singleton.Dispose();
            Logger.Info("Tray controller stopped.");
            base.ExitThreadCore();
        }
    }

    internal static class NativeMethods
    {
        public const uint QDC_ALL_PATHS = 1;
        public const uint QDC_ONLY_ACTIVE_PATHS = 2;
        public const uint QDC_VIRTUAL_MODE_AWARE = 0x10;
        public const uint DISPLAYCONFIG_PATH_ACTIVE = 1;
        public const uint DISPLAYCONFIG_PATH_SUPPORT_VIRTUAL_MODE = 8;
        public const uint DISPLAYCONFIG_PATH_BOOST_REFRESH_RATE = 0x10;
        public const int DISPLAYCONFIG_SCALING_CENTERED = 2;
        public const uint DISPLAYCONFIG_PATH_MODE_IDX_INVALID = 0xFFFFFFFF;
        public const uint SDC_USE_SUPPLIED_DISPLAY_CONFIG = 0x20;
        public const uint SDC_TOPOLOGY_SUPPLIED = 0x10;
        public const uint SDC_VALIDATE = 0x40;
        public const uint SDC_APPLY = 0x80;
        public const uint SDC_SAVE_TO_DATABASE = 0x200;
        public const uint SDC_ALLOW_CHANGES = 0x400;
        public const uint SDC_ALLOW_PATH_ORDER_CHANGES = 0x2000;
        public const uint SDC_VIRTUAL_MODE_AWARE = 0x8000;
        public const int DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME = 1;
        public const int DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME = 2;
        public const int DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO = 9;
        public const int DISPLAYCONFIG_DEVICE_INFO_SET_ADVANCED_COLOR_STATE = 10;
        public const int ENUM_CURRENT_SETTINGS = -1;
        public const int DM_PELSWIDTH = 0x80000;
        public const int DM_PELSHEIGHT = 0x100000;
        public const int DM_DISPLAYFREQUENCY = 0x400000;
        public const int CDS_UPDATEREGISTRY = 1;
        public const int DISP_CHANGE_SUCCESSFUL = 0;

        [StructLayout(LayoutKind.Sequential)]
        public struct LUID
        {
            public uint LowPart;
            public int HighPart;
            public override string ToString() { return HighPart.ToString("X8", CultureInfo.InvariantCulture) + LowPart.ToString("X8", CultureInfo.InvariantCulture); }
        }

        [StructLayout(LayoutKind.Sequential)] public struct DISPLAYCONFIG_RATIONAL { public uint Numerator; public uint Denominator; }
        [StructLayout(LayoutKind.Sequential)] public struct DISPLAYCONFIG_PATH_SOURCE_INFO { public LUID adapterId; public uint id; public uint modeInfoIdx; public uint statusFlags; }
        [StructLayout(LayoutKind.Sequential)]
        public struct DISPLAYCONFIG_PATH_TARGET_INFO
        {
            public LUID adapterId;
            public uint id;
            public uint modeInfoIdx;
            public int outputTechnology;
            public int rotation;
            public int scaling;
            public DISPLAYCONFIG_RATIONAL refreshRate;
            public int scanLineOrdering;
            [MarshalAs(UnmanagedType.Bool)] public bool targetAvailable;
            public uint statusFlags;
        }
        [StructLayout(LayoutKind.Sequential)] public struct DISPLAYCONFIG_PATH_INFO { public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo; public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo; public uint flags; }
        [StructLayout(LayoutKind.Sequential)] public struct POINTL { public int x; public int y; }
        [StructLayout(LayoutKind.Sequential)] public struct DISPLAYCONFIG_2DREGION { public uint cx; public uint cy; }
        [StructLayout(LayoutKind.Sequential)] public struct DISPLAYCONFIG_SOURCE_MODE
        {
            public uint width; public uint height; public int pixelFormat; public POINTL position;
        }
        [StructLayout(LayoutKind.Sequential)] public struct DISPLAYCONFIG_VIDEO_SIGNAL_INFO
        {
            public ulong pixelRate;
            public DISPLAYCONFIG_RATIONAL hSyncFreq;
            public DISPLAYCONFIG_RATIONAL vSyncFreq;
            public DISPLAYCONFIG_2DREGION activeSize;
            public DISPLAYCONFIG_2DREGION totalSize;
            public uint videoStandard;
            public int scanLineOrdering;
        }
        [StructLayout(LayoutKind.Sequential)] public struct DISPLAYCONFIG_TARGET_MODE { public DISPLAYCONFIG_VIDEO_SIGNAL_INFO targetVideoSignalInfo; }
        [StructLayout(LayoutKind.Explicit, Size = 64)] public struct DISPLAYCONFIG_MODE_INFO
        {
            [FieldOffset(0)] public int infoType;
            [FieldOffset(4)] public uint id;
            [FieldOffset(8)] public LUID adapterId;
            [FieldOffset(16)] public DISPLAYCONFIG_SOURCE_MODE sourceMode;
            [FieldOffset(16)] public DISPLAYCONFIG_TARGET_MODE targetMode;
        }
        [StructLayout(LayoutKind.Sequential)] public struct DISPLAYCONFIG_DEVICE_INFO_HEADER { public int type; public uint size; public LUID adapterId; public uint id; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DISPLAYCONFIG_TARGET_DEVICE_NAME
        {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            public uint flags;
            public int outputTechnology;
            public ushort edidManufactureId;
            public ushort edidProductCodeId;
            public uint connectorInstance;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string monitorFriendlyDeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string monitorDevicePath;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DISPLAYCONFIG_SOURCE_DEVICE_NAME
        {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string viewGdiDeviceName;
        }
        [StructLayout(LayoutKind.Sequential)] public struct DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO { public DISPLAYCONFIG_DEVICE_INFO_HEADER header; public uint value; public int colorEncoding; public uint bitsPerColorChannel; }
        [StructLayout(LayoutKind.Sequential)] public struct DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE { public DISPLAYCONFIG_DEVICE_INFO_HEADER header; public uint enableAdvancedColor; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        public struct DEVMODE
        {
            private const int CCHDEVICENAME = 32;
            private const int CCHFORMNAME = 32;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCHDEVICENAME)] public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCHFORMNAME)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }


        [DllImport("user32.dll")] public static extern int GetDisplayConfigBufferSizes(uint flags, out uint pathCount, out uint modeCount);
        [DllImport("user32.dll")] public static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] DISPLAYCONFIG_PATH_INFO[] paths, ref uint modeCount, [Out] DISPLAYCONFIG_MODE_INFO[] modes, IntPtr topologyId);
        [DllImport("user32.dll")] public static extern int SetDisplayConfig(uint pathCount, [In] DISPLAYCONFIG_PATH_INFO[] paths, uint modeCount, IntPtr modes, uint flags);
        [DllImport("user32.dll", EntryPoint = "SetDisplayConfig")] public static extern int SetDisplayConfigWithModes(uint pathCount, [In] DISPLAYCONFIG_PATH_INFO[] paths, uint modeCount, [In] DISPLAYCONFIG_MODE_INFO[] modes, uint flags);
        [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_TARGET_DEVICE_NAME packet);
        [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_SOURCE_DEVICE_NAME packet);
        [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO packet);
        [DllImport("user32.dll")] public static extern int DisplayConfigSetDeviceInfo(ref DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE packet);
        [DllImport("user32.dll", CharSet = CharSet.Ansi, SetLastError = true)] public static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);
        [DllImport("user32.dll", CharSet = CharSet.Ansi)] public static extern int ChangeDisplaySettingsEx(string deviceName, ref DEVMODE devMode, IntPtr hwnd, int flags, IntPtr lParam);

#if RTSS_X86
        private const string RtssHooksLibrary = @"C:\Program Files (x86)\RivaTuner Statistics Server\RTSSHooks.dll";
#else
        private const string RtssHooksLibrary = @"C:\Program Files (x86)\RivaTuner Statistics Server\RTSSHooks64.dll";
#endif
        [DllImport(RtssHooksLibrary, EntryPoint = "SetProfileProperty", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] public static extern bool RtssSetProfileProperty(string name, IntPtr data, uint size);
        [DllImport(RtssHooksLibrary, EntryPoint = "GetProfileProperty", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] public static extern bool RtssGetProfileProperty(string name, IntPtr data, uint size);
        [DllImport(RtssHooksLibrary, EntryPoint = "LoadProfile", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] public static extern void RtssLoadProfile(string profile);
        [DllImport(RtssHooksLibrary, EntryPoint = "SaveProfile", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] public static extern void RtssSaveProfile(string profile);
        [DllImport(RtssHooksLibrary, EntryPoint = "UpdateProfiles", CallingConvention = CallingConvention.Cdecl)] public static extern void RtssUpdateProfiles();
    }
}
