using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Game;
using VRage.Utils;
using VRageMath;

namespace ProtogenHullView;

/// <summary>
/// The 2nd Screen tab's shared second screen (<see cref="SecondScreenHub"/>): the monitor as the leader lays it out, with
/// every Protogen plugin's window as a box (this one in amber, the others in blue). Drag a box to move it, an edge or corner
/// to size it, the wheel to make it bigger or smaller, right-click for its automatic place again: the same as Virtual
/// Displays' 2nd Screen tab and the editor on the second screen itself. Under it, each plugin's window shown or hidden and
/// its second screen on or off, so the screen can be run from here without Virtual Displays.
/// </summary>
internal sealed partial class SettingsScreen
{
    private Vector4? layoutPreview;
    private readonly SecondScreenHub.Editor layoutEditor = new SecondScreenHub.Editor();
    /// <summary>The area below the row of buttons in the preview, in screen pixels (0 wide: nothing to drag).</summary>
    private RectangleF layoutArea;
    private string layoutHover;
    private const float LayoutPreviewH = 0.2f;
    /// <summary>Which monitor in use the preview shows (version 5: one preview for each), 0 = the leader's.</summary>
    private int layoutScreen;
    private static int pluginsPage; // of PLUGINS ON IT
    /// <summary>From the window's bottom edge up to the middle of the last row above its buttons.</summary>
    private const float ListClear = 0.125f;

    /// <summary>The shared second screen's part of the tab, in a column from x down; returns where it ends.</summary>
    private float SharedScreenControls(float x, float top)
    {
        var hub = SecondScreen.Hub;
        Column(x, x + 0.14f, top);
        Section("SHARED SECOND SCREEN");
        // several monitors in use: one preview for each, picked here
        var previews = hub?.Previews() ?? new List<SecondScreenHub.ScreenPreview>();
        layoutScreen = Math.Max(0, Math.Min(layoutScreen, previews.Count - 1));
        if (previews.Count > 1)
        {
            var pick = new List<(string, string, Action)>();
            for (int i = 0; i < previews.Count && i < 4; i++)
            {
                int k = i;
                pick.Add(((k == layoutScreen ? "> " : "") + previews[k].Title, "Show " + previews[k].Title + "'s windows in the preview below.", () => { layoutScreen = k; RecreateControls(false); }));
            }
            Buttons(pick.ToArray());
        }
        layoutPreview = new Vector4(x, y - 0.012f, W / 2 - x - 0.03f, LayoutPreviewH);
        y += LayoutPreviewH + 0.002f;
        Buttons(("Edit on 2nd screen", "Puts the layout editor over the second screen: drag each window to move it, an edge or corner to size it. " +
                "Done (top right) ends it. The Edit layout button in the second screen's row of buttons does the same.", () =>
            {
                if (!SecondScreen.HasMonitor) note = "The editor needs a second monitor: it would cover the game.";
                else if (hub == null || !hub.StartEdit()) note = SecondScreenHub.EditingAny ? "The layout is already being edited on the second screen." : "No second screen is on to edit.";
                else note = "Editing the layout on the second screen: Done (top right) ends it.";
                RecreateControls(false);
            }),
            ("Reset layout", "Every window back to its automatic place: the 3D Star Map takes the rest of the monitor, the others share a column beside it.", () =>
            {
                SecondScreenHub.ResetLayout();
                SecondScreen.Relayout();
                note = "Every window is back in its automatic place.";
                RecreateControls(false);
            }));
        Section("PLUGINS ON IT");
        var all = hub?.All() ?? new List<SecondScreenHub.Member>();
        if (all.Count == 0) Note("No Protogen plugin with a second screen is loaded.");
        // down to the buttons along the bottom of the window, and no further: a list longer than that is cut into pages
        int rows = Math.Max(2, (int)Math.Floor((H / 2 - ListClear - y) / RowH) + 1);
        int per = all.Count <= rows ? Math.Max(1, all.Count) : rows - 1; // one row is kept for the page buttons
        int pages = Math.Max(1, (all.Count + per - 1) / per);
        int at = pluginsPage = Math.Max(0, Math.Min(pages - 1, pluginsPage));
        foreach (var m in all.GetRange(at * per, Math.Min(per, all.Count - at * per)))
        {
            var mm = m;
            bool on = mm.Read("On", mm.Wanted);
            string state = !on ? "off" : !mm.Wanted ? "on" : mm.Shown ? "shown" : "hidden";
            // the name alone (the buttons say the rest): with the state too it ran under the buttons
            PluginRow(Short(mm.Name, 17), mm.Name + "'s second-screen window: " + state + ".",
                mm.Wanted ? (mm.Shown ? "Hide" : "Show") : null, "Shows or hides its window for now (not saved: the next world opens it again).",
                () => { try { mm.SetShown(!mm.Shown); } catch { } },
                on ? "Turn off" : "Turn on", "Switches " + mm.Name + "'s second screen on or off (saved in its own settings).",
                () => { if (!mm.Write("On", !on)) note = "Switch " + mm.Name + " in its own settings (update it for this)."; });
        }
        if (pages > 1)
            PluginRow("Page " + (at + 1) + " of " + pages, all.Count + " second-screen windows.",
                at > 0 ? "Previous" : null, "The windows before these.", () => pluginsPage = at - 1,
                at < pages - 1 ? "Next" : null, "More windows.", () => pluginsPage = at + 1);
        EndColumn();
        return y;
    }

    private static string Short(string s, int n) => s == null || s.Length <= n ? s : s.Substring(0, Math.Max(1, n - 1)) + "...";

    /// <summary>A label and up to two half-width buttons (a null text leaves its place empty).</summary>
    private void PluginRow(string text, string tip, string a, string aTip, Action aClick, string b, string bTip, Action bClick)
    {
        Label(text, tip);
        float bw = (CtrlW + 0.05f - 0.014f) / 2, bx = controlX;
        foreach (var (t, tt, click) in new[] { (a, aTip, aClick), (b, bTip, bClick) })
        {
            if (t != null)
            {
                var c = click;
                Controls.Add(new MyGuiControlButton(new Vector2(bx + bw / 2, y), text: new StringBuilder(t), toolTip: Wrap(tt),
                    originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER, onButtonClick: _ => { c(); RecreateControls(false); })
                    { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(bw - 0.006f, 0.036f) });
            }
            bx += bw;
        }
        y += RowH;
    }

    /// <summary>The monitor in the preview box: the row of buttons, the windows as boxes (amber: this one), their handles.</summary>
    private void DrawLayout(Vector4 pv)
    {
        var tl = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(pv.X, pv.Y));
        var br = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(pv.X + pv.Z, pv.Y + pv.W));
        float bw = br.X - tl.X, bh = br.Y - tl.Y;
        float u = MyGuiManager.GetSafeFullscreenRectangle().Height / 1080f;
        var c = overlay;
        c.Clear();
        c.Rect(tl.X, tl.Y, bw, bh, new HudColor(0, 0, 0, 150));
        var hub = SecondScreen.Hub;
        var previews = hub?.Previews();
        if (previews == null || previews.Count == 0)
        {
            layoutArea = default;
            layoutEditor.Set(new List<SecondScreenHub.Editor.Item>());
            c.Text("No second screen is on.", tl.X + bw / 2, tl.Y + bh / 2 - 8 * u, 14 * u, new HudColor(200, 200, 200, 200), TextAlign.Center, false);
            c.Replay(0, 0);
            return;
        }
        var shown = previews[Math.Max(0, Math.Min(layoutScreen, previews.Count - 1))];
        float aspect = shown.Aspect;
        var bar = shown.Bar; var area = shown.Area; var boxes = shown.Boxes;
        float dw = Math.Min(bw - 8, (bh - 8) * aspect), dh = dw / aspect;
        float ox = (float)Math.Round(tl.X + (bw - dw) / 2), oy = (float)Math.Round(tl.Y + (bh - dh) / 2);
        var edge = new HudColor(255, 255, 255, 60);
        c.Rect(ox, oy, dw, dh, new HudColor(10, 12, 16, 230));
        Outline(c, ox, oy, dw, dh, 1, edge);
        if (bar != null)
        {
            c.Rect(ox + bar.X * dw, oy + bar.Y * dh, bar.W * dw, bar.H * dh, new HudColor(30, 40, 50, 230));
            c.Text("plugin buttons  ·  Edit layout", ox + bar.X * dw + 4 * u, oy + bar.Y * dh + 1 * u, Math.Max(8 * u, Math.Min(11 * u, bar.H * dh * 0.8f)),
                new HudColor(150, 180, 200, 200), TextAlign.Left, false);
        }
        layoutArea = new RectangleF(ox + area.X * dw, oy + area.Y * dh, area.W * dw, area.H * dh);
        layoutEditor.Set(SecondScreenHub.EditorItems(area, boxes));
        var a = layoutArea;
        foreach (var it in layoutEditor.Items)
        {
            float x = (float)Math.Round(a.X + it.Box.X * a.Width), yy = (float)Math.Round(a.Y + it.Box.Y * a.Height);
            float w = (float)Math.Round(it.Box.W * a.Width), h = (float)Math.Round(it.Box.H * a.Height);
            bool mine = it.Name == SecondScreen.HubName, hot = it.Name == layoutHover || (layoutEditor.Busy && it.Name == layoutEditor.Picked);
            c.Rect(x, yy, w, h, mine ? new HudColor(40, 28, 8, 210) : new HudColor(30, 80, 140, 90));
            var oc = hot ? new HudColor(255, 210, 140, 255) : mine ? new HudColor(255, 176, 0, 220) : new HudColor(110, 180, 255, 220);
            Outline(c, x, yy, w, h, hot ? 2 : 1, oc);
            float px = Math.Max(8 * u, Math.Min(14 * u, h * 0.12f));
            int chars = Math.Max(4, (int)(w / (px * 0.5f)));
            c.Text(Short(it.Name, chars), x + w / 2, yy + h / 2 - px, px, mine ? new HudColor(255, 220, 170, 255) : new HudColor(190, 220, 255, 255), TextAlign.Center, false);
            c.Text(it.Custom ? (int)Math.Round(it.Box.W * 100) + "% x " + (int)Math.Round(it.Box.H * 100) + "%" : "automatic", x + w / 2, yy + h / 2 + px * 0.2f, px * 0.75f,
                new HudColor(170, 190, 210, 200), TextAlign.Center, false);
            float hs = Math.Max(4, 6 * u);
            c.Rect(x + w - hs, yy + h - hs, hs, hs, oc);
        }
        c.Replay(0, 0);
    }

    private static void Outline(HudCanvas c, float x, float y, float w, float h, float t, HudColor col)
    {
        c.Rect(x, y, w, t, col); c.Rect(x, y + h - t, w, t, col); c.Rect(x, y, t, h, col); c.Rect(x + w - t, y, t, h, col);
    }

    /// <summary>
    /// The mouse on the layout preview: drag a window's box to move it, an edge or corner to size it, the wheel to scale it,
    /// right-click for its automatic place. True while the mouse is busy there.
    /// </summary>
    private bool LayoutInput()
    {
        var input = VRage.Input.MyInput.Static;
        if (input == null || layoutPreview == null || layoutArea.Width <= 0 || layoutArea.Height <= 0) { layoutHover = null; return false; }
        var m = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);
        float fx = (m.X - layoutArea.X) / layoutArea.Width, fy = (m.Y - layoutArea.Y) / layoutArea.Height;
        float hx = 6f / layoutArea.Width, hy = 6f / layoutArea.Height;
        if (layoutEditor.Busy)
        {
            if (input.IsLeftMousePressed()) { layoutEditor.Move(fx, fy); return true; }
            layoutEditor.Up();
            SecondScreen.Relayout();
            return true;
        }
        layoutHover = layoutEditor.EdgesAt(fx, fy, hx, hy, out var item) != 0 ? item?.Name : null;
        if (layoutHover == null) return false;
        if (input.IsNewLeftMousePressed()) { layoutEditor.Down(fx, fy, hx, hy); return true; }
        if (input.IsNewRightMousePressed())
        {
            SecondScreenHub.ClearPart(layoutHover);
            SecondScreen.Relayout();
            note = layoutHover + " is back in its automatic place.";
            RecreateControls(false);
            return true;
        }
        int wheel = input.DeltaMouseScrollWheelValue();
        if (wheel != 0)
        {
            layoutEditor.Picked = layoutHover;
            if (layoutEditor.Scale(wheel > 0 ? 1.1f : 1 / 1.1f)) SecondScreen.Relayout();
            return true;
        }
        return false;
    }
}
