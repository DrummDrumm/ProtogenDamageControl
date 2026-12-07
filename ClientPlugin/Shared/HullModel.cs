using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ProtogenHullView;

// The damage view: a silhouette of the ship you fly with its damaged areas lit, and a damage-control log.
// Everything here is plain data (no game types), so the editor and the offline tests use it too. The plugin side
// (ClientPlugin\HullMonitor.cs) reads the grid on your PC and hands HullTracker a snapshot; nothing runs on the server.

/// <summary>A cell's state, worst last: a cell shows the worst block projected onto it.</summary>
public enum HullState : byte { Empty = 0, Hull = 1, Damaged = 2, Offline = 3, Missing = 4 }

/// <summary>What kind of block, for the damage list. Lower = listed first.</summary>
public enum HullKind { Drive, Tank, Power, Control, Gyro, Rcs, Weapon, Connector, Tool, Other, Armor }

/// <summary>One block as read on your PC. Positions are the grid's own cells (Min and Max), so a baseline doesn't depend on the cockpit.</summary>
public sealed class HullBlock
{
    /// <summary>Stable key: the block's lowest cell in grid coordinates, "x,y,z".</summary>
    public string Key = "";
    public string Name = "";
    public HullKind Kind = HullKind.Armor;
    public int X0, Y0, Z0, X1, Y1, Z1;
    /// <summary>Integrity 0..1 (1 = full).</summary>
    public float Integrity = 1f;
    /// <summary>A terminal block that has stopped working because of damage.</summary>
    public bool Offline;
    /// <summary>The block's build-menu picture ("Block:" + its texture path), blank when unknown. For the status board.</summary>
    public string Icon = "";

    public HullState State => Offline ? HullState.Offline : Integrity < 0.999f ? HullState.Damaged : HullState.Hull;
    public bool IsSystem => Kind != HullKind.Armor;

    public HullBlock Copy() => (HullBlock)MemberwiseClone();
}

/// <summary>The blocks the ship should have: captured automatically, grown as you build, so lost blocks show as missing.</summary>
public sealed class HullBaseline
{
    public string GridName = "";
    public readonly Dictionary<string, HullBlock> Blocks = new Dictionary<string, HullBlock>();
    public bool Changed;

    public static HullBaseline Capture(string gridName, IEnumerable<HullBlock> blocks)
    {
        var b = new HullBaseline { GridName = gridName ?? "", Changed = true };
        foreach (var x in blocks) b.Blocks[x.Key] = Plain(x);
        return b;
    }

    /// <summary>Adds blocks the baseline doesn't have yet (new building), once they're complete. Returns how many.</summary>
    public int Grow(IEnumerable<HullBlock> blocks)
    {
        int n = 0;
        foreach (var x in blocks)
            if (!Blocks.ContainsKey(x.Key) && x.State == HullState.Hull) { Blocks[x.Key] = Plain(x); n++; }
        if (n > 0) Changed = true;
        return n;
    }

    private static HullBlock Plain(HullBlock x) { var c = x.Copy(); c.Integrity = 1; c.Offline = false; return c; }

    // file: first line "#HULL1|grid name", then one block per line: key|kind|r0 u0 f0 r1 u1 f1|name
    public string Save()
    {
        var sb = new StringBuilder("#HULL1|").Append(GridName.Replace('\n', ' ')).Append('\n');
        foreach (var x in Blocks.Values)
            sb.Append(x.Key).Append('|').Append((int)x.Kind).Append('|')
              .Append(x.X0).Append(' ').Append(x.Y0).Append(' ').Append(x.Z0).Append(' ')
              .Append(x.X1).Append(' ').Append(x.Y1).Append(' ').Append(x.Z1).Append('|')
              .Append(x.Name.Replace('|', '/').Replace('\n', ' ')).Append('\n');
        return sb.ToString();
    }

    public static HullBaseline Load(string text)
    {
        if (string.IsNullOrEmpty(text) || !text.StartsWith("#HULL1|", StringComparison.Ordinal)) return null;
        var lines = text.Split('\n');
        var b = new HullBaseline { GridName = lines[0].Substring(7).Trim() };
        for (int i = 1; i < lines.Length; i++)
        {
            var p = lines[i].TrimEnd('\r').Split('|');
            if (p.Length < 4) continue;
            var n = p[2].Split(' ');
            if (n.Length < 6 || !int.TryParse(p[1], out int kind)) continue;
            var v = new int[6];
            bool ok = true;
            for (int k = 0; k < 6; k++) ok &= int.TryParse(n[k], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[k]);
            if (!ok) continue;
            b.Blocks[p[0]] = new HullBlock
            {
                Key = p[0], Kind = (HullKind)kind, Name = p[3],
                X0 = v[0], Y0 = v[1], Z0 = v[2], X1 = v[3], Y1 = v[4], Z1 = v[5]
            };
        }
        return b;
    }

    /// <summary>Share of this baseline's blocks found in a grid (to recognise a ship whose id changed, e.g. after a sector move).</summary>
    public double Match(ICollection<string> presentKeys)
    {
        if (Blocks.Count == 0) return 0;
        int hit = 0;
        foreach (var k in Blocks.Keys) if (presentKeys.Contains(k)) hit++;
        return hit / (double)Blocks.Count;
    }
}

/// <summary>
/// The cockpit's directions in grid cells (each a unit vector along one grid axis). The views are drawn from these, so
/// "top" and "nose" are the way you sit. The default is the game's own: forward = -Z, up = +Y.
/// </summary>
public sealed class HullAxes
{
    public readonly int[] Right = { 1, 0, 0 }, Up = { 0, 1, 0 }, Forward = { 0, 0, -1 };

    public static HullAxes From(int[] forward, int[] up)
    {
        var a = new HullAxes();
        Array.Copy(forward, a.Forward, 3);
        Array.Copy(up, a.Up, 3);
        // right = forward x up (the game is right-handed: -Z x +Y = +X)
        a.Right[0] = forward[1] * up[2] - forward[2] * up[1];
        a.Right[1] = forward[2] * up[0] - forward[0] * up[2];
        a.Right[2] = forward[0] * up[1] - forward[1] * up[0];
        return a;
    }

    /// <summary>A block's extent along a direction.</summary>
    public static void Span(HullBlock b, int[] axis, out int lo, out int hi)
    {
        int a0 = axis[0] * b.X0 + axis[1] * b.Y0 + axis[2] * b.Z0;
        int a1 = axis[0] * b.X1 + axis[1] * b.Y1 + axis[2] * b.Z1;
        lo = Math.Min(a0, a1); hi = Math.Max(a0, a1);
    }

    public int Stamp => (Forward[0] + 2) + (Forward[1] + 2) * 5 + (Forward[2] + 2) * 25 + ((Up[0] + 2) + (Up[1] + 2) * 5 + (Up[2] + 2) * 25) * 125;
}

/// <summary>
/// The ship as coarse 3D cells (voxels), centred on the middle of the ship, in ship axes (right, up, forward). The Hull
/// panel turns it around the ship's vertical axis through that centre. Hull cells inside the ship are dropped (they
/// can't be seen); damaged, offline and lost cells are all kept, because the panel shows damage through the hull.
/// </summary>
public sealed class HullView
{
    /// <summary>Most cells along the ship's longest side; bigger ships are scaled down.</summary>
    public const int MaxCells = 80;
    public float[] R = new float[0], U = new float[0], F = new float[0];
    public HullState[] State = new HullState[0];
    /// <summary>Which of the voxel's six faces are open to space (bits: -R, +R, -U, +U, -F, +F), for lighting. Empty = unknown.</summary>
    public byte[] Faces = new byte[0];
    /// <summary>Grid cells per voxel.</summary>
    public int Scale = 1;
    /// <summary>Farthest voxel from the spin axis, and the half height, in voxels (to fit the turning ship in the panel).</summary>
    public float Radius, HalfHeight;
    /// <summary>Changes whenever the shape or damage changes.</summary>
    public int Stamp;
    /// <summary>The turn angle to draw at, radians. The plugin advances it; it isn't part of Stamp.</summary>
    public float Yaw = 0.7f;
    public int Count => State.Length;
    public bool IsEmpty => State.Length == 0;

    public static HullView Build(IEnumerable<HullBlock> present, IEnumerable<HullBlock> missing, HullAxes axes = null)
    {
        axes = axes ?? new HullAxes();
        var all = new List<(int r0, int r1, int u0, int u1, int f0, int f1, HullState st)>();
        foreach (var (b, st) in present.Select(b => (b, b.State)).Concat(missing.Select(b => (b, HullState.Missing))))
        {
            HullAxes.Span(b, axes.Right, out int r0, out int r1);
            HullAxes.Span(b, axes.Up, out int u0, out int u1);
            HullAxes.Span(b, axes.Forward, out int f0, out int f1);
            all.Add((r0, r1, u0, u1, f0, f1, st));
        }
        var v = new HullView();
        if (all.Count == 0) return v;
        int R0 = all.Min(a => a.r0), R1 = all.Max(a => a.r1);
        int U0 = all.Min(a => a.u0), U1 = all.Max(a => a.u1);
        int F0 = all.Min(a => a.f0), F1 = all.Max(a => a.f1);
        int er = R1 - R0 + 1, eu = U1 - U0 + 1, ef = F1 - F0 + 1;
        int s = Math.Max(1, (int)Math.Ceiling(Math.Max(ef, Math.Max(er, eu)) / (double)MaxCells));
        int nr = (er + s - 1) / s, nu = (eu + s - 1) / s, nf = (ef + s - 1) / s;
        var cells = new HullState[nr * nu * nf];
        foreach (var a in all)
            for (int x = (a.r0 - R0) / s; x <= (a.r1 - R0) / s; x++)
                for (int y = (a.u0 - U0) / s; y <= (a.u1 - U0) / s; y++)
                    for (int z = (a.f0 - F0) / s; z <= (a.f1 - F0) / s; z++)
                    {
                        int i = (z * nu + y) * nr + x;
                        if (a.st > cells[i]) cells[i] = a.st;
                    }

        // the centre the ship turns around: the middle of its bounding box
        float cr = (nr - 1) / 2f, cu = (nu - 1) / 2f, cf = (nf - 1) / 2f;
        var lr = new List<float>(); var lu = new List<float>(); var lf = new List<float>(); var ls = new List<HullState>(); var lx = new List<byte>();
        HullState At(int x, int y, int z) => x < 0 || y < 0 || z < 0 || x >= nr || y >= nu || z >= nf ? HullState.Empty : cells[(z * nu + y) * nr + x];
        int hash = 17;
        for (int z = 0; z < nf; z++)
            for (int y = 0; y < nu; y++)
                for (int x = 0; x < nr; x++)
                {
                    var st = cells[(z * nu + y) * nr + x];
                    if (st == HullState.Empty) continue;
                    if (st == HullState.Hull &&
                        At(x - 1, y, z) != 0 && At(x + 1, y, z) != 0 && At(x, y - 1, z) != 0 &&
                        At(x, y + 1, z) != 0 && At(x, y, z - 1) != 0 && At(x, y, z + 1) != 0) continue;   // hidden inside
                    lr.Add(x - cr); lu.Add(y - cu); lf.Add(z - cf); ls.Add(st);
                    lx.Add((byte)((At(x - 1, y, z) == 0 ? 1 : 0) | (At(x + 1, y, z) == 0 ? 2 : 0) | (At(x, y - 1, z) == 0 ? 4 : 0) |
                                  (At(x, y + 1, z) == 0 ? 8 : 0) | (At(x, y, z - 1) == 0 ? 16 : 0) | (At(x, y, z + 1) == 0 ? 32 : 0)));
                    unchecked { hash = hash * 31 + ((z * nu + y) * nr + x) * 5 + (int)st; }
                }
        v.R = lr.ToArray(); v.U = lu.ToArray(); v.F = lf.ToArray(); v.State = ls.ToArray(); v.Faces = lx.ToArray();
        v.Scale = s;
        v.Radius = 0.5f; v.HalfHeight = 0.5f;
        for (int i = 0; i < v.Count; i++)
        {
            v.Radius = Math.Max(v.Radius, (float)Math.Sqrt(v.R[i] * v.R[i] + v.F[i] * v.F[i]) + 0.7f);
            v.HalfHeight = Math.Max(v.HalfHeight, Math.Abs(v.U[i]) + 0.7f);
        }
        unchecked { v.Stamp = (hash * 31 + nr * 1009 + nu * 101 + nf) * 31 + axes.Stamp; }
        return v;
    }
}

/// <summary>One line of the damage-control log.</summary>
public sealed class HullEvent
{
    public string Time = "";
    public string Name = "";
    /// <summary>The block's key (blank for the armour lines), so a renamed block's lines follow its name.</summary>
    public string Key = "";
    public HullState State;
    /// <summary>"HIT 62%", "OFFLINE", "LOST", "REPAIRED", "REBUILT".</summary>
    public string What = "";
    public bool Good;
    public int Count = 1;
}

/// <summary>Turns snapshots of the ship into the silhouette, the worst-damage list and the log.</summary>
public sealed class HullTracker
{
    public const string FeedId = "HULL";
    public const string ViewKey = "hull.view", LogKey = "hull.log", StatusKey = "hull.status";
    public const int LogKeep = 30, LogShow = 6, WorstShow = 4;

    public HullBaseline Baseline;
    public HullView View = new HullView();
    public readonly List<HullEvent> Log = new List<HullEvent>();
    public readonly List<HullBlock> Present = new List<HullBlock>();
    public readonly List<HullBlock> Missing = new List<HullBlock>();
    public int Damaged, Offline, Lost, ArmorHit, ArmorLost;
    /// <summary>Goes up when anything shown changed.</summary>
    public int Version;
    /// <summary>Goes up with every reading that found new damage (a block hit, knocked offline or lost).</summary>
    public int Hits;
    private Dictionary<string, HullState> last;
    private int axesStamp = -1;

    /// <summary>
    /// Takes a fresh reading. The first one only sets the starting point (no log lines for damage you already had).
    /// Returns true when something shown changed.
    /// </summary>
    public bool Update(string gridName, List<HullBlock> blocks, string clock, HullAxes axes = null)
    {
        axes = axes ?? new HullAxes();
        if (Baseline == null) Baseline = HullBaseline.Capture(gridName, blocks);
        else Baseline.Grow(blocks);

        var keys = new HashSet<string>(blocks.Select(b => b.Key));
        var missing = Baseline.Blocks.Values.Where(b => !keys.Contains(b.Key)).ToList();
        var now = new Dictionary<string, HullState>(blocks.Count + missing.Count);
        foreach (var b in blocks) now[b.Key] = b.State;
        foreach (var b in missing) now[b.Key] = HullState.Missing;

        bool changed = last == null || now.Count != last.Count || now.Any(kv => !last.TryGetValue(kv.Key, out var s) || s != kv.Value);
        if (last != null && changed) LogChanges(now, blocks, missing, clock);
        last = now;

        Present.Clear(); Present.AddRange(blocks);
        Missing.Clear(); Missing.AddRange(missing);
        Damaged = blocks.Count(b => b.IsSystem && b.State == HullState.Damaged);
        Offline = blocks.Count(b => b.State == HullState.Offline);
        Lost = missing.Count(b => b.IsSystem);
        ArmorHit = blocks.Count(b => !b.IsSystem && b.State != HullState.Hull);
        ArmorLost = missing.Count(b => !b.IsSystem);
        if (!changed && axes.Stamp == axesStamp) return false;
        axesStamp = axes.Stamp;
        View = HullView.Build(blocks, missing, axes);
        Version++;
        return true;
    }

    /// <summary>Starts again from the ship as it is now: nothing counts as missing.</summary>
    public void Reset(string gridName, List<HullBlock> blocks)
    {
        Baseline = HullBaseline.Capture(gridName, blocks);
        last = null;
        Log.Clear();
    }

    private void LogChanges(Dictionary<string, HullState> now, List<HullBlock> blocks, List<HullBlock> missing, string clock)
    {
        var byKey = blocks.Concat(missing).GroupBy(b => b.Key).ToDictionary(g => g.Key, g => g.First());
        int armorHit = 0, armorLost = 0, armorFixed = 0;
        bool hit = false;
        foreach (var kv in now)
        {
            last.TryGetValue(kv.Key, out var was);   // Empty when it's new
            var s = kv.Value;
            if (s == was) continue;
            var b = byKey[kv.Key];
            if (was != HullState.Empty && s > was) hit = true;
            if (!b.IsSystem)
            {
                if (s == HullState.Missing) armorLost++;
                else if (s > was && was != HullState.Empty) armorHit++;
                else if (s == HullState.Hull && was > HullState.Hull) armorFixed++;
                continue;
            }
            if (was == HullState.Empty) continue;   // newly built
            string what; bool good = false;
            if (s == HullState.Missing) what = "LOST";
            else if (s == HullState.Offline) what = "OFFLINE";
            else if (s == HullState.Damaged) { what = was > s ? "PARTLY FIXED " : "HIT "; what += Pct(b.Integrity); good = was > s; }
            else { what = was == HullState.Missing ? "REBUILT" : "REPAIRED"; good = true; }
            Add(new HullEvent { Time = clock, Name = b.Name, Key = b.Key, State = s, What = what, Good = good });
        }
        // armour is summed into one line per reading, or it would flood the log
        if (armorLost > 0) Add(new HullEvent { Time = clock, Name = "Armour", State = HullState.Missing, What = armorLost + " LOST", Count = armorLost });
        if (armorHit > 0) Add(new HullEvent { Time = clock, Name = "Armour", State = HullState.Damaged, What = armorHit + " HIT", Count = armorHit });
        if (armorFixed > 0) Add(new HullEvent { Time = clock, Name = "Armour", State = HullState.Hull, What = armorFixed + " REPAIRED", Good = true, Count = armorFixed });
        if (hit) Hits++;
    }

    /// <summary>A block was renamed: its log lines take the new name.</summary>
    public void Renamed(string key, string name)
    {
        if (string.IsNullOrEmpty(key)) return;
        foreach (var e in Log) if (e.Key == key) e.Name = name;
    }

    private void Add(HullEvent e)
    {
        // the same block hit again within the newest lines updates its line instead of adding another
        var same = Log.Take(3).FirstOrDefault(x => x.Name == e.Name && x.Good == e.Good && x.State == e.State && e.Name != "Armour");
        if (same != null) { same.What = e.What; same.Time = e.Time; return; }
        Log.Insert(0, e);
        if (Log.Count > LogKeep) Log.RemoveAt(Log.Count - 1);
    }

    private static string Pct(float f) => Math.Max(0, Math.Min(99, (int)Math.Floor(f * 100))) + "%";

    /// <summary>The systems worst off: lost, then offline, then most damaged; drives, tanks and power before the rest.</summary>
    public List<(HullBlock Block, HullState State)> Worst(int max)
    {
        return Missing.Where(b => b.IsSystem).Select(b => (b, HullState.Missing))
            .Concat(Present.Where(b => b.IsSystem && b.State != HullState.Hull).Select(b => (b, b.State)))
            .OrderByDescending(x => x.Item2).ThenBy(x => x.b.Kind).ThenBy(x => x.b.Integrity)
            .Take(max).ToList();
    }

    public int Faults => Damaged + Offline + Lost;

    /// <summary>
    /// The status board: one icon for each critical system the ship has (was built with). Level 0 = all good, 1 = some
    /// damage but everything still works, 2 = a block lost, broken or under half integrity, 3 = none left working.
    /// </summary>
    public List<HudItem> Systems()
    {
        var list = new List<HudItem>();
        void Add(string label, string brief, string icon, Func<HullBlock, bool> pick, bool armour = false)
        {
            var here = Present.Where(pick).ToList();
            var lostOnes = Missing.Where(pick).ToList();
            int gone = lostOnes.Count, total = here.Count + gone, level, working;
            if (total == 0) return;
            string count;
            if (armour)
            {
                working = here.Count(b => b.State == HullState.Hull);
                level = here.Count == 0 ? 3 : working < total * 0.75f ? 2 : working < total ? 1 : 0;
                count = (int)Math.Floor(100.0 * working / total) + "%";
            }
            else
            {
                working = here.Count(b => !b.Offline);
                bool major = gone > 0 || working < here.Count || here.Any(b => b.Integrity < 0.5f);
                level = working == 0 ? 3 : major ? 2 : here.Any(b => b.Integrity < 0.999f) ? 1 : 0;
                count = working + "/" + total;
            }
            // the commonest picture among the system's blocks stands for it
            string pic = here.Concat(lostOnes).Where(b => !string.IsNullOrEmpty(b.Icon)).GroupBy(b => b.Icon)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).FirstOrDefault() ?? "";
            list.Add(new HudItem { Kind = ItemKind.Status, Label = label, Sub = brief, Tag = icon, Level = level, Value = count, Pct = 100.0 * working / total, Image = pic });
        }
        Add("DRIVE", "DRV", "drive", b => b.Kind == HullKind.Drive);
        Add("RCS", "RCS", "rcs", b => b.Kind == HullKind.Rcs || b.Kind == HullKind.Gyro);
        Add("POWER", "PWR", "power", b => b.Kind == HullKind.Power);
        Add("TANKS", "TNK", "tank", b => b.Kind == HullKind.Tank);
        Add("HELM", "CMD", "command", b => b.Kind == HullKind.Control);
        Add("WEAPON", "WPN", "weapon", b => b.Kind == HullKind.Weapon);
        Add("HULL", "HUL", "hull", b => b.Kind == HullKind.Armor, true);
        return list;
    }

    /// <summary>
    /// What each faulty system needs, for under the status board: one line a system, naming its worst block (lost, then
    /// not working, then most damaged), what to do about it, and how many more of that system have a fault.
    /// </summary>
    public List<HudItem> SystemNotes()
    {
        return Notes();
    }

    /// <summary>
    /// A block's name for a tight place: without a leading tag in square brackets (a fleet's "[ECL] " on every block),
    /// and cut in the middle when longer than max, so the number at its end stays.
    /// </summary>
    public static string ShortName(string name, int max)
    {
        name = (name ?? "").Trim();
        if (name.StartsWith("[", StringComparison.Ordinal))
        {
            int close = name.IndexOf(']');
            if (close > 0 && close < name.Length - 1 && name.Substring(close + 1).Trim().Length > 0) name = name.Substring(close + 1).Trim();
        }
        if (name.Length <= max || max < 8) return name;
        int tail = Math.Min(7, max / 3), head = max - tail - 2;
        return name.Substring(0, head).TrimEnd() + ".." + name.Substring(name.Length - tail).TrimStart();
    }

    private List<HudItem> Notes()
    {
        var list = new List<HudItem>();
        void Add(string label, Func<HullBlock, bool> pick)
        {
            var bad = Missing.Where(pick).Select(b => (Block: b, State: HullState.Missing))
                .Concat(Present.Where(b => pick(b) && b.State != HullState.Hull).Select(b => (Block: b, State: b.State)))
                .OrderByDescending(x => x.State).ThenBy(x => x.Block.Integrity).ThenBy(x => x.Block.Name, StringComparer.Ordinal).ToList();
            if (bad.Count == 0) return;
            var (w, st) = bad[0];
            // not working means under the block's functional line: it needs welding, as a damaged one does
            // short, so the block's name keeps its room: what to do, then how bad
            string need = st == HullState.Missing ? "REBUILD" : st == HullState.Offline ? "WELD, broken" : "WELD " + Pct(w.Integrity);
            bool major = st != HullState.Damaged || w.Integrity < 0.5f;
            list.Add(new HudItem { Kind = ItemKind.Row, Label = label + "  " + ShortName(w.Name, 40), Value = need + (bad.Count > 1 ? "  +" + (bad.Count - 1) : ""), Color = PanelRenderer.StatusColors[major ? 2 : 1] });
        }
        Add("DRIVE", b => b.Kind == HullKind.Drive);
        Add("RCS", b => b.Kind == HullKind.Rcs || b.Kind == HullKind.Gyro);
        Add("POWER", b => b.Kind == HullKind.Power);
        Add("TANKS", b => b.Kind == HullKind.Tank);
        Add("HELM", b => b.Kind == HullKind.Control);
        Add("WEAPON", b => b.Kind == HullKind.Weapon);
        // what has no icon on the board (connectors, tools, conveyors and the rest) still counts as a fault above
        Add("OTHER", b => b.Kind == HullKind.Connector || b.Kind == HullKind.Tool || b.Kind == HullKind.Other);
        return list;
    }

    /// <summary>The two panels as a feed, drawn in the player's theme like any script's. Combined: one "Damage Control"
    /// panel (key hull.view) with the hull picture on top and the damage log under it.</summary>
    /// <param name="minimal">One panel with only what's wrong: <paramref name="worstN"/> worst blocks and <paramref name="logN"/>
    /// log lines, no armour row, headings or "no damage" line.</param>
    /// <summary>Show the "Hull intact" bar with its block count (the settings' HullBar).</summary>
    public static bool ShowIntact = true;

    public FeedData Feed(HudTheme t, bool combined = false, bool minimal = false, int worstN = WorstShow, int logN = LogShow, string board = "off", bool shipOnly = false,
                         bool logOnly = false, bool detail = false)
    {
        if (shipOnly)
        {
            // just the ship's picture (with its damage marks): no panel round it, no lines under it
            var only = new FeedData { Id = FeedId, Name = "Damage control", Ttl = 0 };
            only.Panels.Add(new HudPanel { Key = ViewKey, FeedId = FeedId, PanelId = "view", Title = "Hull", Hull = View, Bare = true });
            return only;
        }
        // log only: the damage log's panel alone (the status board in it, or as its own strip), no picture
        if (logOnly) { combined = false; minimal = false; }
        if (minimal) combined = true;
        else { worstN = WorstShow; logN = LogShow; }
        var data = new FeedData { Id = FeedId, Name = "Damage control", Ttl = 0 };
        string status = Faults == 0 && ArmorHit + ArmorLost == 0 ? "ALL CLEAR" : Faults == 0 ? "ARMOUR" : Faults + (Faults == 1 ? " FAULT" : " FAULTS");

        var view = new HudPanel { Key = ViewKey, FeedId = FeedId, PanelId = "view", Title = combined ? "Damage Control" : "Hull", Right = status, Hull = View, Footnote = ShipIdentity.Footnote };
        if (!logOnly) data.Panels.Add(view);

        var log = combined ? view : new HudPanel { Key = LogKey, FeedId = FeedId, PanelId = "log", Title = "Damage Control", Right = status };
        var systems = board == "panel" || board == "own" ? Systems() : new List<HudItem>();
        if (board == "panel" && systems.Count > 0)
        {
            // the theme's divider between the ship's picture and the board under it
            if (combined) log.Items.Add(new HudItem { Kind = ItemKind.Separator });
            log.Items.AddRange(systems);
        }
        // what each faulty system needs: under the board's icons, or in this panel when the board is a strip of its own
        if (detail && !minimal && systems.Count > 0) log.Items.AddRange(SystemNotes());
        int total = Present.Count + Missing.Count;
        int ok = Present.Count(b => b.State == HullState.Hull);
        if (total > 0 && ShowIntact)
            log.Items.Add(new HudItem { Kind = ItemKind.Bar, Label = "Hull intact", Pct = 100.0 * ok / total, Value = ok + " / " + total + " blocks" });
        if (Faults > 0)
            log.Items.Add(new HudItem { Kind = ItemKind.Row, Label = "Systems", Value = Damaged + " dmg · " + Offline + " off · " + Lost + " lost", Color = Lost + Offline > 0 ? t.Bad : t.Warn });
        if (ArmorHit + ArmorLost > 0 && !minimal)
            log.Items.Add(new HudItem { Kind = ItemKind.Row, Label = "Armour", Value = ArmorHit + " damaged · " + ArmorLost + " lost", Color = t.Dim });

        var worst = worstN > 0 ? Worst(worstN) : new List<(HullBlock, HullState)>();
        if (worst.Count > 0)
        {
            if (!minimal) log.Items.Add(new HudItem { Kind = ItemKind.Heading, Label = "Worst" });
            foreach (var (b, s) in worst)
                log.Items.Add(new HudItem { Kind = ItemKind.Row, Label = b.Name, Value = s == HullState.Missing ? "LOST" : s == HullState.Offline ? "OFFLINE" : Pct(b.Integrity), Color = Color(t, s) });
        }
        if (!minimal) log.Items.Add(new HudItem { Kind = ItemKind.Heading, Label = "Log" });
        if (Log.Count == 0 && !minimal) log.Items.Add(new HudItem { Kind = ItemKind.Text, Label = "No damage since you came aboard.", Color = t.Dim });
        foreach (var e in Log.Take(Math.Max(0, logN)))
            log.Items.Add(new HudItem { Kind = ItemKind.Row, Label = e.Time + "  " + e.Name, Value = e.What, Color = e.Good ? t.Good : Color(t, e.State) });
        if (!combined) data.Panels.Add(log);
        if (board == "own" && systems.Count > 0)
        {
            // a strip of its own: no title bar, just the icons
            var strip = new HudPanel { Key = StatusKey, FeedId = FeedId, PanelId = "status", Title = "Systems", FreeHeight = PanelRenderer.StatusH + 8, NoTitleBar = true };
            strip.Items.AddRange(systems);
            data.Panels.Add(strip);
        }
        return data;
    }

    /// <summary>A made-up corvette with some damage and a few log lines, for the editor's previews when no ship is loaded.</summary>
    public static HullTracker Example()
    {
        var ship = HullSamples.Ship();
        var tr = new HullTracker();
        tr.Update("Example", ship, "12:00:00");
        var hit = ship.Select(b => b.Copy()).ToList();
        foreach (var b in hit)
        {
            if (b.Name == "Drive 2") b.Offline = true;
            else if (b.Name == "Water Tank 1") b.Integrity = 0.46f;
            else if (b.Kind == HullKind.Armor && b.Z0 >= 13 && b.X0 <= -2) b.Integrity = 0.35f;
        }
        hit.RemoveAll(b => b.Name == "PDC 1" || b.Kind == HullKind.Armor && b.Z0 >= 14 && b.X0 >= 3 && b.Y0 >= 1);
        tr.Update("Example", hit, "12:03:41");
        return tr;
    }

    public static HudColor Color(HudTheme t, HullState s)
    {
        switch (s)
        {
            case HullState.Damaged: return t.Warn;
            case HullState.Offline: return HudColor.Lerp(t.Warn, t.Bad, 0.5f);
            case HullState.Missing: return t.Bad;
            default: return t.Main;
        }
    }

    /// <summary>Sorts a block into a kind from its definition (type id and subtype id).</summary>
    public static HullKind KindOf(string typeId, string subtype, bool terminal)
    {
        string ty = (typeId ?? "").ToLowerInvariant(), st = (subtype ?? "").ToLowerInvariant();
        if (!terminal) return HullKind.Armor;
        if (ty.Contains("thrust")) return st.Contains("rcs") ? HullKind.Rcs : HullKind.Drive;   // SplitThrusters sorts out the rest
        if (ty.Contains("tank")) return HullKind.Tank;
        if (ty.Contains("reactor") || ty.Contains("battery") || ty.Contains("solar") || ty.Contains("powerproducer") || ty.Contains("engine")) return HullKind.Power;
        if (ty.Contains("cockpit") || ty.Contains("remotecontrol") || ty.Contains("shipcontroller")) return HullKind.Control;
        if (ty.Contains("gyro")) return HullKind.Gyro;
        if (ty.Contains("turret") || ty.Contains("gun") || ty.Contains("launcher") ||
            st.Contains("pdc") || st.Contains("rail") || st.Contains("torpedo") || st.Contains("coil") || st.Contains("weapon") || st.Contains("cannon") ||
            st.Contains("gatling") || st.Contains("missile") || st.Contains("turret") || st.Contains("artillery") || st.Contains("laser") || st.Contains("flak") || st.Contains("ciws")) return HullKind.Weapon;
        if (ty.Contains("connector")) return HullKind.Connector;
        if (ty.Contains("drill") || ty.Contains("welder") || ty.Contains("grinder")) return HullKind.Tool;
        // weapon and tool mods (WeaponCore, ToolCore) build theirs on the conveyor sorter: one not named a sorter is theirs
        if (ty.Contains("conveyorsorter") && !st.Contains("sorter") && st.Length > 0)
            return st.Contains("drill") || st.Contains("weld") || st.Contains("grind") || st.Contains("tool") ? HullKind.Tool : HullKind.Weapon;
        return HullKind.Other;
    }

    /// <summary>
    /// Main drives against manoeuvring thrusters, for any ship: the thrusters facing the way most of the ship's thruster
    /// bulk faces are the drives, the rest count as manoeuvring thrusters (as do any named RCS).
    /// </summary>
    public static void SplitThrusters(IList<ShipPart> parts)
    {
        var bulk = new Dictionary<(int, int, int), long>();
        foreach (var p in parts)
        {
            if (p.Box.Kind != HullKind.Drive || p.Fwd == null) continue;
            var k = (p.Fwd[0], p.Fwd[1], p.Fwd[2]);
            bulk.TryGetValue(k, out long v);
            bulk[k] = v + (long)(Math.Abs(p.Box.X1 - p.Box.X0) + 1) * (Math.Abs(p.Box.Y1 - p.Box.Y0) + 1) * (Math.Abs(p.Box.Z1 - p.Box.Z0) + 1);
        }
        if (bulk.Count < 2) return;
        var main = bulk.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;
        foreach (var p in parts)
            if (p.Box.Kind == HullKind.Drive && p.Fwd != null && (p.Fwd[0], p.Fwd[1], p.Fwd[2]) != main) p.Box.Kind = HullKind.Rcs;
    }
}

/// <summary>A small corvette for the editor's previews and the tests: an armour hull 9 wide, 7 tall, 31 long (nose at -Z),
/// drives at the back, tanks and a reactor inside.</summary>
public static class HullSamples
{
    public static List<HullBlock> Ship()
    {
        var list = new List<HullBlock>();
        void Add(int x, int y, int z, string name, HullKind kind, int w = 1, int h = 1, int l = 1) =>
            list.Add(new HullBlock { Key = x + "," + y + "," + z, Name = name, Kind = kind, X0 = x, Y0 = y, Z0 = z, X1 = x + w - 1, Y1 = y + h - 1, Z1 = z + l - 1 });
        for (int z = -15; z <= 15; z++)
        {
            int half = z < -9 ? Math.Max(1, 4 + (z + 9) / 2) : 4, top = z < -11 ? 2 : 3;
            for (int x = -half; x <= half; x++)
                for (int y = -3; y <= top; y++)
                    if (Math.Abs(x) == half || y == -3 || y == top || z == -15 || z == 15) Add(x, y, z, "Heavy Armor Block", HullKind.Armor);
        }
        Add(0, 1, -12, "Cockpit", HullKind.Control);
        Add(-2, -1, 12, "Drive 1", HullKind.Drive, 2, 2, 2);
        Add(1, -1, 12, "Drive 2", HullKind.Drive, 2, 2, 2);
        Add(-3, -2, 0, "Water Tank 1", HullKind.Tank, 2, 3, 4);
        Add(2, -2, 0, "Water Tank 2", HullKind.Tank, 2, 3, 4);
        Add(0, -2, 6, "Reactor", HullKind.Power, 1, 2, 2);
        Add(0, 0, -6, "RCS Computer", HullKind.Gyro);
        Add(-1, 2, 4, "PDC 1", HullKind.Weapon);
        return list;
    }
}
