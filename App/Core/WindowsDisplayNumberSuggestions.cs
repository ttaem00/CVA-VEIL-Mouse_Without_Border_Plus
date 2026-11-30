// Copyright (c) Mouse Without Borders contributors. Licensed under the MIT license.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace MouseWithoutBorders.Core;

internal static class WindowsDisplayNumberSuggestions
{
    private const uint AllPathsVirtualModeAware = 0x00000001 | 0x00000010;
    private const uint ActivePath = 0x00000001;
    private const uint VirtualModePath = 0x00000008;
    private const uint InvalidVirtualModeIndex = 0x0000FFFF;
    private const uint SourceMode = 1;
    private const int Success = 0;
    private const int InsufficientBuffer = 122;
    private const uint GetSourceName = 1;
    private const uint GetTargetName = 2;
    private const uint GetAdapterName = 4;

    internal static Dictionary<string, int> Read(IEnumerable<string> gdiNames)
    {
        var suggestions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var requested = gdiNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (requested.Count == 0) return suggestions;

        var paths = ReadPaths(out var modes);
        var adapters = new Dictionary<Luid, string>();
        var monitorPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var connectors = new List<(Endpoint Target, string AdapterPath, int Priority, uint Instance)>();
        foreach (var target in paths.Where(path => path.Target.Available != 0).Select(path => path.Target.Endpoint).Distinct())
        {
            if (!adapters.TryGetValue(target.Adapter, out string adapterPath))
            {
                var adapter = new AdapterName { Header = Header<AdapterName>(GetAdapterName, new(target.Adapter, 0)) };
                if (DisplayConfigGetDeviceInfo(ref adapter) != Success || string.IsNullOrWhiteSpace(adapter.Path))
                    return suggestions;
                adapterPath = adapter.Path.ToUpperInvariant();
                adapters.Add(target.Adapter, adapterPath);
            }

            var monitor = new TargetName { Header = Header<TargetName>(GetTargetName, target) };
            if (DisplayConfigGetDeviceInfo(ref monitor) != Success || string.IsNullOrWhiteSpace(monitor.DevicePath)
                || !monitorPaths.Add(monitor.DevicePath))
                return suggestions;
            connectors.Add((target, adapterPath, ConnectorPriority(monitor.Technology), monitor.ConnectorInstance));
        }

        // DisplayConfig guarantees path priority, not the numbers displayed in Windows Settings.
        // Connector ordering provides a suggestion. Tied connectors have no reliable relative order.
        var numbers = new Dictionary<Endpoint, int>();
        int nextNumber = 1;
        var ordered = connectors.OrderBy(item => item.AdapterPath, StringComparer.Ordinal)
            .ThenBy(item => item.Priority).ThenBy(item => item.Instance);
        foreach (var rank in ordered.GroupBy(item => (item.AdapterPath, item.Priority, item.Instance)))
        {
            if (rank.Count() == 1) numbers.Add(rank.First().Target, nextNumber);
            nextNumber += rank.Count();
        }

        var routes = new HashSet<(Endpoint Source, Endpoint Target, (int X, int Y) Position)>();
        foreach (var path in paths.Where(path => (path.Flags & ActivePath) != 0))
        {
            uint index = path.Source.ModeIndex;
            if ((path.Flags & VirtualModePath) != 0)
            {
                // Virtual-mode paths pack the source-mode index in the high 16 bits.
                index >>= 16;
                if (index == InvalidVirtualModeIndex) return suggestions;
            }
            if (index >= modes.Length || modes[index].Type != SourceMode)
                return suggestions;
            var mode = modes[index];
            routes.Add((path.Source.Endpoint, path.Target.Endpoint, (mode.SourceX, mode.SourceY)));
        }

        var singleSourceTargets = routes.GroupBy(route => route.Target).Where(group => group.Count() == 1)
            .Select(group => group.Key).ToHashSet();
        // Virtual clones can use different source identifiers but share a desktop position.
        var singleTargetPositions = routes.GroupBy(route => route.Position).Where(group => group.Count() == 1)
            .Select(group => group.Key).ToHashSet();
        var sources = new List<(string Name, int Number)>();
        foreach (var source in routes.GroupBy(route => route.Source))
        {
            var name = new SourceName { Header = Header<SourceName>(GetSourceName, source.Key) };
            if (DisplayConfigGetDeviceInfo(ref name) != Success || string.IsNullOrWhiteSpace(name.GdiName))
                return suggestions;

            var route = source.First();
            int number = source.Count() == 1 && singleSourceTargets.Contains(route.Target)
                && singleTargetPositions.Contains(route.Position) ? numbers.GetValueOrDefault(route.Target) : 0;
            sources.Add((name.GdiName, number));
        }

        foreach (var alias in sources.GroupBy(source => source.Name, StringComparer.OrdinalIgnoreCase))
        {
            var source = alias.First();
            if (alias.Count() == 1 && source.Number > 0 && requested.Contains(source.Name))
                suggestions.Add(source.Name, source.Number);
        }
        return suggestions;
    }

    private static int ConnectorPriority(uint technology) => technology switch
    {
        0x80000000 => 0, // Internal
        11 => 1,         // Embedded DisplayPort
        4 => 2,          // DVI
        10 => 3,         // External DisplayPort
        5 => 4,          // HDMI
        _ => 5,
    };

    private static PathInfo[] ReadPaths(out ModeInfo[] modes)
    {
        // The desktop can change between obtaining the buffer sizes and reading the paths.
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (GetDisplayConfigBufferSizes(AllPathsVirtualModeAware, out uint pathCount, out uint modeCount) != Success
                || pathCount == 0)
                break;
            var paths = new PathInfo[pathCount];
            var buffer = new ModeInfo[Math.Max(1u, modeCount)];
            int result = QueryDisplayConfig(AllPathsVirtualModeAware, ref pathCount, paths, ref modeCount, buffer, IntPtr.Zero);
            if (result == Success)
            {
                Array.Resize(ref paths, (int)pathCount);
                Array.Resize(ref buffer, (int)modeCount);
                modes = buffer;
                return paths;
            }
            if (result != InsufficientBuffer) break;
        }
        modes = Array.Empty<ModeInfo>();
        return Array.Empty<PathInfo>();
    }

    private static DeviceInfoHeader Header<T>(uint type, Endpoint endpoint) where T : struct =>
        new() { Type = type, Size = (uint)Marshal.SizeOf<T>(), Endpoint = endpoint };

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Luid(uint LowPart, int HighPart);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Endpoint(Luid Adapter, uint Id);

    [StructLayout(LayoutKind.Sequential)]
    private struct PathInfo
    {
        internal PathSource Source;
        internal PathTarget Target;
        internal uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PathSource
    {
        internal Endpoint Endpoint;
        internal uint ModeIndex;
        internal uint Status;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PathTarget
    {
        internal Endpoint Endpoint;
        internal uint ModeIndex;
        internal uint Technology;
        internal uint Rotation;
        internal uint Scaling;
        internal uint RefreshNumerator;
        internal uint RefreshDenominator;
        internal uint ScanLineOrdering;
        internal int Available;
        internal uint Status;
    }

    // DISPLAYCONFIG_MODE_INFO includes a native union. Read the desktop point only for source modes.
    [StructLayout(LayoutKind.Explicit, Size = 64)]
    private struct ModeInfo
    {
        [FieldOffset(0)] internal uint Type;
        [FieldOffset(28)] internal int SourceX;
        [FieldOffset(32)] internal int SourceY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfoHeader
    {
        internal uint Type;
        internal uint Size;
        internal Endpoint Endpoint;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterName
    {
        internal DeviceInfoHeader Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string Path;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TargetName
    {
        internal DeviceInfoHeader Header;
        internal uint Flags;
        internal uint Technology;
        internal ushort EdidManufacturer;
        internal ushort EdidProductCode;
        internal uint ConnectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        internal string FriendlyName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string DevicePath;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SourceName
    {
        internal DeviceInfoHeader Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        internal string GdiName;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint pathCount, out uint modeCount);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] PathInfo[] paths,
        ref uint modeCount, [Out] ModeInfo[] modes, IntPtr topology);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int DisplayConfigGetDeviceInfo(ref AdapterName name);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int DisplayConfigGetDeviceInfo(ref TargetName name);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int DisplayConfigGetDeviceInfo(ref SourceName name);
}
