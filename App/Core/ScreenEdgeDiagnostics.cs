// Copyright (c) Mouse Without Borders contributors. Licensed under the MIT license.
using System;
using System.Drawing;
using System.Text;
using System.Threading;

namespace MouseWithoutBorders.Core;

internal enum EdgeSwitchOutcome
{
    ActivationInactive,
    NoRemoteCrossing,
    FullscreenBlocked,
    PeerDisconnected,
    SwitchCancelled,
    Switched,
}

internal static class ScreenEdgeDiagnostics
{
    private readonly record struct CapsLockEvent(DateTimeOffset Time, bool Down, bool Injected);
    private sealed record Observation(long Tick, DateTimeOffset Time, string Display, EdgeSwitchOutcome Outcome, CapsLockEvent CapsLock);

    private static CapsLockEvent lastCapsLock;
    private static Observation lastInactiveEdge;
    private static Observation lastActiveEdge;

    internal static void ObserveCapsLock(bool down, bool injected) => lastCapsLock = new(DateTimeOffset.Now, down, injected);

    internal static bool IsAtEdge(Rectangle bounds, Point point) => point.X <= bounds.Left || point.X >= bounds.Right - 1
        || point.Y <= bounds.Top || point.Y >= bounds.Bottom - 1;

    // Only the input thread writes. Mini Log reads immutable snapshots without accessing input state.
    internal static void ObserveEdge(MonitorPlacement monitor, EdgeSwitchOutcome outcome)
    {
        ref var slot = ref (outcome == EdgeSwitchOutcome.ActivationInactive ? ref lastInactiveEdge : ref lastActiveEdge);
        var previous = Volatile.Read(ref slot);
        long tick = Environment.TickCount64;
        if (previous != null && tick - previous.Tick < 1000 && previous.Display == monitor.Key.DisplayId
            && previous.Outcome == outcome && previous.CapsLock == lastCapsLock) return;

        Volatile.Write(ref slot, new Observation(tick, DateTimeOffset.Now, monitor.Key.DisplayId, outcome, lastCapsLock));
    }

    internal static void AppendTo(StringBuilder report)
    {
        report.AppendLine("LOCAL SCREEN EDGE OBSERVATIONS");
        AppendObservation(report, "Last contact with activation inactive", Volatile.Read(ref lastInactiveEdge));
        AppendObservation(report, "Last routing with activation enabled", Volatile.Read(ref lastActiveEdge));
    }

    private static void AppendObservation(StringBuilder report, string label, Observation observation)
    {
        if (observation == null)
        {
            report.AppendLine($"{label}: none");
            return;
        }

        var key = observation.CapsLock;
        string caps = key.Time == default
            ? "none observed"
            : $"{(key.Down ? "down" : "up")}, {(key.Injected ? "injected" : "non-injected")} at {key.Time:HH:mm:ss.fff}";
        report.AppendLine($"{label}: {observation.Time:HH:mm:ss.fff} {observation.Display}, {observation.Outcome}; last processed Caps Lock: {caps}");
    }
}
