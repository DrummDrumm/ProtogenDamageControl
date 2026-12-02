using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ProtogenHullView;

/// <summary>One block of a ship for the wireframe: its cells, which way it faces, and its model (null for armour).</summary>
public sealed class ShipPart
{
    public HullBlock Box = new HullBlock();
    /// <summary>The block's forward and up, as grid directions.</summary>
    public int[] Fwd = { 0, 0, -1 }, Up = { 0, 1, 0 };
    /// <summary>The block's .mwm model (full path), or null: armour, or a block whose model isn't on this PC.</summary>
    public string Model;
    /// <summary>Armour (drawn from its side plates, as the game builds it).</summary>
    public bool Armor;
    /// <summary>Armour: its shape (MyCubeTopology number, -1 if unknown) and its side plate models (full paths), in the
    /// order of the shape's tiles (ArmorTiles).</summary>
    public int Topology = -1;
    public string[] Plates;
    /// <summary>Metres per grid cell: 2.5 large grid, 0.5 small grid.</summary>
    public float CellM = 2.5f;
    /// <summary>The block's type and subtype ("MyObjectBuilder_RadioAntenna/LargeBlockRadioAntenna"), for picking out kinds.</summary>
    public string Type = "";
}

/// <summary>Grid direction maths shared by the pictures. The readers of blueprint and game files are in Tools\Shared: only the
/// test tools use them; in game the plugin reads the ship you're flying directly.</summary>
public static partial class ShipBlueprint
{
    public static int[] Cross(int[] a, int[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
}
