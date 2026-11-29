using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.Graphics;
using Sandbox.ModAPI;
using VRage.Input;
using VRageMath;

namespace ProtogenHullView;

/// <summary>
/// The panels under the mouse cursor the Protogen plugins share: hold its key (Ctrl+Alt unless changed), then drag a
/// panel to move it, mouse wheel to size it (Shift+wheel: its width), right click to hide it. As /hull move, in place.
/// </summary>
internal static class PanelMouse
{
    private static string dragging;
    private static Vector2 grab;
    private static bool moved;

    private static bool Enabled => HullConfig.Current.MouseOnPanels && !HullOverlay.Suspended && Rects().Count > 0;

    public static void Init() => SharedCursor.Listen(Plugin.Id, Input);

    public static void Dispose() => SharedCursor.Unlisten(Plugin.Id);

    /// <summary>Every update.</summary>
    public static void Update()
    {
        if (!SharedCursor.Offer(Enabled)) Idle();
    }

    /// <summary>The panels drawn in the last moment, and where.</summary>
    private static List<KeyValuePair<string, RectangleF>> Rects() =>
        HullOverlay.Drawn.Where(d => HullMonitor.Now - d.Value.At < 0.25).Select(d => new KeyValuePair<string, RectangleF>(d.Key, d.Value.Rect)).ToList();

    /// <summary>Once per input frame while the cursor is up.</summary>
    private static void Input()
    {
        try
        {
            var input = MyInput.Static;
            if (input == null || !Enabled) { Idle(); return; }
            var mouse = SharedCursor.Mouse;
            var screen = MyGuiManager.GetSafeFullscreenRectangle();
            var rects = Rects();

            if (dragging != null)
            {
                var drag = rects.FirstOrDefault(r => r.Key == dragging);
                if (!input.IsLeftMousePressed() || drag.Key == null || !SharedCursor.Claim(Plugin.Id)) { Idle(); return; }
                var pos = mouse - grab;
                // a click that wanders a little doesn't move it
                if (!moved && Vector2.Distance(pos, new Vector2(drag.Value.X, drag.Value.Y)) < 6) return;
                moved = true;
                var others = rects.Where(r => r.Key != dragging).Select(r => new LayoutSnap.Rect((r.Value.X - screen.Left) / screen.Width,
                    (r.Value.Y - screen.Top) / screen.Height, r.Value.Width / screen.Width, r.Value.Height / screen.Height)).ToList();
                var at = LayoutSnap.Place((pos.X - screen.Left) / screen.Width, (pos.Y - screen.Top) / screen.Height,
                    drag.Value.Width / screen.Width, Math.Min(drag.Value.Height, screen.Height * 0.9f) / screen.Height, others, screen.Width / (float)screen.Height);
                var l = HullConfig.Current.GetLayout(dragging);
                if (at != null) { l.X = at.Value.X; l.Y = at.Value.Y; }
                return;
            }

            var over = rects.LastOrDefault(r => r.Value.Contains(mouse));
            if (over.Key == null) return;
            bool left = input.IsNewLeftMousePressed(), right = input.IsNewRightMousePressed();
            int wheel = input.DeltaMouseScrollWheelValue();
            if ((!left && !right && wheel == 0) || !SharedCursor.Claim(Plugin.Id)) return;
            string key = over.Key;
            var was = over.Value;
            if (left)
            {
                dragging = key; moved = false;
                grab = mouse - new Vector2(was.X, was.Y);
            }
            else if (right)
            {
                var layout = HullConfig.Current.GetLayout(key).Copy();
                layout.Visible = false;
                Keep(key, layout);
                HullOverlay.Drawn.Remove(key);
                MyAPIGateway.Utilities?.ShowMessage("Hull", "Panel hidden. /hull move, then right click it, shows it again.");
            }
            else
            {
                var layout = HullConfig.Current.GetLayout(key).Copy();
                float before = PanelLayout.WidthOf(layout) * layout.Scale;
                if (input.IsAnyShiftKeyPressed()) layout.W = Math.Max(PanelLayout.MinW, Math.Min(PanelLayout.MaxW, PanelLayout.WidthOf(layout) + Math.Sign(wheel) * 20));
                else layout.Scale = LayoutSnap.NextScale(layout.Scale, Math.Sign(wheel));
                float grow = before > 0 ? PanelLayout.WidthOf(layout) * layout.Scale / before : 1;
                // about its own centre (the height follows the size, not the width)
                float w = was.Width * grow, h = input.IsAnyShiftKeyPressed() ? was.Height : was.Height * grow;
                layout.X = Math.Max(0, Math.Min(0.98f, (was.X + (was.Width - w) / 2 - screen.Left) / screen.Width));
                layout.Y = Math.Max(0, Math.Min(0.98f, (was.Y + (was.Height - h) / 2 - screen.Top) / screen.Height));
                Keep(key, layout);
            }
        }
        catch (Exception e) { Idle(); Plugin.Log.Throttled("panel mouse: " + e.Message); }
    }

    private static void Keep(string key, PanelLayout layout) => HullConfig.Change(s => s.Panels[key] = layout.Copy());

    /// <summary>The cursor is gone, or the button let go: keep a move.</summary>
    private static void Idle()
    {
        if (dragging == null) return;
        if (moved) Keep(dragging, HullConfig.Current.GetLayout(dragging));
        SharedCursor.Release(Plugin.Id);
        dragging = null;
        moved = false;
    }
}
