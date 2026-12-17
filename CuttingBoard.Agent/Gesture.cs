using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CuttingBoard.Agent;

/// <summary>
/// One go at a gesture: how many fingers, whether it started with a firm press, how long it took, and each finger's path
/// as <see cref="Points"/> points an even distance apart, in mm on the trackpad (160 × 114.9). Shared with the settings
/// app (which records) as a linked file; the agent compares what the fingers do with what was recorded.
/// </summary>
internal sealed record GestureTake(int Fingers, bool Firm, int Ms, (float X, float Y)[][] Paths)
{
    public const int Points = 24;
    public const float PadW = 160f, PadH = 114.9f;
    /// <summary>A path that stays within this many mm: the finger stood still (a tap).</summary>
    private const float StillMm = 6;

    /// <summary>The largest finger path's size, mm (its box's diagonal).</summary>
    public float Size
    {
        get
        {
            float size = 0;
            foreach (var p in Paths)
                size = Math.Max(size, Extent(p));
            return size;
        }
    }

    public bool Still => Size < StillMm;

    /// <summary>Moving this far, mm, starts a slide: fingers resting or shifting a little don't.</summary>
    private const float SlideMm = 8;

    /// <summary>Whether fingers that moved this far on average (mm) have started a slide along its axis.</summary>
    public static bool StartsSlide(float dx, float dy, bool upright)
    {
        var (along, across) = upright ? (MathF.Abs(dy), MathF.Abs(dx)) : (MathF.Abs(dx), MathF.Abs(dy));
        return along >= SlideMm && along > across * 1.5f;
    }

    /// <summary>Doing this starts a slide along that axis on the way.</summary>
    public bool StartsSlide(bool upright)
    {
        for (int k = 1; k < Points; k++)
        {
            var (dx, dy) = Moved(k);
            if (StartsSlide(dx, dy, upright))
                return true;
        }
        return false;
    }

    /// <summary>The fingers have turned this far round: a dial has started.</summary>
    private const float DialDegrees = 100;

    /// <summary>Doing this starts a dial on the way (<paramref name="path"/>: the fingers' middle, mm).</summary>
    public static bool StartsDial(IEnumerable<(float X, float Y)> path)
    {
        var meter = new TurnMeter();
        float turned = 0;
        foreach (var (x, y) in path)
            if (MathF.Abs(turned += meter.Add(x, y)) >= DialDegrees)
                return true;
        return false;
    }

    public bool StartsDial() => StartsDial(Middle());

    private IEnumerable<(float X, float Y)> Middle()
    {
        for (int k = 0; k < Points; k++)
            yield return Moved(k);
    }

    /// <summary>
    /// What a slide can make of it (user 2026-12-14): a straight swipe is a slider, a round shape (a circle, a C) a dial,
    /// anything else has no plain up and down (an L, a Z, fingers that part).
    /// </summary>
    public SlideKind Kind
    {
        get
        {
            float length = 0, turned = 0, all = 0, most = 0;
            var meter = new TurnMeter();
            (float X, float Y) last = (0, 0), end = Moved(Points - 1);
            foreach (var p in Middle())
            {
                length += Dist(last, p);
                last = p;
                float d = meter.Add(p.X, p.Y);
                turned += d;
                all += MathF.Abs(d);
                most = Math.Max(most, MathF.Abs(d));
            }
            if (length < 12)
                return SlideKind.None;
            if (MathF.Sqrt(end.X * end.X + end.Y * end.Y) >= 0.92f * length)
                return SlideKind.Straight;
            return MathF.Abs(turned) >= 140 && MathF.Abs(turned) >= 0.75f * all && most <= 75 && !meter.Reversed ? SlideKind.Round : SlideKind.None;
        }
    }

    /// <summary>How far the fingers are from where they started at a point of their paths, on average, mm.</summary>
    public (float X, float Y) Moved(int k)
    {
        float dx = 0, dy = 0;
        foreach (var p in Paths)
            (dx, dy) = (dx + (p[k].X - p[0].X) / Paths.Length, dy + (p[k].Y - p[0].Y) / Paths.Length);
        return (dx, dy);
    }

    private static float Extent(IReadOnlyList<(float X, float Y)> p)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        foreach (var (x, y) in p)
            (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
        return MathF.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
    }

    private static float Dist((float X, float Y) a, (float X, float Y) b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>The fingers' middle line, on its own middle, in parts of the take's size: as the shape is compared.</summary>
    private static (float X, float Y)[] Shape(GestureTake t)
    {
        var mid = new (float X, float Y)[Points];
        float size = Math.Max(t.Size, 0.1f);
        foreach (var p in t.Paths)
            for (int k = 0; k < Points; k++)
                mid[k] = (mid[k].X + p[Math.Min(k, p.Length - 1)].X / t.Paths.Length, mid[k].Y + p[Math.Min(k, p.Length - 1)].Y / t.Paths.Length);
        float cx = 0, cy = 0;
        foreach (var (x, y) in mid)
            (cx, cy) = (cx + x / Points, cy + y / Points);
        for (int k = 0; k < Points; k++)
            mid[k] = ((mid[k].X - cx) / size, (mid[k].Y - cy) / size);
        return mid;
    }

    /// <summary>
    /// The worst gap between two shapes, point against point, in parts of their size: the second largest, so one stray
    /// point is forgiven. An overshoot or a part drawn elsewhere shows here, where the average hides it (user 2026-12-17:
    /// a zigzag passed Strict).
    /// </summary>
    public static float Worst(GestureTake a, GestureTake b)
    {
        if (a.Still || b.Still)
            return 0;
        var (p, q) = (Shape(a), Shape(b));
        float first = 0, second = 0;
        for (int k = 0; k < Points; k++)
        {
            float d = Dist(p[k], q[k]);
            if (d > first)
                (first, second) = (d, first);
            else if (d > second)
                second = d;
        }
        return second;
    }

    /// <summary>How much longer <paramref name="b"/>'s line is than <paramref name="a"/>'s, both at the same size: a zigzag or a
    /// shaky line is longer (over 1), one smoother than yours shorter (under 1).</summary>
    public static float Wobble(GestureTake a, GestureTake b)
    {
        if (a.Still || b.Still)
            return 1;
        static float Length((float X, float Y)[] s)
        {
            float l = 0;
            for (int k = 1; k < s.Length; k++)
                l += Dist(s[k - 1], s[k]);
            return l;
        }
        return Length(Shape(b)) / Math.Max(Length(Shape(a)), 0.001f);
    }

    /// <summary>A finger's raw path as <see cref="Points"/> points an even distance apart (the speed drawn at doesn't count).</summary>
    public static (float X, float Y)[] Even(List<(float X, float Y)> raw)
    {
        var o = new (float X, float Y)[Points];
        float total = 0;
        for (int i = 1; i < raw.Count; i++)
            total += Dist(raw[i - 1], raw[i]);
        if (raw.Count < 2 || total < 0.01f)
        {
            Array.Fill(o, raw[0]);
            return o;
        }
        float step = total / (Points - 1), along = 0;
        int at = 1, n = 1;
        o[0] = raw[0];
        while (n < Points && at < raw.Count)
        {
            float d = Dist(raw[at - 1], raw[at]);
            if (along + d >= step * n && d > 0)
            {
                float f = (step * n - along) / d;
                o[n++] = (raw[at - 1].X + (raw[at].X - raw[at - 1].X) * f, raw[at - 1].Y + (raw[at].Y - raw[at - 1].Y) * f);
            }
            else
            {
                along += d;
                at++;
            }
        }
        while (n < Points)
            o[n++] = raw[^1];
        return o;
    }

    /// <summary>
    /// How different two takes are: 0 the same, about 0.1 the same gesture done again, 0.3 and over another one (null:
    /// can't be the same: other fingers, another start, one moves and one doesn't, far bigger or slower). Where on the
    /// trackpad it is drawn doesn't count, nor its size up to 2.5 times; which way it goes does. Fingers are paired the
    /// way that fits best, as they land in any order.
    /// </summary>
    /// <param name="hand">Where the fingers stand among each other counts (a built-in one: any hand).</param>
    public static float? Difference(GestureTake a, GestureTake b, bool hand = true)
    {
        if (a.Fingers != b.Fingers || a.Firm != b.Firm || a.Paths.Length != b.Paths.Length || a.Still != b.Still)
            return null;
        float sa = a.Size, sb = b.Size;
        if (!a.Still && (sa > sb * 2.5f || sb > sa * 2.5f))
            return null;
        if (a.Ms > b.Ms * 3 + 250 || b.Ms > a.Ms * 3 + 250)
            return null;
        int n = a.Paths.Length;
        var pa = Parts(a);
        var pb = Parts(b);
        var cost = new float[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                float move = 0;
                if (!a.Still)
                {
                    for (int k = 0; k < Points; k++)
                    {
                        var u = (pa[i].Path[k].X / sa, pa[i].Path[k].Y / sa);
                        move += Dist(u, (pb[j].Path[k].X / sb, pb[j].Path[k].Y / sb));
                    }
                    move /= Points;
                }
                // where the fingers stand among each other: a light part of it, hands differ a little each time
                cost[i, j] = move + (hand ? Dist(pa[i].Start, pb[j].Start) / (a.Still ? 60f : 150f) : 0);
            }
        return Best(cost, n, 0, 0) / n;
    }

    private static ((float X, float Y) Start, (float X, float Y)[] Path)[] Parts(GestureTake t)
    {
        var parts = new ((float X, float Y) Start, (float X, float Y)[] Path)[t.Paths.Length];
        float mx = 0, my = 0;
        foreach (var p in t.Paths)
            (mx, my) = (mx + p[0].X / t.Paths.Length, my + p[0].Y / t.Paths.Length);
        for (int i = 0; i < parts.Length; i++)
        {
            var p = t.Paths[i];
            float cx = 0, cy = 0;
            foreach (var (x, y) in p)
                (cx, cy) = (cx + x / Points, cy + y / Points);
            var q = new (float X, float Y)[Points];
            for (int k = 0; k < Points; k++)
                q[k] = (p[k].X - cx, p[k].Y - cy);
            parts[i] = ((p[0].X - mx, p[0].Y - my), q);
        }
        return parts;
    }

    /// <summary>The cheapest way to pair the fingers (up to five: at most 120 ways).</summary>
    private static float Best(float[,] cost, int n, int row, int used)
    {
        if (row == n)
            return 0;
        float best = float.MaxValue;
        for (int j = 0; j < n; j++)
            if ((used & (1 << j)) == 0)
                best = Math.Min(best, cost[row, j] + Best(cost, n, row + 1, used | 1 << j));
        return best;
    }

    // Fingers,Firm,Ms;x y x y …;x y …  (mm to a tenth, written as whole tenths)
    public string Format()
    {
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"{Fingers},{(Firm ? 1 : 0)},{Ms}");
        foreach (var p in Paths)
        {
            sb.Append(';');
            for (int k = 0; k < p.Length; k++)
                sb.Append(CultureInfo.InvariantCulture, $"{(k > 0 ? " " : "")}{MathF.Round(p[k].X * 10)} {MathF.Round(p[k].Y * 10)}");
        }
        return sb.ToString();
    }

    public static GestureTake? Parse(string text)
    {
        string[] parts = text.Split(';');
        string[] head = parts[0].Split(',');
        if (head.Length != 3 || !int.TryParse(head[0], out int fingers) || !int.TryParse(head[2], out int ms)
            || fingers is < 1 or > GestureCapture.MaxFingers || parts.Length != fingers + 1)
            return null;
        var paths = new (float X, float Y)[fingers][];
        for (int i = 0; i < fingers; i++)
        {
            string[] v = parts[i + 1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (v.Length != Points * 2)
                return null;
            paths[i] = new (float X, float Y)[Points];
            for (int k = 0; k < Points; k++)
            {
                if (!int.TryParse(v[2 * k], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int x)
                    || !int.TryParse(v[2 * k + 1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int y))
                    return null;
                paths[i][k] = (x / 10f, y / 10f);
            }
        }
        return new GestureTake(fingers, head[1] == "1", ms, paths);
    }
}

internal enum SlideKind { None, Straight, Round }

/// <summary>
/// How far a moving finger turns, wherever the middle of its circle is: the change of the way it goes, every 2.5 mm.
/// Clockwise is positive. Turning back on itself is no turn: the next ones then count the other way by themselves.
/// </summary>
internal struct TurnMeter
{
    private const float Step = 2.5f;
    private float _x, _y, _way;
    private bool _placed, _going;

    /// <summary>It went straight back once.</summary>
    public bool Reversed { get; private set; }

    /// <summary>Degrees turned since the last one.</summary>
    public float Add(float x, float y)
    {
        if (!_placed)
        {
            (_x, _y, _placed) = (x, y, true);
            return 0;
        }
        float dx = x - _x, dy = y - _y;
        if (dx * dx + dy * dy < Step * Step)
            return 0;
        float way = MathF.Atan2(dy, dx), turn = way - _way;   // y runs down, so clockwise grows
        (_x, _y, _way) = (x, y, way);
        if (!_going)
        {
            _going = true;
            return 0;
        }
        turn = MathF.IEEERemainder(turn, 2 * MathF.PI) * 180 / MathF.PI;
        if (MathF.Abs(turn) <= 120)
            return turn;
        Reversed = true;
        return 0;
    }
}

/// <summary>How a slide moves: how fast, whether its steps are felt, and how often (<paramref name="Every"/>: percent, for
/// playback seconds; 0: the usual). Kept as "Normal,1,10".</summary>
internal sealed record SlideTarget(string Speed, bool Taps, int Every = 0)
{
    public static readonly string[] Speeds = { "Slow", "Normal", "Fast" };

    /// <summary>A dial's full turn counts as this far, mm: half a turn is 25 % of the volume at Normal (user 2026-12-14).</summary>
    public const float MmPerTurn = 40;

    /// <summary>Playback: seconds for each mm. The trackpad's width is half a minute, two minutes or ten.</summary>
    public double SecondsPerMm => Speed switch { "Slow" => 30, "Fast" => 600, _ => 120 } / 160.0;

    /// <summary>Undo / redo: the fingers' way for one step, mm (a dial: 72, 45 or 27 degrees).</summary>
    public float UndoMm => Speed switch { "Slow" => 8, "Fast" => 3, _ => 5 };

    /// <summary>How often it can be felt: every so many percent, for playback seconds (user 2026-12-14).</summary>
    public static int[] Choices(string action) => action == Settings.PlaybackSlide ? new[] { 1, 5, 10, 30, 60 } : new[] { 1, 2, 5, 10, 15, 20, 25 };

    /// <summary>A tap back after this much, percent or seconds.</summary>
    public int EveryFor(string action) => Array.IndexOf(Choices(action), Every) >= 0 ? Every : action == Settings.PlaybackSlide ? 5 : 10;

    /// <summary>Volume: 50 steps from silent to full: 125, 80 or 50 mm of the trackpad's 115.</summary>
    public float StepMm => Speed switch { "Slow" => 2.5f, "Fast" => 1f, _ => 1.6f };

    public static SlideTarget Parse(string text)
    {
        string[] p = text.Split(',');
        return new SlideTarget(Array.IndexOf(Speeds, p[0]) >= 0 ? p[0] : "Normal", p.Length < 2 || p[1] != "0", p.Length > 2 && int.TryParse(p[2], out int every) ? every : 0);
    }

    public string Format() => $"{Speed},{(Taps ? 1 : 0)},{Every}";
}

/// <summary>A recorded gesture: its name, what it runs (Shortcut: the action's detail, the keys, app or command, kept
/// escaped so a | in a command is safe), how closely it must match, and the takes it was recorded with.</summary>
internal sealed record Gesture(string Name, string Action, string Shortcut, bool On, string Match, GestureTake[] Takes)
{
    public static readonly string[] Matches = { "Loose", "Normal", "Strict" };

    public int Fingers => Takes[0].Fingers;
    public bool Firm => Takes[0].Firm;

    /// <summary>Built in (the Swipes tab's five fingers): any hand, only the fingers' way counts.</summary>
    public bool AnyHand { get; init; }

    /// <summary>
    /// Five fingers as set on the Swipes tab (user 2026-12-14, as Windows' own swipes): a tap and four swipes, each its
    /// own action, or a slide over both ways of a direction. Made as gestures with takes of their own, so they run as
    /// the recorded ones do.
    /// </summary>
    public static IEnumerable<Gesture> FiveFingers()
    {
        var (tap, up, down, left, right) = (Settings.Five("Tap"), Settings.Five("Up"), Settings.Five("Down"), Settings.Five("Left"), Settings.Five("Right"));
        Gesture Make(string way, (string Action, string Detail) a, float dx, float dy) =>
            new($"5 fingers {way.ToLowerInvariant()}", a.Action, a.Detail, true, "Loose", new[] { Swipe(dx, dy, 0.7f, 220), Swipe(dx, dy, 1, 320), Swipe(dx, dy, 1.4f, 450) }) { AnyHand = true };
        if (tap.Action.Length > 0 && !Settings.IsSlide(tap.Action))
            yield return Make("Tap", tap, 0, 0);
        foreach (var (one, two, oneName, twoName, x, y) in new[] { (up, down, "Up", "Down", 0f, -40f), (right, left, "Right", "Left", 40f, 0f) })
        {
            if (Settings.IsSlide(one.Action) || Settings.IsSlide(two.Action))
                yield return Make(oneName, Settings.IsSlide(one.Action) ? one : two, x, y);   // both ways: up or right is louder, on
            else
            {
                if (one.Action.Length > 0)
                    yield return Make(oneName, one, x, y);
                if (two.Action.Length > 0 && !Settings.IsSlide(two.Action))
                    yield return Make(twoName, two, -x, -y);
            }
        }
    }

    /// <summary>A five-finger take: a hand that goes (dx, dy) mm times <paramref name="far"/>; none: a tap.</summary>
    private static GestureTake Swipe(float dx, float dy, float far, int ms)
    {
        (float X, float Y)[] hand = { (50, 72), (64, 52), (80, 46), (96, 52), (112, 66) };
        var paths = new (float X, float Y)[5][];
        for (int f = 0; f < 5; f++)
        {
            paths[f] = new (float X, float Y)[GestureTake.Points];
            for (int k = 0; k < GestureTake.Points; k++)
            {
                float t = k / (GestureTake.Points - 1f);
                paths[f][k] = (hand[f].X + dx * far * t, hand[f].Y + dy * far * t);
            }
        }
        return new GestureTake(5, false, dx == 0 && dy == 0 ? 120 : ms, paths);
    }

    /// <summary>Its action follows the fingers as they move (Slide): only their number, the start and the way count.</summary>
    public bool Slides => Settings.IsSlide(Action) && Kind != SlideKind.None;

    /// <summary>What most of its takes are.</summary>
    public SlideKind Kind => KindOf(Takes);

    public static SlideKind KindOf(IReadOnlyCollection<GestureTake> takes)
    {
        int straight = 0, round = 0;
        foreach (GestureTake t in takes)
            (straight, round) = (straight + (t.Kind == SlideKind.Straight ? 1 : 0), round + (t.Kind == SlideKind.Round ? 1 : 0));
        return straight * 2 > takes.Count ? SlideKind.Straight : round * 2 > takes.Count ? SlideKind.Round : SlideKind.None;
    }

    /// <summary>It slides up and down (else left and right): the way the first take went.</summary>
    public bool SlidesUpright
    {
        get
        {
            var (dx, dy) = Takes[0].Moved(GestureTake.Points - 1);
            return MathF.Abs(dy) >= MathF.Abs(dx);
        }
    }

    /// <summary>Doing this take would start this slide, so another gesture done that way never runs.</summary>
    public bool SlideTakes(GestureTake t) => Slides && t.Fingers == Fingers && t.Firm == Firm && (Kind == SlideKind.Round ? t.StartsDial() : t.StartsSlide(SlidesUpright));

    /// <summary>The average gap allowed at Normal: wider when the takes differ more among themselves.</summary>
    private float Base
    {
        get
        {
            float spread = 0;
            for (int i = 0; i < Takes.Length; i++)
                for (int j = i + 1; j < Takes.Length; j++)
                    spread = Math.Max(spread, GestureTake.Difference(Takes[i], Takes[j]) ?? 0);
            return Math.Clamp(0.08f + spread, 0.13f, 0.22f);
        }
    }

    /// <summary>How different on average a go may be and still be this gesture. Strict doesn't widen with loose takes
    /// beyond 0.16 (user 2026-12-17).</summary>
    public float Limit => Match switch { "Loose" => Base * 1.35f, "Strict" => 0.7f * Math.Min(Base, 0.16f), _ => Base };

    /// <summary>The worst gap allowed (null: Loose, not looked at).</summary>
    public float? WorstLimit => Match switch { "Normal" => 2.5f * Base, "Strict" => 2f * Limit, _ => null };

    /// <summary>How much longer or shorter the line may be than yours (null: Loose, not looked at).</summary>
    public float? WobbleLimit => Match switch { "Normal" => 1.4f, "Strict" => 1.25f, _ => null };

    /// <summary>A go against the nearest take: its average gap, its worst gap, and how much longer its line is.</summary>
    public readonly record struct Fit(float Average, float Worst, float Wobble);

    /// <summary>A go measured against the nearest take; null when it can't be this gesture.</summary>
    public Fit? Measure(GestureTake go)
    {
        GestureTake? near = null;
        float best = 0;
        foreach (GestureTake t in Takes)
            if (GestureTake.Difference(t, go, !AnyHand) is float d && (near is null || d < best))
                (near, best) = (t, d);
        return near is null ? null : new Fit(best, GestureTake.Worst(near, go), GestureTake.Wobble(near, go));
    }

    /// <summary>Close enough at this gesture's level: on average, at its worst, and in how its line goes.</summary>
    public bool Accepts(Fit f) =>
        f.Average <= Limit
        && (WorstLimit is not float w || f.Worst <= w)
        && (WobbleLimit is not float x || (f.Wobble <= x && f.Wobble >= 1 / x));

    /// <summary>How different a go is from the nearest take; null when it can't be this gesture.</summary>
    public float? Difference(GestureTake go)
    {
        float? best = null;
        foreach (GestureTake t in Takes)
            if (GestureTake.Difference(t, go, !AnyHand) is float d && (best is null || d < best))
                best = d;
        return best;
    }

    /// <summary>The gesture a go is: of those it fits, the one it fits best (for its own limit); null for none.
    /// <paramref name="anyStart"/>: how it started doesn't count (Firm Press, then Draw: drawn after the press).</summary>
    public static Gesture? Find(IEnumerable<Gesture> all, GestureTake go, bool anyStart = false)
    {
        Gesture? best = null;
        float bestShare = 1;
        foreach (Gesture g in all)
            if (g.Measure(anyStart ? go with { Firm = g.Firm } : go) is Fit f && g.Accepts(f) && f.Average / g.Limit is var share && share <= bestShare)
                (best, bestShare) = (g, share);
        return best;
    }

    // Gesture=Name|Action|Shortcut|On|Match|take/take/take
    public static Gesture? Parse(string line)
    {
        string[] p = line.Split('|');
        if (p.Length != 6)
            return null;
        var takes = new List<GestureTake>();
        foreach (string t in p[5].Split('/'))
        {
            if (GestureTake.Parse(t) is not GestureTake take)
                return null;
            takes.Add(take);
        }
        var (action, detail) = Settings.Upgraded(p[1], Uri.UnescapeDataString(p[2]));
        return new Gesture(p[0], action, detail, p[3] == "1", Array.IndexOf(Matches, p[4]) >= 0 ? p[4] : "Normal", takes.ToArray());
    }

    public string Format() =>
        $"{Clean(Name)}|{Clean(Action)}|{Uri.EscapeDataString(Shortcut)}|{(On ? 1 : 0)}|{Match}|{string.Join('/', Array.ConvertAll(Takes, t => t.Format()))}";

    private static string Clean(string s) => s.Replace("|", "").Replace("\r", "").Replace("\n", "").Trim();
}

/// <summary>
/// Follows the fingers from touching down to lifting and makes a <see cref="GestureTake"/> of it. It starts over when
/// another finger joins early on (they never land at the very same moment) and when the press turns firm before the
/// fingers moved; the path ends as soon as the first of its fingers lifts, as they never lift together either.
/// </summary>
internal sealed class GestureCapture
{
    public const int MaxFingers = 5;
    private const float EarlyMm = 8;     // moved less than this: not under way yet
    private const int TooLongMs = 5000;
    private const float RestMm = 1.2f;   // a finger going no further than this rests
    // a finger missing from a frame or two (the trackpad flags it a palm a moment, or gives it a new id) doesn't end the
    // shape: it may be gone this long, and a new id this near where it was is taken as the same finger (user 2026-12-17:
    // with more fingers one sometimes lost track while drawing)
    private const int GraceMs = 80;
    private const float AdoptMm = 12;
    private readonly long[] _missAt = new long[MaxFingers];

    private readonly int[] _ids = new int[MaxFingers];
    private readonly List<(float X, float Y)>[] _paths = new List<(float X, float Y)>[MaxFingers];
    private int _count;
    private bool _ended;
    private long _start, _last, _movedAt;
    private readonly (float X, float Y)[] _rest = new (float X, float Y)[MaxFingers];

    /// <summary>The first of its fingers has lifted: nothing more is added.</summary>
    public bool Ended => _ended;
    /// <summary>How long no finger has moved, ms.</summary>
    public int RestMs => (int)(_last - _movedAt);

    public GestureCapture()
    {
        for (int i = 0; i < MaxFingers; i++)
            _paths[i] = new List<(float X, float Y)>(256);
    }

    public int Fingers => _count;
    public bool Firm { get; private set; }
    /// <summary>Fingers are on the trackpad (or were at the last frame).</summary>
    public bool Active => _count > 0;
    /// <summary>When the last frame with a finger came.</summary>
    public long LastMs => _last;

    public IReadOnlyList<(float X, float Y)> Path(int finger) => _paths[finger];

    public void Reset()
    {
        _count = 0;
        Firm = _ended = false;
    }

    /// <summary>A frame with at least one finger (no palms), in fractions of the surface; <paramref name="firm"/>: pressed firmly.</summary>
    public void Frame(ReadOnlySpan<(int Id, float X, float Y)> now, bool firm, long ms)
    {
        if (now.Length == 0)
            return;
        _last = ms;
        if (_ended)
            return;
        bool starts = _count == 0 || (firm && !Firm && Moved() < EarlyMm) || (now.Length > _count && _count < MaxFingers && Moved() < EarlyMm);
        if (starts)
        {
            Firm |= firm;
            _count = Math.Min(now.Length, MaxFingers);
            _start = _movedAt = ms;
            for (int i = 0; i < _count; i++)
            {
                _ids[i] = now[i].Id;
                _paths[i].Clear();
                _rest[i] = (float.MinValue, 0);
                _missAt[i] = 0;
            }
        }
        // an id not followed, near where a followed finger went missing: the same finger, given a new id
        foreach (var (id, x, y) in now)
        {
            if (Tracks(id))
                continue;
            (float X, float Y) at = (x * GestureTake.PadW, y * GestureTake.PadH);
            int best = -1;
            float bestD = AdoptMm;
            for (int i = 0; i < _count; i++)
            {
                bool present = false;
                foreach (var c in now)
                    present |= c.Id == _ids[i];
                if (present || _paths[i].Count == 0)
                    continue;
                var (lx, ly) = _paths[i][^1];
                float d = MathF.Sqrt((at.X - lx) * (at.X - lx) + (at.Y - ly) * (at.Y - ly));
                if (d <= bestD)
                    (best, bestD) = (i, d);
            }
            if (best >= 0)
                _ids[best] = id;
        }
        for (int i = 0; i < _count; i++)
        {
            bool there = false;
            foreach (var (id, x, y) in now)
                if (id == _ids[i])
                {
                    (float X, float Y) at = (x * GestureTake.PadW, y * GestureTake.PadH);
                    _paths[i].Add(at);
                    if (MathF.Abs(at.X - _rest[i].X) > RestMm || MathF.Abs(at.Y - _rest[i].Y) > RestMm)
                        (_rest[i], _movedAt) = (at, ms);
                    there = true;
                    break;
                }
            if (there)
                _missAt[i] = 0;
            else
            {
                if (_missAt[i] == 0)
                    _missAt[i] = ms;
                if (ms - _missAt[i] <= GraceMs)
                    continue;   // a moment's gap: still drawing
                _ended = true;
                _last = ms;
                _end = ms;
                return;
            }
        }
        _end = ms;
        if (ms - _start > TooLongMs)
            _ended = true;
    }

    private long _end;

    /// <summary>This contact is one of the fingers followed: kept even when the trackpad calls it a palm a moment.</summary>
    public bool Tracks(int id)
    {
        for (int i = 0; i < _count; i++)
            if (_ids[i] == id)
                return true;
        return false;
    }

    private float Moved()
    {
        float most = 0;
        for (int i = 0; i < _count; i++)
            if (_paths[i].Count > 0)
            {
                var (x0, y0) = _paths[i][0];
                var (x, y) = _paths[i][^1];
                most = Math.Max(most, MathF.Sqrt((x - x0) * (x - x0) + (y - y0) * (y - y0)));
            }
        return most;
    }

    /// <summary>All fingers lifted: what they did (null: nothing, or far too long), and ready for the next.</summary>
    public GestureTake? Finish()
    {
        GestureTake? take = SoFar();
        Reset();
        return take;
    }

    /// <summary>What the fingers have done until now; null: nothing, or far too long.</summary>
    public GestureTake? SoFar()
    {
        GestureTake? take = null;
        long ms = _end - _start;
        if (_count > 0 && ms <= TooLongMs)
        {
            var paths = new (float X, float Y)[_count][];
            for (int i = 0; i < _count; i++)
                paths[i] = GestureTake.Even(_paths[i]);
            take = new GestureTake(_count, Firm, (int)ms, paths);
        }
        return take;
    }
}
