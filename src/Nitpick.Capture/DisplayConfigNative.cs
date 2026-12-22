using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Nitpick.Capture;

/// <summary>Reads per-monitor color state from the Windows display configuration API.</summary>
internal static class DisplayConfigNative
{
    private const uint OnlyActivePaths = 2;
    private const int GetSourceName = 1;
    private const int GetTargetName = 2;
    private const int GetAdvancedColorInfo = 9;
    private const int GetSdrWhiteLevel = 11;
    private const int GetAdvancedColorInfo2 = 15;

    private const uint AdvancedColorEnabled = 0x2;
    private const uint WideColorEnforced = 0x4;

    /// <summary>Color state of one active display, keyed by its GDI device name.</summary>
    internal readonly record struct DisplayColor(string DeviceName, string FriendlyName, MonitorColorMode Mode, float SdrWhiteNits);

    internal static List<DisplayColor> Query()
    {
        Check(GetDisplayConfigBufferSizes(OnlyActivePaths, out uint pathCount, out uint modeCount));
        var paths = new PathInfo[pathCount];
        var modes = new ModeInfo[modeCount];
        Check(QueryDisplayConfig(OnlyActivePaths, ref pathCount, paths, ref modeCount, modes, 0));

        var displays = new List<DisplayColor>((int)pathCount);
        for (int i = 0; i < pathCount; i++)
        {
            PathInfo path = paths[i];
            var source = new SourceName { Header = Header<SourceName>(GetSourceName, path.Source.AdapterId, path.Source.Id) };
            Check(DisplayConfigGetDeviceInfo(ref source));
            var target = new TargetName { Header = Header<TargetName>(GetTargetName, path.Target.AdapterId, path.Target.Id) };
            Check(DisplayConfigGetDeviceInfo(ref target));
            var white = new SdrWhiteLevel { Header = Header<SdrWhiteLevel>(GetSdrWhiteLevel, path.Target.AdapterId, path.Target.Id) };
            Check(DisplayConfigGetDeviceInfo(ref white));

            displays.Add(new DisplayColor(source.GdiDeviceName, target.FriendlyName, QueryMode(path.Target), white.Level * 80f / 1000f));
        }

        return displays;
    }

    private static MonitorColorMode QueryMode(TargetInfo target)
    {
        var info2 = new AdvancedColorInfo2 { Header = Header<AdvancedColorInfo2>(GetAdvancedColorInfo2, target.AdapterId, target.Id) };
        if (DisplayConfigGetDeviceInfo(ref info2) == 0)
            return (MonitorColorMode)info2.ActiveColorMode;

        // Windows 11 before 24H2 only has the older query, which marks managed SDR as "wide color enforced".
        var info = new AdvancedColorInfo { Header = Header<AdvancedColorInfo>(GetAdvancedColorInfo, target.AdapterId, target.Id) };
        Check(DisplayConfigGetDeviceInfo(ref info));
        if ((info.Flags & AdvancedColorEnabled) == 0)
            return MonitorColorMode.Sdr;
        return (info.Flags & WideColorEnforced) != 0 ? MonitorColorMode.WideGamut : MonitorColorMode.Hdr;
    }

    private static DeviceInfoHeader Header<T>(int type, Luid adapterId, uint id) where T : struct =>
        new() { Type = type, Size = Marshal.SizeOf<T>(), AdapterId = adapterId, Id = id };

    private static void Check(int error)
    {
        if (error != 0)
            throw new Win32Exception(error);
    }

    #region Native declarations

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint pathCount, out uint modeCount);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(
        uint flags, ref uint pathCount, [Out] PathInfo[] paths, ref uint modeCount, [Out] ModeInfo[] modes, nint topology);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref SourceName info);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref TargetName info);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref SdrWhiteLevel info);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref AdvancedColorInfo info);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref AdvancedColorInfo2 info);

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint Low;
        public int High;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SourceInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeIndex;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TargetInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeIndex;
        public int OutputTechnology;
        public int Rotation;
        public int Scaling;
        public uint RefreshNumerator;
        public uint RefreshDenominator;
        public int ScanLineOrdering;
        public int Available;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PathInfo
    {
        public SourceInfo Source;
        public TargetInfo Target;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct ModeInfo
    {
        public uint InfoType;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfoHeader
    {
        public int Type;
        public int Size;
        public Luid AdapterId;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SourceName
    {
        public DeviceInfoHeader Header;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string GdiDeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TargetName
    {
        public DeviceInfoHeader Header;
        public uint Flags;
        public int OutputTechnology;
        public ushort ManufacturerId;
        public ushort ProductCodeId;
        public uint ConnectorInstance;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string FriendlyName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DevicePath;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SdrWhiteLevel
    {
        public DeviceInfoHeader Header;
        public uint Level;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdvancedColorInfo
    {
        public DeviceInfoHeader Header;
        public uint Flags;
        public int ColorEncoding;
        public int BitsPerChannel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdvancedColorInfo2
    {
        public DeviceInfoHeader Header;
        public uint Flags;
        public int ColorEncoding;
        public int BitsPerChannel;
        public int ActiveColorMode;
    }

    #endregion
}
