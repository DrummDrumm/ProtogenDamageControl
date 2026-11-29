using System;

namespace ProtogenHullView;

/// <summary>
/// The Tactical themes' panel backgrounds: two sensor-noise textures made in code (white alpha masks, tinted with the
/// theme's colour and stretched over the panel body). Tactical: fine static with scan lines, interference bands and a
/// dotted range grid. Tactical (Alt): blocky digital noise in square cells, with registration crosses.
/// </summary>
public static class NoiseArt
{
    /// <summary>Image names (files HullView_Noise*.dds/.png in the Images folder). Bump the number when the art changes.</summary>
    public const string Tactical = "HullView_NoiseTactical2", TacticalAlt = "HullView_NoiseTacticalAlt2";
    public const int Size = 512;

    public static ShipWireframe.Picture Make(string name) => name == TacticalAlt ? Blocks() : Static();

    /// <summary>Fine static: sparse grain, every third row a scan line, a few soft interference bands, a dotted grid.</summary>
    public static ShipWireframe.Picture Static()
    {
        int W = Size, H = Size / 2;
        var p = new ShipWireframe.Picture { W = W, H = H, A = new byte[W * H] };
        var rnd = new Random(7193);
        // interference bands: centre row, half height, strength
        var bands = new (float Y, float R, float S)[5];
        for (int i = 0; i < bands.Length; i++) bands[i] = (rnd.Next(H), 2 + rnd.Next(10), 10 + rnd.Next(22));
        for (int y = 0; y < H; y++)
        {
            float band = 0;
            foreach (var b in bands)
            {
                float d = Math.Abs(y - b.Y) / b.R;
                if (d < 1) band += b.S * (1 - d * d);
            }
            float scan = y % 3 == 0 ? 22 : 0;
            for (int x = 0; x < W; x++)
            {
                double g = rnd.NextDouble();
                float v = (float)(g * g * g * 85) + scan + band * (0.6f + 0.4f * (float)rnd.NextDouble());
                if (g > 0.996) v += 120;                                   // a lit speck now and then
                if ((x % 64 == 0 && y % 4 < 2) || (y % 64 == 0 && x % 4 < 2)) v += 60;   // dotted range grid
                p.A[y * W + x] = Clamp(v * Edge(x, y, W, H));
            }
        }
        return p;
    }

    /// <summary>Digital noise: 8-pixel cells of random strength (most dark, a few lit), thin cell seams, a rolling scan
    /// band and + marks at the grid's crossings.</summary>
    public static ShipWireframe.Picture Blocks()
    {
        int W = Size, H = Size, cell = 8, cols = W / cell, rows = H / cell;
        var p = new ShipWireframe.Picture { W = W, H = H, A = new byte[W * H] };
        var rnd = new Random(4421);
        var cv = new float[cols * rows];
        for (int i = 0; i < cv.Length; i++)
        {
            double g = rnd.NextDouble();
            cv[i] = (float)(Math.Pow(g, 4) * 55) + (g > 0.99 ? 70 : 0);
        }
        // runs of lit cells along a row now and then (a corrupted line)
        for (int k = 0; k < 14; k++)
        {
            int r = rnd.Next(rows), c0 = rnd.Next(cols), len = 3 + rnd.Next(12);
            for (int c = c0; c < Math.Min(cols, c0 + len); c++) cv[r * cols + c] = Math.Max(cv[r * cols + c], 45 + rnd.Next(40));
        }
        for (int y = 0; y < H; y++)
        {
            float roll = Math.Max(0, 1 - Math.Abs(y - H * 0.62f) / 18f) * 26;   // one soft scan band
            for (int x = 0; x < W; x++)
            {
                int cx = x / cell, cy = y / cell;
                float v = cv[cy * cols + cx];
                if (x % cell == 0 || y % cell == 0) v *= 0.35f;            // seams between cells
                v += (float)rnd.NextDouble() * 10 + roll;
                // registration crosses every 8 cells
                int mx = x % 64, my = y % 64;
                if ((mx == 0 && (my <= 4 || my >= 60)) || (my == 0 && (mx <= 4 || mx >= 60))) v = Math.Max(v, 110);
                p.A[y * W + x] = Clamp(v * Edge(x, y, W, H));
            }
        }
        return p;
    }

    /// <summary>A soft fade towards the edges, so the stretched texture doesn't end in a hard line.</summary>
    private static float Edge(int x, int y, int W, int H)
    {
        float ex = Math.Min(x, W - 1 - x) / (W * 0.08f), ey = Math.Min(y, H - 1 - y) / (H * 0.08f);
        return 0.55f + 0.45f * Math.Min(1, Math.Min(ex, ey));
    }

    private static byte Clamp(float v) => (byte)Math.Max(0, Math.Min(255, (int)v));
}
