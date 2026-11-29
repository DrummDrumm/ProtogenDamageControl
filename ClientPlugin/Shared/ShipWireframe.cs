using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace ProtogenHullView;

/// <summary>
/// A high-detail wireframe picture of your own ship, from above or from the side, in the style of line
/// art: every block's outline and faces drawn as faint white lines, built up through the ship like an X-ray, with the
/// hull's silhouette edge bright. It's white on transparent, so a theme tints it when it's drawn.
/// It's drawn once into a picture (a PNG in the Images folder) and redrawn only when the ship's shape changes, so it costs
/// one sprite a frame however many blocks the ship has. It uses only the blocks of the ship you're flying (read on your PC).
/// </summary>
public static class ShipWireframe
{
    /// <summary>Top: from above, nose up. Side: from the right (starboard), nose right. Plan: from above,
    /// nose right. Bottom: from below, nose up. Left: from the left (port), nose left. Front: from ahead. Back: from behind.</summary>
    public enum Side { Top, Side, Plan, Bottom, Left, Front, Back }

    /// <summary>The six sides a ship can be drawn from, in the order the editor lists them.</summary>
    public static readonly Side[] Six = { Side.Top, Side.Bottom, Side.Front, Side.Back, Side.Left, Side.Side };

    /// <summary>The picture's axes: across (left to right), down (its high end at the top) and depth (towards the viewer).
    /// rot: quarter turns clockwise of the picture.</summary>
    public static (int[] Across, int[] Down, int[] Depth) AxesOf(HullAxes ax, Side view, int rot = 0)
    {
        int[] Neg(int[] v) => new[] { -v[0], -v[1], -v[2] };
        int[] a, d, p;
        switch (view)
        {
            case Side.Top: a = ax.Right; d = ax.Forward; p = ax.Up; break;
            case Side.Plan: a = ax.Forward; d = Neg(ax.Right); p = ax.Up; break;
            case Side.Bottom: a = Neg(ax.Right); d = ax.Forward; p = Neg(ax.Up); break;
            case Side.Left: a = Neg(ax.Forward); d = ax.Up; p = Neg(ax.Right); break;
            case Side.Front: a = Neg(ax.Right); d = ax.Up; p = ax.Forward; break;
            case Side.Back: a = ax.Right; d = ax.Up; p = Neg(ax.Forward); break;
            default: a = ax.Forward; d = ax.Up; p = ax.Right; break;
        }
        // each clockwise quarter turn: what pointed up now points right
        for (int i = 0; i < ((rot % 4) + 4) % 4; i++) { var na = d; d = Neg(a); a = na; }
        return (a, d, p);
    }

    /// <summary>A picture from any angle: its axes in grid cells (across, up the picture, towards the viewer) and its frame.
    /// A0: the cell coordinate across at the left edge, plus a half; D1: the one up the picture at the top edge, less a
    /// half (as the whole-cell pictures count them); Na, Nd: the frame's size in cells.</summary>
    public sealed class TurnView
    {
        public double[] Ac, Dn, Dp;
        public double A0, D1, Na, Nd;
        public double Yaw, Pitch;
    }

    /// <summary>How far above the ship the turning view looks from, in degrees.</summary>
    public const double TurnPitch = 24;
    /// <summary>The turning view's pictures: one every 360 / TurnFrames degrees, each at most TurnPx pixels.</summary>
    public const int TurnFrames = 48, TurnPx = 560;

    /// <summary>The view from yaw degrees round the ship (0 = from starboard, 90 = from ahead) and pitch degrees above
    /// it. The frame is the same for every yaw: it holds the ship however it is turned, and the ship turns about its middle.</summary>
    /// <summary>A number for the roll and tilt, added to the pictures' shape number so each has its own saved set (no
    /// roll at the first tilt keeps the plain number).</summary>
    /// <summary>Added to a tilt handed to TurnAt and TurnKey: the ship is tilted and then turns about the picture's
    /// vertical (level on the screen), not about its own vertical seen from the tilt.</summary>
    public const double LevelTurn = 1000;

    public static int TurnKey(int shape, double roll, double tilt)
    {
        int t = (int)Math.Round(tilt), r = (int)Math.Round(roll);
        return r == 0 && t == (int)TurnPitch ? shape : unchecked(shape * 31 + r * 1009 + t * 17 + 7);
    }

    /// <summary>roll: degrees the ship is rolled about its length before it is looked at (the view still turns about the
    /// picture's vertical, a turntable).</summary>
    public static TurnView TurnAt(IEnumerable<HullBlock> blocks, HullAxes ax, double yaw, double pitch = TurnPitch, double roll = 0)
    {
        ax = ax ?? new HullAxes();
        bool level = pitch > LevelTurn / 2;
        if (level) pitch -= LevelTurn;
        int x0 = int.MaxValue, y0 = int.MaxValue, z0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue, z1 = int.MinValue;
        foreach (var b in blocks)
        {
            x0 = Math.Min(x0, Math.Min(b.X0, b.X1)); y0 = Math.Min(y0, Math.Min(b.Y0, b.Y1)); z0 = Math.Min(z0, Math.Min(b.Z0, b.Z1));
            x1 = Math.Max(x1, Math.Max(b.X0, b.X1)); y1 = Math.Max(y1, Math.Max(b.Y0, b.Y1)); z1 = Math.Max(z1, Math.Max(b.Z0, b.Z1));
        }
        if (x0 > x1) { x0 = y0 = z0 = 0; x1 = y1 = z1 = 0; }
        double cx = (x0 + x1) / 2.0, cy = (y0 + y1) / 2.0, cz = (z0 + z1) / 2.0;
        double sx = (x1 - x0 + 1) / 2.0, sy = (y1 - y0 + 1) / 2.0, sz = (z1 - z0 + 1) / 2.0;
        double Half(int[] v) => Math.Abs(v[0]) * sx + Math.Abs(v[1]) * sy + Math.Abs(v[2]) * sz;
        double hr = Half(ax.Right), hf = Half(ax.Forward), hu = Half(ax.Up);
        double ry = yaw * Math.PI / 180, rp = pitch * Math.PI / 180;
        double c = Math.Cos(ry), s = Math.Sin(ry), cp = Math.Cos(rp), sp = Math.Sin(rp);
        var t = new TurnView { Ac = new double[3], Dn = new double[3], Dp = new double[3], Yaw = yaw, Pitch = pitch };
        // the ship rolled about its length: its right and up as they then lie
        double rr = roll * Math.PI / 180, cr = Math.Cos(rr), sr = Math.Sin(rr);
        var right = new double[3]; var up = new double[3];
        for (int i = 0; i < 3; i++) { right[i] = cr * ax.Right[i] + sr * ax.Up[i]; up[i] = cr * ax.Up[i] - sr * ax.Right[i]; }
        double hr2 = Math.Abs(cr) * hr + Math.Abs(sr) * hu, hu2 = Math.Abs(cr) * hu + Math.Abs(sr) * hr;
        for (int i = 0; i < 3; i++)
        {
            double ph = c * right[i] + s * ax.Forward[i];          // level, towards the viewer
            t.Ac[i] = c * ax.Forward[i] - s * right[i];
            t.Dn[i] = cp * up[i] - sp * ph;
            t.Dp[i] = cp * ph + sp * up[i];
        }
        double rh = Math.Sqrt(hr2 * hr2 + hf * hf), hd = hu2 * cp + Math.Abs(rh * sp);
        if (level)
        {
            // the ship is tilted first (as it is seen from yaw 0), then turned about the picture's vertical: the turning
            // stays level on the screen whatever the tilt
            var X = new double[3]; var Y = new double[3]; var Z = new double[3];
            for (int i = 0; i < 3; i++) { X[i] = ax.Forward[i]; Y[i] = cp * up[i] - sp * right[i]; Z[i] = cp * right[i] + sp * up[i]; }
            for (int i = 0; i < 3; i++) { t.Ac[i] = c * X[i] - s * Z[i]; t.Dn[i] = Y[i]; t.Dp[i] = c * Z[i] + s * X[i]; }
            double Ext(double[] v) => Math.Abs(v[0]) * sx + Math.Abs(v[1]) * sy + Math.Abs(v[2]) * sz;
            double ex = Ext(X), ez = Ext(Z);
            rh = Math.Sqrt(ex * ex + ez * ez); hd = Ext(Y);
        }
        double ca = t.Ac[0] * cx + t.Ac[1] * cy + t.Ac[2] * cz, cd = t.Dn[0] * cx + t.Dn[1] * cy + t.Dn[2] * cz;
        t.Na = 2 * rh; t.Nd = 2 * hd;
        t.A0 = ca - rh + 0.5; t.D1 = cd + hd - 0.5;
        return t;
    }

    /// <summary>The ship from any angle, in the chosen look.</summary>
    public static Picture RenderTurn(IList<ShipPart> parts, HullAxes axes, TurnView turn, int maxPx, Func<string, MwmMesh> load, Look look = Look.Lines, string highlight = null)
    {
        return Finished(RenderTurnBase(parts, axes, turn, maxPx, load, BasisOf(look), highlight), look, parts, false);
    }

    /// <summary>The drawing a look is made from: the surface looks are their own, bold comes from the lines, and the
    /// x-ray family from the x-ray. Looks with one basis share the costly part of the drawing.</summary>
    public static Look BasisOf(Look look) =>
        look == Look.Blend || look == Look.Outline ? look : look == Look.Lines || look == Look.Bold ? Look.Lines : Look.Xray;

    /// <summary>The looks, grouped by the drawing they share.</summary>
    public static readonly Look[][] LookGroups =
    {
        new[] { Look.Lines }, new[] { Look.Xray, Look.Glow, Look.Streak }, new[] { Look.Blend },
    };

    /// <summary>The ship from any angle in a basis look (BasisOf): the costly part, before a look's own finish.</summary>
    public static Picture RenderTurnBase(IList<ShipPart> parts, HullAxes axes, TurnView turn, int maxPx, Func<string, MwmMesh> load, Look basis, string highlight = null)
    {
        var pic = ShipSurface.Render(parts, axes, Side.Side, maxPx, load, basis, ShipHighlight.Parse(highlight), turn);
        pic.See = null;
        return pic;
    }

    /// <summary>The ship from one angle in several basis looks, from one drawing of its surfaces.</summary>
    public static Picture[] RenderTurnBases(IList<ShipPart> parts, HullAxes axes, TurnView turn, int maxPx, Func<string, MwmMesh> load, Look[] bases)
    {
        var pics = ShipSurface.RenderMany(parts, axes, Side.Side, maxPx, load, bases, ShipHighlight.Parse("none"), turn);
        foreach (var p in pics) p.See = null;
        return pics;
    }

    /// <summary>A basis drawing finished as one of its looks. copy: leave the basis as it is (to finish it again).</summary>
    public static Picture Finished(Picture basis, Look look, IList<ShipPart> parts, bool copy)
    {
        var pic = basis;
        if (copy)
            pic = new Picture { W = basis.W, H = basis.H, A = (byte[])basis.A.Clone(), Cell = basis.Cell, Pad = basis.Pad, Across0 = basis.Across0,
                                Down1 = basis.Down1, View = basis.View, Rot = basis.Rot, Axes = basis.Axes, At = basis.At };
        if (pic.IsEmpty) return pic;
        if (look == Look.Bold) Thicken(pic);
        else if (look == Look.Plates) Plates(pic, parts);
        else if (look == Look.Glow) Glow(pic);
        else if (look == Look.Streak) Streak(pic);
        Pad4(pic);
        return pic;
    }

    /// <summary>Widens the picture to whole blocks of four pixels (empty on the right and below), as compressed
    /// textures need. The block mapping counts from the top left, so it stays right.</summary>
    private static void Pad4(Picture p)
    {
        int w = (p.W + 3) & ~3, h = (p.H + 3) & ~3;
        if (p.IsEmpty || (w == p.W && h == p.H) || p.A.Length != p.W * p.H) return;
        var a = new byte[w * h];
        for (int y = 0; y < p.H; y++) Buffer.BlockCopy(p.A, y * p.W, a, y * w, p.W);
        p.A = a; p.W = w; p.H = h;
    }

    /// <summary>The image name of one picture of the turning view.</summary>
    public static string TurnImage(int shape, int frame) => "Ships/HullView_Turn_" + ((uint)shape).ToString("x8") + "_" + frame.ToString("00");

    /// <summary>The picture, plus where the ship's cells fall in it (for drawing damage on top).</summary>
    public sealed class Picture
    {
        public int W, H;
        /// <summary>Brightness (alpha) per pixel, 0..255; the colour is white.</summary>
        public byte[] A = new byte[0];
        /// <summary>Pixels per grid cell and the margin around the ship.</summary>
        public float Cell; public int Pad;
        /// <summary>Lowest cell across, highest cell down (the picture's top is the ship's nose / top).</summary>
        public int Across0, Down1;
        public Side View;
        /// <summary>Quarter turns clockwise the picture was turned after drawing (see Rotated).</summary>
        public int Rot;
        public HullAxes Axes = new HullAxes();
        public bool IsEmpty => W == 0;
        /// <summary>While drawing the blend look: how see-through each pixel is (thin hull, 0..1). Not kept.</summary>
        internal float[] See;
        /// <summary>Set for a picture from any angle (the turning view); null for the six whole-cell sides.</summary>
        public TurnView At;
        /// <summary>The drawn ship's own silhouette as row runs (fractions 0..1 of the picture), from Silhouette; null when
        /// not worked out (the blocks' boxes are used instead).</summary>
        public List<(float Y0, float Y1, float X0, float X1)> Hull;

        /// <summary>Where a block lands in the picture, as fractions 0..1 of its width and height.</summary>
        public (float X, float Y, float W, float H) Box(HullBlock b)
        {
            if (At != null)
            {
                // any angle: the box round the block's eight corners
                double lo = double.MaxValue, hi = double.MinValue, top = double.MinValue, bot = double.MaxValue;
                for (int i = 0; i < 8; i++)
                {
                    double x = (i & 1) == 0 ? Math.Min(b.X0, b.X1) - 0.5 : Math.Max(b.X0, b.X1) + 0.5;
                    double y = (i & 2) == 0 ? Math.Min(b.Y0, b.Y1) - 0.5 : Math.Max(b.Y0, b.Y1) + 0.5;
                    double z = (i & 4) == 0 ? Math.Min(b.Z0, b.Z1) - 0.5 : Math.Max(b.Z0, b.Z1) + 0.5;
                    double a = At.Ac[0] * x + At.Ac[1] * y + At.Ac[2] * z, d = At.Dn[0] * x + At.Dn[1] * y + At.Dn[2] * z;
                    lo = Math.Min(lo, a); hi = Math.Max(hi, a); bot = Math.Min(bot, d); top = Math.Max(top, d);
                }
                float px0 = (float)(Pad + (lo - At.A0 + 0.5) * Cell), px1 = (float)(Pad + (hi - At.A0 + 0.5) * Cell);
                float py0 = (float)(Pad + (At.D1 - top + 0.5) * Cell), py1 = (float)(Pad + (At.D1 - bot + 0.5) * Cell);
                return (px0 / W, py0 / H, (px1 - px0) / W, (py1 - py0) / H);
            }
            Spans(b, Axes, View, 0, out int a0, out int a1, out int d0, out int d1);
            bool odd = (Rot & 1) == 1;
            float bw = odd ? H : W, bh = odd ? W : H;      // the size as drawn, before turning
            float x0 = Pad + (a0 - Across0) * Cell, x1 = Pad + (a1 - Across0 + 1) * Cell;
            float y0 = Pad + (Down1 - d1) * Cell, y1 = Pad + (Down1 - d0 + 1) * Cell;
            return Turn((x0 / bw, y0 / bh, (x1 - x0) / bw, (y1 - y0) / bh), Rot);
        }
    }

    /// <summary>A box in fractions of a picture, after the picture is turned rot quarter turns clockwise.</summary>
    public static (float X, float Y, float W, float H) Turn((float X, float Y, float W, float H) r, int rot)
    {
        for (int i = 0; i < (rot & 3); i++) r = (1 - r.Y - r.H, r.X, r.H, r.W);
        return r;
    }

    /// <summary>The picture turned rot quarter turns clockwise (pixels and the block mapping); the same picture for 0.</summary>
    public static Picture Rotated(Picture p, int rot)
    {
        rot &= 3;
        if (rot == 0 || p == null) return p;
        var q = new Picture { Cell = p.Cell, Pad = p.Pad, Across0 = p.Across0, Down1 = p.Down1, View = p.View, Axes = p.Axes, Rot = (p.Rot + rot) & 3 };
        int w = p.W, h = p.H;
        byte[] a = p.A;
        for (int t = 0; t < rot; t++)
        {
            // clockwise: pixel (x, y) goes to (h - 1 - y, x) in an h x w picture
            var b = new byte[a.Length];
            if (a.Length == w * h)
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++) b[x * h + (h - 1 - y)] = a[y * w + x];
            a = a.Length == w * h ? b : a;
            int s = w; w = h; h = s;
        }
        q.W = w; q.H = h; q.A = a;
        return q;
    }

    /// <summary>A block's cells across the picture (a) and up it (d).</summary>
    private static void Spans(HullBlock b, HullAxes ax, Side view, int rot, out int a0, out int a1, out int d0, out int d1)
    {
        var (ac, dn, _) = AxesOf(ax, view, rot);
        HullAxes.Span(b, ac, out a0, out a1); HullAxes.Span(b, dn, out d0, out d1);
    }

    /// <summary>The image name for a ship's picture: changes with its shape, so the game never shows an old copy.</summary>
    public static string ImageName(Side view, int shape, int rot = 0) =>
        "Ships/HullView_Ship" + view + (((rot % 4) + 4) % 4 == 0 ? "" : "R" + (((rot % 4) + 4) % 4 * 90)) + "_" + ((uint)shape).ToString("x8");

    /// <summary>
    /// How the ship is drawn. Lines: what you'd see of the hull from that side (armour from its real slopes, the outline,
    /// folds and steps bright, the blocks' fine detail faint). Outline: only the hull's outline, doubled, with dashed lines
    /// where its sections change width. Xray: every block's edges through the whole ship. Blend: Lines, shaded by height
    /// with shadows below the steps, the outside fittings' detail brighter, and a faint x-ray of what's inside.
    /// Bold: Lines with the hull's edges and the fittings' outlines drawn thick (a damage scan's heavy strokes).
    /// Plates: the x-ray over see-through panes, one per block, so the ship is denser where more is stacked.
    /// Glow: the x-ray with a soft light around every line (a lit blueprint).
    /// Streak: the x-ray with its bright lines smeared along the ship's length (a sensor composite).
    /// </summary>
    public enum Look { Lines, Outline, Xray, Blend, Bold, Plates, Glow, Streak }

    /// <summary>The looks on offer. Outline, bold and plates were removed (their drawing code is no longer reached).</summary>
    public static readonly string[] LookNames = { "lines", "xray", "blend", "glow", "streak" };

    public static Look ParseLook(string s)
    {
        switch ((s ?? "").Trim().ToLowerInvariant())
        {
            case "xray": case "plates": return Look.Xray;      // a removed look falls back to the drawing it was made from
            case "blend": return Look.Blend;
            case "glow": return Look.Glow;
            case "streak": return Look.Streak;
            default: return Look.Lines;
        }
    }

    /// <summary>A number that changes when the ship's blocks (positions and sizes) or the look change, not when they're damaged.</summary>
    /// <summary>The outline look draws round the drives themselves and leaves out the armour skirting beside them.</summary>
    public static bool OutlineDrives;
    private const int ArtVersion = 9;

    public static int Shape(IEnumerable<HullBlock> blocks, HullAxes axes, Look look = Look.Lines, string highlight = null)
    {
        unchecked
        {
            // (+ the art's version, so pictures drawn by an older build are made again)
            int h = 17 + (axes?.Stamp ?? 0) * 31 + (int)look * 0x3C6EF35 + ArtVersion * 7919, n = 0;
            if (look == Look.Outline && OutlineDrives) h += 977;
            foreach (char c in ShipHighlight.Normalize(highlight)) h = h * 33 + c;      // (not string.GetHashCode: it changes per run)
            foreach (var b in blocks)
            {
                // order-free: add each block's own hash
                int x = b.X0 * 73856093 ^ b.Y0 * 19349663 ^ b.Z0 * 83492791;
                x = x * 31 + (b.X1 - b.X0) * 7 + (b.Y1 - b.Y0) * 131 + (b.Z1 - b.Z0) * 1031 + (int)b.Kind;
                h += x * 2654435 + (x >> 13); n++;
            }
            return h * 31 + n;
        }
    }

    /// <summary>Adds what each block is and how it is turned to a shape number, so a saved picture is only used again
    /// for the very same ship (two different blocks can fill the same cells).</summary>
    public static int ShapeWith(int shape, IEnumerable<ShipPart> parts)
    {
        unchecked
        {
            int h = 0;
            foreach (var p in parts)
            {
                int t = 23;
                foreach (char c in p.Type ?? "") t = t * 33 + c;
                if (p.Fwd != null) t = t * 31 + p.Fwd[0] * 3 + p.Fwd[1] * 5 + p.Fwd[2] * 7;
                if (p.Up != null) t = t * 31 + p.Up[0] * 11 + p.Up[1] * 13 + p.Up[2] * 17;
                int x = (p.Box.X0 * 73856093 ^ p.Box.Y0 * 19349663 ^ p.Box.Z0 * 83492791) + t;
                h += x * 2654435 + (x >> 11);
            }
            return shape * 31 + h;
        }
    }

    /// <summary>A set of pictures' sizes and frames as text, to use the saved images again without drawing them.</summary>
    public static string SetText(IList<Picture> pics)
    {
        var sb = new System.Text.StringBuilder("#HULLSET1|" + pics.Count + "\n");
        foreach (var p in pics)
        {
            sb.Append(p.W).Append('|').Append(p.H).Append('|').Append(p.Cell.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
              .Append(p.Pad).Append('|').Append(p.Across0).Append('|').Append(p.Down1);
            if (p.Hull != null && p.Hull.Count > 0)
            {
                // the silhouette, in 1/1000ths of the picture
                sb.Append('|');
                foreach (var r in p.Hull)
                    sb.Append((int)Math.Round(r.Y0 * 1000)).Append(',').Append((int)Math.Round(r.Y1 * 1000)).Append(',')
                      .Append((int)Math.Round(r.X0 * 1000)).Append(',').Append((int)Math.Round(r.X1 * 1000)).Append(';');
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>The drawn ship's silhouette from its picture: a coarse grid of where anything is drawn, filled in between
    /// the outermost marks of each row and column (so the gaps between lines count as hull), as row runs.</summary>
    public static List<(float Y0, float Y1, float X0, float X1)> Silhouette(Picture p, int rows = 180)
    {
        var runs = new List<(float, float, float, float)>();
        if (p == null || p.W <= 0 || p.H <= 0 || p.A == null || p.A.Length < p.W * p.H) return runs;
        rows = Math.Max(8, Math.Min(rows, p.H));
        int cols = Math.Max(8, Math.Min(Math.Min(480, p.W), (int)Math.Round(rows * p.W / (double)p.H)));
        const int Lit = 56;      // above a glow's soft light
        var on = new bool[rows * cols];
        for (int y = 0; y < p.H; y++)
        {
            int gy = Math.Min(rows - 1, y * rows / p.H);
            for (int x = 0; x < p.W; x++)
                if (p.A[y * p.W + x] >= Lit) on[gy * cols + Math.Min(cols - 1, x * cols / p.W)] = true;
        }
        var top = new int[cols]; var bottom = new int[cols];
        for (int x = 0; x < cols; x++)
        {
            top[x] = rows; bottom[x] = -1;
            for (int y = 0; y < rows; y++) if (on[y * cols + x]) { if (top[x] == rows) top[x] = y; bottom[x] = y; }
        }
        for (int y = 0; y < rows; y++)
        {
            int lo = cols, hi = -1;
            for (int x = 0; x < cols; x++) if (on[y * cols + x]) { if (lo == cols) lo = x; hi = x; }
            int x0 = lo;
            while (x0 <= hi)
            {
                if (!(y >= top[x0] && y <= bottom[x0])) { x0++; continue; }
                int e = x0;
                while (e + 1 <= hi && y >= top[e + 1] && y <= bottom[e + 1]) e++;
                runs.Add((y / (float)rows, (y + 1) / (float)rows, x0 / (float)cols, (e + 1) / (float)cols));
                x0 = e + 1;
            }
        }
        return runs;
    }

    /// <summary>Reads SetText back: one picture per line, without pixels. Null when it isn't a whole set of count pictures.</summary>
    public static Picture[] SetFrom(string text, int count)
    {
        var lines = (text ?? "").Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length != count + 1 || lines[0] != "#HULLSET1|" + count) return null;
        var pics = new Picture[count];
        for (int i = 0; i < count; i++)
        {
            var f = lines[i + 1].Split('|');
            var p = new Picture();
            if ((f.Length != 6 && f.Length != 7) || !int.TryParse(f[0], out p.W) || !int.TryParse(f[1], out p.H) ||
                !float.TryParse(f[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out p.Cell) ||
                !int.TryParse(f[3], out p.Pad) || !int.TryParse(f[4], out p.Across0) || !int.TryParse(f[5], out p.Down1) || p.W <= 0 || p.H <= 0) return null;
            if (f.Length == 7)
            {
                p.Hull = new List<(float, float, float, float)>();
                foreach (var run in f[6].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var q = run.Split(',');
                    if (q.Length == 4 && int.TryParse(q[0], out int a) && int.TryParse(q[1], out int b) && int.TryParse(q[2], out int c0) && int.TryParse(q[3], out int c1))
                        p.Hull.Add((a / 1000f, b / 1000f, c0 / 1000f, c1 / 1000f));
                }
            }
            pics[i] = p;
        }
        return pics;
    }

    /// <summary>Draws the ship from its blocks' boxes only (no models). The longest side is at most maxPx pixels.</summary>
    public static Picture Render(IEnumerable<HullBlock> blocks, HullAxes axes, Side view, int maxPx = 1024)
    {
        var parts = new List<ShipPart>();
        foreach (var b in blocks) parts.Add(new ShipPart { Box = b, Armor = b.Kind == HullKind.Armor });
        return Render(parts, axes, view, maxPx, null);
    }

    /// <summary>Line strengths (before the light curve).</summary>
    public static double Exposure = 2.2;
    public const float ModelLine = 0.16f, ArmorLine = 0.10f, BoxLine = 0.22f, EdgeLine = 0.75f;

    /// <summary>
    /// Draws the ship in one of the looks (see Look). The longest side is at most maxPx pixels. load reads a block's model
    /// (MwmMesh.Load); without it every block is drawn as its box.
    /// </summary>
    public static Picture Render(IList<ShipPart> parts, HullAxes axes, Side view, int maxPx, Func<string, MwmMesh> load, Look look = Look.Lines, string highlight = null)
    {
        // the x-ray family is drawn from the blocks' real shapes, as the 3D view's is (before: armour as plain boxes)
        if (look == Look.Xray) return Xray(parts, axes, view, maxPx, load, highlight);
        if (look == Look.Plates || look == Look.Glow || look == Look.Streak)
        {
            var xr = Xray(parts, axes, view, maxPx, load, highlight);
            if (xr.IsEmpty) return xr;
            if (look == Look.Plates) Plates(xr, parts);
            else if (look == Look.Glow) Glow(xr);
            else Streak(xr);
            return xr;
        }
        if (look == Look.Bold)
        {
            var bp = ShipSurface.Render(parts, axes, view, maxPx, load, Look.Lines, ShipHighlight.Parse(highlight));
            bp.See = null;
            if (!bp.IsEmpty) Thicken(bp);
            return bp;
        }
        var pic = ShipSurface.Render(parts, axes, view, maxPx, load, look, ShipHighlight.Parse(highlight));
        if (look == Look.Blend)
        {
            // a faint x-ray on top: the fittings and structure inside the hull, like shadows through it
            var x = Xray(parts, axes, view, maxPx, load, null);
            if (x.W == pic.W && x.H == pic.H)
                for (int i = 0; i < pic.A.Length; i++)
                {
                    // thin panels and fittings let more of what's behind them show
                    float k = XrayInBlend + (XrayThin - XrayInBlend) * (pic.See != null ? pic.See[i] : 0);
                    pic.A[i] = (byte)(255 - (255 - pic.A[i]) * (255 - x.A[i] * k) / 255);
                }
            pic.See = null;
        }
        return pic;
    }

    private const float XrayInBlend = 0.3f, XrayThin = 0.9f;

    /// <summary>The x-ray of one side: every block's real shape, the lines in view and (fainter) those behind the hull.</summary>
    private static Picture Xray(IList<ShipPart> parts, HullAxes axes, Side view, int maxPx, Func<string, MwmMesh> load, string highlight)
    {
        var p = ShipSurface.Render(parts, axes, view, maxPx, load, Look.Xray, ShipHighlight.Parse(highlight));
        p.See = null;
        return p;
    }

    // ------------------------------------------------------------------ the extra looks (worked on a finished picture)

    /// <summary>Two layers as light: what either lets through (a screen blend).</summary>
    private static byte Screen(byte a, float b) => (byte)Math.Min(255, (int)(255 - (255 - a) * (1 - Math.Max(0, Math.Min(1, b))) + 0.5f));

    /// <summary>Bold: the bright lines (edges, outlines) grown a few pixels; the faint detail stays thin.</summary>
    private static void Thicken(Picture p)
    {
        int W = p.W, H = p.H, r = Math.Max(1, (int)Math.Round(Math.Max(W, H) / 520f));
        var bright = new float[W * H];
        for (int i = 0; i < bright.Length; i++) bright[i] = p.A[i] >= 110 ? p.A[i] / 255f : 0;
        var grown = MaxFilter(bright, W, H, r);
        for (int i = 0; i < p.A.Length; i++) p.A[i] = Math.Max(p.A[i], (byte)(grown[i] * 0.94f * 255));
    }

    /// <summary>Plates: every block a see-through pane over its cells; panes stack, so the busy middle of the ship is denser.</summary>
    private static void Plates(Picture p, IList<ShipPart> parts)
    {
        int W = p.W, H = p.H, ww = W + 1;
        var diff = new int[(W + 1) * (H + 1)];
        foreach (var part in parts)
        {
            var b = p.Box(part.Box);
            int x0 = Math.Max(0, (int)Math.Floor(b.X * W) + 1), y0 = Math.Max(0, (int)Math.Floor(b.Y * H) + 1);
            int x1 = Math.Min(W, (int)Math.Ceiling((b.X + b.W) * W) - 1), y1 = Math.Min(H, (int)Math.Ceiling((b.Y + b.H) * H) - 1);
            if (x1 <= x0 || y1 <= y0) continue;
            diff[y0 * ww + x0]++; diff[y0 * ww + x1]--; diff[y1 * ww + x0]--; diff[y1 * ww + x1]++;
        }
        // running sums turn the corner marks into how many panes cover each pixel
        for (int y = 0; y <= H; y++) for (int x = 1; x <= W; x++) diff[y * ww + x] += diff[y * ww + x - 1];
        for (int y = 1; y <= H; y++) for (int x = 0; x <= W; x++) diff[y * ww + x] += diff[(y - 1) * ww + x];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int n = diff[y * ww + x];
                if (n <= 0) continue;
                float f = (float)(1 - Math.Exp(-0.09 * n)) * 0.6f;
                int i = y * W + x;
                p.A[i] = Screen(p.A[i], f);
            }
    }

    /// <summary>Glow: a soft light around the lines, as if the drawing were lit from behind.</summary>
    private static void Glow(Picture p)
    {
        int W = p.W, H = p.H, r = Math.Max(2, (int)Math.Round(Math.Max(W, H) / 170f));
        var g = new float[W * H];
        for (int i = 0; i < g.Length; i++) g[i] = p.A[i] / 255f;
        for (int pass = 0; pass < 3; pass++) g = BoxBlur(g, W, H, r);
        for (int i = 0; i < p.A.Length; i++) p.A[i] = Screen((byte)(p.A[i] * 0.9f), Math.Min(1f, g[i] * 2.2f) * 0.5f);
    }

    /// <summary>Streak: the brightest lines smeared a short way along the ship's length, fading both ways (a sensor
    /// composite's trails). Trails stay inside the hull's span on each line, so the picture keeps a clean edge.</summary>
    private static void Streak(Picture p)
    {
        int W = p.W, H = p.H;
        bool alongX = W >= H;
        float len = Math.Max(W, H) / 24f, keep = (float)Math.Exp(-1 / len);
        const int Bright = 170, Hull = 40;
        var s = new float[W * H];
        int lines = alongX ? H : W, n = alongX ? W : H;
        var lo = new int[lines]; var hi = new int[lines];
        for (int l = 0; l < lines; l++)
        {
            lo[l] = n; hi[l] = -1;
            for (int j = 0; j < n; j++)
                if (p.A[alongX ? l * W + j : j * W + l] >= Hull) { if (lo[l] == n) lo[l] = j; hi[l] = j; }
            if (hi[l] < 0) continue;
            float run = 0;
            for (int j = lo[l]; j <= hi[l]; j++)
            {
                int i = alongX ? l * W + j : j * W + l;
                float v = p.A[i] >= Bright ? p.A[i] / 255f : 0;
                run = Math.Max(v, run * keep); s[i] = run;
            }
            run = 0;
            for (int j = hi[l]; j >= lo[l]; j--)
            {
                int i = alongX ? l * W + j : j * W + l;
                float v = p.A[i] >= Bright ? p.A[i] / 255f : 0;
                run = Math.Max(v, run * keep); s[i] = Math.Max(s[i], run);
            }
        }
        // a little height to the trails, so they read as streaks rather than hair lines, then cut back to the hull
        s = BoxBlur1(s, W, H, 1, alongX);
        for (int l = 0; l < lines; l++)
            for (int j = 0; j < n; j++)
                if (j < lo[l] || j > hi[l]) s[alongX ? l * W + j : j * W + l] = 0;
        for (int i = 0; i < p.A.Length; i++) p.A[i] = Screen(p.A[i], s[i] * 0.22f);
    }

    private static float[] MaxFilter(float[] a, int W, int H, int r)
    {
        var t = new float[a.Length];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float m = 0;
                for (int d = Math.Max(0, x - r); d <= Math.Min(W - 1, x + r); d++) m = Math.Max(m, a[y * W + d]);
                t[y * W + x] = m;
            }
        var o = new float[a.Length];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float m = 0;
                for (int d = Math.Max(0, y - r); d <= Math.Min(H - 1, y + r); d++) m = Math.Max(m, t[d * W + x]);
                o[y * W + x] = m;
            }
        return o;
    }

    private static float[] BoxBlur(float[] a, int W, int H, int r) => BoxBlur1(BoxBlur1(a, W, H, r, false), W, H, r, true);

    /// <summary>A running-sum box blur along x (vertical false) or along y.</summary>
    private static float[] BoxBlur1(float[] a, int W, int H, int r, bool vertical)
    {
        var o = new float[a.Length];
        int lines = vertical ? W : H, n = vertical ? H : W;
        float inv = 1f / (2 * r + 1);
        for (int l = 0; l < lines; l++)
        {
            float sum = 0;
            for (int j = 0; j <= r && j < n; j++) sum += a[vertical ? j * W + l : l * W + j];
            for (int j = 0; j < n; j++)
            {
                o[vertical ? j * W + l : l * W + j] = sum * inv;
                int add = j + r + 1, sub = j - r;
                if (add < n) sum += a[vertical ? add * W + l : l * W + add];
                if (sub >= 0) sum -= a[vertical ? sub * W + l : l * W + sub];
            }
        }
        return o;
    }

    /// <summary>
    /// The X-ray look: each block's model edges (or its box, without a model), armour as its outer faces only, and the
    /// silhouette on top, all seen through the ship. Lines nearer the viewer are brighter.
    /// </summary>
    private static Picture RenderXray(IList<ShipPart> parts, HullAxes axes, Side view, int maxPx, Func<string, MwmMesh> load)
    {
        axes = axes ?? new HullAxes();
        var pic = new Picture { View = view, Axes = axes };
        if (parts.Count == 0) return pic;
        // picture axes: across, down (the top of the picture is the high end) and depth (towards the viewer)
        var (ac, dn, dp) = AxesOf(axes, view);
        int A0 = int.MaxValue, A1 = int.MinValue, D0 = int.MaxValue, D1 = int.MinValue, P0 = int.MaxValue, P1 = int.MinValue;
        var cells = new HashSet<long>();
        foreach (var p in parts)
        {
            var b = p.Box;
            HullAxes.Span(b, ac, out int a0, out int a1); HullAxes.Span(b, dn, out int d0, out int d1); HullAxes.Span(b, dp, out int p0, out int p1);
            A0 = Math.Min(A0, a0); A1 = Math.Max(A1, a1); D0 = Math.Min(D0, d0); D1 = Math.Max(D1, d1); P0 = Math.Min(P0, p0); P1 = Math.Max(P1, p1);
            for (int x = Math.Min(b.X0, b.X1); x <= Math.Max(b.X0, b.X1); x++)
                for (int y = Math.Min(b.Y0, b.Y1); y <= Math.Max(b.Y0, b.Y1); y++)
                    for (int z = Math.Min(b.Z0, b.Z1); z <= Math.Max(b.Z0, b.Z1); z++) cells.Add(Cell(x, y, z));
        }
        int na = A1 - A0 + 1, nd = D1 - D0 + 1;
        float cell = (float)Math.Floor(Math.Max(2, Math.Min(160, (maxPx - 10) / (float)Math.Max(na, nd))) * 4) / 4;
        int pad = 4, W = (int)Math.Ceiling(na * cell) + 2 * pad, H = (int)Math.Ceiling(nd * cell) + 2 * pad;
        pic.W = W; pic.H = H; pic.Cell = cell; pic.Pad = pad; pic.Across0 = A0; pic.Down1 = D1;
        var acc = new float[W * H];
        float depthSpan = Math.Max(1, P1 - P0 + 1);

        // a point in grid cells (cell centres at whole numbers) -> picture pixels and nearness 0..1
        (float X, float Y, float N) Project(double x, double y, double z)
        {
            double a = ac[0] * x + ac[1] * y + ac[2] * z, d = dn[0] * x + dn[1] * y + dn[2] * z, q = dp[0] * x + dp[1] * y + dp[2] * z;
            return ((float)(pad + (a - A0 + 0.5) * cell), (float)(pad + (D1 - d + 0.5) * cell), (float)((q - P0 + 0.5) / depthSpan));
        }
        void Line((float X, float Y, float N) p, (float X, float Y, float N) q, float w)
        {
            w *= 0.4f + 0.6f * Math.Max(0, Math.Min(1, (p.N + q.N) / 2));
            float dx = q.X - p.X, dy = q.Y - p.Y;
            int n = (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dy)));
            if (n == 0) { Splat(p.X, p.Y, w); return; }
            for (int i = 0; i <= n; i++) Splat(p.X + dx * i / n, p.Y + dy * i / n, w);
        }
        void Splat(float x, float y, float w)
        {
            // two-pixel split across, so thin lines don't shimmer
            int ix = (int)Math.Floor(x - 0.5f), iy = (int)Math.Floor(y - 0.5f);
            float fx = x - 0.5f - ix, fy = y - 0.5f - iy;
            Put(ix, iy, w * (1 - fx) * (1 - fy)); Put(ix + 1, iy, w * fx * (1 - fy)); Put(ix, iy + 1, w * (1 - fx) * fy); Put(ix + 1, iy + 1, w * fx * fy);
        }
        void Put(int x, int y, float v) { if (x >= 0 && y >= 0 && x < W && y < H) acc[y * W + x] += v; }

        var dirs = new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
        foreach (var p in parts)
        {
            var b = p.Box;
            int x0 = Math.Min(b.X0, b.X1), x1 = Math.Max(b.X0, b.X1), y0 = Math.Min(b.Y0, b.Y1), y1 = Math.Max(b.Y0, b.Y1), z0 = Math.Min(b.Z0, b.Z1), z1 = Math.Max(b.Z0, b.Z1);
            if (p.Armor)
            {
                // armour: only faces open to space, as panels (their four edges)
                for (int x = x0; x <= x1; x++)
                    for (int y = y0; y <= y1; y++)
                        for (int z = z0; z <= z1; z++)
                            foreach (var (dx, dy, dz) in dirs)
                            {
                                if (cells.Contains(Cell(x + dx, y + dy, z + dz))) continue;
                                Face(x, y, z, dx, dy, dz, (u, v) => Line(u, v, ArmorLine));
                            }
                continue;
            }
            var mesh = load != null && p.Model != null ? load(p.Model) : null;
            if (mesh == null || mesh.Count == 0)
            {
                // no model: the block's box
                BoxEdges(x0 - 0.5, y0 - 0.5, z0 - 0.5, x1 + 0.5, y1 + 0.5, z1 + 0.5, (u, v) => Line(Project(u.Item1, u.Item2, u.Item3), Project(v.Item1, v.Item2, v.Item3), BoxLine));
                continue;
            }
            double cx = (x0 + x1) / 2.0, cy = (y0 + y1) / 2.0, cz = (z0 + z1) / 2.0, s = 1.0 / p.CellM;
            var rt = ShipBlueprint.Cross(p.Fwd, p.Up); var up = p.Up; var fw = p.Fwd;
            (float, float, float) Place((float X, float Y, float Z) m)
            {
                // model space: X right, Y up, Z back
                double gx = cx + (rt[0] * m.X + up[0] * m.Y - fw[0] * m.Z) * s;
                double gy = cy + (rt[1] * m.X + up[1] * m.Y - fw[1] * m.Z) * s;
                double gz = cz + (rt[2] * m.X + up[2] * m.Y - fw[2] * m.Z) * s;
                return Project(gx, gy, gz);
            }
            // the block's half size in its own axes (metres), plus a little: edges reaching past it are bad data
            double hx = (Math.Abs(rt[0]) * (x1 - x0 + 1) + Math.Abs(rt[1]) * (y1 - y0 + 1) + Math.Abs(rt[2]) * (z1 - z0 + 1)) * p.CellM / 2 + 0.6;
            double hy = (Math.Abs(up[0]) * (x1 - x0 + 1) + Math.Abs(up[1]) * (y1 - y0 + 1) + Math.Abs(up[2]) * (z1 - z0 + 1)) * p.CellM / 2 + 0.6;
            double hz = (Math.Abs(fw[0]) * (x1 - x0 + 1) + Math.Abs(fw[1]) * (y1 - y0 + 1) + Math.Abs(fw[2]) * (z1 - z0 + 1)) * p.CellM / 2 + 0.6;
            bool In((float X, float Y, float Z) m) => Math.Abs(m.X) <= hx && Math.Abs(m.Y) <= hy && Math.Abs(m.Z) <= hz;
            for (int i = 0; i < mesh.Count; i++)
                if (In(mesh.A[i]) && In(mesh.B[i])) Line(Place(mesh.A[i]), Place(mesh.B[i]), ModelLine);
        }

        void Face(int x, int y, int z, int dx, int dy, int dz, Action<(float, float, float), (float, float, float)> line)
        {
            // the four corners of the face of cell (x,y,z) towards (dx,dy,dz)
            double fx = x + dx * 0.5, fy = y + dy * 0.5, fz = z + dz * 0.5;
            (double, double, double)[] c = dx != 0 ? new[] { (fx, y - .5, z - .5), (fx, y + .5, z - .5), (fx, y + .5, z + .5), (fx, y - .5, z + .5) }
                : dy != 0 ? new[] { (x - .5, fy, z - .5), (x + .5, fy, z - .5), (x + .5, fy, z + .5), (x - .5, fy, z + .5) }
                : new[] { (x - .5, y - .5, fz), (x + .5, y - .5, fz), (x + .5, y + .5, fz), (x - .5, y + .5, fz) };
            for (int i = 0; i < 4; i++)
            {
                var u = c[i]; var v = c[(i + 1) % 4];
                line(Project(u.Item1, u.Item2, u.Item3), Project(v.Item1, v.Item2, v.Item3));
            }
        }

        // the silhouette: a bright edge where the ship meets space
        var occ = new bool[na * nd];
        foreach (var p in parts)
        {
            HullAxes.Span(p.Box, ac, out int a0, out int a1); HullAxes.Span(p.Box, dn, out int d0, out int d1);
            for (int a = a0; a <= a1; a++) for (int d = d0; d <= d1; d++) occ[(D1 - d) * na + (a - A0)] = true;
        }
        bool Occ(int a, int d) => a >= 0 && d >= 0 && a < na && d < nd && occ[d * na + a];
        for (int d = 0; d < nd; d++)
            for (int a = 0; a < na; a++)
            {
                if (!Occ(a, d)) continue;
                float x0 = pad + a * cell, y0 = pad + d * cell, x1 = x0 + cell, y1 = y0 + cell;
                if (!Occ(a - 1, d)) Line((x0, y0, 1), (x0, y1, 1), EdgeLine);
                if (!Occ(a + 1, d)) Line((x1, y0, 1), (x1, y1, 1), EdgeLine);
                if (!Occ(a, d - 1)) Line((x0, y0, 1), (x1, y0, 1), EdgeLine);
                if (!Occ(a, d + 1)) Line((x0, y1, 1), (x1, y1, 1), EdgeLine);
            }

        // light: a soft curve, so faint lines stay visible and stacked ones saturate
        // scaled to the picture: the brightest few percent of lines saturate, whatever the ship's size and detail
        var lit = new List<float>();
        for (int i = 0; i < acc.Length; i += 3) if (acc[i] > 0.01f) lit.Add(acc[i]);
        lit.Sort();
        float top = lit.Count > 0 ? Math.Max(0.3f, lit[(int)(lit.Count * 0.97)]) : 1;
        double k = Exposure / top;
        pic.A = new byte[W * H];
        for (int i = 0; i < acc.Length; i++)
        {
            double v = 1 - Math.Exp(-k * acc[i]);
            pic.A[i] = (byte)Math.Min(255, (int)(v * 255 + 0.5));
        }
        return pic;
    }

    internal static long Cell(int x, int y, int z) => ((long)(x + 0x100000) << 42) | ((long)(y + 0x100000) << 21) | (long)(z + 0x100000);

    private static void BoxEdges(double x0, double y0, double z0, double x1, double y1, double z1, Action<(double, double, double), (double, double, double)> line)
    {
        var c = new[] { (x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1) };
        int[] e = { 0, 1, 1, 2, 2, 3, 3, 0, 4, 5, 5, 6, 6, 7, 7, 4, 0, 4, 1, 5, 2, 6, 3, 7 };
        for (int i = 0; i < e.Length; i += 2) line(c[e[i]], c[e[i + 1]]);
    }
    /// <summary>The picture as a PNG: white, with the brightness as transparency.</summary>
    /// <summary>The size the ship's pictures are drawn at (longest side): the game scales them down with the DDS's own
    /// mipmaps, the Bridge window and the editor with bicubic filtering.</summary>
    public const int HdPx = 2048;

    /// <summary>The picture as an uncompressed DDS (white, brightness as alpha) with its mipmaps. The game makes no
    /// mipmaps for PNG files, so a big PNG on a small panel flickers and loses its thin lines; this one stays clean at
    /// any size. Each smaller level keeps lines visible (root mean square of the four pixels, not the plain mean).</summary>
    public static byte[] Dds(Picture p)
    {
        int w = Math.Max(1, p.W), h = Math.Max(1, p.H);
        var levels = new List<(int W, int H, byte[] A)>();
        var a = p.W == 0 ? new byte[w * h] : p.A;
        levels.Add((w, h, a));
        while (w > 1 || h > 1)
        {
            int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2);
            var b = new byte[nw * nh];
            for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    double s = 0; int n = 0;
                    for (int j = 0; j < 2; j++)
                        for (int i = 0; i < 2; i++)
                        {
                            int sx = Math.Min(w - 1, x * 2 + i), sy = Math.Min(h - 1, y * 2 + j);
                            double v = a[sy * w + sx]; s += v * v; n++;
                        }
                    b[y * nw + x] = (byte)Math.Min(255, (int)(Math.Sqrt(s / n) + 0.5));
                }
            levels.Add((nw, nh, b)); w = nw; h = nh; a = b;
        }
        using var ms = new MemoryStream();
        var hd = new byte[128];
        void I(int at, int v) { hd[at] = (byte)v; hd[at + 1] = (byte)(v >> 8); hd[at + 2] = (byte)(v >> 16); hd[at + 3] = (byte)(v >> 24); }
        hd[0] = (byte)'D'; hd[1] = (byte)'D'; hd[2] = (byte)'S'; hd[3] = (byte)' ';
        if (Compress && levels[0].W % 4 == 0 && levels[0].H % 4 == 0)
        {
            // BC7 (one 16-step ramp a block): the brightness as colour already multiplied by alpha, as the game wants
            // compressed pictures. A quarter of the size. (BC3 was tried: its four colour steps a block showed as
            // blocky patches beside the lines.)
            I(4, 124); I(8, 0x1 | 0x2 | 0x4 | 0x1000 | 0x20000 | 0x80000);   // caps, height, width, pixel format, mipmap count, linear size
            I(12, levels[0].H); I(16, levels[0].W); I(20, Math.Max(1, levels[0].W / 4) * Math.Max(1, levels[0].H / 4) * 16); I(28, levels.Count);
            I(76, 32); I(80, 0x4); I(84, 0x30315844);                         // pixel format: FourCC "DX10"
            I(108, 0x1000 | 0x8 | 0x400000);
            ms.Write(hd, 0, 128);
            var dx = new byte[20];
            dx[0] = 98; dx[4] = 3; dx[12] = 1;                                // BC7, a 2D texture, one of them
            ms.Write(dx, 0, 20);
            long err = 0, count = 0;
            for (int li = 0; li < levels.Count; li++)
            {
                var b = Bc7(levels[li].W, levels[li].H, levels[li].A, out long e);
                if (li == 0) { err = e; count = (long)levels[li].W * levels[li].H; }
                ms.Write(b, 0, b.Length);
            }
            LastError = count == 0 ? 0 : err / (double)count;
            return ms.ToArray();
        }
        I(4, 124); I(8, 0x1 | 0x2 | 0x4 | 0x8 | 0x1000 | 0x20000);    // caps, height, width, pitch, pixel format, mipmap count
        I(12, levels[0].H); I(16, levels[0].W); I(20, levels[0].W * 4); I(28, levels.Count);
        I(76, 32); I(80, 0x41); I(88, 32);                               // pixel format: RGB + alpha, 32 bits
        I(92, 0x00FF0000); I(96, 0x0000FF00); I(100, 0x000000FF); I(104, unchecked((int)0xFF000000));
        I(108, 0x1000 | 0x8 | 0x400000);                                 // texture, complex, mipmaps
        ms.Write(hd, 0, 128);
        foreach (var l in levels)
        {
            var px = new byte[l.W * l.H * 4];
            for (int i = 0; i < l.A.Length; i++) { byte g = Lift[l.A[i]]; px[i * 4] = g; px[i * 4 + 1] = g; px[i * 4 + 2] = g; px[i * 4 + 3] = l.A[i]; }
            ms.Write(px, 0, px.Length);
        }
        return ms.ToArray();
    }

    /// <summary>Save the pictures compressed (BC7, a quarter of the size). Off: uncompressed, as before.</summary>
    public static bool Compress = true;
    /// <summary>The last compressed picture's mean error, in brightness steps of 255 (for checking).</summary>
    public static double LastError;

    /// <summary>The colour to store for a brightness. The game shows a picture's colour as light (it reads it as sRGB and
    /// blends it already multiplied by alpha), so the colour is the brightness itself: it then shows as bright as it was
    /// drawn. (Storing white times alpha instead, as the game does for uncompressed pictures, lifts everything faint: a
    /// glow's far edge or a fill of 1 in 255 shows as 20 in 255, a smudge round the ship.)</summary>
    private static readonly byte[] Pre = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
    /// <summary>For uncompressed pictures, which the game multiplies itself: the colour that comes out as the brightness.</summary>
    private static readonly byte[] Lift = Enumerable.Range(0, 256).Select(i => (byte)Math.Round(Math.Pow(i / 255.0, 1.2 / 2.2) * 255.0)).ToArray();
    private static readonly int[] Ramp = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };

    /// <summary>One level as BC7 blocks (mode 6: one ramp of 16 steps from the block's darkest to its brightest pixel).
    /// The colour is the brightness multiplied in (grey), the alpha the brightness. Each pixel takes the step whose
    /// light is nearest, the light counting for more than the alpha. Empty blocks come out exactly empty.</summary>
    private static byte[] Bc7(int w, int h, byte[] a, out long error)
    {
        int bw = Math.Max(1, (w + 3) / 4), bh = Math.Max(1, (h + 3) / 4);
        var o = new byte[bw * bh * 16];
        var v = new int[16]; var ix = new int[16]; var best = new int[16];
        var lc = new int[16]; var la = new int[16];
        error = 0;
        for (int by = 0; by < bh; by++)
            for (int bx = 0; bx < bw; bx++)
            {
                int min = 255, max = 0;
                for (int j = 0; j < 4; j++)
                    for (int i = 0; i < 4; i++)
                    {
                        int x = Math.Min(w - 1, bx * 4 + i), y = Math.Min(h - 1, by * 4 + j), p = a[y * w + x];
                        v[j * 4 + i] = p;
                        if (p < min) min = p; if (p > max) max = p;
                    }
                int at = (by * bw + bx) * 16;
                o[at] = 0x40;                                   // mode 6
                if (max == 0) continue;                         // all zero: empty
                long bestErr = long.MaxValue, bestLight = 0; int bc0 = 0, ba0 = 0, bc1 = 0, ba1 = 0, bp0 = 0, bp1 = 0;
                for (int p0 = 0; p0 < 2; p0++)
                    for (int p1 = 0; p1 < 2; p1++)
                    {
                        if (min == 0 && p0 == 1) continue;      // empty pixels must stay exactly empty
                        int c0 = Q7(Pre[min], p0), a0 = Q7(min, p0), c1 = Q7(Pre[max], p1), a1 = Q7(max, p1);
                        int C0 = c0 << 1 | p0, A0 = a0 << 1 | p0, C1 = c1 << 1 | p1, A1 = a1 << 1 | p1;
                        for (int q = 0; q < 16; q++) { lc[q] = ((64 - Ramp[q]) * C0 + Ramp[q] * C1 + 32) >> 6; la[q] = ((64 - Ramp[q]) * A0 + Ramp[q] * A1 + 32) >> 6; }
                        long e = 0, light = 0;
                        for (int k = 0; k < 16; k++)
                        {
                            int want = Pre[v[k]], bi = 0; long bd = long.MaxValue;
                            if (v[k] == 0 && min == 0) { ix[k] = 0; continue; }
                            for (int q = 0; q < 16; q++)
                            {
                                long dc = lc[q] - want, da = la[q] - v[k], d = 4 * dc * dc + da * da;
                                if (d < bd) { bd = d; bi = q; }
                            }
                            ix[k] = bi; e += bd; light += Math.Abs(lc[bi] - want);
                        }
                        if (e < bestErr) { bestErr = e; bestLight = light; bc0 = c0; ba0 = a0; bc1 = c1; ba1 = a1; bp0 = p0; bp1 = p1; Array.Copy(ix, best, 16); }
                    }
                error += bestLight;
                if (best[0] >= 8)                               // the first pixel's step must be in the lower half: turn the ramp round
                {
                    int t = bc0; bc0 = bc1; bc1 = t; t = ba0; ba0 = ba1; ba1 = t; t = bp0; bp0 = bp1; bp1 = t;
                    for (int k = 0; k < 16; k++) best[k] = 15 - best[k];
                }
                ulong lo = 0x40, hi = 0; int pos = 7;
                void Put(int val, int bits)
                {
                    if (pos < 64) { lo |= (ulong)val << pos; if (pos + bits > 64) hi |= (ulong)val >> (64 - pos); }
                    else hi |= (ulong)val << (pos - 64);
                    pos += bits;
                }
                Put(bc0, 7); Put(bc1, 7); Put(bc0, 7); Put(bc1, 7); Put(bc0, 7); Put(bc1, 7); Put(ba0, 7); Put(ba1, 7);
                Put(bp0, 1); Put(bp1, 1);
                Put(best[0], 3);
                for (int k = 1; k < 16; k++) Put(best[k], 4);
                for (int k = 0; k < 8; k++) { o[at + k] = (byte)(lo >> (8 * k)); o[at + 8 + k] = (byte)(hi >> (8 * k)); }
            }
        return o;
    }

    /// <summary>The 7 bits that, with the shared low bit p, come nearest a value.</summary>
    private static int Q7(int value, int p) => Math.Max(0, Math.Min(127, (value - p + 1) >> 1));

    public static byte[] Png(Picture p)
    {
        int w = Math.Max(1, p.W), h = Math.Max(1, p.H);
        var raw = new byte[(w * 2 + 1) * h];
        for (int y = 0; y < h; y++)
        {
            int row = y * (w * 2 + 1);
            raw[row] = 0;
            for (int x = 0; x < w; x++)
            {
                raw[row + 1 + x * 2] = 255;
                raw[row + 2 + x * 2] = p.W == 0 ? (byte)0 : p.A[y * p.W + x];
            }
        }
        using var ms = new MemoryStream();
        ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
        var ihdr = new byte[13];
        BE(ihdr, 0, w); BE(ihdr, 4, h); ihdr[8] = 8; ihdr[9] = 4;   // 8-bit grey + alpha
        Chunk(ms, "IHDR", ihdr);
        Chunk(ms, "IDAT", Zlib(raw));
        Chunk(ms, "IEND", new byte[0]);
        return ms.ToArray();
    }

    private static byte[] Zlib(byte[] data)
    {
        using var ms = new MemoryStream();
        ms.WriteByte(0x78); ms.WriteByte(0x9C);
        using (var d = new DeflateStream(ms, CompressionLevel.Optimal, true)) d.Write(data, 0, data.Length);
        uint a = 1, b = 0;
        foreach (var x in data) { a = (a + x) % 65521; b = (b + a) % 65521; }
        var ad = new byte[4]; BE(ad, 0, (int)((b << 16) | a));
        ms.Write(ad, 0, 4);
        return ms.ToArray();
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; BE(len, 0, data.Length); s.Write(len, 0, 4);
        var t = System.Text.Encoding.ASCII.GetBytes(type); s.Write(t, 0, 4); s.Write(data, 0, data.Length);
        uint c = Crc(Crc(0xFFFFFFFF, t), data) ^ 0xFFFFFFFF;
        var cb = new byte[4]; BE(cb, 0, (int)c); s.Write(cb, 0, 4);
    }

    private static uint[] crcTable;
    private static uint Crc(uint c, byte[] data)
    {
        if (crcTable == null)
        {
            var tb = new uint[256];
            for (uint n = 0; n < 256; n++) { uint x = n; for (int k = 0; k < 8; k++) x = (x & 1) != 0 ? 0xEDB88320 ^ (x >> 1) : x >> 1; tb[n] = x; }
            crcTable = tb;
        }
        foreach (var b in data) c = crcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c;
    }

    private static void BE(byte[] b, int at, int v) { b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v; }
}

/// <summary>Kinds of block the lines and blend looks pick out: their models drawn brighter and seen through the hull.</summary>
public static class ShipHighlight
{
    public static readonly string[] Groups = { "weapons", "drives", "rcs", "antennas", "power", "tanks", "gyros", "connectors", "tools", "control" };
    public static readonly string[] Labels = { "Weapons", "Drives", "RCS thrusters", "Antennas and sensors", "Power", "Tanks", "Gyros", "Connectors", "Ship tools", "Cockpits" };
    public const string Default = "weapons,drives,antennas";

    public static string GroupOf(ShipPart p)
    {
        if (p == null || p.Armor) return null;
        string t = (p.Type ?? "").ToLowerInvariant();
        if (t.Contains("antenna") || t.Contains("beacon") || t.Contains("radar") || t.Contains("transponder") || t.Contains("broadcast") ||
            t.Contains("detector") || t.Contains("lidar") || t.Contains("camera")) return "antennas";      // Spectrum's detectors are sensors too
        if (t.Contains("grinder") || t.Contains("drill") || t.Contains("welder")) return "tools";            // ToolCore tools are conveyor sorters
        switch (p.Box.Kind)
        {
            case HullKind.Weapon: return "weapons";
            case HullKind.Drive: return "drives";
            case HullKind.Rcs: return "rcs";
            case HullKind.Power: return "power";
            case HullKind.Tank: return "tanks";
            case HullKind.Gyro: return "gyros";
            case HullKind.Connector: return "connectors";
            case HullKind.Tool: return "tools";
            case HullKind.Control: return "control";
            default: return null;
        }
    }

    /// <summary>The known groups in a comma list ("none" or empty: none), in a fixed order.</summary>
    public static string Normalize(string s)
    {
        var set = Parse(s);
        return string.Join(",", Groups.Where(set.Contains));
    }

    public static HashSet<string> Parse(string s)
    {
        var set = new HashSet<string>();
        foreach (var w in (s ?? "").ToLowerInvariant().Split(new[] { ',', ' ', ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string g = w == "weapon" || w == "guns" ? "weapons" : w == "drive" || w == "engines" || w == "engine" || w == "thrusters" ? "drives" :
                       w == "antenna" || w == "radar" || w == "beacons" ? "antennas" : w;
            if (Array.IndexOf(Groups, g) >= 0) set.Add(g);
        }
        return set;
    }
}
