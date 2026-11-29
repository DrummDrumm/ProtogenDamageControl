using System;
using System.Linq;
using System.Collections.Generic;

namespace ProtogenHullView;

/// <summary>
/// The Lines and Outline looks of the ship's picture. Every block's surface is laid into a depth buffer: models from
/// their .mwm triangles, armour from its side plates placed the way the game builds it (ArmorTiles), anything without a
/// model as its box. Only what's nearest the viewer counts, so the inside of the ship doesn't show through.
/// Lines: the outline, the steps (where the surface drops away) and the folds (slopes, bevels) bright, the plates' and
/// models' own edges faint where they can be seen, and a faint fill. Outline: the hull's outline smoothed of thin parts,
/// a second line just inside it, and dashed lines across where the hull's sections change width.
/// Drawn at twice the size and scaled down, so the lines are smooth.
/// </summary>
internal static partial class ShipSurface
{
    [ThreadStatic] private static int S;          // supersampling: 2 up to 1400 px, 1 above (memory)
    // strengths per supersampled pixel (before the light curve)
    private const float Sil = 1.1f, Step = 0.55f, Fold = 0.42f, PlateLine = 0.10f, DetailLine = 0.17f, BoxLine = 0.2f, Fill = 0.035f;
    private const float Exposure = 2.4f;
    /// <summary>The most line a model may put down, in line pixels per pixel of its own size, before its lines are drawn fainter.</summary>
    public static float DenseLines = 0.5f;
    private const float FittingsThrough = 0.06f, HiThrough = 0.2f, HiBoost = 3f;  // the blend look: fittings' model lines seen through the hull
    public static float TurnLines = 0.3f;
    public static float XraySeen = 1f, XrayThrough = 0.12f, XrayTurnThrough = 0.4f;   // the x-ray looks from an angle: lines in view, and through the hull
    private const float StepCells = 0.45f;        // a depth drop of this many cells is a step
    private const float FoldDot = 0.95f;          // surfaces meeting at more than ~18 degrees make a fold
    private const float Bias = 0.2f;              // a line this far (cells) behind the surface still shows

    public static ShipWireframe.Picture Render(IList<ShipPart> parts, HullAxes axes, ShipWireframe.Side view, int maxPx, Func<string, MwmMesh> load, ShipWireframe.Look look, HashSet<string> highlight = null,
                                               ShipWireframe.TurnView turn = null)
        => RenderMany(parts, axes, view, maxPx, load, new[] { look }, highlight, turn)[0];

    /// <summary>The same picture in several looks (lines, x-ray, blend) from one drawing of the surfaces: the depth pass,
    /// which is most of the work, is done once and each look's lines are laid over a copy of it.</summary>
    public static ShipWireframe.Picture[] RenderMany(IList<ShipPart> parts, HullAxes axes, ShipWireframe.Side view, int maxPx, Func<string, MwmMesh> load, ShipWireframe.Look[] looks, HashSet<string> highlight = null,
                                               ShipWireframe.TurnView turn = null)
    {
        if (looks.Length > 1 && looks.Contains(ShipWireframe.Look.Outline))      // the outline draws its surfaces differently: on its own
            return looks.Select(l => RenderMany(parts, axes, view, maxPx, load, new[] { l }, highlight, turn)[0]).ToArray();
        var look = looks[0];
        axes = axes ?? new HullAxes();
        S = maxPx > 1400 ? 1 : 2;
        var pic = new ShipWireframe.Picture { View = view, Axes = axes };
        if (parts.Count == 0) return looks.Select(l => new ShipWireframe.Picture { View = view, Axes = axes }).ToArray();
        var (iac, idn, idp) = ShipWireframe.AxesOf(axes, view);
        double[] ac = { iac[0], iac[1], iac[2] }, dn = { idn[0], idn[1], idn[2] }, dp = { idp[0], idp[1], idp[2] };
        // the ship's length runs up the picture (top/bottom views, nose up or down)
        bool lengthDown = turn == null && Math.Abs(idn[0] * axes.Forward[0] + idn[1] * axes.Forward[1] + idn[2] * axes.Forward[2]) == 1;
        double A0, D1; float na, nd;
        if (turn != null)
        {
            // any angle: the picture's axes and its frame come ready made (the same frame for every angle of a turn)
            ac = turn.Ac; dn = turn.Dn; dp = turn.Dp; A0 = turn.A0; D1 = turn.D1; na = (float)turn.Na; nd = (float)turn.Nd;
        }
        else
        {
            int iA0 = int.MaxValue, iA1 = int.MinValue, iD0 = int.MaxValue, iD1 = int.MinValue;
            foreach (var p in parts)
            {
                HullAxes.Span(p.Box, iac, out int a0, out int a1); HullAxes.Span(p.Box, idn, out int d0, out int d1);
                iA0 = Math.Min(iA0, a0); iA1 = Math.Max(iA1, a1); iD0 = Math.Min(iD0, d0); iD1 = Math.Max(iD1, d1);
            }
            A0 = iA0; D1 = iD1; na = iA1 - iA0 + 1; nd = iD1 - iD0 + 1;
            pic.Across0 = iA0; pic.Down1 = iD1;
        }
        float cell = (float)Math.Floor(Math.Max(2, Math.Min(160, (maxPx - 10) / Math.Max(na, nd))) * 4) / 4;
        int pad = 4, W = (int)Math.Ceiling(na * cell) + 2 * pad, H = (int)Math.Ceiling(nd * cell) + 2 * pad;
        pic.W = W; pic.H = H; pic.Cell = cell; pic.Pad = pad; pic.At = turn;

        var r = new Raster(W * S, H * S, cell * S, pad * S, A0, D1, ac, dn, dp) { Sub = S };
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
        // a fitting is on the outside when, from one of its cells, a straight line out of the ship meets no other block
        bool Outside(int n)
        {
            var b = parts[n].Box;
            int[][] dirs = { new[] { 1, 0, 0 }, new[] { -1, 0, 0 }, new[] { 0, 1, 0 }, new[] { 0, -1, 0 }, new[] { 0, 0, 1 }, new[] { 0, 0, -1 } };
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

        // the outline look can draw the drives' own shapes: the armour skirting beside them is left out of the hull
        bool driveLines = look == ShipWireframe.Look.Outline && ShipWireframe.OutlineDrives;
        var skirt = driveLines ? Skirting(parts, axes) : null;

        // 1. surfaces into the depth buffer, 2. lines that can be seen
        var pieces = new List<Piece>();
        for (int n = 0; n < parts.Count; n++)
        {
            int before = pieces.Count;
            Pieces(parts[n], load, pieces);
            if (skirt != null && skirt.Contains(n)) { for (int k = before; k < pieces.Count; k++) pieces[k].Skip = true; continue; }
            if (driveLines && parts[n].Box.Kind == HullKind.Drive) for (int k = before; k < pieces.Count; k++) pieces[k].Drive = true;
            if (parts[n].Armor) continue;
            bool hi = highlight != null && highlight.Count > 0 && highlight.Contains(ShipHighlight.GroupOf(parts[n]) ?? "");
            bool outside = looks.Contains(ShipWireframe.Look.Blend) && !hi && Outside(n);
            for (int k = before; k < pieces.Count; k++) { pieces[k].Outside = outside; pieces[k].Hi = hi; }
        }
        // a small picture from an angle shows far more of the models' own lines per pixel: they are drawn fainter
        float lw = turn != null ? TurnLines : 1f;
        foreach (var pc in pieces) if (!pc.Skip) r.Surface(pc);
        r.Edges(look == ShipWireframe.Look.Outline);
        var shared = looks.Length > 1 ? r.Keep() : null;
        var pics = new ShipWireframe.Picture[looks.Length];
        for (int li = 0; li < looks.Length; li++)
        {
            look = looks[li];
            if (li > 0) r.Restore(shared);
            if (look == ShipWireframe.Look.Lines)
            {
                foreach (var pc in pieces) r.Lines(pc, (pc.Hi ? HiBoost : 1) * lw);
                foreach (var pc in pieces) if (pc.Hi) r.Lines(pc, HiThrough / pc.Weight, true);
                r.FillCovered(Fill);
            }
            else if (look == ShipWireframe.Look.Blend)
            {
                foreach (var pc in pieces) r.Lines(pc, (pc.Hi ? HiBoost : pc.Weight == DetailLine ? 2.2f : 1) * lw);
                // the kinds picked out show through the hull, and faintly the other fittings on the outside
                foreach (var pc in pieces)
                    if (pc.Hi) r.Lines(pc, HiThrough / pc.Weight, true);
                    else if (pc.Outside && pc.Weight == DetailLine) r.Lines(pc, FittingsThrough / DetailLine, true);
                r.Shade();
            }
            else if (look == ShipWireframe.Look.Xray)
            {
                // from an angle: every fitting's lines, seen and (fainter) through the hull; the armour only where it is seen
                foreach (var pc in pieces) r.Lines(pc, (pc.Hi ? HiBoost : 1) * lw * XraySeen);
                foreach (var pc in pieces) if (pc.Weight != PlateLine) r.Lines(pc, lw * XrayThrough * (turn != null ? XrayTurnThrough : 1), true);
            }
            else
            {
                bool[] drives = null;
                if (driveLines)
                {
                    var rd = new Raster(W * S, H * S, cell * S, pad * S, A0, D1, ac, dn, dp);
                    bool any = false;
                    foreach (var pc in pieces) if (pc.Drive) { rd.Surface(pc); any = true; }
                    if (any) drives = rd.CoveredMask();
                }
                r.Outline(lengthDown, drives);
            }

            var p = li == 0 ? pic : new ShipWireframe.Picture { View = view, Axes = axes, W = pic.W, H = pic.H, Cell = pic.Cell, Pad = pic.Pad, At = pic.At, Across0 = pic.Across0, Down1 = pic.Down1 };
            p.A = r.Finish(W, H);
            if (look == ShipWireframe.Look.Blend) p.See = r.SeeThrough(W, H);
            pics[li] = p;
        }
        return pics;
    }

    /// <summary>The armour beside the drives (within two cells of a drive, alongside its length): the skirting.</summary>
    private static HashSet<int> Skirting(IList<ShipPart> parts, HullAxes axes)
    {
        var set = new HashSet<int>();
        var f = axes.Forward;
        int fa = f[0] != 0 ? 0 : f[1] != 0 ? 1 : 2;
        const int Reach = 2;
        int[] Lo(HullBlock b) => new[] { Math.Min(b.X0, b.X1), Math.Min(b.Y0, b.Y1), Math.Min(b.Z0, b.Z1) };
        int[] Hi(HullBlock b) => new[] { Math.Max(b.X0, b.X1), Math.Max(b.Y0, b.Y1), Math.Max(b.Z0, b.Z1) };
        var drives = new List<(int[] Lo, int[] Hi)>();
        foreach (var p in parts) if (p.Box.Kind == HullKind.Drive) drives.Add((Lo(p.Box), Hi(p.Box)));
        if (drives.Count == 0) return set;
        for (int n = 0; n < parts.Count; n++)
        {
            if (!parts[n].Armor) continue;
            int[] lo = Lo(parts[n].Box), hi = Hi(parts[n].Box);
            foreach (var d in drives)
            {
                bool near = true;
                for (int a = 0; a < 3 && near; a++)
                {
                    int reach = a == fa ? 0 : Reach;
                    if (hi[a] < d.Lo[a] - reach || lo[a] > d.Hi[a] + reach) near = false;
                }
                if (near) { set.Add(n); break; }
            }
        }
        return set;
    }

    /// <summary>One mesh placed in the grid: grid point = Origin + model point * M (row vector), clipped to Half (model units).</summary>
    internal sealed class Piece
    {
        public bool Skip, Drive;   // the outline look with drive outlines: skirting left out, a drive's own piece
        public MwmMesh Mesh;
        public double[] M = new double[9];
        public double Ox, Oy, Oz;
        public double Hx = double.MaxValue, Hy = double.MaxValue, Hz = double.MaxValue;
        public float Weight;
        public bool Outside, Hi;  // Hi: a kind picked out (ShipHighlight): brighter, and seen through the hull      // a fitting on the outside of the ship (the blend look shows it through the hull)
        // a box instead of a mesh (grid cells, corners at half cells)
        public bool IsBox; public double X0, Y0, Z0, X1, Y1, Z1;
    }

    internal static void Pieces(ShipPart p, Func<string, MwmMesh> load, List<Piece> list)
    {
        var b = p.Box;
        int x0 = Math.Min(b.X0, b.X1), x1 = Math.Max(b.X0, b.X1), y0 = Math.Min(b.Y0, b.Y1), y1 = Math.Max(b.Y0, b.Y1), z0 = Math.Min(b.Z0, b.Z1), z1 = Math.Max(b.Z0, b.Z1);
        double cx = (x0 + x1) / 2.0, cy = (y0 + y1) / 2.0, cz = (z0 + z1) / 2.0, s = 1.0 / Math.Max(0.01f, p.CellM);
        var fw = p.Fwd ?? new[] { 0, 0, -1 }; var up = p.Up ?? new[] { 0, 1, 0 }; var rt = ShipBlueprint.Cross(fw, up);
        // model X right, Y up, Z back -> grid
        var B = new double[] { rt[0] * s, rt[1] * s, rt[2] * s, up[0] * s, up[1] * s, up[2] * s, -fw[0] * s, -fw[1] * s, -fw[2] * s };
        Piece Box(float w) => new Piece { IsBox = true, X0 = x0 - 0.5, Y0 = y0 - 0.5, Z0 = z0 - 0.5, X1 = x1 + 0.5, Y1 = y1 + 0.5, Z1 = z1 + 0.5, Weight = w };
        if (load == null) { list.Add(Box(p.Armor ? PlateLine : BoxLine)); return; }

        if (p.Armor)
        {
            var tiles = p.Topology >= 0 && p.Topology < ArmorTiles.Plates.Length ? ArmorTiles.Plates[p.Topology] : null;
            int added = 0;
            if (tiles != null && p.Plates != null)
                for (int i = 0; i < Math.Min(tiles.Length, p.Plates.Length); i++)
                {
                    var mesh = load(p.Plates[i]);
                    if (mesh == null || mesh.Tri.Length == 0) continue;
                    var t = tiles[i];
                    var m = new double[9];
                    for (int row = 0; row < 3; row++)
                        for (int col = 0; col < 3; col++)
                            m[row * 3 + col] = t[row * 3] * B[col] + t[row * 3 + 1] * B[3 + col] + t[row * 3 + 2] * B[6 + col];
                    list.Add(new Piece { Mesh = mesh, M = m, Ox = cx, Oy = cy, Oz = cz, Weight = PlateLine });
                    added++;
                }
            if (added == 0) list.Add(Box(PlateLine));
            return;
        }
        var model = p.Model != null ? load(p.Model) : null;
        if (model == null || model.Tri.Length == 0) { list.Add(Box(BoxLine)); return; }
        // the block's half size in its own axes (metres) plus a little: anything reaching past it is bad data
        double hx = (Math.Abs(rt[0]) * (x1 - x0 + 1) + Math.Abs(rt[1]) * (y1 - y0 + 1) + Math.Abs(rt[2]) * (z1 - z0 + 1)) * p.CellM / 2 + 0.6;
        double hy = (Math.Abs(up[0]) * (x1 - x0 + 1) + Math.Abs(up[1]) * (y1 - y0 + 1) + Math.Abs(up[2]) * (z1 - z0 + 1)) * p.CellM / 2 + 0.6;
        double hz = (Math.Abs(fw[0]) * (x1 - x0 + 1) + Math.Abs(fw[1]) * (y1 - y0 + 1) + Math.Abs(fw[2]) * (z1 - z0 + 1)) * p.CellM / 2 + 0.6;
        list.Add(new Piece { Mesh = model, M = B, Ox = cx, Oy = cy, Oz = cz, Hx = hx, Hy = hy, Hz = hz, Weight = DetailLine });
    }

    private sealed class Raster
    {
        readonly int w, h; readonly float cs, ps; readonly double A0, D1; readonly double[] ac, dn, dp;
        readonly float[] depth, back; readonly int[] nrm; readonly float[] acc;

        public Raster(int w, int h, float cs, float ps, double a0, double d1, double[] ac, double[] dn, double[] dp)
        {
            this.w = w; this.h = h; this.cs = cs; this.ps = ps; A0 = a0; D1 = d1; this.ac = ac; this.dn = dn; this.dp = dp;
            depth = new float[w * h]; nrm = new int[w * h]; acc = new float[w * h];
            back = new float[w * h];
            for (int i = 0; i < depth.Length; i++) { depth[i] = float.NegativeInfinity; back[i] = float.PositiveInfinity; }
        }

        bool Covered(int i) => !float.IsNegativeInfinity(depth[i]);

        /// <summary>The light laid down so far (the surfaces' edges), to start each look from.</summary>
        public float[] Keep() => (float[])acc.Clone();
        public void Restore(float[] kept) => Array.Copy(kept, acc, acc.Length);

        public bool[] CoveredMask()
        {
            var m = new bool[w * h];
            for (int i = 0; i < m.Length; i++) m[i] = Covered(i);
            return m;
        }

        // grid point -> pixel (x, y) and towards-the-viewer depth q (cells)
        void Proj(double x, double y, double z, out float px, out float py, out float q)
        {
            double a = ac[0] * x + ac[1] * y + ac[2] * z, d = dn[0] * x + dn[1] * y + dn[2] * z;
            q = (float)(dp[0] * x + dp[1] * y + dp[2] * z);
            px = (float)(ps + (a - A0 + 0.5) * cs); py = (float)(ps + (D1 - d + 0.5) * cs);
        }

        // ------------------------------------------------------------------ surfaces

        float[] gx = new float[0], gy = new float[0], gz = new float[0], sx = new float[0], sy = new float[0], sq = new float[0];
        bool[] ok = new bool[0];

        /// <summary>Places the piece's corners in the grid and on the picture.</summary>
        int Place(Piece pc)
        {
            int n = pc.Mesh.Pos.Length / 3;
            if (gx.Length < n) { gx = new float[n]; gy = new float[n]; gz = new float[n]; sx = new float[n]; sy = new float[n]; sq = new float[n]; ok = new bool[n]; }
            var P = pc.Mesh.Pos; var m = pc.M;
            for (int i = 0; i < n; i++)
            {
                double x = P[i * 3], y = P[i * 3 + 1], z = P[i * 3 + 2];
                ok[i] = Math.Abs(x) <= pc.Hx && Math.Abs(y) <= pc.Hy && Math.Abs(z) <= pc.Hz;
                double X = pc.Ox + x * m[0] + y * m[3] + z * m[6], Y = pc.Oy + x * m[1] + y * m[4] + z * m[7], Z = pc.Oz + x * m[2] + y * m[5] + z * m[8];
                gx[i] = (float)X; gy[i] = (float)Y; gz[i] = (float)Z;
                Proj(X, Y, Z, out sx[i], out sy[i], out sq[i]);
            }
            return n;
        }

        public void Surface(Piece pc)
        {
            if (pc.IsBox) { BoxFaces(pc); return; }
            Place(pc);
            var T = pc.Mesh.Tri;
            for (int i = 0; i + 2 < T.Length; i += 3)
            {
                int a = T[i], b = T[i + 1], c = T[i + 2];
                if (!ok[a] || !ok[b] || !ok[c]) continue;
                Tri(a, b, c);
            }
        }

        void Tri(int a, int b, int c)
        {
            // the face's direction as seen (across, down, towards the viewer), for finding folds
            float ux = gx[b] - gx[a], uy = gy[b] - gy[a], uz = gz[b] - gz[a], vx = gx[c] - gx[a], vy = gy[c] - gy[a], vz = gz[c] - gz[a];
            float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            Fill3(sx[a], sy[a], sq[a], sx[b], sy[b], sq[b], sx[c], sy[c], sq[c], Key(nx, ny, nz));
        }

        int Key(float nx, float ny, float nz)
        {
            float a = (float)(ac[0] * nx + ac[1] * ny + ac[2] * nz), d = (float)(dn[0] * nx + dn[1] * ny + dn[2] * nz), q = (float)(dp[0] * nx + dp[1] * ny + dp[2] * nz);
            float l = (float)Math.Sqrt(a * a + d * d + q * q);
            if (l < 1e-12f) return 0;
            if (q < 0) { a = -a; d = -d; q = -q; }      // either side of a face looks the same
            int Q(float v) => Math.Max(0, Math.Min(255, (int)Math.Round((v / l * 0.5f + 0.5f) * 255)));
            return 1 << 24 | Q(a) << 16 | Q(d) << 8 | Q(q);
        }

        static float Dot(int k1, int k2)
        {
            if (k1 == 0 || k2 == 0) return 1;
            float a1 = ((k1 >> 16) & 255) / 127.5f - 1, d1 = ((k1 >> 8) & 255) / 127.5f - 1, q1 = (k1 & 255) / 127.5f - 1;
            float a2 = ((k2 >> 16) & 255) / 127.5f - 1, d2 = ((k2 >> 8) & 255) / 127.5f - 1, q2 = (k2 & 255) / 127.5f - 1;
            return a1 * a2 + d1 * d2 + q1 * q2;
        }

        void Fill3(float x0, float y0, float q0, float x1, float y1, float q1, float x2, float y2, float q2, int key)
        {
            float area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
            if (Math.Abs(area) < 1e-4f) return;             // edge on: covers nothing
            int minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2)))), maxX = Math.Min(w - 1, (int)Math.Floor(Math.Max(x0, Math.Max(x1, x2))));
            int minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2)))), maxY = Math.Min(h - 1, (int)Math.Floor(Math.Max(y0, Math.Max(y1, y2))));
            if (minX > maxX || minY > maxY) return;
            float inv = 1 / area;
            bool any = false;
            for (int y = minY; y <= maxY; y++)
            {
                float py = y + 0.5f;
                for (int x = minX; x <= maxX; x++)
                {
                    float px = x + 0.5f;
                    float w0 = ((x1 - px) * (y2 - py) - (x2 - px) * (y1 - py)) * inv;
                    float w1 = ((x2 - px) * (y0 - py) - (x0 - px) * (y2 - py)) * inv;
                    float w2 = 1 - w0 - w1;
                    if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) continue;
                    any = true;
                    Put(y * w + x, w0 * q0 + w1 * q1 + w2 * q2, key);
                }
            }
            if (!any && maxX - minX <= 1 && maxY - minY <= 1)
            {
                // smaller than a pixel: it still covers its pixel
                int cx = (int)((x0 + x1 + x2) / 3), cy = (int)((y0 + y1 + y2) / 3);
                if (cx >= 0 && cy >= 0 && cx < w && cy < h) Put(cy * w + cx, (q0 + q1 + q2) / 3, key);
            }
        }

        void Put(int i, float q, int key)
        {
            if (q > depth[i]) { depth[i] = q; nrm[i] = key; }
            if (q < back[i]) back[i] = q;
        }

        static readonly int[][] BoxTris =
        {
            new[] { 0, 1, 2 }, new[] { 0, 2, 3 }, new[] { 4, 6, 5 }, new[] { 4, 7, 6 }, new[] { 0, 4, 5 }, new[] { 0, 5, 1 },
            new[] { 3, 2, 6 }, new[] { 3, 6, 7 }, new[] { 0, 3, 7 }, new[] { 0, 7, 4 }, new[] { 1, 5, 6 }, new[] { 1, 6, 2 },
        };
        static readonly int[] BoxEdge = { 0, 1, 1, 2, 2, 3, 3, 0, 4, 5, 5, 6, 6, 7, 7, 4, 0, 4, 1, 5, 2, 6, 3, 7 };

        void BoxCorners(Piece pc)
        {
            if (gx.Length < 8) { gx = new float[8]; gy = new float[8]; gz = new float[8]; sx = new float[8]; sy = new float[8]; sq = new float[8]; ok = new bool[8]; }
            double[] X = { pc.X0, pc.X1, pc.X1, pc.X0, pc.X0, pc.X1, pc.X1, pc.X0 }, Y = { pc.Y0, pc.Y0, pc.Y1, pc.Y1, pc.Y0, pc.Y0, pc.Y1, pc.Y1 };
            double[] Z = { pc.Z0, pc.Z0, pc.Z0, pc.Z0, pc.Z1, pc.Z1, pc.Z1, pc.Z1 };
            for (int i = 0; i < 8; i++) { gx[i] = (float)X[i]; gy[i] = (float)Y[i]; gz[i] = (float)Z[i]; ok[i] = true; Proj(X[i], Y[i], Z[i], out sx[i], out sy[i], out sq[i]); }
        }

        void BoxFaces(Piece pc)
        {
            BoxCorners(pc);
            foreach (var t in BoxTris) Tri(t[0], t[1], t[2]);
        }

        // ------------------------------------------------------------------ lines

        /// <summary>The piece's own edges (plates' seams, models' detail), where they can be seen.</summary>
        public void Lines(Piece pc, float boost = 1, bool through = false)
        {
            seeAll = through;
            float wgt = pc.Weight * boost;
            if (pc.IsBox)
            {
                BoxCorners(pc);
                for (int i = 0; i < BoxEdge.Length; i += 2) Line(sx[BoxEdge[i]], sy[BoxEdge[i]], sq[BoxEdge[i]], sx[BoxEdge[i + 1]], sy[BoxEdge[i + 1]], sq[BoxEdge[i + 1]], wgt);
                return;
            }
            var mesh = pc.Mesh; var m = pc.M;
            // a very detailed model packs many lines into few pixels, which add up to a solid patch: draw its lines
            // fainter, so every block comes out about as dense as the rest
            if (mesh.FaceArea > 0)
            {
                double px = Math.Sqrt(m[0] * m[0] + m[1] * m[1] + m[2] * m[2]) * cs / Math.Max(1, Sub);   // picture pixels per metre
                double dens = mesh.Length / (mesh.FaceArea * Math.Max(1e-6, px));                          // line pixels per pixel
                if (dens > DenseLines) wgt *= (float)Math.Max(0.06, DenseLines / dens);
            }
            for (int i = 0; i < mesh.Count; i++)
            {
                var a = mesh.A[i]; var b = mesh.B[i];
                if (Math.Abs(a.X) > pc.Hx || Math.Abs(a.Y) > pc.Hy || Math.Abs(a.Z) > pc.Hz || Math.Abs(b.X) > pc.Hx || Math.Abs(b.Y) > pc.Hy || Math.Abs(b.Z) > pc.Hz) continue;
                Proj(pc.Ox + a.X * m[0] + a.Y * m[3] + a.Z * m[6], pc.Oy + a.X * m[1] + a.Y * m[4] + a.Z * m[7], pc.Oz + a.X * m[2] + a.Y * m[5] + a.Z * m[8], out float ax, out float ay, out float aq);
                Proj(pc.Ox + b.X * m[0] + b.Y * m[3] + b.Z * m[6], pc.Oy + b.X * m[1] + b.Y * m[4] + b.Z * m[7], pc.Oz + b.X * m[2] + b.Y * m[5] + b.Z * m[8], out float bx, out float by, out float bq);
                Line(ax, ay, aq, bx, by, bq, wgt);
            }
        }

        bool seeAll;
        /// <summary>Samples per picture pixel each way (the picture is drawn bigger and scaled down).</summary>
        public int Sub = 1;

        void Line(float x0, float y0, float q0, float x1, float y1, float q1, float wgt)
        {
            float dx = x1 - x0, dy = y1 - y0;
            int n = (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dy)));
            for (int i = 0; i <= n; i++)
            {
                float t = n == 0 ? 0 : i / (float)n;
                float x = x0 + dx * t, y = y0 + dy * t, q = q0 + (q1 - q0) * t;
                int ix = (int)x, iy = (int)y;
                if (ix < 0 || iy < 0 || ix >= w || iy >= h) continue;
                bool hidden = q < depth[iy * w + ix] - Bias;
                if (hidden != seeAll) continue;      // the seen lines, or (through the hull) only the hidden ones
                acc[iy * w + ix] += wgt;
            }
        }

        // ------------------------------------------------------------------ edges of the surface

        /// <summary>The outline (where the ship meets space), and inside it the steps and folds (not for the outline look).</summary>
        public void Edges(bool outlineOnly)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (x + 1 < w) Pair(i, i + 1, outlineOnly);
                    if (y + 1 < h) Pair(i, i + w, outlineOnly);
                }
        }

        void Pair(int i, int j, bool outlineOnly)
        {
            bool ci = Covered(i), cj = Covered(j);
            if (ci != cj)
            {
                if (!outlineOnly) { acc[i] += Sil; acc[j] += Sil; }
                return;
            }
            if (!ci || outlineOnly) return;
            float di = depth[i], dj = depth[j];
            if (Math.Abs(di - dj) > StepCells)
            {
                // a step: the line sits on the nearer side's edge
                if (di > dj) { acc[i] += Step; acc[j] += Step * 0.35f; } else { acc[j] += Step; acc[i] += Step * 0.35f; }
                return;
            }
            float dot = Dot(nrm[i], nrm[j]);
            if (dot < FoldDot)
            {
                float k = Fold * Math.Min(1, (FoldDot - dot) / 0.25f + 0.35f);
                acc[i] += k * 0.6f; acc[j] += k * 0.6f;
            }
        }

        /// <summary>The blend look's fill: higher surfaces lighter, and a shadow below each step, as if lit from the top left.</summary>
        public void Shade()
        {
            float q0 = float.MaxValue, q1 = float.MinValue;
            for (int i = 0; i < depth.Length; i++) if (Covered(i)) { q0 = Math.Min(q0, depth[i]); q1 = Math.Max(q1, depth[i]); }
            if (q0 > q1) return;
            float span = Math.Max(1, q1 - q0);
            int reach = Math.Max(2, (int)(cs * 1.2f));
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (!Covered(i)) continue;
                    float q = depth[i], t = (q - q0) / span;
                    bool shadow = false;
                    for (int j = 1; j <= reach && !shadow; j++)
                    {
                        int xx = x - j, yy = y - j;
                        if (xx < 0 || yy < 0) break;
                        int k = yy * w + xx;
                        // something higher up and to the top left casts its shadow here (the light falls at 45 degrees)
                        if (Covered(k) && depth[k] - q > StepCells + j / cs * 0.6f) shadow = true;
                    }
                    acc[i] += (shadow ? Fill * 0.1f : Fill * (0.25f + 0.8f * t)) * (1 - 0.8f * Thin(i));
                }
        }

        /// <summary>How thin the ship is here, front surface to back (0 = thick hull, 1 = a single panel or a fitting).</summary>
        float Thin(int i) => Covered(i) ? Math.Max(0, Math.Min(1, (ThinCells - (depth[i] - back[i])) / (ThinCells - 0.5f))) : 0;
        const float ThinCells = 2.2f; internal const float ThinCellsK = ThinCells;

        public float[] SeeThrough(int W, int H)
        {
            var s = new float[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float sum = 0;
                    for (int j = 0; j < S; j++)
                        for (int i = 0; i < S; i++)
                        {
                            int sx2 = x * S + i, sy2 = y * S + j;
                            if (sx2 < w && sy2 < h) sum += Thin(sy2 * w + sx2);
                        }
                    s[y * W + x] = sum / (S * S);
                }
            return s;
        }

        public void FillCovered(float f)
        {
            for (int i = 0; i < acc.Length; i++) if (Covered(i)) acc[i] += f;
        }

        // ------------------------------------------------------------------ the outline look

        /// <summary>The outline look: the hull's shape without its thin parts (antennas, rails) as one solid edge line, and
        /// faint solid lines across the hull where it changes width. The edge is about 0.45% of the picture thick, so it
        /// stays an unbroken line when the picture is drawn a few hundred pixels across. lengthDown: the ship's length runs
        /// down the picture (the top view), else across.</summary>
        public void Outline(bool lengthDown, bool[] drives = null)
        {
            var inside = Distance(true);                    // pixels to the nearest uncovered one
            float r = Math.Max(1.5f, cs * 0.4f);            // thin parts narrower than this go
            var core = new bool[w * h];
            for (int i = 0; i < core.Length; i++) core[i] = inside[i] > r;
            var near = Distance(false, core);              // pixels to the nearest core one
            var mask = new bool[w * h];
            for (int i = 0; i < mask.Length; i++) mask[i] = near[i] <= r;
            FillHoles(mask);
            // the smoothed hull's own depth from its edge
            var d = Distance(true, mask);
            float edge = Math.Max(2f * S, Math.Max(w, h) * 0.0045f);
            float inset = edge + Math.Max(2 * S, Math.Max(w, h) * 0.006f);
            for (int i = 0; i < d.Length; i++)
            {
                if (!mask[i]) continue;
                if (d[i] <= edge) acc[i] += 2f;                                    // the outline, solid
                else if (d[i] <= edge + 1) acc[i] += 2f * (edge + 1 - d[i]);       // its soft inner side
            }
            if (drives != null)
            {
                // each drive's own shape, in the same line: smoothed first (small gaps closed, thin spikes dropped)
                float sr = Math.Max(2f, cs * 0.45f);
                var grown = Distance(false, drives);
                var big = new bool[w * h];
                for (int i = 0; i < big.Length; i++) big[i] = grown[i] <= sr;
                var back = Distance(true, big);
                for (int i = 0; i < big.Length; i++) big[i] = back[i] > sr * 2;       // closed, then opened
                grown = Distance(false, big);
                for (int i = 0; i < big.Length; i++) drives[i] = grown[i] <= sr;
                var dd = Distance(true, drives);
                for (int i = 0; i < dd.Length; i++) if (drives[i] && dd[i] <= edge) acc[i] += 2f;
            }
            // where the sections change width: dashed lines across, inside the inner line
            int len = lengthDown ? h : w, wid = lengthDown ? w : h;
            var width = new int[len];
            int first = -1, last = -1, maxW = 0;
            for (int l = 0; l < len; l++)
            {
                int c = 0;
                for (int k = 0; k < wid; k++) if (mask[lengthDown ? l * w + k : k * w + l]) c++;
                width[l] = c; maxW = Math.Max(maxW, c);
                if (c > 0) { if (first < 0) first = l; last = l; }
            }
            if (first < 0) return;
            int span = last - first + 1, kk = Math.Max(2, span / 160), gap = Math.Max(4, span / 30);
            var change = new float[len];
            for (int l = first + kk; l <= last - kk; l++) change[l] = Math.Abs(width[l + kk] - width[l - kk]);
            var cuts = new List<int>();
            for (int l = first + span / 40; l <= last - span / 40; l++)
            {
                if (change[l] < maxW * 0.07f) continue;
                bool peak = true;
                for (int m = Math.Max(first, l - gap); m <= Math.Min(last, l + gap) && peak; m++) if (change[m] > change[l] || change[m] == change[l] && m < l) peak = false;
                if (peak) cuts.Add(l);
            }
            float inner = inset;
            float th = Math.Max(1, edge * 0.5f);
            foreach (int l in cuts)
                for (int k = 0; k < wid; k++)
                {
                    int i = lengthDown ? l * w + k : k * w + l;
                    if (!mask[i] || d[i] <= inner) continue;
                    for (int t = 0; t < th; t++)
                    {
                        int i2 = lengthDown ? i + t * w : i + t;
                        if (i2 < acc.Length) acc[i2] += 0.55f;
                    }
                }
        }

        /// <summary>Gaps inside the hull (open bays, between parts) join it: only space reachable from the picture's edge stays out.</summary>
        void FillHoles(bool[] mask)
        {
            var outside = new bool[w * h];
            var stack = new Stack<int>();
            void Push(int i) { if (!mask[i] && !outside[i]) { outside[i] = true; stack.Push(i); } }
            for (int x = 0; x < w; x++) { Push(x); Push((h - 1) * w + x); }
            for (int y = 0; y < h; y++) { Push(y * w); Push(y * w + w - 1); }
            while (stack.Count > 0)
            {
                int i = stack.Pop(), x = i % w, y = i / w;
                if (x > 0) Push(i - 1);
                if (x + 1 < w) Push(i + 1);
                if (y > 0) Push(i - w);
                if (y + 1 < h) Push(i + w);
            }
            for (int i = 0; i < mask.Length; i++) if (!outside[i]) mask[i] = true;
            // small separate bits (a drive bell, a light standing off the hull) leave the outline
            var label = new int[w * h]; var sizes = new List<int> { 0 };
            for (int s = 0; s < mask.Length; s++)
            {
                if (!mask[s] || label[s] != 0) continue;
                int id = sizes.Count, n = 0;
                label[s] = id; stack.Push(s);
                while (stack.Count > 0)
                {
                    int i = stack.Pop(), x = i % w, y = i / w; n++;
                    if (x > 0 && mask[i - 1] && label[i - 1] == 0) { label[i - 1] = id; stack.Push(i - 1); }
                    if (x + 1 < w && mask[i + 1] && label[i + 1] == 0) { label[i + 1] = id; stack.Push(i + 1); }
                    if (y > 0 && mask[i - w] && label[i - w] == 0) { label[i - w] = id; stack.Push(i - w); }
                    if (y + 1 < h && mask[i + w] && label[i + w] == 0) { label[i + w] = id; stack.Push(i + w); }
                }
                sizes.Add(n);
            }
            int total = 0; foreach (int n in sizes) total += n;
            for (int i = 0; i < mask.Length; i++) if (mask[i] && sizes[label[i]] < total / 100) mask[i] = false;
        }

        /// <summary>Chamfer distance (pixels): inside = to the nearest pixel outside the set; else to the nearest pixel in it.
        /// The set: the covered pixels, or the given mask.</summary>
        float[] Distance(bool insideOf, bool[] set = null)
        {
            const float A = 1, D = 1.4142f, Far = 1e9f;
            var g = new float[w * h];
            for (int i = 0; i < g.Length; i++)
            {
                bool inSet = set != null ? set[i] : Covered(i);
                g[i] = insideOf ? (inSet ? Far : 0) : (inSet ? 0 : Far);
            }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x; float v = g[i];
                    if (v == 0) continue;
                    if (x > 0) v = Math.Min(v, g[i - 1] + A);
                    if (y > 0) { v = Math.Min(v, g[i - w] + A); if (x > 0) v = Math.Min(v, g[i - w - 1] + D); if (x + 1 < w) v = Math.Min(v, g[i - w + 1] + D); }
                    if (insideOf && (x == 0 || y == 0)) v = Math.Min(v, A);
                    g[i] = v;
                }
            for (int y = h - 1; y >= 0; y--)
                for (int x = w - 1; x >= 0; x--)
                {
                    int i = y * w + x; float v = g[i];
                    if (v == 0) continue;
                    if (x + 1 < w) v = Math.Min(v, g[i + 1] + A);
                    if (y + 1 < h) { v = Math.Min(v, g[i + w] + A); if (x + 1 < w) v = Math.Min(v, g[i + w + 1] + D); if (x > 0) v = Math.Min(v, g[i + w - 1] + D); }
                    if (insideOf && (x == w - 1 || y == h - 1)) v = Math.Min(v, A);
                    g[i] = v;
                }
            return g;
        }

        // ------------------------------------------------------------------ out

        /// <summary>Scaled down to the picture, through the light curve: brightness per pixel 0..255.</summary>
        public byte[] Finish(int W, int H)
        {
            var a = new byte[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float sum = 0;
                    for (int j = 0; j < S; j++)
                        for (int i = 0; i < S; i++)
                        {
                            int sx2 = x * S + i, sy2 = y * S + j;
                            if (sx2 < w && sy2 < h) sum += acc[sy2 * w + sx2];
                        }
                    double v = 1 - Math.Exp(-Exposure * sum / (S * S) * 2);
                    a[y * W + x] = (byte)Math.Min(255, (int)(v * 255 + 0.5));
                }
            return a;
        }
    }
}
