using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace ProtogenHullView;

/// <summary>GpuTest [blueprint bp.sbc | part of a blueprint's name] [out folder] [tilt]: draws one local blueprint both ways,
/// times them, and writes processor | card | difference pictures.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        string file = args.Length > 0 && File.Exists(args[0]) ? args[0] : null;
        if (file == null)
        {
            var all = ShipBlueprint.Blueprints();
            if (args.Length > 0) all = all.Where(b => b.Name.IndexOf(args[0], StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            // the biggest one: the hardest case
            file = all.OrderByDescending(b => new FileInfo(b.File).Length).Select(b => b.File).FirstOrDefault();
        }
        if (file == null) { Console.WriteLine("No blueprint found."); return 2; }
        string outDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "out");
        Directory.CreateDirectory(outDir);

        var sw = Stopwatch.StartNew();
        var ship = ShipBlueprint.ReadFile(file);
        var parts = ship.Parts; var axes = ship.Axes;
        var boxes = parts.Select(p => p.Box).ToList();
        Console.WriteLine($"ship: {parts.Count} blocks ({parts.Count(p => p.Armor)} armour), read in {sw.Elapsed.TotalSeconds:0.0} s");
        sw.Restart();
        foreach (var p in parts) { if (p.Model != null) MwmMesh.Load(p.Model); if (p.Plates != null) foreach (var pl in p.Plates) MwmMesh.Load(pl); }
        Console.WriteLine($"models read in {sw.Elapsed.TotalSeconds:0.0} s");

        GpuHull.Log = Console.WriteLine;
        var bases = new[] { ShipWireframe.Look.Lines, ShipWireframe.Look.Xray, ShipWireframe.Look.Blend };
        int n = ShipWireframe.TurnFrames;
        double tilt = args.Length > 2 ? double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : ShipWireframe.TurnPitch;   // add 1000 for level turning
        ShipWireframe.TurnView At(int i) => ShipWireframe.TurnAt(boxes, axes, i * 360.0 / n, tilt);

        // the card: first picture (device, shaders, the ship placed in the grid), then a whole turning set
        sw.Restart();
        var first = GpuHull.Render(parts, axes, At(0), ShipWireframe.TurnPx, MwmMesh.Load, bases);
        if (first == null) { Console.WriteLine("GPU drawing failed: " + GpuHull.LastError); return 1; }
        Console.WriteLine($"card: {GpuHull.Card}");
        Console.WriteLine($"card, first picture (device + shaders + placing the ship): {sw.Elapsed.TotalSeconds:0.00} s (placing {GpuHull.BakeMs / 1000:0.00} s)");
        sw.Restart();
        var gpu = new ShipWireframe.Picture[n][];
        for (int i = 0; i < n; i++) gpu[i] = GpuHull.Render(parts, axes, At(i), ShipWireframe.TurnPx, MwmMesh.Load, bases);
        double gpuSet = sw.Elapsed.TotalSeconds;
        Console.WriteLine($"card, {n} angles x {bases.Length} looks at {ShipWireframe.TurnPx} px ({gpu[0][0].W} x {gpu[0][0].H}): {gpuSet:0.00} s ({gpuSet * 1000 / n:0.0} ms an angle)");
        sw.Restart();
        for (int i = 0; i < n; i++) GpuHull.Render(parts, axes, At(i), ShipWireframe.TurnPx, MwmMesh.Load, new[] { ShipWireframe.Look.Lines });
        Console.WriteLine($"card, {n} angles x 1 look: {sw.Elapsed.TotalSeconds:0.00} s");
        sw.Restart();
        var gpuHd = GpuHull.Render(parts, axes, At(5), ShipWireframe.HdPx, MwmMesh.Load, bases);
        Console.WriteLine($"card, the snapshot at {ShipWireframe.HdPx} px x {bases.Length} looks ({gpuHd[0].W} x {gpuHd[0].H}): {sw.Elapsed.TotalSeconds:0.00} s");

        // the processor: a few angles on one core (a whole set is that times 48, over the cores in use)
        int[] sample = { 0, 5, 17, 30 };
        var cpu = new ShipWireframe.Picture[n][];
        sw.Restart();
        foreach (int i in sample) cpu[i] = ShipWireframe.RenderTurnBases(parts, axes, At(i), ShipWireframe.TurnPx, MwmMesh.Load, bases);
        double cpuEach = sw.Elapsed.TotalSeconds / sample.Length;
        Console.WriteLine($"processor, one angle x {bases.Length} looks at {ShipWireframe.TurnPx} px: {cpuEach:0.00} s on one core -> a set of {n}: {cpuEach * n:0.0} s on one core");
        sw.Restart();
        var cpuHd = ShipWireframe.RenderTurnBases(parts, axes, At(5), ShipWireframe.HdPx, MwmMesh.Load, bases);
        Console.WriteLine($"processor, the snapshot at {ShipWireframe.HdPx} px x {bases.Length} looks: {sw.Elapsed.TotalSeconds:0.00} s");

        // how alike: processor | card | difference
        foreach (int i in sample)
            for (int k = 0; k < bases.Length; k++) Compare(cpu[i][k], gpu[i][k], Path.Combine(outDir, $"turn{i:00}_{bases[k]}.png"), $"angle {i,2} {bases[k],-5}");
        for (int k = 0; k < bases.Length; k++) Compare(cpuHd[k], gpuHd[k], Path.Combine(outDir, $"still_{bases[k]}.png"), $"snapshot {bases[k],-5}");
        // the finished looks from the card's drawing, as the plugin saves them
        foreach (var look in new[] { ShipWireframe.Look.Lines, ShipWireframe.Look.Xray, ShipWireframe.Look.Blend, ShipWireframe.Look.Glow, ShipWireframe.Look.Streak })
        {
            var basis = gpu[5][Array.IndexOf(bases, ShipWireframe.BasisOf(look))];
            var pic = ShipWireframe.Finished(basis, look, parts, true);
            File.WriteAllBytes(Path.Combine(outDir, $"card_{look}.png"), ShipWireframe.Png(pic));
            var hull = ShipWireframe.Silhouette(pic, 120);
            Console.WriteLine($"card {look,-6}: {pic.W} x {pic.H}, silhouette runs {hull.Count}, dds {ShipWireframe.Dds(pic).Length / 1024} KB");
        }
        Console.WriteLine("pictures in " + outDir);
        GpuHull.Reset();
        return 0;
    }

    private static void Compare(ShipWireframe.Picture a, ShipWireframe.Picture b, string path, string what)
    {
        if (a.W != b.W || a.H != b.H) { Console.WriteLine($"{what}: sizes differ, {a.W} x {a.H} against {b.W} x {b.H}"); return; }
        long sum = 0, sa = 0, sb = 0; int big = 0, lit = 0;
        var o = new ShipWireframe.Picture { W = a.W * 3, H = a.H, A = new byte[a.W * 3 * a.H] };
        for (int y = 0; y < a.H; y++)
            for (int x = 0; x < a.W; x++)
            {
                int i = y * a.W + x, d = Math.Abs(a.A[i] - b.A[i]);
                sum += d; sa += a.A[i]; sb += b.A[i];
                if (a.A[i] > 8 || b.A[i] > 8) lit++;
                if (d > 64) big++;
                o.A[y * o.W + x] = a.A[i]; o.A[y * o.W + a.W + x] = b.A[i]; o.A[y * o.W + 2 * a.W + x] = (byte)Math.Min(255, d * 2);
            }
        File.WriteAllBytes(path, ShipWireframe.Png(o));
        double px = a.W * a.H;
        Console.WriteLine($"{what}: mean brightness {sa / px:0.00} against {sb / px:0.00}, mean difference {sum / px:0.00} of 255, pixels over 64 apart {100.0 * big / Math.Max(1, lit):0.0}% of the lit ones");
    }
}
