using System;

namespace ProtogenHullView;

/// <summary>
/// Draws the Hull panel's body: the ship's line art pictures (the flat sides, or the 3D line art from one angle)
/// with damaged, offline and lost blocks marked on them.
/// </summary>
public static partial class HullRenderer
{
    /// <summary>Screen grid size: columns across the panel body, and rows.</summary>
    public const int Cols = 96, Rows = 60;
    const float LegendH = 14f;
    /// <summary>The 3D view is drawn again only when it has turned this far (radians, 3 degrees): 120 drawings a turn.</summary>
    public const float StepAngle = (float)(Math.PI / 60);
    /// <summary>Seconds for one turn.</summary>
    public const double TurnSeconds = 20;

    /// <summary>Which step of the turn the 3D view is at, for the drawing cache.</summary>
    public static int YawStep(HullView v) => v == null ? 0 : (int)Math.Round(v.Yaw / StepAngle);

    /// <summary>Draw the 3D line art (the ship from the angle TurnYaw) instead of the flat sides, once its pictures are made.</summary>
    public static bool Turn3D = true;
    /// <summary>The view is turning (the HUD shows the frame for TurnYaw); off, it shows the snapshot.</summary>
    public static bool Spinning;
    /// <summary>The held angle (radians), for screens that always show the still.</summary>
    public static float StillYaw;
    /// <summary>The ship's line colour: "theme" (the theme's or the style's own), or cyan, amber, phosphor, mono, cream (the scan style's), red (the MCRN theme's).</summary>
    public static string ShipColor = "theme";
    public static readonly string[] ShipColors = { "theme", "cyan", "amber", "phosphor", "mono", "cream", "red" };
    public static readonly string[] ShipColorLabels = { "Theme's own", "Cyan", "Amber", "Phosphor (green)", "Mono (white)", "Cream (scan)", "MCRN red" };

    /// <summary>The colour to draw the ship's lines in: the picked one, or the given colour for "theme".</summary>
    public static HudColor LineColor(HudColor themes)
    {
        switch (ShipColor)
        {
            case "cyan": return new HudColor(0, 229, 255);
            case "amber": return new HudColor(255, 176, 0);
            case "phosphor": return new HudColor(51, 255, 102);
            case "mono": return new HudColor(236, 238, 240);
            case "red": return new HudColor(205, 60, 22);          // the MCRN theme's own
            case "cream": return new HudColor(246, 228, 168);      // the scan (analysis) style's own
            default: return themes;
        }
    }

    /// <summary>The 3D picture to show: on the HUD while turning, the frame for the angle; else the snapshot (or, until
    /// it is drawn, the frame nearest the held angle). Null before any picture is made.</summary>
    public static ShipSchematic.View Shown(ShipSchematic s, bool hud = true)
    {
        if (s == null) return null;
        bool turning = hud && Spinning;
        if (!turning && s.Still != null) return s.Still;
        int n = s.Frames == null ? 0 : s.Frames.Count;
        if (n == 0) return s.Still;
        int f = (int)Math.Round((turning ? TurnYaw : StillYaw) / (2 * Math.PI) * n) % n;
        return s.Frames[f < 0 ? f + n : f];
    }
    /// <summary>The 3D line art's angle, radians: 0 = from starboard, a quarter turn = from ahead.</summary>
    public static float TurnYaw;

    /// <summary>Which of the 3D pictures shows now, or -1 when the flat sides are drawn.</summary>
    public static int TurnFrame(ShipSchematic s)
    {
        int n = !Turn3D || s?.Frames == null ? 0 : s.Frames.Count;
        if (n == 0) return -1;
        int f = (int)Math.Round(TurnYaw / (2 * Math.PI) * n) % n;
        return f < 0 ? f + n : f;
    }

    /// <summary>The 3D view's angle at a time (seconds), in whole steps.</summary>
    public static float SpinYaw(double seconds)
    {
        double turns = seconds / TurnSeconds;
        double frac = turns - Math.Floor(turns);
        return (float)(Math.Floor(frac * 2 * Math.PI / StepAngle) * StepAngle);
    }

    /// <summary>Body height in panel units for a body this wide.</summary>
    public static float Height(HullView v, float width) => BodyH(width) + LegendH + 2;

    /// <summary>The picture's height: the 3D picture's, or the plan and profile stacked (a little taller, at most square).</summary>
    private static float BodyH(float w)
    {
        var s = ShipSchematic.Current;
        if (s == null || !s.HasPictures) return w * Rows / Cols;
        var sv = Shown(s);
        if (sv != null) return Math.Max(w * Rows / Cols, Math.Min(w, w * 0.96f / Math.Max(0.2f, sv.Aspect) + 2 * PicGap + 6));
        float need = s.Views.Count > 0 ? Arrange(s.Views, w * 0.96f, w, Gap, 1).H + 6
            : w * 0.96f / Math.Max(0.2f, s.PlanAspect) + w * 0.96f / Math.Max(0.2f, s.ProfileAspect) + 14;
        return Math.Max(w * Rows / Cols, Math.Min(w, need));
    }

    /// <summary>Space between pictures (room for their labels), panel units.</summary>
    private const float PicGap = 10;

    /// <summary>Room beside a tall picture for its labels, panel units.</summary>
    private const float LabelRoom = 54;

    /// <summary>A picture's size in the ship's own cells, so every picture can be drawn at one scale.</summary>
    private static (float W, float H) CellsOf(ShipSchematic.View v)
    {
        var m = v.Map;
        if (m != null && !m.IsEmpty && m.Cell > 0) return (m.W / m.Cell, m.H / m.Cell);
        return (20 * Math.Max(0.15f, v.Aspect), 20);
    }

    /// <summary>This picture gets labels (not the views from ahead and behind, where the places lie over each other).</summary>
    private static bool Labelled(ShipSchematic.View v) =>
        ShowCallouts && v != null && v.Callouts.Count > 0 && v.Of.Side != ShipWireframe.Side.Front && v.Of.Side != ShipWireframe.Side.Back;

    private static float RoomOf(ShipSchematic.View v) => Labelled(v) && v.Aspect < 1 ? LabelRoom : 0;

    /// <summary>The best grid for the pictures in a w-wide space at most maxH tall, all at one scale: columns, the scale
    /// (pixels per ship cell) and the height it all takes (before shrinking to fit maxH). Pictures go in order, row by row.
    /// k: pixels per panel unit (for the label room).</summary>
    private static (int Cols, float Scale, float H) Arrange(System.Collections.Generic.List<ShipSchematic.View> v, float w, float maxH, float gap, float k)
    {
        (int, float, float) best = (1, 1, 0);
        float bestScore = -1;
        for (int cols = 1; cols <= v.Count; cols++)
        {
            // the widest row sets the scale
            float u = float.MaxValue;
            for (int r = 0; r * cols < v.Count; r++)
            {
                float cells = 0, fixedW = 0;
                int m = 0;
                for (int i = r * cols; i < Math.Min(v.Count, (r + 1) * cols); i++) { cells += CellsOf(v[i]).W; fixedW += RoomOf(v[i]) * k; m++; }
                u = Math.Min(u, (w - gap * (m - 1) - fixedW) / Math.Max(1, cells));
            }
            if (u <= 0 || u == float.MaxValue) continue;
            float total = gap;   // the first row's label
            for (int r = 0; r * cols < v.Count; r++)
            {
                float rowH = 0;
                for (int i = r * cols; i < Math.Min(v.Count, (r + 1) * cols); i++) rowH = Math.Max(rowH, CellsOf(v[i]).H * u);
                total += rowH + (r > 0 ? gap : 0);
            }
            float score = u * Math.Min(1, maxH / Math.Max(1, total));
            if (score > bestScore * 1.001f) { bestScore = score; best = (cols, u, total); }
        }
        return best;
    }

    /// <summary>x, y, w = pixels; k = pixels per panel unit.</summary>
    public static void Draw(ICanvas c, HullView v, HudTheme t, float x, float y, float w, float k, float alpha)
    {
        var dim = t.Dim.WithAlpha(alpha);
        float h = BodyH(w / k) * k;
        if (v == null || v.IsEmpty)
        {
            c.Text("No hull read yet", x + w / 2, y + h / 2 - 6 * k, 11 * k, dim, TextAlign.Center, false);
            return;
        }
        var ship = ShipSchematic.Current;
        if (ship != null && ship.HasPictures) DrawShip(c, ship, t, x, y, w, h, k, alpha);
        else c.Text("Drawing the ship...", x + w / 2, y + h / 2 - 6 * k, 11 * k, dim, TextAlign.Center, false);

        if (Bare) return;
        // legend
        float gy = y + h + 2 * k, gx = x + 2 * k;
        var legend = new[] { (HullState.Damaged, "DAMAGED"), (HullState.Offline, "OFFLINE"), (HullState.Missing, "LOST") };
        // a dark plate under the legend and the theme's text colour, so it reads on any background (a red one too)
        float lw = -6 * k;
        foreach (var (_, label) in legend) lw += 16 * k + c.TextWidth(label, 9 * k, false);
        c.Rect(gx - 2 * k, gy, lw + 4 * k, 11 * k, t.Background.WithAlpha(alpha * 0.7f));
        var ink = t.Text.WithAlpha(alpha * 0.85f);
        foreach (var (s, label) in legend)
        {
            c.Rect(gx, gy + 2 * k, 7 * k, 7 * k, MarkColor(t, s).WithAlpha(alpha));
            c.Text(label, gx + 10 * k, gy, 9 * k, ink, TextAlign.Left, false);
            gx += 16 * k + c.TextWidth(label, 9 * k, false);
        }
        if (v.Scale > 1) c.Text("1:" + v.Scale, x + w - 2 * k, gy, 9 * k, dim, TextAlign.Right, false);
    }

    // ------------------------------------------------------------------ the ship's wireframe (plan and profile)

    /// <summary>Draw the damage view as the ship's wireframe pictures (plan above profile) with the faults marked, instead of
    /// the turning model. Set from the settings (HullWireframe); used when the ship's pictures have been made.</summary>
    public static bool UseShip = true;
    /// <summary>Ship only: while set, just the pictures and their damage marks are drawn (no corner ticks, side names or legend).</summary>
    public static bool Bare;

    private static void DrawShip(ICanvas c, ShipSchematic s, HudTheme t, float x, float y, float w, float h, float k, float alpha, bool turn = true)
    {
        cur = StyleFor(t);
        pal = PaletteOf(cur, t);
        bodyX = x; bodyY = y; bodyW = w; bodyH = h;
        var v = Shown(s, turn);
        severalViews = v == null && s.Views.Count > 1;
        if (v != null)
        {
            // one picture from the angle it has turned to (or is held at), as large as fits with room for its name and labels
            float room = PicGap * k, asp = Math.Max(0.2f, v.Aspect);
            float pw = Math.Min(w * 0.96f, Math.Max(1, h - 2 * room) * asp), ph = pw / asp;
            Picture(c, t, v.Image, v.Marks, v, "3D", x + (w - pw) / 2, y + (h - ph) / 2, pw, ph, k, alpha, x, w);
        }
        else if (s.Views.Count > 0) DrawViews(c, s, t, x, y, w, h, k, alpha);
        else DrawPlanProfile(c, s, t, x, y, w, h, k, alpha);
        if (!Bare) Overlay(c, t, x, y, w, h, k, alpha);      // ship only: no style caption either
    }

    private static void DrawPlanProfile(ICanvas c, ShipSchematic s, HudTheme t, float x, float y, float w, float h, float k, float alpha)
    {
        float gap = 9 * k;
        float ph = w / Math.Max(0.2f, s.PlanAspect), sh = w / Math.Max(0.2f, s.ProfileAspect);
        float sc = Math.Min(1, (h - gap) / (ph + sh));
        float pw = w * sc; ph *= sc; sh *= sc;
        float px = x + (w - pw) / 2, py = y + (h - gap - ph - sh) / 2;
        Picture(c, t, s.Plan, s.PlanMarks, null, "PLAN", px, py, pw, ph, k, alpha);
        Picture(c, t, s.Profile, s.ProfileMarks, null, "PROFILE", px, py + ph + gap, pw, sh, k, alpha);
    }

    /// <summary>The chosen pictures in a grid, all at the same scale (a metre is as long in each), as large as fits, centred.</summary>
    private static void DrawViews(ICanvas c, ShipSchematic s, HudTheme t, float x, float y, float w, float h, float k, float alpha)
    {
        var v = s.Views;
        float gap = Gap * k;
        var (cols, u, total) = Arrange(v, w * 0.96f, h, gap, k);
        float sc = Math.Min(1, h / Math.Max(1, total));
        u *= sc; gap *= sc; total *= sc;
        // the gap above the first row holds its name; with labels on, part of it goes under the last row for them
        float ry = y + (h - total) / 2 + (ShowCallouts ? PicGap * k * sc : gap);
        for (int r = 0; r * cols < v.Count; r++)
        {
            int i0 = r * cols, i1 = Math.Min(v.Count, i0 + cols);
            float rowH = 0, rowW = (i1 - i0 - 1) * gap;
            for (int i = i0; i < i1; i++)
            {
                var cells = CellsOf(v[i]);
                rowH = Math.Max(rowH, cells.H * u);
                rowW += cells.W * u + RoomOf(v[i]) * k * sc;
            }
            float rx = x + (w - rowW) / 2;
            for (int i = i0; i < i1; i++)
            {
                var cells = CellsOf(v[i]);
                float pw = cells.W * u, ph = cells.H * u, slot = pw + RoomOf(v[i]) * k * sc;
                Picture(c, t, v[i].Image, v[i].Marks, v[i], v[i].Of.Label, rx, ry + (rowH - ph) / 2, pw, ph, k, alpha, rx, slot);
                rx += slot + gap;
            }
            ry += rowH + gap;
        }
    }

    /// <summary>Only the ship's pictures in a rectangle (the LCD view apps): no panel, list or legend.</summary>
    public static void DrawPictures(ICanvas c, ShipSchematic s, HudTheme t, float x, float y, float w, float h, float k, float alpha)
    {
        if (s == null || !s.HasPictures) return;
        DrawShip(c, s, t, x, y, w, h, k, alpha, false);      // a screen shows the snapshot
    }

    /// <summary>One picture with its faults and, when asked, its labels: beside a tall picture (in the room the grid left
    /// for them), under a wide one, in the gap between the rows. cellX, cellW: the picture's place with that room.</summary>
    private static void Picture(ICanvas c, HudTheme t, string img, System.Collections.Generic.List<(float X, float Y, float W, float H, HullState S)> marks,
                                ShipSchematic.View view, string label, float x, float y, float w, float h, float k, float alpha,
                                float cellX = float.NaN, float cellW = 0)
    {
        PictureOnly(c, t, img, marks, view, label, x, y, w, h, k, alpha);
        bool places = Labelled(view), faults = ShowFaultLabels && view != null && view.Faults.Count > 0;
        if (!places && !faults) return;
        if (float.IsNaN(cellX)) { cellX = x; cellW = w; }
        // the worst-hit blocks' names, each in its mark's colour
        var named = new System.Collections.Generic.List<(string Label, float X, float Y, float W, float H)>();
        var tints = new System.Collections.Generic.List<HudColor?>();
        if (faults)
            foreach (var f in view.Faults) { named.Add((FaultName(f.Label), f.X, f.Y, f.W, f.H)); tints.Add(MarkColor(t, f.S)); }
        if (w >= h)
        {
            if (places)
            {
                // under a wide picture: the full names if they fit side by side, short ones if not, none on a tiny picture
                bool brief = false, fits = true;
                float full = 0, small = 0;
                foreach (var m in view.Callouts)
                {
                    full += c.TextWidth(m.Label, CalloutFont * k, false) + 5 * k;
                    small += c.TextWidth(ShipCallouts.Short(m.Label), CalloutFont * k, false) + 5 * k;
                }
                if (full > cellW + 5 * k) { if (small > cellW + 5 * k) fits = false; brief = true; }
                if (fits) Callouts(c, t, view.Callouts, null, false, x, y, w, h, cellX, cellW, y, h, k, alpha, brief);
            }
            // over it: as many of the faults' names as fit side by side, the worst first; clear of the style's caption
            // (ANALYSIS, COMPOSITE SCAN) when their row is beside it
            float topX = cellX, topW = cellW;
            string caption = Bare ? null : cur == ShipStyle.Scan ? "ANALYSIS" : cur == ShipStyle.Radar ? "COMPOSITE SCAN" : null;
            if (caption != null && y - 12 * k < bodyY + 11 * k)
            {
                float right = bodyX + 4 * k + c.TextWidth(caption, 8 * k, true) + 4 * k;
                if (right > topX) { topW -= right - topX; topX = right; }
            }
            while (named.Count > 0)
            {
                float need = 0;
                foreach (var m in named) need += c.TextWidth(m.Label, CalloutFont * k, false) + 5 * k;
                if (need <= topW + 5 * k) break;
                named.RemoveAt(named.Count - 1); tints.RemoveAt(tints.Count - 1);
            }
            if (named.Count > 0) Callouts(c, t, named, tints.ToArray(), true, x, y, w, h, topX, topW, y, h, k, alpha);
        }
        else
        {
            // beside a tall picture: the places and the faults share the one column
            var all = new System.Collections.Generic.List<(string Label, float X, float Y, float W, float H)>();
            var cols = new System.Collections.Generic.List<HudColor?>();
            if (places) foreach (var m in view.Callouts) { all.Add(m); cols.Add(null); }
            all.AddRange(named); cols.AddRange(tints);
            Callouts(c, t, all, cols.ToArray(), false, x, y, w, h, cellX, cellW, y, h, k, alpha);
        }
    }

    private static readonly System.Collections.Generic.List<(float X, float Y, float W, float H, HullState S)> none = new System.Collections.Generic.List<(float, float, float, float, HullState)>();

    private static void PictureOnly(ICanvas c, HudTheme t, string img, System.Collections.Generic.List<(float X, float Y, float W, float H, HullState S)> marks,
                                ShipSchematic.View view, string label, float x, float y, float w, float h, float k, float alpha)
    {
        if (cur != ShipStyle.Classic && !Bare) { StyledPicture(c, t, img, marks, view, label, x, y, w, h, k, alpha); return; }
        var line = LineColor(cur != ShipStyle.Classic && pal != null ? pal.Line : t.Main);      // ship only keeps the style's ship colour
        // corner ticks around the picture, like a drawing's frame
        float tk = 6 * k, th = Math.Max(1, 0.8f * k);
        var tick = t.Dim.WithAlpha(Bare ? 0 : 0.8f * alpha);
        c.Rect(x - 2 * k, y - 2 * k, tk, th, tick); c.Rect(x - 2 * k, y - 2 * k, th, tk, tick);
        c.Rect(x + w + 2 * k - tk, y + h + 2 * k - th, tk, th, tick); c.Rect(x + w + 2 * k - th, y + h + 2 * k - tk, th, tk, tick);
        if (img.Length > 0) c.Image(img, x, y, w, h, line.WithAlpha(0.95f * alpha));
        // faults: a lit box over the block, with a bright edge; small blocks get a minimum size so they show
        float min = 3 * k;
        if (marks.Count > MarkMerge.Above)
        {
            // a badly hit ship: the marks as a few lit areas, each with one line round it
            MarkMerge.Draw(c, MarkMerge.Merge(marks, w, h, min, 4 * k), s => HullTracker.Color(t, s), x, y, w, h, Math.Max(1, 0.7f * k), 0.28f * alpha, 0.95f * alpha);
            marks = none;
        }
        foreach (var m in marks)
        {
            var col = HullTracker.Color(t, m.S);
            float mw = Math.Max(min, m.W * w), mh = Math.Max(min, m.H * h);
            float mx = x + m.X * w + (m.W * w - mw) / 2, my = y + m.Y * h + (m.H * h - mh) / 2;
            c.Rect(mx, my, mw, mh, col.WithAlpha((mw * mh > 200 * k * k ? 0.18f : 0.4f) * alpha));
            float e = Math.Max(1, 0.7f * k);
            var ec = col.WithAlpha(0.95f * alpha);
            c.Rect(mx, my, mw, e, ec); c.Rect(mx, my + mh - e, mw, e, ec); c.Rect(mx, my, e, mh, ec); c.Rect(mx + mw - e, my, e, mh, ec);
        }
        if (!Bare) c.Text(label, x, y - 1 * k, 7.5f * k, t.Dim.WithAlpha(0.9f * alpha), TextAlign.Left, false);
    }

}
