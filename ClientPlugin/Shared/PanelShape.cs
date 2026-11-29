using System;
using System.Collections.Generic;

namespace ProtogenHullView;

/// <summary>A panel's outline: square, or with 45 degree corner cuts and an optional title tab (the top edge to the
/// right of the tab drops by Drop, down a 45 degree ramp). Every horizontal line crosses it once, so it fills as bands
/// of rectangles and right triangles without overlaps (overlaps would darken a see-through background).</summary>
public readonly struct PanelShape
{
    public readonly float TL, TR, BR, BL, TabW, Drop;

    public PanelShape(float tl, float tr, float br, float bl, float tabW = 0, float drop = 0)
    {
        TL = tl; TR = tr; BR = br; BL = bl; TabW = tabW; Drop = tabW > 0 ? drop : 0;
    }

    public static readonly PanelShape Square = new PanelShape(0, 0, 0, 0);
    public bool IsSquare => TL <= 0 && TR <= 0 && BR <= 0 && BL <= 0 && Drop <= 0;

    /// <summary>Theme setting values; "auto" picks by the panel frame.</summary>
    public static readonly string[] Names = { "auto", "square", "clipped", "corners", "tab", "slant", "step", "soft" };

    /// <summary>The shape a frame gets with "auto".</summary>
    public static string ForFrame(string frame)
    {
        switch (frame ?? "")
        {
            case "tactical": return "tab";
            case "unn": return "corners";
            case "mcrn": return "slant";
            case "opa": return "step";
            case "corporate": return "soft";
            default: return "clipped";
        }
    }

    /// <summary>The theme's shape for a panel w x h units (the UNN card keeps its own chamfered outline).</summary>
    public static PanelShape Of(HudTheme t, float w, float h)
    {
        string name = t?.Shape ?? "auto";
        if (name == "square") return Square;
        if (PanelRenderer.UnnCard(t)) name = "corners";
        else if (name == "auto" || Array.IndexOf(Names, name) < 0) name = ForFrame(t?.Frame);
        PanelShape s;
        switch (name)
        {
            case "corners": s = new PanelShape(7, 7, 7, 7); break;
            case "tab": s = new PanelShape(8, 6, 12, 0, w * 0.58f, 5); break;
            case "slant": s = new PanelShape(3, 14, 3, 12); break;
            case "step": s = new PanelShape(0, 0, 12, 6, w * 0.46f, 5); break;
            case "soft": s = new PanelShape(4, 4, 4, 4); break;
            default: s = new PanelShape(10, 0, 10, 0); break;
        }
        return s.Fit(w, h);
    }

    /// <summary>Shrinks the cuts so short panels keep their shape.</summary>
    public PanelShape Fit(float w, float h)
    {
        float k = Math.Min(1, Math.Min((h - 2) / Math.Max(1, Math.Max(TL + BL, TR + Drop + BR)), (w - 2) / Math.Max(1, Math.Max(TL + TR, BL + BR))));
        if (k >= 1) return this;
        k = Math.Max(0, k);
        return new PanelShape(TL * k, TR * k, BR * k, BL * k, TabW, Drop * k);
    }

    /// <summary>The left edge at height y.</summary>
    public float Left(float y, float h) => y < TL ? TL - y : y > h - BL ? y - (h - BL) : 0;

    /// <summary>The right edge at height y (w wide).</summary>
    public float Right(float y, float w, float h)
    {
        float x = w;
        if (y > h - BR) x = w - (y - (h - BR));
        else if (Drop > 0 && y < Drop) return Math.Min(TabW + y, w - TR);
        else if (y < Drop + TR) x = w - (Drop + TR - y);
        return x;
    }

    /// <summary>Heights where an edge changes direction.</summary>
    public IEnumerable<float> Breaks(float h)
    {
        yield return TL; yield return Drop; yield return Drop + TR; yield return h - BL; yield return h - BR;
    }

    /// <summary>The outline clockwise from the top left.</summary>
    public List<(float X, float Y)> Outline(float w, float h)
    {
        var p = new List<(float X, float Y)>();
        void Add(float x, float y) { if (p.Count == 0 || Math.Abs(p[p.Count - 1].X - x) + Math.Abs(p[p.Count - 1].Y - y) > 0.01f) p.Add((x, y)); }
        Add(TL, 0);
        if (Drop > 0) { Add(TabW, 0); Add(TabW + Drop, Drop); }
        Add(w - TR, Drop); Add(w, Drop + TR);
        Add(w, h - BR); Add(w - BR, h);
        Add(BL, h); Add(0, h - BL);
        Add(0, TL);
        if (p.Count > 1 && Math.Abs(p[0].X - p[p.Count - 1].X) + Math.Abs(p[0].Y - p[p.Count - 1].Y) <= 0.01f) p.RemoveAt(p.Count - 1);
        return p;
    }

    /// <summary>Calls rect(x, y, w, h) and tri(x, y, side, corner) to fill the part between heights y0 and y1, where
    /// corner is the right angle's corner: 0 bottom left, 1 top left, 2 top right, 3 bottom right.</summary>
    public void Fill(float w, float h, float y0, float y1, Action<float, float, float, float> rect, Action<float, float, float, int> tri)
    {
        y0 = Math.Max(0, y0); y1 = Math.Min(h, y1);
        var ys = new List<float> { y0, y1 };
        foreach (float b in Breaks(h)) if (b > y0 && b < y1) ys.Add(b);
        ys.Sort();
        for (int i = 0; i + 1 < ys.Count; i++)
        {
            float a = ys[i], b = ys[i + 1], hb = b - a;
            if (hb < 0.01f) continue;
            float m = (a + b) / 2, q = hb / 4;
            float ls = Math.Sign(Math.Round(Left(m + q, h) - Left(m, h), 4)), rs = Math.Sign(Math.Round(Right(m + q, w, h) - Right(m, w, h), 4));
            float l0 = Left(m, h) - ls * hb / 2, l1 = Left(m, h) + ls * hb / 2;
            float r0 = Right(m, w, h) - rs * hb / 2, r1 = Right(m, w, h) + rs * hb / 2;
            float xa = Math.Max(l0, l1), xb = Math.Min(r0, r1);
            if (xb > xa) rect(xa, a, xb - xa, hb);
            if (ls < 0) tri(l1, a, hb, 3);
            else if (ls > 0) tri(l0, a, hb, 2);
            if (rs < 0) tri(r1, a, hb, 1);
            else if (rs > 0) tri(r0, a, hb, 0);
        }
    }

    /// <summary>The rotation that turns the game's right triangle sprite (right angle bottom left) to put its right
    /// angle in a corner (0 bottom left, 1 top left, 2 top right, 3 bottom right).</summary>
    public static float Rotation(int corner) => corner * (float)(Math.PI / 2);
}
