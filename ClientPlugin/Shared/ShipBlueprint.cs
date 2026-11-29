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

/// <summary>
/// Reads ships from your own files: a blueprint (Blueprints\local\...\bp.sbc) or a grid in one of your saves, and the block
/// definitions of the game and of the mods on this PC (for sizes and models). Used by the editor's Ship tab and the tests;
/// in game the plugin reads the ship you're flying directly.
/// </summary>
public static class ShipBlueprint
{
    public sealed class Def
    {
        public string Key = "";
        public int SX = 1, SY = 1, SZ = 1;
        public bool Large = true;
        public string Model;
        public bool Armor;
        public int Topology = -1;
        public string[] Plates;
    }

    public static string GameFolder()
    {
        foreach (var p in new[] { @"C:\Program Files (x86)\Steam\steamapps\common\SpaceEngineers", @"C:\Program Files\Steam\steamapps\common\SpaceEngineers",
                                  @"D:\SteamLibrary\steamapps\common\SpaceEngineers", @"E:\SteamLibrary\steamapps\common\SpaceEngineers" })
            if (Directory.Exists(Path.Combine(p, "Content"))) return p;
        return "";
    }

    public static string WorkshopFolder(string game)
    {
        if (game.Length == 0) return "";
        var w = Path.GetFullPath(Path.Combine(game, "..", "..", "workshop", "content", "244850"));
        return Directory.Exists(w) ? w : "";
    }

    public static string BlueprintsFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SpaceEngineers", "Blueprints", "local");

    /// <summary>Your local blueprints (folder name, bp.sbc path), newest first.</summary>
    public static List<(string Name, string File)> Blueprints()
    {
        var list = new List<(string, string, DateTime)>();
        try
        {
            foreach (var d in Directory.GetDirectories(BlueprintsFolder))
            {
                var f = Path.Combine(d, "bp.sbc");
                if (File.Exists(f)) list.Add((Path.GetFileName(d), f, File.GetLastWriteTime(f)));
            }
        }
        catch { }
        return list.OrderByDescending(x => x.Item3).Select(x => (x.Item1, x.Item2)).ToList();
    }

    private static Dictionary<string, Def> defs;
    private static readonly Regex DefRx = new Regex(@"<Definition\b[^>]*>(.*?)</Definition>", RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>Block definitions: the game's, then the mods' on top (SDX2's mods win over other mods).</summary>
    public static Dictionary<string, Def> Definitions(IEnumerable<string> preferredMods = null)
    {
        if (defs != null) return defs;
        var d = new Dictionary<string, Def>(StringComparer.OrdinalIgnoreCase);
        string game = GameFolder();
        if (game.Length > 0) Scan(Path.Combine(game, "Content"), d, true);
        string ws = WorkshopFolder(game);
        if (ws.Length > 0)
        {
            var pref = new HashSet<string>(preferredMods ?? SdxMods);
            var dirs = Directory.GetDirectories(ws);
            // other mods first, then the SDX2 server's, so theirs win
            foreach (var m in dirs.Where(x => !pref.Contains(Path.GetFileName(x)))) Scan(m, d, false);
            foreach (var m in dirs.Where(x => pref.Contains(Path.GetFileName(x)))) Scan(m, d, true);
        }
        return defs = d;
    }

    /// <summary>The SDX2 game sectors' block mods (see the SDX2 reference); their definitions win.</summary>
    public static readonly string[] SdxMods =
    {
        "2815514917", "3580645761", "3580535545", "3580647058", "3580646786", "1864380341", "3383813378", "1605982958", "2718175525",
        "3009541999", "2786027587", "2503712170", "2302105467", "1939935505", "2943729620", "1764651991", "1881158066", "2622154048",
        "3347016415", "2671376862", "2206564401", "3154371364", "3040438530", "2832248541", "3552595651",
    };

    private static void Scan(string root, Dictionary<string, Def> d, bool overwrite)
    {
        string data = Path.Combine(root, "Data");
        if (!Directory.Exists(data)) return;
        foreach (var f in Directory.EnumerateFiles(data, "*.sbc", SearchOption.AllDirectories))
        {
            string s;
            try { s = File.ReadAllText(f); } catch { continue; }
            if (s.IndexOf("<CubeSize>", StringComparison.Ordinal) < 0) continue;
            foreach (Match m in DefRx.Matches(s))
            {
                var t = m.Groups[1].Value;
                // from the definition's own <Id> (a blank <SubtypeId /> must not pick up a later SubtypeId in the block)
                int idEnd = t.IndexOf("</Id>", StringComparison.Ordinal);
                string idPart = idEnd > 0 ? t.Substring(0, idEnd) : t;
                string type = Tag(idPart, "TypeId"), sub = Tag(idPart, "SubtypeId") ?? "";
                if (type == null)
                {
                    var id = Regex.Match(t, @"<Id\s+Type=""([^""]*)""\s+Subtype=""([^""]*)""");
                    if (!id.Success) continue;
                    type = id.Groups[1].Value; sub = id.Groups[2].Value;
                }
                type = type.Replace("MyObjectBuilder_", "");
                var key = type + "/" + sub;
                if (!overwrite && d.ContainsKey(key)) continue;
                var def = new Def { Key = key, Large = !(Tag(t, "CubeSize") ?? "Large").Equals("Small", StringComparison.OrdinalIgnoreCase) };
                var z = Regex.Match(t, @"<Size\s+x=""(\d+)""\s+y=""(\d+)""\s+z=""(\d+)""");
                if (z.Success) { def.SX = int.Parse(z.Groups[1].Value); def.SY = int.Parse(z.Groups[2].Value); def.SZ = int.Parse(z.Groups[3].Value); }
                var model = Tag(t, "Model");
                if (!string.IsNullOrEmpty(model)) def.Model = Resolve(root, model);
                def.Armor = t.Contains("<CubeDefinition>");
                if (def.Armor)
                {
                    def.Topology = ArmorTiles.Topology(Tag(t, "CubeTopology"));
                    def.Plates = Regex.Matches(t, @"<Side\b[^>]*\bModel=""([^""]+)""").Cast<Match>()
                        .Select(x => Resolve(root, x.Groups[1].Value)).ToArray();
                }
                d[key] = def;
            }
        }
    }

    /// <summary>A model path from a definition: in its mod, else in the game's Content folder.</summary>
    private static string Resolve(string root, string model)
    {
        var full = Path.Combine(root, model.Replace('/', System.IO.Path.DirectorySeparatorChar));
        if (!File.Exists(full) && GameFolder() is string g && g.Length > 0) full = Path.Combine(g, "Content", model.Replace('/', System.IO.Path.DirectorySeparatorChar));
        return full;
    }

    private static string Tag(string t, string name)
    {
        int i = t.IndexOf("<" + name + ">", StringComparison.Ordinal);
        if (i < 0) return null;
        i += name.Length + 2;
        int e = t.IndexOf("</" + name + ">", i, StringComparison.Ordinal);
        return e < 0 ? null : t.Substring(i, e - i).Trim();
    }

    private static readonly Dictionary<string, int[]> Dirs = new Dictionary<string, int[]>
    {
        ["Forward"] = new[] { 0, 0, -1 }, ["Backward"] = new[] { 0, 0, 1 }, ["Up"] = new[] { 0, 1, 0 },
        ["Down"] = new[] { 0, -1, 0 }, ["Left"] = new[] { -1, 0, 0 }, ["Right"] = new[] { 1, 0, 0 },
    };

    private static readonly Regex GridRx = new Regex(@"<(?:CubeGrid|MyObjectBuilder_CubeGrid)\b[^>]*>(.*?)</(?:CubeGrid|MyObjectBuilder_CubeGrid)>", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex BlockRx = new Regex(@"<MyObjectBuilder_CubeBlock xsi:type=""MyObjectBuilder_(\w+)"">(.*?)</MyObjectBuilder_CubeBlock>", RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>A ship from a blueprint or save text: its biggest grid (sub-grids on rotors and pistons are left out).</summary>
    public static (string Name, List<ShipPart> Parts, HullAxes Axes) Read(string xml, string gridName = null)
    {
        var defs = Definitions();
        xml = StripProjections(xml);
        List<ShipPart> best = null; string bestName = ""; HullAxes bestAxes = null;
        foreach (Match g in GridRx.Matches(xml))
        {
            var t = g.Groups[1].Value;
            string name = Tag(t, "DisplayName") ?? "";
            if (gridName != null && name != gridName) continue;
            bool large = (Tag(t, "GridSizeEnum") ?? "Large") == "Large";
            var parts = new List<ShipPart>();
            HullAxes axes = null; bool main = false;
            var seen = new Dictionary<string, int>();
            foreach (Match b in BlockRx.Matches(t))
            {
                string type = b.Groups[1].Value, body = b.Groups[2].Value;
                string sub = Tag(body, "SubtypeName") ?? "";
                var mn = Regex.Match(body, @"<Min x=""(-?\d+)"" y=""(-?\d+)"" z=""(-?\d+)""");
                int x0 = mn.Success ? int.Parse(mn.Groups[1].Value) : 0, y0 = mn.Success ? int.Parse(mn.Groups[2].Value) : 0, z0 = mn.Success ? int.Parse(mn.Groups[3].Value) : 0;
                var o = Regex.Match(body, @"<BlockOrientation Forward=""(\w+)"" Up=""(\w+)""");
                var fw = o.Success && Dirs.TryGetValue(o.Groups[1].Value, out var f1) ? f1 : Dirs["Forward"];
                var up = o.Success && Dirs.TryGetValue(o.Groups[2].Value, out var u1) ? u1 : Dirs["Up"];
                defs.TryGetValue(type + "/" + sub, out var def);
                int sx = def?.SX ?? 1, sy = def?.SY ?? 1, sz = def?.SZ ?? 1;
                var rt = Cross(fw, up);
                int ex = Math.Abs(rt[0]) * sx + Math.Abs(up[0]) * sy + Math.Abs(fw[0]) * sz;
                int ey = Math.Abs(rt[1]) * sx + Math.Abs(up[1]) * sy + Math.Abs(fw[1]) * sz;
                int ez = Math.Abs(rt[2]) * sx + Math.Abs(up[2]) * sy + Math.Abs(fw[2]) * sz;
                string key = x0 + "," + y0 + "," + z0;
                seen.TryGetValue(key, out int n); seen[key] = ++n; if (n > 1) key += "#" + n;
                bool armor = def?.Armor ?? (type == "CubeBlock" && sub.IndexOf("Armor", StringComparison.OrdinalIgnoreCase) >= 0);
                bool terminal = !(type == "CubeBlock" || type == "Conveyor");
                var hb = new HullBlock
                {
                    Key = key, Name = type + "/" + sub, X0 = x0, Y0 = y0, Z0 = z0, X1 = x0 + ex - 1, Y1 = y0 + ey - 1, Z1 = z0 + ez - 1,
                    Kind = armor ? HullKind.Armor : HullTracker.KindOf("MyObjectBuilder_" + type, sub, terminal),
                };
                if (!armor && !terminal) hb.Kind = HullKind.Other;
                parts.Add(new ShipPart { Box = hb, Fwd = fw, Up = up, Model = armor ? null : def?.Model, Armor = armor,
                    Topology = armor ? def?.Topology ?? -1 : -1, Plates = armor ? def?.Plates : null, CellM = large ? 2.5f : 0.5f,
                    Type = "MyObjectBuilder_" + type + "/" + sub });

                // the ship's front: the main cockpit, else the first cockpit or remote
                if ((type == "Cockpit" || type == "RemoteControl") && (axes == null || !main && body.Contains("<IsMainCockpit>true")))
                {
                    axes = HullAxes.From(fw, up);
                    main = body.Contains("<IsMainCockpit>true");
                }
            }
            HullTracker.SplitThrusters(parts);
            if (best == null || parts.Count > best.Count) { best = parts; bestName = name; bestAxes = axes ?? new HullAxes(); }
        }
        return (bestName, best ?? new List<ShipPart>(), bestAxes ?? new HullAxes());
    }

    /// <summary>Takes out projectors' stored blueprints (they can nest), so only the ship's own blocks are left.</summary>
    public static string StripProjections(string xml)
    {
        const string open = "<ProjectedGrids>", close = "</ProjectedGrids>";
        var sb = new System.Text.StringBuilder(xml.Length);
        int at = 0;
        while (true)
        {
            int i = xml.IndexOf(open, at, StringComparison.Ordinal);
            if (i < 0) break;
            sb.Append(xml, at, i - at);
            int depth = 0, j = i;
            while (j >= 0)
            {
                int o = xml.IndexOf(open, j, StringComparison.Ordinal), c = xml.IndexOf(close, j, StringComparison.Ordinal);
                if (c < 0) { j = xml.Length; break; }
                if (o >= 0 && o < c) { depth++; j = o + open.Length; }
                else { depth--; j = c + close.Length; if (depth == 0) break; }
            }
            at = Math.Min(j, xml.Length);
        }
        sb.Append(xml, at, xml.Length - at);
        return sb.ToString();
    }

    public static (string Name, List<ShipPart> Parts, HullAxes Axes) ReadFile(string path, string gridName = null) => Read(File.ReadAllText(path), gridName);

    /// <summary>Just the grid called gridName from a big save file (cuts it out first, so the rest isn't searched).</summary>
    public static string GridFromSave(string sbs, string gridName)
    {
        int k = sbs.IndexOf("<DisplayName>" + gridName + "</DisplayName>", StringComparison.Ordinal);
        if (k < 0) return "";
        int g = sbs.LastIndexOf("<MyObjectBuilder_EntityBase xsi:type=\"MyObjectBuilder_CubeGrid\"", k, StringComparison.Ordinal);
        int e = sbs.IndexOf("\n    </MyObjectBuilder_EntityBase>", k, StringComparison.Ordinal);   // the grid's own end (top level)
        if (g < 0 || e < 0) return "";
        // shape it like a blueprint grid for Read
        return "<CubeGrid>" + sbs.Substring(g, e - g) + "</CubeGrid>";
    }

    public static int[] Cross(int[] a, int[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
}
