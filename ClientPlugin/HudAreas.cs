using System;
using System.Collections.Generic;
using Sandbox.Graphics;
using VRage;
using VRageMath;

namespace ProtogenHullView;

/// <summary>
/// Where Damage Control's panels are on the HUD, told to the other plugins (HudAreasApi), and where theirs are, for the
/// settings window's screen map and Place panels. Only places and names pass: no pictures, nothing about the ship.
/// </summary>
internal static class HudAreas
{
    private static HudAreasApi api;
    private static readonly List<MyTuple<string, string, Vector4, bool, string, bool>> none = new List<MyTuple<string, string, Vector4, bool, string, bool>>();

    public static void Load()
    {
        if (api != null) return;
        try { api = new HudAreasApi("Damage Control", Mine, "/hull settings: drag it in the preview (or /hull move)", null, Move); api.Load(); }
        catch (Exception e) { api = null; Plugin.Log.Throttled("HUD areas failed to load: " + e.Message); }
        // the game's own HUD parts, listed once by whichever plugin loads first
        try { HudAreasVanilla.Load(); }
        catch (Exception e) { Plugin.Log.Throttled("Game HUD areas failed to load: " + e.Message); }
    }

    public static void Unload()
    {
        try { api?.Unload(); } catch { }
        api = null;
    }

    /// <summary>The other plugins' areas now: (owner, name, rect as fractions of the display, drawn now, where its owner says to move it).</summary>
    public static List<MyTuple<string, string, Vector4, bool, string, bool>> Others()
    {
        try { return api?.Others() ?? none; } catch { return none; }
    }

    /// <summary>
    /// One area of another plugin (or of the game's HUD) as a labelled box at r, in pixels: blue for a plugin's panel, grey
    /// for the game's; faint when it isn't drawn now; a dashed edge and no fill for one that only shows for a while (a
    /// target view, a docking picture). move: add the owner's line on where to move it, when there is room.
    /// </summary>
    private static readonly List<RectangleF> labels = new List<RectangleF>();

    /// <summary>Call before drawing a preview's areas: forgets where the last frame's labels went.</summary>
    public static void Begin() => labels.Clear();

    public static void Draw(HudCanvas c, MyTuple<string, string, Vector4, bool, string, bool> a, RectangleF r, float text, float edge, bool move)
    {
        bool game = a.Item1 == HudAreasVanilla.Owner, shown = a.Item4, temporary = a.Item6;
        byte cr = (byte)(game ? 170 : 90), cg = (byte)(game ? 176 : 170), cb = (byte)(game ? 184 : 255);
        var col = new HudColor(cr, cg, cb, game ? (shown ? 190 : 130) : (shown ? 220 : 150));
        var ink = new HudColor(cr, cg, cb, game ? (shown ? 230 : 175) : (shown ? 240 : 185));
        if (!temporary) c.Rect(r.X, r.Y, r.Width, r.Height, new HudColor(cr, cg, cb, game ? (shown ? 40 : 20) : (shown ? 45 : 22)));
        float dash = temporary ? Math.Max(3, edge * 3) : 0;
        Line(c, r.X, r.Y, r.Width, edge, col, dash); Line(c, r.X, r.Y + r.Height - edge, r.Width, edge, col, dash);
        Line(c, r.X, r.Y, edge, r.Height, col, dash); Line(c, r.X + r.Width - edge, r.Y, edge, r.Height, col, dash);
        if (r.Width < text * 3 || r.Height < text * 1.2f) return;
        string label = (game ? "Game: " : a.Item1 + ": ") + a.Item2 + (temporary ? " (temporary)" : shown ? "" : " (hidden)");
        bool where = move && !game && !string.IsNullOrEmpty(a.Item5) && r.Height > text * 3;
        string line2 = where ? "Move it: " + a.Item5 : null;
        // a label that would lie over one already placed goes to the box's bottom-left, or is left out (the outline stays)
        float lw = Math.Max(label.Length * text * 0.5f, where ? line2.Length * text * 0.85f * 0.5f : 0), lh = text * (where ? 2.1f : 1.15f);
        var spot = new RectangleF(r.X + 3, r.Y + 2, lw, lh);
        if (Clashes(spot))
        {
            spot = new RectangleF(r.X + 3, r.Y + r.Height - lh - 2, lw, lh);
            if (Clashes(spot)) return;
        }
        labels.Add(spot);
        c.Text(label, spot.X, spot.Y, text, ink, TextAlign.Left, false);
        if (where) c.Text(line2, spot.X, spot.Y + text * 1.15f, text * 0.85f, ink, TextAlign.Left, false);
    }

    private static bool Clashes(RectangleF r)
    {
        foreach (var o in labels)
            if (r.X < o.X + o.Width && o.X < r.X + r.Width && r.Y < o.Y + o.Height && o.Y < r.Y + r.Height) return true;
        return false;
    }

    /// <summary>A line along one axis (w wide, h tall), whole or in dashes.</summary>
    private static void Line(HudCanvas c, float x, float y, float w, float h, HudColor col, float dash)
    {
        if (dash <= 0) { c.Rect(x, y, w, h, col); return; }
        if (w >= h) for (float p = 0; p < w; p += dash * 2) c.Rect(x + p, y, Math.Min(dash, w - p), h, col);
        else for (float p = 0; p < h; p += dash * 2) c.Rect(x, y + p, w, Math.Min(dash, h - p), col);
    }

    private static readonly HashSet<string> moved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static double saveAt = -1;

    /// <summary>
    /// Another plugin's layout window (Virtual Displays' HUD tab) puts one of our panels at rect, fractions of the
    /// display: its place, and its size from the width (the height comes with it). Kept half a second after the last.
    /// </summary>
    private static void Move(string name, Vector4 rect)
    {
        string key = null;
        foreach (var k in new[] { HullSettings.ViewKey, HullSettings.LogKey, HullSettings.StatusKey })
            if (NameOf(k) == name) key = k;
        if (key == null) return;
        var full = MyGuiManager.GetFullscreenRectangle();
        var safe = MyGuiManager.GetSafeFullscreenRectangle();
        if (full.Width <= 0 || full.Height <= 0 || safe.Width <= 0 || safe.Height <= 0) return;
        if (float.IsNaN(rect.X + rect.Y + rect.Z + rect.W) || float.IsInfinity(rect.X + rect.Y + rect.Z + rect.W)) return;
        var l = HullConfig.Current.GetLayout(key);
        float had = 0;
        foreach (var a in Mine()) if (a.Item1 == name) had = a.Item2.Z;
        if (had > 0.001f && rect.Z > 0.001f && Math.Abs(rect.Z / had - 1) > 0.01f) l.Scale = Math.Max(0.5f, Math.Min(3f, l.Scale * rect.Z / had));
        l.X = Math.Max(0, Math.Min(0.98f, (full.X + rect.X * full.Width - safe.Left) / safe.Width));
        l.Y = Math.Max(0, Math.Min(0.98f, (full.Y + rect.Y * full.Height - safe.Top) / safe.Height));
        HullOverlay.Drawn.Remove(key);      // where it was drawn last is no longer where it is
        moved.Add(key);
        saveAt = HullMonitor.Now + 0.5;
    }

    /// <summary>Called each update: saves the panels another plugin moved, once it has let go of them.</summary>
    public static void Tick()
    {
        if (saveAt < 0 || HullMonitor.Now < saveAt) return;
        saveAt = -1;
        var keep = new List<PanelLayout>();
        foreach (var k in moved) { var l = HullConfig.Current.GetLayout(k).Copy(); l.Key = k; keep.Add(l); }
        moved.Clear();
        if (keep.Count > 0) HullConfig.Change(s => { foreach (var l in keep) s.Panels[l.Key] = l; });
    }

    private static string NameOf(string key) =>
        key.Equals(HullSettings.ViewKey, StringComparison.OrdinalIgnoreCase) ? "Hull"
        : key.Equals(HullSettings.LogKey, StringComparison.OrdinalIgnoreCase) ? "Damage log"
        : key.Equals(HullSettings.StatusKey, StringComparison.OrdinalIgnoreCase) ? "Status board" : key;

    /// <summary>The panels the layout has, where each was last drawn (or, not drawn yet this session, about where it will be).</summary>
    private static List<MyTuple<string, Vector4, bool>> Mine()
    {
        var list = new List<MyTuple<string, Vector4, bool>>();
        try
        {
            var full = MyGuiManager.GetFullscreenRectangle();
            if (full.Width <= 0 || full.Height <= 0) return list;
            var s = HullConfig.Current;
            double now = HullMonitor.Now;
            int layout = s.Layout;
            void Add(string key, float tall)
            {
                var l = s.GetLayout(key);
                if (!l.Visible) return;
                RectangleF r; bool shown = false;
                if (HullOverlay.Drawn.TryGetValue(key, out var d) && d.Rect.Width > 0 && d.Rect.Height > 0)
                {
                    r = d.Rect;
                    shown = s.Enabled && now - d.At < 0.5;
                }
                else
                {
                    var at = HullOverlay.TopLeft(l);
                    float w = PanelLayout.WidthOf(l) * HullOverlay.K(l);
                    r = new RectangleF(at.X, at.Y, w, w * tall);
                }
                list.Add(MyTuple.Create(NameOf(key), new Vector4((r.X - full.X) / full.Width, (r.Y - full.Y) / full.Height, r.Width / full.Width, r.Height / full.Height), shown));
            }
            if (layout != 4) Add(HullSettings.ViewKey, layout == 1 ? 1.7f : layout == 2 ? 1.1f : 0.75f);
            if (layout == 0 || layout == 4) Add(HullSettings.LogKey, 1.3f);
            if (s.StatusBoard == "own" && layout != 3) Add(HullSettings.StatusKey, (PanelRenderer.StatusH + 8) / PanelRenderer.Width);
        }
        catch { }
        return list;
    }
}
