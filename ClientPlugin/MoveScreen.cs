using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Input;
using VRageMath;

namespace ProtogenHullView;

/// <summary>
/// /hull move: drag the hull panels to place them. Mouse wheel over a panel = size, Shift+wheel = width, right click =
/// hide/show, Enter saves, Esc cancels. Shows an example ship when you aren't flying one.
/// </summary>
public sealed class MoveScreen : MyGuiScreenBase
{
    private readonly Dictionary<string, PanelLayout> layouts;
    private readonly HudCanvas overlay = new HudCanvas();
    private readonly Dictionary<string, RectangleF> rects = new Dictionary<string, RectangleF>(StringComparer.OrdinalIgnoreCase);
    private List<HudPanel> panels = new List<HudPanel>();
    private string dragging, hover;
    private Vector2 grab;
    private int themeVersion = -1;

    /// <summary>A panel's centre (pixels) to keep after its size was changed with the wheel.</summary>
    private readonly Dictionary<string, Vector2> keepCentre = new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase);

    /// <summary>closed: run after the screen closes (saved or cancelled), e.g. to reopen the settings window.</summary>
    public MoveScreen(Action closed = null) : base(new Vector2(0.5f, 0.5f), null, null, false, null, 0f, 0f)
    {
        EnabledBackgroundFade = false;
        CloseButtonEnabled = false;
        DrawMouseCursor = true;
        m_canShareInput = false;
        var s = HullConfig.Current;
        layouts = new[] { HullSettings.ViewKey, HullSettings.LogKey, HullSettings.StatusKey }.ToDictionary(k => k, k => s.GetLayout(k).Copy(), StringComparer.OrdinalIgnoreCase);
        HullOverlay.Suspended = true;
        Closed += (x, unloading) =>
        {
            HullOverlay.Suspended = false;
            if (unloading || closed == null) return;
            try { closed(); } catch (Exception e) { Plugin.Log.Write("move screen: " + e.Message); }
        };
    }

    public override string GetFriendlyName() => "ProtogenHullViewMove";

    private PanelLayout Layout(string key)
    {
        if (!layouts.TryGetValue(key, out var l)) layouts[key] = l = HullSettings.DefaultLayout(key);
        return l;
    }

    /// <summary>The ship's panels, or the example's when you aren't flying one.</summary>
    private void Refresh()
    {
        var grid = HullOverlay.CurrentGrid();
        var list = grid != null ? HullOverlay.Panels(grid) : null;
        if (list == null || list.Count == 0)
        {
            if (themeVersion == HullConfig.Version && panels.Count > 0) return;
            var s = HullConfig.Current;
            PanelRenderer.StatusStyle = s.StatusStyle;
            HullRenderer.Pattern = s.PanelBackground; HullRenderer.PatternStrength = s.PanelBackgroundStrength; HullRenderer.InfoPattern = s.InfoBackground; HullRenderer.InfoPatternStrength = s.InfoBackgroundStrength;
            list = HullTracker.Example().Feed(HullConfig.Theme, s.Combined, s.Minimal, s.DamageLines, s.LogLines, s.StatusBoard, s.ShipOnly, s.LogOnly, s.BoardDetail).Panels;
        }
        themeVersion = HullConfig.Version;
        panels = list;
    }

    public override bool Update(bool hasFocus)
    {
        try { Refresh(); } catch (Exception e) { Plugin.Log.Throttled("move screen: " + e.Message); }
        return base.Update(hasFocus);
    }

    public override void HandleInput(bool receivedFocusInThisUpdate)
    {
        var input = MyInput.Static;
        if (input == null) return;
        if (input.IsNewKeyPressed(MyKeys.Escape)) { CloseScreen(); return; }
        if (input.IsNewKeyPressed(MyKeys.Enter)) { Save(); CloseScreen(); return; }
        var mouse = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);
        var screen = MyGuiManager.GetSafeFullscreenRectangle();

        if (dragging != null)
        {
            if (!input.IsLeftMousePressed()) { dragging = null; return; }
            var l = Layout(dragging);
            var r = rects.TryGetValue(dragging, out var rr) ? rr : new RectangleF();
            var pos = mouse - grab;
            var at = LayoutSnap.Place((pos.X - screen.Left) / screen.Width, (pos.Y - screen.Top) / screen.Height,
                r.Width / screen.Width, Math.Min(r.Height, screen.Height * 0.9f) / screen.Height, Others(dragging, screen), screen.Width / (float)screen.Height);
            if (at != null) { l.X = at.Value.X; l.Y = at.Value.Y; }
            return;
        }

        hover = null;
        foreach (var p in panels.AsEnumerable().Reverse())
            if (rects.TryGetValue(p.Key, out var r) && r.Contains(mouse)) { hover = p.Key; break; }
        if (hover == null) return;
        var lay = Layout(hover);
        if (input.IsNewLeftMousePressed())
        {
            dragging = hover;
            grab = mouse - new Vector2(rects[hover].X, rects[hover].Y);
        }
        else if (input.IsNewRightMousePressed()) lay.Visible = !lay.Visible;
        int wheel = input.DeltaMouseScrollWheelValue();
        if (wheel == 0) return;
        // the panel grows and shrinks about its own centre
        if (rects.TryGetValue(hover, out var was) && !keepCentre.ContainsKey(hover)) keepCentre[hover] = new Vector2(was.X + was.Width / 2, was.Y + was.Height / 2);
        if (input.IsAnyShiftKeyPressed()) lay.W = Math.Max(PanelLayout.MinW, Math.Min(PanelLayout.MaxW, PanelLayout.WidthOf(lay) + Math.Sign(wheel) * 20));
        else lay.Scale = LayoutSnap.NextScale(lay.Scale, Math.Sign(wheel));
    }

    private List<LayoutSnap.Rect> Others(string key, Rectangle screen)
    {
        var list = new List<LayoutSnap.Rect>();
        foreach (var kv in rects)
        {
            if (kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase) || !Layout(kv.Key).Visible) continue;
            list.Add(new LayoutSnap.Rect((kv.Value.X - screen.Left) / screen.Width, (kv.Value.Y - screen.Top) / screen.Height,
                kv.Value.Width / screen.Width, kv.Value.Height / screen.Height));
        }
        return list;
    }

    public override bool Draw()
    {
        try
        {
            var theme = HullConfig.Theme;
            var sr = MyGuiManager.GetSafeFullscreenRectangle();
            rects.Clear();
            if (dragging != null)
            {
                overlay.Clear();
                float step = sr.Height * LayoutSnap.Grid * 4 / 1080f;
                var gc = new HudColor(255, 255, 255, 22);
                for (float gx = sr.Left + step; gx < sr.Right; gx += step) overlay.Rect(gx, sr.Top, 1, sr.Height, gc);
                for (float gy = sr.Top + step; gy < sr.Bottom; gy += step) overlay.Rect(sr.Left, gy, sr.Width, 1, gc);
                overlay.Replay(0, 0);
            }
            // the other plugins' HUD panels, as outlines under ours: where not to put a panel
            var others = HudAreas.Others();
            if (others.Count > 0)
            {
                var full = MyGuiManager.GetFullscreenRectangle();
                overlay.Clear();
                foreach (var a in others)
                {
                    var r = new RectangleF(full.X + a.Item3.X * full.Width, full.Y + a.Item3.Y * full.Height, a.Item3.Z * full.Width, a.Item3.W * full.Height);
                    if (r.Width < 2 || r.Height < 2 || a.Item3.Z * a.Item3.W > 0.9f) continue;      // not what covers the whole screen
                    var blue = new HudColor(90, 170, 255, a.Item4 ? 230 : 110);
                    overlay.Rect(r.X, r.Y, r.Width, r.Height, new HudColor(90, 170, 255, a.Item4 ? 28 : 12));
                    Outline(r, blue);
                    overlay.Text(a.Item1 + ": " + a.Item2 + (a.Item4 ? "" : " (hidden)"), r.X + 4, r.Y + 3, 13, blue, TextAlign.Left, false);
                    if (!string.IsNullOrEmpty(a.Item5) && r.Height > 40) overlay.Text("Move it: " + a.Item5, r.X + 4, r.Y + 20, 11, blue, TextAlign.Left, false);
                }
                overlay.Replay(0, 0);
            }
            foreach (var p in panels)
            {
                var l = Layout(p.Key);
                if (keepCentre.TryGetValue(p.Key, out var centre))
                {
                    // its size changed: measure it (off screen), then put its centre back where it was
                    keepCentre.Remove(p.Key);
                    var m = HullOverlay.DrawPanelOnScreen(p, l, new Vector2(-100000, -100000));
                    l.X = Math.Max(0, Math.Min(0.98f, (centre.X - m.Width / 2 - sr.Left) / sr.Width));
                    l.Y = Math.Max(0, Math.Min(0.98f, (centre.Y - m.Height / 2 - sr.Top) / sr.Height));
                }
                var r = HullOverlay.DrawPanelOnScreen(p, l, HullOverlay.TopLeft(l));
                rects[p.Key] = r;
                overlay.Clear();
                if (!l.Visible)
                {
                    overlay.Rect(r.X, r.Y, r.Width, r.Height, new HudColor(0, 0, 0, 170));
                    overlay.Text("HIDDEN (right click to show)", r.X + r.Width / 2, r.Y + r.Height / 2 - 10, 18, theme.Warn, TextAlign.Center, false);
                }
                var edge = p.Key == dragging || p.Key == hover ? theme.Accent : theme.Dim;
                Outline(r, edge);
                overlay.Text(p.Key + "  " + LayoutSnap.SizeLabel(l.Scale, r.Width / sr.Height * 1080, r.Height / sr.Height * 1080),
                    r.X, Math.Max(r.Y - 18, 2), 15, edge, TextAlign.Left, true);
                overlay.Replay(0, 0);
            }
            overlay.Clear();
            overlay.Text("HULL VIEW: drag to move | wheel = size | Shift+wheel = width | right click = hide/show | Enter = save | Esc = cancel",
                sr.Left + sr.Width / 2f, sr.Bottom - 40, 18, theme.Text, TextAlign.Center, false);
            overlay.Replay(0, 0);
        }
        catch (Exception e) { Plugin.Log.Throttled("move screen draw: " + e.Message); }
        return base.Draw();
    }

    private void Outline(RectangleF r, HudColor c)
    {
        overlay.Rect(r.X - 2, r.Y - 2, r.Width + 4, 2, c);
        overlay.Rect(r.X - 2, r.Y + r.Height, r.Width + 4, 2, c);
        overlay.Rect(r.X - 2, r.Y, 2, r.Height, c);
        overlay.Rect(r.X + r.Width, r.Y, 2, r.Height, c);
    }

    private void Save()
    {
        HullConfig.Change(s => { foreach (var kv in layouts) s.Panels[kv.Key] = kv.Value.Copy(); });
        MyAPIGatewayShortcut.Say("Hull panel places saved.");
    }
}

internal static class MyAPIGatewayShortcut
{
    public static void Say(string text) => Sandbox.ModAPI.MyAPIGateway.Utilities?.ShowMessage("Hull", text);
}
