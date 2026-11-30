// Copyright (c) Mouse Without Borders contributors. Licensed under the MIT license.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace MouseWithoutBorders.Core;

internal static class WindowsDisplayIdentity
{
    private const uint GetDeviceInterfaceName = 1;
    private const uint ActiveMonitor = 1;
    private const uint MaxDevicesPerSource = 64;
    private static readonly uint DisplayDeviceSize = (uint)Marshal.SizeOf<DisplayDevice>();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        internal uint Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        internal string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string DeviceString;
        internal uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string DeviceKey;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevicesW(string device, uint index, ref DisplayDevice result, uint flags);

    // Pass every current GDI source so adding or removing a display also invalidates saved numbers.
    internal static Dictionary<string, string> ReadBindings(IEnumerable<string> gdiNames)
    {
        var bindings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var topology = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
        foreach (string name in gdiNames.Select(name => name.ToUpperInvariant()).Distinct(StringComparer.Ordinal))
        {
            string[] targets = ReadActiveTargets(name);
            if (targets == null) return bindings;
            topology.Add(name, targets);
        }

        string topologyHash = Hash(string.Join("\0\0", topology.Select(source => source.Key + "\0" + string.Join('\0', source.Value))));
        var uniqueTargets = topology.Values.SelectMany(targets => targets)
            .GroupBy(target => target, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var source in topology)
        {
            if (source.Value.Length == 1 && uniqueTargets.Contains(source.Value[0]))
                bindings.Add(source.Key, Hash(topologyHash + "\0" + source.Key));
        }

        return bindings;
    }

    private static string[] ReadActiveTargets(string gdiName)
    {
        var targets = new SortedSet<string>(StringComparer.Ordinal);
        for (uint index = 0; index < MaxDevicesPerSource; index++)
        {
            var display = new DisplayDevice { Size = DisplayDeviceSize };
            if (!EnumDisplayDevicesW(gdiName, index, ref display, GetDeviceInterfaceName))
                return targets.ToArray();
            if ((display.StateFlags & ActiveMonitor) == 0) continue;
            // Incomplete active target data cannot safely identify the topology.
            if (string.IsNullOrWhiteSpace(display.DeviceId)) return null;
            targets.Add(display.DeviceId.ToUpperInvariant());
        }

        return null;
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
