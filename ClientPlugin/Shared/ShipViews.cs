using System;
using System.Collections.Generic;
using System.Linq;

namespace ProtogenHullView;

/// <summary>One of the ship's six pictures, turned in quarter turns clockwise, as the Hull panel shows it.</summary>
public struct ShipView
{
    public ShipWireframe.Side Side;
    /// <summary>Quarter turns clockwise, 0..3.</summary>
    public int Rot;

    public ShipView(ShipWireframe.Side side, int rot)
    {
        // "plan" is the top view turned a quarter clockwise (nose right)
        if (side == ShipWireframe.Side.Plan) { side = ShipWireframe.Side.Top; rot++; }
        Side = side; Rot = ((rot % 4) + 4) % 4;
    }

    /// <summary>As written in the settings: "top", "top@90", "left@180".</summary>
    public string Key => ShipViews.Name(Side) + (Rot == 0 ? "" : "@" + Rot * 90);
    /// <summary>The label drawn over the picture.</summary>
    public string Label => ShipViews.Label(Side);
    public override string ToString() => Key;
}

/// <summary>
/// Which of the ship's pictures the Hull panel shows, and how each is turned: a comma list such as "top@90,left".
/// Names: top, bottom, front, back, left, right (also plan = top@90, side/profile = right). Angles: 0, 90, 180, 270
/// clockwise. One picture per side.
/// </summary>
public static class ShipViews
{
    /// <summary>A top-down scan of the ship only, nose right (fits the panel's width).</summary>
    public const string Default = "top@90";

    public static string Name(ShipWireframe.Side s)
    {
        switch (s)
        {
            case ShipWireframe.Side.Bottom: return "bottom";
            case ShipWireframe.Side.Front: return "front";
            case ShipWireframe.Side.Back: return "back";
            case ShipWireframe.Side.Left: return "left";
            case ShipWireframe.Side.Side: return "right";
            default: return "top";
        }
    }

    public static string Label(ShipWireframe.Side s)
    {
        switch (s)
        {
            case ShipWireframe.Side.Bottom: return "BOTTOM";
            case ShipWireframe.Side.Front: return "FRONT";
            case ShipWireframe.Side.Back: return "REAR";
            case ShipWireframe.Side.Left: return "PORT";
            case ShipWireframe.Side.Side: return "STARBOARD";
            default: return "TOP";
        }
    }

    /// <summary>What the editor calls each side.</summary>
    public static string Title(ShipWireframe.Side s)
    {
        switch (s)
        {
            case ShipWireframe.Side.Bottom: return "Bottom (from below)";
            case ShipWireframe.Side.Front: return "Front (from ahead)";
            case ShipWireframe.Side.Back: return "Rear (from behind)";
            case ShipWireframe.Side.Left: return "Port (from the left)";
            case ShipWireframe.Side.Side: return "Starboard (from the right)";
            default: return "Top (from above)";
        }
    }

    private static bool TrySide(string n, out ShipWireframe.Side s, out int extra)
    {
        extra = 0;
        switch (n.Trim().ToLowerInvariant())
        {
            case "top": case "above": s = ShipWireframe.Side.Top; return true;
            case "plan": s = ShipWireframe.Side.Top; extra = 1; return true;
            case "bottom": case "below": s = ShipWireframe.Side.Bottom; return true;
            case "front": case "bow": s = ShipWireframe.Side.Front; return true;
            case "back": case "rear": case "stern": s = ShipWireframe.Side.Back; return true;
            case "left": case "port": s = ShipWireframe.Side.Left; return true;
            case "right": case "side": case "profile": case "starboard": s = ShipWireframe.Side.Side; return true;
            default: s = ShipWireframe.Side.Top; return false;
        }
    }

    /// <summary>The list (never empty: the default when nothing in it is understood).</summary>
    public static List<ShipView> Parse(string s)
    {
        var list = new List<ShipView>();
        foreach (var part in (s ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var bits = part.Split('@');
            if (!TrySide(bits[0], out var side, out int extra)) continue;
            int deg = 0;
            if (bits.Length > 1) int.TryParse(bits[1].Trim(), out deg);
            var v = new ShipView(side, extra + (int)Math.Round(deg / 90.0));
            if (list.All(x => x.Side != v.Side)) list.Add(v);
        }
        if (list.Count == 0 && !string.Equals((s ?? "").Trim(), Default, StringComparison.OrdinalIgnoreCase)) return Parse(Default);
        return list;
    }

    public static string Format(IEnumerable<ShipView> views) => string.Join(",", views.Select(v => v.Key));

    public static string Normalize(string s) => Format(Parse(s));

    /// <summary>The list with one side switched on or off (at the turn it had, or none).</summary>
    public static string With(string s, ShipWireframe.Side side, bool on, int rot = 0)
    {
        var list = Parse(s);
        int i = list.FindIndex(v => v.Side == side);
        if (on && i < 0) list.Add(new ShipView(side, rot));
        if (!on && i >= 0) list.RemoveAt(i);
        // keep the editor's order
        list = list.OrderBy(v => Array.IndexOf(ShipWireframe.Six, v.Side)).ToList();
        return list.Count == 0 ? "" : Format(list);
    }

    /// <summary>The list with one side's turn set.</summary>
    public static string Turned(string s, ShipWireframe.Side side, int rot)
    {
        var list = Parse(s);
        for (int i = 0; i < list.Count; i++) if (list[i].Side == side) list[i] = new ShipView(side, rot);
        return Format(list);
    }

    /// <summary>The turn a side has in the list, else 0.</summary>
    public static int TurnOf(string s, ShipWireframe.Side side)
    {
        foreach (var v in Parse(s)) if (v.Side == side) return v.Rot;
        return 0;
    }

    public static bool Has(string s, ShipWireframe.Side side) => Parse(s).Any(v => v.Side == side);
}
