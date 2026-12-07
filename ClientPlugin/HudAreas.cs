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
    private static readonly List<MyTuple<string, string, Vector4, bool, string>> none = new List<MyTuple<string, string, Vector4, bool, string>>();

    public static void Load()
    {
        if (api != null) return;
        try { api = new HudAreasApi("Damage Control", Mine, "/hull settings, Panel tab, Place panels (or /hull move)"); api.Load(); }
        catch (Exception e) { api = null; Plugin.Log.Throttled("HUD areas failed to load: " + e.Message); }
    }

    public static void Unload()
    {
        try { api?.Unload(); } catch { }
        api = null;
    }

    /// <summary>The other plugins' areas now: (owner, name, rect as fractions of the display, drawn now, where its owner says to move it).</summary>
    public static List<MyTuple<string, string, Vector4, bool, string>> Others()
    {
        try { return api?.Others() ?? none; } catch { return none; }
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
