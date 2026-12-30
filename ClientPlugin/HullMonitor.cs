using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.World;
using Sandbox.Definitions;
using VRage.FileSystem;
using VRageMath;

namespace ProtogenHullView;

/// <summary>
/// Damage Control's damage view, read on your PC: the grid you fly is already on your PC with every block's integrity,
/// so nothing runs on the server and no script is needed. Re-reads the grid when a block is added, removed or damaged
/// (at most once a second) and every 10 s regardless. The two panels go in as a local feed called HULL, so they draw,
/// move, hide and appear in the LCD Script list like any script's panels.
/// Baselines (the blocks the ship should have, so lost ones show) are kept in Storage\ProtogenHullView\Hull.
/// </summary>
internal static class HullMonitor
{
    private const double MinGap = 1, MaxGap = 10, SaveGap = 15;

    private sealed class Ship
    {
        public FeedData LcdData;
        /// <summary>The second screen's own panels, when it doesn't show the HUD's; made anew with <see cref="Data"/>.</summary>
        public FeedData ScreenData;
        public int LcdVersion, LcdTheme, LcdIdentity;
        /// <summary>Sides LCD screens asked for (by ShipView key), with when they last asked.</summary>
        public readonly Dictionary<string, double> LcdSides = new Dictionary<string, double>();
        /// <summary>The Hull panel's pictures cut down to one list of sides (the HUD's, each LCD's), for this Schematic.Stamp.</summary>
        public readonly Dictionary<string, ShipSchematic> Subsets = new Dictionary<string, ShipSchematic>();
        public int SubsetStamp;
        public MyCubeGrid Grid;
        public readonly HullTracker Tracker = new HullTracker();
        public bool Dirty = true;
        public double NextRead, NextSave, LastHit = double.MinValue;
        public HullAxes Axes = new HullAxes();
        public FeedData Data;
        public int DataVersion = -1, ThemeVersion = -1, IdentityStamp = -1;
        public Action<MySlimBlock> OnBlock, OnShape, OnAdded, OnRemoved;
        /// <summary>The last reading's blocks, by the game's block, kept while no block is added or removed: a reading
        /// after damage or welding then only updates their integrity (<see cref="Refresh"/>).</summary>
        public readonly Dictionary<MySlimBlock, HullBlock> Known = new Dictionary<MySlimBlock, HullBlock>();
        /// <summary>Each kept block's part (what the pictures are drawn from), beside <see cref="Known"/>.</summary>
        public readonly Dictionary<MySlimBlock, ShipPart> KnownParts = new Dictionary<MySlimBlock, ShipPart>();
        public List<HullBlock> Blocks;
        public bool Reshaped = true;
        /// <summary>Blocks added or removed since the last reading (the game's events can come from any thread: locked).
        /// The reading takes just these in or out (<see cref="Apply"/>); too many, or a kind the whole ship is
        /// judged by, and every block is read anew.</summary>
        public readonly List<(MySlimBlock Block, bool Added)> Changes = new List<(MySlimBlock, bool)>();
        /// <summary>When a block was last added or removed (the pictures wait for the ship to stop changing), and
        /// when the wait began.</summary>
        public double LastReshape = double.MinValue, ReshapeSince = double.MinValue;
        /// <summary>The pictures' shape has been worked out once.</summary>
        public bool Shaped;
        /// <summary>Nothing shows the ship's picture (Log only, no LCD asking): the pictures aren't drawn.</summary>
        public bool Idle;
        /// <summary>When an LCD or Virtual Displays app last asked for this ship's pictures.</summary>
        public double PicturesAsked = double.MinValue;
        public string CoreClass = "";
        // the wireframe pictures (made on a background thread when the ship's shape changes)
        public int Shape;
        /// <summary>The look the shape was last worked out for (a new look is taken up at once).</summary>
        public string ShapeLook;
        public double NextPicture;
        public System.Threading.Tasks.Task<Made> Build;
        /// <summary>The 3D line art being drawn, the shape it was last started for, and the finished pictures with their shape.</summary>
        public System.Threading.Tasks.Task<List<(ShipWireframe.Picture Pic, string Image)>> TurnBuild;
        public int? TurnShape;
        /// <summary>The other looks being drawn and saved ahead of need, and the shape that was last done for.</summary>
        public System.Threading.Tasks.Task Ahead;
        public int? AheadShape;
        public List<ShipSchematic.View> Frames;
        public int FramesShape;
        /// <summary>The snapshot (the held angle drawn large): being drawn, the one last started, the finished one and what it is of.</summary>
        public System.Threading.Tasks.Task<(ShipWireframe.Picture Pic, string Image)> StillBuild;
        public int? StillKey, StillDone;
        /// <summary>The angle, axis and tilt of the snapshot being drawn and of the finished one (whatever the look).</summary>
        public int StillKeyAt, StillDoneAt = -1;
        /// <summary>The turning pictures wanted now (a drawing for anything else is given up).</summary>
        public int TurnWant;
        /// <summary>Handed over by the drawing threads part way: the turning pictures drawn so far (every fourth angle,
        /// then every second), and the snapshot drawn small before the large one is ready.</summary>
        public volatile TurnPart TurnSoFar;
        public volatile StillPart StillQuick;
        public ShipSchematic.View Still;
        /// <summary>The four static views' own snapshots, for the LCD and virtual screen View 1-4 apps (<see cref="ViewStill"/>).</summary>
        public readonly ShipSchematic.View[] Views = new ShipSchematic.View[4];
        public readonly int[] ViewKeys = new int[4], ViewMarks = new int[4];
        public readonly System.Threading.Tasks.Task<(ShipWireframe.Picture Pic, string Image)>[] ViewBuilds = new System.Threading.Tasks.Task<(ShipWireframe.Picture Pic, string Image)>[4];
        /// <summary>The snapshot wanted now, and since when (it is drawn once the angle has stayed put a moment).</summary>
        public int StillWant; public double StillSince;
        /// <summary>The HullPictures setting the pictures were made for.</summary>
        public string Wanted = "";
        public ShipWireframe.Picture Plan, Profile;
        public ShipSchematic Schematic;
        public List<ShipPart> Parts = new List<ShipPart>();
    }

    /// <summary>A finished set: the seven drawn pictures (Plan, Side, Top, Bottom, Left, Front, Back; pixels dropped) and the Hull panel's pictures.</summary>
    private sealed class Made
    {
        public ShipWireframe.Picture[] Pics;
        public readonly List<(ShipView View, ShipWireframe.Picture Drawn, string Image)> Views = new List<(ShipView, ShipWireframe.Picture, string)>();
    }

    private static readonly ShipWireframe.Side[] Drawn =
    {
        ShipWireframe.Side.Plan, ShipWireframe.Side.Side, ShipWireframe.Side.Top, ShipWireframe.Side.Bottom,
        ShipWireframe.Side.Left, ShipWireframe.Side.Front, ShipWireframe.Side.Back
    };

    /// <summary>Seconds between redrawing the pictures while the ship is being built or broken up.</summary>
    private const double PictureGap = 10;
    /// <summary>The pictures are drawn again once no block has been added or removed for this long (a ship coming
    /// apart under fire isn't drawn anew, 48 angles and all, every few seconds: the marks show what is lost
    /// meanwhile), or after PictureMaxWait of unbroken change.</summary>
    private const double PictureQuiet = 15, PictureMaxWait = 120;
    /// <summary>The other looks aren't drawn ahead until the ship has been left alone this long.</summary>
    private const double AheadQuiet = 60;
    /// <summary>More blocks than this added or removed between two readings: every block is read anew.</summary>
    private const int MaxChanges = 512;

    private static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    /// <summary>Seconds since the plugin loaded (the panel's own clock: spin, refresh gaps, time since a hit).</summary>
    public static double Now => clock.Elapsed.TotalSeconds;

    private static readonly Dictionary<long, Ship> ships = new Dictionary<long, Ship>();

    private sealed class TurnPart { public int Key; public List<(ShipWireframe.Picture Pic, string Image)> Made; }
    private sealed class StillPart { public int Key; public ShipWireframe.Picture Pic; public string Image; }

    /// <summary>True while the pictures on show are being drawn (not the looks saved ahead).</summary>
    public static bool Drawing
    {
        get
        {
            try
            {
                foreach (var s in ships.Values)
                    if (!s.Idle && (s.TurnBuild != null || s.StillBuild != null || (s.Schematic != null && s.Parts.Count > 0 && s.StillKey != s.StillWant))) return true;
            }
            catch { }
            return false;
        }
    }

    public static string Folder => Path.Combine(HullConfig.Folder, "Hull");

    /// <summary>The HULL feed for this grid, refreshed if due; null when the damage view is off.</summary>
    public static FeedData Feed(MyCubeGrid grid)
    {
        if (grid == null || grid.Closed || !HullConfig.Current.Enabled) return null;
        try
        {
            var s = Get(grid);
            double now = Now;
            var ctrl = MySession.Static?.ControlledEntity as MyShipController;
            if (ctrl != null && ctrl.CubeGrid == grid)
            {
                var axes = HullAxes.From(V(Base6Directions.GetIntVector(ctrl.Orientation.Forward)), V(Base6Directions.GetIntVector(ctrl.Orientation.Up)));
                if (axes.Stamp != s.Axes.Stamp) { s.Axes = axes; s.Dirty = true; }
            }
            if (now >= s.NextRead && (s.Dirty || now >= s.NextRead + MaxGap - MinGap))
            {
                s.NextRead = now + MinGap;
                s.Dirty = false;
                Read(s);
            }
            if (s.Tracker.Baseline?.Changed == true && now >= s.NextSave) { s.NextSave = now + SaveGap; Save(s); }
            s.Tracker.View.Yaw = HullConfig.Current.Spin ? HullRenderer.SpinYaw(now) : HullConfig.Current.Yaw;
            HullRenderer.Turn3D = true;
            HullRenderer.Spinning = HullConfig.Current.Spin;
            HullRenderer.StillYaw = HullConfig.Current.Yaw;
            HullRenderer.ShipColor = HullConfig.Current.ShipColor;
            ShipWireframe.Compress = HullConfig.Current.CompressPictures;
            HullRenderer.TurnYaw = s.Tracker.View.Yaw;
            HullRenderer.StyleName = HullConfig.Current.Style;
            HullRenderer.OutlineLook = false;      // the outline look was removed
            HullRenderer.ShowCallouts = HullConfig.Current.Labels;
            HullRenderer.ShowFaultLabels = HullConfig.Current.DamageLabels;
            PanelRenderer.StatusStyle = HullConfig.Current.StatusStyle;
            HullRenderer.Pattern = HullConfig.Current.PanelBackground; HullRenderer.PatternStrength = HullConfig.Current.PanelBackgroundStrength; HullRenderer.InfoPattern = HullConfig.Current.InfoBackground; HullRenderer.InfoPatternStrength = HullConfig.Current.InfoBackgroundStrength;
            ShipWireframe.OutlineDrives = false;
            if (Pictures(s, now)) s.Data = null;
            s.Idle = !PicturesShown(s, now);
            if (s.Idle) StopPictures(s);
            else
            {
                if (Turning(s, now)) s.Data = null;
                DrawAhead(s);
            }
            ShipSchematic.Current = s.Schematic;
            if (s.Data == null || s.DataVersion != s.Tracker.Version || s.ThemeVersion != HullConfig.Version || s.IdentityStamp != ShipIdentity.Stamp)
            {
                s.IdentityStamp = ShipIdentity.Stamp;
                var hs = HullConfig.Current;
                s.Data = s.Tracker.Feed(HullConfig.Theme, hs.Combined, hs.Minimal, hs.DamageLines, hs.LogLines, hs.StatusBoard, hs.ShipOnly, hs.LogOnly, hs.BoardDetail);
                s.ScreenData = null;
                s.DataVersion = s.Tracker.Version;
                s.ThemeVersion = HullConfig.Version;
            }
            return s.Data;
        }
        catch (Exception e) { Plugin.Log.Throttled("Hull view failed: " + e); return null; }
    }

    /// <summary>
    /// The feed for the second screen: the HUD's, or with the screen's own layout and status board when those are set
    /// (2nd Screen tab). Refreshed with the HUD's; null when Damage Control is off.
    /// </summary>
    public static FeedData ScreenFeed(MyCubeGrid grid)
    {
        var data = Feed(grid);
        var hs = HullConfig.Current;
        if (data == null || hs.ScreenAsHud) return data;
        try
        {
            var s = Get(grid);
            if (s.ScreenData == null)
            {
                int layout = hs.ScreenLayout;
                s.ScreenData = s.Tracker.Feed(HullConfig.Theme, layout == 1 || layout == 2, layout == 2, hs.DamageLines, hs.LogLines, hs.ScreenBoard, layout == 3, layout == 4, hs.BoardDetail);
            }
            return s.ScreenData;
        }
        catch (Exception e) { Plugin.Log.Throttled("Second screen feed failed: " + e); return data; }
    }

    /// <summary>
    /// The feed for LCD apps: the hull picture and the damage log as two panels (whatever the HUD shows), refreshed
    /// with the HUD's. Null when Damage Control is off. picture: the screen shows the ship's picture (the damage log
    /// apps don't, so they don't keep the pictures drawn while the HUD is on Log only).
    /// </summary>
    public static FeedData LcdFeed(MyCubeGrid grid, string sides, out ShipSchematic schematic, bool picture = true)
    {
        schematic = null;
        if (grid == null || grid.Closed || !HullConfig.Current.Enabled) return null;
        if (picture) Get(grid).PicturesAsked = Now;      // a screen shows the picture: keep drawing it
        if (Feed(grid) == null) return null;
        var s = Get(grid);
        schematic = s.Schematic;      // every screen shows the 3D picture (the snapshot)
        if (s.LcdData == null || s.LcdVersion != s.Tracker.Version || s.LcdTheme != HullConfig.Version || s.LcdIdentity != ShipIdentity.Stamp)
        {
            s.LcdData = s.Tracker.Feed(HullConfig.Theme, false, false, HullTracker.WorstShow, HullTracker.LogShow, HullConfig.Current.StatusBoard == "off" ? "off" : "panel");
            s.LcdVersion = s.Tracker.Version;
            s.LcdTheme = HullConfig.Version;
            s.LcdIdentity = ShipIdentity.Stamp;
        }
        return s.LcdData;
    }

    /// <summary>
    /// Whether anything shows the ship's picture: the HUD in any layout but Log only, the second screen in its layout,
    /// or an LCD or Virtual Displays app that asked in the last minute. When nothing does, the 3D pictures, the snapshot
    /// and the looks saved ahead aren't drawn at all (issue #1); the damage reading, the log and the board go on.
    /// </summary>
    private static bool PicturesShown(Ship s, double now)
    {
        var c = HullConfig.Current;
        if (!c.LogOnly && !SecondScreen.HidesHud) return true;
        if (SecondScreen.IsOpen && c.ScreenLayout != 4) return true;
        return now - s.PicturesAsked < LcdSideKeep;
    }

    /// <summary>
    /// Nothing shows the pictures: the turning set being drawn is called off, and finished drawings are let go (drawn
    /// again for the ship as it is then, once something shows them).
    /// </summary>
    private static void StopPictures(Ship s)
    {
        s.TurnWant = -1;      // MakeTurn gives up at its next angle
        if (s.TurnBuild != null && s.TurnBuild.IsCompleted) { s.TurnBuild = null; s.TurnShape = null; }
        s.TurnSoFar = null;
        if (s.StillBuild != null && s.StillBuild.IsCompleted) { s.StillBuild = null; s.StillKey = -1; }
        s.StillQuick = null;
        if (s.Ahead != null && s.Ahead.IsCompleted) s.Ahead = null;
    }

    /// <summary>Seconds an LCD's side stays drawn after the screen last asked for it.</summary>
    private const double LcdSideKeep = 60;

    /// <summary>The sides the HUD panel shows (the Pictures setting).</summary>
    private static string HudSides() => ShipViews.Normalize(HullConfig.Current.Pictures ?? ShipViews.Default);

    /// <summary>The sides to draw: the HUD's, then any an LCD asked for in the last minute (a side may be there at two turns).</summary>
    private static string AllSides(Ship s, double now)
    {
        var list = ShipViews.Parse(HudSides());
        foreach (var k in s.LcdSides.Where(e => now - e.Value > LcdSideKeep).Select(e => e.Key).ToList()) s.LcdSides.Remove(k);
        foreach (var k in s.LcdSides.Keys.OrderBy(k => k, StringComparer.Ordinal))
            foreach (var v in ShipViews.Parse(k))
                if (list.All(x => x.Key != v.Key)) list.Add(v);
        return ShipViews.Format(list);
    }

    /// <summary>The ship's pictures with only the given sides (in that order), sharing the full set's views and faults.</summary>
    private static ShipSchematic Subset(Ship s, string sides, bool frames = false)
    {
        var full = s.Schematic;
        if (full == null) return null;
        if (s.SubsetStamp != full.Stamp) { s.Subsets.Clear(); s.SubsetStamp = full.Stamp; }
        string cacheKey = frames ? sides + "|3d" : sides;
        if (s.Subsets.TryGetValue(cacheKey, out var sub)) return sub;
        sub = new ShipSchematic
        {
            Plan = full.Plan, PlanAspect = full.PlanAspect, Profile = full.Profile, ProfileAspect = full.ProfileAspect,
            Top = full.Top, TopAspect = full.TopAspect, CoreClass = full.CoreClass,
        };
        sub.PlanMarks.AddRange(full.PlanMarks);
        sub.ProfileMarks.AddRange(full.ProfileMarks);
        foreach (var v in ShipViews.Parse(sides))
        {
            var view = full.Views.FirstOrDefault(x => x.Of.Key == v.Key);
            if (view != null) sub.Views.Add(view);
        }
        // the 3D pictures only on the HUD (an LCD keeps its flat sides)
        if (frames) sub.Frames = full.Frames;
        unchecked { sub.Stamp = full.Stamp * 31 + cacheKey.GetHashCode(); }
        if (s.Subsets.Count > 32) s.Subsets.Clear();
        s.Subsets[cacheKey] = sub;
        return sub;
    }

    private static int[] V(Vector3I v) => new[] { v.X, v.Y, v.Z };

    private static Ship Get(MyCubeGrid grid)
    {
        if (ships.TryGetValue(grid.EntityId, out var s) && s.Grid == grid) return s;
        s = new Ship { Grid = grid };
        s.OnBlock = _ => s.Dirty = true;
        s.OnShape = _ => { s.Dirty = true; s.Reshaped = true; };
        s.OnAdded = b => Changed(s, b, true);
        s.OnRemoved = b => Changed(s, b, false);
        grid.OnBlockAdded += s.OnAdded;
        grid.OnBlockRemoved += s.OnRemoved;
        grid.OnBlockIntegrityChanged += s.OnBlock;
        ships[grid.EntityId] = s;
        return s;
    }

    private static readonly Dictionary<MyCubeBlockDefinition, string> icons = new Dictionary<MyCubeBlockDefinition, string>();

    /// <summary>A block's build-menu picture, as an image name the resolver understands; blank when it has none.</summary>
    private static string IconOf(MyCubeBlockDefinition def)
    {
        if (def == null) return "";
        if (icons.TryGetValue(def, out var name)) return name;
        name = "";
        try { if (def.Icons != null && def.Icons.Length > 0 && !string.IsNullOrEmpty(def.Icons[0])) name = "Block:" + def.Icons[0]; } catch { }
        icons[def] = name;
        return name;
    }

    /// <summary>What every block of one kind reads as: worked out once per definition (the model path looks on the disk).</summary>
    private sealed class DefInfo
    {
        public string TypeId, Subtype, Type = "", Name = "Block", Icon = "", Model;
        public bool Armor;
        public int Topology = -1;
        public string[] Plates;
        /// <summary>What a terminal block of this kind counts as (before the ship's thrusters are split into drives and RCS).</summary>
        public HullKind Kind = HullKind.Other;
        /// <summary>The whole ship is judged by blocks of this kind (thrusters: drives against RCS; the ship core: its
        /// class), so one added or removed means every block is read anew.</summary>
        public bool Whole;
        /// <summary>One of the SDX2 server's own blocks (a ship with any has a ship class, core or not).</summary>
        public bool Sdx;
    }

    private static readonly Dictionary<MyCubeBlockDefinition, DefInfo> defs = new Dictionary<MyCubeBlockDefinition, DefInfo>();
    private static readonly DefInfo noDef = new DefInfo();

    private static DefInfo InfoOf(MyCubeBlockDefinition def)
    {
        if (def == null) return noDef;
        if (defs.TryGetValue(def, out var d)) return d;
        bool armor = def.CubeDefinition != null;
        d = new DefInfo
        {
            TypeId = def.Id.TypeId.ToString(), Subtype = def.Id.SubtypeName,
            Type = def.Id.TypeId + "/" + def.Id.SubtypeName,
            Name = def.DisplayNameText ?? "Block",
            Icon = IconOf(def),
            Armor = armor,
            Model = armor ? null : ModelPath(def),
            Topology = armor ? (int)def.CubeDefinition.CubeTopology : -1,
            Plates = PlatesOf(def),
        };
        d.Kind = HullTracker.KindOf(d.TypeId, d.Subtype, true);
        d.Sdx = (d.Subtype ?? "").StartsWith("sdx_", StringComparison.OrdinalIgnoreCase);
        d.Whole = d.Kind == HullKind.Drive || d.Kind == HullKind.Rcs || (d.Subtype ?? "").StartsWith("sdx_shipcore", StringComparison.OrdinalIgnoreCase);
        defs[def] = d;
        return d;
    }

    /// <summary>The six grid directions as {x, y, z}, shared by every part (nothing writes to them).</summary>
    private static readonly int[][] dirs = MakeDirs();

    private static int[][] MakeDirs()
    {
        var d = new int[6][];
        for (int i = 0; i < 6; i++) d[i] = V(Base6Directions.GetIntVector((Base6Directions.Direction)i));
        return d;
    }

    private static bool Same(System.Text.StringBuilder a, string b)
    {
        if (b == null || a.Length != b.Length) return false;
        for (int i = 0; i < b.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    /// <summary>Takes the block's integrity, working state and name. True when its name changed.</summary>
    private static bool State(MySlimBlock b, HullBlock h, DefInfo d)
    {
        var fat = b.FatBlock;
        h.Integrity = b.MaxIntegrity > 0 ? b.Integrity / b.MaxIntegrity : 1f;
        h.Offline = fat != null && !fat.IsFunctional;
        var custom = (fat as MyTerminalBlock)?.CustomName;
        if (custom != null && custom.Length > 0)
        {
            if (Same(custom, h.Name)) return false;
            h.Name = custom.ToString();
            return true;
        }
        string name = (d ?? InfoOf(b.BlockDefinition)).Name;
        if (name == h.Name) return false;
        h.Name = name;
        return true;
    }

    /// <summary>
    /// A reading with no block added or removed since the last (damage, welding, a rename): the blocks kept from it
    /// take their integrity, working state and name, and nothing else is made anew. False when the grid's blocks
    /// aren't the ones kept after all; a full reading follows.
    /// </summary>
    private static bool Refresh(Ship s)
    {
        var set = s.Grid.GetBlocks();
        if (set.Count != s.Known.Count) return false;
        bool shown = false;
        foreach (var b in set)
        {
            if (!s.Known.TryGetValue(b, out var h)) return false;
            int was = (int)(h.Integrity * 100);
            if (State(b, h, null)) { s.Tracker.Renamed(h.Key, h.Name); shown = true; }
            else if (h.IsSystem && (int)(h.Integrity * 100) != was) shown = true;
        }
        // a new name or percentage shows at once: the panels are only made anew for a change of state otherwise
        if (shown) { s.Data = null; s.LcdData = null; }
        return true;
    }

    /// <summary>A block was added or removed: noted for the next reading.</summary>
    private static void Changed(Ship s, MySlimBlock b, bool added)
    {
        lock (s.Changes)
        {
            if (b == null || s.Changes.Count >= MaxChanges) s.Reshaped = true;      // too many to follow one by one
            else s.Changes.Add((b, added));
        }
        s.LastReshape = Now;
        s.Dirty = true;
    }

    /// <summary>One block as the panels and the pictures know it.</summary>
    private static HullBlock Make(Ship s, MySlimBlock b, DefInfo d, out ShipPart part)
    {
        var h = new HullBlock
        {
            Key = b.Min.X + "," + b.Min.Y + "," + b.Min.Z,
            Kind = b.FatBlock is MyTerminalBlock ? d.Kind : HullKind.Armor,
            X0 = b.Min.X, Y0 = b.Min.Y, Z0 = b.Min.Z, X1 = b.Max.X, Y1 = b.Max.Y, Z1 = b.Max.Z,
            Icon = d.Icon
        };
        State(b, h, d);
        part = new ShipPart
        {
            Box = h,
            Fwd = dirs[(int)b.Orientation.Forward],
            Up = dirs[(int)b.Orientation.Up],
            Armor = d.Armor,
            Model = d.Model,
            Topology = d.Topology,
            Plates = d.Plates,
            Type = d.Type,
            CellM = s.Grid.GridSize,
        };
        return h;
    }

    /// <summary>
    /// Takes the blocks added and removed since the last reading in and out of the ones kept, so a ship losing blocks
    /// isn't read whole each time. The lists are made anew (a drawing in the background may hold the old ones); the
    /// blocks in them are kept. False when it can't be done this way (a thruster or a ship core among them, or the
    /// result doesn't match the grid); a full reading follows.
    /// </summary>
    private static bool Apply(Ship s)
    {
        (MySlimBlock Block, bool Added)[] changes;
        lock (s.Changes)
        {
            if (s.Changes.Count == 0) return true;
            changes = s.Changes.ToArray();
            s.Changes.Clear();
        }
        foreach (var (b, added) in changes)
        {
            // what is true now decides, not the order the events came in (a block can be removed and put back)
            bool here = b.CubeGrid == s.Grid && s.Grid.GetCubeBlock(b.Position) == b;
            bool known = s.Known.ContainsKey(b);
            if (here == known) continue;
            var d = InfoOf(b.BlockDefinition);
            // an SDX2 block makes a ship with no core a Skiff: the first one put on, or one taken off (it may be the last),
            // changes the class, and only a full reading works that out
            if (d.Whole || (d.Sdx && (here ? s.CoreClass.Length == 0 : s.CoreClass == "Skiff"))) return false;
            if (here)
            {
                s.Known[b] = Make(s, b, d, out var part);
                s.KnownParts[b] = part;
            }
            else
            {
                s.Known.Remove(b);
                s.KnownParts.Remove(b);
            }
        }
        if (s.Grid.GetBlocks().Count != s.Known.Count) return false;
        s.Blocks = new List<HullBlock>(s.Known.Values);
        s.Parts = new List<ShipPart>(s.KnownParts.Values);
        return true;
    }

    /// <summary>A full reading: every block and part made anew (the first time, and when the blocks added or removed
    /// can't be taken in one by one).</summary>
    private static void Rebuild(Ship s)
    {
        s.Reshaped = false;
        lock (s.Changes) s.Changes.Clear();
        var set = s.Grid.GetBlocks();
        var blocks = new List<HullBlock>(set.Count);
        var parts = new List<ShipPart>(set.Count);
        s.Known.Clear();
        s.KnownParts.Clear();
        foreach (var b in set)
        {
            var h = Make(s, b, InfoOf(b.BlockDefinition), out var part);
            blocks.Add(h);
            s.Known[b] = h;
            parts.Add(part);
            s.KnownParts[b] = part;
        }
        HullTracker.SplitThrusters(parts);
        s.Blocks = blocks;
        s.Parts = parts;
        // the server's ship class where its ship core mod is there
        s.CoreClass = ShipIdentity.ClassOf(parts.Select(p => p.Type.Substring(p.Type.IndexOf('/') + 1)));
    }

    private static void Read(Ship s)
    {
        if (s.Reshaped || s.Blocks == null || !Apply(s) || !Refresh(s)) Rebuild(s);
        var blocks = s.Blocks;
        // the server's ship class where its ship core mod is there, else what kind of grid it is
        string cls = s.CoreClass;
        if (cls.Length == 0) cls = s.Grid.IsStatic ? "Station" : s.Grid.GridSizeEnum == VRage.Game.MyCubeSize.Large ? "Large ship" : "Small ship";
        ShipIdentity.Set("", "", s.Grid.DisplayName, cls);
        if (s.Tracker.Baseline == null) s.Tracker.Baseline = LoadBaseline(s.Grid, blocks);
        int hits = s.Tracker.Hits;
        s.Tracker.Update(s.Grid.DisplayName, blocks, DateTime.Now.ToString("HH:mm:ss"), s.Axes);
        if (s.Tracker.Hits != hits) s.LastHit = Now;
        Faults(s);
    }

    // ---------------------------------------------------------------- the ship's wireframe pictures

    /// <summary>A block's model file: the definitions hold it relative to the mod or the game's Content folder.</summary>
    private static readonly Dictionary<MyCubeBlockDefinition, string[]> plates = new Dictionary<MyCubeBlockDefinition, string[]>();

    /// <summary>An armour block's side plate models (the game builds the block from them), found once per kind.</summary>
    private static string[] PlatesOf(MyCubeBlockDefinition def)
    {
        if (def?.CubeDefinition?.Model == null) return null;
        if (!plates.TryGetValue(def, out var p)) plates[def] = p = def.CubeDefinition.Model.Select(m => ModelPath(def, m)).ToArray();
        return p;
    }

    private static string ModelPath(MyCubeBlockDefinition def, string model = null)
    {
        var m = model ?? def?.Model;
        if (string.IsNullOrEmpty(m)) return null;
        if (MwmMesh.Rooted(m)) return MwmMesh.Find(m) ?? m;
        var mod = def.Context?.ModPath;
        var inMod = string.IsNullOrEmpty(mod) ? null : MwmMesh.Find(Path.Combine(mod, m));
        if (inMod != null) return inMod;
        var full = Path.Combine(MyFileSystem.ContentPath, m);
        return MwmMesh.Find(full) ?? full;
    }

    /// <summary>Starts new pictures when the shape changed (at most every PictureGap seconds), and takes finished ones.
    /// Returns true when new pictures arrived.</summary>
    private static bool Pictures(Ship s, double now)
    {
        bool arrived = false;
        if (s.Schematic == null && s.Parts.Count > 0)
        {
            s.Schematic = new ShipSchematic();
            arrived = true;
            ClearFlat(HullConfig.ShipsFolder);
        }
        if (s.Schematic != null) s.Schematic.CoreClass = ShipIdentity.CoreClass;
        string lookNow = HullConfig.Current.ShipLook ?? "";
        // while blocks are still being added or removed the pictures on show stay up (the marks show what is lost)
        bool settled = now - s.LastReshape >= PictureQuiet;
        if (settled) s.ReshapeSince = double.MinValue;
        else if (s.ReshapeSince == double.MinValue) s.ReshapeSince = now;
        bool due = !s.Shaped || settled || now - s.ReshapeSince >= PictureMaxWait;
        if (((now >= s.NextPicture && due) || lookNow != s.ShapeLook) && s.Parts.Count > 0)
        {
            s.ShapeLook = lookNow;
            s.Shaped = true;
            if (!settled) s.ReshapeSince = now;      // drawn part way through: the next waits its turn again
            s.NextPicture = now + PictureGap;      // the check itself waits, changed or not: it hashes every block
            var look = ShipWireframe.ParseLook(lookNow);
            int shape = ShipWireframe.ShapeWith(ShipWireframe.Shape(s.Parts.Select(p => p.Box), s.Axes, look, "none"), s.Parts);
            if (shape != s.Shape)
            {
                s.Shape = shape;
                CurrentShipNote.Write(HullConfig.ShipsFolder, s.Grid?.DisplayName ?? "", s.Shape, ShipIdentity.CoreClass);
                Faults(s);
                arrived = true;
            }
        }
        return arrived;
    }

    private static bool flatCleared;

    /// <summary>Deletes the flat pictures earlier versions saved (HullView_Ship*): nothing draws them any more.</summary>
    private static void ClearFlat(string folder)
    {
        if (flatCleared) return;
        flatCleared = true;
        System.Threading.Tasks.Task.Run(() =>
        {
            try { foreach (var f in Directory.GetFiles(folder, "HullView_Ship*.*")) { try { File.Delete(f); } catch { } } }
            catch { }
        });
    }

    /// <summary>The 3D line art: draws the ship from all round in the background when it is chosen and the shape or look
    /// changed, takes the finished pictures, and puts them on the schematic. Returns true when what is shown changed.</summary>
    private static bool Turning(Ship s, double now)
    {
        bool changed = false;
        // part of the turning set, handed over while the rest is drawn: the ship turns (in coarser steps) meanwhile
        var part = s.TurnSoFar;
        if (part != null)
        {
            s.TurnSoFar = null;
            if (s.TurnBuild != null && !s.TurnBuild.IsCompleted && part.Key == s.TurnShape && part.Key == s.TurnWant && part.Made.Count > 0)
            {
                var places = ShipCallouts.Find(s.Parts);
                var boxes = s.Parts.Select(p => p.Box).ToList();
                var frames = new List<ShipSchematic.View>();
                foreach (var (pic, image) in part.Made)
                {
                    var view = new ShipSchematic.View { Of = new ShipView(ShipWireframe.Side.Side, 0), Image = image, Map = pic, Aspect = pic.W / (float)Math.Max(1, pic.H) };
                    view.SetFill(boxes, 90);
                    view.SetCallouts(places);
                    frames.Add(view);
                }
                s.Frames = frames; s.FramesShape = part.Key;
                ImageResolver.Invalidate();
            }
        }
        if (s.TurnBuild != null && s.TurnBuild.IsCompleted)
        {
            var made = s.TurnBuild.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? s.TurnBuild.Result : null;
            s.TurnBuild = null;
            if (made != null && made.Count > 0 && made.All(m => m.Pic != null && !m.Pic.IsEmpty))
            {
                var places = ShipCallouts.Find(s.Parts);
                var boxes = s.Parts.Select(p => p.Box).ToList();
                var frames = new List<ShipSchematic.View>();
                foreach (var (pic, image) in made)
                {
                    var view = new ShipSchematic.View { Of = new ShipView(ShipWireframe.Side.Side, 0), Image = image, Map = pic, Aspect = pic.W / (float)Math.Max(1, pic.H) };
                    view.SetFill(boxes, 90);
                    view.SetCallouts(places);
                    frames.Add(view);
                }
                s.Frames = frames; s.FramesShape = s.TurnShape ?? 0;
                ImageResolver.Invalidate();
            }
            else if (made != null) Plugin.Log.Throttled("Hull: couldn't draw the ship's 3D pictures");
            else s.TurnShape = null;      // given up for a newer look or angle: drawn again when wanted
        }
        var cfg = HullConfig.Current;
        double turnAxis = cfg.TurnRoll; double tilt = cfg.TurnTilt + (cfg.TurnLevel ? ShipWireframe.LevelTurn : 0);
        int key = ShipWireframe.TurnKey(s.Shape, turnAxis, tilt);
        var look = ShipWireframe.ParseLook(cfg.ShipLook);
        string folder = HullConfig.ShipsFolder;
        int deg = (((int)Math.Round(cfg.Yaw * 180 / Math.PI) % 360) + 360) % 360;
        int stillKey = unchecked(key * 397 + deg + 1);
        int stillAt = deg + 400 * ((int)Math.Round(turnAxis) + 180) + 160000 * ((int)Math.Round(tilt) + 100);
        bool spin = cfg.Spin;
        s.TurnWant = key;
        // held as a still: the snapshot comes first, the turning pictures after it
        if (s.TurnBuild == null && s.Schematic != null && s.TurnShape != key && s.Parts.Count > 0 && (spin || (s.StillBuild == null && s.StillDone == stillKey)))
        {
            s.TurnShape = key;
            var parts = s.Parts; var axes = s.Axes;
            int cores = cfg.FastDraw ? Math.Max(2, Environment.ProcessorCount / 2) : 2;
            s.TurnBuild = System.Threading.Tasks.Task.Run(() => MakeTurn(parts, axes, key, folder, look, "none", turnAxis, tilt, cores, () => s.TurnWant != key,
                sofar => s.TurnSoFar = new TurnPart { Key = key, Made = sofar }));
        }

        // the snapshot drawn small, on show at once while the large one is drawn
        var sq = s.StillQuick;
        if (sq != null)
        {
            s.StillQuick = null;
            if (s.StillBuild != null && !s.StillBuild.IsCompleted && sq.Key == s.StillKey && sq.Pic != null && !sq.Pic.IsEmpty)
            {
                var view = new ShipSchematic.View { Of = new ShipView(ShipWireframe.Side.Side, 0), Image = sq.Image, Map = sq.Pic, Aspect = sq.Pic.W / (float)Math.Max(1, sq.Pic.H) };
                view.SetFill(s.Parts.Select(p => p.Box), 120);
                view.SetCallouts(ShipCallouts.Find(s.Parts));
                s.Still = view; s.StillDone = s.StillKey; s.StillDoneAt = s.StillKeyAt;
                ImageResolver.Invalidate();
            }
        }
        // the snapshot: the held angle drawn large, once the turning pictures are there and the angle has stayed put
        if (s.StillBuild != null && s.StillBuild.IsCompleted)
        {
            var made = s.StillBuild.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? s.StillBuild.Result : (null, "");
            s.StillBuild = null;
            if (made.Pic != null && !made.Pic.IsEmpty)
            {
                var view = new ShipSchematic.View { Of = new ShipView(ShipWireframe.Side.Side, 0), Image = made.Image, Map = made.Pic, Aspect = made.Pic.W / (float)Math.Max(1, made.Pic.H) };
                view.SetFill(s.Parts.Select(p => p.Box), 120);
                view.SetCallouts(ShipCallouts.Find(s.Parts));
                s.Still = view; s.StillDone = s.StillKey; s.StillDoneAt = s.StillKeyAt;
                ImageResolver.Invalidate();
            }
            else Plugin.Log.Throttled("Hull: couldn't draw the ship's snapshot");
        }
        if (s.StillWant != stillKey) { s.StillWant = stillKey; s.StillSince = now; }
        // while it turns the snapshot waits for the turning pictures; held still it is drawn at once, beside any of those
        bool stillTurn = spin ? s.TurnBuild == null && s.Frames != null && s.FramesShape == key : s.Schematic != null;
        if (s.StillBuild == null && stillTurn && s.StillKey != stillKey && now - s.StillSince > 0.6 && s.Parts.Count > 0)
        {
            s.StillKey = stillKey; s.StillKeyAt = stillAt;
            var parts = s.Parts; var axes = s.Axes;
            int sk = stillKey;
            s.StillBuild = System.Threading.Tasks.Task.Run(() => MakeStill(parts, axes, key, folder, look, turnAxis, tilt, deg,
                (q, image) => s.StillQuick = new StillPart { Key = sk, Pic = q, Image = image }));
        }

        if (s.Schematic != null)
        {
            // the last pictures stay up until the new ones are ready
            var f = s.Frames;
            // a snapshot from this very angle stays up while the same in a new look is drawn
            var st = s.Still != null && (s.StillDone == stillKey || s.StillDoneAt == stillAt) ? s.Still : null;
            if (!ReferenceEquals(s.Schematic.Frames, f) || !ReferenceEquals(s.Schematic.Still, st))
            {
                s.Schematic.Frames = f; s.Schematic.Still = st;
                // the picture themes may use as a watermark ("Ship", "Ship:Side"...)
                var logo = HullRenderer.Shown(s.Schematic, false);
                if (logo != null)
                {
                    s.Schematic.Plan = s.Schematic.Profile = s.Schematic.Top = logo.Image;
                    s.Schematic.PlanAspect = s.Schematic.ProfileAspect = s.Schematic.TopAspect = logo.Aspect;
                }
                Faults(s); changed = true;
            }
        }
        return changed;
    }

    /// <summary>The snapshot: the ship from the held angle at full size, saved (one per ship, look, axis and tilt; a new
    /// angle replaces the last).</summary>
    private static (ShipWireframe.Picture Pic, string Image) MakeStill(List<ShipPart> parts, HullAxes axes, int key, string folder, ShipWireframe.Look look, double turnAxis, double tilt, int deg,
                                                                           Action<ShipWireframe.Picture, string> quick = null, string tag = "still")
    {
        Directory.CreateDirectory(folder);
        string stem = "HullView_Turn_" + ((uint)key).ToString("x8") + "_" + tag, name = stem + deg.ToString("000");
        string dds = Path.Combine(folder, name + ".dds"), set = Path.Combine(folder, name + ".txt");
        var boxes = parts.Select(p => p.Box).ToList();
        var at = ShipWireframe.TurnAt(boxes, axes, deg, tilt, turnAxis);
        var saved = Saved(set, 1, new[] { dds });
        ShipWireframe.Picture pic;
        if (saved != null) pic = saved[0];
        else
        {
            if (quick != null)
            {
                // the same picture at the turning pictures' size first: about a tenth of the work
                try
                {
                    var q = HullDraw.Turn(parts, axes, at, ShipWireframe.TurnPx, look);
                    if (!q.IsEmpty)
                    {
                        File.WriteAllBytes(Path.Combine(folder, name + "q.dds"), ShipWireframe.Dds(q));
                        q.Hull = ShipWireframe.Silhouette(q, 120);
                        q.A = new byte[0];
                        q.View = ShipWireframe.Side.Side; q.Axes = axes; q.At = at;
                        quick(q, "Ships/" + name + "q");
                    }
                }
                catch { }
            }
            pic = HullDraw.Turn(parts, axes, at, ShipWireframe.HdPx, look);
            if (pic.IsEmpty) return (pic, "");
            File.WriteAllBytes(dds, ShipWireframe.Dds(pic));
            pic.Hull = ShipWireframe.Silhouette(pic);
            pic.A = new byte[0];
            Save(set, new[] { pic });
            try
            {
                foreach (var f in Directory.GetFiles(folder, stem + "*"))
                    if (!Path.GetFileName(f).StartsWith(name, StringComparison.OrdinalIgnoreCase)) { try { File.Delete(f); } catch { } }
            }
            catch { }
        }
        pic.View = ShipWireframe.Side.Side; pic.Axes = axes; pic.At = at;
        return (pic, "Ships/" + name);
    }

    /// <summary>
    /// Once the pictures on show are ready, draws and saves the ship in every other look, flat and 3D, one picture at a
    /// time in the background, so changing the look or the drawing later only loads saved pictures. Stops when the ship
    /// or the settings change (and starts again for the new ones).
    /// </summary>
    private static void DrawAhead(Ship s)
    {
        if (s.Ahead != null && s.Ahead.IsCompleted) s.Ahead = null;
        var cfg = HullConfig.Current;
        double turnAxis = cfg.TurnRoll; double tilt = cfg.TurnTilt + (cfg.TurnLevel ? ShipWireframe.LevelTurn : 0);
        int key = ShipWireframe.TurnKey(s.Shape, turnAxis, tilt);
        if (!cfg.SaveAhead || s.Ahead != null || s.TurnBuild != null || s.StillBuild != null || s.Schematic == null || s.Parts.Count == 0 || s.AheadShape == key) return;
        if (Busy(s)) return;      // not while the ship is being hit or rebuilt: those pictures would be for a shape about to change
        if (s.FramesShape != key) return;      // the pictures on show come first
        int now = s.Shape;
        s.AheadShape = key;
        var parts = s.Parts; var axes = s.Axes;
        string folder = HullConfig.ShipsFolder;
        var boxes = parts.Select(p => p.Box).ToList();
        bool Stop() => s.Idle || s.Shape != now || s.TurnBuild != null || !HullConfig.Current.SaveAhead || s.Grid == null || s.Grid.MarkedForClose || Busy(s);
        s.Ahead = System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                // every look from one drawing of each angle's surfaces
                var all = ShipWireframe.LookGroups.SelectMany(g => g).ToArray();
                var shapes = all.Select(l => ShipWireframe.TurnKey(ShipWireframe.ShapeWith(ShipWireframe.Shape(boxes, axes, l, "none"), parts), turnAxis, tilt)).ToArray();
                MakeTurns(parts, axes, shapes, folder, all, turnAxis, tilt, 1, Stop);
                if (s.Shape == now && (Busy(s) || s.Idle)) s.AheadShape = null;      // put off, not done: taken up again once the ship is left alone, or shown again
            }
            catch (Exception e) { Plugin.Log.Throttled("Hull: couldn't save the other looks: " + e.Message); }
        });
    }

    /// <summary>The ship was hit, or had a block added or removed, in the last AheadQuiet seconds.</summary>
    private static bool Busy(Ship s)
    {
        double now = Now;
        return now - s.LastReshape < AheadQuiet || now - s.LastHit < AheadQuiet;
    }

    private static List<(ShipWireframe.Picture Pic, string Image)> MakeTurn(List<ShipPart> parts, HullAxes axes, int shape, string folder, ShipWireframe.Look look, string hi, double turnAxis, double tilt, int cores = 2, Func<bool> stop = null,
                                                                             Action<List<(ShipWireframe.Picture Pic, string Image)>> sofar = null)
        => MakeTurns(parts, axes, new[] { shape }, folder, new[] { look }, turnAxis, tilt, cores, stop, sofar);

    /// <summary>Draws and saves the turning pictures of several looks: each angle's surfaces are drawn once, the lines of
    /// each basis look (ShipWireframe.BasisOf) laid over them, and each finished as every look not saved yet. Returns the
    /// first look's pictures; null when stopped.</summary>
    private static List<(ShipWireframe.Picture Pic, string Image)> MakeTurns(List<ShipPart> parts, HullAxes axes, int[] shapes, string folder, ShipWireframe.Look[] looks, double turnAxis, double tilt, int cores, Func<bool> stop,
                                                                              Action<List<(ShipWireframe.Picture Pic, string Image)>> sofar = null)
    {
        Directory.CreateDirectory(folder);
        int n = ShipWireframe.TurnFrames, m = looks.Length;
        var boxes = parts.Select(p => p.Box).ToList();
        string Frame(int k, int i) => Path.Combine(folder, ShipWireframe.TurnImage(shapes[k], i).Substring("Ships/".Length) + ".dds");
        string SetOf(int k) => Path.Combine(folder, "HullView_Turn_" + ((uint)shapes[k]).ToString("x8") + "_set.txt");
        // drawn before for this very ship and look: use the saved pictures
        var pics = new ShipWireframe.Picture[m][];
        var have = new bool[m];
        for (int k = 0; k < m; k++)
        {
            int kk = k;
            pics[k] = Saved(SetOf(k), n, Enumerable.Range(0, n).Select(i => Frame(kk, i)));
            have[k] = pics[k] != null;
            if (!have[k]) pics[k] = new ShipWireframe.Picture[n];
        }
        if (!have.All(h => h))
        {
            var bases = Enumerable.Range(0, m).Where(k => !have[k]).Select(k => ShipWireframe.BasisOf(looks[k])).Distinct().ToArray();
            // a few at a time, so the game keeps its frame rate
            var opts = new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(cores, Environment.ProcessorCount / 2)) };
            // every fourth angle first, then the ones half way between, then the rest: the ship turns after a quarter of the work
            var all = Enumerable.Range(0, n).ToList();
            var tiers = n % 4 == 0 ? new[] { all.Where(i => i % 4 == 0).ToList(), all.Where(i => i % 4 == 2).ToList(), all.Where(i => i % 2 == 1).ToList() } : new[] { all };
            var done = new List<int>();
            var took = System.Diagnostics.Stopwatch.StartNew();
            bool card = HullDraw.OnCard;
            for (int ti = 0; ti < tiers.Length; ti++)
            {
                System.Threading.Tasks.Parallel.ForEach(tiers[ti], opts, i =>
                {
                    if (stop != null && stop()) return;
                    var drawn = HullDraw.Bases(parts, axes, ShipWireframe.TurnAt(boxes, axes, i * 360.0 / n, tilt, turnAxis), ShipWireframe.TurnPx, bases, stop);
                    if (drawn == null) return;      // stopped
                    for (int k = 0; k < m; k++)
                    {
                        if (have[k]) continue;
                        var pic = ShipWireframe.Finished(drawn[Array.IndexOf(bases, ShipWireframe.BasisOf(looks[k]))], looks[k], parts, true);
                        if (!pic.IsEmpty) File.WriteAllBytes(Frame(k, i), ShipWireframe.Dds(pic));
                        pic.Hull = ShipWireframe.Silhouette(pic, 120);
                        pic.A = new byte[0];   // only the mapping is kept
                        pics[k][i] = pic;
                    }
                });
                if (stop != null && stop()) return null;
                done.AddRange(tiers[ti]); done.Sort();
                if (sofar != null && ti < tiers.Length - 1 && !have[0] && done.All(i => pics[0][i] != null && !pics[0][i].IsEmpty))
                {
                    foreach (int i in done) { pics[0][i].View = ShipWireframe.Side.Side; pics[0][i].Axes = axes; pics[0][i].At = ShipWireframe.TurnAt(boxes, axes, i * 360.0 / n, tilt, turnAxis); }
                    sofar(done.Select(i => (pics[0][i], ShipWireframe.TurnImage(shapes[0], i))).ToList());
                }
            }
            if (stop != null && stop()) return null;                 // given up part way: no list, so it is drawn again when wanted
            Plugin.Log.Write("Hull: " + n + " angles in " + m + " look" + (m == 1 ? "" : "s") + " drawn and saved in " + took.Elapsed.TotalSeconds.ToString("0.0") + " s (" +
                             (card && HullDraw.OnCard ? "graphics card" : card ? "graphics card, then the processor" : "processor") + ")");
            for (int k = 0; k < m; k++)
                if (!have[k] && pics[k].All(p => p != null && !p.IsEmpty)) Save(SetOf(k), pics[k]);
            Tidy(folder, true);
        }
        for (int i = 0; i < n; i++)
            if (pics[0][i] != null) { pics[0][i].View = ShipWireframe.Side.Side; pics[0][i].Axes = axes; pics[0][i].At = ShipWireframe.TurnAt(boxes, axes, i * 360.0 / n, tilt, turnAxis); }
        return pics[0].Select((p, i) => (p, ShipWireframe.TurnImage(shapes[0], i))).ToList();
    }

    /// <summary>How many saved picture sets are kept (one per ship and look): a compressed 3D set is about 15 MB.
    /// Thirty-two holds every look of four ships.</summary>
    private const int KeepSets = 32;
    private static readonly System.Text.RegularExpressions.Regex SetId = new System.Text.RegularExpressions.Regex("_([0-9a-f]{8})[_.]");

    /// <summary>The saved pictures of a set, when its list and every image file are there; marks the set as just used.</summary>
    private static ShipWireframe.Picture[] Saved(string set, int count, IEnumerable<string> files)
    {
        try
        {
            if (!File.Exists(set)) return null;
            var pics = ShipWireframe.SetFrom(File.ReadAllText(set), count);
            if (pics == null || !files.All(File.Exists)) return null;
            File.SetLastWriteTimeUtc(set, DateTime.UtcNow);
            return pics;
        }
        catch { return null; }
    }

    private static void Save(string set, IList<ShipWireframe.Picture> pics)
    {
        try { File.WriteAllText(set, ShipWireframe.SetText(pics)); } catch { }
    }

    /// <summary>Keeps the sets used most lately (a set = the files with one shape number) and deletes the rest.</summary>
    private static void Tidy(string folder, bool turn)
    {
        try
        {
            var old = new DirectoryInfo(folder).GetFiles(turn ? "HullView_Turn_*.*" : "HullView_Ship*.*")
                .GroupBy(f => { var m = SetId.Match(f.Name); return m.Success ? m.Groups[1].Value : f.Name; })
                .OrderByDescending(g => g.Max(f => f.LastWriteTimeUtc)).Skip(KeepSets).ToList();
            foreach (var g in old) foreach (var f in g) { try { f.Delete(); } catch { } }
        }
        catch { }
    }

    /// <summary>Writes a picture as name.png and name.dds (the game draws the DDS, with mipmaps; the Bridge window the PNG).</summary>
    private static void Write(string folder, string image, ShipWireframe.Picture pic)
    {
        var name = image.Substring("Ships/".Length);
        File.WriteAllBytes(Path.Combine(folder, name + ".png"), ShipWireframe.Png(pic));
        File.WriteAllBytes(Path.Combine(folder, name + ".dds"), ShipWireframe.Dds(pic));
    }

    // ---------------------------------------------------------------- the four static views' own snapshots

    /// <summary>
    /// Static view n's (1..4) snapshot with its damage marks, for the View 1-4 apps: the held snapshot when that is the
    /// same angle, else drawn once in the background and saved beside it. Null when the view isn't set or until it's
    /// drawn. stamp changes when the picture or its marks do.
    /// </summary>
    public static ShipSchematic.View ViewStill(MyCubeGrid grid, int n, out int stamp, out bool set)
    {
        stamp = 0;
        var cfg = HullConfig.Current;
        set = cfg.ViewAngles(n, out int deg, out float roll, out float tilt0);
        if (!set || grid == null || !ships.TryGetValue(grid.EntityId, out var s) || s.Grid != grid || s.Schematic == null || s.Parts.Count == 0) return null;
        int i = n - 1;
        double turnAxis = roll; double tilt = tilt0 + (cfg.TurnLevel ? ShipWireframe.LevelTurn : 0);
        int key = ShipWireframe.TurnKey(s.Shape, turnAxis, tilt);
        int stillKey = unchecked(key * 397 + deg + 1);
        // the snapshot on show is this very view: use it as it is (its marks are kept with the HUD's)
        if (s.Still != null && s.StillDone == stillKey && s.StillBuild == null)
        {
            stamp = unchecked(s.Schematic.Stamp * 31 + s.Still.GetHashCode());
            return s.Still;
        }
        int want = unchecked(stillKey * 397 + (cfg.ShipLook ?? "").GetHashCode());
        var b = s.ViewBuilds[i];
        if (b != null && b.IsCompleted)
        {
            var made = b.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? b.Result : (null, "");
            s.ViewBuilds[i] = null;
            if (made.Pic != null && !made.Pic.IsEmpty)
            {
                var view = new ShipSchematic.View { Of = new ShipView(ShipWireframe.Side.Side, 0), Image = made.Image, Map = made.Pic, Aspect = made.Pic.W / (float)Math.Max(1, made.Pic.H) };
                view.SetFill(s.Parts.Select(p => p.Box), 120);
                view.SetCallouts(ShipCallouts.Find(s.Parts));
                s.Views[i] = view; s.ViewMarks[i] = 0;
                ImageResolver.Invalidate();
            }
            else Plugin.Log.Throttled("Hull: couldn't draw static view " + n);
        }
        // one at a time, and not while the HUD's own pictures are being drawn
        if (s.ViewBuilds[i] == null && s.ViewKeys[i] != want && s.StillBuild == null && s.TurnBuild == null && s.ViewBuilds.All(x => x == null))
        {
            s.ViewKeys[i] = want;
            var parts = s.Parts; var axes = s.Axes; var look = ShipWireframe.ParseLook(cfg.ShipLook); string folder = HullConfig.ShipsFolder;
            s.ViewBuilds[i] = System.Threading.Tasks.Task.Run(() => MakeStill(parts, axes, key, folder, look, turnAxis, tilt, deg, null, "v" + n + "_"));
        }
        var v = s.Views[i];
        if (v?.Map == null || v.Map.IsEmpty) return null;      // an older look stays up until the new one is drawn
        int marks = unchecked(s.Schematic.Stamp * 31 + v.GetHashCode());
        if (s.ViewMarks[i] != marks)
        {
            s.ViewMarks[i] = marks;
            v.Marks.Clear();
            var t = s.Tracker;
            var faults = t.Present.Where(x => x.State > HullState.Hull).Select(x => (x, x.State)).Concat(t.Missing.Select(x => (x, HullState.Missing))).ToList();
            foreach (var (blk, st) in faults)
            {
                var r = v.Map.Box(blk);
                v.Marks.Add((r.X, r.Y, r.W, r.H, st));
            }
            v.SetFaultLabels(ShipSchematic.View.WorstOf(faults));
        }
        stamp = marks;
        return v;
    }

    private static void Faults(Ship s)
    {
        if (s.Schematic == null) return;
        var t = s.Tracker;
        s.Schematic.SetFaults(s.Plan, s.Profile,
            t.Present.Where(b => b.State > HullState.Hull).Select(b => (b, b.State)).Concat(t.Missing.Select(b => (b, HullState.Missing))));
    }

    /// <summary>Seconds since the grid last took damage (only known while the damage view reads it), else a large number.</summary>
    public static double SinceHit(MyCubeGrid grid)
    {
        if (grid == null || !ships.TryGetValue(grid.EntityId, out var s) || s.Grid != grid || s.LastHit == double.MinValue) return double.MaxValue;
        return Now - s.LastHit;
    }

    /// <summary>The damage view's counters for cues: readings with new damage, systems lost and offline, and the newest log line.</summary>
    public static (int Hits, int Lost, int Offline, string Last) Damage(MyCubeGrid grid)
    {
        if (grid == null || !ships.TryGetValue(grid.EntityId, out var s) || s.Grid != grid) return (0, 0, 0, "");
        var t = s.Tracker;
        var e = t.Log.Count > 0 ? t.Log[0] : null;
        return (t.Hits, t.Lost, t.Offline, e == null || e.Good ? "" : e.Name + " " + e.What);
    }

    // ---------------------------------------------------------------- baselines on disk

    private static string FileFor(long id) => Path.Combine(Folder, id + ".txt");

    /// <summary>The grid's saved baseline; else one saved under another id with the same name that fits this grid (a sector move or a hangar recall can change the id); else null (the first reading becomes it).</summary>
    private static HullBaseline LoadBaseline(MyCubeGrid grid, List<HullBlock> blocks)
    {
        try
        {
            string own = FileFor(grid.EntityId);
            if (File.Exists(own)) return HullBaseline.Load(File.ReadAllText(own));
            if (!Directory.Exists(Folder)) return null;
            var keys = new HashSet<string>(blocks.Select(b => b.Key));
            foreach (var f in Directory.GetFiles(Folder, "*.txt"))
            {
                string first;
                using (var r = new StreamReader(f)) first = r.ReadLine() ?? "";
                if (first != "#HULL1|" + grid.DisplayName) continue;
                var b = HullBaseline.Load(File.ReadAllText(f));
                if (b != null && b.Match(keys) >= 0.6) { b.Changed = true; Plugin.Log.Write("Hull: baseline of " + grid.DisplayName + " taken over from " + Path.GetFileName(f)); return b; }
            }
        }
        catch (Exception e) { Plugin.Log.Write("Hull: couldn't read the baseline: " + e.Message); }
        return null;
    }

    private static void Save(Ship s)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string path = FileFor(s.Grid.EntityId), temp = path + ".tmp";
            s.Tracker.Baseline.GridName = s.Grid.DisplayName;
            File.WriteAllText(temp, s.Tracker.Baseline.Save());
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
            s.Tracker.Baseline.Changed = false;
        }
        catch (Exception e) { Plugin.Log.Write("Hull: couldn't save the baseline: " + e.Message); }
    }

    /// <summary>/hull reset: the ship as it is now becomes the baseline (nothing counts as lost), and the log is cleared.</summary>
    public static string Reset(MyCubeGrid grid)
    {
        if (grid == null) return "Sit in a cockpit first.";
        var s = Get(grid);
        Read(s);
        s.Tracker.Reset(grid.DisplayName, s.Tracker.Present.ToList());
        s.Tracker.Baseline.Changed = true;
        Save(s);
        s.Dirty = true; s.NextRead = 0;
        return "Hull baseline of " + grid.DisplayName + " reset: " + s.Tracker.Baseline.Blocks.Count + " blocks. Blocks lost from now on show as LOST.";
    }

    private static System.Threading.Tasks.Task drawTest;
    /// <summary>/hull gputest: times a whole turning set of this ship on the card and on the processor, in the background.</summary>
    public static string DrawTest(MyCubeGrid grid, Action<string> report)
    {
        if (grid == null) return "Sit in a cockpit first.";
        if (drawTest != null && !drawTest.IsCompleted) return "The drawing test is still running.";
        var s = Get(grid);
        if (s.Parts == null || s.Parts.Count == 0) return "The ship hasn't been read yet; try again in a moment.";
        var cfg = HullConfig.Current;
        int cores = cfg.FastDraw ? Math.Max(2, Environment.ProcessorCount / 2) : 2;
        drawTest = HullDraw.Compare(s.Parts, s.Axes, cfg.TurnRoll, cfg.TurnTilt + (cfg.TurnLevel ? ShipWireframe.LevelTurn : 0), cores, report);
        return "Timing a whole set of " + grid.DisplayName + "'s 3D pictures on the graphics card, then on the processor (" + cores + " cores busy for up to a minute or so). The result comes here and in the log.";
    }

    public static string ClearLog(MyCubeGrid grid)
    {
        if (grid == null) return "Sit in a cockpit first.";
        Get(grid).Tracker.Log.Clear();
        Get(grid).Tracker.Version++;
        return "Damage log cleared.";
    }

    public static void Reset()
    {
        foreach (var s in ships.Values)
        {
            try
            {
                if (s.Tracker.Baseline?.Changed == true) Save(s);
                s.Grid.OnBlockAdded -= s.OnAdded;
                s.Grid.OnBlockRemoved -= s.OnRemoved;
                s.Grid.OnBlockIntegrityChanged -= s.OnBlock;
            }
            catch { }
        }
        ships.Clear();
        // the game makes its block definitions anew for each world: the old world's aren't kept alive here
        defs.Clear(); icons.Clear(); plates.Clear();
    }

    /// <summary>Forget ships that closed (called now and then).</summary>
    public static void Prune()
    {
        foreach (var k in ships.Where(p => p.Value.Grid.Closed).Select(p => p.Key).ToList())
        {
            var s = ships[k];
            try { if (s.Tracker.Baseline?.Changed == true) Save(s); } catch { }
            ships.Remove(k);
        }
    }
}
