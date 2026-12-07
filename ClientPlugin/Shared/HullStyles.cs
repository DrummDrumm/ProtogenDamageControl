using System;
using System.Collections.Generic;

namespace ProtogenHullView;

/// <summary>
/// The damage panel's styles for the ship's pictures. Every style draws the same pictures (the ship's own line art, made
/// from its blocks' models); a style only changes the colours, what's behind them and how damage is marked:
///  Classic   - the theme's colours, faults as lit boxes (the original look).
///  Scan      - a damage scan: pale gold lines on black over a fine grid, the hull shaded dark, damaged sections flooded
///              red and ringed.
///  Blueprint - white lines on a deep blue glow with a faint grid, the ship's name across the lower part.
///  Tactical  - olive plates with bright edges inside range arcs, cross hairs and corner brackets, on a dot grid.
///  Radar     - a dense mint-white composite scan on black under a grid of yellow + marks.
///  Deck      - a cyan deck plan: the hull's outline, dashed deck lines, damage as orange bars across the hull with
///              callouts naming the decks.
/// Auto picks from the theme: UNN and Corporate get Deck, MCRN Tactical, OPA Radar, the rest Classic.
/// </summary>
public static partial class HullRenderer
{
    public enum ShipStyle { Classic, Scan, Blueprint, Tactical, Radar, Deck }

    public static readonly string[] StyleNames = { "auto", "classic", "scan", "blueprint", "tactical", "radar", "deck" };

    /// <summary>The style setting ("auto" or one of StyleNames). Set from the settings.</summary>
    public static string StyleName = "auto";

    /// <summary>The ship look ("lines", "blend", "xray", "glow", "streak") that suits a style best; null = leave it.</summary>
    public static string ShipLookFor(string style)
    {
        switch ((style ?? "").ToLowerInvariant())
        {
            case "scan": return "lines";
            case "tactical": return "xray";
            case "blueprint": return "glow";
            case "radar": return "streak";
            case "deck": return "lines";
            default: return null;
        }
    }

    public static string NormalizeStyle(string s)
    {
        s = (s ?? "").Trim().ToLowerInvariant();
        return Array.IndexOf(StyleNames, s) >= 0 ? s : "auto";
    }

    public static ShipStyle StyleFor(HudTheme t)
    {
        switch (NormalizeStyle(StyleName))
        {
            case "classic": return ShipStyle.Classic;
            case "scan": return ShipStyle.Scan;
            case "blueprint": return ShipStyle.Blueprint;
            case "tactical": return ShipStyle.Tactical;
            case "radar": return ShipStyle.Radar;
            case "deck": return ShipStyle.Deck;
        }
        switch (t?.Frame ?? "")
        {
            case "unn": case "corporate": return ShipStyle.Deck;
            case "mcrn": return ShipStyle.Tactical;
            case "opa": return ShipStyle.Radar;
            default: return ShipStyle.Classic;
        }
    }

    private sealed class Palette
    {
        public HudColor Bg, Line, Fill, Grid, Text, Hit, Off, Lost, Ring;
        /// <summary>The blueprint backdrop's glow.</summary>
        public HudColor Glow = new HudColor(40, 84, 200);
        public float BgA = 0.9f, FillA;
    }

    private static Palette PaletteOf(ShipStyle s, HudTheme t)
    {
        switch (s)
        {
            case ShipStyle.Scan:
                return new Palette
                {
                    Bg = new HudColor(8, 10, 14), Line = new HudColor(246, 228, 168), Fill = new HudColor(46, 54, 34), FillA = 0.6f,
                    Grid = new HudColor(70, 82, 70), Text = new HudColor(246, 228, 168),
                    Hit = new HudColor(232, 52, 52), Off = new HudColor(240, 160, 60), Lost = new HudColor(255, 70, 80), Ring = new HudColor(255, 200, 196)
                };
            case ShipStyle.Blueprint:
                return new Palette
                {
                    Bg = new HudColor(8, 22, 78), Line = new HudColor(236, 242, 255), Fill = new HudColor(255, 255, 255), FillA = 0.05f,
                    Grid = new HudColor(150, 180, 255), Text = new HudColor(222, 228, 238),
                    Hit = new HudColor(255, 128, 92), Off = new HudColor(255, 214, 96), Lost = new HudColor(255, 72, 72), Ring = new HudColor(255, 128, 92)
                };
            case ShipStyle.Tactical:
                return new Palette
                {
                    Bg = new HudColor(9, 11, 5), Line = new HudColor(214, 224, 150), Fill = new HudColor(176, 190, 112), FillA = 0.22f,
                    Grid = new HudColor(200, 190, 64), Text = new HudColor(214, 224, 150),
                    Hit = new HudColor(242, 96, 50), Off = new HudColor(236, 204, 72), Lost = new HudColor(255, 58, 58), Ring = new HudColor(242, 96, 50)
                };
            case ShipStyle.Radar:
                return new Palette
                {
                    Bg = new HudColor(6, 9, 8), Line = new HudColor(222, 246, 232), Fill = new HudColor(222, 246, 232), FillA = 0f,
                    Grid = new HudColor(214, 192, 70), Text = new HudColor(222, 246, 232),
                    Hit = new HudColor(255, 92, 80), Off = new HudColor(255, 200, 80), Lost = new HudColor(255, 48, 48), Ring = new HudColor(255, 92, 80)
                };
            case ShipStyle.Deck:
                return new Palette
                {
                    // in the theme's own colours: its main colour for every line, the hull a dark wash of it
                    Bg = t?.Background ?? new HudColor(5, 14, 26), Line = t?.Main ?? new HudColor(38, 200, 242),
                    Fill = t == null ? new HudColor(12, 44, 78) : Mix(t.Background, t.Main, 0.16f), FillA = 0.55f,
                    Grid = t?.Main ?? new HudColor(38, 200, 242), Text = t?.Main ?? new HudColor(38, 200, 242),
                    Hit = new HudColor(255, 132, 92), Off = new HudColor(255, 206, 84), Lost = new HudColor(255, 64, 64), Ring = new HudColor(255, 132, 92)
                };
            default: return null;
        }
    }

    private static ShipStyle cur;
    private static Palette pal;
    private static float bodyX, bodyY, bodyW, bodyH;
    private static bool severalViews;

    /// <summary>A fault's colour in the current style (the theme's in Classic).</summary>
    public static HudColor MarkColor(HudTheme t, HullState s)
    {
        if (!UseShip || ShipSchematic.Current == null || !ShipSchematic.Current.HasPictures) return HullTracker.Color(t, s);
        var p = PaletteOf(StyleFor(t), t);
        if (p == null) return HullTracker.Color(t, s);
        return s == HullState.Missing ? p.Lost : s == HullState.Offline ? p.Off : s == HullState.Damaged ? p.Hit : p.Line;
    }

    /// <summary>The ship's look is the outline (set with UseShip from the settings).</summary>
    public static bool OutlineLook;

    private static HudColor Mix(HudColor a, HudColor b, float f) =>
        new HudColor((byte)(a.R + (b.R - a.R) * f), (byte)(a.G + (b.G - a.G) * f), (byte)(a.B + (b.B - a.B) * f));

    private static HudColor Mark(HullState s) => s == HullState.Missing ? pal.Lost : s == HullState.Offline ? pal.Off : pal.Hit;

    // ------------------------------------------------------------------ behind and over the pictures

    /// <summary>Leave out the solid colour of the panel background pattern (its grid, arcs and marks stay). Set before drawing.</summary>
    public static bool Transparent;

    /// <summary>Every panel background: "theme" = the one the theme comes with, "none", the themes' own (grid and the two
    /// noise pictures) and the styles' (scan to deck). Any of them can go on any theme.</summary>
    public static readonly string[] PatternNames = { "theme", "none", "grid", "static", "blocks", "scan", "blueprint", "tactical", "radar", "deck" };
    public static readonly string[] PatternLabels = { "Theme's own", "None", "Grid", "Noise - static", "Noise - blocks", "Scan", "Blueprint", "Tactical", "Radar", "Deck" };

    /// <summary>Which background the panels get. Set from the settings.</summary>
    public static string Pattern = "theme";

    /// <summary>How strongly the pattern shows, 0.1 to 1.</summary>
    public static float PatternStrength = 0.6f;

    /// <summary>The same two for the readouts (the rows of text under and beside the ship's pictures).</summary>
    public static string InfoPattern = "theme";
    public static float InfoPatternStrength = 0.6f;

    public static string NormalizePattern(string s)
    {
        s = (s ?? "").Trim().ToLowerInvariant();
        if (s == "off") s = "none";
        return Array.IndexOf(PatternNames, s) >= 0 ? s : "theme";
    }

    /// <summary>Draws a style's background (scan to deck) over a panel's body (pixels). Nothing for the other choices,
    /// which the panel renderer draws itself.</summary>
    public static void PanelPattern(ICanvas c, HudTheme t, string name, float strength, float x, float y, float w, float h, float k, float alpha, bool fill)
    {
        if (w <= 0 || h <= 0 || !Enum.TryParse(name, true, out ShipStyle style) || style == ShipStyle.Classic) return;
        float s = Math.Max(0.1f, Math.Min(1f, strength));
        // a picked background is drawn in the theme's colours, whatever style it comes from
        var p = PaletteOf(style, t);
        if (p != null && t != null) { p.Bg = t.Background; p.Grid = t.Main; p.Line = t.Main; p.Glow = Mix(t.Background, t.Main, 0.45f); }
        Backdrop(c, style, p, x, y, w, h, k, alpha * s, fill && !Transparent);
    }

    private static void Backdrop(ICanvas c, ShipStyle cur, Palette pal, float x, float y, float w, float h, float k, float alpha, bool fill)
    {
        if (pal == null) return;
        float th = Math.Max(1f, 0.7f * k);
        if (fill) c.Rect(x, y, w, h, pal.Bg.WithAlpha(pal.BgA * alpha));
        switch (cur)
        {
            case ShipStyle.Scan:
            {
                // a fine square grid
                var g = pal.Grid.WithAlpha(0.16f * alpha);
                float step = 8 * k;
                for (float gx = x + step; gx < x + w; gx += step) c.Rect(gx, y, Math.Max(1, 0.5f * k), h, g);
                for (float gy = y + step; gy < y + h; gy += step) c.Rect(x, gy, w, Math.Max(1, 0.5f * k), g);
                break;
            }
            case ShipStyle.Blueprint:
            {
                // a glow brighter towards the middle, then a faint drafting grid
                var mid = pal.Glow;
                for (int i = 0; i < 10; i++)
                {
                    float f = 1 - i / 10f;
                    c.Shape(HudShape.Circle, x + w * (1 - f) / 2, y + h * (1 - f) / 2, w * f, h * f, mid.WithAlpha(0.13f * alpha));
                }
                var g = pal.Grid.WithAlpha(0.07f * alpha);
                float step = 16 * k;
                for (float gx = x + step; gx < x + w; gx += step) c.Rect(gx, y, Math.Max(1, 0.5f * k), h, g);
                for (float gy = y + step; gy < y + h; gy += step) c.Rect(x, gy, w, Math.Max(1, 0.5f * k), g);
                break;
            }
            case ShipStyle.Tactical:
            {
                var dot = pal.Grid.WithAlpha(0.35f * alpha);
                float step = 14 * k;
                for (float gx = x + step / 2; gx < x + w; gx += step)
                    for (float gy = y + step / 2; gy < y + h; gy += step) c.Rect(gx, gy, Math.Max(1, 0.8f * k), Math.Max(1, 0.8f * k), dot);
                var arc = pal.Grid.WithAlpha(0.75f * alpha);
                float cx = x + w / 2, cy = y + h / 2;
                // two range arcs, open top and bottom where the ship runs through
                foreach (float rr in new[] { 0.46f, 0.40f })
                {
                    float rx = w * rr, ry = h * rr;
                    for (int i = 0; i < 90; i++)
                    {
                        double a = i * Math.PI * 2 / 90;
                        if (Math.Abs(Math.Cos(a)) < 0.3) continue;
                        c.Rect(cx + rx * (float)Math.Cos(a), cy + ry * (float)Math.Sin(a), 1.4f * k, th, arc);
                    }
                }
                // cross hairs at the sides, ticks top and bottom, corner brackets
                c.Rect(x + w * 0.02f, cy, w * 0.12f, th, arc); c.Rect(x + w * 0.86f, cy, w * 0.12f, th, arc);
                c.Rect(x + w * 0.08f - 2 * k, cy - 2 * k + th / 2, 4 * k, 4 * k, pal.Grid.WithAlpha(alpha));
                c.Rect(x + w * 0.92f - 2 * k, cy - 2 * k + th / 2, 4 * k, 4 * k, pal.Grid.WithAlpha(alpha));
                c.Rect(cx - th / 2, y + 1 * k, th, 6 * k, arc); c.Rect(cx - th / 2, y + h - 7 * k, th, 6 * k, arc);
                float L = 12 * k, m = 4 * k;
                foreach (var (bx, by, sx, sy) in new[] { (x + m, y + m, 1, 1), (x + w - m, y + m, -1, 1), (x + m, y + h - m, 1, -1), (x + w - m, y + h - m, -1, -1) })
                {
                    c.Rect(sx > 0 ? bx : bx - L, sy > 0 ? by : by - th, L, th, arc);
                    c.Rect(sx > 0 ? bx : bx - th, sy > 0 ? by : by - L, th, L, arc);
                }
                break;
            }
            case ShipStyle.Radar:
            {
                var mark = pal.Grid.WithAlpha(0.85f * alpha);
                float step = 22 * k, arm = 2.6f * k;
                for (float gx = x + step / 2; gx < x + w; gx += step)
                    for (float gy = y + step / 2; gy < y + h; gy += step)
                    {
                        c.Rect(gx - arm, gy - th / 2, 2 * arm, th, mark);
                        c.Rect(gx - th / 2, gy - arm, th, 2 * arm, mark);
                    }
                break;
            }
            case ShipStyle.Deck:
            {
                // faint deck lines across, and a thin frame line down the left, like a monitor's edge
                for (float gy = y + 12 * k; gy < y + h - 4 * k; gy += 12 * k) c.Rect(x + 6 * k, gy, w - 12 * k, Math.Max(1, 0.5f * k), pal.Line.WithAlpha(0.12f * alpha));
                c.Rect(x + 3 * k, y + 6 * k, th, h - 12 * k, pal.Line.WithAlpha(0.35f * alpha));
                c.Rect(x, y + h - th, w, th, pal.Line.WithAlpha(0.35f * alpha));
                break;
            }
        }
    }

    private static void Overlay(ICanvas c, HudTheme t, float x, float y, float w, float h, float k, float alpha)
    {
        if (pal == null) return;
        switch (cur)
        {
            case ShipStyle.Scan:
                // at the top, clear of the labels under the ship
                c.Text("ANALYSIS", x + 4 * k, y + 2 * k, 8 * k, pal.Text.WithAlpha(0.95f * alpha), TextAlign.Left, true);
                break;
            case ShipStyle.Radar:
                c.Text("COMPOSITE SCAN", x + 4 * k, y + 2 * k, 8 * k, pal.Text.WithAlpha(0.9f * alpha), TextAlign.Left, true);
                break;
            case ShipStyle.Blueprint:
            {
                // the ship's name, wide and spaced, across the lower part (over the ship, like a poster)
                string name = (ShipIdentity.Ship ?? "").Trim().ToUpperInvariant();
                if (name.Length == 0) break;
                if (name.Length > 22) name = name.Substring(0, 22);
                string spaced = string.Join(" ", name.ToCharArray());
                float px = Math.Min(h * 0.11f, 26 * k);
                while (px > 6 * k && c.TextWidth(spaced, px, false) > w * 0.92f) px *= 0.9f;
                // tall pictures: across the lower part, over the ship; wide ones: along the bottom, under it
                float ty = h >= w * 0.8f ? y + h * 0.74f - px / 2 : y + h - px - 3 * k;
                c.Text(spaced, x + w / 2, ty, px, pal.Text.WithAlpha(0.92f * alpha), TextAlign.Center, false);
                break;
            }
        }
    }

    // ------------------------------------------------------------------ one picture in a style

    private static void StyledPicture(ICanvas c, HudTheme t, string img, List<(float X, float Y, float W, float H, HullState S)> marks,
                                      ShipSchematic.View view, string label, float x, float y, float w, float h, float k, float alpha)
    {
        var fill = view?.Fill;
        bool hasFill = fill != null && fill.Count > 0;
        // a badly hit ship: the marks as a few lit areas (and the clusters worked out from those, not from every block)
        var merged = marks.Count > MarkMerge.Above ? MarkMerge.Merge(marks, w, h, 3 * k, 4 * k) : null;
        var clusters = Clusters(merged != null ? MarkMerge.Fills(merged) : marks, x, y, w, h, k);

        // the hull, shaded where the blocks are
        if (hasFill && pal.FillA > 0)
        {
            var fc = pal.Fill.WithAlpha(pal.FillA * alpha);
            foreach (var f in fill) RunRect(c, f, x, y, w, h, fc);
        }

        if (cur == ShipStyle.Scan && hasFill)
        {
            // damaged sections flooded red: the hull around each cluster of faults
            float pad = 0.05f * Math.Max(w, h);
            foreach (var cl in clusters)
            {
                var col = Mark(cl.Worst).WithAlpha(0.5f * alpha);
                foreach (var f in fill)
                {
                    float fy0 = y + f.Y0 * h, fy1 = y + f.Y1 * h, fx0 = x + f.X0 * w, fx1 = x + f.X1 * w;
                    float iy0 = Math.Max(fy0, cl.Y0 - pad), iy1 = Math.Min(fy1, cl.Y1 + pad), ix0 = Math.Max(fx0, cl.X0 - pad), ix1 = Math.Min(fx1, cl.X1 + pad);
                    if (iy1 > iy0 && ix1 > ix0) c.Rect(ix0, iy0, ix1 - ix0, iy1 - iy0, col);
                }
            }
        }

        if (cur == ShipStyle.Deck && hasFill) DeckLines(c, view, x, y, w, h, k, alpha);

        // the outline look is drawn in the theme's colour whatever the style
        var lineCol = OutlineLook ? t.Main : pal.Line;
        if (img.Length > 0) c.Image(img, x, y, w, h, LineColor(lineCol).WithAlpha((OutlineLook ? 1f : 0.95f) * alpha));

        float min = 3 * k, e = Math.Max(1, 0.7f * k);
        switch (cur)
        {
            case ShipStyle.Scan:
            {
                // the hit blocks lit red, then rings round the worst places
                if (merged != null) MarkMerge.Draw(c, merged, Mark, x, y, w, h, e, 0.6f * alpha, 0);
                else foreach (var m in marks)
                {
                    float mw = Math.Max(min, m.W * w), mh = Math.Max(min, m.H * h);
                    c.Rect(x + m.X * w + (m.W * w - mw) / 2, y + m.Y * h + (m.H * h - mh) / 2, mw, mh, Mark(m.S).WithAlpha(0.6f * alpha));
                }
                int n = 0;
                foreach (var cl in clusters)
                {
                    if (n++ >= 5) break;
                    float r = Math.Max(8 * k, (float)Math.Sqrt((cl.X1 - cl.X0) * (cl.X1 - cl.X0) + (cl.Y1 - cl.Y0) * (cl.Y1 - cl.Y0)) * 0.65f);
                    float cx = (cl.X0 + cl.X1) / 2, cy = (cl.Y0 + cl.Y1) / 2;
                    var rc = cl.Worst == HullState.Missing ? pal.Lost : pal.Ring;
                    // a bold ring: a few rings stepped inwards
                    for (int i = 0; i < 4; i++)
                    {
                        float d = i * 0.55f * k;
                        c.Shape(HudShape.Ring, cx - r + d, cy - r + d, 2 * (r - d), 2 * (r - d), rc.WithAlpha((i == 0 ? 0.95f : 0.8f) * alpha));
                    }
                }
                break;
            }
            case ShipStyle.Deck:
                DeckBars(c, view, clusters, x, y, w, h, k, alpha);
                break;
            default:
            {
                // Blueprint, Tactical, Radar: the block outlined in the fault's colour, lightly filled
                if (merged != null) MarkMerge.Draw(c, merged, Mark, x, y, w, h, e, 0.3f * alpha, 0.95f * alpha);
                else foreach (var m in marks)
                {
                    var col = Mark(m.S);
                    float mw = Math.Max(min, m.W * w), mh = Math.Max(min, m.H * h);
                    float mx = x + m.X * w + (m.W * w - mw) / 2, my = y + m.Y * h + (m.H * h - mh) / 2;
                    c.Rect(mx, my, mw, mh, col.WithAlpha((mw * mh > 200 * k * k ? 0.22f : 0.45f) * alpha));
                    var ec = col.WithAlpha(0.95f * alpha);
                    c.Rect(mx, my, mw, e, ec); c.Rect(mx, my + mh - e, mw, e, ec); c.Rect(mx, my, e, mh, ec); c.Rect(mx + mw - e, my, e, mh, ec);
                }
                break;
            }
        }
        if (cur != ShipStyle.Deck && cur != ShipStyle.Blueprint)
            c.Text(label, x, y - 1 * k, 7.5f * k, pal.Text.WithAlpha(0.75f * alpha), TextAlign.Left, false);
    }

    private static void RunRect(ICanvas c, (float Y0, float Y1, float X0, float X1) f, float x, float y, float w, float h, HudColor col)
    {
        // whole pixels, so the rows meet without seams
        float x0 = (float)Math.Round(x + f.X0 * w), x1 = (float)Math.Round(x + f.X1 * w), y0 = (float)Math.Round(y + f.Y0 * h), y1 = (float)Math.Round(y + f.Y1 * h);
        if (x1 > x0 && y1 > y0) c.Rect(x0, y0, x1 - x0, y1 - y0, col);
    }

    private struct Cluster
    {
        public float X0, Y0, X1, Y1;
        public HullState Worst;
        public int Count;
    }

    /// <summary>Faults close together (in pixels) as one place, biggest first.</summary>
    private static List<Cluster> Clusters(List<(float X, float Y, float W, float H, HullState S)> marks, float x, float y, float w, float h, float k)
    {
        var list = new List<Cluster>();
        float join = 10 * k;
        foreach (var m in marks)
        {
            var cl = new Cluster { X0 = x + m.X * w, Y0 = y + m.Y * h, X1 = x + (m.X + m.W) * w, Y1 = y + (m.Y + m.H) * h, Worst = m.S, Count = 1 };
            bool merged = true;
            while (merged)
            {
                merged = false;
                for (int i = 0; i < list.Count; i++)
                {
                    var o = list[i];
                    if (o.X0 - join > cl.X1 || cl.X0 - join > o.X1 || o.Y0 - join > cl.Y1 || cl.Y0 - join > o.Y1) continue;
                    cl.X0 = Math.Min(cl.X0, o.X0); cl.Y0 = Math.Min(cl.Y0, o.Y0); cl.X1 = Math.Max(cl.X1, o.X1); cl.Y1 = Math.Max(cl.Y1, o.Y1);
                    if (o.Worst > cl.Worst) cl.Worst = o.Worst;
                    cl.Count += o.Count;
                    list.RemoveAt(i);
                    merged = true;
                    break;
                }
            }
            list.Add(cl);
        }
        list.Sort((a, b) => b.Count != a.Count ? b.Count.CompareTo(a.Count) : b.Worst.CompareTo(a.Worst));
        return list;
    }

    // ------------------------------------------------------------------ Deck: deck lines, bars, callouts

    /// <summary>Decks are counted along the ship's long side (the picture's longer side), 12 of them, from the nose.</summary>
    private const int Decks = 12;

    /// <summary>The silhouette's extent across the ship at a point along it (fractions); null where there's no ship.</summary>
    private static (float Lo, float Hi)? Across(ShipSchematic.View v, bool tall, float at)
    {
        float lo = 2, hi = -1;
        foreach (var f in v.Fill)
        {
            if (tall ? at >= f.Y0 && at < f.Y1 : at >= f.X0 && at < f.X1)
            {
                lo = Math.Min(lo, tall ? f.X0 : f.Y0);
                hi = Math.Max(hi, tall ? f.X1 : f.Y1);
            }
        }
        return hi < 0 ? ((float, float)?)null : (lo, hi);
    }

    private static void DeckLines(ICanvas c, ShipSchematic.View v, float x, float y, float w, float h, float k, float alpha)
    {
        bool tall = h >= w;
        var col = pal.Line.WithAlpha(0.3f * alpha);
        float th = Math.Max(1f, 0.6f * k), dash = 3 * k, gap = 2.5f * k;
        for (int d = 1; d < Decks; d++)
        {
            float at = d / (float)Decks;
            var span = Across(v, tall, at);
            if (span == null) continue;
            if (tall)
            {
                float yy = y + at * h, x0 = x + span.Value.Lo * w + 1.5f * k, x1 = x + span.Value.Hi * w - 1.5f * k;
                for (float dx = x0; dx < x1; dx += dash + gap) c.Rect(dx, yy, Math.Min(dash, x1 - dx), th, col);
            }
            else
            {
                float xx = x + at * w, y0 = y + span.Value.Lo * h + 1.5f * k, y1 = y + span.Value.Hi * h - 1.5f * k;
                for (float dy = y0; dy < y1; dy += dash + gap) c.Rect(xx, dy, th, Math.Min(dash, y1 - dy), col);
            }
        }
    }

    private static void DeckBars(ICanvas c, ShipSchematic.View v, List<Cluster> clusters, float x, float y, float w, float h, float k, float alpha)
    {
        bool tall = h >= w;
        int shown = 0;
        var used = new List<(float X0, float Y0, float X1, float Y1)>();
        bool Free(float x0, float y0, float x1, float y1)
        {
            foreach (var u in used) if (x0 < u.X1 + 3 * k && u.X0 < x1 + 3 * k && y0 < u.Y1 + 2 * k && u.Y0 < y1 + 2 * k) return false;
            return true;
        }
        foreach (var cl in clusters)
        {
            var col = Mark(cl.Worst);
            // the bar: across the hull where the fault is, inset from the outline
            float mid = tall ? ((cl.Y0 + cl.Y1) / 2 - y) / h : ((cl.X0 + cl.X1) / 2 - x) / w;
            var span = v != null && v.Fill.Count > 0 ? Across(v, tall, Math.Max(0, Math.Min(0.999f, mid))) : null;
            float lo = span?.Lo ?? (tall ? (cl.X0 - x) / w : (cl.Y0 - y) / h), hi = span?.Hi ?? (tall ? (cl.X1 - x) / w : (cl.Y1 - y) / h);
            float inset = (hi - lo) * 0.18f;
            lo += inset; hi -= inset;
            float thick = Math.Max(3 * k, Math.Min(6 * k, tall ? cl.Y1 - cl.Y0 : cl.X1 - cl.X0));
            float bx, by, bw, bh;
            if (tall) { bx = x + lo * w; bw = Math.Max(4 * k, (hi - lo) * w); bh = thick; by = (cl.Y0 + cl.Y1) / 2 - bh / 2; }
            else { by = y + lo * h; bh = Math.Max(4 * k, (hi - lo) * h); bw = thick; bx = (cl.X0 + cl.X1) / 2 - bw / 2; }
            c.Rect(bx, by, bw, bh, col.WithAlpha(0.92f * alpha));

            // with several pictures a leader would run across the others: the bars alone mark the damage
            if (shown >= 3 || severalViews) continue;
            // the callout: a dashed leader out to the side of the panel, the decks it covers and what's wrong
            int d0 = DeckOf(tall ? (cl.Y0 - y) / h : (cl.X0 - x) / w), d1 = DeckOf(tall ? (cl.Y1 - y) / h : (cl.X1 - x) / w);
            string what = cl.Worst == HullState.Missing ? "BLOCKS LOST" : cl.Worst == HullState.Offline ? "SYSTEMS OFFLINE" : "HULL DAMAGE";
            string decks = d0 == d1 ? "DECK " + d0.ToString("00") : "DECK " + d0.ToString("00") + "-" + d1.ToString("00");
            var tc = col.WithAlpha(alpha);
            float th = Math.Max(1f, 0.7f * k), dash = 3 * k, gap = 2 * k, px = 7 * k;
            // a picture with place labels keeps them under it (wide) or to its right (tall): damage goes the other way
            bool forced = Labelled(v);
            bool left = forced || shown % 2 == 0;
            float lw = Math.Max(c.TextWidth(what, px, false), c.TextWidth(decks, px, false));
            // the label's box on one side or the other; the first side that's free
            (float, float, float, float) Box(bool l)
            {
                if (tall)
                {
                    float ly0 = (tall ? (cl.Y0 + cl.Y1) / 2 : 0) - 2 * px - 2 * k;
                    float tx0 = l ? bodyX + 6 * k : bodyX + bodyW - 4 * k - lw;
                    return (tx0, ly0, tx0 + lw, ly0 + 2 * px + 1 * k);
                }
                float lx0 = (cl.X0 + cl.X1) / 2;
                float ty0 = l ? bodyY + 7 * k : bodyY + bodyH - 2 * px - 4 * k;
                float tx = lx0 < bodyX + bodyW * 0.3f ? lx0 - 2 * k : lx0 > bodyX + bodyW * 0.7f ? lx0 + 2 * k - lw : lx0 - lw / 2;
                return (tx, ty0, tx + lw, ty0 + 2 * px + 1 * k);
            }
            var b0 = Box(left);
            if (!Free(b0.Item1, b0.Item2, b0.Item3, b0.Item4))
            {
                if (forced) continue;
                left = !left;
                b0 = Box(left);
                if (!Free(b0.Item1, b0.Item2, b0.Item3, b0.Item4)) continue;
            }
            used.Add(b0);
            if (tall)
            {
                float ly = by + bh / 2, from = left ? bx - 2 * k : bx + bw + 2 * k, to = left ? bodyX + 6 * k : bodyX + bodyW - 4 * k;
                float a = Math.Min(from, to), b = Math.Max(from, to);
                for (float d = a; d < b; d += dash + gap) c.Rect(d, ly, Math.Min(dash, b - d), th, tc);
                var align = left ? TextAlign.Left : TextAlign.Right;
                c.Text(what, to, ly - px - 2 * k - px, px, tc, align, false);
                c.Text(decks, to, ly - px - 1 * k, px, tc, align, false);
            }
            else
            {
                float lx = bx + bw / 2, from = left ? by - 2 * k : by + bh + 2 * k, to = left ? bodyY + 2 * px + 9 * k : bodyY + bodyH - 2 * px - 4 * k;
                float a = Math.Min(from, to), b = Math.Max(from, to);
                for (float d = a; d < b; d += dash + gap) c.Rect(lx, d, th, Math.Min(dash, b - d), tc);
                float ty = left ? to - 2 * px - 2 * k : to + 2 * k;
                var align = lx < bodyX + bodyW * 0.3f ? TextAlign.Left : lx > bodyX + bodyW * 0.7f ? TextAlign.Right : TextAlign.Center;
                float tx = align == TextAlign.Left ? lx - 2 * k : align == TextAlign.Right ? lx + 2 * k : lx;
                c.Text(what, tx, ty, px, tc, align, false);
                c.Text(decks, tx, ty + px + 1 * k, px, tc, align, false);
            }
            shown++;
        }
    }

    private static int DeckOf(float frac) => Math.Max(1, Math.Min(Decks, (int)Math.Floor(Math.Max(0, frac) * Decks) + 1));
}
