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
        try { api = new HudAreasApi("Damage Control", Mine, "/hull settings, Panel tab, Place panels (or /hull move)"); api.Load(); }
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
    public static void Draw(HudCanvas c, MyTuple<string, string, Vector4, bool, string, bool> a, RectangleF r, float text, float edge, bool move)
    {
        bool game = a.Item1 == HudAreasVanilla.Owner, shown = a.Item4, temporary = a.Item6;
        var col = game ? new HudColor(170, 176, 184, shown ? 200 : 90) : new HudColor(90, 170, 255, shown ? 230 : 110);
        if (!temporary) c.Rect(r.X, r.Y, r.Width, r.Height, new HudColor(col.R, col.G, col.B, shown ? 28 : 12));
        float dash = temporary ? Math.Max(3, edge * 3) : 0;
        Line(c, r.X, r.Y, r.Width, edge, col, dash); Line(c, r.X, r.Y + r.Height - edge, r.Width, edge, col, dash);
        Line(c, r.X, r.Y, edge, r.Height, col, dash); Line(c, r.X + r.Width - edge, r.Y, edge, r.Height, col, dash);
        if (r.Width < text * 3 || r.Height < text * 1.2f) return;
        string label = (game ? "Game: " : a.Item1 + ": ") + a.Item2 + (temporary ? " (temporary)" : shown ? "" : " (hidden)");
        c.Text(label, r.X + 3, r.Y + 2, text, col, TextAlign.Left, false);
        if (move && !game && !string.IsNullOrEmpty(a.Item5) && r.Height > text * 3) c.Text("Move it: " + a.Item5, r.X + 3, r.Y + 2 + text * 1.3f, text * 0.85f, col, TextAlign.Left, false);
    }

    /// <summary>A line along one axis (w wide, h tall), whole or in dashes.</summary>
    private static void Line(HudCanvas c, float x, float y, float w, float h, HudColor col, float dash)
    {
        if (dash <= 0) { c.Rect(x, y, w, h, col); return; }
        if (w >= h) for (float p = 0; p < w; p += dash * 2) c.Rect(x + p, y, Math.Min(dash, w - p), h, col);
        else for (float p = 0; p < h; p += dash * 2) c.Rect(x, y + p, w, Math.Min(dash, h - p), col);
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
