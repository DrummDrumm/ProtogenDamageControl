using System;
using System.Collections.Generic;

namespace ProtogenHullView;

/// <summary>
/// Many damage marks on a picture as a few: every mark is painted into a coarse grid over the picture (a cell takes
/// the worst state painted on it), and the grid is read back as filled boxes plus the lines round each lit area.
/// A badly hit ship has hundreds of marks, each five rectangles drawn every frame; merged, the number drawn depends
/// on how ragged the damage is, not on how many blocks are in it, and is capped.
/// After the fill merging in Marigold (github.com/Taeleus/Marigold, MIT, (c) 2026 Taeleus), used with its author's permission.
/// </summary>
public static class MarkMerge
{
    /// <summary>Pictures with more marks than this are merged; fewer are drawn block by block as before.</summary>
    public const int Above = 40;
    /// <summary>Most pieces a picture gets; a coarser grid is tried until it fits.</summary>
    public const int Budget = 600;

    /// <summary>A piece to draw, in fractions (0..1) of the picture. Edge 0: a filled box. Edge 1..4: a line along
    /// the top, bottom, left or right of a lit area: X, Y is where it starts, W or H its length (the other is 0).</summary>
    public struct Piece
    {
        public float X, Y, W, H;
        public HullState S;
        public byte Edge;
    }

    /// <summary>
    /// w, h: the picture's size in pixels. minPx: the least size a mark is drawn at (small blocks are grown to it, as
    /// when drawn one by one). cellPx: the grid's cell size to start from.
    /// </summary>
    public static List<Piece> Merge(List<(float X, float Y, float W, float H, HullState S)> marks, float w, float h, float minPx, float cellPx)
    {
        var list = new List<Piece>();
        if (marks == null || marks.Count == 0 || w <= 0 || h <= 0) return list;
        cellPx = Math.Max(1f, cellPx);
        int cols = Clamp((int)Math.Ceiling(w / cellPx), 4, 160), rows = Clamp((int)Math.Ceiling(h / cellPx), 4, 160);
        while (true)
        {
            list.Clear();
            Build(marks, w, h, minPx, cols, rows, list);
            if (list.Count <= Budget || (cols <= 4 && rows <= 4)) return list;
            cols = Math.Max(4, cols / 2); rows = Math.Max(4, rows / 2);
        }
    }

    private static void Build(List<(float X, float Y, float W, float H, HullState S)> marks, float w, float h, float minPx, int cols, int rows, List<Piece> list)
    {
        var grid = new byte[cols * rows];
        foreach (var m in marks)
        {
            if (m.S <= HullState.Hull) continue;
            float mw = Math.Max(minPx, m.W * w), mh = Math.Max(minPx, m.H * h);
            float mx = m.X * w + (m.W * w - mw) / 2, my = m.Y * h + (m.H * h - mh) / 2;
            int c0 = Clamp((int)Math.Floor(mx / w * cols), 0, cols - 1), c1 = Clamp((int)Math.Ceiling((mx + mw) / w * cols - 1e-4f) - 1, c0, cols - 1);
            int r0 = Clamp((int)Math.Floor(my / h * rows), 0, rows - 1), r1 = Clamp((int)Math.Ceiling((my + mh) / h * rows - 1e-4f) - 1, r0, rows - 1);
            byte s = (byte)m.S;
            for (int y = r0; y <= r1; y++)
                for (int x = c0; x <= c1; x++)
                    if (grid[y * cols + x] < s) grid[y * cols + x] = s;
        }

        // the lit cells as boxes: a run along the row, grown downwards while the rows under it match
        var used = new bool[cols * rows];
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                int i = y * cols + x;
                byte s = grid[i];
                if (s == 0 || used[i]) continue;
                int bw = 1;
                while (x + bw < cols && grid[i + bw] == s && !used[i + bw]) bw++;
                int bh = 1;
                for (; y + bh < rows; bh++)
                {
                    bool same = true;
                    for (int dx = 0; dx < bw && same; dx++)
                    {
                        int o = i + bh * cols + dx;
                        same = grid[o] == s && !used[o];
                    }
                    if (!same) break;
                }
                for (int dy = 0; dy < bh; dy++)
                    for (int dx = 0; dx < bw; dx++) used[i + dy * cols + dx] = true;
                list.Add(new Piece { X = x / (float)cols, Y = y / (float)rows, W = bw / (float)cols, H = bh / (float)rows, S = (HullState)s });
            }

        // the lines round each lit area: runs of cells whose neighbour on that side is in another state
        byte At(int x, int y) => x < 0 || y < 0 || x >= cols || y >= rows ? (byte)0 : grid[y * cols + x];
        for (int y = 0; y < rows; y++)
            for (int side = 0; side < 2; side++)      // top, bottom
            {
                int x = 0;
                while (x < cols)
                {
                    byte s = grid[y * cols + x];
                    if (s == 0 || At(x, side == 0 ? y - 1 : y + 1) == s) { x++; continue; }
                    int e = x + 1;
                    while (e < cols && grid[y * cols + e] == s && At(e, side == 0 ? y - 1 : y + 1) != s) e++;
                    list.Add(new Piece { X = x / (float)cols, Y = (y + side) / (float)rows, W = (e - x) / (float)cols, S = (HullState)s, Edge = (byte)(1 + side) });
                    x = e;
                }
            }
        for (int x = 0; x < cols; x++)
            for (int side = 0; side < 2; side++)      // left, right
            {
                int y = 0;
                while (y < rows)
                {
                    byte s = grid[y * cols + x];
                    if (s == 0 || At(side == 0 ? x - 1 : x + 1, y) == s) { y++; continue; }
                    int e = y + 1;
                    while (e < rows && grid[e * cols + x] == s && At(side == 0 ? x - 1 : x + 1, e) != s) e++;
                    list.Add(new Piece { X = (x + side) / (float)cols, Y = y / (float)rows, H = (e - y) / (float)rows, S = (HullState)s, Edge = (byte)(3 + side) });
                    y = e;
                }
            }
    }

    /// <summary>The filled boxes of a merged set as marks (for what works from marks: the clusters of faults).</summary>
    public static List<(float X, float Y, float W, float H, HullState S)> Fills(List<Piece> pieces)
    {
        var list = new List<(float, float, float, float, HullState)>();
        foreach (var p in pieces) if (p.Edge == 0) list.Add((p.X, p.Y, p.W, p.H, p.S));
        return list;
    }

    /// <summary>
    /// Draws a merged set on a picture at x, y sized w x h pixels: the boxes at fillAlpha, the lines (e pixels thick)
    /// at edgeAlpha; an alpha of 0 leaves that part out.
    /// </summary>
    public static void Draw(ICanvas c, List<Piece> pieces, Func<HullState, HudColor> colour, float x, float y, float w, float h, float e, float fillAlpha, float edgeAlpha)
    {
        foreach (var p in pieces)
        {
            float px = x + p.X * w, py = y + p.Y * h, pw = p.W * w, ph = p.H * h;
            switch (p.Edge)
            {
                case 0: if (fillAlpha > 0) c.Rect(px, py, pw, ph, colour(p.S).WithAlpha(fillAlpha)); break;
                case 1: if (edgeAlpha > 0) c.Rect(px, py, pw, e, colour(p.S).WithAlpha(edgeAlpha)); break;
                case 2: if (edgeAlpha > 0) c.Rect(px, py - e, pw, e, colour(p.S).WithAlpha(edgeAlpha)); break;
                case 3: if (edgeAlpha > 0) c.Rect(px, py, e, ph, colour(p.S).WithAlpha(edgeAlpha)); break;
                default: if (edgeAlpha > 0) c.Rect(px - e, py, e, ph, colour(p.S).WithAlpha(edgeAlpha)); break;
            }
        }
    }

    private static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
}
