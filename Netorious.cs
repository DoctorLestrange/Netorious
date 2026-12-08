using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Netorious")]
[assembly: AssemblyDescription("Netorious - Network Adapter Priority Switcher")]
[assembly: AssemblyProduct("Netorious")]
[assembly: AssemblyCompany("DoctorLestrange")]
[assembly: AssemblyCopyright("Copyright (c) 2026 DoctorLestrange")]
[assembly: AssemblyVersion("0.2.3.0")]
[assembly: AssemblyFileVersion("0.2.3.0")]
[assembly: AssemblyInformationalVersion("0.2.3")]

namespace Netorious
{
    #region Models & Native Interop

    internal enum SwitchMode
    {
        Left,
        Right,
        Other,
        Auto
    }

    internal enum NetHealth
    {
        NoLink,
        Checking,
        Online,
        Slow,
        Offline
    }

    internal sealed class AdapterInfo
    {
        public string Name;
        public string Guid;
        public string Description;
        public string ShortLabel;
        public bool IsUp;
        public bool IsWifi;
        public bool IsWired;
        public bool IsTether;
        public long SpeedBps;
        public uint IfIndex;

        public override string ToString()
        {
            return string.IsNullOrEmpty(ShortLabel) ? Name : string.Format("{0} ({1})", Name, ShortLabel);
        }
    }

    internal sealed class AdapterStatus
    {
        public NetHealth Health = NetHealth.NoLink;
        public string IpAddress = string.Empty;
        public int? LatencyMs = null;
        public long? RxBytes = null;
        public long? TxBytes = null;
    }

    internal sealed class MetricSnapshot
    {
        public bool Present;
        public int Metric;
        public bool Auto;
    }

    internal sealed class AppConfig
    {
        public string LeftAlias = string.Empty;
        public string RightAlias = string.Empty;
        public string OtherAlias = string.Empty;
        public int HighMetric = 25;
        public int LowMetric = 9999;
        public string ActiveSide = "Left"; // Left | Right | Other | Auto
        public bool Autostart = false;
        public bool ShowOther = true;
        public string SuppressedIpv6 = string.Empty;
    }

    internal static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct NET_LUID { public ulong Value; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MIB_IPINTERFACE_ROW
        {
            public ushort Family;
            public NET_LUID InterfaceLuid;
            public uint InterfaceIndex;
            public uint MaxReassemblySize;
            public ulong InterfaceIdentifier;
            public uint MinRouterAdvertisementInterval;
            public uint MaxRouterAdvertisementInterval;
            public byte AdvertisingEnabled;
            public byte ForwardingEnabled;
            public byte WeakHostSend;
            public byte WeakHostReceive;
            public byte UseAutomaticMetric;
            public byte UseNeighborUnreachabilityDetection;
            public byte ManagedAddressConfigurationSupported;
            public byte OtherStatefulConfigurationSupported;
            public byte AdvertiseDefaultRoute;
            public int RouterDiscoveryBehavior;
            public uint DadTransmits;
            public uint BaseReachableTime;
            public uint RetransmitTime;
            public uint PathMtuDiscoveryTimeout;
            public int LinkLocalAddressBehavior;
            public uint LinkLocalAddressTimeout;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
            public uint[] ZoneIndices;
            public uint SitePrefixLength;
            public uint Metric;
            public uint NlMtu;
            public byte Connected;
            public byte SupportsWakeUpPatterns;
            public byte SupportsNeighborDiscovery;
            public byte SupportsRouterDiscovery;
            public uint ReachableTime;
            public int TransmitOffload;
            public int ReceiveOffload;
            public byte DisableDefaultRoutes;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct LOGFONT
        {
            public int lfHeight;
            public int lfWidth;
            public int lfEscapement;
            public int lfOrientation;
            public int lfWeight;
            public byte lfItalic;
            public byte lfUnderline;
            public byte lfStrikeOut;
            public byte lfCharSet;
            public byte lfOutPrecision;
            public byte lfClipPrecision;
            public byte lfQuality;
            public byte lfPitchAndFamily;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string lfFaceName;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct SOCKADDR_IN
        {
            public ushort sin_family;
            public ushort sin_port;
            public uint sin_addr;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public byte[] sin_zero;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SOCKADDR_IN6
        {
            public ushort sin6_family;
            public ushort sin6_port;
            public uint sin6_flowinfo;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
            public byte[] sin6_addr;
            public uint sin6_scope_id;
        }

        public const uint DT_LEFT         = 0x0000;
        public const uint DT_CENTER       = 0x0001;
        public const uint DT_RIGHT        = 0x0002;
        public const uint DT_VCENTER      = 0x0004;
        public const uint DT_SINGLELINE   = 0x0020;
        public const uint DT_NOPREFIX     = 0x0800;
        public const uint DT_END_ELLIPSIS = 0x8000;

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("iphlpapi.dll")] public static extern void InitializeIpInterfaceEntry(ref MIB_IPINTERFACE_ROW row);
        [DllImport("iphlpapi.dll")] public static extern uint GetIpInterfaceEntry(ref MIB_IPINTERFACE_ROW row);
        [DllImport("iphlpapi.dll")] public static extern uint SetIpInterfaceEntry(ref MIB_IPINTERFACE_ROW row);
        [DllImport("iphlpapi.dll")] public static extern uint FlushIpPathTable(ushort family);
        [DllImport("iphlpapi.dll")] public static extern uint GetBestInterface(uint dwDestAddr, out uint pdwBestIfIndex);
        [DllImport("iphlpapi.dll")] public static extern uint GetBestInterfaceEx(ref SOCKADDR_IN pDestAddr, out uint pdwBestIfIndex);
        [DllImport("iphlpapi.dll")] public static extern uint GetBestInterfaceEx(ref SOCKADDR_IN6 pDestAddr, out uint pdwBestIfIndex);
        [DllImport("dnsapi.dll")]   public static extern bool DnsFlushResolverCache();
        [DllImport("dwmapi.dll")]   public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        [DllImport("user32.dll")]   static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lp);
        [DllImport("user32.dll")]   static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")]   static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")]   static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")]   static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")]   public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern uint ExtractIconEx(string lpszFile, int nIconIndex, out IntPtr phiconLarge, out IntPtr phiconSmall, uint nIcons);
        [DllImport("user32.dll")]   public static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr CreateFontIndirect(ref LOGFONT lf);
        [DllImport("gdi32.dll")]   public static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);
        [DllImport("gdi32.dll")]   public static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")]   public static extern int SetBkMode(IntPtr hdc, int mode);
        [DllImport("gdi32.dll")]   public static extern uint SetTextColor(IntPtr hdc, int color);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int DrawText(IntPtr hdc, string text, int cch, ref RECT rc, uint fmt);

        public static IntPtr CreateHFont(float dpiY, string face, float pt, bool bold)
        {
            LOGFONT lf = new LOGFONT
            {
                lfHeight = -(int)Math.Round(pt * dpiY / 72f),
                lfWeight = bold ? 700 : 400,
                lfCharSet = 1,
                lfQuality = 5, // CLEARTYPE_QUALITY
                lfFaceName = face
            };
            return CreateFontIndirect(ref lf);
        }

        public static IntPtr FindDialogByTitle(string fragment, int excludePid)
        {
            if (string.IsNullOrEmpty(fragment)) return IntPtr.Zero;
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr lp)
            {
                if (!IsWindowVisible(h)) return true;
                uint pid = 0;
                GetWindowThreadProcessId(h, out pid);
                if ((int)pid == excludePid) return true;

                StringBuilder cls = new StringBuilder(64);
                GetClassName(h, cls, 64);
                if (!string.Equals(cls.ToString(), "#32770", StringComparison.Ordinal)) return true;

                StringBuilder sb = new StringBuilder(512);
                GetWindowText(h, sb, 512);
                if (sb.ToString().IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    found = h;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }
    }

    #endregion

    #region Configuration & Autostart

    internal static class ConfigStore
    {
        private static readonly object SaveLock = new object();
        private static readonly string AppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Netorious");
        private static readonly string LegacyAppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LANSwitcher");
        private static readonly string IniPath = Path.Combine(AppDataDir, "config.ini");
        private static readonly string JsonPath = Path.Combine(AppDataDir, "config.json");
        private static readonly string LegacyJsonPath = Path.Combine(LegacyAppDataDir, "config.json");

        public static AppConfig Load()
        {
            AppConfig cfg = new AppConfig();
            try
            {
                if (File.Exists(IniPath))
                {
                    foreach (string rawLine in File.ReadAllLines(IniPath, Encoding.UTF8))
                    {
                        string line = rawLine.Trim();
                        if (line.Length == 0 || line.StartsWith("#")) continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq).Trim();
                        string val = line.Substring(eq + 1).Trim();
                        switch (key)
                        {
                            case "LeftAlias":  cfg.LeftAlias = val; break;
                            case "RightAlias": cfg.RightAlias = val; break;
                            case "OtherAlias": cfg.OtherAlias = val; break;
                            case "HighMetric":
                                int hi;
                                if (int.TryParse(val, out hi) && hi >= 1) cfg.HighMetric = hi;
                                break;
                            case "LowMetric":
                                int lo;
                                if (int.TryParse(val, out lo) && lo >= 2) cfg.LowMetric = lo;
                                break;
                            case "ActiveSide": cfg.ActiveSide = val; break;
                            case "Autostart":
                                bool autoVal;
                                if (bool.TryParse(val, out autoVal)) cfg.Autostart = autoVal;
                                break;
                            case "ShowOther":
                                bool showOtherVal;
                                if (bool.TryParse(val, out showOtherVal)) cfg.ShowOther = showOtherVal;
                                break;
                            case "SuppressedIpv6":
                                cfg.SuppressedIpv6 = val;
                                break;
                        }
                    }
                }
                else
                {
                    string srcJson = File.Exists(JsonPath) ? JsonPath : (File.Exists(LegacyJsonPath) ? LegacyJsonPath : null);
                    if (srcJson != null)
                    {
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        Dictionary<string, object> map = ser.Deserialize<Dictionary<string, object>>(
                            File.ReadAllText(srcJson, Encoding.UTF8));
                        if (map != null)
                        {
                            if (map.ContainsKey("LeftAlias") && map["LeftAlias"] != null) cfg.LeftAlias = map["LeftAlias"].ToString();
                            if (map.ContainsKey("RightAlias") && map["RightAlias"] != null) cfg.RightAlias = map["RightAlias"].ToString();
                            if (map.ContainsKey("HighMetric"))
                            {
                                int hi = Convert.ToInt32(map["HighMetric"]);
                                if (hi >= 1) cfg.HighMetric = hi;
                            }
                            if (map.ContainsKey("LowMetric"))
                            {
                                int lo = Convert.ToInt32(map["LowMetric"]);
                                if (lo >= 2) cfg.LowMetric = lo;
                            }
                            if (map.ContainsKey("ActiveSide") && map["ActiveSide"] != null)
                            {
                                cfg.ActiveSide = map["ActiveSide"].ToString();
                            }
                            else if (map.ContainsKey("ActiveAlias") && map["ActiveAlias"] != null)
                            {
                                string aa = map["ActiveAlias"].ToString();
                                if (string.Equals(aa, "Auto", StringComparison.OrdinalIgnoreCase)) cfg.ActiveSide = "Auto";
                                else if (!string.IsNullOrEmpty(cfg.RightAlias) && string.Equals(aa, cfg.RightAlias, StringComparison.OrdinalIgnoreCase)) cfg.ActiveSide = "Right";
                                else cfg.ActiveSide = "Left";
                            }
                            if (map.ContainsKey("Autostart") && map["Autostart"] != null)
                            {
                                cfg.Autostart = Convert.ToBoolean(map["Autostart"]);
                            }
                        }
                    }
                }
            }
            catch { }

            if (cfg.HighMetric < 1) cfg.HighMetric = 25;
            if (cfg.LowMetric <= cfg.HighMetric) cfg.LowMetric = Math.Max(cfg.HighMetric + 1, 9999);
            if (cfg.ActiveSide != "Left" && cfg.ActiveSide != "Right" && cfg.ActiveSide != "Other" && cfg.ActiveSide != "Auto")
            {
                cfg.ActiveSide = "Left";
            }
            NetworkEngine.SeedSuppressedIpv6(cfg.SuppressedIpv6);
            return cfg;
        }

        public static AppConfig Snapshot(AppConfig cfg)
        {
            return new AppConfig
            {
                LeftAlias = cfg.LeftAlias,
                RightAlias = cfg.RightAlias,
                OtherAlias = cfg.OtherAlias,
                HighMetric = cfg.HighMetric,
                LowMetric = cfg.LowMetric,
                ActiveSide = cfg.ActiveSide,
                Autostart = cfg.Autostart,
                ShowOther = cfg.ShowOther,
                SuppressedIpv6 = NetworkEngine.GetSuppressedIpv6Csv()
            };
        }

        public static void Save(AppConfig cfg)
        {
            lock (SaveLock)
            {
                try
                {
                    if (!Directory.Exists(AppDataDir)) Directory.CreateDirectory(AppDataDir);
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("LeftAlias=" + (cfg.LeftAlias ?? string.Empty));
                    sb.AppendLine("RightAlias=" + (cfg.RightAlias ?? string.Empty));
                    sb.AppendLine("OtherAlias=" + (cfg.OtherAlias ?? string.Empty));
                    sb.AppendLine("HighMetric=" + cfg.HighMetric);
                    sb.AppendLine("LowMetric=" + cfg.LowMetric);
                    sb.AppendLine("ActiveSide=" + cfg.ActiveSide);
                    sb.AppendLine("Autostart=" + cfg.Autostart);
                    sb.AppendLine("ShowOther=" + cfg.ShowOther);
                    sb.AppendLine("SuppressedIpv6=" + (NetworkEngine.GetSuppressedIpv6Csv() ?? string.Empty));

                    string tmp = IniPath + ".tmp." + Thread.CurrentThread.ManagedThreadId;
                    File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                    if (File.Exists(IniPath))
                    {
                        try { File.Replace(tmp, IniPath, null); }
                        catch
                        {
                            File.Delete(IniPath);
                            File.Move(tmp, IniPath);
                        }
                    }
                    else
                    {
                        File.Move(tmp, IniPath);
                    }
                }
                catch { }
            }
        }
    }

    internal static class AutostartManager
    {
        private const string TaskName = "Netorious Autostart";
        private const string LegacyTaskName = "LAN Switcher Autostart";

        private static object ConnectRootFolder()
        {
            Type schedType = Type.GetTypeFromProgID("Schedule.Service");
            if (schedType == null) return null;
            dynamic sched = Activator.CreateInstance(schedType);
            sched.Connect();
            return sched.GetFolder("\\");
        }

        public static bool IsEnabled(bool syncIfStale)
        {
            try
            {
                dynamic folder = ConnectRootFolder();
                if (folder == null) return false;
                dynamic task = null;
                try { task = folder.GetTask(TaskName); } catch { }
                if (task == null)
                {
                    if (syncIfStale)
                    {
                        dynamic oldTask = null;
                        try { oldTask = folder.GetTask(LegacyTaskName); } catch { }
                        if (oldTask != null) return SetEnabled(true);
                    }
                    return false;
                }

                bool taskEnabled = true;
                try { taskEnabled = Convert.ToBoolean(task.Enabled); } catch { }
                if (!taskEnabled) return false;

                string exePath = Application.ExecutablePath;
                string identity = WindowsIdentity.GetCurrent().Name;
                dynamic def = task.Definition;
                bool okLevel = false;
                try { okLevel = (Convert.ToInt32(def.Principal.RunLevel) == 1); } catch { }
                bool okPath = false;
                foreach (dynamic act in def.Actions)
                {
                    string p = Convert.ToString(act.Path ?? string.Empty);
                    string a = Convert.ToString(act.Arguments ?? string.Empty);
                    if (string.Equals(p, exePath, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(a.Trim(), "--tray", StringComparison.OrdinalIgnoreCase))
                    {
                        okPath = true;
                        break;
                    }
                }
                bool okUser = false;
                foreach (dynamic trig in def.Triggers)
                {
                    if (Convert.ToInt32(trig.Type) == 9)
                    {
                        string uid = Convert.ToString(trig.UserId ?? string.Empty);
                        if (string.Equals(uid, identity, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(uid, Environment.UserDomainName + "\\" + Environment.UserName, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(uid, Environment.UserName, StringComparison.OrdinalIgnoreCase))
                        {
                            okUser = true;
                            break;
                        }
                    }
                }
                if (okLevel && okPath && okUser) return true;
                if (syncIfStale) return SetEnabled(true);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool SetEnabled(bool enabled)
        {
            try
            {
                Type schedType = Type.GetTypeFromProgID("Schedule.Service");
                if (schedType == null) return false;
                dynamic sched = Activator.CreateInstance(schedType);
                sched.Connect();
                dynamic folder = sched.GetFolder("\\");

                if (!enabled)
                {
                    try { folder.DeleteTask(TaskName, 0); } catch { }
                    try { folder.DeleteTask(LegacyTaskName, 0); } catch { }
                    return true;
                }

                string exePath = Application.ExecutablePath;
                string identity = WindowsIdentity.GetCurrent().Name;
                dynamic td = sched.NewTask(0);
                td.Principal.UserId = identity;
                td.Principal.LogonType = 3; // TASK_LOGON_INTERACTIVE_TOKEN
                td.Principal.RunLevel = 1;  // TASK_RUNLEVEL_HIGHEST
                td.Settings.DisallowStartIfOnBatteries = false;
                td.Settings.StopIfGoingOnBatteries = false;
                td.Settings.StartWhenAvailable = true;
                td.Settings.ExecutionTimeLimit = "PT0S";
                dynamic trig = td.Triggers.Create(9); // TASK_TRIGGER_LOGON
                trig.UserId = identity;
                dynamic act = td.Actions.Create(0); // TASK_ACTION_EXEC
                act.Path = exePath;
                act.Arguments = "--tray";
                folder.RegisterTaskDefinition(TaskName, td, 6, null, null, 3);
                try { folder.DeleteTask(LegacyTaskName, 0); } catch { }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    #endregion

    #region Network Engine

    internal static class NetworkEngine
    {
        public static string BuildShortLabel(string desc, bool isWifi, string fallback)
        {
            if (string.IsNullOrWhiteSpace(desc)) return fallback;
            string[] tokens = Regex.Split(desc.Trim(), @"\s+");
            string vendor = tokens.Length > 0
                ? Regex.Replace(tokens[0], @"\(R\)|\(TM\)|,", string.Empty, RegexOptions.IgnoreCase).Trim()
                : string.Empty;

            if (isWifi || Regex.IsMatch(desc, @"Wi-?Fi|Wireless|802\.11|\bAX\d|\bAC\b", RegexOptions.IgnoreCase))
            {
                return string.IsNullOrEmpty(vendor) ? "Wi-Fi" : (vendor + " Wi-Fi");
            }

            string speed = string.Empty;
            Match mGb = Regex.Match(desc, @"(\d+(\.\d+)?\s*Gb(E|ps)?)", RegexOptions.IgnoreCase);
            if (mGb.Success)
            {
                speed = Regex.Replace(mGb.Groups[1].Value, @"\s+", string.Empty);
            }
            else if (desc.IndexOf("Gigabit", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                speed = "1G";
            }
            else
            {
                Match mMb = Regex.Match(desc, @"(\d+)\s*Mb", RegexOptions.IgnoreCase);
                if (mMb.Success) speed = mMb.Groups[1].Value + "M";
            }

            string label = (vendor + " " + speed).Trim();
            if (string.IsNullOrEmpty(label))
            {
                label = desc.Length > 18 ? desc.Substring(0, 18) : desc;
            }
            return label;
        }

        public static List<AdapterInfo> GetPhysicalAdapters()
        {
            return GetPhysicalAdaptersFrom(null);
        }

        internal static List<AdapterInfo> GetPhysicalAdaptersFrom(NetworkInterface[] cachedNics)
        {
            Dictionary<string, int> physMedia = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls != null)
                    {
                        foreach (string sub in cls.GetSubKeyNames())
                        {
                            try
                            {
                                using (RegistryKey sk = cls.OpenSubKey(sub))
                                {
                                    if (sk == null) continue;
                                    object idObj = sk.GetValue("NetCfgInstanceId");
                                    object chObj = sk.GetValue("Characteristics");
                                    if (idObj == null || chObj == null) continue;
                                    int ch = Convert.ToInt32(chObj);
                                    if ((ch & 4) == 4) // NCF_PHYSICAL
                                    {
                                        int mt = 0;
                                        object mtObj = sk.GetValue("*PhysicalMediaType");
                                        if (mtObj != null) int.TryParse(mtObj.ToString(), out mt);
                                        physMedia[idObj.ToString()] = mt;
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }

            List<AdapterInfo> result = new List<AdapterInfo>();
            NetworkInterface[] nics = cachedNics;
            if (nics == null)
            {
                try { nics = NetworkInterface.GetAllNetworkInterfaces(); }
                catch { nics = new NetworkInterface[0]; }
            }
            foreach (NetworkInterface nic in nics)
            {
                int mt;
                if (!physMedia.TryGetValue(nic.Id, out mt)) continue;
                uint idx = 0;
                try
                {
                    IPInterfaceProperties props = nic.GetIPProperties();
                    if (nic.Supports(NetworkInterfaceComponent.IPv4))
                    {
                        idx = (uint)props.GetIPv4Properties().Index;
                    }
                    else if (nic.Supports(NetworkInterfaceComponent.IPv6))
                    {
                        idx = (uint)props.GetIPv6Properties().Index;
                    }
                }
                catch { }

                string desc = nic.Description ?? string.Empty;
                bool isWifi = (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) ||
                              (mt == 9) ||
                              Regex.IsMatch(desc, @"Wi-?Fi|Wireless|802\.11", RegexOptions.IgnoreCase);
                bool isTether = Regex.IsMatch(desc, @"RNDIS|Tether|CDC\s|NCM|MBIM|WWAN|Mobile|Phone|Android|iPhone", RegexOptions.IgnoreCase);
                bool isWired = !isWifi && (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                                           nic.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet ||
                                           nic.NetworkInterfaceType == NetworkInterfaceType.FastEthernetT ||
                                           mt == 14 ||
                                           desc.IndexOf("Ethernet", StringComparison.OrdinalIgnoreCase) >= 0);
                long speedBps = 0;
                try { speedBps = nic.Speed; } catch { }

                result.Add(new AdapterInfo
                {
                    Name = nic.Name,
                    Guid = nic.Id,
                    Description = desc,
                    ShortLabel = BuildShortLabel(desc, isWifi, nic.Name),
                    IsUp = (nic.OperationalStatus == OperationalStatus.Up),
                    IsWifi = isWifi,
                    IsWired = isWired,
                    IsTether = isTether,
                    SpeedBps = speedBps,
                    IfIndex = idx
                });
            }

            // Fallback via WMI if fewer than 2 active physical adapters (e.g. one disabled in ncpa.cpl)
            if (result.Count < 2)
            {
                try
                {
                    HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (AdapterInfo a in result) seen.Add(a.Name);

                    using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                        @"\\.\root\StandardCimv2",
                        "SELECT Name, InterfaceGuid, InterfaceDescription, InterfaceIndex, PhysicalMediaType, State FROM MSFT_NetAdapter WHERE HardwareInterface = True"))
                    {
                        foreach (ManagementObject mo in searcher.Get())
                        {
                            string name = Convert.ToString(mo["Name"] ?? string.Empty);
                            if (string.IsNullOrEmpty(name) || seen.Contains(name)) continue;
                            string desc = Convert.ToString(mo["InterfaceDescription"] ?? string.Empty);
                            uint ifIdx = mo["InterfaceIndex"] != null ? Convert.ToUInt32(mo["InterfaceIndex"]) : 0;
                            string guid = Convert.ToString(mo["InterfaceGuid"] ?? string.Empty);
                            bool isWifi = Regex.IsMatch(desc, @"Wi-?Fi|Wireless|802\.11", RegexOptions.IgnoreCase);
                            bool isTether = Regex.IsMatch(desc, @"RNDIS|Tether|CDC\s|NCM|MBIM|WWAN|Mobile|Phone|Android|iPhone", RegexOptions.IgnoreCase);
                            result.Add(new AdapterInfo
                            {
                                Name = name,
                                Guid = guid,
                                Description = desc,
                                ShortLabel = BuildShortLabel(desc, isWifi, name),
                                IsUp = false,
                                IsWifi = isWifi,
                                IsWired = !isWifi,
                                IsTether = isTether,
                                SpeedBps = 0,
                                IfIndex = ifIdx
                            });
                        }
                    }
                }
                catch { }
            }

            result.Sort(delegate(AdapterInfo a, AdapterInfo b)
            {
                int upCmp = b.IsUp.CompareTo(a.IsUp);
                if (upCmp != 0) return upCmp;
                int tetherCmp = a.IsTether.CompareTo(b.IsTether);
                if (tetherCmp != 0) return tetherCmp;
                int wiredCmp = b.IsWired.CompareTo(a.IsWired);
                if (wiredCmp != 0) return wiredCmp;
                int speedCmp = b.SpeedBps.CompareTo(a.SpeedBps);
                if (speedCmp != 0) return speedCmp;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        public static MetricSnapshot ReadInterfaceMetric(uint ifIndex)
        {
            MetricSnapshot snap = new MetricSnapshot();
            if (ifIndex == 0) return snap;

            bool hasV4 = false, hasV6 = false;
            uint m4 = 0, m6 = 0;
            bool a4 = true, a6 = true;

            NativeMethods.MIB_IPINTERFACE_ROW r4 = new NativeMethods.MIB_IPINTERFACE_ROW();
            NativeMethods.InitializeIpInterfaceEntry(ref r4);
            r4.Family = 2; // AF_INET
            r4.InterfaceIndex = ifIndex;
            if (NativeMethods.GetIpInterfaceEntry(ref r4) == 0)
            {
                hasV4 = true;
                m4 = r4.Metric;
                a4 = (r4.UseAutomaticMetric != 0);
            }

            NativeMethods.MIB_IPINTERFACE_ROW r6 = new NativeMethods.MIB_IPINTERFACE_ROW();
            NativeMethods.InitializeIpInterfaceEntry(ref r6);
            r6.Family = 23; // AF_INET6
            r6.InterfaceIndex = ifIndex;
            if (NativeMethods.GetIpInterfaceEntry(ref r6) == 0)
            {
                hasV6 = true;
                m6 = r6.Metric;
                a6 = (r6.UseAutomaticMetric != 0);
            }

            if (!hasV4 && !hasV6) return snap;
            snap.Present = true;
            snap.Metric = hasV4 ? (int)m4 : (int)m6;
            snap.Auto = (!hasV4 || a4) && (!hasV6 || a6);
            return snap;
        }

        private static bool _ipv4Boosted;
        private static readonly object _suppressedLock = new object();
        private static readonly HashSet<string> _suppressedIpv6Aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void SeedSuppressedIpv6(string csv)
        {
            lock (_suppressedLock)
            {
                _suppressedIpv6Aliases.Clear();
                if (string.IsNullOrEmpty(csv)) return;
                foreach (string part in csv.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string s = part.Trim();
                    if (!string.IsNullOrEmpty(s)) _suppressedIpv6Aliases.Add(s);
                }
            }
        }

        public static string GetSuppressedIpv6Csv()
        {
            lock (_suppressedLock)
            {
                if (_suppressedIpv6Aliases.Count == 0) return string.Empty;
                string[] arr = new string[_suppressedIpv6Aliases.Count];
                _suppressedIpv6Aliases.CopyTo(arr);
                return string.Join(",", arr);
            }
        }

        public static bool IsIpv6BindingEnabled(string alias)
        {
            if (string.IsNullOrEmpty(alias)) return false;
            try
            {
                string esc = alias.Replace("'", "''");
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    @"\\.\root\StandardCimv2",
                    "SELECT Enabled FROM MSFT_NetAdapterBindingSettingData WHERE Name = '" + esc + "' AND ComponentID = 'ms_tcpip6'"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        return obj["Enabled"] != null && Convert.ToBoolean(obj["Enabled"]);
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool SetIpv6BindingEnabled(string alias, bool enabled)
        {
            if (string.IsNullOrEmpty(alias)) return false;
            try
            {
                string esc = alias.Replace("'", "''");
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    @"\\.\root\StandardCimv2",
                    "SELECT * FROM MSFT_NetAdapterBindingSettingData WHERE Name = '" + esc + "' AND ComponentID = 'ms_tcpip6'"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        bool cur = obj["Enabled"] != null && Convert.ToBoolean(obj["Enabled"]);
                        if (cur == enabled) return true;
                        obj.InvokeMethod(enabled ? "Enable" : "Disable", null);
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool RestoreSuppressedIpv6Bindings(string keepSuppressedAlias)
        {
            List<string> toRestore = new List<string>();
            lock (_suppressedLock)
            {
                foreach (string alias in _suppressedIpv6Aliases)
                {
                    if (!string.IsNullOrEmpty(keepSuppressedAlias) &&
                        string.Equals(alias, keepSuppressedAlias, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    toRestore.Add(alias);
                }
            }
            bool anyRestored = false;
            foreach (string alias in toRestore)
            {
                if (SetIpv6BindingEnabled(alias, true)) anyRestored = true;
                lock (_suppressedLock) { _suppressedIpv6Aliases.Remove(alias); }
            }
            return anyRestored;
        }

        private static bool UpdateWmiInterfaceStore(uint ifIndex, bool auto, uint metric, string policyStore, ref Exception lastErr)
        {
            bool any = false;
            try
            {
                EnumerationOptions enumOpts = new EnumerationOptions();
                if (!string.IsNullOrEmpty(policyStore))
                {
                    enumOpts.Context.Add("PolicyStore", policyStore);
                }
                PutOptions putOpts = new PutOptions { Type = PutType.UpdateOnly };
                if (!string.IsNullOrEmpty(policyStore))
                {
                    putOpts.Context.Add("PolicyStore", policyStore);
                }

                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    new ManagementScope(@"\\.\root\StandardCimv2"),
                    new ObjectQuery("SELECT * FROM MSFT_NetIPInterface WHERE InterfaceIndex = " + ifIndex),
                    enumOpts))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        try
                        {
                            bool curAuto = obj["AutomaticMetric"] != null && Convert.ToByte(obj["AutomaticMetric"]) != 0;
                            uint curMetric = obj["InterfaceMetric"] != null ? Convert.ToUInt32(obj["InterfaceMetric"]) : 0;
                            if (curAuto == auto && (auto || curMetric == metric))
                            {
                                any = true;
                                continue;
                            }
                            obj["AutomaticMetric"] = (byte)(auto ? 1 : 0);
                            if (!auto) obj["InterfaceMetric"] = metric;
                            obj.Put(putOpts);
                            any = true;
                        }
                        catch (Exception ex) { lastErr = ex; }
                    }
                }
            }
            catch (Exception ex)
            {
                lastErr = ex;
            }
            return any;
        }

        public static void ApplyMetric(uint ifIndex, int metric)
        {
            if (ifIndex == 0) throw new InvalidOperationException("Adapter interface index is unavailable (adapter may be disabled).");
            Exception lastErr = null;
            bool updatedActive = UpdateWmiInterfaceStore(ifIndex, false, (uint)metric, null, ref lastErr);
            UpdateWmiInterfaceStore(ifIndex, false, (uint)metric, "PersistentStore", ref lastErr);

            if (!updatedActive)
            {
                // Fallback via iphlpapi SetIpInterfaceEntry (IPv4/IPv6)
                foreach (ushort family in new ushort[] { 2, 23 })
                {
                    NativeMethods.MIB_IPINTERFACE_ROW row = new NativeMethods.MIB_IPINTERFACE_ROW();
                    NativeMethods.InitializeIpInterfaceEntry(ref row);
                    row.Family = family;
                    row.InterfaceIndex = ifIndex;
                    if (NativeMethods.GetIpInterfaceEntry(ref row) == 0)
                    {
                        row.UseAutomaticMetric = 0;
                        row.Metric = (uint)metric;
                        if (family == 2 && row.SitePrefixLength > 32) row.SitePrefixLength = 0;
                        if (family == 23 && row.SitePrefixLength > 128) row.SitePrefixLength = 0;
                        uint rc = NativeMethods.SetIpInterfaceEntry(ref row);
                        if (rc == 0) updatedActive = true;
                    }
                }
            }

            if (!updatedActive)
            {
                throw lastErr ?? new InvalidOperationException("Failed to set metric on interface index " + ifIndex);
            }
        }

        public static void RestoreAutoMetric(uint ifIndex)
        {
            if (ifIndex == 0) throw new InvalidOperationException("Adapter interface index is unavailable (adapter may be disabled).");
            Exception lastErr = null;
            bool updatedActive = UpdateWmiInterfaceStore(ifIndex, true, 0, null, ref lastErr);
            UpdateWmiInterfaceStore(ifIndex, true, 0, "PersistentStore", ref lastErr);

            if (!updatedActive)
            {
                foreach (ushort family in new ushort[] { 2, 23 })
                {
                    NativeMethods.MIB_IPINTERFACE_ROW row = new NativeMethods.MIB_IPINTERFACE_ROW();
                    NativeMethods.InitializeIpInterfaceEntry(ref row);
                    row.Family = family;
                    row.InterfaceIndex = ifIndex;
                    if (NativeMethods.GetIpInterfaceEntry(ref row) == 0)
                    {
                        row.UseAutomaticMetric = 1;
                        row.Metric = 0;
                        if (family == 2 && row.SitePrefixLength > 32) row.SitePrefixLength = 0;
                        if (family == 23 && row.SitePrefixLength > 128) row.SitePrefixLength = 0;
                        if (NativeMethods.SetIpInterfaceEntry(ref row) == 0) updatedActive = true;
                    }
                }
            }

            if (!updatedActive)
            {
                throw lastErr ?? new InvalidOperationException("Failed to restore automatic metric on interface index " + ifIndex);
            }
        }

        public static int ReadDefaultRouteMetric(uint ifIndex)
        {
            return ReadDefaultRouteMetricCore(ifIndex, false);
        }

        public static int ReadIpv4DefaultRouteMetric(uint ifIndex)
        {
            return ReadDefaultRouteMetricCore(ifIndex, true);
        }

        private static int ReadDefaultRouteMetricCore(uint ifIndex, bool ipv4NetMgmtOnly)
        {
            if (ifIndex == 0) return 0;
            int maxMetric = 0;
            try
            {
                string query = ipv4NetMgmtOnly
                    ? "SELECT RouteMetric, Protocol FROM MSFT_NetRoute WHERE InterfaceIndex = " + ifIndex + " AND DestinationPrefix = '0.0.0.0/0'"
                    : "SELECT RouteMetric FROM MSFT_NetRoute WHERE InterfaceIndex = " + ifIndex + " AND (DestinationPrefix = '0.0.0.0/0' OR DestinationPrefix = '::/0')";
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    @"\\.\root\StandardCimv2", query))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        try
                        {
                            if (ipv4NetMgmtOnly)
                            {
                                string proto = Convert.ToString(obj["Protocol"] ?? string.Empty);
                                if (!string.IsNullOrEmpty(proto) &&
                                    !string.Equals(proto, "NetMgmt", StringComparison.OrdinalIgnoreCase) &&
                                    !string.Equals(proto, "3", StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }
                            }
                            int rm = obj["RouteMetric"] != null ? Convert.ToInt32(obj["RouteMetric"]) : 0;
                            if (rm > maxMetric) maxMetric = rm;
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return maxMetric;
        }

        private static void UpdateDefaultRouteMetricCore(uint ifIndex, ushort targetMetric, int minExistingInclusive, bool ipv4NetMgmtOnly)
        {
            if (ifIndex == 0) return;
            foreach (string store in new string[] { null, "PersistentStore" })
            {
                try
                {
                    EnumerationOptions enumOpts = new EnumerationOptions();
                    if (!string.IsNullOrEmpty(store)) enumOpts.Context.Add("PolicyStore", store);
                    PutOptions putOpts = new PutOptions { Type = PutType.UpdateOnly };
                    if (!string.IsNullOrEmpty(store)) putOpts.Context.Add("PolicyStore", store);

                    string query = ipv4NetMgmtOnly
                        ? "SELECT * FROM MSFT_NetRoute WHERE InterfaceIndex = " + ifIndex + " AND DestinationPrefix = '0.0.0.0/0'"
                        : "SELECT * FROM MSFT_NetRoute WHERE InterfaceIndex = " + ifIndex + " AND (DestinationPrefix = '0.0.0.0/0' OR DestinationPrefix = '::/0')";
                    using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                        new ManagementScope(@"\\.\root\StandardCimv2"),
                        new ObjectQuery(query),
                        enumOpts))
                    {
                        foreach (ManagementObject obj in searcher.Get())
                        {
                            try
                            {
                                if (ipv4NetMgmtOnly)
                                {
                                    string proto = Convert.ToString(obj["Protocol"] ?? string.Empty);
                                    if (!string.IsNullOrEmpty(proto) &&
                                        !string.Equals(proto, "NetMgmt", StringComparison.OrdinalIgnoreCase) &&
                                        !string.Equals(proto, "3", StringComparison.OrdinalIgnoreCase))
                                    {
                                        continue;
                                    }
                                }
                                int rm = obj["RouteMetric"] != null ? Convert.ToInt32(obj["RouteMetric"]) : 0;
                                bool shouldUpdate = (minExistingInclusive >= 0) ? (rm >= minExistingInclusive) : (rm != targetMetric);
                                if (shouldUpdate)
                                {
                                    obj["RouteMetric"] = targetMetric;
                                    obj.Put(putOpts);
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
        }

        public static void NormalizeDefaultRouteMetrics(uint ifIndex, bool clearAllNonZero)
        {
            UpdateDefaultRouteMetricCore(ifIndex, 0, clearAllNonZero ? -1 : 500, false);
        }

        public static void SetDefaultRouteMetric(uint ifIndex, ushort routeMetric)
        {
            UpdateDefaultRouteMetricCore(ifIndex, routeMetric, -1, true);
        }

        public static bool ResolveAutoMetricTies(List<AdapterInfo> allPhysical, NetworkInterface[] allNics, AdapterInfo left, AdapterInfo right)
        {
            if (allPhysical == null || allPhysical.Count < 2) return false;
            List<AdapterInfo> connected = new List<AdapterInfo>();
            Dictionary<uint, int> autoMetrics = new Dictionary<uint, int>();
            int minAuto = int.MaxValue;

            foreach (AdapterInfo ad in allPhysical)
            {
                if (ad == null || string.IsNullOrEmpty(ad.Name)) continue;
                uint idx;
                string reason;
                if (!CheckAdapterFastConnected(ad.Name, allNics, out idx, out reason)) continue;
                uint useIdx = (idx != 0) ? idx : ad.IfIndex;
                if (useIdx == 0) continue;
                ad.IfIndex = useIdx;
                MetricSnapshot ms = ReadInterfaceMetric(useIdx);
                if (!ms.Present || !ms.Auto) continue;
                connected.Add(ad);
                autoMetrics[useIdx] = ms.Metric;
                if (ms.Metric < minAuto) minAuto = ms.Metric;
            }

            if (connected.Count < 2) return false;
            List<AdapterInfo> tiedTop = new List<AdapterInfo>();
            foreach (AdapterInfo ad in connected)
            {
                if (autoMetrics[ad.IfIndex] == minAuto) tiedTop.Add(ad);
            }
            if (tiedTop.Count < 2) return false;

            tiedTop.Sort(delegate(AdapterInfo a, AdapterInfo b)
            {
                int tetherCmp = a.IsTether.CompareTo(b.IsTether);
                if (tetherCmp != 0) return tetherCmp;
                int wiredCmp = b.IsWired.CompareTo(a.IsWired);
                if (wiredCmp != 0) return wiredCmp;
                int speedCmp = b.SpeedBps.CompareTo(a.SpeedBps);
                if (speedCmp != 0) return speedCmp;
                int slotA = (left != null && string.Equals(a.Name, left.Name, StringComparison.OrdinalIgnoreCase)) ? 0
                          : ((right != null && string.Equals(a.Name, right.Name, StringComparison.OrdinalIgnoreCase)) ? 1 : 2);
                int slotB = (left != null && string.Equals(b.Name, left.Name, StringComparison.OrdinalIgnoreCase)) ? 0
                          : ((right != null && string.Equals(b.Name, right.Name, StringComparison.OrdinalIgnoreCase)) ? 1 : 2);
                int slotCmp = slotA.CompareTo(slotB);
                if (slotCmp != 0) return slotCmp;
                return a.IfIndex.CompareTo(b.IfIndex);
            });

            bool changed = false;
            if (ReadIpv4DefaultRouteMetric(tiedTop[0].IfIndex) != 0)
            {
                SetDefaultRouteMetric(tiedTop[0].IfIndex, 0);
                if (ReadIpv4DefaultRouteMetric(tiedTop[0].IfIndex) == 0) changed = true;
            }
            for (int i = 1; i < tiedTop.Count; i++)
            {
                ushort desiredRm = (ushort)(i * 5);
                if (ReadIpv4DefaultRouteMetric(tiedTop[i].IfIndex) != desiredRm)
                {
                    SetDefaultRouteMetric(tiedTop[i].IfIndex, desiredRm);
                    if (ReadIpv4DefaultRouteMetric(tiedTop[i].IfIndex) == desiredRm) changed = true;
                }
            }
            return changed;
        }

        public static bool HasDefaultIpv6Route(uint ifIndex)
        {
            if (ifIndex == 0) return false;
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    @"\\.\root\StandardCimv2",
                    "SELECT DestinationPrefix FROM MSFT_NetRoute WHERE InterfaceIndex = " + ifIndex +
                    " AND DestinationPrefix = '::/0'"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool AnyOtherDefaultIpv6Route(uint excludeIfIndex, List<AdapterInfo> allAdapters)
        {
            if (allAdapters == null || allAdapters.Count == 0) return false;
            try
            {
                HashSet<uint> physIndices = new HashSet<uint>();
                foreach (AdapterInfo a in allAdapters)
                {
                    if (a != null && a.IsUp && a.IfIndex != 0 && a.IfIndex != excludeIfIndex)
                    {
                        physIndices.Add(a.IfIndex);
                    }
                }
                if (physIndices.Count == 0) return false;

                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    @"\\.\root\StandardCimv2",
                    "SELECT InterfaceIndex FROM MSFT_NetRoute WHERE DestinationPrefix = '::/0'"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        try
                        {
                            uint idx = obj["InterfaceIndex"] != null ? Convert.ToUInt32(obj["InterfaceIndex"]) : 0;
                            if (idx != 0 && physIndices.Contains(idx)) return true;
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return false;
        }

        private static void RunNetshPrefixPolicy(int ipv4Precedence)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "netsh.exe",
                    Arguments = "interface ipv6 set prefixpolicy ::ffff:0:0/96 " + ipv4Precedence + " 4 active",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(2000);
                }
            }
            catch { }
        }

        public static void SyncIpv6FallbackPreference(AdapterInfo primary, List<AdapterInfo> allAdapters, bool isAutoMode)
        {
            if (isAutoMode || primary == null || primary.IfIndex == 0)
            {
                RestoreSuppressedIpv6Bindings(null);
                RestoreIpv6PreferenceIfChanged();
                return;
            }

            bool wasPrimarySuppressed = false;
            lock (_suppressedLock)
            {
                wasPrimarySuppressed = _suppressedIpv6Aliases.Remove(primary.Name);
            }
            if (wasPrimarySuppressed)
            {
                SetIpv6BindingEnabled(primary.Name, true);
            }

            bool priHasV6 = HasDefaultIpv6Route(primary.IfIndex);
            if (priHasV6 || wasPrimarySuppressed)
            {
                RestoreSuppressedIpv6Bindings(null);
            }
            else if (allAdapters != null)
            {
                foreach (AdapterInfo other in allAdapters)
                {
                    if (other == null || string.Equals(other.Name, primary.Name, StringComparison.OrdinalIgnoreCase)) continue;
                    if (other.IfIndex == 0) continue;
                    if (IsIpv6BindingEnabled(other.Name) && HasDefaultIpv6Route(other.IfIndex))
                    {
                        if (SetIpv6BindingEnabled(other.Name, false))
                        {
                            lock (_suppressedLock) { _suppressedIpv6Aliases.Add(other.Name); }
                        }
                    }
                }
            }

            bool otherHasV6 = !priHasV6 && !wasPrimarySuppressed && AnyOtherDefaultIpv6Route(primary.IfIndex, allAdapters);
            if (otherHasV6)
            {
                if (!_ipv4Boosted)
                {
                    RunNetshPrefixPolicy(45);
                    _ipv4Boosted = true;
                }
            }
            else if (_ipv4Boosted)
            {
                RunNetshPrefixPolicy(35);
                _ipv4Boosted = false;
            }
        }

        public static void RestoreIpv6PreferenceIfChanged()
        {
            if (_ipv4Boosted)
            {
                RunNetshPrefixPolicy(35);
                _ipv4Boosted = false;
            }
        }

        public static uint GetBestInterfaceForPublic()
        {
            try
            {
                NativeMethods.SOCKADDR_IN sa = new NativeMethods.SOCKADDR_IN
                {
                    sin_family = 2,
                    sin_addr = 0x08080808u,
                    sin_zero = new byte[8]
                };
                uint bestIdx = 0;
                if (NativeMethods.GetBestInterfaceEx(ref sa, out bestIdx) == 0) return bestIdx;
            }
            catch { }
            return 0;
        }

        public static void GetBestInterfaces(out uint bestV4If, out uint bestV6If)
        {
            bestV4If = GetBestInterfaceForPublic();
            bestV6If = 0;
            try
            {
                NativeMethods.SOCKADDR_IN6 sa6 = new NativeMethods.SOCKADDR_IN6
                {
                    sin6_family = 23,
                    sin6_addr = IPAddress.Parse("2606:4700:4700::1111").GetAddressBytes()
                };
                uint idx6 = 0;
                if (NativeMethods.GetBestInterfaceEx(ref sa6, out idx6) == 0) bestV6If = idx6;
            }
            catch { }
        }

        public static string ResolveInterfaceAlias(uint ifIndex, NetworkInterface[] allNics)
        {
            if (ifIndex == 0 || allNics == null) return string.Empty;
            foreach (NetworkInterface nic in allNics)
            {
                try
                {
                    IPInterfaceProperties props = nic.GetIPProperties();
                    if (nic.Supports(NetworkInterfaceComponent.IPv4) && (uint)props.GetIPv4Properties().Index == ifIndex)
                        return nic.Name;
                    if (nic.Supports(NetworkInterfaceComponent.IPv6) && (uint)props.GetIPv6Properties().Index == ifIndex)
                        return nic.Name;
                }
                catch { }
            }
            return string.Empty;
        }

        public static void FlushCaches()
        {
            FlushCachesCore(true);
        }

        internal static void FlushCachesCore(bool flushIpPathTable)
        {
            try { NativeMethods.DnsFlushResolverCache(); } catch { }
            if (flushIpPathTable)
            {
                try { NativeMethods.FlushIpPathTable(0); } catch { }
            }
        }

        public static AdapterStatus ProbeAdapter(string alias, NetworkInterface[] allNics)
        {
            AdapterStatus st = new AdapterStatus();
            if (string.IsNullOrEmpty(alias) || allNics == null) return st;

            NetworkInterface nic = null;
            foreach (NetworkInterface n in allNics)
            {
                if (string.Equals(n.Name, alias, StringComparison.OrdinalIgnoreCase) &&
                    n.OperationalStatus == OperationalStatus.Up)
                {
                    nic = n;
                    break;
                }
            }
            if (nic == null) return st;

            try
            {
                IPInterfaceStatistics stats = nic.GetIPStatistics();
                st.RxBytes = stats.BytesReceived;
                st.TxBytes = stats.BytesSent;
            }
            catch { }

            string ipv4 = null;
            bool hasGateway = false;
            try
            {
                IPInterfaceProperties ipProps = nic.GetIPProperties();
                hasGateway = (ipProps.GatewayAddresses != null && ipProps.GatewayAddresses.Count > 0);
                foreach (UnicastIPAddressInformation ua in ipProps.UnicastAddresses)
                {
                    if (ua.Address != null && ua.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        string s = ua.Address.ToString();
                        if (!s.StartsWith("169.254.", StringComparison.Ordinal))
                        {
                            ipv4 = s;
                            break;
                        }
                    }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(ipv4) || !hasGateway)
            {
                st.IpAddress = ipv4 ?? string.Empty;
                st.Health = string.IsNullOrEmpty(ipv4) ? NetHealth.NoLink : NetHealth.Offline;
                return st;
            }

            st.IpAddress = ipv4;
            st.Health = NetHealth.Offline;
            IPAddress localBind = IPAddress.Parse(ipv4);
            string[] probes = new string[] { "1.1.1.1", "8.8.8.8" };

            foreach (string target in probes)
            {
                TcpClient tcp = new TcpClient(AddressFamily.InterNetwork);
                IAsyncResult iar = null;
                Stopwatch sw = Stopwatch.StartNew();
                try
                {
                    tcp.LingerState = new LingerOption(true, 0);
                    tcp.Client.Bind(new IPEndPoint(localBind, 0));
                    iar = tcp.BeginConnect(target, 443, null, null);
                    if (iar.AsyncWaitHandle.WaitOne(750))
                    {
                        tcp.EndConnect(iar);
                        sw.Stop();
                        int ms = (int)sw.ElapsedMilliseconds;
                        st.LatencyMs = ms;
                        st.Health = ms < 150 ? NetHealth.Online : NetHealth.Slow;
                        break;
                    }
                }
                catch { }
                finally
                {
                    try { tcp.Close(); } catch { }
                    if (iar != null) { try { iar.AsyncWaitHandle.Close(); } catch { } }
                }
            }
            return st;
        }

        public static bool CheckAdapterFastConnected(string alias, NetworkInterface[] allNics, out uint resolvedIfIndex, out string reason)
        {
            resolvedIfIndex = 0;
            reason = string.Empty;
            if (string.IsNullOrEmpty(alias))
            {
                reason = "is unavailable";
                return false;
            }
            if (allNics == null)
            {
                try { allNics = NetworkInterface.GetAllNetworkInterfaces(); }
                catch
                {
                    reason = "network state could not be read";
                    return false;
                }
            }

            NetworkInterface nic = null;
            foreach (NetworkInterface n in allNics)
            {
                if (string.Equals(n.Name, alias, StringComparison.OrdinalIgnoreCase))
                {
                    nic = n;
                    break;
                }
            }

            if (nic == null || nic.OperationalStatus != OperationalStatus.Up)
            {
                reason = "is not connected";
                return false;
            }

            try
            {
                IPInterfaceProperties props = nic.GetIPProperties();
                if (nic.Supports(NetworkInterfaceComponent.IPv4))
                    resolvedIfIndex = (uint)props.GetIPv4Properties().Index;
                else if (nic.Supports(NetworkInterfaceComponent.IPv6))
                    resolvedIfIndex = (uint)props.GetIPv6Properties().Index;

                bool hasUsableIp = false;
                foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                {
                    if (ua.Address == null) continue;
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        if (!ua.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                        {
                            hasUsableIp = true;
                            break;
                        }
                    }
                    else if (ua.Address.AddressFamily == AddressFamily.InterNetworkV6 && !ua.Address.IsIPv6LinkLocal)
                    {
                        hasUsableIp = true;
                        break;
                    }
                }

                if (!hasUsableIp)
                {
                    reason = "has no IP address";
                    return false;
                }

                if (props.GatewayAddresses == null || props.GatewayAddresses.Count == 0)
                {
                    if (resolvedIfIndex == 0 || (!HasAnyDefaultRoute(resolvedIfIndex)))
                    {
                        reason = "has no active connection";
                        return false;
                    }
                }
                return true;
            }
            catch
            {
                reason = "is not connected";
                return false;
            }
        }

        public static bool HasAnyDefaultRoute(uint ifIndex)
        {
            if (ifIndex == 0) return false;
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    @"\\.\root\StandardCimv2",
                    "SELECT DestinationPrefix FROM MSFT_NetRoute WHERE InterfaceIndex = " + ifIndex +
                    " AND (DestinationPrefix = '0.0.0.0/0' OR DestinationPrefix = '::/0')"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static uint TryResolveIfIndex(string alias, NetworkInterface[] allNics)
        {
            if (string.IsNullOrEmpty(alias) || allNics == null) return 0;
            foreach (NetworkInterface nic in allNics)
            {
                if (!string.Equals(nic.Name, alias, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    IPInterfaceProperties props = nic.GetIPProperties();
                    if (nic.Supports(NetworkInterfaceComponent.IPv4))
                        return (uint)props.GetIPv4Properties().Index;
                    if (nic.Supports(NetworkInterfaceComponent.IPv6))
                        return (uint)props.GetIPv6Properties().Index;
                }
                catch { }
            }
            return 0;
        }

        public static string FormatBytes(long bytes)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            if (bytes >= 1099511627776L) return string.Format(inv, "{0:N2} TB", bytes / 1099511627776.0);
            if (bytes >= 1073741824L)    return string.Format(inv, "{0:N2} GB", bytes / 1073741824.0);
            if (bytes >= 1048576L)       return string.Format(inv, "{0:N1} MB", bytes / 1048576.0);
            if (bytes >= 1024L)          return string.Format(inv, "{0:N0} KB", bytes / 1024.0);
            return bytes + " B";
        }
    }

    #endregion

    #region Theme & Settings Dialog

    internal sealed class ThemePalette
    {
        public bool IsLight;
        public Color WindowBg;
        public Color WindowBorder;
        public Color CardBg;
        public Color CardHoverBg;
        public Color CardActiveBg;
        public Color CardBorder;
        public Color CardActiveBorder;
        public Color BtnBg;
        public Color BtnHoverBg;
        public Color BtnActiveBg;
        public Color Accent;
        public Color TextPrimary;
        public Color TextSecondary;
        public Color TextMuted;
        public Color GreenDot;
        public Color AmberDot;
        public Color RedDot;
        public Color BlueDot;
        public Color GreyDot;
        public Color RxGreen;
        public Color TxOrange;
        public Color ExitBtnBg;
        public Color ExitBtnFg;
        public Color ExitBtnBorder;

        public static ThemePalette LoadFromWindows()
        {
            bool light = false;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("AppsUseLightTheme");
                        if (v != null && Convert.ToInt32(v) == 1) light = true;
                    }
                }
            }
            catch { }

            if (light)
            {
                return new ThemePalette
                {
                    IsLight = true,
                    WindowBg = Color.FromArgb(247, 248, 250),
                    WindowBorder = Color.FromArgb(205, 210, 218),
                    CardBg = Color.FromArgb(236, 239, 244),
                    CardHoverBg = Color.FromArgb(227, 232, 239),
                    CardActiveBg = Color.FromArgb(221, 236, 249),
                    CardBorder = Color.FromArgb(210, 215, 223),
                    CardActiveBorder = Color.FromArgb(12, 116, 192),
                    BtnBg = Color.FromArgb(232, 235, 240),
                    BtnHoverBg = Color.FromArgb(218, 223, 232),
                    BtnActiveBg = Color.FromArgb(211, 230, 246),
                    Accent = Color.FromArgb(12, 116, 192),
                    TextPrimary = Color.FromArgb(24, 26, 31),
                    TextSecondary = Color.FromArgb(88, 94, 106),
                    TextMuted = Color.FromArgb(132, 138, 150),
                    GreenDot = Color.FromArgb(39, 155, 76),
                    AmberDot = Color.FromArgb(204, 146, 24),
                    RedDot = Color.FromArgb(205, 58, 58),
                    BlueDot = Color.FromArgb(12, 116, 192),
                    GreyDot = Color.FromArgb(156, 163, 175),
                    RxGreen = Color.FromArgb(38, 138, 72),
                    TxOrange = Color.FromArgb(196, 108, 30),
                    ExitBtnBg = Color.FromArgb(243, 217, 217),
                    ExitBtnFg = Color.FromArgb(192, 57, 43),
                    ExitBtnBorder = Color.FromArgb(216, 168, 168)
                };
            }

            return new ThemePalette
            {
                IsLight = false,
                WindowBg = Color.FromArgb(28, 29, 34),
                WindowBorder = Color.FromArgb(56, 58, 66),
                CardBg = Color.FromArgb(38, 40, 47),
                CardHoverBg = Color.FromArgb(46, 48, 56),
                CardActiveBg = Color.FromArgb(33, 52, 66),
                CardBorder = Color.FromArgb(58, 60, 70),
                CardActiveBorder = Color.FromArgb(76, 194, 255),
                BtnBg = Color.FromArgb(44, 46, 54),
                BtnHoverBg = Color.FromArgb(56, 59, 69),
                BtnActiveBg = Color.FromArgb(33, 58, 74),
                Accent = Color.FromArgb(76, 194, 255),
                TextPrimary = Color.FromArgb(242, 244, 248),
                TextSecondary = Color.FromArgb(174, 180, 192),
                TextMuted = Color.FromArgb(118, 124, 136),
                GreenDot = Color.FromArgb(52, 199, 89),
                AmberDot = Color.FromArgb(229, 181, 58),
                RedDot = Color.FromArgb(229, 78, 78),
                BlueDot = Color.FromArgb(76, 194, 255),
                GreyDot = Color.FromArgb(110, 116, 126),
                RxGreen = Color.FromArgb(79, 180, 119),
                TxOrange = Color.FromArgb(217, 138, 61),
                ExitBtnBg = Color.FromArgb(77, 46, 46),
                ExitBtnFg = Color.FromArgb(255, 158, 158),
                ExitBtnBorder = Color.FromArgb(120, 64, 64)
            };
        }
    }

    internal sealed class SettingsDialog : Form
    {
        private readonly ComboBox _cbLeft;
        private readonly ComboBox _cbRight;
        private readonly TextBox _tbHigh;
        private readonly TextBox _tbLow;
        private readonly CheckBox _chkAuto;
        private readonly CheckBox _chkShowOther;
        private readonly List<AdapterInfo> _adapters;
        private readonly float _scale;

        public string SelectedLeft { get; private set; }
        public string SelectedRight { get; private set; }
        public int HighMetric { get; private set; }
        public int LowMetric { get; private set; }
        public bool Autostart { get; private set; }
        public bool ShowOther { get; private set; }
        public bool ExitRequested { get; private set; }

        public SettingsDialog(List<AdapterInfo> adapters, AppConfig cfg, ThemePalette theme)
        {
            _adapters = adapters;
            Text = "Netorious Settings";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Segoe UI", 9.2f);
            BackColor = theme.WindowBg;
            ForeColor = theme.TextPrimary;

            using (Graphics g = CreateGraphics())
            {
                _scale = Math.Max(1f, g.DpiX / 96f);
            }

            if (!theme.IsLight)
            {
                int dark = 1;
                try { NativeMethods.DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)); } catch { }
            }

            int y = Px(16);
            Label lblLeft = MakeLabel("Left adapter:", Px(18), y + Px(4), theme.TextSecondary);
            _cbLeft = MakeCombo(Px(136), y, Px(204), theme);
            y += Px(34);

            Label lblRight = MakeLabel("Right adapter:", Px(18), y + Px(4), theme.TextSecondary);
            _cbRight = MakeCombo(Px(136), y, Px(204), theme);
            y += Px(36);

            foreach (AdapterInfo a in _adapters)
            {
                _cbLeft.Items.Add(a);
                _cbRight.Items.Add(a);
            }
            SelectByName(_cbLeft, cfg.LeftAlias);
            SelectByName(_cbRight, cfg.RightAlias);

            Label lblHi = MakeLabel("Priority metric:", Px(18), y + Px(4), theme.TextSecondary);
            _tbHigh = MakeTextBox(Px(136), y, Px(66), cfg.HighMetric.ToString(), theme);
            Label lblHint = MakeLabel("10–30 for VPN safety", Px(210), y + Px(5), theme.TextMuted);
            lblHint.Font = new Font("Segoe UI", 8f);
            y += Px(32);

            Label lblLo = MakeLabel("Secondary metric:", Px(18), y + Px(4), theme.TextSecondary);
            _tbLow = MakeTextBox(Px(136), y, Px(66), cfg.LowMetric.ToString(), theme);
            y += Px(34);

            _chkAuto = new CheckBox
            {
                Text = "Start elevated with Windows (no UAC prompt)",
                Location = new Point(Px(18), y),
                Size = new Size(Px(322), Px(24)),
                Checked = AutostartManager.IsEnabled(false),
                ForeColor = theme.TextPrimary,
                BackColor = theme.WindowBg
            };
            y += Px(28);

            _chkShowOther = new CheckBox
            {
                Text = "Show 'Other' adapter switcher on main screen",
                Location = new Point(Px(18), y),
                Size = new Size(Px(322), Px(24)),
                Checked = cfg.ShowOther,
                ForeColor = theme.TextPrimary,
                BackColor = theme.WindowBg
            };
            y += Px(34);

            Button btnExit = new Button
            {
                Text = "Exit",
                Location = new Point(Px(18), y),
                Size = new Size(Px(76), Px(30)),
                FlatStyle = FlatStyle.Flat,
                BackColor = theme.ExitBtnBg,
                ForeColor = theme.ExitBtnFg,
                Cursor = Cursors.Hand
            };
            btnExit.FlatAppearance.BorderColor = theme.ExitBtnBorder;
            btnExit.Click += delegate
            {
                ExitRequested = true;
                DialogResult = DialogResult.Abort;
                Close();
            };

            Button btnCancel = MakeButton("Cancel", Px(172), y, Px(80), theme, false);
            btnCancel.DialogResult = DialogResult.Cancel;

            Button btnSave = MakeButton("Save", Px(260), y, Px(80), theme, true);
            btnSave.Click += OnSaveClick;

            Controls.AddRange(new Control[]
            {
                lblLeft, _cbLeft, lblRight, _cbRight,
                lblHi, _tbHigh, lblHint, lblLo, _tbLow,
                _chkAuto, _chkShowOther, btnExit, btnCancel, btnSave
            });
            ClientSize = new Size(Px(358), btnSave.Bottom + Px(16));
            ShowOther = cfg.ShowOther;
            AcceptButton = btnSave;
            CancelButton = btnCancel;
        }

        private int Px(float v) { return (int)Math.Round(v * _scale); }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Rectangle wa = (Owner != null && Owner.Visible)
                ? Screen.FromControl(Owner).WorkingArea
                : Screen.FromPoint(Cursor.Position).WorkingArea;
            int x = Math.Max(wa.Left + 8, Math.Min(Left, wa.Right - Width - 8));
            int y = Math.Max(wa.Top + 8, Math.Min(Top, wa.Bottom - Height - 8));
            Location = new Point(x, y);
            Activate();
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            AdapterInfo left = _cbLeft.SelectedItem as AdapterInfo;
            AdapterInfo right = _cbRight.SelectedItem as AdapterInfo;
            if (left == null || right == null || string.Equals(left.Name, right.Name, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "Choose two distinct physical network adapters.", "Netorious", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int hi, lo;
            if (!int.TryParse(_tbHigh.Text.Trim(), out hi) || !int.TryParse(_tbLow.Text.Trim(), out lo))
            {
                MessageBox.Show(this, "Metrics must be whole numbers.", "Netorious", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (hi < 1 || lo > 999999 || hi >= lo)
            {
                MessageBox.Show(this, "Metrics must be between 1 and 999999, with Priority smaller than Secondary.", "Netorious", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SelectedLeft = left.Name;
            SelectedRight = right.Name;
            HighMetric = hi;
            LowMetric = lo;
            Autostart = _chkAuto.Checked;
            ShowOther = _chkShowOther.Checked;
            DialogResult = DialogResult.OK;
            Close();
        }

        private static void SelectByName(ComboBox cb, string name)
        {
            for (int i = 0; i < cb.Items.Count; i++)
            {
                AdapterInfo a = cb.Items[i] as AdapterInfo;
                if (a != null && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    cb.SelectedIndex = i;
                    return;
                }
            }
            if (cb.Items.Count > 0) cb.SelectedIndex = 0;
        }

        private static Label MakeLabel(string text, int x, int y, Color fg)
        {
            return new Label { Text = text, Location = new Point(x, y), AutoSize = true, ForeColor = fg };
        }

        private static ComboBox MakeCombo(int x, int y, int w, ThemePalette theme)
        {
            return new ComboBox
            {
                Location = new Point(x, y),
                Width = w,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = theme.CardBg,
                ForeColor = theme.TextPrimary,
                FlatStyle = FlatStyle.Flat
            };
        }

        private static TextBox MakeTextBox(int x, int y, int w, string text, ThemePalette theme)
        {
            return new TextBox
            {
                Location = new Point(x, y),
                Width = w,
                Text = text,
                TextAlign = HorizontalAlignment.Center,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = theme.CardBg,
                ForeColor = theme.TextPrimary
            };
        }

        private Button MakeButton(string text, int x, int y, int w, ThemePalette theme, bool accent)
        {
            Button b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, Px(30)),
                FlatStyle = FlatStyle.Flat,
                BackColor = accent ? theme.BtnActiveBg : theme.BtnBg,
                ForeColor = accent ? theme.Accent : theme.TextPrimary,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = accent ? theme.CardActiveBorder : theme.CardBorder;
            return b;
        }
    }

    #endregion

    #region Main Card UI

    internal sealed class MainForm : Form
    {
        private enum HitTarget
        {
            None,
            LeftCard,
            RightCard,
            LeftProps,
            RightProps,
            AutoBtn,
            OtherBox,
            SwapBtn,
            DnsBtn,
            SettingsBtn,
            MinBtn
        }

        private readonly AppConfig _cfg;
        private List<AdapterInfo> _adapters;
        private AdapterInfo _left;
        private AdapterInfo _right;
        private AdapterInfo _other;
        private AdapterStatus _leftStatus = new AdapterStatus { Health = NetHealth.Checking };
        private AdapterStatus _rightStatus = new AdapterStatus { Health = NetHealth.Checking };
        private SwitchMode _mode = SwitchMode.Left;
        private SwitchMode _lastSide = SwitchMode.Left;
        private int _liveLeftMetric;
        private int _liveRightMetric;
        private int _liveOtherMetric;
        private uint _actualActiveIf;
        private uint _actualV6If;
        private string _externalActiveAlias = string.Empty;
        private bool _metricsValid = true;
        private bool _routeConflict = false;
        private string _transientStatus = string.Empty;
        private Color _transientColor;
        private DateTime _transientUntil = DateTime.MinValue;
        private DateTime _optimisticUntil = DateTime.MinValue;
        private int _switchEpoch = 0;

        private ThemePalette _theme;
        private float _scale = 1f;
        private float _dpiY = 96f;
        private IntPtr _hfBrand, _hfHeaderGear, _hfHeaderMin, _hfPill, _hfPillBold;
        private IntPtr _hfCardTitle, _hfCardGear, _hfCardIp, _hfCardLat, _hfSmall, _hfStatus;
        private HitTarget _hover = HitTarget.None;
        private bool _dragging = false;
        private Point _dragCursorStart;
        private Point _dragFormStart;

        private RectangleF _rSettings, _rMin;
        private RectangleF _rLeftCard, _rRightCard, _rLeftProps, _rRightProps;
        private RectangleF _rAutoBtn, _rOtherBox, _rSwapBtn, _rDnsBtn;

        private readonly ToolTip _toolTip = new ToolTip { InitialDelay = 350, ReshowDelay = 100 };
        private HitTarget _lastTipTarget = HitTarget.None;

        private readonly NotifyIcon _tray = new NotifyIcon();
        private readonly ContextMenu _trayMenu = new ContextMenu();
        private readonly ContextMenu _otherMenu = new ContextMenu();
        private MenuItem _miLeft, _miRight, _miAuto, _miDns, _miShow, _miSettings, _miExit;
        private SettingsDialog _activeSettingsDlg;
        private Icon _appIcon;
        private Icon _trayIcon;

        private readonly object _workLock = new object();
        private readonly Queue<Action> _workQueue = new Queue<Action>();
        private readonly AutoResetEvent _workSignal = new AutoResetEvent(false);
        private readonly ManualResetEvent _stopEvent = new ManualResetEvent(false);
        private readonly AutoResetEvent _probeWake = new AutoResetEvent(false);
        private Thread _workerThread;
        private Thread _probeThread;
        private System.Windows.Forms.Timer _propsTimer;
        private string _propsAlias;
        private bool _propsFound;
        private int _propsTicks;
        private EventWaitHandle _wakeEvent;
        private RegisteredWaitHandle _wakeReg;
        private bool _netEventsHooked;
        private readonly bool _startInTray;
        private bool _allowShow;
        private bool _workersStarted;

        public MainForm(AppConfig cfg, List<AdapterInfo> adapters, AdapterInfo left, AdapterInfo right, EventWaitHandle wakeEvent)
            : this(cfg, adapters, left, right, wakeEvent, false)
        {
        }

        public MainForm(AppConfig cfg, List<AdapterInfo> adapters, AdapterInfo left, AdapterInfo right, EventWaitHandle wakeEvent, bool startInTray)
        {
            _cfg = cfg;
            _adapters = adapters;
            _left = left;
            _right = right;
            _wakeEvent = wakeEvent;
            _startInTray = startInTray;
            _allowShow = !startInTray;
            _theme = ThemePalette.LoadFromWindows();

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            Text = "Netorious";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            MaximizeBox = false;
            MinimizeBox = false;

            using (Graphics g = CreateGraphics())
            {
                _scale = Math.Max(1f, g.DpiX / 96f);
                _dpiY = g.DpiY > 0 ? g.DpiY : 96f;
            }
            InitGdiFonts();
            ClientSize = new Size(Px(460), Px(214));
            ComputeLayoutRects();
            AnchorBottomRight();
            ApplyDwmChrome();

            // Determine initial mode cleanly from config or fast kernel metric read
            MetricSnapshot lm = NetworkEngine.ReadInterfaceMetric(_left.IfIndex);
            MetricSnapshot rm = NetworkEngine.ReadInterfaceMetric(_right.IfIndex);
            _liveLeftMetric = lm.Present ? lm.Metric : _cfg.HighMetric;
            _liveRightMetric = rm.Present ? rm.Metric : _cfg.LowMetric;
            _metricsValid = lm.Present && rm.Present;

            _other = FindOtherAdapter(_adapters, _cfg.OtherAlias, _left, _right);
            if (_other == null) _other = FirstUnusedAdapter(_adapters, _left, _right);
            if (_other != null)
            {
                MetricSnapshot om = NetworkEngine.ReadInterfaceMetric(_other.IfIndex);
                _liveOtherMetric = om.Present ? om.Metric : _cfg.LowMetric;
            }

            if (string.Equals(_cfg.ActiveSide, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                _mode = SwitchMode.Auto;
                _lastSide = SwitchMode.Left;
            }
            else if (string.Equals(_cfg.ActiveSide, "Other", StringComparison.OrdinalIgnoreCase) && _other != null)
            {
                _mode = SwitchMode.Other;
                _lastSide = SwitchMode.Left;
            }
            else if (string.Equals(_cfg.ActiveSide, "Right", StringComparison.OrdinalIgnoreCase))
            {
                _mode = SwitchMode.Right;
                _lastSide = SwitchMode.Right;
            }
            else
            {
                _mode = SwitchMode.Left;
                _lastSide = SwitchMode.Left;
            }

            uint initV4 = 0, initV6 = 0;
            NetworkEngine.GetBestInterfaces(out initV4, out initV6);
            _actualActiveIf = initV4;
            _actualV6If = initV6;
            if (_actualActiveIf == 0 && _mode != SwitchMode.Auto)
            {
                _actualActiveIf = (_mode == SwitchMode.Left) ? _left.IfIndex
                    : (_mode == SwitchMode.Right ? _right.IfIndex : (_other != null ? _other.IfIndex : 0));
            }
            else if (_actualActiveIf != 0 && _actualActiveIf != _left.IfIndex && _actualActiveIf != _right.IfIndex &&
                     (_other == null || _actualActiveIf != _other.IfIndex))
            {
                try
                {
                    NetworkInterface[] initNics = NetworkInterface.GetAllNetworkInterfaces();
                    AdapterInfo matchedInit = null;
                    foreach (AdapterInfo a in _adapters)
                    {
                        if (a.IfIndex == _actualActiveIf &&
                            !string.Equals(a.Name, _left.Name, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(a.Name, _right.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            matchedInit = a;
                            break;
                        }
                    }
                    if (matchedInit != null)
                    {
                        _other = matchedInit;
                        _cfg.OtherAlias = matchedInit.Name;
                    }
                    else
                    {
                        _externalActiveAlias = NetworkEngine.ResolveInterfaceAlias(_actualActiveIf, initNics);
                    }
                }
                catch { }
            }

            LoadIconAndTray();
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            if (_wakeEvent != null)
            {
                _wakeReg = ThreadPool.RegisterWaitForSingleObject(_wakeEvent, delegate
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        try { BeginInvoke(new Action(ShowWidget)); } catch { }
                    }
                }, null, -1, false);
            }
        }

        private int Px(float v) { return (int)Math.Round(v * _scale); }
        private float S(float v) { return v * _scale; }

        private void InitGdiFonts()
        {
            _hfBrand      = NativeMethods.CreateHFont(_dpiY, "Segoe UI", 8.5f, true);
            _hfHeaderGear = NativeMethods.CreateHFont(_dpiY, "Segoe UI Symbol", 10.5f, false);
            _hfHeaderMin  = NativeMethods.CreateHFont(_dpiY, "Segoe UI Symbol", 9.5f, false);
            _hfPill       = NativeMethods.CreateHFont(_dpiY, "Segoe UI", 8.8f, false);
            _hfPillBold   = NativeMethods.CreateHFont(_dpiY, "Segoe UI", 8.8f, true);
            _hfCardTitle  = NativeMethods.CreateHFont(_dpiY, "Segoe UI", 11f, true);
            _hfCardGear   = NativeMethods.CreateHFont(_dpiY, "Segoe UI Symbol", 9f, false);
            _hfCardIp     = NativeMethods.CreateHFont(_dpiY, "Segoe UI", 9f, false);
            _hfCardLat    = NativeMethods.CreateHFont(_dpiY, "Segoe UI", 8.2f, false);
            _hfSmall      = NativeMethods.CreateHFont(_dpiY, "Segoe UI", 7.8f, false);
            _hfStatus     = NativeMethods.CreateHFont(_dpiY, "Segoe UI", 8.5f, false);
        }

        private void DisposeGdiFonts()
        {
            IntPtr[] handles = new IntPtr[]
            {
                _hfBrand, _hfHeaderGear, _hfHeaderMin, _hfPill, _hfPillBold,
                _hfCardTitle, _hfCardGear, _hfCardIp, _hfCardLat, _hfSmall, _hfStatus
            };
            _hfBrand = _hfHeaderGear = _hfHeaderMin = _hfPill = _hfPillBold = IntPtr.Zero;
            _hfCardTitle = _hfCardGear = _hfCardIp = _hfCardLat = _hfSmall = _hfStatus = IntPtr.Zero;
            foreach (IntPtr h in handles)
            {
                if (h != IntPtr.Zero) { try { NativeMethods.DeleteObject(h); } catch { } }
            }
        }

        private void ApplyDwmChrome()
        {
            if (!IsHandleCreated) return;
            try
            {
                int corner = 2; // DWMWCP_ROUND on Windows 11
                NativeMethods.DwmSetWindowAttribute(Handle, 33, ref corner, sizeof(int));
                int borderColor = ColorTranslator.ToWin32(_theme.WindowBorder);
                NativeMethods.DwmSetWindowAttribute(Handle, 34, ref borderColor, sizeof(int));
            }
            catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyDwmChrome();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (_startInTray && !_allowShow)
            {
                if (!IsHandleCreated) CreateHandle();
                value = false;
                base.SetVisibleCore(value);
                EnsureWorkersStarted();
                return;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            EnsureWorkersStarted();
        }

        private void EnsureWorkersStarted()
        {
            if (_workersStarted) return;
            _workersStarted = true;
            StartWorkers();
        }

        private void AnchorBottomRight()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - Px(16), wa.Bottom - Height - Px(16));
        }

        private void ComputeLayoutRects()
        {
            float w = ClientSize.Width;
            float pad = S(16);
            float headerH = S(32);

            _rMin      = new RectangleF(w - pad - S(24), S(10), S(24), S(24));
            _rSettings = new RectangleF(_rMin.Left - S(26), S(10), S(24), S(24));

            float cardTop = headerH + S(10);
            float cardH = S(96);
            float gap = S(12);
            float cardW = (w - pad * 2 - gap) / 2f;

            _rLeftCard  = new RectangleF(pad, cardTop, cardW, cardH);
            _rRightCard = new RectangleF(pad + cardW + gap, cardTop, cardW, cardH);
            _rLeftProps  = new RectangleF(_rLeftCard.Right - S(26), _rLeftCard.Top + S(8), S(20), S(20));
            _rRightProps = new RectangleF(_rRightCard.Right - S(26), _rRightCard.Top + S(8), S(20), S(20));

            float btnTop = cardTop + cardH + S(12);
            float btnH = S(30);
            if (_cfg.ShowOther)
            {
                float btnGap = S(8);
                float autoW = S(72);
                float otherW = S(86);
                float swapW = S(88);
                float dnsW = S(96);
                float totalBtnW = autoW + otherW + swapW + dnsW + btnGap * 3;
                float startX = (w - totalBtnW) / 2f;

                _rAutoBtn  = new RectangleF(startX, btnTop, autoW, btnH);
                _rOtherBox = new RectangleF(_rAutoBtn.Right + btnGap, btnTop, otherW, btnH);
                _rSwapBtn  = new RectangleF(_rOtherBox.Right + btnGap, btnTop, swapW, btnH);
                _rDnsBtn   = new RectangleF(_rSwapBtn.Right + btnGap, btnTop, dnsW, btnH);
            }
            else
            {
                float btnGap = S(8);
                float autoW = S(84);
                float swapW = S(88);
                float dnsW = S(96);
                float totalBtnW = autoW + swapW + dnsW + btnGap * 2;
                float startX = (w - totalBtnW) / 2f;

                _rAutoBtn  = new RectangleF(startX, btnTop, autoW, btnH);
                _rOtherBox = RectangleF.Empty;
                _rSwapBtn  = new RectangleF(_rAutoBtn.Right + btnGap, btnTop, swapW, btnH);
                _rDnsBtn   = new RectangleF(_rSwapBtn.Right + btnGap, btnTop, dnsW, btnH);
            }
        }

        private void LoadIconAndTray()
        {
            string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Netorious Windows Icon.ico");
            if (File.Exists(icoPath))
            {
                try { _appIcon = new Icon(icoPath, SystemInformation.IconSize); } catch { }
                try { _trayIcon = new Icon(icoPath, SystemInformation.SmallIconSize); } catch { }
            }
            if (_appIcon == null || _trayIcon == null)
            {
                try
                {
                    string exePath = Application.ExecutablePath;
                    IntPtr hLarge = IntPtr.Zero;
                    IntPtr hSmall = IntPtr.Zero;
                    if (NativeMethods.ExtractIconEx(exePath, 0, out hLarge, out hSmall, 1) > 0)
                    {
                        if (_appIcon == null && hLarge != IntPtr.Zero)
                        {
                            using (Icon tmp = Icon.FromHandle(hLarge)) _appIcon = (Icon)tmp.Clone();
                        }
                        if (_trayIcon == null && hSmall != IntPtr.Zero)
                        {
                            using (Icon tmp = Icon.FromHandle(hSmall)) _trayIcon = (Icon)tmp.Clone();
                        }
                        if (hLarge != IntPtr.Zero) NativeMethods.DestroyIcon(hLarge);
                        if (hSmall != IntPtr.Zero) NativeMethods.DestroyIcon(hSmall);
                    }
                }
                catch { }
            }
            if (_appIcon == null)
            {
                try { _appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
                catch { _appIcon = SystemIcons.Application; }
            }
            if (_trayIcon == null) _trayIcon = _appIcon;
            Icon = _appIcon;

            _miLeft  = new MenuItem("Prioritize " + _left.ShortLabel);
            _miRight = new MenuItem("Prioritize " + _right.ShortLabel);
            _miAuto  = new MenuItem("Auto metrics");
            _miDns      = new MenuItem("Flush DNS");
            _miShow     = new MenuItem("Show Netorious");
            _miSettings = new MenuItem("Settings...");
            _miExit     = new MenuItem("Exit");

            _miLeft.Click     += delegate { SwitchPriority(SwitchMode.Left); };
            _miRight.Click    += delegate { SwitchPriority(SwitchMode.Right); };
            _miAuto.Click     += delegate { SwitchPriority(SwitchMode.Auto); };
            _miDns.Click      += delegate { FlushDnsNow(); };
            _miShow.Click     += delegate { ShowWidget(); };
            _miSettings.Click += delegate { OpenSettings(); };
            _miExit.Click     += delegate { Close(); };

            _trayMenu.Popup += delegate { RebuildTrayMenu(); };
            RebuildTrayMenu();

            _tray.Icon = _trayIcon;
            _tray.Text = "Netorious";
            _tray.ContextMenu = _trayMenu;
            _tray.MouseClick += delegate(object sender, MouseEventArgs me)
            {
                if (me.Button == MouseButtons.Left) ShowWidget();
            };
            _tray.DoubleClick += delegate { ShowWidget(); };
            _tray.Visible = true;
            UpdateTrayChecks();
        }

        private void RebuildTrayMenu()
        {
            List<AdapterInfo> list;
            try
            {
                list = NetworkEngine.GetPhysicalAdapters();
                if (list.Count > 0)
                {
                    DisambiguateLabels(list);
                    _adapters = list;
                }
                else
                {
                    list = _adapters;
                }
            }
            catch
            {
                list = _adapters;
            }

            _trayMenu.MenuItems.Clear();
            foreach (AdapterInfo ad in list)
            {
                AdapterInfo captured = ad;
                string suffix = captured.IsUp ? string.Empty : " (No link)";
                MenuItem mi = new MenuItem(captured.ShortLabel + " [" + captured.Name + "]" + suffix);
                bool isActual = (_actualActiveIf != 0 && _actualActiveIf == captured.IfIndex);
                bool fallbackMode = (_actualActiveIf == 0 && (
                    (_mode == SwitchMode.Left && string.Equals(captured.Name, _left.Name, StringComparison.OrdinalIgnoreCase)) ||
                    (_mode == SwitchMode.Right && string.Equals(captured.Name, _right.Name, StringComparison.OrdinalIgnoreCase)) ||
                    (_mode == SwitchMode.Other && _other != null && string.Equals(captured.Name, _other.Name, StringComparison.OrdinalIgnoreCase))));
                mi.Checked = isActual || fallbackMode;
                mi.Click += delegate
                {
                    if (string.Equals(captured.Name, _left.Name, StringComparison.OrdinalIgnoreCase))
                        SwitchPriority(SwitchMode.Left);
                    else if (string.Equals(captured.Name, _right.Name, StringComparison.OrdinalIgnoreCase))
                        SwitchPriority(SwitchMode.Right);
                    else
                        SwitchPriorityOther(captured);
                };
                _trayMenu.MenuItems.Add(mi);
            }

            _miAuto.Checked = (_mode == SwitchMode.Auto);
            _trayMenu.MenuItems.Add(_miAuto);
            _trayMenu.MenuItems.Add(new MenuItem("-"));
            _trayMenu.MenuItems.Add(_miDns);
            _trayMenu.MenuItems.Add(new MenuItem("-"));
            _trayMenu.MenuItems.Add(_miShow);
            _trayMenu.MenuItems.Add(_miSettings);
            _trayMenu.MenuItems.Add(_miExit);
        }

        private void UpdateTrayChecks()
        {
            if (_miLeft == null) return;
            _miLeft.Text = "Prioritize " + _left.ShortLabel;
            _miRight.Text = "Prioritize " + _right.ShortLabel;
            _miLeft.Checked = (_actualActiveIf == _left.IfIndex) || (_actualActiveIf == 0 && _mode == SwitchMode.Left);
            _miRight.Checked = (_actualActiveIf == _right.IfIndex) || (_actualActiveIf == 0 && _mode == SwitchMode.Right);
            _miAuto.Checked = (_mode == SwitchMode.Auto);
        }

        private void StartWorkers()
        {
            _workerThread = new Thread(WorkerLoop) { IsBackground = true, Name = "NetoriousWorker" };
            _workerThread.Start();

            _probeThread = new Thread(ProbeLoop) { IsBackground = true, Name = "NetoriousProbe" };
            _probeThread.Start();

            try
            {
                NetworkChange.NetworkAddressChanged += OnNetworkChangeWake;
                NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailWake;
                _netEventsHooked = true;
            }
            catch { }

            // Pre-warm System.Drawing.Font subsystem silently off UI thread so SettingsDialog opens instantly too
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { using (Font f = new Font("Segoe UI", 9f)) { } } catch { }
            });

            // Sync startup metric state & autostart silently after UI is already visible
            EnqueueWork(delegate
            {
                try
                {
                    MetricSnapshot lm = NetworkEngine.ReadInterfaceMetric(_left.IfIndex);
                    MetricSnapshot rm = NetworkEngine.ReadInterfaceMetric(_right.IfIndex);
                    bool needSync = false;
                    if (_mode == SwitchMode.Auto)
                    {
                        needSync = (lm.Present && !lm.Auto) || (rm.Present && !rm.Auto) ||
                                   (lm.Present && NetworkEngine.ReadIpv4DefaultRouteMetric(_left.IfIndex) >= 500) ||
                                   (rm.Present && NetworkEngine.ReadIpv4DefaultRouteMetric(_right.IfIndex) >= 500);
                    }
                    else
                    {
                        AdapterInfo pri = (_mode == SwitchMode.Left) ? _left : (_mode == SwitchMode.Right ? _right : _other);
                        if (pri != null)
                        {
                            uint dummyIdx;
                            string dummyReason;
                            if (NetworkEngine.CheckAdapterFastConnected(pri.Name, null, out dummyIdx, out dummyReason))
                            {
                                MetricSnapshot pm = NetworkEngine.ReadInterfaceMetric(pri.IfIndex);
                                bool otherHasV6 = false;
                                foreach (AdapterInfo a in _adapters)
                                {
                                    if (a.IfIndex != 0 && a.IfIndex != pri.IfIndex && a.IsUp &&
                                        NetworkEngine.IsIpv6BindingEnabled(a.Name) && NetworkEngine.HasDefaultIpv6Route(a.IfIndex))
                                    {
                                        otherHasV6 = true;
                                        break;
                                    }
                                }
                                needSync = !pm.Present || pm.Auto || pm.Metric != _cfg.HighMetric ||
                                           NetworkEngine.ReadIpv4DefaultRouteMetric(pri.IfIndex) != 0 ||
                                           (!NetworkEngine.HasDefaultIpv6Route(pri.IfIndex) && otherHasV6);
                            }
                        }
                    }
                    if (needSync)
                    {
                        ApplyModeInternal(_mode, _left, _right, _other, _cfg.HighMetric, _cfg.LowMetric, true);
                    }
                    AutostartManager.IsEnabled(true);
                }
                catch { }
            });
        }

        private void OnNetworkChangeWake(object sender, EventArgs e)
        {
            try { if (!_stopEvent.WaitOne(0)) _probeWake.Set(); } catch { }
        }

        private void OnNetworkAvailWake(object sender, NetworkAvailabilityEventArgs e)
        {
            try { if (!_stopEvent.WaitOne(0)) _probeWake.Set(); } catch { }
        }

        private void EnqueueWork(Action a)
        {
            lock (_workLock) { _workQueue.Enqueue(a); }
            _workSignal.Set();
        }

        private void WorkerLoop()
        {
            WaitHandle[] handles = new WaitHandle[] { _stopEvent, _workSignal };
            while (!_stopEvent.WaitOne(0))
            {
                if (WaitHandle.WaitAny(handles) == 0) break;
                List<Action> batch = new List<Action>();
                lock (_workLock)
                {
                    while (_workQueue.Count > 0) batch.Add(_workQueue.Dequeue());
                }
                foreach (Action act in batch)
                {
                    if (_stopEvent.WaitOne(0)) break;
                    try { act(); } catch { }
                }
            }
        }

        private void ProbeLoop()
        {
            WaitHandle[] handles = new WaitHandle[] { _stopEvent, _probeWake };
            while (true)
            {
                try
                {
                    if (_stopEvent.WaitOne(0)) break;
                    int probeEpoch = Interlocked.CompareExchange(ref _switchEpoch, 0, 0);
                    AdapterInfo l = _left;
                    AdapterInfo r = _right;
                    AdapterInfo o = _other;
                    NetworkInterface[] allNics = null;
                    try { allNics = NetworkInterface.GetAllNetworkInterfaces(); } catch { }

                    List<AdapterInfo> fresh = null;
                    try
                    {
                        fresh = NetworkEngine.GetPhysicalAdaptersFrom(allNics);
                        if (fresh.Count > 0) DisambiguateLabels(fresh);
                    }
                    catch { }

                    if (allNics != null)
                    {
                        uint resolvedL = NetworkEngine.TryResolveIfIndex(l.Name, allNics);
                        if (resolvedL != 0) l.IfIndex = resolvedL;
                        uint resolvedR = NetworkEngine.TryResolveIfIndex(r.Name, allNics);
                        if (resolvedR != 0) r.IfIndex = resolvedR;
                        if (o != null)
                        {
                            uint resolvedO = NetworkEngine.TryResolveIfIndex(o.Name, allNics);
                            if (resolvedO != 0) o.IfIndex = resolvedO;
                        }
                    }

                    AdapterStatus ls = NetworkEngine.ProbeAdapter(l.Name, allNics);
                    AdapterStatus rs = NetworkEngine.ProbeAdapter(r.Name, allNics);
                    AdapterStatus os = (o != null) ? NetworkEngine.ProbeAdapter(o.Name, allNics) : new AdapterStatus();
                    MetricSnapshot lm = NetworkEngine.ReadInterfaceMetric(l.IfIndex);
                    MetricSnapshot rm = NetworkEngine.ReadInterfaceMetric(r.IfIndex);
                    MetricSnapshot om = (o != null) ? NetworkEngine.ReadInterfaceMetric(o.IfIndex) : new MetricSnapshot();

                    uint bestV4 = 0, bestV6 = 0;
                    NetworkEngine.GetBestInterfaces(out bestV4, out bestV6);

                    bool curAllAuto = lm.Present && rm.Present && lm.Auto && rm.Auto && (o == null || !om.Present || om.Auto);
                    if (curAllAuto && fresh != null && fresh.Count >= 2 &&
                        DateTime.UtcNow >= _optimisticUntil &&
                        probeEpoch == Interlocked.CompareExchange(ref _switchEpoch, 0, 0))
                    {
                        if (NetworkEngine.ResolveAutoMetricTies(fresh, allNics, l, r))
                        {
                            NetworkEngine.FlushCachesCore(false);
                            NetworkEngine.GetBestInterfaces(out bestV4, out bestV6);
                        }
                    }

                    AdapterInfo matchedOther = (fresh != null && fresh.Count > 0)
                        ? (FindOtherAdapter(fresh, o != null ? o.Name : null, l, r) ?? FirstUnusedAdapter(fresh, l, r))
                        : o;
                    if (matchedOther != o)
                    {
                        om = (matchedOther != null) ? NetworkEngine.ReadInterfaceMetric(matchedOther.IfIndex) : new MetricSnapshot();
                        os = (matchedOther != null) ? NetworkEngine.ProbeAdapter(matchedOther.Name, allNics) : new AdapterStatus();
                    }
                    if (bestV4 != 0 && bestV4 != l.IfIndex && bestV4 != r.IfIndex && fresh != null)
                    {
                        foreach (AdapterInfo candidate in fresh)
                        {
                            if (candidate.IfIndex == bestV4 &&
                                !string.Equals(candidate.Name, l.Name, StringComparison.OrdinalIgnoreCase) &&
                                !string.Equals(candidate.Name, r.Name, StringComparison.OrdinalIgnoreCase))
                            {
                                matchedOther = candidate;
                                om = NetworkEngine.ReadInterfaceMetric(matchedOther.IfIndex);
                                os = NetworkEngine.ProbeAdapter(matchedOther.Name, allNics);
                                break;
                            }
                        }
                    }

                    string extAlias = string.Empty;
                    if (bestV4 != 0 && bestV4 != l.IfIndex && bestV4 != r.IfIndex &&
                        (matchedOther == null || bestV4 != matchedOther.IfIndex))
                    {
                        extAlias = NetworkEngine.ResolveInterfaceAlias(bestV4, allNics);
                    }

                    bool priHasV6 = false;
                    bool otherHasV6 = (bestV6 != 0 && bestV6 != bestV4);
                    if (_mode == SwitchMode.Left) priHasV6 = NetworkEngine.HasDefaultIpv6Route(l.IfIndex);
                    else if (_mode == SwitchMode.Right) priHasV6 = NetworkEngine.HasDefaultIpv6Route(r.IfIndex);
                    else if (_mode == SwitchMode.Other && matchedOther != null) priHasV6 = NetworkEngine.HasDefaultIpv6Route(matchedOther.IfIndex);

                    if (!IsDisposed && IsHandleCreated)
                    {
                        try
                        {
                            BeginInvoke(new Action(delegate
                            {
                                if (IsDisposed || !ReferenceEquals(l, _left) || !ReferenceEquals(r, _right)) return;
                                if (fresh != null && fresh.Count > 0) _adapters = fresh;
                                _leftStatus = ls;
                                _rightStatus = rs;
                                bool epochCurrent = (probeEpoch == Interlocked.CompareExchange(ref _switchEpoch, 0, 0));
                                if (epochCurrent && DateTime.UtcNow >= _optimisticUntil)
                                {
                                    if (fresh != null && fresh.Count > 0)
                                    {
                                        _other = matchedOther;
                                        _cfg.OtherAlias = (matchedOther != null) ? matchedOther.Name : string.Empty;
                                    }
                                    _actualActiveIf = bestV4;
                                    _actualV6If = bestV6;
                                    _externalActiveAlias = extAlias;
                                    _metricsValid = lm.Present && rm.Present;
                                    if (_metricsValid)
                                    {
                                        _liveLeftMetric = lm.Metric;
                                        _liveRightMetric = rm.Metric;
                                        if (om.Present) _liveOtherMetric = om.Metric;

                                        bool allAuto = lm.Auto && rm.Auto && (_other == null || !om.Present || om.Auto);
                                        if (allAuto)
                                        {
                                            _mode = SwitchMode.Auto;
                                        }
                                        else if (_other != null && om.Present && !om.Auto && om.Metric < lm.Metric && om.Metric < rm.Metric)
                                        {
                                            _mode = SwitchMode.Other;
                                        }
                                        else
                                        {
                                            _mode = (lm.Metric <= rm.Metric) ? SwitchMode.Left : SwitchMode.Right;
                                        }
                                        if (_mode == SwitchMode.Left || _mode == SwitchMode.Right) _lastSide = _mode;

                                        if (_mode == SwitchMode.Auto)
                                        {
                                            _routeConflict = false;
                                        }
                                        else
                                        {
                                            uint desiredIdx = (_mode == SwitchMode.Left) ? l.IfIndex
                                                : (_mode == SwitchMode.Right ? r.IfIndex : (_other != null ? _other.IfIndex : 0));
                                            string priIp = (_mode == SwitchMode.Left) ? ls.IpAddress
                                                : (_mode == SwitchMode.Right ? rs.IpAddress : os.IpAddress);
                                            _routeConflict = !string.IsNullOrEmpty(priIp) &&
                                                             ((bestV4 != 0 && desiredIdx != 0 && bestV4 != desiredIdx) || (!priHasV6 && otherHasV6));
                                        }
                                        UpdateTrayChecks();
                                    }
                                }
                                Invalidate();
                            }));
                        }
                        catch { }
                    }
                }
                catch { }

                try
                {
                    if (WaitHandle.WaitAny(handles, 5000) == 0) break;
                }
                catch { break; }
            }
        }

        private void ApplyModeInternal(SwitchMode targetMode, AdapterInfo left, AdapterInfo right, AdapterInfo other, int hi, int lo, bool quietErrors)
        {
            try
            {
                NetworkInterface[] allNics = null;
                try { allNics = NetworkInterface.GetAllNetworkInterfaces(); } catch { }
                List<AdapterInfo> allPhysical;
                try
                {
                    allPhysical = NetworkEngine.GetPhysicalAdaptersFrom(allNics);
                    if (allPhysical.Count > 0) DisambiguateLabels(allPhysical);
                }
                catch
                {
                    allPhysical = new List<AdapterInfo>(_adapters);
                }

                if (targetMode == SwitchMode.Auto)
                {
                    bool anyOk = false;
                    Exception autoErr = null;
                    foreach (AdapterInfo ad in allPhysical)
                    {
                        if (ad.IfIndex == 0) continue;
                        try
                        {
                            NetworkEngine.RestoreAutoMetric(ad.IfIndex);
                            NetworkEngine.NormalizeDefaultRouteMetrics(ad.IfIndex, true);
                            anyOk = true;
                        }
                        catch (Exception ex) { autoErr = ex; }
                    }
                    if (!anyOk) throw autoErr ?? new InvalidOperationException("No active adapter interface available to restore Auto mode.");
                    NetworkEngine.ResolveAutoMetricTies(allPhysical, allNics, left, right);
                    NetworkEngine.SyncIpv6FallbackPreference(null, allPhysical, true);
                }
                else
                {
                    AdapterInfo primary = (targetMode == SwitchMode.Left) ? left
                        : (targetMode == SwitchMode.Right ? right : other);
                    if (primary == null || primary.IfIndex == 0)
                        throw new InvalidOperationException("Selected adapter interface index is unavailable (adapter may be disabled).");

                    uint resolvedPriIdx;
                    string connReason;
                    if (!NetworkEngine.CheckAdapterFastConnected(primary.Name, allNics, out resolvedPriIdx, out connReason))
                    {
                        if (!quietErrors && !IsDisposed && IsHandleCreated)
                        {
                            string notice = primary.ShortLabel + " " + connReason;
                            BeginInvoke(new Action(delegate
                            {
                                _optimisticUntil = DateTime.MinValue;
                                _transientStatus = notice;
                                _transientColor = _theme.AmberDot;
                                _transientUntil = DateTime.UtcNow.AddSeconds(3.5);
                                Invalidate();
                            }));
                        }
                        _probeWake.Set();
                        return;
                    }
                    if (resolvedPriIdx != 0) primary.IfIndex = resolvedPriIdx;

                    NetworkEngine.ApplyMetric(primary.IfIndex, hi);
                    NetworkEngine.NormalizeDefaultRouteMetrics(primary.IfIndex, true);

                    int remainingPrimaryRouteMetric = NetworkEngine.ReadDefaultRouteMetric(primary.IfIndex);
                    int effectiveLo = lo;
                    if (remainingPrimaryRouteMetric > 0 && effectiveLo <= hi + remainingPrimaryRouteMetric)
                    {
                        effectiveLo = hi + remainingPrimaryRouteMetric + 100;
                    }

                    // Stagger fallback metrics across secondary adapters so Windows never hits an arbitrary equal-metric tie
                    List<AdapterInfo> orderedSec = new List<AdapterInfo>();
                    HashSet<uint> seenIdx = new HashSet<uint> { primary.IfIndex };
                    if (left != null && left.IfIndex != 0 && seenIdx.Add(left.IfIndex)) orderedSec.Add(left);
                    if (right != null && right.IfIndex != 0 && seenIdx.Add(right.IfIndex)) orderedSec.Add(right);
                    foreach (AdapterInfo ad in allPhysical)
                    {
                        if (ad.IfIndex != 0 && ad.IsUp && seenIdx.Add(ad.IfIndex)) orderedSec.Add(ad);
                    }
                    foreach (AdapterInfo ad in allPhysical)
                    {
                        if (ad.IfIndex != 0 && !ad.IsUp && seenIdx.Add(ad.IfIndex)) orderedSec.Add(ad);
                    }

                    // When switching to Other, put connected main adapter ahead of disconnected main adapter for fallback
                    if (targetMode == SwitchMode.Other && orderedSec.Count >= 2 && !orderedSec[0].IsUp && orderedSec[1].IsUp)
                    {
                        AdapterInfo tmp = orderedSec[0];
                        orderedSec[0] = orderedSec[1];
                        orderedSec[1] = tmp;
                    }

                    int secOffset = 0;
                    foreach (AdapterInfo ad in orderedSec)
                    {
                        try
                        {
                            NetworkEngine.ApplyMetric(ad.IfIndex, effectiveLo + secOffset);
                            NetworkEngine.NormalizeDefaultRouteMetrics(ad.IfIndex, false);
                            secOffset += 10;
                        }
                        catch { }
                    }
                    NetworkEngine.SyncIpv6FallbackPreference(primary, allPhysical, false);
                }
                NetworkEngine.FlushCachesCore(!quietErrors);

                try { allNics = NetworkInterface.GetAllNetworkInterfaces(); } catch { }
                MetricSnapshot lm = NetworkEngine.ReadInterfaceMetric(left.IfIndex);
                MetricSnapshot rm = NetworkEngine.ReadInterfaceMetric(right.IfIndex);
                MetricSnapshot om = (other != null) ? NetworkEngine.ReadInterfaceMetric(other.IfIndex) : new MetricSnapshot();
                uint bestV4 = 0, bestV6 = 0;
                NetworkEngine.GetBestInterfaces(out bestV4, out bestV6);

                AdapterInfo matchedOther = other;
                if (bestV4 != 0 && bestV4 != left.IfIndex && bestV4 != right.IfIndex)
                {
                    foreach (AdapterInfo candidate in allPhysical)
                    {
                        if (candidate.IfIndex == bestV4 &&
                            !string.Equals(candidate.Name, left.Name, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(candidate.Name, right.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            matchedOther = candidate;
                            om = NetworkEngine.ReadInterfaceMetric(matchedOther.IfIndex);
                            break;
                        }
                    }
                }
                string extAlias = string.Empty;
                if (bestV4 != 0 && bestV4 != left.IfIndex && bestV4 != right.IfIndex &&
                    (matchedOther == null || bestV4 != matchedOther.IfIndex))
                {
                    extAlias = NetworkEngine.ResolveInterfaceAlias(bestV4, allNics);
                }

                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed || !ReferenceEquals(left, _left) || !ReferenceEquals(right, _right)) return;
                        Interlocked.Increment(ref _switchEpoch);
                        _optimisticUntil = DateTime.MinValue;
                        if (matchedOther != null)
                        {
                            _other = matchedOther;
                            _cfg.OtherAlias = matchedOther.Name;
                        }
                        _actualActiveIf = bestV4;
                        _actualV6If = bestV6;
                        _externalActiveAlias = extAlias;
                        _metricsValid = lm.Present && rm.Present;
                        if (_metricsValid)
                        {
                            _liveLeftMetric = lm.Metric;
                            _liveRightMetric = rm.Metric;
                            if (om.Present) _liveOtherMetric = om.Metric;
                        }
                        if (targetMode == SwitchMode.Auto)
                        {
                            _routeConflict = false;
                        }
                        else
                        {
                            uint desiredIdx = (targetMode == SwitchMode.Left) ? left.IfIndex
                                : (targetMode == SwitchMode.Right ? right.IfIndex : (matchedOther != null ? matchedOther.IfIndex : 0));
                            string priIp = (targetMode == SwitchMode.Left) ? _leftStatus.IpAddress
                                : (targetMode == SwitchMode.Right ? _rightStatus.IpAddress : "up");
                            _routeConflict = !string.IsNullOrEmpty(priIp) &&
                                             ((bestV4 != 0 && desiredIdx != 0 && bestV4 != desiredIdx) || (bestV6 != 0 && bestV6 != bestV4));
                        }
                        UpdateTrayChecks();
                        Invalidate();
                        _probeWake.Set();
                    }));
                }
            }
            catch (Exception ex)
            {
                if (!quietErrors && !IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action(delegate
                    {
                        _optimisticUntil = DateTime.MinValue;
                        MessageBox.Show(this, "Error applying network priority: " + ex.Message,
                            "Netorious", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        Invalidate();
                    }));
                }
            }
        }

        private bool WarnIfTargetDisconnected(AdapterInfo target)
        {
            if (target == null) return false;
            uint resolvedIdx;
            string reason;
            if (NetworkEngine.CheckAdapterFastConnected(target.Name, null, out resolvedIdx, out reason))
            {
                if (resolvedIdx != 0) target.IfIndex = resolvedIdx;
                return true;
            }

            string currentActive = (_actualActiveIf == _left.IfIndex) ? _left.ShortLabel
                                 : ((_actualActiveIf == _right.IfIndex) ? _right.ShortLabel
                                 : ((_other != null && _actualActiveIf == _other.IfIndex) ? _other.ShortLabel : _externalActiveAlias));
            string msg = string.IsNullOrEmpty(currentActive)
                ? (target.ShortLabel + " " + reason)
                : (target.ShortLabel + " " + reason + " — staying on " + currentActive);

            _transientStatus = msg;
            _transientColor = _theme.AmberDot;
            _transientUntil = DateTime.UtcNow.AddSeconds(3.5);
            Invalidate();
            if (!Visible)
            {
                try { _tray.ShowBalloonTip(2500, "Netorious", msg, ToolTipIcon.Warning); } catch { }
            }
            _probeWake.Set();
            return false;
        }

        private void SwitchPriority(SwitchMode target)
        {
            if (target == SwitchMode.Other)
            {
                if (_other != null) SwitchPriorityOther(_other);
                return;
            }
            if (target == SwitchMode.Left && !WarnIfTargetDisconnected(_left)) return;
            if (target == SwitchMode.Right && !WarnIfTargetDisconnected(_right)) return;

            Interlocked.Increment(ref _switchEpoch);
            _mode = target;
            if (target != SwitchMode.Auto) _lastSide = target;
            _optimisticUntil = DateTime.UtcNow.AddSeconds(4);
            _transientStatus = string.Empty;
            _routeConflict = false;
            _externalActiveAlias = string.Empty;

            if (target == SwitchMode.Left)
            {
                _liveLeftMetric = _cfg.HighMetric;
                _liveRightMetric = _cfg.LowMetric;
                _liveOtherMetric = _cfg.LowMetric + 10;
                _actualActiveIf = _left.IfIndex;
                _cfg.ActiveSide = "Left";
            }
            else if (target == SwitchMode.Right)
            {
                _liveLeftMetric = _cfg.LowMetric;
                _liveRightMetric = _cfg.HighMetric;
                _liveOtherMetric = _cfg.LowMetric + 10;
                _actualActiveIf = _right.IfIndex;
                _cfg.ActiveSide = "Right";
            }
            else
            {
                _actualActiveIf = 0;
                _cfg.ActiveSide = "Auto";
            }

            UpdateTrayChecks();
            Invalidate();

            AdapterInfo l = _left, r = _right, o = _other;
            int hi = _cfg.HighMetric, lo = _cfg.LowMetric;
            AppConfig snap = ConfigStore.Snapshot(_cfg);
            EnqueueWork(delegate
            {
                ApplyModeInternal(target, l, r, o, hi, lo, false);
                ConfigStore.Save(snap);
            });
        }

        private void SwitchPriorityOther(AdapterInfo targetOther)
        {
            if (targetOther == null) return;
            if (!WarnIfTargetDisconnected(targetOther)) return;

            Interlocked.Increment(ref _switchEpoch);
            _other = targetOther;
            _cfg.OtherAlias = targetOther.Name;
            _cfg.ActiveSide = "Other";
            _mode = SwitchMode.Other;
            _optimisticUntil = DateTime.UtcNow.AddSeconds(4);
            _transientStatus = string.Empty;
            _routeConflict = false;
            _externalActiveAlias = string.Empty;
            _liveLeftMetric = _cfg.LowMetric;
            _liveRightMetric = _cfg.LowMetric + 10;
            _liveOtherMetric = _cfg.HighMetric;
            _actualActiveIf = targetOther.IfIndex;

            UpdateTrayChecks();
            Invalidate();

            AdapterInfo l = _left, r = _right, o = _other;
            int hi = _cfg.HighMetric, lo = _cfg.LowMetric;
            AppConfig snap = ConfigStore.Snapshot(_cfg);
            EnqueueWork(delegate
            {
                ApplyModeInternal(SwitchMode.Other, l, r, o, hi, lo, false);
                ConfigStore.Save(snap);
            });
        }

        private void SwapAdapters()
        {
            AdapterInfo tmp = _left;
            _left = _right;
            _right = tmp;

            AdapterStatus tmpSt = _leftStatus;
            _leftStatus = _rightStatus;
            _rightStatus = tmpSt;

            int tmpMet = _liveLeftMetric;
            _liveLeftMetric = _liveRightMetric;
            _liveRightMetric = tmpMet;

            _cfg.LeftAlias = _left.Name;
            _cfg.RightAlias = _right.Name;
            if (_mode == SwitchMode.Left) { _mode = SwitchMode.Right; _cfg.ActiveSide = "Right"; }
            else if (_mode == SwitchMode.Right) { _mode = SwitchMode.Left; _cfg.ActiveSide = "Left"; }
            _lastSide = (_mode == SwitchMode.Auto) ? (_lastSide == SwitchMode.Left ? SwitchMode.Right : SwitchMode.Left) : _mode;

            UpdateTrayChecks();
            Invalidate();
            AppConfig snap = ConfigStore.Snapshot(_cfg);
            EnqueueWork(delegate { ConfigStore.Save(snap); });
            _probeWake.Set();
        }

        private void FlushDnsNow()
        {
            _transientStatus = "Flushing DNS...";
            _transientColor = _theme.Accent;
            _transientUntil = DateTime.UtcNow.AddSeconds(2.5);
            Invalidate();
            EnqueueWork(delegate
            {
                NetworkEngine.FlushCaches();
                if (!IsDisposed && IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _transientStatus = "DNS cache cleared";
                            _transientColor = _theme.Accent;
                            _transientUntil = DateTime.UtcNow.AddSeconds(2.5);
                            Invalidate();
                        }));
                    }
                    catch { }
                }
            });
        }

        private void OpenSettings()
        {
            if (_activeSettingsDlg != null && !_activeSettingsDlg.IsDisposed)
            {
                try { _activeSettingsDlg.Activate(); } catch { }
                return;
            }

            List<AdapterInfo> fresh = NetworkEngine.GetPhysicalAdapters();
            if (fresh.Count >= 2)
            {
                _adapters = fresh;
                DisambiguateLabels(_adapters);
            }

            bool ownerVisible = Visible;
            using (SettingsDialog dlg = new SettingsDialog(_adapters, _cfg, _theme))
            {
                _activeSettingsDlg = dlg;
                DialogResult res;
                try
                {
                    if (ownerVisible)
                    {
                        res = dlg.ShowDialog(this);
                    }
                    else
                    {
                        dlg.StartPosition = FormStartPosition.CenterScreen;
                        dlg.ShowInTaskbar = true;
                        res = dlg.ShowDialog();
                    }
                }
                finally
                {
                    _activeSettingsDlg = null;
                }
                if (dlg.ExitRequested)
                {
                    Close();
                    return;
                }
                if (res != DialogResult.OK) return;

                bool adaptersChanged = !string.Equals(_cfg.LeftAlias, dlg.SelectedLeft, StringComparison.OrdinalIgnoreCase) ||
                                       !string.Equals(_cfg.RightAlias, dlg.SelectedRight, StringComparison.OrdinalIgnoreCase);
                bool metricsChanged = (_cfg.HighMetric != dlg.HighMetric || _cfg.LowMetric != dlg.LowMetric);
                bool layoutChanged = (_cfg.ShowOther != dlg.ShowOther);

                uint oldLeftIdx = _left != null ? _left.IfIndex : 0;
                uint oldRightIdx = _right != null ? _right.IfIndex : 0;

                _cfg.LeftAlias = dlg.SelectedLeft;
                _cfg.RightAlias = dlg.SelectedRight;
                _cfg.HighMetric = dlg.HighMetric;
                _cfg.LowMetric = dlg.LowMetric;
                _cfg.Autostart = dlg.Autostart;
                _cfg.ShowOther = dlg.ShowOther;

                _left = FindAdapter(_adapters, _cfg.LeftAlias) ?? _adapters[0];
                _right = FindAdapter(_adapters, _cfg.RightAlias) ?? _adapters[1];
                if (_other != null &&
                    (string.Equals(_other.Name, _left.Name, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(_other.Name, _right.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    _other = FirstUnusedAdapter(_adapters, _left, _right);
                    _cfg.OtherAlias = _other != null ? _other.Name : string.Empty;
                    if (_mode == SwitchMode.Other) { _mode = SwitchMode.Left; _cfg.ActiveSide = "Left"; }
                }
                if (layoutChanged) ComputeLayoutRects();

                if (oldLeftIdx != 0 && oldLeftIdx != _left.IfIndex && oldLeftIdx != _right.IfIndex)
                {
                    EnqueueWork(delegate { try { NetworkEngine.RestoreAutoMetric(oldLeftIdx); NetworkEngine.NormalizeDefaultRouteMetrics(oldLeftIdx, true); } catch { } });
                }
                if (oldRightIdx != 0 && oldRightIdx != _left.IfIndex && oldRightIdx != _right.IfIndex)
                {
                    EnqueueWork(delegate { try { NetworkEngine.RestoreAutoMetric(oldRightIdx); NetworkEngine.NormalizeDefaultRouteMetrics(oldRightIdx, true); } catch { } });
                }

                bool autoOk = AutostartManager.SetEnabled(dlg.Autostart);
                if (!autoOk && dlg.Autostart)
                {
                    MessageBox.Show(this, "Failed to register autostart task in Task Scheduler.",
                        "Netorious", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }

                if (adaptersChanged || metricsChanged)
                {
                    if (_mode != SwitchMode.Auto) SwitchPriority(_mode);
                    else
                    {
                        AppConfig snap = ConfigStore.Snapshot(_cfg);
                        EnqueueWork(delegate { ConfigStore.Save(snap); });
                    }
                    _probeWake.Set();
                }
                else
                {
                    AppConfig snap = ConfigStore.Snapshot(_cfg);
                    EnqueueWork(delegate { ConfigStore.Save(snap); });
                }
                UpdateTrayChecks();
                Invalidate();
            }
        }

        private void OpenAdapterProperties(string alias)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                dynamic shell = Activator.CreateInstance(shellType);
                dynamic ncpa = shell.Namespace(0x31);
                dynamic targetItem = null;
                foreach (dynamic item in ncpa.Items())
                {
                    if (string.Equals(Convert.ToString(item.Name), alias, StringComparison.OrdinalIgnoreCase))
                    {
                        targetItem = item;
                        break;
                    }
                }
                if (targetItem == null)
                {
                    Process.Start("control.exe", "ncpa.cpl");
                    return;
                }

                TopMost = false;
                bool invoked = false;
                try
                {
                    targetItem.InvokeVerb("properties");
                    invoked = true;
                }
                catch
                {
                    foreach (dynamic v in targetItem.Verbs())
                    {
                        string vn = Convert.ToString(v.Name ?? string.Empty).Replace("&", string.Empty);
                        if (vn.Equals("Properties", StringComparison.OrdinalIgnoreCase))
                        {
                            v.DoIt();
                            invoked = true;
                            break;
                        }
                    }
                }
                if (!invoked)
                {
                    TopMost = true;
                    Process.Start("control.exe", "ncpa.cpl");
                    return;
                }

                _propsAlias = alias;
                _propsFound = false;
                _propsTicks = 0;
                if (_propsTimer == null)
                {
                    _propsTimer = new System.Windows.Forms.Timer { Interval = 250 };
                    _propsTimer.Tick += OnPropsTimerTick;
                }
                _propsTimer.Start();
            }
            catch
            {
                TopMost = true;
                try { Process.Start("control.exe", "ncpa.cpl"); } catch { }
            }
        }

        private void OnPropsTimerTick(object sender, EventArgs e)
        {
            _propsTicks++;
            IntPtr h = NativeMethods.FindDialogByTitle(_propsAlias, Process.GetCurrentProcess().Id);
            if (!_propsFound)
            {
                if (h != IntPtr.Zero)
                {
                    _propsFound = true;
                    NativeMethods.SetForegroundWindow(h);
                    _propsTicks = 0;
                }
                else if (_propsTicks >= 24)
                {
                    _propsTimer.Stop();
                    TopMost = true;
                    try { Process.Start("control.exe", "ncpa.cpl"); } catch { }
                }
            }
            else
            {
                if (h == IntPtr.Zero || _propsTicks >= 480)
                {
                    _propsTimer.Stop();
                    TopMost = true;
                }
            }
        }

        private void ShowWidget()
        {
            _allowShow = true;
            Rectangle vs = SystemInformation.VirtualScreen;
            if (Left < vs.Left || Left > vs.Right - Px(40) || Top < vs.Top || Top > vs.Bottom - Px(40))
            {
                AnchorBottomRight();
            }
            Visible = true;
            TopMost = true;
            Activate();
        }

        private void HideToTray()
        {
            Visible = false;
            try
            {
                _tray.ShowBalloonTip(1500, "Netorious", "Minimized to tray. Click the icon to restore.", ToolTipIcon.Info);
            }
            catch { }
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.VisualStyle)
            {
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        _theme = ThemePalette.LoadFromWindows();
                        ApplyDwmChrome();
                        Invalidate();
                    }));
                }
                catch { }
            }
        }

        #region Hit-Testing, Mouse & Painting

        private HitTarget HitTest(Point pt)
        {
            if (_rMin.Contains(pt)) return HitTarget.MinBtn;
            if (_rSettings.Contains(pt)) return HitTarget.SettingsBtn;
            if (_rLeftProps.Contains(pt)) return HitTarget.LeftProps;
            if (_rRightProps.Contains(pt)) return HitTarget.RightProps;
            if (_rLeftCard.Contains(pt)) return HitTarget.LeftCard;
            if (_rRightCard.Contains(pt)) return HitTarget.RightCard;
            if (_rAutoBtn.Contains(pt)) return HitTarget.AutoBtn;
            if (!_rOtherBox.IsEmpty && _rOtherBox.Contains(pt)) return HitTarget.OtherBox;
            if (_rSwapBtn.Contains(pt)) return HitTarget.SwapBtn;
            if (_rDnsBtn.Contains(pt)) return HitTarget.DnsBtn;
            return HitTarget.None;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                Point cur = Cursor.Position;
                Location = new Point(_dragFormStart.X + (cur.X - _dragCursorStart.X),
                                     _dragFormStart.Y + (cur.Y - _dragCursorStart.Y));
                return;
            }
            HitTarget h = HitTest(e.Location);
            if (h != _hover)
            {
                _hover = h;
                Cursor = (h == HitTarget.None) ? Cursors.Default : Cursors.Hand;
                Invalidate();
            }
            if (h != _lastTipTarget)
            {
                _lastTipTarget = h;
                string tip = null;
                switch (h)
                {
                    case HitTarget.LeftCard:    tip = _left.Name + " — " + _left.Description + "\nClick to prioritize"; break;
                    case HitTarget.RightCard:   tip = _right.Name + " — " + _right.Description + "\nClick to prioritize"; break;
                    case HitTarget.LeftProps:   tip = "Open " + _left.Name + " properties"; break;
                    case HitTarget.RightProps:  tip = "Open " + _right.Name + " properties"; break;
                    case HitTarget.AutoBtn:     tip = "Restore automatic Windows metrics"; break;
                    case HitTarget.OtherBox:
                        tip = (_other != null && _actualActiveIf != 0 && _actualActiveIf == _other.IfIndex)
                            ? ("Active: " + _other.ShortLabel + " (" + _other.Name + ")\nClick to choose another physical adapter")
                            : "Click to choose another physical adapter";
                        break;
                    case HitTarget.SwapBtn:     tip = "Swap Left and Right adapters"; break;
                    case HitTarget.DnsBtn:      tip = "Flush Windows DNS resolver cache"; break;
                    case HitTarget.SettingsBtn: tip = "Settings"; break;
                    case HitTarget.MinBtn:      tip = "Minimize to tray"; break;
                }
                _toolTip.SetToolTip(this, tip);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != HitTarget.None)
            {
                _hover = HitTarget.None;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            HitTarget h = HitTest(e.Location);
            if (h == HitTarget.None)
            {
                _dragging = true;
                _dragCursorStart = Cursor.Position;
                _dragFormStart = Location;
                Capture = true;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
                Rectangle vs = SystemInformation.VirtualScreen;
                int minVis = Px(60);
                int clampedX = Math.Max(vs.Left - Width + minVis, Math.Min(Left, vs.Right - minVis));
                int clampedY = Math.Max(vs.Top, Math.Min(Top, vs.Bottom - minVis));
                Location = new Point(clampedX, clampedY);
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            switch (HitTest(e.Location))
            {
                case HitTarget.LeftCard:    SwitchPriority(SwitchMode.Left); break;
                case HitTarget.RightCard:   SwitchPriority(SwitchMode.Right); break;
                case HitTarget.LeftProps:   OpenAdapterProperties(_left.Name); break;
                case HitTarget.RightProps:  OpenAdapterProperties(_right.Name); break;
                case HitTarget.AutoBtn:     SwitchPriority(SwitchMode.Auto); break;
                case HitTarget.OtherBox:    ShowOtherMenu(); break;
                case HitTarget.SwapBtn:     SwapAdapters(); break;
                case HitTarget.DnsBtn:      FlushDnsNow(); break;
                case HitTarget.SettingsBtn: OpenSettings(); break;
                case HitTarget.MinBtn:      HideToTray(); break;
            }
        }

        private void ShowOtherMenu()
        {
            _otherMenu.MenuItems.Clear();
            List<AdapterInfo> all = NetworkEngine.GetPhysicalAdapters();
            if (all.Count > 0) DisambiguateLabels(all);

            List<AdapterInfo> others = new List<AdapterInfo>();
            foreach (AdapterInfo a in all)
            {
                if (string.Equals(a.Name, _left.Name, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(a.Name, _right.Name, StringComparison.OrdinalIgnoreCase)) continue;
                others.Add(a);
            }

            if (others.Count == 0)
            {
                MenuItem none = new MenuItem("(No other physical adapters)");
                none.Enabled = false;
                _otherMenu.MenuItems.Add(none);
            }
            else
            {
                foreach (AdapterInfo a in others)
                {
                    AdapterInfo captured = a;
                    bool isActual = (_actualActiveIf != 0 && _actualActiveIf == captured.IfIndex);
                    bool isFallback = (_actualActiveIf == 0 && _mode == SwitchMode.Other && _other != null &&
                                       string.Equals(_other.Name, captured.Name, StringComparison.OrdinalIgnoreCase));
                    string suffix = captured.IsUp ? string.Empty : " (Disconnected)";
                    MenuItem item = new MenuItem(captured.ShortLabel + " [" + captured.Name + "]" + suffix,
                        delegate { SwitchPriorityOther(captured); });
                    item.Checked = isActual || isFallback;
                    _otherMenu.MenuItems.Add(item);
                }
            }

            Point pt = new Point((int)_rOtherBox.Left, (int)_rOtherBox.Bottom + Px(2));
            _otherMenu.Show(this, pt);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(_theme.WindowBg);

            // Subtle 1px outer frame (visible on Win10 or crisp highlight on Win11)
            using (Pen outerPen = new Pen(_theme.WindowBorder, 1f))
            {
                g.DrawRectangle(outerPen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }

            // Always highlight the truly active Windows connection rather than only intended mode
            bool leftWin = (_actualActiveIf != 0) ? (_actualActiveIf == _left.IfIndex) : (_mode == SwitchMode.Left);
            bool rightWin = (_actualActiveIf != 0) ? (_actualActiveIf == _right.IfIndex) : (_mode == SwitchMode.Right);
            bool otherWin = (_actualActiveIf != 0 && !leftWin && !rightWin && _other != null && _actualActiveIf == _other.IfIndex)
                         || (_actualActiveIf == 0 && _mode == SwitchMode.Other && _other != null);
            bool externalWin = (_actualActiveIf != 0 && !leftWin && !rightWin && !otherWin && !string.IsNullOrEmpty(_externalActiveAlias));

            // Header button hover backgrounds
            DrawHeaderButtonBg(g, _rSettings, _hover == HitTarget.SettingsBtn);
            DrawHeaderButtonBg(g, _rMin, _hover == HitTarget.MinBtn);

            // Adapter card backgrounds, borders, hover pills, and health dots
            DrawAdapterCardShapes(g, _rLeftCard, _rLeftProps, _leftStatus,
                leftWin, _hover == HitTarget.LeftCard, _hover == HitTarget.LeftProps);
            DrawAdapterCardShapes(g, _rRightCard, _rRightProps, _rightStatus,
                rightWin, _hover == HitTarget.RightCard, _hover == HitTarget.RightProps);

            // Action pill backgrounds and borders
            DrawPillButtonBg(g, _rAutoBtn, _mode == SwitchMode.Auto, _hover == HitTarget.AutoBtn);
            if (!_rOtherBox.IsEmpty)
            {
                DrawPillButtonBg(g, _rOtherBox, otherWin, _hover == HitTarget.OtherBox);
                float sepX = _rOtherBox.Right - S(20);
                using (Pen sepPen = new Pen(otherWin ? _theme.CardActiveBorder : _theme.CardBorder, 1f))
                {
                    g.DrawLine(sepPen, sepX, _rOtherBox.Top + S(6), sepX, _rOtherBox.Bottom - S(6));
                }
            }
            DrawPillButtonBg(g, _rSwapBtn, false, _hover == HitTarget.SwapBtn);
            DrawPillButtonBg(g, _rDnsBtn, false, _hover == HitTarget.DnsBtn);

            // Compute status line reflecting live active connection and any override/conflict
            string actualName = leftWin ? _left.ShortLabel
                              : (rightWin ? _right.ShortLabel
                              : (otherWin && _other != null ? _other.ShortLabel : _externalActiveAlias));
            string statusText;
            Color statusColor = _theme.TextMuted;
            if (!string.IsNullOrEmpty(_transientStatus) && DateTime.UtcNow < _transientUntil)
            {
                statusText = _transientStatus;
                statusColor = _transientColor.IsEmpty ? _theme.Accent : _transientColor;
            }
            else if (!_metricsValid && _actualActiveIf == 0)
            {
                statusText = "An adapter is disabled or unavailable";
            }
            else if (_routeConflict)
            {
                string prefName = !string.IsNullOrEmpty(actualName) ? actualName
                                : (_mode == SwitchMode.Left ? _right.ShortLabel : _left.ShortLabel);
                statusText = "Route override: Windows prefers " + prefName;
                statusColor = _theme.AmberDot;
            }
            else if (_mode == SwitchMode.Auto)
            {
                statusText = !string.IsNullOrEmpty(actualName)
                    ? string.Format("Auto: {0} active ({1} / {2})", actualName, _liveLeftMetric, _liveRightMetric)
                    : string.Format("Auto mode (metrics {0} / {1})", _liveLeftMetric, _liveRightMetric);
            }
            else if (otherWin && _other != null)
            {
                statusText = string.Format("Active: {0}  (M:{1} | {2}/{3})", _other.ShortLabel, _liveOtherMetric, _liveLeftMetric, _liveRightMetric);
            }
            else if (externalWin)
            {
                statusText = string.Format("Active: {0}  ({1} / {2})", _externalActiveAlias, _liveLeftMetric, _liveRightMetric);
            }
            else if (!string.IsNullOrEmpty(actualName))
            {
                statusText = string.Format("Priority: {0}  ({1} / {2})", actualName, _liveLeftMetric, _liveRightMetric);
            }
            else
            {
                statusText = string.Format("No active route ({0} / {1})", _liveLeftMetric, _liveRightMetric);
            }

            // Render all ClearType text in one batched Win32 DrawText pass (avoids GDI+ first-Font 5s stall)
            IntPtr hdc = g.GetHdc();
            int oldBk = 0;
            IntPtr origFont = IntPtr.Zero;
            IntPtr curFont = IntPtr.Zero;
            try
            {
                oldBk = NativeMethods.SetBkMode(hdc, 1); // TRANSPARENT
                const uint fCenter = NativeMethods.DT_CENTER | NativeMethods.DT_VCENTER | NativeMethods.DT_SINGLELINE | NativeMethods.DT_NOPREFIX;

                DrawGdiText(hdc, ref origFont, ref curFont, _hfBrand, "NETORIOUS",
                    new Rectangle(Px(16), Px(12), Px(140), Px(20)), _theme.TextMuted,
                    NativeMethods.DT_LEFT | NativeMethods.DT_VCENTER | NativeMethods.DT_SINGLELINE | NativeMethods.DT_NOPREFIX);
                DrawGdiText(hdc, ref origFont, ref curFont, _hfHeaderGear, "\u2699",
                    Rectangle.Round(_rSettings), _hover == HitTarget.SettingsBtn ? _theme.TextPrimary : _theme.TextMuted, fCenter);
                DrawGdiText(hdc, ref origFont, ref curFont, _hfHeaderMin, "\u2014",
                    Rectangle.Round(_rMin), _hover == HitTarget.MinBtn ? _theme.TextPrimary : _theme.TextMuted, fCenter);

                DrawAdapterCardText(hdc, ref origFont, ref curFont, _rLeftCard, _rLeftProps, _left, _leftStatus,
                    leftWin, _hover == HitTarget.LeftProps, _metricsValid ? _liveLeftMetric : (int?)null);
                DrawAdapterCardText(hdc, ref origFont, ref curFont, _rRightCard, _rRightProps, _right, _rightStatus,
                    rightWin, _hover == HitTarget.RightProps, _metricsValid ? _liveRightMetric : (int?)null);

                DrawGdiText(hdc, ref origFont, ref curFont, _mode == SwitchMode.Auto ? _hfPillBold : _hfPill, "Auto",
                    Rectangle.Round(_rAutoBtn), _mode == SwitchMode.Auto ? _theme.Accent : _theme.TextPrimary, fCenter);
                if (!_rOtherBox.IsEmpty)
                {
                    int chevW = Px(20);
                    Rectangle otherTextRect = new Rectangle(
                        (int)_rOtherBox.Left + Px(4),
                        (int)_rOtherBox.Top,
                        Math.Max(Px(16), (int)_rOtherBox.Width - chevW - Px(4)),
                        (int)_rOtherBox.Height);
                    Rectangle otherChevRect = new Rectangle(
                        (int)_rOtherBox.Right - chevW,
                        (int)_rOtherBox.Top,
                        chevW,
                        (int)_rOtherBox.Height);
                    DrawGdiText(hdc, ref origFont, ref curFont, otherWin ? _hfPillBold : _hfPill, "Other",
                        otherTextRect, otherWin ? _theme.Accent : _theme.TextPrimary, fCenter);
                    DrawGdiText(hdc, ref origFont, ref curFont, _hfPill, "\u25BE",
                        otherChevRect, otherWin ? _theme.Accent : (_hover == HitTarget.OtherBox ? _theme.TextPrimary : _theme.TextMuted),
                        fCenter);
                }
                DrawGdiText(hdc, ref origFont, ref curFont, _hfPill, "\u21C4  Swap",
                    Rectangle.Round(_rSwapBtn), _theme.TextPrimary, fCenter);
                DrawGdiText(hdc, ref origFont, ref curFont, _hfPill, "Flush DNS",
                    Rectangle.Round(_rDnsBtn), _theme.TextPrimary, fCenter);

                DrawGdiText(hdc, ref origFont, ref curFont, _hfStatus, statusText,
                    new Rectangle(Px(16), (int)_rAutoBtn.Bottom + Px(6), ClientSize.Width - Px(32), Px(22)),
                    statusColor, NativeMethods.DT_CENTER | NativeMethods.DT_VCENTER | NativeMethods.DT_SINGLELINE | NativeMethods.DT_NOPREFIX | NativeMethods.DT_END_ELLIPSIS);
            }
            finally
            {
                if (origFont != IntPtr.Zero) NativeMethods.SelectObject(hdc, origFont);
                if (oldBk != 0) NativeMethods.SetBkMode(hdc, oldBk);
                g.ReleaseHdc(hdc);
            }
        }

        private static void DrawGdiText(IntPtr hdc, ref IntPtr origFont, ref IntPtr curFont, IntPtr hFont,
            string text, Rectangle bounds, Color color, uint flags)
        {
            if (string.IsNullOrEmpty(text) || hFont == IntPtr.Zero) return;
            if (curFont != hFont)
            {
                IntPtr prev = NativeMethods.SelectObject(hdc, hFont);
                if (origFont == IntPtr.Zero) origFont = prev;
                curFont = hFont;
            }
            NativeMethods.SetTextColor(hdc, ColorTranslator.ToWin32(color));
            NativeMethods.RECT rc = new NativeMethods.RECT
            {
                Left = bounds.Left,
                Top = bounds.Top,
                Right = bounds.Right,
                Bottom = bounds.Bottom
            };
            NativeMethods.DrawText(hdc, text, -1, ref rc, flags);
        }

        private void DrawHeaderButtonBg(Graphics g, RectangleF r, bool hovered)
        {
            if (!hovered) return;
            using (GraphicsPath gp = RoundedRect(r, S(6)))
            using (SolidBrush br = new SolidBrush(_theme.BtnHoverBg))
            {
                g.FillPath(br, gp);
            }
        }

        private void DrawPillButtonBg(Graphics g, RectangleF r, bool active, bool hovered)
        {
            Color bg = active ? _theme.BtnActiveBg : (hovered ? _theme.BtnHoverBg : _theme.BtnBg);
            Color border = active ? _theme.CardActiveBorder : _theme.CardBorder;

            using (GraphicsPath gp = RoundedRect(r, S(8)))
            using (SolidBrush br = new SolidBrush(bg))
            using (Pen pen = new Pen(border, 1f))
            {
                g.FillPath(br, gp);
                g.DrawPath(pen, gp);
            }
        }

        private void DrawAdapterCardShapes(Graphics g, RectangleF r, RectangleF rProps,
            AdapterStatus st, bool active, bool cardHovered, bool propsHovered)
        {
            Color bg = active ? _theme.CardActiveBg : (cardHovered ? _theme.CardHoverBg : _theme.CardBg);
            Color border = active ? _theme.CardActiveBorder : _theme.CardBorder;

            using (GraphicsPath gp = RoundedRect(r, S(10)))
            using (SolidBrush br = new SolidBrush(bg))
            using (Pen pen = new Pen(border, active ? 1.6f : 1f))
            {
                g.FillPath(br, gp);
                g.DrawPath(pen, gp);
            }

            if (propsHovered)
            {
                using (GraphicsPath gp = RoundedRect(rProps, S(4)))
                using (SolidBrush br = new SolidBrush(_theme.BtnHoverBg))
                {
                    g.FillPath(br, gp);
                }
            }

            float dotSize = S(11);
            float dotX = r.Left + S(12);
            float dotY = r.Top + S(42);
            Color dotColor;
            switch (st.Health)
            {
                case NetHealth.Online:   dotColor = _theme.GreenDot; break;
                case NetHealth.Slow:     dotColor = _theme.AmberDot; break;
                case NetHealth.Offline:  dotColor = _theme.RedDot; break;
                case NetHealth.Checking: dotColor = _theme.BlueDot; break;
                default:                 dotColor = _theme.GreyDot; break;
            }
            using (SolidBrush dbr = new SolidBrush(dotColor))
            {
                g.FillEllipse(dbr, dotX, dotY, dotSize, dotSize);
            }
        }

        private void DrawAdapterCardText(IntPtr hdc, ref IntPtr origFont, ref IntPtr curFont,
            RectangleF r, RectangleF rProps, AdapterInfo ad, AdapterStatus st,
            bool active, bool propsHovered, int? metric)
        {
            const uint fLeftEll = NativeMethods.DT_LEFT | NativeMethods.DT_VCENTER | NativeMethods.DT_SINGLELINE | NativeMethods.DT_NOPREFIX | NativeMethods.DT_END_ELLIPSIS;
            const uint fLeft = NativeMethods.DT_LEFT | NativeMethods.DT_VCENTER | NativeMethods.DT_SINGLELINE | NativeMethods.DT_NOPREFIX;
            const uint fRight = NativeMethods.DT_RIGHT | NativeMethods.DT_VCENTER | NativeMethods.DT_SINGLELINE | NativeMethods.DT_NOPREFIX;
            const uint fCenter = NativeMethods.DT_CENTER | NativeMethods.DT_VCENTER | NativeMethods.DT_SINGLELINE | NativeMethods.DT_NOPREFIX;

            Rectangle titleRect = new Rectangle((int)r.Left + Px(12), (int)r.Top + Px(8), (int)r.Width - Px(42), Px(24));
            DrawGdiText(hdc, ref origFont, ref curFont, _hfCardTitle, ad.ShortLabel, titleRect,
                active ? _theme.Accent : _theme.TextPrimary, fLeftEll);

            DrawGdiText(hdc, ref origFont, ref curFont, _hfCardGear, "\u2699", Rectangle.Round(rProps),
                propsHovered ? _theme.TextPrimary : _theme.TextMuted, fCenter);

            float dotSize = S(11);
            float dotX = r.Left + S(12);
            string ipText = string.IsNullOrEmpty(st.IpAddress) ? "No link" : st.IpAddress;
            string latText = st.LatencyMs.HasValue ? (st.LatencyMs.Value + " ms") : string.Empty;
            Rectangle ipRect = new Rectangle((int)(dotX + dotSize + S(6)), (int)r.Top + Px(36), (int)r.Width - Px(92), Px(22));
            DrawGdiText(hdc, ref origFont, ref curFont, _hfCardIp, ipText, ipRect, _theme.TextSecondary, fLeftEll);

            if (!string.IsNullOrEmpty(latText))
            {
                Rectangle latRect = new Rectangle((int)r.Right - Px(58), (int)r.Top + Px(36), Px(48), Px(22));
                DrawGdiText(hdc, ref origFont, ref curFont, _hfCardLat, latText, latRect, _theme.TextMuted, fRight);
            }

            string dn = st.RxBytes.HasValue && !string.IsNullOrEmpty(st.IpAddress)
                ? "\u2193" + NetworkEngine.FormatBytes(st.RxBytes.Value) : string.Empty;
            string up = st.TxBytes.HasValue && !string.IsNullOrEmpty(st.IpAddress)
                ? "\u2191" + NetworkEngine.FormatBytes(st.TxBytes.Value) : string.Empty;
            int rowY = (int)r.Top + Px(64);

            if (!string.IsNullOrEmpty(dn))
            {
                DrawGdiText(hdc, ref origFont, ref curFont, _hfSmall, dn,
                    new Rectangle((int)r.Left + Px(11), rowY, Px(66), Px(18)), _theme.RxGreen, fLeft);
                DrawGdiText(hdc, ref origFont, ref curFont, _hfSmall, up,
                    new Rectangle((int)r.Left + Px(78), rowY, Px(66), Px(18)), _theme.TxOrange, fLeft);
            }
            if (metric.HasValue)
            {
                string mBadge = active ? "Primary" : ("M:" + metric.Value);
                DrawGdiText(hdc, ref origFont, ref curFont, _hfSmall, mBadge,
                    new Rectangle((int)r.Right - Px(54), rowY, Px(44), Px(18)),
                    active ? _theme.Accent : _theme.TextMuted, fRight);
            }
        }

        private static GraphicsPath RoundedRect(RectangleF bounds, float radius)
        {
            float d = radius * 2f;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch { }
                if (_netEventsHooked)
                {
                    try { NetworkChange.NetworkAddressChanged -= OnNetworkChangeWake; } catch { }
                    try { NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailWake; } catch { }
                    _netEventsHooked = false;
                }
                try { if (_propsTimer != null) _propsTimer.Dispose(); } catch { }
                try { _stopEvent.Set(); } catch { }
                try { _workSignal.Set(); } catch { }
                try { _probeWake.Set(); } catch { }
                try { if (_workerThread != null && _workerThread.IsAlive && Thread.CurrentThread != _workerThread) _workerThread.Join(1500); } catch { }
                try { if (_probeThread != null && _probeThread.IsAlive && Thread.CurrentThread != _probeThread) _probeThread.Join(1500); } catch { }
                try { if (_wakeReg != null) _wakeReg.Unregister(null); } catch { }
                try { _tray.Visible = false; _tray.Dispose(); } catch { }
                try
                {
                    bool restoredAny = NetworkEngine.RestoreSuppressedIpv6Bindings(null);
                    NetworkEngine.RestoreIpv6PreferenceIfChanged();
                    if (restoredAny) ConfigStore.Save(ConfigStore.Snapshot(_cfg));
                }
                catch { }
                DisposeGdiFonts();
                try { if (_trayIcon != null && !ReferenceEquals(_trayIcon, _appIcon)) _trayIcon.Dispose(); } catch { }
                try { if (_appIcon != null) _appIcon.Dispose(); } catch { }
                try { _trayMenu.Dispose(); } catch { }
                try { _otherMenu.Dispose(); } catch { }
                try { _toolTip.Dispose(); } catch { }
                try { _stopEvent.Dispose(); _workSignal.Dispose(); _probeWake.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        internal static void DisambiguateLabels(List<AdapterInfo> list)
        {
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (AdapterInfo a in list)
            {
                int c;
                counts.TryGetValue(a.ShortLabel, out c);
                counts[a.ShortLabel] = c + 1;
            }
            foreach (AdapterInfo a in list)
            {
                if (counts[a.ShortLabel] > 1)
                {
                    a.ShortLabel = a.ShortLabel + " (" + a.Name + ")";
                }
            }
        }

        internal static AdapterInfo FindAdapter(List<AdapterInfo> list, string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (AdapterInfo a in list)
            {
                if (string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)) return a;
            }
            return null;
        }

        internal static AdapterInfo FindOtherAdapter(List<AdapterInfo> list, string preferredName, AdapterInfo left, AdapterInfo right)
        {
            if (list == null || string.IsNullOrEmpty(preferredName)) return null;
            foreach (AdapterInfo a in list)
            {
                if (left != null && string.Equals(a.Name, left.Name, StringComparison.OrdinalIgnoreCase)) continue;
                if (right != null && string.Equals(a.Name, right.Name, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(a.Name, preferredName, StringComparison.OrdinalIgnoreCase)) return a;
            }
            return null;
        }

        internal static AdapterInfo FirstUnusedAdapter(List<AdapterInfo> list, AdapterInfo left, AdapterInfo right)
        {
            if (list == null) return null;
            AdapterInfo fallback = null;
            foreach (AdapterInfo a in list)
            {
                if (left != null && string.Equals(a.Name, left.Name, StringComparison.OrdinalIgnoreCase)) continue;
                if (right != null && string.Equals(a.Name, right.Name, StringComparison.OrdinalIgnoreCase)) continue;
                if (a.IsUp) return a;
                if (fallback == null) fallback = a;
            }
            return fallback;
        }
    }

    #endregion

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool startInTray = HasTrayFlag(args);

            // Ensure elevated privileges if launched without manifest (safety check)
            WindowsPrincipal wp = new WindowsPrincipal(WindowsIdentity.GetCurrent());
            if (!wp.IsInRole(WindowsBuiltInRole.Administrator))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = Application.ExecutablePath,
                        Arguments = startInTray ? "--tray" : string.Empty,
                        UseShellExecute = true,
                        Verb = "runas"
                    });
                }
                catch { }
                return;
            }

            bool createdNew = false;
            Mutex mutex = null;
            EventWaitHandle wakeEvent = null;
            try
            {
                mutex = new Mutex(true, @"Local\Netorious_SingleInstance_Mutex", out createdNew);
                wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Netorious_Wakeup_Event");
            }
            catch
            {
                createdNew = true;
            }

            if (!createdNew)
            {
                if (!startInTray)
                {
                    try { if (wakeEvent != null) wakeEvent.Set(); } catch { }
                }
                try { if (wakeEvent != null) wakeEvent.Dispose(); } catch { }
                try { if (mutex != null) mutex.Dispose(); } catch { }
                return;
            }

            try
            {
                AppConfig cfg = ConfigStore.Load();
                List<AdapterInfo> adapters = NetworkEngine.GetPhysicalAdapters();
                if (adapters.Count < 2)
                {
                    StringBuilder sb = new StringBuilder();
                    foreach (AdapterInfo a in adapters) sb.AppendLine(a.Name + " - " + a.Description);
                    if (sb.Length == 0) sb.AppendLine("(none detected)");
                    MessageBox.Show(
                        "Netorious requires at least two physical network adapters (found: " + adapters.Count + ").\n\nAdapters on this PC:\n" + sb.ToString(),
                        "Netorious", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                MainForm.DisambiguateLabels(adapters);
                AdapterInfo left = MainForm.FindAdapter(adapters, cfg.LeftAlias);
                AdapterInfo right = MainForm.FindAdapter(adapters, cfg.RightAlias);

                if (left == null || right == null || string.Equals(left.Name, right.Name, StringComparison.OrdinalIgnoreCase))
                {
                    if (left != null)
                    {
                        foreach (AdapterInfo a in adapters)
                        {
                            if (!string.Equals(a.Name, left.Name, StringComparison.OrdinalIgnoreCase)) { right = a; break; }
                        }
                    }
                    else if (right != null)
                    {
                        foreach (AdapterInfo a in adapters)
                        {
                            if (!string.Equals(a.Name, right.Name, StringComparison.OrdinalIgnoreCase)) { left = a; break; }
                        }
                    }
                    else
                    {
                        left = adapters[0];
                        right = adapters[1];
                    }
                }

                cfg.LeftAlias = left.Name;
                cfg.RightAlias = right.Name;

                using (MainForm form = new MainForm(cfg, adapters, left, right, wakeEvent, startInTray))
                {
                    Application.Run(form);
                }
            }
            finally
            {
                try { if (wakeEvent != null) wakeEvent.Dispose(); } catch { }
                try { if (mutex != null) { mutex.ReleaseMutex(); mutex.Dispose(); } } catch { }
            }
        }

        private static bool HasTrayFlag(string[] args)
        {
            if (args == null) return false;
            foreach (string raw in args)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                string arg = raw.Trim();
                if (string.Equals(arg, "--tray", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "-tray", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "/tray", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "-minimized", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "/minimized", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
