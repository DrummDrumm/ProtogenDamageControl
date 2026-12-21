using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.GameSystems.TextSurfaceScripts;
using Sandbox.ModAPI.Ingame;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRage.Utils;
using VRageMath;

namespace ProtogenHullView;

/// <summary>
/// Adds two scripts to every LCD's script list (LCD panels, cockpit and PB screens): "Damage Control - Hull" (the ship
/// picture with its damage marks) and "Damage Control - Damage Log". They show the grid the screen is on, only to a player
/// who can use that screen, and run on this PC only. Other players see the screen blank, and the game of a player
/// without the plugin who can use the screen sets it back to no script for everyone when it comes into their view
/// (MyTextPanelComponent.SelectScriptToDraw): that is the game's way with any script it doesn't know.
/// </summary>
internal static class LcdApps
{
    public const string HullId = "ProtogenDamageControl.Hull", LogId = "ProtogenDamageControl.Log";
    /// <summary>The view apps: only the ship's picture, View n static view n's snapshot (HullMonitor.ViewStill).</summary>
    public const string ViewId = "ProtogenDamageControl.View";
    private static readonly (string Id, string Name)[] Apps =
    {
        (HullId, "Damage Control - Hull"), (LogId, "Damage Control - Damage Log"),
        (ViewId + "1", "Damage Control - View 1"), (ViewId + "2", "Damage Control - View 2"), (ViewId + "3", "Damage Control - View 3"), (ViewId + "4", "Damage Control - View 4"),
    };

    /// <summary>Which view app a script id is (0..3), or -1.</summary>
    public static int ViewIndex(string script)
    {
        if (script == null || !script.StartsWith(ViewId, StringComparison.OrdinalIgnoreCase)) return -1;
        return int.TryParse(script.Substring(ViewId.Length), out int n) && n >= 1 && n <= 4 ? n - 1 : -1;
    }
    private static bool registered;
    private static bool? registeredWith;

    private static readonly AccessTools.FieldRef<MyTextSurfaceScriptFactory, Dictionary<string, MyTextSurfaceScriptFactory.ScriptInfo>> Scripts =
        AccessTools.FieldRefAccess<MyTextSurfaceScriptFactory, Dictionary<string, MyTextSurfaceScriptFactory.ScriptInfo>>("m_scripts");

    /// <summary>Adds or removes the apps to match the LcdApps setting.</summary>
    public static void Register()
    {
        var factory = MyTextSurfaceScriptFactory.Instance;
        if (factory == null) return;
        bool on = HullConfig.Current.LcdApps;
        try
        {
            var dict = Scripts(factory);
            foreach (var (id, name) in Apps)
            {
                if (on) dict[id] = new MyTextSurfaceScriptFactory.ScriptInfo { Id = id, DisplayName = MyStringId.GetOrCompute(name), Type = typeof(HullLcdScript) };
                else dict.Remove(id);
            }
            registered = true;
            registeredWith = on;
        }
        catch (Exception e) { Plugin.Log.Throttled("couldn't add the LCD apps: " + e.Message); }
    }

    public static void Update()
    {
        if (MyTextSurfaceScriptFactory.Instance == null) return;
        if (!registered || registeredWith != HullConfig.Current.LcdApps) Register();
    }

    /// <summary>The game rebuilds its LCD script list when a world loads; add ours right after.</summary>
    [HarmonyPatch(typeof(MyTextSurfaceScriptFactory), nameof(MyTextSurfaceScriptFactory.LoadScripts))]
    internal static class LoadScriptsPatch
    {
        private static void Postfix()
        {
            registered = false;
            Register();
        }
    }
}

/// <summary>One LCD screen showing the hull picture or the damage log of the grid it's on.</summary>
public class HullLcdScript : MyTSSCommon
{
    private readonly SpriteCanvas canvas;
    private readonly PanelRenderer renderer = new PanelRenderer(HudTheme.Presets()[0]);
    private string drawnKey = "";
    private double drawnAt;

    public HullLcdScript(IMyTextSurface surface, IMyCubeBlock block, Vector2 size) : base(surface, block, size)
    {
        canvas = new SpriteCanvas(surface);
    }

    public override ScriptUpdate NeedsUpdate => ScriptUpdate.Update10;

    public override void Run()
    {
        try
        {
            base.Run();
            bool log = string.Equals(m_surface.Script, LcdApps.LogId, StringComparison.OrdinalIgnoreCase);
            int viewApp = LcdApps.ViewIndex(m_surface.Script);
            var cube = m_block as MyCubeBlock;
            HudPanel panel;
            ShipSchematic ship = null;
            if (!HullConfig.Current.Enabled) panel = Note(log, "OFF", "Damage Control is off (/hull on).");
            else if (cube?.CubeGrid == null) panel = Note(log, "WAITING", "No ship.");
            else if (cube is MyTerminalBlock tb && !tb.HasLocalPlayerAccess()) panel = Note(log, "NO ACCESS", "This screen isn't yours to use.");
            else
            {
                // a view app shows its own sides (the block's HullSides= line still wins)
                string own = viewApp >= 0 ? Sides(cube) ?? HullConfig.Current.LcdViews[viewApp] : log ? null : Sides(cube);
                var feed = HullMonitor.LcdFeed(cube.CubeGrid, own, out ship, !log);
                var panels = feed?.Panels;
                panel = panels == null || panels.Count == 0 ? Note(log, "WAITING", "Reading the ship...")
                    : log ? (panels.Count > 1 ? panels[1] : panels[0]) : panels[0];
            }

            double now = HullMonitor.Now;
            var view = new RectangleF((m_surface.TextureSize - m_surface.SurfaceSize) / 2, m_surface.SurfaceSize);
            // this screen's own sides while it draws; the HUD's afterwards
            var hud = ShipSchematic.Current;
            if (ship != null) ShipSchematic.Current = ship;
            // an LCD shows a saved snapshot, never the turning picture: the hull app the one on show, View n static view
            // n's own
            ShipSchematic.View still = null; int stillStamp = 0;
            if (viewApp >= 0 && ship != null)
            {
                still = HullMonitor.ViewStill(cube.CubeGrid, viewApp + 1, out stillStamp, out bool set);
                if (still == null) panel = VdApps.ViewNote(viewApp + 1, set);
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
                      + "|" + panel.Items.Count + "|" + view + "|" + viewApp + "|" + stillStamp + (still == null ? "" : still.Image)
                    : panel.GetHashCode() + "|" + panel.Stale + "|" + HullConfig.Version + "|" + (ShipSchematic.Current?.Stamp ?? 0) + "|" + panel.Hull?.Stamp + "|" + view;
                if (stamp == drawnKey && now - drawnAt < 10) return;
                drawnKey = stamp; drawnAt = now;
                if (still != null) DrawView(ship, view);
                else Draw(panel, view);
            }
            finally
            {
                ShipSchematic.Current = hud; HullRenderer.Spinning = keepSpin;
                if (still != null) { ship.Still = keepStill; ship.Frames = keepFrames; }
            }
        }
        catch (Exception e) { Plugin.Log.Throttled("LCD app failed: " + e.Message); }
    }

    private string sidesData;
    private string sides;

    /// <summary>
    /// The sides this screen shows, from its block's Custom Data: "HullSides=front,back" for every screen on the block,
    /// "HullSides2=top@90" for screen 2 only (screens counted from 0, as the block's screen list). Null: the HUD's sides.
    /// </summary>
    private string Sides(MyCubeBlock cube)
    {
        string data = (cube as MyTerminalBlock)?.CustomData ?? "";
        if (ReferenceEquals(data, sidesData)) return sides;
        sidesData = data;
        sides = null;
        int index = 0;
        if (cube is Sandbox.ModAPI.Ingame.IMyTextSurfaceProvider tp)
            for (int i = 0; i < tp.SurfaceCount; i++)
                if (ReferenceEquals(tp.GetSurface(i), m_surface)) { index = i; break; }
        string all = null, mine = null;
        foreach (var raw in data.Split('\n'))
        {
            var line = raw.Trim();
            int eq = line.IndexOf('=');
            if (eq <= 0 || !line.StartsWith("HullSides", StringComparison.OrdinalIgnoreCase)) continue;
            string key = line.Substring(9, eq - 9).Trim(), value = line.Substring(eq + 1).Trim();
            if (key.Length == 0) all = value;
            else if (int.TryParse(key, out int n) && n == index) mine = value;
        }
        sides = mine ?? all;
        return sides;
    }

    private static HudPanel Note(bool log, string right, string text)
    {
        var p = new HudPanel { Key = log ? HullSettings.LogKey : HullSettings.ViewKey, Title = log ? "Damage Control" : "Hull", Right = right };
        p.Items.Add(new HudItem { Kind = ItemKind.Text, Label = text, Level = -1 });
        return p;
    }

    /// <summary>A view app: the ship's pictures filling the screen, with their damage marks and labels, and nothing else.</summary>
    private void DrawView(ShipSchematic ship, RectangleF view)
    {
        var s = HullConfig.Current;
        var theme = HullConfig.Theme;
        HullRenderer.Transparent = s.TransparentLcd;
        float gap = Math.Max(2, Math.Min(view.Width, view.Height) * 0.03f);
        float k = Math.Max(0.05f, Math.Min(view.Width, view.Height) / 190f);
        using (var frame = m_surface.DrawFrame())
        {
            canvas.Begin(frame);
            if (!s.TransparentLcd) canvas.Rect(view.X, view.Y, view.Width, view.Height, theme.Background);
            HullRenderer.DrawPictures(canvas, ship, theme, view.X + gap, view.Y + gap, view.Width - 2 * gap, view.Height - 2 * gap, k, 1f);
        }
    }

    private void Draw(HudPanel panel, RectangleF view)
    {
        var s = HullConfig.Current;
        var theme = HullConfig.Theme;
        renderer.Theme = theme;
        renderer.Background = !s.TransparentLcd;
        renderer.Squared = true;   // LCD screens keep square panels
        HullRenderer.Transparent = s.TransparentLcd;

        // the panel width (in units) that lets it be drawn biggest on this screen
        float gap = Math.Max(2, Math.Min(view.Width, view.Height) * 0.02f);
        float vw = view.Width - 2 * gap, vh = view.Height - 2 * gap;
        float bestK = 0, bestPw = PanelRenderer.Width, bestH = 1;
        for (float pw = PanelLayout.MinW; pw <= PanelLayout.MaxW; pw += 20)
        {
            renderer.PW = pw;
            float h = Math.Max(1, renderer.Measure(panel));
            float k = Math.Min(vw / pw, vh / h);
            if (k > bestK * 1.01f) { bestK = k; bestPw = pw; bestH = h; }
        }
        renderer.PW = bestPw;
        renderer.K = Math.Max(0.05f, bestK);
        float x = view.X + (view.Width - bestPw * renderer.K) / 2, y = view.Y + (view.Height - bestH * renderer.K) / 2;

        using (var frame = m_surface.DrawFrame())
        {
            canvas.Begin(frame);
            if (!s.TransparentLcd) canvas.Rect(view.X, view.Y, view.Width, view.Height, theme.Background);
            renderer.Draw(canvas, panel, x, y);
        }
        renderer.PW = PanelRenderer.Width;
    }
}

/// <summary>Draws on an LCD surface with sprites.</summary>
internal sealed class SpriteCanvas : ICanvas
{
    private readonly IMyTextSurface surface;
    private MySpriteDrawFrame frame;
    private readonly StringBuilder sb = new StringBuilder();
    private readonly Dictionary<string, float> lineHeights = new Dictionary<string, float>();

    public SpriteCanvas(IMyTextSurface surface) { this.surface = surface; }

    public void Begin(MySpriteDrawFrame f) => frame = f;

    public void Rect(float x, float y, float w, float h, HudColor color, float rotation = 0) => Tex("SquareSimple", x, y, w, h, color, rotation);

    public void Shape(HudShape shape, float x, float y, float w, float h, HudColor color, float rotation = 0) =>
        Tex(shape == HudShape.Circle ? "Circle" : shape == HudShape.Ring ? "CircleHollow" : shape == HudShape.RightTriangle ? "RightTriangle" : "Triangle", x, y, w, h, color, rotation);

    public bool Image(string file, float x, float y, float w, float h, HudColor color)
    {
        var img = ImageResolver.Get(file);
        if (!img.Ok || string.IsNullOrEmpty(img.SpriteName)) return false;
        Tex(img.SpriteName, x, y, w, h, color, 0);
        return true;
    }

    public float ImageAspect(string file) => ImageResolver.Get(file).Aspect;

    public void Text(string text, float x, float y, float px, HudColor color, TextAlign align, bool mono)
    {
        string font = mono ? HullConfig.Theme.NumberFont : HullConfig.Theme.Font;
        var s = MySprite.CreateText(text, font, C(color), Scale(font, px),
            align == TextAlign.Left ? TextAlignment.LEFT : align == TextAlign.Center ? TextAlignment.CENTER : TextAlignment.RIGHT);
        s.Position = new Vector2(x, y);
        frame.Add(s);
    }

    public float TextWidth(string text, float px, bool mono)
    {
        string font = mono ? HullConfig.Theme.NumberFont : HullConfig.Theme.Font;
        sb.Clear().Append(text);
        return surface.MeasureStringInPixels(sb, font, Scale(font, px)).X;
    }

    private void Tex(string id, float x, float y, float w, float h, HudColor color, float rot)
    {
        if (color.A == 0 || w <= 0 || h <= 0) return;
        frame.Add(new MySprite(SpriteType.TEXTURE, id, new Vector2(x + w / 2, y + h / 2), new Vector2(w, h), C(color), null, TextAlignment.CENTER, rot));
    }

    private float Scale(string font, float px)
    {
        if (!lineHeights.TryGetValue(font, out var lh))
        {
            sb.Clear().Append("Ag");
            lh = surface.MeasureStringInPixels(sb, font, 1f).Y;
            if (lh <= 0) lh = 30f;
            lineHeights[font] = lh;
        }
        return px / lh;
    }

    private static Color C(HudColor c) => new Color(c.R, c.G, c.B, c.A);
}
