using System;
using System.Collections.Generic;
using System.Linq;

namespace ProtogenHullView;

/// <summary>
/// The ship's wireframe pictures for the panels: the image names of the plan (from above), profile (from the side) and
/// top (nose up) pictures, and where each damaged, offline or lost block falls on the plan and profile. The plugin makes
/// these from the ship you're flying; the editor from a blueprint. The damage panel draws them with the faults on top,
/// and themes can use "Ship:Top" / "Ship:Side" as their logo to put the ship behind every panel as a watermark.
/// </summary>
public sealed class ShipSchematic
{
    public string Plan = "", Profile = "", Top = "";
    public float PlanAspect = 2, ProfileAspect = 2, TopAspect = 0.5f;
    /// <summary>Faults as boxes in fractions (0..1) of each picture.</summary>
    public readonly List<(float X, float Y, float W, float H, HullState S)> PlanMarks = new List<(float, float, float, float, HullState)>(),
        ProfileMarks = new List<(float, float, float, float, HullState)>();
    /// <summary>Changes when the pictures or the faults change.</summary>
    public int Stamp;

    /// <summary>One picture the Hull panel shows (the settings' HullPictures): its image, shape and faults.</summary>
    public sealed class View
    {
        public ShipView Of;
        public string Image = "";
        public float Aspect = 1;
        /// <summary>The picture's size and block mapping (its pixels aren't kept).</summary>
        public ShipWireframe.Picture Map;
        public readonly List<(float X, float Y, float W, float H, HullState S)> Marks = new List<(float, float, float, float, HullState)>();
        /// <summary>The worst-hit system blocks to name on this picture: each block's name, its box in fractions of the
        /// picture and its state.</summary>
        public readonly List<(string Label, float X, float Y, float W, float H, HullState S)> Faults = new List<(string, float, float, float, float, HullState)>();

        public void SetFaultLabels(IEnumerable<(HullBlock Block, HullState State)> worst)
        {
            Faults.Clear();
            if (Map == null || Map.IsEmpty || worst == null) return;
            foreach (var (b, st) in worst)
            {
                var r = Map.Box(b);
                float x0 = Math.Max(0, r.X), y0 = Math.Max(0, r.Y), x1 = Math.Min(1, r.X + r.W), y1 = Math.Min(1, r.Y + r.H);
                if (x1 > x0 && y1 > y0) Faults.Add((b.Name ?? "", x0, y0, x1 - x0, y1 - y0, st));
            }
        }

        /// <summary>The worst system faults of a list, at most <see cref="MaxFaultLabels"/>: lost, then not working, then most damaged.</summary>
        public static List<(HullBlock Block, HullState State)> WorstOf(IEnumerable<(HullBlock Block, HullState State)> faults)
        {
            var sorted = faults.Where(f => f.Block.IsSystem && f.State > HullState.Hull && !string.IsNullOrEmpty(f.Block.Name))
                .OrderByDescending(f => f.State).ThenBy(f => f.Block.Kind).ThenBy(f => f.Block.Integrity).ThenBy(f => f.Block.Key, StringComparer.Ordinal).ToList();
            // one of each kind of system first (three lost tanks side by side say less than a tank, a drive and a reactor)
            var kinds = new HashSet<HullKind>();
            var picked = sorted.Where(f => kinds.Add(f.Block.Kind)).Take(MaxFaultLabels).ToList();
            foreach (var f in sorted)
            {
                if (picked.Count >= MaxFaultLabels) break;
                if (!picked.Contains(f)) picked.Add(f);
            }
            return picked;
        }
        public const int MaxFaultLabels = 3;
        /// <summary>The ship's silhouette in this picture as row runs (fractions 0..1 of the picture): where the blocks are,
        /// for the styles that fill the hull or lay bars across it. Empty until SetFill.</summary>
        public readonly List<(float Y0, float Y1, float X0, float X1)> Fill = new List<(float, float, float, float)>();
        /// <summary>The silhouette's rows, as many as FillRows.</summary>
        public int FillRows;

        /// <summary>Works out Fill from the ship's blocks (each block's box on the picture, painted into a coarse mask).</summary>
        public void SetFill(IEnumerable<HullBlock> blocks, int rows = 120)
        {
            Fill.Clear();
            FillRows = 0;
            if (Map == null || Map.IsEmpty) return;
            if (Map.Hull != null && Map.Hull.Count > 0)      // the drawn ship's own outline: tighter than the blocks' boxes
            {
                Fill.AddRange(Map.Hull);
                FillRows = Math.Max(1, (int)Math.Round(1 / Math.Max(1e-4f, Map.Hull[0].Y1 - Map.Hull[0].Y0)));
                return;
            }
            int cols = Math.Max(8, Math.Min(400, (int)Math.Round(rows * Aspect)));
            var mask = new bool[rows * cols];
            foreach (var b in blocks)
            {
                var r = Map.Box(b);
                int c0 = Clamp((int)Math.Floor(r.X * cols), cols), c1 = Clamp((int)Math.Ceiling((r.X + r.W) * cols) - 1, cols);
                int r0 = Clamp((int)Math.Floor(r.Y * rows), rows), r1 = Clamp((int)Math.Ceiling((r.Y + r.H) * rows) - 1, rows);
                for (int y = r0; y <= r1; y++)
                    for (int x = c0; x <= c1; x++) mask[y * cols + x] = true;
            }
            for (int y = 0; y < rows; y++)
            {
                int x = 0;
                while (x < cols)
                {
                    if (!mask[y * cols + x]) { x++; continue; }
                    int e = x;
                    while (e + 1 < cols && mask[y * cols + e + 1]) e++;
                    Fill.Add((y / (float)rows, (y + 1) / (float)rows, x / (float)cols, (e + 1) / (float)cols));
                    x = e + 1;
                }
            }
            FillRows = rows;
        }

        private static int Clamp(int v, int n) => v < 0 ? 0 : v >= n ? n - 1 : v;

        /// <summary>The places to label on this picture (command deck, engineering, main drives), as boxes in fractions
        /// of the picture.</summary>
        public readonly List<(string Label, float X, float Y, float W, float H)> Callouts = new List<(string, float, float, float, float)>();

        public void SetCallouts(IEnumerable<(string Label, HullBlock Box)> places)
        {
            Callouts.Clear();
            if (Map == null || Map.IsEmpty || places == null) return;
            foreach (var (label, box) in places)
            {
                var r = Map.Box(box);
                float x0 = Math.Max(0, r.X), y0 = Math.Max(0, r.Y), x1 = Math.Min(1, r.X + r.W), y1 = Math.Min(1, r.Y + r.H);
                if (x1 > x0 && y1 > y0) Callouts.Add((label, x0, y0, x1 - x0, y1 - y0));
            }
        }

        /// <summary>The silhouette's widest span at a height (fraction), or null where there's no ship.</summary>
        public (float X0, float X1)? SpanAt(float y)
        {
            float lo = 2, hi = -1;
            foreach (var f in Fill)
                if (y >= f.Y0 && y < f.Y1) { lo = Math.Min(lo, f.X0); hi = Math.Max(hi, f.X1); }
            return hi < 0 ? ((float, float)?)null : (lo, hi);
        }
    }

    /// <summary>The Hull panel's pictures, in order. Empty: the plan and profile.</summary>
    public readonly List<View> Views = new List<View>();

    /// <summary>The 3D line art: the ship from all round, one picture every 360 / Count degrees (the first from
    /// starboard, turning towards the bow). Null or empty until they have been drawn, or when the 3D view is off.</summary>
    public List<View> Frames;

    /// <summary>The snapshot: the 3D line art from the held angle, drawn large and sharp. Null until it has been drawn.</summary>
    public View Still;

    /// <summary>The ship's pictures have been made.</summary>
    public bool HasPictures => Still != null || (Frames != null && Frames.Count > 0) || Views.Count > 0;

    /// <summary>Adds a Hull panel picture made from a drawn (unturned) picture: turned as asked, under its image name.</summary>
    public View AddView(ShipView v, ShipWireframe.Picture drawn, string image)
    {
        var map = ShipWireframe.Rotated(drawn, v.Rot);
        var view = new View { Of = v, Image = image ?? "", Map = map, Aspect = map == null || map.H == 0 ? 1 : map.W / (float)map.H };
        Views.Add(view);
        return view;
    }

    /// <summary>The ship's class (from its ship core), shown as a footnote on the brand and hull panels. Blank = unknown.</summary>
    public string CoreClass = "";

    /// <summary>The ship being flown, for the panels (set by the plugin, or by the editor's Ship tab for its previews).</summary>
    public static ShipSchematic Current;

    /// <summary>Theme logo names that stand for your ship's pictures.</summary>
    public const string LogoAuto = "Ship", LogoTop = "Ship:Top", LogoSide = "Ship:Side", LogoPlan = "Ship:Plan";
    /// <summary>The ship logos, with what each shows (for the editor's lists).</summary>
    public static readonly (string Name, string Label)[] Logos =
    {
        (LogoAuto, "Ship - your ship (plan in wide panels, top view in tall ones)"),
        (LogoTop, "Ship:Top - your ship from above, nose up"),
        (LogoPlan, "Ship:Plan - your ship from above, nose right"),
        (LogoSide, "Ship:Side - your ship's profile, nose right"),
    };
    /// <summary>Until a ship has been read there is no picture, and nothing is drawn.</summary>
    public const string Fallback = "";

    public static bool IsShipLogo(string name) => name != null && (name.Equals(LogoAuto, StringComparison.OrdinalIgnoreCase) || name.StartsWith("Ship:", StringComparison.OrdinalIgnoreCase));

    /// <summary>One of the ship's pictures (as Resolve gives them).</summary>
    public static bool IsPicture(string img) => img != null && img.StartsWith("Ships/", StringComparison.OrdinalIgnoreCase);

    /// <summary>A theme image name, with "Ship..." turned into the current ship's picture. aspect: the space's width / height,
    /// for "Ship" (auto).</summary>
    public static string Resolve(string name, float aspect = 3)
    {
        if (!IsShipLogo(name)) return name;
        var s = Current;
        string n = name.Length > 5 ? name.Substring(5).ToLowerInvariant() : aspect >= 1.2f ? "plan" : "top";
        string img = s == null ? "" : n == "side" || n == "profile" ? s.Profile : n == "plan" ? s.Plan : s.Top;
        return string.IsNullOrEmpty(img) ? Fallback : img;
    }

    /// <summary>The faults on the pictures. pictures: plan and profile (their sizes and cell mapping; the pixels aren't needed).</summary>
    public void SetFaults(ShipWireframe.Picture plan, ShipWireframe.Picture profile, IEnumerable<(HullBlock Block, HullState State)> faults)
    {
        PlanMarks.Clear(); ProfileMarks.Clear();
        foreach (var v in Views) v.Marks.Clear();
        if (Frames != null) foreach (var v in Frames) v.Marks.Clear();
        Still?.Marks.Clear();
        int h = 17;
        var all = faults as IList<(HullBlock Block, HullState State)> ?? faults.ToList();
        var worst = View.WorstOf(all);
        foreach (var v in Views) v.SetFaultLabels(worst);
        if (Frames != null) foreach (var v in Frames) v.SetFaultLabels(worst);
        Still?.SetFaultLabels(worst);
        foreach (var (b, st) in worst) unchecked { h = h * 31 + (b.Name ?? "").GetHashCode(); }
        foreach (var (b, st) in all)
        {
            if (st <= HullState.Hull) continue;
            if (plan != null && !plan.IsEmpty) { var r = plan.Box(b); PlanMarks.Add((r.X, r.Y, r.W, r.H, st)); }
            if (profile != null && !profile.IsEmpty) { var r = profile.Box(b); ProfileMarks.Add((r.X, r.Y, r.W, r.H, st)); }
            foreach (var v in Views)
                if (v.Map != null && !v.Map.IsEmpty) { var r = v.Map.Box(b); v.Marks.Add((r.X, r.Y, r.W, r.H, st)); }
            if (Frames != null)
                foreach (var v in Frames)
                    if (v.Map != null && !v.Map.IsEmpty) { var r = v.Map.Box(b); v.Marks.Add((r.X, r.Y, r.W, r.H, st)); }
            if (Still?.Map != null && !Still.Map.IsEmpty) { var r = Still.Map.Box(b); Still.Marks.Add((r.X, r.Y, r.W, r.H, st)); }
            unchecked { h = h * 31 + b.Key.GetHashCode() * 7 + (int)st; }
        }
        string names = Plan + Profile;
        foreach (var v in Views) names += "|" + v.Image + v.Of.Rot;
        if (Frames != null && Frames.Count > 0) names += "|3d" + Frames.Count + Frames[0].Image;
        if (Still != null) names += "|still" + Still.Image;
        unchecked { Stamp = h * 31 + names.GetHashCode(); }
    }
}
