using System;
using System.Collections.Generic;
using ProtogenVirtualDisplays.Api;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using VRage;
using VRage.Game.ModAPI;
using VRageMath;

namespace ProtogenHullView;

/// <summary>
/// Damage Control's apps on the Virtual Displays plugin's in-cockpit screens: the hull picture with its damage marks,
/// the damage log and the four view apps, as the LCD apps show them, for the ship you sit in. Optional: without Virtual
/// Displays nothing happens. Each screen is drawn once into a recording and replayed where the screen is every frame.
/// </summary>
internal static class VdApps
{
    public const string Name = "Protogen Systems Damage Control";
    public const string HullKey = "dc.hull", LogKey = "dc.log", ViewKey = "dc.view";
    private static VirtualDisplaysApi api;
    private const double MinRedraw = 0.25;

    private static readonly List<MyTuple<string, string, string>> apps = new List<MyTuple<string, string, string>>
    {
        new MyTuple<string, string, string>(HullKey, "DMG - Hull", "Damage Control's hull picture with its damage marks and status, as on its LCD app"),
        new MyTuple<string, string, string>(LogKey, "DMG - Damage log", "Damage Control's damage log: what was hit, what's broken, what's been fixed"),
        new MyTuple<string, string, string>(ViewKey + "1", "DMG - View 1", "Static view 1's snapshot with its damage marks (View 1 on Damage Control's Style tab)"),
        new MyTuple<string, string, string>(ViewKey + "2", "DMG - View 2", "Static view 2's snapshot with its damage marks (View 2 on Damage Control's Style tab)"),
        new MyTuple<string, string, string>(ViewKey + "3", "DMG - View 3", "Static view 3's snapshot with its damage marks (View 3 on Damage Control's Style tab)"),
        new MyTuple<string, string, string>(ViewKey + "4", "DMG - View 4", "Static view 4's snapshot with its damage marks (View 4 on Damage Control's Style tab)"),
    };

    private sealed class Screen
    {
        public readonly HudCanvas Canvas = new HudCanvas();
        public readonly PanelRenderer Renderer = new PanelRenderer(HudTheme.Presets()[0]);
        public string Stamp = "";
        public double At, Used;
        public HudPanel FitPanel;
        public int FitVersion;
        public float FitPw, FitH, FitAspect;
    }

    /// <summary>One recording for each screen, app and size in pixels: the same app can be asked for at two sizes in one
    /// frame (on the HUD and small in Virtual Displays' preview), and a recording is only right at the size it was made for.</summary>
    private static readonly Dictionary<(int, string, int, int), Screen> screens = new Dictionary<(int, string, int, int), Screen>();
    private static readonly List<(int, string, int, int)> old = new List<(int, string, int, int)>();

    public static void Load()
    {
        if (api != null) return;
        try
        {
            api = new VirtualDisplaysApi();
            api.Load(() => { api.AddApps(Name, _ => apps, Draw); api.SetShipPictures(Name, ShipPictures.Get); });
        }
        catch (Exception e) { Plugin.Log.Throttled("Virtual Displays link failed: " + e.Message); api = null; }
    }

    public static void Unload()
    {
        try { api?.Unload(); } catch { }
        api = null;
        screens.Clear();
    }

    private static int ViewIndex(string key)
    {
        if (key == null || !key.StartsWith(ViewKey, StringComparison.OrdinalIgnoreCase)) return -1;
        return int.TryParse(key.Substring(ViewKey.Length), out int n) && n >= 1 && n <= 4 ? n - 1 : -1;
    }

    private static bool Draw(IMyCubeBlock seat, string key, int slot, Vector4 rect, float opacity)
    {
        bool log = key == LogKey;
        int viewApp = ViewIndex(key);
        if (!log && key != HullKey && viewApp < 0) return false;
        float w = rect.Z, h = rect.W;
        if (w < 32 || h < 24) return true;
        try
        {
            double used = HullMonitor.Now;
            var id = (slot, key, (int)w, (int)h);
            if (!screens.TryGetValue(id, out var sc))
            {
                if (screens.Count > 24)
                {
                    // the ones not asked for lately go (a screen being resized leaves one behind for each size)
                    old.Clear();
                    foreach (var kv in screens) if (used - kv.Value.Used > 2) old.Add(kv.Key);
                    foreach (var k in old) screens.Remove(k);
                    if (screens.Count > 24) screens.Clear();
                }
                screens[id] = sc = new Screen();
            }
            sc.Used = used;
            var cube = seat as MyCubeBlock;
            HudPanel panel;
            ShipSchematic ship = null;
            if (!HullConfig.Current.Enabled) panel = Note(log, "OFF", "Damage Control is off (/hull on).");
            else if (cube?.CubeGrid == null) panel = Note(log, "WAITING", "No ship.");
            else
            {
                var feed = HullMonitor.LcdFeed(cube.CubeGrid, null, out ship, !log);
                var panels = feed?.Panels;
                panel = panels == null || panels.Count == 0 ? Note(log, "WAITING", "Reading the ship...")
                    : log ? (panels.Count > 1 ? panels[1] : panels[0]) : panels[0];
            }

            double now = HullMonitor.Now;
            var hud = ShipSchematic.Current;
            if (ship != null) ShipSchematic.Current = ship;
            // every app shows a saved snapshot, never the turning picture: the hull app the one on show, View n static
            // view n's own
            ShipSchematic.View still = null; int stillStamp = 0;
            if (viewApp >= 0 && ship != null)
            {
                still = HullMonitor.ViewStill(cube.CubeGrid, viewApp + 1, out stillStamp, out bool set);
                if (still == null) panel = ViewNote(viewApp + 1, set);
            }
            var keepStill = ship?.Still; var keepFrames = ship?.Frames;
            bool keepSpin = HullRenderer.Spinning;
            HullRenderer.Spinning = false;
            if (still != null) { ship.Still = still; ship.Frames = null; }
            try
            {
                var dmg = !log && cube?.CubeGrid != null ? HullMonitor.Damage(cube.CubeGrid) : default;
                // the pictures' stamp leaves out the turning view's angle, so a still picture isn't redrawn as the HUD turns
                string stamp = !log
                    ? panel.Stale + "|" + HullConfig.Version + "|" + (ShipSchematic.Current?.Stamp ?? 0) + "|" + dmg.Hits + "," + dmg.Lost + "," + dmg.Offline + dmg.Last
                      + "|" + panel.Items.Count + "|" + (int)w + "x" + (int)h + "|" + viewApp + "|" + stillStamp + (still == null ? "" : still.Image)
                    : panel.GetHashCode() + "|" + panel.Stale + "|" + HullConfig.Version + "|" + (ShipSchematic.Current?.Stamp ?? 0) + "|" + panel.Hull?.Stamp
                      + "|" + (int)w + "x" + (int)h;
                // the screen's background setting is part of the drawing
                float solid = Math.Max(0f, Math.Min(1f, opacity));
                stamp += "|" + (int)Math.Round(solid * 100);
                // redrawing a hull picture is slow (thousands of sprites): at most 4 times a second, as the LCD app's
                // Update10 does, and the last drawing is replayed in between
                if (sc.Stamp.Length == 0 || (stamp != sc.Stamp || now - sc.At >= 10) && now - sc.At >= MinRedraw)
                {
                    sc.Stamp = stamp; sc.At = now;
                    sc.Canvas.Clear();
                    sc.Canvas.PushClip(0, 0, w, h);
                    if (still != null) DrawView(sc.Canvas, ship, w, h);
                    else DrawPanel(sc, panel, w, h, solid);
                    sc.Canvas.PopClip();
                }
            }
            finally
            {
                ShipSchematic.Current = hud;
                HullRenderer.Spinning = keepSpin;
                if (still != null) { ship.Still = keepStill; ship.Frames = keepFrames; }
            }
            sc.Canvas.Replay(rect.X, rect.Y);
        }
        catch (Exception e) { Plugin.Log.Throttled("virtual screen draw failed: " + e.Message); }
        return true;
    }

    private static HudPanel Note(bool log, string right, string text)
    {
        var p = new HudPanel { Key = log ? HullSettings.LogKey : HullSettings.ViewKey, Title = log ? "Damage Control" : "Hull", Right = right };
        p.Items.Add(new HudItem { Kind = ItemKind.Text, Label = text, Level = -1 });
        return p;
    }

    /// <summary>What a View n app says while static view n isn't saved or its picture is being drawn.</summary>
    internal static HudPanel ViewNote(int n, bool set)
    {
        var p = new HudPanel { Key = HullSettings.ViewKey, Title = "View " + n, Right = set ? "DRAWING" : "NOT SET" };
        p.Items.Add(new HudItem { Kind = ItemKind.Text, Level = -1,
            Label = set ? "Drawing static view " + n + "..." : "Static view " + n + " isn't saved yet: pick View " + n + " in Damage Control's Style tab (or /hull view " + n + ") and set its angle." });
        return p;
    }

    private static void DrawView(HudCanvas canvas, ShipSchematic ship, float w, float h)
    {
        var s = HullConfig.Current;
        var theme = HullConfig.Theme;
        bool was = HullRenderer.Transparent;
        HullRenderer.Transparent = true;   // the virtual screen's own backing shows under it
        try
        {
            float gap = Math.Max(2, Math.Min(w, h) * 0.03f);
            float k = Math.Max(0.05f, Math.Min(w, h) / 190f);
            HullRenderer.DrawPictures(canvas, ship, theme, gap, gap, w - 2 * gap, h - 2 * gap, k, 1f);
        }
        finally { HullRenderer.Transparent = was; }
    }

    /// <summary>The panel at the width (in units) that lets it be drawn biggest on this screen, centred. Solid is the
    /// screen's background setting in Virtual Displays: 1 draws the panel as usual; under that its own backing thins out
    /// with it and the backgrounds' solid colour is left out; at 0 only lines, text, pictures and marks are drawn.</summary>
    private static void DrawPanel(Screen sc, HudPanel panel, float w, float h, float solid)
    {
        var r = sc.Renderer;
        r.Theme = HullConfig.Theme;
        r.Background = solid > 0.005f;
        r.Solid = solid;
        r.Squared = true;
        bool was = HullRenderer.Transparent;
        HullRenderer.Transparent = solid < 0.995f || HullConfig.Current.TransparentLcd;
        try
        {
            float gap = Math.Max(2, Math.Min(w, h) * 0.02f);
            float vw = w - 2 * gap, vh = h - 2 * gap;
            float bestPw = PanelRenderer.Width, bestH = 1;
            // the width that draws it biggest depends only on the panel's shape and the screen's (square, wide or 4:3):
            // worked out again only when either changes
            float aspect = vw / Math.Max(1, vh);
            if (sc.FitPanel == panel && sc.FitVersion == HullConfig.Version && Math.Abs(sc.FitAspect - aspect) < 0.02f) { bestPw = sc.FitPw; bestH = sc.FitH; }
            else
            {
                float bestK = 0;
                for (float pw = PanelLayout.MinW; pw <= PanelLayout.MaxW; pw += 20)
                {
                    r.PW = pw;
                    float ph = Math.Max(1, r.Measure(panel));
                    float k = Math.Min(vw / pw, vh / ph);
                    if (k > bestK * 1.01f) { bestK = k; bestPw = pw; bestH = ph; }
                }
                sc.FitPanel = panel; sc.FitVersion = HullConfig.Version; sc.FitPw = bestPw; sc.FitH = bestH; sc.FitAspect = aspect;
            }
            float scale = Math.Min(vw / bestPw, vh / bestH);
            r.PW = bestPw;
            r.K = Math.Max(0.05f, scale);
            r.Draw(sc.Canvas, panel, (w - bestPw * r.K) / 2, (h - bestH * r.K) / 2);
        }
        finally { HullRenderer.Transparent = was; }
    }
}
