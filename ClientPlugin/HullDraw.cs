using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace ProtogenHullView;

/// <summary>
/// Where the ship's 3D pictures are drawn: on the graphics card (GpuHull) when the setting is on and the card can, on
/// the processor (ShipSurface) otherwise. A picture the card couldn't draw is drawn on the processor at once, and after
/// two failures in a row the card is left alone until /hull gpu on (or a restart).
/// </summary>
internal static class HullDraw
{
    private static bool hooked;
    private static int saidOff;

    /// <summary>True when the next picture will be tried on the card.</summary>
    public static bool OnCard => HullConfig.Current.GpuDraw && !GpuHull.Broken;

    private static void Hook()
    {
        if (hooked) return;
        hooked = true;
        GpuHull.Log = Plugin.Log.Write;
        GpuHull.GameAdapter = GameAdapter;
    }

    /// <summary>The card the game draws on, asked of the game's Direct3D device (read only: nothing is drawn with it).
    /// Null when it can't be found; the system's default card is used then.</summary>
    private static SharpDX.DXGI.Adapter GameAdapter()
    {
        try
        {
            var t = Type.GetType("VRageRender.MyRender11, VRage.Render11");
            var p = t?.GetProperty("DeviceInstance", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (!(p?.GetValue(null) is SharpDX.Direct3D11.Device dev) || dev.IsDisposed) return null;
            using (var dxgi = dev.QueryInterface<SharpDX.DXGI.Device>()) return dxgi.Adapter;
        }
        catch { return null; }
    }

    /// <summary>The ship from one angle in several basis looks (ShipWireframe.BasisOf). Null only when stop said so.</summary>
    public static ShipWireframe.Picture[] Bases(IList<ShipPart> parts, HullAxes axes, ShipWireframe.TurnView turn, int maxPx, ShipWireframe.Look[] bases, Func<bool> stop = null)
    {
        if (OnCard)
        {
            Hook();
            var drawn = GpuHull.Render(parts, axes, turn, maxPx, MwmMesh.Load, bases, stop);
            if (drawn != null) return drawn;
            if (stop != null && stop()) return null;
            if (GpuHull.Broken && System.Threading.Interlocked.Exchange(ref saidOff, 1) == 0)
                Plugin.Log.Write("Hull: the graphics card couldn't draw the ship (" + GpuHull.LastError + "); the processor draws from now on. /hull gpu on tries the card again.");
        }
        return ShipWireframe.RenderTurnBases(parts, axes, turn, maxPx, MwmMesh.Load, bases);
    }

    /// <summary>The ship from one angle, finished in a look (as ShipWireframe.RenderTurn).</summary>
    public static ShipWireframe.Picture Turn(IList<ShipPart> parts, HullAxes axes, ShipWireframe.TurnView turn, int maxPx, ShipWireframe.Look look)
    {
        var basis = ShipWireframe.BasisOf(look);
        if (OnCard && GpuHull.Draws(basis))
        {
            var drawn = Bases(parts, axes, turn, maxPx, new[] { basis });
            if (drawn != null) return ShipWireframe.Finished(drawn[0], look, parts, false);
        }
        return ShipWireframe.RenderTurn(parts, axes, turn, maxPx, MwmMesh.Load, look, "none");
    }

    /// <summary>Lets the card be tried again (after failures, or when the setting is switched on).</summary>
    public static void Retry() { GpuHull.Reset(); saidOff = 0; }

    public static string State =>
        !HullConfig.Current.GpuDraw ? "off (the processor draws)"
        : GpuHull.Broken ? "on, but the card failed: the processor draws (" + GpuHull.LastError + ")"
        : GpuHull.Card.Length > 0 ? "on (" + GpuHull.Card + "; " + GpuHull.Drawn + " drawings in " + (GpuHull.DrawnMs / 1000).ToString("0.0") + " s so far)"
        : "on (not used yet)";

    /// <summary>
    /// Times a whole turning set of the ship both ways (drawing only: nothing is saved or shown), in the background.
    /// The card first, then the processor on the cores the Fast drawing setting allows; report gets the result in one
    /// line, from the background thread.
    /// </summary>
    public static Task Compare(List<ShipPart> parts, HullAxes axes, double turnAxis, double tilt, int cores, Action<string> report)
    {
        return Task.Run(() =>
        {
            try
            {
                var bases = ShipWireframe.LookGroups.Select(g => ShipWireframe.BasisOf(g[0])).ToArray();
                var boxes = parts.Select(p => p.Box).ToList();
                int n = ShipWireframe.TurnFrames;
                ShipWireframe.TurnView At(int i) => ShipWireframe.TurnAt(boxes, axes, i * 360.0 / n, tilt, turnAxis);
                string what = parts.Count + " blocks, " + n + " angles x " + bases.Length + " drawings at " + ShipWireframe.TurnPx + " px";

                // the card: the first picture apart (it makes the device and places the ship), then the whole set
                Hook();
                Retry();
                string card;
                var sw = Stopwatch.StartNew();
                var first = GpuHull.Render(parts, axes, At(0), ShipWireframe.TurnPx, MwmMesh.Load, bases);
                double setup = sw.Elapsed.TotalSeconds;
                if (first == null) card = "card: failed (" + GpuHull.LastError + ")";
                else
                {
                    sw.Restart();
                    int ok = 0;
                    for (int i = 0; i < n; i++) if (GpuHull.Render(parts, axes, At(i), ShipWireframe.TurnPx, MwmMesh.Load, bases) != null) ok++;
                    double set = sw.Elapsed.TotalSeconds;
                    sw.Restart();
                    bool hd = GpuHull.Render(parts, axes, At(5), ShipWireframe.HdPx, MwmMesh.Load, new[] { bases[0] }) != null;
                    card = "card (" + GpuHull.Card + "): " + set.ToString("0.00") + " s" + (ok < n ? " (" + (n - ok) + " angles failed)" : "") + ", first picture " + setup.ToString("0.00") +
                           " s more, snapshot " + (hd ? sw.Elapsed.TotalSeconds.ToString("0.00") + " s" : "failed");
                }

                // the processor, as the plugin draws a set: a few angles at a time
                int par = Math.Max(1, Math.Min(cores, Environment.ProcessorCount / 2));
                sw.Restart();
                Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = par }, i =>
                    ShipWireframe.RenderTurnBases(parts, axes, At(i), ShipWireframe.TurnPx, MwmMesh.Load, bases));
                double cpu = sw.Elapsed.TotalSeconds;
                string line = "Hull drawing test, " + what + ". " + card + ". Processor on " + par + " cores: " + cpu.ToString("0.0") + " s.";
                Plugin.Log.Write(line);
                report?.Invoke(line);
            }
            catch (Exception e)
            {
                Plugin.Log.Write("Hull drawing test failed: " + e);
                report?.Invoke("The drawing test failed: " + e.Message);
            }
        });
    }
}
