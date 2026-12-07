using System;
using System.Collections.Generic;
using System.Linq;

namespace ProtogenHullView;

/// <summary>
/// The three places the ship's pictures can label: the command deck (the largest group of cockpits and control seats),
/// engineering (the largest group of reactors and batteries) and the main drives (the largest group of drives). Worked
/// out from your own ship's blocks only.
/// </summary>
public static class ShipCallouts
{
    public const string Command = "COMMAND DECK", Engineering = "ENGINEERING", Drives = "MAIN DRIVES";

    /// <summary>Each place found, as a box of grid cells (a HullBlock with only its corners set).</summary>
    public static List<(string Label, HullBlock Box)> Find(IList<ShipPart> parts)
    {
        var list = new List<(string, HullBlock)>();
        if (parts == null) return list;
        // seats that aren't the bridge are cockpits too in the game's types
        var control = parts.Where(p => p.Box.Kind == HullKind.Control).ToList();
        var flying = control.Where(p => !Seat(p.Type)).ToList();
        Add(list, Command, flying.Count > 0 ? flying : control, 2, p => (p.Type ?? "").ToLowerInvariant().Contains("cockpit") ? 3 : 1);
        // solar panels are spread over the hull: engineering is where the reactors and batteries are
        var power = parts.Where(p => p.Box.Kind == HullKind.Power).ToList();
        var plant = power.Where(p => !(p.Type ?? "").ToLowerInvariant().Contains("solar")).ToList();
        Add(list, Engineering, plant.Count > 0 ? plant : power, 2, p => Volume(p.Box) * ((p.Type ?? "").ToLowerInvariant().Contains("reactor") ? 4 : 1));
        Add(list, Drives, parts.Where(p => p.Box.Kind == HullKind.Drive).ToList(), 3, p => Volume(p.Box));
        return list;
    }

    /// <summary>A label's short form, for small pictures.</summary>
    public static string Short(string label) => label == Command ? "CMD" : label == Engineering ? "ENG" : label == Drives ? "DRV" : label;

    private static bool Seat(string type)
    {
        string t = (type ?? "").ToLowerInvariant();
        return t.Contains("passenger") || t.Contains("bed") || t.Contains("toilet") || t.Contains("bathroom") || t.Contains("couch") ||
               t.Contains("cryo") || t.Contains("desk") || t.Contains("chair") || t.Contains("bench");
    }

    private static float Volume(HullBlock b) => (Math.Abs(b.X1 - b.X0) + 1f) * (Math.Abs(b.Y1 - b.Y0) + 1f) * (Math.Abs(b.Z1 - b.Z0) + 1f);

    /// <summary>Groups blocks within gap cells of each other and adds the heaviest group's box.</summary>
    private static void Add(List<(string, HullBlock)> list, string label, List<ShipPart> blocks, int gap, Func<ShipPart, float> weight)
    {
        if (blocks.Count == 0) return;
        if (blocks.Count > 1500) blocks = blocks.Take(1500).ToList();
        int n = blocks.Count;
        var root = new int[n];
        for (int i = 0; i < n; i++) root[i] = i;
        int Root(int i) { while (root[i] != i) { root[i] = root[root[i]]; i = root[i]; } return i; }
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
                if (Near(blocks[i].Box, blocks[j].Box, gap)) root[Root(i)] = Root(j);
        var sum = new Dictionary<int, float>();
        for (int i = 0; i < n; i++) { int r = Root(i); sum.TryGetValue(r, out float s); sum[r] = s + weight(blocks[i]); }
        int best = sum.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;
        var box = new HullBlock { X0 = int.MaxValue, Y0 = int.MaxValue, Z0 = int.MaxValue, X1 = int.MinValue, Y1 = int.MinValue, Z1 = int.MinValue, Name = label };
        for (int i = 0; i < n; i++)
        {
            if (Root(i) != best) continue;
            var b = blocks[i].Box;
            box.X0 = Math.Min(box.X0, Math.Min(b.X0, b.X1)); box.X1 = Math.Max(box.X1, Math.Max(b.X0, b.X1));
            box.Y0 = Math.Min(box.Y0, Math.Min(b.Y0, b.Y1)); box.Y1 = Math.Max(box.Y1, Math.Max(b.Y0, b.Y1));
            box.Z0 = Math.Min(box.Z0, Math.Min(b.Z0, b.Z1)); box.Z1 = Math.Max(box.Z1, Math.Max(b.Z0, b.Z1));
        }
        list.Add((label, box));
    }

    private static bool Near(HullBlock a, HullBlock b, int gap) =>
        Apart(a.X0, a.X1, b.X0, b.X1) <= gap && Apart(a.Y0, a.Y1, b.Y0, b.Y1) <= gap && Apart(a.Z0, a.Z1, b.Z0, b.Z1) <= gap;

    private static int Apart(int a0, int a1, int b0, int b1)
    {
        int al = Math.Min(a0, a1), ah = Math.Max(a0, a1), bl = Math.Min(b0, b1), bh = Math.Max(b0, b1);
        return al > bh ? al - bh - 1 : bl > ah ? bl - ah - 1 : 0;
    }
}

public static partial class HullRenderer
{
    /// <summary>Label the command deck, engineering and the main drives on the ship's pictures (the settings' Labels).</summary>
    public static bool ShowCallouts = true;
    /// <summary>Name the worst-hit system blocks on the ship's pictures (the settings' DamageLabels).</summary>
    public static bool ShowFaultLabels = true;

    /// <summary>A block's name short enough for a label on the picture.</summary>
    private static string FaultName(string name)
    {
        name = (name ?? "").Trim();
        return name.Length > 18 ? name.Substring(0, 16).TrimEnd() + ".." : name;
    }

    /// <summary>Space between pictures, panel units: more when their labels are shown under them.</summary>
    private static float Gap => PicGap + (ShowCallouts ? 9 : 0);

    private const float CalloutFont = 6.2f;

    /// <summary>The labels of one picture, with dashed leaders from each place: under a wide picture, beside a tall one.</summary>
    /// <summary>tint: a colour for each label, null for the style's own; a tinted label is a fault's, whose mark is
    /// already drawn, so it gets no brackets. above: the labels go over a wide picture instead of under it.</summary>
    private static void Callouts(ICanvas c, HudTheme t, List<(string Label, float X, float Y, float W, float H)> list, HudColor?[] tint, bool above,
                                 float x, float y, float w, float h,
                                 float cellX, float cellW, float cellY, float cellH, float k, float alpha, bool brief = false)
    {
        var own = cur != ShipStyle.Classic && !OutlineLook ? pal.Text : t.Main;
        float fs = CalloutFont * k, th = Math.Max(1, 0.6f * k);
        bool wide = w >= h;
        int n = list.Count;
        var at = new float[n]; var size = new float[n]; var order = Enumerable.Range(0, n).ToArray();
        for (int i = 0; i < n; i++)
        {
            at[i] = wide ? x + (list[i].X + list[i].W / 2) * w : y + (list[i].Y + list[i].H / 2) * h;
            size[i] = wide ? c.TextWidth(brief ? ShipCallouts.Short(list[i].Label) : list[i].Label, fs, false) : fs;
        }
        Array.Sort(order, (a, b) => at[a].CompareTo(at[b]));
        // keep the labels apart and inside the picture's cell
        float lo = wide ? cellX : cellY, hi = wide ? cellX + cellW : cellY + cellH, space = (wide ? 5 : 2) * k;
        var pos = new float[n];
        float edge = lo;
        foreach (int i in order) { pos[i] = Math.Max(at[i], edge + size[i] / 2); edge = pos[i] + size[i] / 2 + space; }
        edge = hi;
        for (int q = n - 1; q >= 0; q--) { int i = order[q]; pos[i] = Math.Min(pos[i], edge - size[i] / 2); edge = pos[i] - size[i] / 2 - space; }

        for (int i = 0; i < n; i++)
        {
            var m = list[i];
            bool fault = tint != null && tint[i].HasValue;
            var col = fault ? tint[i].Value : own;
            var lead = col.WithAlpha(0.6f * alpha); var text = col.WithAlpha(0.95f * alpha); var mark = col.WithAlpha(0.85f * alpha);
            float bx = x + m.X * w, by = y + m.Y * h, bw = Math.Max(4 * k, m.W * w), bh = Math.Max(4 * k, m.H * h);
            bx -= (bw - m.W * w) / 2; by -= (bh - m.H * h) / 2;
            float cx = bx + bw / 2, cy = by + bh / 2;
            // corner brackets round the place, and a dot where the leader starts
            float tk = Math.Min(Math.Min(bw, bh) * 0.35f, 5 * k);
            if (!fault)
            {
                c.Rect(bx, by, tk, th, mark); c.Rect(bx, by, th, tk, mark);
                c.Rect(bx + bw - tk, by, tk, th, mark); c.Rect(bx + bw - th, by, th, tk, mark);
                c.Rect(bx, by + bh - th, tk, th, mark); c.Rect(bx, by + bh - tk, th, tk, mark);
                c.Rect(bx + bw - tk, by + bh - th, tk, th, mark); c.Rect(bx + bw - th, by + bh - tk, th, tk, mark);
            }
            float d = Math.Max(2, 1.6f * k);
            c.Rect(cx - d / 2, cy - d / 2, d, d, mark);
            if (wide && above)
            {
                float ly = y - 2.5f * k;
                Dashes(c, cx, ly, cx, cy - d, lead, th, k);
                if (Math.Abs(pos[i] - cx) > 1) Dashes(c, Math.Min(cx, pos[i]), ly, Math.Max(cx, pos[i]), ly, lead, th, k);
                c.Text(m.Label, pos[i], ly - 1.2f * k - fs * 1.15f, fs, text, TextAlign.Center, false);
            }
            else if (wide)
            {
                float ly = y + h + 2.5f * k;
                Dashes(c, cx, cy + d, cx, ly, lead, th, k);
                if (Math.Abs(pos[i] - cx) > 1) Dashes(c, Math.Min(cx, pos[i]), ly, Math.Max(cx, pos[i]), ly, lead, th, k);
                c.Text(brief ? ShipCallouts.Short(m.Label) : m.Label, pos[i], ly + 1.2f * k, fs, text, TextAlign.Center, false);
            }
            else
            {
                float lx = x + w + 3 * k;
                Dashes(c, cx + d, cy, lx, cy, lead, th, k);
                if (Math.Abs(pos[i] - cy) > 1) Dashes(c, lx, Math.Min(cy, pos[i]), lx, Math.Max(cy, pos[i]), lead, th, k);
                c.Rect(lx, pos[i] - th / 2, 2.5f * k, th, lead);
                c.Text(m.Label, lx + 4 * k, pos[i] - fs * 0.55f, fs, text, TextAlign.Left, false);
            }
        }
    }

    /// <summary>A dashed line along one axis.</summary>
    private static void Dashes(ICanvas c, float x0, float y0, float x1, float y1, HudColor col, float th, float k)
    {
        float dash = 2.4f * k, gap = 1.6f * k;
        if (Math.Abs(x1 - x0) >= Math.Abs(y1 - y0))
            for (float p = Math.Min(x0, x1); p < Math.Max(x0, x1); p += dash + gap) c.Rect(p, y0 - th / 2, Math.Min(dash, Math.Max(x0, x1) - p), th, col);
        else
            for (float p = Math.Min(y0, y1); p < Math.Max(y0, y1); p += dash + gap) c.Rect(x0 - th / 2, p, th, Math.Min(dash, Math.Max(y0, y1) - p), col);
    }
}
