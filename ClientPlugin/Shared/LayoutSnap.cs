using System;
using System.Collections.Generic;
using System.Linq;

namespace ProtogenHullView;

/// <summary>
/// The HUD layout editors' snap grid: a dragged card snaps to a 10 px grid (at 1080p), and to other cards' edges and the
/// screen edges when it comes within a few pixels of them, so cards line up and sit edge to edge. Cards may touch but
/// never overlap: a drop that would overlap is pushed to the nearest free side, or the card stays where it was.
/// Sizes go in fixed steps and are labelled in 1080p pixels, so cards can be made the same size by matching numbers.
/// Positions and sizes are screen fractions (0..1) as in PanelLayout.
/// </summary>
public static class LayoutSnap
{
    public struct Rect
    {
        public float X, Y, W, H;
        public Rect(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
        public float Right => X + W;
        public float Bottom => Y + H;
    }

    /// <summary>Grid step and snap distance, in pixels of a 1080p screen.</summary>
    public const float Grid = 10f, Tolerance = 8f;

    /// <summary>The size steps the mouse wheel goes through (panel scale).</summary>
    public static readonly float[] ScaleSteps = { 0.5f, 0.6f, 0.7f, 0.75f, 0.8f, 0.9f, 1f, 1.1f, 1.25f, 1.5f, 1.75f, 2f, 2.5f, 3f };

    /// <summary>The next size step up (dir &gt; 0) or down from the current scale.</summary>
    public static float NextScale(float scale, int dir)
    {
        if (dir > 0) { foreach (var s in ScaleSteps) if (s > scale + 0.001f) return s; return ScaleSteps[ScaleSteps.Length - 1]; }
        for (int i = ScaleSteps.Length - 1; i >= 0; i--) if (ScaleSteps[i] < scale - 0.001f) return ScaleSteps[i];
        return ScaleSteps[0];
    }

    /// <summary>A card's size marking: "100%  260x184" (its size in pixels on a 1080p screen).</summary>
    public static string SizeLabel(float scale, float w1080, float h1080) =>
        Math.Round(scale * 100) + "%  " + Math.Round(w1080) + "x" + Math.Round(h1080);

    /// <summary>Same size on a 1080p screen (to within a pixel)?</summary>
    public static bool Same(float a1080, float b1080) => Math.Abs(a1080 - b1080) < 1.5f;

    /// <summary>
    /// Where a card dragged to (x, y) goes: snapped to the grid, or to a nearby edge, then moved clear of the other cards.
    /// aspect = screen width / height. Null when it can't go there without overlapping (keep it where it was).
    /// </summary>
    public static (float X, float Y)? Place(float x, float y, float w, float h, IList<Rect> others, float aspect)
    {
        float gx = Grid / 1080f / aspect, gy = Grid / 1080f, tx = Tolerance / 1080f / aspect, ty = Tolerance / 1080f;
        var xs = new List<float> { 0, 1 - w };
        var ys = new List<float> { 0, 1 - h };
        foreach (var o in others)
        {
            xs.Add(o.X); xs.Add(o.Right); xs.Add(o.X - w); xs.Add(o.Right - w);
            ys.Add(o.Y); ys.Add(o.Bottom); ys.Add(o.Y - h); ys.Add(o.Bottom - h);
        }
        x = Axis(x, xs, tx, gx, 1 - w);
        y = Axis(y, ys, ty, gy, 1 - h);
        var at = new Rect(x, y, w, h);
        if (!others.Any(o => Overlaps(at, o))) return (x, y);
        // push it out: beside or above/below each card it overlaps, nearest first
        var tries = new List<Rect>();
        foreach (var o in others.Where(o => Overlaps(at, o)))
        {
            tries.Add(new Rect(o.Right, y, w, h)); tries.Add(new Rect(o.X - w, y, w, h));
            tries.Add(new Rect(x, o.Bottom, w, h)); tries.Add(new Rect(x, o.Y - h, w, h));
        }
        var free = tries.Where(t => t.X >= -1e-4f && t.Y >= -1e-4f && t.Right <= 1 + 1e-4f && t.Bottom <= 1 + 1e-4f && !others.Any(o => Overlaps(t, o)))
                        .OrderBy(t => (t.X - x) * (t.X - x) * aspect * aspect + (t.Y - y) * (t.Y - y)).ToList();
        if (free.Count == 0) return null;
        return (free[0].X, free[0].Y);
    }

    /// <summary>The nearest edge within the tolerance, else the grid.</summary>
    private static float Axis(float v, List<float> edges, float tol, float grid, float max)
    {
        float best = float.NaN, d = tol;
        foreach (var e in edges)
            if (e >= -1e-4f && e <= max + 1e-4f && Math.Abs(e - v) <= d) { d = Math.Abs(e - v); best = e; }
        float r = float.IsNaN(best) ? (float)Math.Round(v / grid) * grid : best;
        return Math.Max(0, Math.Min(Math.Max(0, max), r));
    }

    /// <summary>Do two cards overlap? Touching edges doesn't count.</summary>
    public static bool Overlaps(Rect a, Rect b)
    {
        const float e = 1e-4f;
        return a.X < b.Right - e && b.X < a.Right - e && a.Y < b.Bottom - e && b.Y < a.Bottom - e;
    }
}
