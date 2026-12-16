using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace CuttingBoard.Agent;

/// <summary>
/// Zones in a game profile. There the clicks are Windows' own, so a zone answers a touch, never a press: Tap runs its
/// action as the finger lifts, Hold keeps its key down while the finger stays. Any finger that lands in a zone counts,
/// whatever the others do; one that comes over it from outside (the finger moving the pointer) doesn't. A press of the
/// trackpad is a click, so it ends a tap. One zone, one action: nothing is repeated or chained. Runs on the input thread.
/// </summary>
internal static class GameZones
{
    private const long TapMs = 250, ClickAfterMs = 350;
    private const float TapMove = 0.035f;

    private record struct Down(int Id, int Zone, long Ms, float X, float Y, bool Tap, ushort[] Keys);
    private static readonly List<Down> s_down = new();
    private static long s_tappedMs;

    /// <summary>The running profile is a game's with zones (not while it is tried on the Zones page: a tap there would run
    /// its action on the page).</summary>
    public static bool On => Profiles.Game && !Profiles.Trying && Zones.Count > 0;

    public static void Frame(Touch t, Action<int> run)
    {
        if (!On)
            return;
        long now = Environment.TickCount64;
        for (int i = s_down.Count - 1; i >= 0; i--)
        {
            Down d = s_down[i];
            int at = -1;
            for (int k = 0; k < TouchReader.ContactCount; k++)
                if (TouchReader.Contacts[k].Id == d.Id)
                    at = k;
            if (at >= 0)
            {
                Contact c = TouchReader.Contacts[at];
                if (d.Tap && (t.Button || c.Palm || now - d.Ms > TapMs || Math.Abs(c.X - d.X) > TapMove || Math.Abs(c.Y - d.Y) > TapMove))
                    s_down[i] = d with { Tap = false };
                continue;
            }
            s_down.RemoveAt(i);
            if (d.Keys.Length > 0)
                Send(d.Keys, up: true);
            if (d.Zone >= 0 && now - d.Ms <= TapMs && !t.Button)
                s_tappedMs = now;   // Windows may make a tap-to-click of it
            if (d.Tap)
                run(d.Zone);
        }
        for (int k = 0; k < TouchReader.ContactCount; k++)
        {
            Contact c = TouchReader.Contacts[k];
            if (s_down.Exists(d => d.Id == c.Id))
                continue;
            int zone = c.Palm ? -1 : At(c.X, c.Y);
            string trigger = zone < 0 ? "" : Zones.Get(zone).Trigger;
            ushort[] keys = trigger == Zones.Hold ? KeyNames.Parse(Zones.Get(zone).Detail) : Array.Empty<ushort>();
            if (keys.Length > 0)
            {
                Send(keys, up: false);
                Gestures.Log($"zone: {Zones.Get(zone).Name} (Hold) {Zones.Get(zone).Detail}");
            }
            s_down.Add(new Down(c.Id, zone, now, c.X, c.Y, trigger == Zones.Tap && !t.Button, keys));
        }
    }

    private static int At(float x, float y)
    {
        for (int i = 0; i < Zones.Count; i++)
        {
            Settings.Zone z = Zones.Get(i);
            if (x >= z.X && x <= z.X + z.W && y >= z.Y && y <= z.Y + z.H)
                return i;
        }
        return -1;
    }

    /// <summary>A finger just tapped a zone: Windows' tap-to-click for it, if one comes, isn't for the game. Once.</summary>
    public static bool TakeTapClick()
    {
        bool mine = s_tappedMs != 0 && Environment.TickCount64 - s_tappedMs <= ClickAfterMs;
        s_tappedMs = 0;
        return mine;
    }

    /// <summary>Another profile, other zones, or the agent ends: no key stays down.</summary>
    public static void Release()
    {
        foreach (Down d in s_down)
            if (d.Keys.Length > 0)
                Send(d.Keys, up: true);
        s_down.Clear();
        s_tappedMs = 0;
    }

    // sent from a thread of its own, as clicks are (FirmPress.Send): the input thread also answers the mouse hook
    private static readonly BlockingCollection<(ushort[] Keys, bool Up)> s_sends = new();
    private static Thread? s_sender;

    private static void Send(ushort[] keys, bool up)
    {
        if (s_sender is null)
        {
            s_sender = new Thread(() =>
            {
                foreach (var (k, u) in s_sends.GetConsumingEnumerable())
                    Keys.Hold(k, u);
            }) { IsBackground = true, Name = "CuttingBoard zone keys", Priority = ThreadPriority.Highest };
            s_sender.Start();
        }
        s_sends.Add((keys, up));
    }
}
