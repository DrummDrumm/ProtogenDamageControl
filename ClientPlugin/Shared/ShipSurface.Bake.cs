using System;
using System.Collections.Generic;

namespace ProtogenHullView;

/// <summary>
/// The ship's surfaces and lines placed in the grid once, for the graphics card (GpuHull): the same pieces the software
/// drawing places again for every angle (Pieces), as plain arrays. Nothing here depends on the angle, so one bake
/// serves every picture of the ship until its blocks change.
/// </summary>
internal static partial class ShipSurface
{
    // the software drawing's numbers, for the shaders (kept here so the two can't drift apart)
    internal const float KSil = Sil, KStep = Step, KFold = Fold, KFill = Fill, KExposure = Exposure, KStepCells = StepCells, KFoldDot = FoldDot, KBias = Bias, KThinCells = Raster.ThinCellsK;

    /// <summary>Floats per line corner: x, y, z (grid cells), kind (0 armour plate, 1 model, 2 box), how crowded the
    /// model's lines are (line metres per square metre and grid cell; 0 = not counted), and 1 for a fitting on the outside.</summary>
    internal const int LineFloats = 6;

    internal sealed class Baked
    {
        /// <summary>Surfaces: corner points (x, y, z each, grid cells) and triangles (three corner numbers each), in pieces
        /// small enough for one buffer each.</summary>
        public readonly List<(float[] Pos, int[] Idx)> Surfaces = new List<(float[], int[])>();
        /// <summary>Lines: two corners each, LineFloats floats a corner.</summary>
        public readonly List<float[]> Lines = new List<float[]>();
        public double[] Lo = { 0, 0, 0 }, Hi = { 0, 0, 0 };
        public int Triangles, LineCount, Pieces;
    }

    private const int MaxCorners = 1500000, MaxIndices = 6000000, MaxLineFloats = 600000 * 2 * LineFloats;

    /// <summary>The picture's size for a view from any angle, as RenderMany works it out.</summary>
    internal static void Frame(ShipWireframe.TurnView turn, int maxPx, out float cell, out int pad, out int W, out int H, out int sub)
    {
        sub = maxPx > 1400 ? 1 : 2;
        cell = (float)Math.Floor(Math.Max(2, Math.Min(160, (maxPx - 10) / Math.Max((float)turn.Na, (float)turn.Nd))) * 4) / 4;
        pad = 4; W = (int)Math.Ceiling((float)turn.Na * cell) + 2 * pad; H = (int)Math.Ceiling((float)turn.Nd * cell) + 2 * pad;
    }

    /// <summary>
    /// The line strengths of one pass of a basis look from an angle, by kind (plate, model, box), and whether only the
    /// fittings on the outside are drawn; null when the look has no such pass. through: the lines hidden by the hull.
    /// The same numbers RenderMany uses (no kinds picked out).
    /// </summary>
    internal static float[] TurnPass(ShipWireframe.Look basis, bool through)
    {
        float lw = TurnLines;
        switch (basis)
        {
            case ShipWireframe.Look.Lines:
                return through ? null : new[] { PlateLine * lw, DetailLine * lw, BoxLine * lw, 0 };
            case ShipWireframe.Look.Blend:
                return through ? new[] { 0, FittingsThrough, 0, 1f } : new[] { PlateLine * lw, DetailLine * 2.2f * lw, BoxLine * lw, 0 };
            case ShipWireframe.Look.Xray:
            {
                float t = lw * XrayThrough * XrayTurnThrough;
                return through ? new[] { 0, DetailLine * t, BoxLine * t, 0 } : new[] { PlateLine * lw * XraySeen, DetailLine * lw * XraySeen, BoxLine * lw * XraySeen, 0 };
            }
            default: return null;
        }
    }

    internal static Baked Bake(IList<ShipPart> parts, Func<string, MwmMesh> load, Func<bool> stop = null)
    {
        var baked = new Baked();
        if (parts.Count == 0) return baked;

        // which fittings are on the outside (as RenderMany's Outside): a straight line out of the ship from one of the
        // block's cells meets no other block
        var owner = new Dictionary<long, int>();
        int bx0 = int.MaxValue, by0 = int.MaxValue, bz0 = int.MaxValue, bx1 = int.MinValue, by1 = int.MinValue, bz1 = int.MinValue;
        for (int n = 0; n < parts.Count; n++)
        {
            var b = parts[n].Box;
            for (int x = Math.Min(b.X0, b.X1); x <= Math.Max(b.X0, b.X1); x++)
                for (int y = Math.Min(b.Y0, b.Y1); y <= Math.Max(b.Y0, b.Y1); y++)
                    for (int z = Math.Min(b.Z0, b.Z1); z <= Math.Max(b.Z0, b.Z1); z++)
                    {
                        owner[ShipWireframe.Cell(x, y, z)] = n;
                        bx0 = Math.Min(bx0, x); by0 = Math.Min(by0, y); bz0 = Math.Min(bz0, z); bx1 = Math.Max(bx1, x); by1 = Math.Max(by1, y); bz1 = Math.Max(bz1, z);
                    }
        }
        int[][] dirs = { new[] { 1, 0, 0 }, new[] { -1, 0, 0 }, new[] { 0, 1, 0 }, new[] { 0, -1, 0 }, new[] { 0, 0, 1 }, new[] { 0, 0, -1 } };
        bool Outside(int n)
        {
            var b = parts[n].Box;
            for (int x = Math.Min(b.X0, b.X1); x <= Math.Max(b.X0, b.X1); x++)
                for (int y = Math.Min(b.Y0, b.Y1); y <= Math.Max(b.Y0, b.Y1); y++)
                    for (int z = Math.Min(b.Z0, b.Z1); z <= Math.Max(b.Z0, b.Z1); z++)
                        foreach (var d in dirs)
                        {
                            int cx = x + d[0], cy = y + d[1], cz = z + d[2];
                            bool open = true;
                            while (cx >= bx0 && cx <= bx1 && cy >= by0 && cy <= by1 && cz >= bz0 && cz <= bz1)
                            {
                                if (owner.TryGetValue(ShipWireframe.Cell(cx, cy, cz), out int o) && o != n) { open = false; break; }
                                cx += d[0]; cy += d[1]; cz += d[2];
                            }
                            if (open) return true;
                        }
            return false;
        }

        var pos = new List<float>(); var idx = new List<int>(); var lines = new List<float>();
        double lx = double.MaxValue, ly = double.MaxValue, lz = double.MaxValue, hx = double.MinValue, hy = double.MinValue, hz = double.MinValue;
        void Seen(double x, double y, double z)
        {
            if (x < lx) lx = x; if (y < ly) ly = y; if (z < lz) lz = z;
            if (x > hx) hx = x; if (y > hy) hy = y; if (z > hz) hz = z;
        }
        void FlushSurfaces() { if (idx.Count > 0) baked.Surfaces.Add((pos.ToArray(), idx.ToArray())); pos.Clear(); idx.Clear(); }
        void FlushLines() { if (lines.Count > 0) baked.Lines.Add(lines.ToArray()); lines.Clear(); }
        void LineTo(double ax, double ay, double az, double bx, double by, double bz, float kind, float crowd, float outside)
        {
            lines.Add((float)ax); lines.Add((float)ay); lines.Add((float)az); lines.Add(kind); lines.Add(crowd); lines.Add(outside);
            lines.Add((float)bx); lines.Add((float)by); lines.Add((float)bz); lines.Add(kind); lines.Add(crowd); lines.Add(outside);
            baked.LineCount++;
            if (lines.Count >= MaxLineFloats) FlushLines();
        }

        var pieces = new List<Piece>();
        bool[] ok = new bool[0];
        for (int n = 0; n < parts.Count; n++)
        {
            if (stop != null && (n & 255) == 0 && stop()) return null;
            pieces.Clear();
            Pieces(parts[n], load, pieces);
            float outside = !parts[n].Armor && Outside(n) ? 1 : 0;
            foreach (var pc in pieces)
            {
                baked.Pieces++;
                float kind = pc.Weight == PlateLine ? 0 : pc.Weight == DetailLine ? 1 : 2;
                if (pc.IsBox)
                {
                    double[] X = { pc.X0, pc.X1, pc.X1, pc.X0, pc.X0, pc.X1, pc.X1, pc.X0 }, Y = { pc.Y0, pc.Y0, pc.Y1, pc.Y1, pc.Y0, pc.Y0, pc.Y1, pc.Y1 };
                    double[] Z = { pc.Z0, pc.Z0, pc.Z0, pc.Z0, pc.Z1, pc.Z1, pc.Z1, pc.Z1 };
                    if (pos.Count / 3 + 8 > MaxCorners || idx.Count + 36 > MaxIndices) FlushSurfaces();
                    int at = pos.Count / 3;
                    for (int i = 0; i < 8; i++) { pos.Add((float)X[i]); pos.Add((float)Y[i]); pos.Add((float)Z[i]); Seen(X[i], Y[i], Z[i]); }
                    foreach (var t in BoxTriangles) { idx.Add(at + t[0]); idx.Add(at + t[1]); idx.Add(at + t[2]); baked.Triangles++; }
                    for (int i = 0; i < BoxEdges.Length; i += 2)
                        LineTo(X[BoxEdges[i]], Y[BoxEdges[i]], Z[BoxEdges[i]], X[BoxEdges[i + 1]], Y[BoxEdges[i + 1]], Z[BoxEdges[i + 1]], kind, 0, outside);
                    continue;
                }
                var mesh = pc.Mesh; var m = pc.M; var P = mesh.Pos; var T = mesh.Tri;
                int nv = P.Length / 3;
                if (pos.Count / 3 + nv > MaxCorners || idx.Count + T.Length > MaxIndices) FlushSurfaces();
                if (ok.Length < nv) ok = new bool[nv];
                int first = pos.Count / 3;
                for (int i = 0; i < nv; i++)
                {
                    double x = P[i * 3], y = P[i * 3 + 1], z = P[i * 3 + 2];
                    ok[i] = Math.Abs(x) <= pc.Hx && Math.Abs(y) <= pc.Hy && Math.Abs(z) <= pc.Hz;
                    double gx = pc.Ox + x * m[0] + y * m[3] + z * m[6], gy = pc.Oy + x * m[1] + y * m[4] + z * m[7], gz = pc.Oz + x * m[2] + y * m[5] + z * m[8];
                    pos.Add((float)gx); pos.Add((float)gy); pos.Add((float)gz);
                    if (ok[i]) Seen(gx, gy, gz);
                }
                for (int i = 0; i + 2 < T.Length; i += 3)
                {
                    int a = T[i], b = T[i + 1], c = T[i + 2];
                    if (a >= nv || b >= nv || c >= nv || !ok[a] || !ok[b] || !ok[c]) continue;
                    idx.Add(first + a); idx.Add(first + b); idx.Add(first + c); baked.Triangles++;
                }
                // how crowded the model's lines are: Lines() works out dens = Length / (FaceArea * pixels per metre);
                // pixels per metre = |M's first row| * pixels per cell, so the part that doesn't change with the picture's size is kept
                float crowd = 0;
                if (mesh.FaceArea > 0)
                {
                    double perM = Math.Sqrt(m[0] * m[0] + m[1] * m[1] + m[2] * m[2]);
                    crowd = (float)(mesh.Length / (mesh.FaceArea * Math.Max(1e-9, perM)));
                }
                for (int i = 0; i < mesh.Count; i++)
                {
                    var a = mesh.A[i]; var b = mesh.B[i];
                    if (Math.Abs(a.X) > pc.Hx || Math.Abs(a.Y) > pc.Hy || Math.Abs(a.Z) > pc.Hz || Math.Abs(b.X) > pc.Hx || Math.Abs(b.Y) > pc.Hy || Math.Abs(b.Z) > pc.Hz) continue;
                    double ax = pc.Ox + a.X * m[0] + a.Y * m[3] + a.Z * m[6], ay = pc.Oy + a.X * m[1] + a.Y * m[4] + a.Z * m[7], az = pc.Oz + a.X * m[2] + a.Y * m[5] + a.Z * m[8];
                    double bx = pc.Ox + b.X * m[0] + b.Y * m[3] + b.Z * m[6], by = pc.Oy + b.X * m[1] + b.Y * m[4] + b.Z * m[7], bz = pc.Oz + b.X * m[2] + b.Y * m[5] + b.Z * m[8];
                    Seen(ax, ay, az); Seen(bx, by, bz);
                    LineTo(ax, ay, az, bx, by, bz, kind, crowd, outside);
                }
            }
        }
        FlushSurfaces(); FlushLines();
        if (lx <= hx) { baked.Lo = new[] { lx, ly, lz }; baked.Hi = new[] { hx, hy, hz }; }
        return baked;
    }

    private static readonly int[][] BoxTriangles =
    {
        new[] { 0, 1, 2 }, new[] { 0, 2, 3 }, new[] { 4, 6, 5 }, new[] { 4, 7, 6 }, new[] { 0, 4, 5 }, new[] { 0, 5, 1 },
        new[] { 3, 2, 6 }, new[] { 3, 6, 7 }, new[] { 0, 3, 7 }, new[] { 0, 7, 4 }, new[] { 1, 5, 6 }, new[] { 1, 6, 2 },
    };
    private static readonly int[] BoxEdges = { 0, 1, 1, 2, 2, 3, 3, 0, 4, 5, 5, 6, 6, 7, 7, 4, 0, 4, 1, 5, 2, 6, 3, 7 };
}
