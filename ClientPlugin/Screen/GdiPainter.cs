// Windows only (WinForms / GDI+): Pulsar defines LINUX on Linux, where these libraries are not there.
#if !LINUX
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace ProtogenHullView;

/// <summary>
/// Plays a recorded frame (<see cref="FrameList"/>) with GDI+, on the second screen's window. One per thread: the
/// window's paints, the game thread's only measures text. Pictures are read from their files (DDS through
/// <see cref="DdsReader"/>) and kept; the least recently drawn go when they add up to too much.
/// </summary>
internal sealed class GdiPainter : IDisposable
{
    private const long KeepPixels = 40L * 1000 * 1000; // about 160 MB of pictures
    private sealed class Pic { public Bitmap Bmp; public long Stamp; public long Used; public long Pixels; }

    private readonly Dictionary<string, Pic> pics = new Dictionary<string, Pic>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, Font> fonts = new Dictionary<int, Font>();
    private readonly SolidBrush brush = new SolidBrush(Color.White);
    private readonly Pen pen = new Pen(Color.White, 1);
    private readonly StringFormat format;
    private readonly Stack<GraphicsState> clips = new Stack<GraphicsState>();
    private Bitmap measureBitmap;
    private Graphics measureG;
    private long clock;

    public Action<string> Log = s => { };

    public GdiPainter()
    {
        format = (StringFormat)StringFormat.GenericTypographic.Clone();
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
    }

    private static Color C(HudColor c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    private Font F(float px, bool mono)
    {
        int k = (int)Math.Round(px * 4) * 2 + (mono ? 1 : 0);
        if (!fonts.TryGetValue(k, out var f)) fonts[k] = f = new Font(mono ? "Consolas" : "Segoe UI", Math.Max(1, (k / 2) / 4f * 0.78f), GraphicsUnit.Pixel);
        return f;
    }

    /// <summary>The width of a line of text px high (any thread's own painter).</summary>
    public float TextWidth(string text, float px, bool mono)
    {
        if (string.IsNullOrEmpty(text) || px < 1) return 0;
        if (measureG == null) { measureBitmap = new Bitmap(1, 1); measureG = Graphics.FromImage(measureBitmap); measureG.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; }
        return measureG.MeasureString(text, F(px, mono), 100000, format).Width;
    }

    public void Paint(Graphics g, FrameList l)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.Clear(C(new HudColor(l.Back.R, l.Back.G, l.Back.B)));
        clips.Clear();
        clock++;
        for (int i = 0; i < l.Count; i++)
        {
            ref var k = ref l.Cmds[i];
            try
            {
                switch (k.Op)
                {
                    case FrameList.Op.Rect: Shape(g, ref k, true); break;
                    case FrameList.Op.Shape: Shape(g, ref k, false); break;
                    case FrameList.Op.Image: Image(g, ref k); break;
                    case FrameList.Op.Text: Text(g, ref k); break;
                    case FrameList.Op.Push:
                        clips.Push(g.Save());
                        g.SetClip(new RectangleF(k.X, k.Y, Math.Max(0, k.W), Math.Max(0, k.H)), CombineMode.Intersect);
                        break;
                    case FrameList.Op.Pop: if (clips.Count > 0) g.Restore(clips.Pop()); break;
                }
            }
            catch (Exception e) { Log("second screen: a drawing step failed: " + e.Message); }
        }
        while (clips.Count > 0) g.Restore(clips.Pop());
        Trim();
    }

    private void Shape(Graphics g, ref FrameList.Cmd k, bool rect)
    {
        if (float.IsNaN(k.X + k.Y + k.W + k.H)) return;
        brush.Color = C(k.Col);
        GraphicsState saved = null;
        float x = k.X, y = k.Y, w = k.W, h = k.H;
        if (k.Rot != 0)
        {
            saved = g.Save();
            g.TranslateTransform(x + w / 2, y + h / 2);
            g.RotateTransform((float)(k.Rot * 180 / Math.PI));
            x = -w / 2; y = -h / 2;
        }
        if (rect) g.FillRectangle(brush, x, y, w, h);
        else
            switch (k.Shape)
            {
                case HudShape.Circle: g.FillEllipse(brush, x, y, w, h); break;
                case HudShape.Ring:
                    pen.Color = brush.Color; pen.Width = Math.Max(1f, Math.Min(w, h) * 0.09f);
                    g.DrawEllipse(pen, x + pen.Width / 2, y + pen.Width / 2, w - pen.Width, h - pen.Width);
                    break;
                case HudShape.Triangle: g.FillPolygon(brush, new[] { new PointF(x + w / 2, y), new PointF(x + w, y + h), new PointF(x, y + h) }); break;
                default: g.FillPolygon(brush, new[] { new PointF(x, y), new PointF(x, y + h), new PointF(x + w, y + h) }); break;
            }
        if (saved != null) g.Restore(saved);
    }

    private void Text(Graphics g, ref FrameList.Cmd k)
    {
        float px = k.H, x = k.X;
        if (px < 1 || float.IsNaN(k.X + k.Y)) return;
        var f = F(px, k.Mono);
        if (k.Align != TextAlign.Left)
        {
            float tw = g.MeasureString(k.S, f, 100000, format).Width;
            x -= k.Align == TextAlign.Center ? tw / 2 : tw;
        }
        // both fonts stand on the same line: their baseline at 0.8 of the line height
        var fam = f.FontFamily;
        float y = k.Y + px * 0.8f - f.Size * fam.GetCellAscent(f.Style) / fam.GetEmHeight(f.Style);
        if (k.Col.A > 40)
        {
            brush.Color = Color.FromArgb((int)(k.Col.A * 0.6f), 0, 0, 0);
            g.DrawString(k.S, f, brush, x + 1, y + 1, format);
        }
        brush.Color = C(k.Col);
        g.DrawString(k.S, f, brush, x, y, format);
    }

    private void Image(Graphics g, ref FrameList.Cmd k)
    {
        var bmp = Load(k.S);
        if (bmp == null) return;
        using (var ia = new ImageAttributes())
        {
            var m = new ColorMatrix { Matrix00 = k.Col.R / 255f, Matrix11 = k.Col.G / 255f, Matrix22 = k.Col.B / 255f, Matrix33 = k.Col.A / 255f, Matrix44 = 1 };
            ia.SetColorMatrix(m);
            ia.SetWrapMode(WrapMode.TileFlipXY); // no dark fringe at the edges when scaled
            var to = new PointF[] { new PointF(k.X, k.Y), new PointF(k.X + k.W, k.Y), new PointF(k.X, k.Y + k.H) };
            g.DrawImage(bmp, to, new RectangleF(0, 0, bmp.Width, bmp.Height), GraphicsUnit.Pixel, ia);
        }
    }

    /// <summary>The picture in a file; read again when the file changed. Null when it can't be read (tried again when it changes).</summary>
    private Bitmap Load(string file)
    {
        long stamp;
        try { var fi = new FileInfo(file); stamp = fi.Exists ? fi.LastWriteTimeUtc.Ticks ^ fi.Length : 0; }
        catch { stamp = 0; }
        if (pics.TryGetValue(file, out var p) && p.Stamp == stamp) { p.Used = clock; return p.Bmp; }
        p?.Bmp?.Dispose();
        p = new Pic { Stamp = stamp, Used = clock };
        pics[file] = p;
        if (stamp == 0) return null;
        try
        {
            var bytes = File.ReadAllBytes(file);
            if (file.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
            {
                if (!DdsReader.Read(bytes, out int w, out int h, out var px)) { Log("second screen: can't read " + Path.GetFileName(file)); return null; }
                // The game draws its pictures as colour already multiplied by alpha (what shows is the colour itself,
                // and alpha only hides what is behind), and the ship pictures hold colour brighter than their alpha.
                // GDI+ wants plain colour times alpha: alpha is raised to the brightest channel, so the same light
                // comes through.
                for (int i = 0; i < px.Length; i += 4)
                {
                    int a = Math.Max(px[i + 3], Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])));
                    if (a == 0 || a == 255) { px[i + 3] = (byte)a; continue; }
                    px[i] = (byte)(px[i] * 255 / a); px[i + 1] = (byte)(px[i + 1] * 255 / a); px[i + 2] = (byte)(px[i + 2] * 255 / a); px[i + 3] = (byte)a;
                }
                var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                for (int y = 0; y < h; y++) Marshal.Copy(px, y * w * 4, d.Scan0 + y * d.Stride, w * 4);
                bmp.UnlockBits(d);
                p.Bmp = bmp;
            }
            else
                using (var ms = new MemoryStream(bytes))
                using (var tmp = new Bitmap(ms))
                    p.Bmp = new Bitmap(tmp); // a copy that doesn't need the stream
            p.Pixels = (long)p.Bmp.Width * p.Bmp.Height;
        }
        catch (Exception e) { p.Stamp = 0; Log("second screen: can't read " + Path.GetFileName(file) + ": " + e.Message); }
        return p.Bmp;
    }

    private void Trim()
    {
        long total = 0;
        foreach (var p in pics.Values) total += p.Pixels;
        if (total <= KeepPixels) return;
        foreach (var kv in pics.OrderBy(kv => kv.Value.Used).ToList())
        {
            if (total <= KeepPixels || kv.Value.Used == clock) break;
            total -= kv.Value.Pixels;
            kv.Value.Bmp?.Dispose();
            pics.Remove(kv.Key);
        }
    }

    public void Dispose()
    {
        foreach (var f in fonts.Values) f.Dispose();
        fonts.Clear();
        foreach (var p in pics.Values) p.Bmp?.Dispose();
        pics.Clear();
        brush.Dispose(); pen.Dispose(); format.Dispose();
        measureG?.Dispose(); measureBitmap?.Dispose();
    }
}
#endif
