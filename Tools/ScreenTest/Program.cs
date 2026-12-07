using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace ProtogenHullView;

/// <summary>
/// ScreenTest dds &lt;out folder&gt; &lt;file or folder&gt;...   each DDS read with the plugin's reader, written as a PNG
/// ScreenTest panel &lt;out.png&gt; &lt;art folder&gt; [width height] [theme] [combined]   the example panels as the window draws them
/// ScreenTest window &lt;art folder&gt; [seconds]   the window itself, for a moment
/// ScreenTest previews &lt;part of a blueprint's name&gt; &lt;art folder&gt; &lt;out folder&gt;   the pictures in docs\, from a local blueprint
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 2) { Console.WriteLine("ScreenTest dds|panel|window ..."); return 2; }
        switch (args[0])
        {
            case "dds": return Dds(args);
            case "panel": return Panel(args);
            case "window": return Window(args);
            case "previews": art = args[2]; return Previews.Run(args, Resolve, ships = System.IO.Path.Combine(args[3], "tmp"));
        }
        return 2;
    }

    private static int Dds(string[] args)
    {
        Directory.CreateDirectory(args[1]);
        int bad = 0, n = 0;
        foreach (string a in args.Skip(2))
            foreach (string f in Directory.Exists(a) ? Directory.GetFiles(a, "*.dds", SearchOption.AllDirectories) : new[] { a })
            {
                n++;
                if (!DdsReader.Read(File.ReadAllBytes(f), out int w, out int h, out var px)) { Console.WriteLine("can't read " + f); bad++; continue; }
                using (var bmp = Bmp(w, h, px)) bmp.Save(Path.Combine(args[1], Path.GetFileNameWithoutExtension(f) + ".png"), ImageFormat.Png);
            }
        Console.WriteLine(n + " files, " + bad + " not read");
        return bad == 0 ? 0 : 1;
    }

    private static Bitmap Bmp(int w, int h, byte[] px)
    {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        for (int y = 0; y < h; y++) Marshal.Copy(px, y * w * 4, d.Scan0 + y * d.Stride, w * 4);
        bmp.UnlockBits(d);
        return bmp;
    }

    private static string art, ships;
    internal static Func<string, (string, float)> ResolveFor;
    private static readonly Dictionary<string, (string, float)> found = new Dictionary<string, (string, float)>(StringComparer.OrdinalIgnoreCase);

    /// <summary>As the plugin's ImageResolver does for its own pictures: the art folder, "ScriptHud_X" in Sprites.</summary>
    private static (string, float) Resolve(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return (null, 1);
        if (found.TryGetValue(name, out var r)) return r;
        r = (null, 1f);
        string rel = name.StartsWith("ScriptHud_", StringComparison.OrdinalIgnoreCase) ? Path.Combine("Sprites", name.Substring(10)) : name;
        foreach (string ext in new[] { "", ".dds", ".png", ".jpg" })
        {
            string f = Path.Combine(art, rel + ext);
            if (!File.Exists(f) && ships != null) f = Path.Combine(ships, rel + ext);      // the previews' own ship pictures
            if (!File.Exists(f)) continue;
            float asp = 1;
            try
            {
                if (f.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
                {
                    var hd = new byte[32];
                    using (var s = File.OpenRead(f)) s.ReadExactly(hd, 0, 32);
                    asp = BitConverter.ToInt32(hd, 16) / (float)Math.Max(1, BitConverter.ToInt32(hd, 12));
                }
                else using (var im = Image.FromFile(f)) asp = im.Width / (float)im.Height;
            }
            catch { }
            r = (f, asp);
            break;
        }
        if (r.Item1 == null) missing.Add(name);
        return found[name] = r;
    }

    private static readonly HashSet<string> missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private static FrameList Record(GdiPainter measurer, int w, int h, string themeName, bool combined, string board, bool logOnly = false)
    {
        var theme = HudTheme.Presets().FirstOrDefault(t => string.Equals(t.Name, themeName, StringComparison.OrdinalIgnoreCase)) ?? HudTheme.Presets()[0];
        var panels = HullTracker.Example().Feed(theme, combined, false, 4, 4, board, false, logOnly, true).Panels;
        var r = new PanelRenderer(theme) { Background = true };
        var list = new FrameList();
        list.Clear(w, h);
        list.Measure = measurer.TextWidth;
        list.Resolve = Resolve;
        var widths = panels.Select(p => PanelRenderer.Width).ToList();
        ScreenLayout.Draw(list, r, panels, widths);
        Console.WriteLine($"theme {theme.Name}: {panels.Count} panels, {list.Count} steps" + (missing.Count > 0 ? ", no picture for: " + string.Join(", ", missing) : ""));
        return list;
    }

    private static int Panel(string[] args)
    {
        art = args[2];
        int w = args.Length > 4 ? int.Parse(args[3]) : 1920, h = args.Length > 4 ? int.Parse(args[4]) : 1080;
        string theme = args.Length > 5 ? args[5] : "";
        bool combined = args.Length > 6 && args[6] == "combined";
        using (var measurer = new GdiPainter())
        using (var painter = new GdiPainter { Log = Console.WriteLine })
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
        {
            var list = Record(measurer, w, h, theme, combined, args.Length > 7 ? args[7] : "off", args.Length > 6 && args[6] == "log");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            using (var g = Graphics.FromImage(bmp)) painter.Paint(g, list);
            double first = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            using (var g = Graphics.FromImage(bmp)) painter.Paint(g, list);
            Console.WriteLine($"painted in {first:0} ms the first time (reading the pictures), {sw.Elapsed.TotalMilliseconds:0.0} ms after");
            bmp.Save(args[1], ImageFormat.Png);
        }
        return 0;
    }

    private static int Window(string[] args)
    {
        art = args[1];
        double seconds = args.Length > 2 ? double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 2;
        ScreenWindow.Log = Console.WriteLine;
        var scr = System.Windows.Forms.Screen.PrimaryScreen;
        var win = ScreenWindow.Start(scr.Bounds, false);
        if (win == null) { Console.WriteLine("the window didn't start"); return 1; }
        using (var measurer = new GdiPainter())
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            int frames = 0; int lw = 0, lh = 0;
            while (DateTime.UtcNow < until && !win.Gone)
            {
                if (win.ClientW != lw || win.ClientH != lh)
                {
                    var l = win.TakeFree();
                    if (l != null)
                    {
                        lw = win.ClientW; lh = win.ClientH;
                        var rec = Record(measurer, lw, lh, "", false, "off");
                        l.Clear(lw, lh); l.Measure = rec.Measure; l.Resolve = rec.Resolve;
                        for (int i = 0; i < rec.Count; i++) Replay(l, rec.Cmds[i]);
                        win.Publish(l); frames++;
                    }
                }
                Thread.Sleep(30);
            }
            Console.WriteLine($"window {lw}x{lh} on {win.Display}, full {win.Full}, gone {win.Gone}, {frames} frames");
        }
        // the strip beside the map
        win.CloseSoon();
        Thread.Sleep(300);
        foreach (string side in new[] { "left", "right", "top", "bottom" })
            Console.WriteLine(side + " 30%: " + ScreenLayout.Strip(0, 0, 2560, 1440, side, 30, out int px) + " px " + px);
        return 0;
    }

    private static void Replay(FrameList l, FrameList.Cmd c)
    {
        if (l.Count == l.Cmds.Length) Array.Resize(ref l.Cmds, l.Count * 2);
        l.Cmds[l.Count++] = c;
    }
}
