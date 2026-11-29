using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using VRage;
using VRage.Game.ModAPI;
using VRageMath;

namespace ProtogenHullView;

/// <summary>
/// Hands Virtual Displays the ship's picture for its own screens (the hull console, power distribution), which recolour
/// it to their look: the saved snapshot or static view whose shape best fits the area, its damage marks and callouts,
/// and where blocks the screen asks about fall in it. Read-only: it draws nothing new, it only offers what Damage
/// Control has already drawn.
/// </summary>
internal static class ShipPictures
{
    /// <summary>(grid, area width / height, cells as Min,Max pairs) -> the picture, or null (off, or nothing drawn yet).</summary>
    public static Dictionary<string, object> Get(IMyCubeGrid g, float aspect, List<Vector3I> cells)
    {
        try
        {
            if (!HullConfig.Current.Enabled || !(g is MyCubeGrid grid)) return null;
            HullMonitor.LcdFeed(grid, null, out var ship);
            if (ship == null) return null;

            // the candidates: the snapshot on show and the four static views (drawn once in the background)
            ShipSchematic.View best = null; float bestFit = -1; int bestStamp = 0;
            void Try(ShipSchematic.View v, int stamp)
            {
                if (v?.Map == null || v.Map.IsEmpty || string.IsNullOrEmpty(v.Image)) return;
                var cb = Content(v);
                float ca = v.Aspect * cb.Z / Math.Max(0.001f, cb.W);
                float f = Math.Max(Fit(ca, aspect), Fit(1 / Math.Max(0.01f, ca), aspect));
                if (f > bestFit + 0.02f) { best = v; bestFit = f; bestStamp = stamp; }
            }
            Try(ship.Still, ship.Stamp);
            for (int n = 1; n <= 4; n++)
            {
                var v = HullMonitor.ViewStill(grid, n, out int st, out _);
                Try(v, st);
            }
            if (best == null) foreach (var v in ship.Views) Try(v, ship.Stamp);
            if (best == null) return null;

            var img = ImageResolver.Get(best.Image);
            if (!img.Ok) return null;
            var marks = new List<Vector4>(); var states = new List<int>();
            foreach (var m in best.Marks) { marks.Add(new Vector4(m.X, m.Y, m.W, m.H)); states.Add((int)m.S); }
            var callouts = new List<MyTuple<string, Vector4>>();
            foreach (var c in best.Callouts) callouts.Add(new MyTuple<string, Vector4>(c.Label, new Vector4(c.X, c.Y, c.W, c.H)));
            var boxes = new List<Vector4>();
            if (cells != null)
                for (int i = 0; i + 1 < cells.Count; i += 2)
                {
                    var a = cells[i]; var b = cells[i + 1];
                    var r = best.Map.Box(new HullBlock { X0 = a.X, Y0 = a.Y, Z0 = a.Z, X1 = b.X, Y1 = b.Y, Z1 = b.Z });
                    boxes.Add(new Vector4(r.X, r.Y, r.W, r.H));
                }
            return new Dictionary<string, object>
            {
                ["Hud"] = img.HudPath ?? "",
                ["Sprite"] = img.SpriteName ?? "",
                ["Aspect"] = best.Aspect,
                ["Stamp"] = unchecked(bestStamp * 31 + best.Image.GetHashCode()),
                ["Marks"] = marks,
                ["MarkStates"] = states,
                ["Callouts"] = callouts,
                ["Boxes"] = boxes,
                ["Content"] = Content(best),
            };
        }
        catch (Exception e) { Plugin.Log.Throttled("Ship picture for Virtual Displays failed: " + e.Message); return null; }
    }

    private static readonly Dictionary<string, Vector4> contents = new Dictionary<string, Vector4>();

    /// <summary>The box round the drawn ship in its picture (fractions), so a screen can fit the ship, not the picture's margins.</summary>
    private static Vector4 Content(ShipSchematic.View v)
    {
        if (contents.TryGetValue(v.Image, out var c)) return c;
        var m = v.Map;
        int x0 = m.W, y0 = m.H, x1 = -1, y1 = -1;
        var a = m.A;
        if (a != null && a.Length >= m.W * m.H)
            for (int y = 0; y < m.H; y++)
            {
                int row = y * m.W;
                for (int x = 0; x < m.W; x++)
                    if (a[row + x] > 8) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; y1 = y; }
            }
        c = x1 < x0 ? new Vector4(0, 0, 1, 1) : new Vector4(x0 / (float)m.W, y0 / (float)m.H, (x1 - x0 + 1) / (float)m.W, (y1 - y0 + 1) / (float)m.H);
        if (contents.Count > 64) contents.Clear();
        contents[v.Image] = c;
        return c;
    }

    private static float Fit(float a, float b) => a <= 0 || b <= 0 ? 0 : Math.Min(a / b, b / a);
}
