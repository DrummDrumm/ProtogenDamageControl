using System;
using System.Text;
using Sandbox.Graphics.GUI;
using VRage.Game;
using VRage.Utils;
using VRageMath;

// Shared by the Protogen Systems plugins, like SecondScreenHub.cs: copy this file in unchanged (only the namespace line may differ).
namespace ProtogenHullView;

/// <summary>
/// The second screen's windows on a settings page: one key each, lit while it is on. A press switches it on or off (or
/// brings a hidden one back), the same as Displays in the layout editor.
/// </summary>
internal static class SecondScreenKeys
{
    private const float Row = 0.04f, Gap = 0.005f;

    /// <summary>How many columns this many windows take in this height: two, or three when two would be too long.</summary>
    private static int Columns(int count, float room) => (count + 1) / 2 * Row <= room ? 2 : 3;

    /// <summary>The height the keys take.</summary>
    public static float Height(int count, float room)
    {
        int c = Columns(count, room);
        return (count + c - 1) / c * Row;
    }

    /// <summary>
    /// Adds the keys: x the left edge, y the middle of the first row, w the width, bottom the lowest a key's middle may be.
    /// changed: after a press (make the page again), with a message or null. Returns the middle of the row after them.
    /// </summary>
    public static float Add(MyGuiControls controls, SecondScreenHub hub, float x, float y, float w, float bottom, Action<string> changed)
    {
        var all = hub.All();
        int cols = Columns(all.Count, bottom - y + Row);
        float kw = (w - Gap * (cols - 1)) / cols;
        for (int i = 0; i < all.Count; i++)
        {
            var m = all[i];
            string state = SecondScreenHub.StateOf(m), text = m.Name + (state == "off" || state == "shown" ? "" : ": " + state);
            int fits = (int)(kw / 0.0082f);
            string tip = m.Name + ": " + state + ".\n" + (state == "off" ? "Press to switch it on." : state == "hidden" ? "Press to show it again." : "Press to switch it off.") +
                (state == "waiting" ? "\nIt opens in a world, with a second monitor connected." : state == "auto" ? "\nIt comes up by itself when it has something to show." : "");
            controls.Add(new MyGuiControlButton(new Vector2(x + i % cols * (kw + Gap) + kw / 2, y + i / cols * Row),
                text: new StringBuilder(text.Length <= fits ? text : text.Substring(0, Math.Max(1, fits - 2)) + ".."), toolTip: tip, textScale: cols == 2 ? 0.7f : 0.62f,
                originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER,
                onButtonClick: _ => changed(SecondScreenHub.Toggle(m) ? null : "Switch " + m.Name + " in its own settings."))
                { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(kw, 0.035f), Checked = state != "off" });
        }
        return y + (all.Count + cols - 1) / cols * Row;
    }
}
