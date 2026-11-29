using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace ProtogenHullView;

/// <summary>
/// ScreenTest previews &lt;part of a blueprint's name&gt; &lt;art folder&gt; &lt;out folder&gt;: the pictures in docs\ (styles-tall,
/// styles-wide, looks, lcd-apps), drawn from a local blueprint the way the plugin draws them: the ship's snapshot on the
/// graphics card, then the panels with some made-up damage.
/// </summary>
internal static class Previews
{
    private static readonly ShipWireframe.Look[] Looks =
        { ShipWireframe.Look.Lines, ShipWireframe.Look.Xray, ShipWireframe.Look.Blend, ShipWireframe.Look.Glow, ShipWireframe.Look.Streak };
    private static readonly Dictionary<string, ShipSchematic.View> views = new Dictionary<string, ShipSchematic.View>();
    private static ShipSchematic schematic;
    private static HullTracker tracker;
    private static GdiPainter measurer, painter;
    private static readonly Color Sheet = Color.FromArgb(16, 18, 22), Ink = Color.FromArgb(205, 210, 220);
    private const int Gap = 24, LabelH = 44;

    public static int Run(string[] args, Func<string, (string, float)> resolve, string shipsDir)
    {
        string outDir = args[3];
        Directory.CreateDirectory(outDir);
        var bp = ShipBlueprint.Blueprints().Where(b => b.Name.IndexOf(args[1], StringComparison.OrdinalIgnoreCase) >= 0)
            .OrderByDescending(b => new FileInfo(b.File).Length).FirstOrDefault();
        if (bp.File == null) { Console.WriteLine("No blueprint with that in its name."); return 2; }
        var ship = ShipBlueprint.ReadFile(bp.File);
        var parts = ship.Parts; var axes = ship.Axes;
        HullTracker.SplitThrusters(parts);
        var boxes = parts.Select(p => p.Box).ToList();
        Console.WriteLine($"ship: {parts.Count} blocks");

        // the snapshot, as the plugin makes it: from 40 degrees, tilted, in every look
        GpuHull.Log = Console.WriteLine;
        var bases = Looks.Select(ShipWireframe.BasisOf).Distinct().ToArray();
        var drawn = GpuHull.Render(parts, axes, ShipWireframe.TurnAt(boxes, axes, 40, ShipWireframe.TurnPitch), ShipWireframe.HdPx, MwmMesh.Load, bases);
        if (drawn == null) { Console.WriteLine("The card couldn't draw it: " + GpuHull.LastError); return 1; }
        Directory.CreateDirectory(Path.Combine(shipsDir, "Ships"));
        foreach (var look in Looks)
        {
            var pic = ShipWireframe.Finished(drawn[Array.IndexOf(bases, ShipWireframe.BasisOf(look))], look, parts, true);
            string name = "Ships/preview_" + look.ToString().ToLowerInvariant();
            File.WriteAllBytes(Path.Combine(shipsDir, name.Replace('/', Path.DirectorySeparatorChar) + ".dds"), ShipWireframe.Dds(pic));
            var view = new ShipSchematic.View { Of = new ShipView(ShipWireframe.Side.Side, 0), Image = name, Map = pic, Aspect = pic.W / (float)Math.Max(1, pic.H) };
            view.SetFill(boxes, 120);
            view.SetCallouts(ShipCallouts.Find(parts));
            views[look.ToString().ToLowerInvariant()] = view;
        }
        GpuHull.Reset();

        // a blueprint has no terminal names: plain ones from the block types, numbered
        var count = new Dictionary<string, int>();
        foreach (var b in boxes.Where(b => b.IsSystem && (b.Name ?? "").Contains("/")).OrderBy(b => b.Key, StringComparer.Ordinal))
        {
            string label = Plain(b);
            count.TryGetValue(label, out int i);
            count[label] = ++i;
            b.Name = label + " " + i;
        }

        // made-up damage: some armour hit and holed, a few systems hit, offline and lost
        tracker = new HullTracker();
        tracker.Update("Eclipse Barge", boxes, "12:00:00", axes);
        var hit = boxes.Select(b => b.Copy()).ToList();
        var armor = hit.Where(b => !b.IsSystem).OrderBy(b => b.Z0).ThenBy(b => b.X0).ThenBy(b => b.Y0).ToList();
        var gone = new HashSet<string>();
        foreach (double at in new[] { 0.22, 0.71 })
        {
            if (armor.Count == 0) break;
            var c = armor[(int)(armor.Count * at)];
            foreach (var b in armor)
            {
                double d = Math.Sqrt(Math.Pow(b.X0 - c.X0, 2) + Math.Pow(b.Y0 - c.Y0, 2) + Math.Pow(b.Z0 - c.Z0, 2));
                if (d <= 1.1) gone.Add(b.Key); else if (d <= 2.3) b.Integrity = 0.4f;
            }
        }
        var systems = hit.Where(b => b.IsSystem).OrderBy(b => b.Key, StringComparer.Ordinal).ToList();
        var kinds = systems.GroupBy(b => b.Kind).OrderBy(g => g.Key).ToList();
        int n = 0;
        foreach (var g in kinds)
        {
            var list = g.ToList();
            var b = list[list.Count / 2];
            switch (n++ % 4)
            {
                case 0: b.Offline = true; break;
                case 1: b.Integrity = 0.46f; break;
                case 2: b.Integrity = 0.72f; break;
                default: gone.Add(b.Key); break;
            }
        }
        hit.RemoveAll(b => gone.Contains(b.Key));
        tracker.Update("Eclipse Barge", hit, "12:03:41", axes);

        schematic = new ShipSchematic();
        ShipSchematic.Current = schematic;
        HullRenderer.Spinning = false; HullRenderer.UseShip = true;

        using (measurer = new GdiPainter())
        using (painter = new GdiPainter())
        {
            Program.ResolveFor = resolve;
            Styles(Path.Combine(outDir, "styles-tall.png"), 6, 600, 1040, true);
            Styles(Path.Combine(outDir, "styles-wide.png"), 3, 1000, 720, false);      // the Hull panel alone
            LooksSheet(Path.Combine(outDir, "looks.png"));
            Lcd(Path.Combine(outDir, "lcd-apps.png"));
        }
        return 0;
    }

    private static string Plain(HullBlock b)
    {
        string type = b.Name.Substring(0, b.Name.IndexOf('/'));
        if (type.StartsWith("MyObjectBuilder_")) type = type.Substring(16);
        switch (type)
        {
            case "Thrust": return b.Kind == HullKind.Rcs ? "RCS Thruster" : "Drive";
            case "Gyro": return "Gyroscope";
            case "OxygenTank": return b.Name.Contains("Water") ? "Water Tank" : "Oxygen Tank";
            case "ConveyorConnector": case "Conveyor": return "Conveyor";
            case "ShipConnector": return "Connector";
            case "CargoContainer": return "Cargo Container";
            case "BatteryBlock": return "Battery";
            case "RadioAntenna": return "Antenna";
            case "MyProgrammableBlock": return "Programmable Block";
        }
        var sb = new System.Text.StringBuilder();
        foreach (char ch in type) { if (char.IsUpper(ch) && sb.Length > 0) sb.Append(' '); sb.Append(ch); }
        return sb.ToString();
    }

    private static void Use(string style, string look, bool faults = true)
    {
        HullRenderer.StyleName = style;
        var view = views[look ?? HullRenderer.ShipLookFor(style) ?? "blend"];
        schematic.Still = view;
        schematic.Plan = schematic.Profile = schematic.Top = view.Image;
        schematic.PlanAspect = schematic.ProfileAspect = schematic.TopAspect = view.Aspect;
        schematic.SetFaults(null, null, !faults ? Enumerable.Empty<(HullBlock, HullState)>() : tracker.Present.Where(b => b.State > HullState.Hull).Select(b => (b, b.State)).Concat(tracker.Missing.Select(b => (b, HullState.Missing))));
    }

    private static HudTheme Theme(string name) => HudTheme.Presets().First(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    private static FrameList NewList(int w, int h)
    {
        var list = new FrameList();
        list.Clear(w, h);
        list.Measure = measurer.TextWidth;
        list.Resolve = Program.ResolveFor;
        return list;
    }

    /// <summary>One panel fitted to a screen, as an LCD app draws it.</summary>
    private static Bitmap Fitted(HudPanel panel, HudTheme theme, int w, int h, bool transparent)
    {
        var r = new PanelRenderer(theme) { Background = !transparent, Squared = true };
        HullRenderer.Transparent = transparent;
        float gap = Math.Max(2, Math.Min(w, h) * 0.02f), vw = w - 2 * gap, vh = h - 2 * gap;
        float bestK = 0, bestPw = PanelRenderer.Width, bestH = 1;
        for (float pw = 200f; pw <= 900f; pw += 20)
        {
            r.PW = pw;
            float ph = Math.Max(1, r.Measure(panel));
            float k = Math.Min(vw / pw, vh / ph);
            if (k > bestK * 1.01f) { bestK = k; bestPw = pw; bestH = ph; }
        }
        r.PW = bestPw; r.K = Math.Max(0.05f, bestK);
        var list = NewList(w, h);
        if (transparent) list.Rect(0, 0, w, h, new HudColor(44, 50, 58));      // what is behind a see-through screen
        else list.Rect(0, 0, w, h, theme.Background);
        r.Draw(list, panel, (w - bestPw * r.K) / 2, (h - bestH * r.K) / 2);
        HullRenderer.Transparent = false;
        return Paint(list, w, h);
    }

    private static Bitmap Paint(FrameList list, int w, int h)
    {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp)) painter.Paint(g, list);
        return bmp;
    }

    private static void Save(string path, int cols, List<(string Label, Bitmap Pic)> cells)
    {
        int rows = (cells.Count + cols - 1) / cols;
        var colW = new int[cols]; var rowH = new int[rows];
        for (int i = 0; i < cells.Count; i++) { colW[i % cols] = Math.Max(colW[i % cols], cells[i].Pic.Width); rowH[i / cols] = Math.Max(rowH[i / cols], cells[i].Pic.Height); }
        using (var sheet = new Bitmap(colW.Sum() + Gap * (cols + 1), rowH.Sum() + rows * LabelH + Gap * (rows + 1), PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(sheet))
        using (var font = new Font("Segoe UI", 20, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var ink = new SolidBrush(Ink))
        {
            g.Clear(Sheet);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            int y = Gap;
            for (int r = 0; r < rows; r++)
            {
                int x = Gap;
                for (int c = 0; c < cols && r * cols + c < cells.Count; c++)
                {
                    var cell = cells[r * cols + c];
                    g.DrawString(cell.Label, font, ink, x, y + 8);
                    g.DrawImageUnscaled(cell.Pic, x + (colW[c] - cell.Pic.Width) / 2, y + LabelH);
                    x += colW[c] + Gap;
                }
                y += LabelH + rowH[r] + Gap;
            }
            sheet.Save(path, ImageFormat.Png);
            Console.WriteLine(Path.GetFileName(path) + ": " + sheet.Width + " x " + sheet.Height);
        }
        foreach (var c in cells) c.Pic.Dispose();
    }

    private static void Styles(string path, int cols, int w, int h, bool combined)
    {
        var theme = Theme("Cyan");
        var cells = new List<(string, Bitmap)>();
        foreach (string style in new[] { "classic", "scan", "blueprint", "tactical", "radar", "deck" })
        {
            Use(style, null);
            var panel = tracker.Feed(theme, combined, false, 4, 4, "off").Panels[0];
            cells.Add((style.ToUpperInvariant(), Fitted(panel, theme, w, h, false)));
        }
        Save(path, cols, cells);
    }

    private static void LooksSheet(string path)
    {
        var theme = Theme("Cyan");
        var cells = new List<(string, Bitmap)>();
        bool labels = HullRenderer.ShowCallouts;
        HullRenderer.ShowCallouts = false;
        foreach (var look in Looks)
        {
            string name = look.ToString().ToLowerInvariant();
            Use("classic", name, false);
            const int w = 1000, h = 640;
            var list = NewList(w, h);
            list.Rect(0, 0, w, h, theme.Background);
            HullRenderer.DrawPictures(list, schematic, theme, 30, 30, w - 60, h - 60, 2.4f, 1f);
            cells.Add((name, Paint(list, w, h)));
        }
        HullRenderer.ShowCallouts = labels;
        Save(path, 3, cells);
    }

    private static void Lcd(string path)
    {
        var theme = Theme("Cyan");
        var cells = new List<(string, Bitmap)>();
        var screens = new[] { ("square screen", 560, 560), ("wide screen", 1120, 560), ("cockpit screen", 560, 350) };
        foreach (string style in new[] { "scan", "deck" })
            foreach (bool transparent in new[] { false, true })
            {
                Use(style, null);
                var panels = tracker.Feed(theme, false, false, 4, 4, "off").Panels;
                foreach (var (screen, w, h) in screens)
                    for (int app = 0; app < 2; app++)
                        cells.Add(((app == 0 ? "Hull" : "Damage Log") + ", " + screen + ", " + style + (transparent ? ", transparent" : ""),
                                   Fitted(panels[Math.Min(app, panels.Count - 1)], theme, w, h, transparent)));
            }
        Save(path, 6, cells);
    }
}
