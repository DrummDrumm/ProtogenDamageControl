using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
#if !LINUX
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
#endif

// Shared by the Protogen Systems plugins: copy this file in unchanged (only the namespace line may differ). Each copy is
// compiled into its own plugin, so the plugins never use each other's types: they meet in one AppDomain list of entries
// made only of BCL types, and in one layout file.
namespace ProtogenHullView;

/// <summary>
/// One second screen for all the Protogen plugins ("Protogen.SecondScreen.Hub.1"). Each plugin with a second-screen
/// window joins with an entry; the leader (the lowest Order, then Name, among those whose second screen is on) lays the
/// screen out, tells every shown window where to stand, and keeps a row of buttons across the top, one per plugin, to
/// show or hide each one's window, and one to edit the layout. With the leader's window up and standing along the top,
/// its own window draws that row (<see cref="Buttons"/>, <see cref="BarInWindow"/>); otherwise the leader opens a thin bar
/// window for it. A window not placed for two seconds places itself again.
/// Entry: object[] { string Name, int Order, Func&lt;bool&gt; Wanted, Func&lt;bool&gt; Shown, Action&lt;bool&gt; SetShown,
/// Func&lt;int&gt; Share, Action&lt;string, int, int, int, int&gt; Place, Func&lt;bool&gt; Full }. Share is the percent of the screen
/// wanted beside others (0: the rest, the map; others 10-70). Place gets the monitor's DeviceName and a rectangle in
/// desktop pixels (Screen.Bounds coordinates); it comes every half second. Full: the window is borderless and fills the
/// place it's given (a normal window the player moves is left out of the layout, but keeps its button).
/// Optional, after those (version 2): Func&lt;string, object&gt; Get and Action&lt;string, object&gt; Set, so another member's
/// settings page can show and change this one's second-screen settings. Keys (a member answers null to one it doesn't have,
/// and ignores a Set it doesn't take): "On" (bool: the saved second-screen setting), "Share" (int 10-70), "Fill" (bool:
/// borderless, filling its place), "Monitor" (string: the monitor's DeviceName picked, "" for automatic), "Device" (string,
/// read only: the monitor its window is on now, or the one it would open on), "Side" (string: where the map puts the others,
/// the map's own: left, right, top, bottom). Set comes on the game thread only, and saves like the member's own settings do.
/// Version 3: windows placed by hand. Each window's box (fractions of the monitor below the bar) is kept in one layout file
/// in the game's user data folder (<see cref="GetPart"/>, <see cref="SetPart"/>, <see cref="ResetLayout"/>); a window
/// with a box stands there, the others as before. Every plugin's settings draw the same preview (<see cref="Preview"/>)
/// and move and size the windows the same way (<see cref="Editor"/>), and the row's "Edit layout" button (or
/// <see cref="StartEdit"/>) puts an overlay on the second screen to do it there.
/// Rules for members: SetShown(false) hides the window without switching the second screen off (not saved, so the bar
/// can bring it back and the next world opens it again); SetShown and Place come on the game thread only; ignore Place
/// while not Full; while placed by the hub (<see cref="Placed"/>) stop writing the older pairwise notes. Version 3: while
/// the screen is shared (<see cref="Shared"/>) a shown window always fills its place (Full true; the Fill setting is for a
/// window on its own), and Tick is called every frame, as it runs the bar's and the overlay's clicks.
/// Version 4: touch and one look. Windows turns a touch into mouse input unless the window takes the pointer messages: that
/// moves the game's own mouse (it steers the ship), and the game keeps the cursor on its monitor, so the touch jumps. Every
/// window on the second screen passes its messages to <see cref="PointerMessage"/> and calls <see cref="TouchReady"/> once
/// its handle exists. Two fingers on a window in the editor size it (<see cref="Editor.PinchDown"/>). Every window draws
/// <see cref="DrawFrame"/> last, for the same border. Another optional key: "Auto" (bool: the window comes up by itself when
/// it has something to show, and is hidden until then; its button says so).
/// Version 5: several monitors, and never the game's. A window stands on the monitor its "Monitor" key names; "" (Auto), or
/// one that is gone or has the game on it: the leader's. The leader lays out every monitor in use, each with its own row of
/// buttons for the windows on it, and the editor covers them all ("Next screen" moves the picked window). The monitor the
/// game's window is on (<see cref="GameDevice"/>; not always Windows' main one) is never used: choose with
/// <see cref="Monitors"/>, <see cref="Pick(string[])"/> and <see cref="Choices"/>, and Wanted is false unless
/// <see cref="Available"/>. Every window has its own "Monitor" setting, also when a plugin has several.
/// <see cref="Previews"/> gives a settings page one preview for each monitor in use.
/// Also version 5: panels from any plugin ("Protogen.SecondScreen.Panels.1", see SecondScreenPanel.cs): a name and a draw
/// callback, no window of its own. One of the hub's copies hosts them (<see cref="Tick"/> does it all); they are members
/// like the others.
/// Version 6: a window without a box of its own keeps clear of those placed by hand (<see cref="AroundPlaced"/>), and the row
/// and the editor go away by themselves a few seconds after their plugin stops being updated (the world was left).
/// Version 7: a manager, for a plugin that runs the second screen for the others without a window of its own (Protogen
/// Systems 2nd Screen). It joins with <see cref="ManagerOrder"/>, so it leads while its Wanted is true, and it has no button
/// and no place: <see cref="Members"/>, <see cref="All"/>, the rows and the previews leave it out. Older copies work under it
/// unchanged; they list it as one more member whose window is hidden.
/// Version 8: a grid and window shapes. Every box, by hand or automatic, stands on a grid of <see cref="Grid"/> by
/// <see cref="Grid"/> cells of the area below the row. The automatic ones share the free space by the shape and size each
/// window wants, from two more optional keys: "Aspect" (float: width over height) and "Weight" (float: how much room beside
/// the others; 2 is usual); the hub knows the Protogen windows' own (<see cref="ShapeOf"/>). Share only says who the map is
/// (0). With more than one monitor to use, the leader keeps a strip above each window: its name, previous and next monitor,
/// and hide. The strips and the row are one window of the hub's for each monitor, so the row is never in a member's window
/// (<see cref="BarInWindow"/> is false). The editor has a list of every window to switch on and off (<see cref="Toggle"/>).
/// Version 9: the row's and the editor's windows open without the game waiting for them, an editor that closes by itself ends
/// the editing, <see cref="StartEdit"/> is refused while <see cref="Tick"/> isn't called (no world), and the layout file is
/// replaced in one step and never written over when it couldn't be read.
/// Version 11: the same for the panels hosted here: their settings file is left alone while it can't be read (what was changed is
/// saved once it can), and a panel's window that fails to open is logged and tried again after five seconds.
/// </summary>
internal sealed class SecondScreenHub
{
    public const string Key = "Protogen.SecondScreen.Hub.1";
    /// <summary>The plugins' order: the lowest one present leads.</summary>
    public const int MapOrder = 0, DamageControlOrder = 10, DockingOrder = 20, VirtualDisplaysOrder = 30;
    /// <summary>The order of a manager, before every window: it leads and has no window (version 7).</summary>
    public const int ManagerOrder = -10;
    /// <summary>The monitor the leader laid out last: "device|x|y|w|h|bar in window 0/1|ticks" (version 3).</summary>
    public const string ScreenKey = "Protogen.SecondScreen.Hub.Screen";
    /// <summary>Changes when the layout file is written: the other copies read it again (version 3).</summary>
    public const string LayoutKey = "Protogen.SecondScreen.Hub.LayoutStamp";

    private readonly object[] entry;
#if !LINUX
    private bool isPanel; // the hub of a panel hosted here, not a plugin's own
#endif
    private List<object[]> list;
    private long placedAt;
    private string lastPlace = "";

    public string Name { get; }

    public SecondScreenHub(string name, int order, Func<bool> wanted, Func<bool> shown, Action<bool> setShown, Func<int> share,
        Action<string, int, int, int, int> place, Func<bool> full, Func<string, object> get = null, Action<string, object> set = null)
    {
        Name = name;
        // the place is wrapped: a rectangle that hasn't changed isn't passed on (no flicker), and the time is kept
        Action<string, int, int, int, int> placed = (d, x, y, w, h) =>
        {
            placedAt = DateTime.UtcNow.Ticks;
            string key = d + "|" + x + "|" + y + "|" + w + "|" + h;
            if (key == lastPlace) return;
            lastPlace = key;
            place(d, x, y, w, h);
        };
        entry = get == null && set == null ? new object[] { name, order, wanted, shown, setShown, share, placed, full }
            : new object[] { name, order, wanted, shown, setShown, share, placed, full, get, set };
    }

    /// <summary>Joins the list (from the plugin's Init; works before a world loads).</summary>
    public void Load()
    {
        try
        {
            lock (typeof(AppDomain)) // the same type object in every plugin: guards creating the list
            {
                list = AppDomain.CurrentDomain.GetData(Key) as List<object[]>;
                if (list == null) { list = new List<object[]>(); AppDomain.CurrentDomain.SetData(Key, list); }
            }
            lock (list) { list.RemoveAll(e => e.Length > 0 && e[0] as string == Name); list.Add(entry); }
        }
        catch { list = null; }
    }

    public void Unload()
    {
        try { if (list != null) lock (list) list.Remove(entry); } catch { }
#if !LINUX
        CloseBars();
        EndEdit();
        if (!isPanel) DropPanels();
#endif
    }

    /// <summary>The leader placed this window in the last two seconds: keep to that place, don't place it yourself.</summary>
    public bool Placed => DateTime.UtcNow.Ticks - placedAt < TimeSpan.TicksPerSecond * 2;

    /// <summary>Another plugin's second screen is on too: the hub is in charge (the map then ignores the older Side note).</summary>
    public bool Shared => Members().Count > 1;

    /// <summary>Forget the last place (the window was reopened): the next one is passed on even if it's the same.</summary>
    public void Replaced() { lastPlace = ""; placedAt = 0; }

    // ------------------------------------------------------------------ members

    public sealed class Member
    {
        public string Name; public int Order; public bool Wanted, Shown, Full; public int Share;
        public Action<bool> SetShown; public Action<string, int, int, int, int> Place;
        /// <summary>Version 2's settings (null from an older member): see the class notes for the keys.</summary>
        public Func<string, object> Get; public Action<string, object> Set;

        /// <summary>It runs the second screen and has no window (version 7).</summary>
        public bool Manager => Order < 0;

        /// <summary>A setting, or d when the member doesn't have it (or is older).</summary>
        public T Read<T>(string key, T d)
        {
            try { return Get?.Invoke(key) is T v ? v : d; } catch { return d; }
        }

        /// <summary>Changes a setting (game thread); false when the member can't (older, or it failed).</summary>
        public bool Write(string key, object value)
        {
            if (Set == null) return false;
            try { Set(key, value); return true; } catch { return false; }
        }
    }

    /// <summary>Everyone whose second screen is on, in the leader's order (a manager is left out). Entries that fail to answer are left out.</summary>
    public List<Member> Members() => Windows(Read(false));

    private static List<Member> Windows(List<Member> l) => l.FindAll(m => !m.Manager);

    /// <summary>Every member, its second screen on or off (Wanted), in the leader's order: for a settings page.</summary>
    public List<Member> All() => Windows(Read(true));

    private List<Member> Read(bool every)
    {
        var all = new List<Member>();
        if (list == null) return all;
        object[][] copy;
        try { lock (list) copy = list.ToArray(); } catch { return all; }
        foreach (var e in copy)
        {
            try
            {
                if (e.Length < 8 || !(e[0] is string n) || !(e[1] is int o) || !(e[2] is Func<bool> wanted) || !(e[3] is Func<bool> shown)
                    || !(e[4] is Action<bool> set) || !(e[5] is Func<int> share) || !(e[6] is Action<string, int, int, int, int> place)
                    || !(e[7] is Func<bool> full)) continue;
                bool w = wanted();
                if (!w && !every) continue;
                all.Add(new Member { Name = n, Order = o, Wanted = w, Shown = shown(), Full = full(), Share = share(), SetShown = set, Place = place,
                    Get = e.Length > 8 ? e[8] as Func<string, object> : null, Set = e.Length > 9 ? e[9] as Action<string, object> : null });
            }
            catch { }
        }
        all.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Name, b.Name));
        return all;
    }

    /// <summary>This plugin leads: its second screen is on and nobody before it in the order has theirs on.</summary>
    public bool Leads()
    {
        var m = Read(false);
        return m.Count > 0 && m[0].Name == Name;
    }

    // ------------------------------------------------------------------ the layout file (version 3)

    /// <summary>A window's box placed by hand: fractions of the monitor's area below the bar.</summary>
    public struct Part
    {
        public float X, Y, W, H;
        public Part(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
        public bool Contains(float x, float y) => x >= X && y >= Y && x <= X + W && y <= Y + H;
    }

    /// <summary>The smallest a window can be made, as a fraction of the area.</summary>
    public const float MinPart = 2f / Grid;

    /// <summary>The grid every box stands on: this many cells across and down the area below the row (version 8).</summary>
    public const int Grid = 24;

    /// <summary>The nearest grid line.</summary>
    public static float Snap(float v) => (float)Math.Round(v * Grid) / Grid;

    private static readonly object partsLock = new object();
    private static readonly Dictionary<string, Part> parts = new Dictionary<string, Part>(StringComparer.Ordinal);
    private static string partsStamp;

    /// <summary>The game's user data folder (MyFileSystem.UserDataPath), Storage\Protogen\SecondScreenLayout.txt; null while the
    /// game hasn't said where that is (nothing is read or saved then).</summary>
    public static string LayoutPath
    {
        get
        {
            string root = null;
            try { root = VRage.FileSystem.MyFileSystem.UserDataPath; } catch { }
            return string.IsNullOrEmpty(root) ? null : Path.Combine(root, "Storage", "Protogen", "SecondScreenLayout.txt");
        }
    }

    private static string Stamp()
    {
        try { return AppDomain.CurrentDomain.GetData(LayoutKey) as string ?? ""; } catch { return ""; }
    }

    private static readonly HashSet<string> said = new HashSet<string>();

    /// <summary>A line in the game's log, once for each text.</summary>
    private static void Say(string text)
    {
        lock (said) if (said.Count > 50 || !said.Add(text)) return;
        try { VRage.Utils.MyLog.Default?.WriteLine("Protogen second screen: " + text); } catch { }
    }

    /// <summary>Writes a small file in one step: a crash leaves the old one or the new one, never none.</summary>
    private static void WriteFile(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        if (File.Exists(path)) File.Replace(tmp, path, null);
        else File.Move(tmp, path);
    }

    private static bool unread; // the file is there but couldn't be read: it isn't written over
    private static long nextRead;

    /// <summary>Reads the file again when another copy (or this one) wrote it since, or when it couldn't be read before.</summary>
    private static void Fresh()
    {
        string s = Stamp();
        if (partsStamp != null && s == partsStamp && !unread) return;
        if (unread && DateTime.UtcNow.Ticks < nextRead) return;
        string path = LayoutPath;
        if (path == null) return;
        try
        {
            var lines = File.Exists(path) ? File.ReadAllLines(path) : new string[0];
            unread = false;
            partsStamp = s;
            parts.Clear();
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                var p = line.Split('|');
                if (p.Length < 5) continue;
                if (!F(p[1], out float x) || !F(p[2], out float y) || !F(p[3], out float w) || !F(p[4], out float h)) continue;
                parts[p[0]] = Clamp(new Part(x, y, w, h));
            }
        }
        catch (Exception e) // the boxes known so far stay; tried again in two seconds
        {
            unread = true;
            nextRead = DateTime.UtcNow.Ticks + 2 * TimeSpan.TicksPerSecond;
            Say("the layout can't be read: " + e.Message);
        }
    }

    private static bool F(string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    private static void Save()
    {
        string path = LayoutPath;
        if (path == null) return;
        if (unread) { Say("the layout isn't saved: the file couldn't be read, so it is left as it is"); return; }
        try
        {
            var sb = new StringBuilder("# Protogen Systems second screen: each window's place, as fractions of the monitor below the bar (name|x|y|w|h)\n");
            foreach (var kv in parts)
                sb.Append(kv.Key).Append('|').Append(kv.Value.X.ToString("0.####", CultureInfo.InvariantCulture))
                  .Append('|').Append(kv.Value.Y.ToString("0.####", CultureInfo.InvariantCulture))
                  .Append('|').Append(kv.Value.W.ToString("0.####", CultureInfo.InvariantCulture))
                  .Append('|').Append(kv.Value.H.ToString("0.####", CultureInfo.InvariantCulture)).Append('\n');
            WriteFile(path, sb.ToString());
        }
        catch (Exception e) { Say("the layout can't be saved: " + e.Message); return; } // kept here, for this plugin, until the next change
        partsStamp = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
        try { AppDomain.CurrentDomain.SetData(LayoutKey, partsStamp); } catch { }
    }

    /// <summary>On the grid, inside the area and no smaller than <see cref="MinPart"/>.</summary>
    public static Part Clamp(Part p)
    {
        float r = Snap(p.X + p.W), b = Snap(p.Y + p.H);
        p.X = Snap(p.X); p.Y = Snap(p.Y);
        p.W = Math.Max(MinPart, Math.Min(1, Snap(r - p.X)));
        p.H = Math.Max(MinPart, Math.Min(1, Snap(b - p.Y)));
        p.X = Snap(Math.Max(0, Math.Min(1 - p.W, p.X)));
        p.Y = Snap(Math.Max(0, Math.Min(1 - p.H, p.Y)));
        return p;
    }

    /// <summary>The box this plugin's window was placed in by hand, if it was.</summary>
    public static bool GetPart(string name, out Part p)
    {
        lock (partsLock) { Fresh(); return parts.TryGetValue(name, out p); }
    }

    /// <summary>Places a window by hand (saved; game thread).</summary>
    public static void SetPart(string name, Part p)
    {
        lock (partsLock) { Fresh(); parts[name] = Clamp(p); Save(); }
    }

    /// <summary>Back to the automatic place for this window (saved; game thread).</summary>
    public static void ClearPart(string name)
    {
        lock (partsLock) { Fresh(); if (parts.Remove(name)) Save(); }
    }

    /// <summary>Every window back to the automatic layout (saved; game thread).</summary>
    public static void ResetLayout()
    {
        lock (partsLock) { Fresh(); parts.Clear(); Save(); }
    }

    // ------------------------------------------------------------------ the layout (the leader's)

    /// <summary>The bar's height for a screen this tall.</summary>
    public static int BarHeight(int screenH) => Math.Max(28, Math.Min(48, screenH * 36 / 1080));

    public struct Box
    {
        public int X, Y, W, H;
        public Box(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }
        public bool Contains(int x, int y) => x >= X && y >= Y && x < X + W && y < Y + H;
    }

    /// <summary>A button in the row: the plugin it shows or hides, lit while its window is up; or (Edit) the layout editor's.</summary>
    public struct Button { public string Name; public bool Shown; public Box Box; public bool Edit; /* hidden until it comes up by itself (version 4) */ public bool Waiting; }

    /// <summary>The monitor's area below the bar.</summary>
    public static Box Area(Box screen)
    {
        int barH = BarHeight(screen.H);
        return new Box(screen.X, screen.Y + barH, screen.W, screen.H - barH);
    }

    /// <summary>A box placed by hand, in pixels of this area.</summary>
    public static Box ToBox(Box area, Part p)
    {
        int x0 = area.X + (int)Math.Round(p.X * area.W), y0 = area.Y + (int)Math.Round(p.Y * area.H);
        int x1 = area.X + (int)Math.Round((p.X + p.W) * area.W), y1 = area.Y + (int)Math.Round((p.Y + p.H) * area.H);
        return new Box(x0, y0, x1 - x0, y1 - y0);
    }

    /// <summary>A box in pixels as fractions of this area.</summary>
    public static Part ToPart(Box area, Box b) =>
        new Part((b.X - area.X) / (float)Math.Max(1, area.W), (b.Y - area.Y) / (float)Math.Max(1, area.H), b.W / (float)Math.Max(1, area.W), b.H / (float)Math.Max(1, area.H));

    /// <summary>
    /// The screen laid out: the row of buttons across the top, then the shown windows below. A window placed by hand stands in
    /// its box; the others share the free space by their shapes, the map (Share 0) with the others on <paramref name="side"/>
    /// of it ("left", "right", "top", "bottom").
    /// </summary>
    public static (Box Bar, List<(Member M, Box Box)> Windows) Layout(Box screen, List<Member> members, string side)
    {
        var bar = new Box(screen.X, screen.Y, screen.W, BarHeight(screen.H));
        var area = Area(screen);
        var shown = members.FindAll(m => m.Shown && m.Full); // a normal window the player moves stays where they put it
        int map = shown.FindIndex(m => m.Share <= 0);
        if (map > 0) { var m = shown[map]; shown.RemoveAt(map); shown.Insert(0, m); }
        var hand = new List<Part>();
        var auto = new List<Member>();
        foreach (var m in shown) if (GetPart(m.Name, out var p)) hand.Add(p); else auto.Add(m);
        var places = AutoPlaces(area, auto, hand, side);
        var placed = new List<(Member, Box)>();
        int next = 0;
        foreach (var m in shown) placed.Add((m, ToBox(area, GetPart(m.Name, out var p) ? p : places[next++])));
        return (bar, placed);
    }

    // ------------------------------------------------------------------ the automatic places (version 8)

    /// <summary>The shape (width over height) and size a window wants: its own "Aspect" and "Weight", else the ones known here.</summary>
    public static (float Aspect, float Weight) ShapeOf(Member m)
    {
        var (a, w) = m.Share <= 0 ? (1.6f, 6f) : Known(m.Name);
        float ma = m.Read("Aspect", 0f), mw = m.Read("Weight", 0f);
        return (Math.Max(0.1f, Math.Min(12, ma > 0 ? ma : a)), Math.Max(0.2f, Math.Min(20, mw > 0 ? mw : w)));
    }

    private static (float, float) Known(string name)
    {
        switch (name)
        {
            case "Damage Control": return (1.5f, 3.5f);
            case "DC: Ship": return (1.3f, 2.5f);
            case "DC: Damage log": return (1f, 1.8f);
            case "DC: Status board": return (5f, 0.8f);
            case "Docking Solutions": return (1.3f, 2.5f);
            case "Virtual Displays": return (1.6f, 4f);
            case "Route Plan": return (0.9f, 2.2f);
            case "Flight Info": return (1.4f, 1.5f);
            default: return (1.4f, 2f);
        }
    }

    private static readonly Dictionary<string, Part[]> autoCache = new Dictionary<string, Part[]>(StringComparer.Ordinal);

    /// <summary>The automatic windows' boxes, on the grid, clear of those placed by hand while there is room.</summary>
    public static Part[] AutoPlaces(Box area, List<Member> auto, List<Part> hand, string side)
    {
        if (auto.Count == 0) return new Part[0];
        var shapes = auto.ConvertAll(ShapeOf);
        var key = new StringBuilder().Append(area.W).Append('x').Append(area.H).Append(side);
        for (int i = 0; i < auto.Count; i++) key.Append('|').Append(auto[i].Share <= 0 ? "map" : "").Append(shapes[i].Aspect).Append(',').Append(shapes[i].Weight);
        foreach (var h in hand) key.Append('#').Append(h.X).Append(',').Append(h.Y).Append(',').Append(h.W).Append(',').Append(h.H);
        string k = key.ToString();
        lock (autoCache)
        {
            if (autoCache.TryGetValue(k, out var was)) return was;
            if (autoCache.Count > 60) autoCache.Clear();
            return autoCache[k] = Arrange(area, auto, shapes, hand, side);
        }
    }

    private static Part[] Arrange(Box area, List<Member> auto, List<(float Aspect, float Weight)> shapes, List<Part> hand, string side)
    {
        int n = auto.Count;
        var res = new Part[n];
        if (auto[0].Share <= 0)
        {
            // the map keeps a good part of the screen however many there are beside it
            float others = 0;
            for (int i = 1; i < n; i++) others += shapes[i].Weight;
            shapes[0] = (shapes[0].Aspect, Math.Max(shapes[0].Weight, others * 0.7f));
        }
        // the free space as separate pieces, the biggest first; slivers don't count
        var grid = new Box(0, 0, Grid, Grid);
        var free = new List<Box>();
        if (hand.Count == 0) free.Add(grid);
        else
        {
            var taken = hand.ConvertAll(ToCells);
            while (free.Count < n)
            {
                var b = BiggestFree(grid, taken, 3, 3);
                if (b.W <= 0) break;
                free.Add(b);
                taken.Add(b);
            }
        }
        var groups = free.ConvertAll(f => new List<int>());
        var load = new float[free.Count];
        for (int i = 0; i < n && free.Count > 0; i++)
        {
            int to = 0;
            float best = -1;
            for (int f = 0; f < free.Count; f++)
            {
                float room = free[f].W * free[f].H / (load[f] + shapes[i].Weight);
                if (room > best) { best = room; to = f; }
            }
            groups[to].Add(i);
            load[to] += shapes[i].Weight;
        }
        for (int f = 0; f < free.Count; f++)
            if (groups[f].Count > 0 && new Packer(groups[f].ConvertAll(i => shapes[i]), area.W / (float)Math.Max(1, area.H)).Pack(free[f], groups[f][0] == 0 && auto[0].Share <= 0 ? side ?? "right" : null) is Box[] boxes)
                for (int i = 0; i < boxes.Length; i++) res[groups[f][i]] = FromCells(boxes[i]);
        // no room left: a small box over the others, each a step from the last
        for (int i = 0; i < n; i++) if (res[i].W <= 0) res[i] = FromCells(new Box(Grid - 11 - i % 5, Grid - 11 - i % 5, 10, 10));
        return res;
    }

    private static Box ToCells(Part p)
    {
        int x0 = (int)Math.Round(p.X * Grid), y0 = (int)Math.Round(p.Y * Grid);
        return new Box(x0, y0, (int)Math.Round((p.X + p.W) * Grid) - x0, (int)Math.Round((p.Y + p.H) * Grid) - y0);
    }

    private static Part FromCells(Box b) => new Part(b.X / (float)Grid, b.Y / (float)Grid, b.W / (float)Grid, b.H / (float)Grid);

    /// <summary>
    /// Fills a piece of the grid with windows, no gaps: cut in two again and again, wherever each window comes nearest to the
    /// shape and size it wants. Every way of cutting a run of windows in a piece of some size is worked out once.
    /// </summary>
    private sealed class Packer
    {
        private const int S = Grid + 1;
        private readonly int n;
        private readonly float[] aspect, sum; // sum: the weights before each window
        private readonly float cell;          // a cell's width over its height
        private readonly float[] cost;        // by first, last, width, height; 0: not worked out
        private readonly int[] choice;
        private float unit;                   // cells for a weight of 1
        private int min;

        public Packer(List<(float Aspect, float Weight)> shapes, float areaAspect)
        {
            n = shapes.Count;
            cell = areaAspect;
            aspect = new float[n];
            sum = new float[n + 1];
            for (int i = 0; i < n; i++) { aspect[i] = shapes[i].Aspect; sum[i + 1] = sum[i] + shapes[i].Weight; }
            cost = new float[n * n * S * S];
            choice = new int[n * n * S * S];
        }

        /// <summary>The boxes, in the windows' order; mapSide: the first is the map, and where the others go. Null: they don't fit.</summary>
        public Box[] Pack(Box b, string mapSide)
        {
            unit = b.W * b.H / sum[n];
            for (min = 3; min > 0; min--)
            {
                Array.Clear(cost, 0, cost.Length);
                var into = new Box[n];
                if (mapSide == null || n == 1)
                {
                    if (float.IsInfinity(Best(0, n - 1, b.W, b.H))) continue;
                    Put(0, n - 1, b, into);
                    return into;
                }
                // the map takes a corner: some of the others stand past it all along its side, the first few in the rest of its own strip
                bool across = mapSide == "top" || mapSide == "bottom", before = mapSide == "left" || mapSide == "top";
                int size = across ? b.H : b.W, other = across ? b.W : b.H, at = 0, deep = 0, under = 0;
                float best = float.PositiveInfinity;
                float Cost(int i, int j, int along, int over) => across ? Best(i, j, over, along) : Best(i, j, along, over);
                for (int k = 0; k < n; k++) // how many stand in the map's own strip
                    for (int c = min; c <= size; c++)
                    {
                        if (c == size ? k != n - 1 : k == n - 1) continue; // nothing past the map only when all are in its strip
                        float past = k == n - 1 ? 0 : Cost(k + 1, n - 1, size - c, other);
                        if (past >= best) continue;
                        for (int d = k == 0 ? other : min; d <= (k == 0 ? other : other - min); d++)
                        {
                            float v = past + Cost(0, 0, c, d) * 2 + (k == 0 ? 0 : Cost(1, k, c, other - d));
                            if (v < best) { best = v; at = c; deep = d; under = k; }
                        }
                    }
                if (at == 0) continue;
                int mapAt = before ? size - at : 0, restAt = before ? 0 : at;
                Box Piece(int a, int along, int o, int over) => across ? new Box(b.X + o, b.Y + a, over, along) : new Box(b.X + a, b.Y + o, along, over);
                into[0] = Piece(mapAt, at, 0, deep);
                if (under > 0) Put(1, under, Piece(mapAt, at, deep, other - deep), into);
                if (under < n - 1) Put(under + 1, n - 1, Piece(restAt, size - at, 0, other), into);
                return into;
            }
            return null;
        }

        private float Best(int i, int j, int w, int h)
        {
            if (w < min || h < min) return float.PositiveInfinity;
            int at = ((i * n + j) * S + w) * S + h;
            if (cost[at] > 0) return cost[at];
            float best = float.PositiveInfinity;
            int how = 0;
            if (i == j)
            {
                double shape = Math.Log(w * cell / h / aspect[i]), size = Math.Log(w * h / (unit * (sum[i + 1] - sum[i])));
                best = (float)(shape * shape + 0.7 * size * size) + 0.001f;
            }
            else
                for (int k = i; k < j; k++)
                {
                    float part = (sum[k + 1] - sum[i]) / (sum[j + 1] - sum[i]);
                    int cw = (int)Math.Round(w * part), ch = (int)Math.Round(h * part);
                    for (int d = -2; d <= 2; d++)
                    {
                        int c = cw + d;
                        if (c >= min && c <= w - min)
                        {
                            float v = Best(i, k, c, h);
                            if (v < best && (v += Best(k + 1, j, w - c, h)) < best) { best = v; how = (k * S + c) * 2 + 1; }
                        }
                        c = ch + d;
                        if (c >= min && c <= h - min)
                        {
                            float v = Best(i, k, w, c);
                            if (v < best && (v += Best(k + 1, j, w, h - c)) < best) { best = v; how = (k * S + c) * 2; }
                        }
                    }
                }
            choice[at] = how;
            return cost[at] = best;
        }

        private void Put(int i, int j, Box b, Box[] into)
        {
            if (i == j) { into[i] = b; return; }
            int how = choice[((i * n + j) * S + b.W) * S + b.H], c = how / 2 % S, k = how / 2 / S;
            if ((how & 1) != 0) { Put(i, k, new Box(b.X, b.Y, c, b.H), into); Put(k + 1, j, new Box(b.X + c, b.Y, b.W - c, b.H), into); }
            else { Put(i, k, new Box(b.X, b.Y, b.W, c), into); Put(k + 1, j, new Box(b.X, b.Y + c, b.W, b.H - c), into); }
        }
    }

    private static bool Overlap(Box a, Box b) => a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

    /// <summary>The biggest box in the area that covers none of the taken ones, at least this wide and high; W 0 when there is none.</summary>
    private static Box BiggestFree(Box area, List<Box> taken, int minW, int minH)
    {
        var xs = new List<int> { area.X, area.X + area.W };
        var ys = new List<int> { area.Y, area.Y + area.H };
        foreach (var t in taken)
        {
            foreach (int x in new[] { t.X, t.X + t.W }) if (x > area.X && x < area.X + area.W && !xs.Contains(x)) xs.Add(x);
            foreach (int y in new[] { t.Y, t.Y + t.H }) if (y > area.Y && y < area.Y + area.H && !ys.Contains(y)) ys.Add(y);
        }
        xs.Sort(); ys.Sort();
        Box best = default;
        long size = 0;
        for (int x0 = 0; x0 < xs.Count; x0++)
            for (int x1 = x0 + 1; x1 < xs.Count; x1++)
            {
                if (xs[x1] - xs[x0] < minW) continue;
                for (int y0 = 0; y0 < ys.Count; y0++)
                    for (int y1 = y0 + 1; y1 < ys.Count; y1++)
                    {
                        var b = new Box(xs[x0], ys[y0], xs[x1] - xs[x0], ys[y1] - ys[y0]);
                        if (b.H < minH || (long)b.W * b.H <= size || taken.Exists(t => Overlap(b, t))) continue;
                        best = b;
                        size = (long)b.W * b.H;
                    }
            }
        return best;
    }

    /// <summary>
    /// The row of buttons in a bar box (any pixels: the desktop's or a window's), one per plugin with its second screen
    /// on, leader first, then "Edit layout" at the right end.
    /// </summary>
    public static List<Button> Buttons(Box bar, List<Member> members)
    {
        var l = new List<Button>();
        int n = members.Count;
        if (n == 0) return l;
        int pad = Math.Max(3, bar.H / 8), w = Math.Max(20, Math.Min(260, (bar.W - pad) / (n + 1) - pad));
        for (int i = 0; i < n; i++)
            l.Add(new Button { Name = members[i].Name, Shown = members[i].Shown, Waiting = !members[i].Shown && members[i].Read("Auto", false), Box = new Box(bar.X + pad + i * (w + pad), bar.Y + pad, w, bar.H - 2 * pad) });
        int ew = Math.Min(w, Math.Max(90, bar.H * 4));
        l.Add(new Button { Name = "Edit layout", Edit = true, Shown = EditingAny, Box = new Box(bar.X + bar.W - pad - ew, bar.Y + pad, ew, bar.H - 2 * pad) });
        return l;
    }

    /// <summary>
    /// A click at x, y on the leader's own monitor's row (the same pixels as <paramref name="bar"/>): shows or hides that
    /// plugin's window, or starts / ends editing the layout. Game thread only.
    /// </summary>
    public bool Click(int x, int y, Box bar) => Click(x, y, bar, rows.Count > 0 ? rows[0].Names : null);

    /// <summary>The same on a row with these windows' buttons (null: everyone's).</summary>
    private bool Click(int x, int y, Box bar, List<string> names)
    {
        var ms = Members();
        if (names != null) ms = ms.FindAll(m => names.Contains(m.Name));
        foreach (var b in Buttons(bar, ms))
            if (b.Box.Contains(x, y))
            {
                if (b.Edit)
                {
#if !LINUX
                    if (EditingAny) EndEditAny(); else StartEdit();
#endif
                    return true;
                }
                var m = ms.Find(k => k.Name == b.Name);
                try { m?.SetShown(!m.Shown); } catch { }
                return true;
            }
        return false;
    }

    // ------------------------------------------------------------------ switching a window (version 8: one press everywhere)

    /// <summary>Its second-screen setting is on.</summary>
    public static bool IsOn(Member m) => m.Read("On", m.Wanted);

    /// <summary>A word for a settings page: off, shown, hidden, auto (comes up by itself) or waiting (no world or monitor).</summary>
    public static string StateOf(Member m) => !IsOn(m) ? "off" : !m.Wanted ? "waiting" : m.Shown ? "shown" : m.Read("Auto", false) ? "auto" : "hidden";

    /// <summary>One press: a window that is off or hidden comes up, any other is switched off (its own setting, saved). Game
    /// thread; false when its plugin is too old to be switched from here.</summary>
    public static bool Toggle(Member m)
    {
        bool has = m.Read<object>("On", null) is bool, on = IsOn(m);
        try
        {
            if (!has) { m.SetShown(!m.Shown); return m.Wanted; }
            if (on && m.Wanted && !m.Shown && !m.Read("Auto", false)) { m.SetShown(true); return true; }
            if (!m.Write("On", !on)) return false;
            if (!on) m.SetShown(true);
            return true;
        }
        catch { return false; }
    }

    /// <summary>The strip above a window (version 8): its name, previous and next monitor (none when it can't be moved), hide.</summary>
    public struct Strip { public string Name; public Box Box, Prev, Next, Hide; }

    /// <summary>A strip's height for a screen this tall.</summary>
    public static int StripHeight(int screenH) => Math.Max(24, Math.Min(40, screenH * 28 / 1080));

    /// <summary>The strip along the top of this box.</summary>
    public static Strip StripOf(Member m, Box b, int h)
    {
        int k = Math.Min(h * 9 / 5, b.W / 5), x = b.X + b.W - k;
        var s = new Strip { Name = m.Name, Box = new Box(b.X, b.Y, b.W, h), Hide = new Box(x, b.Y, k, h) };
        if (m.Read<string>("Monitor", null) == null) return s;
        s.Next = new Box(x - k, b.Y, k, h);
        s.Prev = new Box(x - 2 * k, b.Y, k, h);
        return s;
    }

    // ------------------------------------------------------------------ the monitors (version 5)

    /// <summary>A monitor: Number as in "Screen 2" (its place in Windows' list), its bounds in desktop pixels.</summary>
    public sealed class Mon
    {
#pragma warning disable CS0649 // never filled on Linux
        public string Device; public int Number; public Box Bounds; public bool Primary;
#pragma warning restore CS0649
    }

    /// <summary>Those the second screen may use: all but the game's, Windows' main one last.</summary>
    public static List<Mon> Allowed(List<Mon> all, string game)
    {
        var l = all.FindAll(m => m.Device != game && !m.Primary);
        l.AddRange(all.FindAll(m => m.Device != game && m.Primary));
        return l;
    }

    /// <summary>The first of these names that may be used, else the first monitor that may; null when there is none.</summary>
    public static Mon PickFrom(List<Mon> allowed, params string[] names)
    {
        foreach (var n in names)
            if (!string.IsNullOrEmpty(n)) { var m = allowed.Find(k => k.Device == n); if (m != null) return m; }
        return allowed.Count > 0 ? allowed[0] : null;
    }

    /// <summary>The next monitor to the right of this one, round to the first (step -1: to the left).</summary>
    public static Mon Next(List<Mon> allowed, string device, int step = 1)
    {
        if (allowed.Count == 0) return null;
        var l = new List<Mon>(allowed);
        l.Sort((a, b) => a.Bounds.X != b.Bounds.X ? a.Bounds.X.CompareTo(b.Bounds.X) : a.Bounds.Y.CompareTo(b.Bounds.Y));
        int at = l.FindIndex(m => m.Device == device);
        return l[at < 0 ? 0 : (at + step % l.Count + l.Count) % l.Count];
    }

    /// <summary>The windows on each monitor, the leader's monitor first: a window whose "Monitor" may not be used is on the leader's.</summary>
    public static List<(Mon Mon, List<Member> Members)> Group(List<Member> members, Mon leaders, List<Mon> allowed)
    {
        var l = new List<(Mon Mon, List<Member> Members)>();
        if (leaders == null || members.Count == 0) return l;
        l.Add((leaders, new List<Member>()));
        for (int i = 0; i < members.Count; i++)
        {
            string want = i == 0 ? null : members[i].Read<string>("Monitor", null);
            var on = string.IsNullOrEmpty(want) ? leaders : allowed.Find(m => m.Device == want) ?? leaders;
            int k = l.FindIndex(g => g.Mon.Device == on.Device);
            if (k < 0) { l.Add((on, new List<Member>())); k = l.Count - 1; }
            l[k].Members.Add(members[i]);
        }
        // version 7: a manager has no window, so no place or button either; a monitor with only the manager on it isn't used
        if (members[0].Manager)
        {
            foreach (var g in l) g.Members.RemoveAll(m => m.Manager);
            l.RemoveAll(g => g.Members.Count == 0);
        }
        return l;
    }

    /// <summary>The monitors the second screen may use now (never the game's); empty with one monitor, or on Linux.</summary>
    public static List<Mon> Monitors() => Allowed(AllMonitors(), GameDevice);

    /// <summary>There is a monitor for the second screen.</summary>
    public static bool Available => Monitors().Count > 0;

    /// <summary>The monitor for a window: the first of these DeviceNames that may be used (its setting, then the last it was
    /// on), else the first that may; null when there is none.</summary>
    public static Mon Pick(params string[] names) => PickFrom(Monitors(), names);

    /// <summary>For a settings page's Monitor list: Auto ("") first, then each monitor that may be used.</summary>
    public static List<KeyValuePair<string, string>> Choices()
    {
        var l = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("", "Auto (with the others)") };
        var all = Monitors();
        all.Sort((a, b) => a.Number.CompareTo(b.Number));
        foreach (var m in all) l.Add(new KeyValuePair<string, string>(m.Device, "Screen " + m.Number + ": " + m.Bounds.W + "x" + m.Bounds.H));
        return l;
    }

#if LINUX
    public static string GameDevice => null;
    private static List<Mon> AllMonitors() => new List<Mon>();
#else
    /// <summary>Asked from Windows each time: Screen.AllScreens keeps a list that can miss a monitor being plugged or unplugged.</summary>
    private static List<Mon> AllMonitors()
    {
        var l = new List<Mon>();
        try
        {
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, IntPtr r, IntPtr data) =>
            {
                var i = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                if (GetMonitorInfo(h, ref i))
                    l.Add(new Mon { Device = i.Device, Number = l.Count + 1, Primary = (i.Flags & 1) != 0, Bounds = new Box(i.Left, i.Top, i.Right - i.Left, i.Bottom - i.Top) });
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return l;
    }

    private delegate bool MonitorProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size, Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom, Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    private static IntPtr gameWindow;
    private static string gameDevice;
    private static long gameLooked;

    /// <summary>
    /// The DeviceName of the monitor the game's window is on, looked up again twice a second (minimised: where it was);
    /// Windows' main monitor while the window isn't known.
    /// </summary>
    public static string GameDevice
    {
        get
        {
            long now = DateTime.UtcNow.Ticks;
            if (gameDevice != null && Math.Abs(now - gameLooked) < TimeSpan.TicksPerSecond / 2) return gameDevice;
            gameLooked = now;
            try
            {
                if (gameWindow == IntPtr.Zero || !IsWindow(gameWindow)) gameWindow = FindGame();
                if (gameWindow != IntPtr.Zero)
                {
                    if (!IsIconic(gameWindow) || gameDevice == null) gameDevice = Screen.FromHandle(gameWindow).DeviceName;
                    return gameDevice;
                }
            }
            catch { }
            try { return Screen.PrimaryScreen?.DeviceName; } catch { return null; }
        }
    }

    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);

    /// <summary>The game's own window (not one of the plugins', which are in the same process).</summary>
    private static IntPtr FindGame()
    {
        try { return VRage.MyVRage.Platform?.Windows?.Window is Control c && c.IsHandleCreated ? c.Handle : IntPtr.Zero; } catch { return IntPtr.Zero; }
    }
#endif

    // ------------------------------------------------------------------ leading (game thread, every half second)

    /// <summary>The bar's box after the last <see cref="Lead"/> (desktop pixels), for a leader that draws it itself.</summary>
    public Box Bar { get; private set; }

    /// <summary>Always false since version 8: the hub keeps the row itself (kept for the members that ask).</summary>
    public bool BarInWindow => false;

    /// <summary>The rows of buttons after the last <see cref="Lead"/>: the leader's monitor's first.</summary>
    private readonly List<(string Device, Box Bar, List<string> Names, List<Strip> Strips)> rows = new List<(string Device, Box Bar, List<string> Names, List<Strip> Strips)>();

    /// <summary>
    /// The leader's turn: lays out every monitor in use and places every shown window, this plugin's too.
    /// <paramref name="device"/> is the leader's own monitor; when the game is on it, or it is gone, another is taken (its
    /// bounds are read here; x, y, w and h are kept for older callers, and so is <paramref name="barInWindow"/>: since
    /// version 8 the hub always keeps the row itself). Returns the members on the leader's monitor.
    /// </summary>
    public List<Member> Lead(string device, int x, int y, int w, int h, string side, bool barInWindow)
    {
        var ms = Read(false);
        var allowed = Monitors();
        var own = PickFrom(allowed, device);
        if (ms.Count == 0 || ms[0].Name != Name || own == null) { EndLead(); return new List<Member>(); }
        side = side ?? "right";
        var groups = Group(ms, own, allowed);
        if (groups.Count == 0) { EndLead(); return new List<Member>(); } // a manager with nobody to lay out
        rows.Clear();
        for (int i = 0; i < groups.Count; i++)
        {
            var (mon, on) = groups[i];
            var (bar, windows) = Layout(mon.Bounds, on, side);
            if (i == 0) Bar = bar;
            var strips = new List<Strip>();
            int sh = allowed.Count > 1 ? StripHeight(mon.Bounds.H) : 0; // one monitor: nowhere to send a window
            foreach (var (m, b) in windows)
            {
                if (sh > 0) strips.Add(StripOf(m, b, sh));
                try { m.Place(mon.Device, b.X, b.Y + sh, b.W, b.H - sh); } catch { }
            }
            rows.Add((mon.Device, bar, on.ConvertAll(m => m.Name), strips));
#if !LINUX
            ShowBar(mon.Device, mon.Bounds, bar, on, strips);
#endif
        }
#if !LINUX
        foreach (var d in new List<string>(barWins.Keys)) if (!rows.Exists(r => r.Device == d)) CloseBar(d);
#endif
        var o = own.Bounds;
        try
        {
            AppDomain.CurrentDomain.SetData(ScreenKey, own.Device + "|" + o.X + "|" + o.Y + "|" + o.W + "|" + o.H + "|0|" + DateTime.UtcNow.Ticks
                + "|" + side);
        }
        catch { }
        return groups[0].Members;
    }

    /// <summary>Every frame (game thread): clicks on the hub's own bar window and on the layout editor.</summary>
    public void Tick()
    {
#if !LINUX
        lastTick = DateTime.UtcNow.Ticks;
        if (!isPanel) HostPanels();
        while (clicks.TryDequeue(out var c))
        {
            int row = rows.FindIndex(r => r.Bar.Contains(c.X, c.Y));
            if (row >= 0) { Click(c.X, c.Y, rows[row].Bar, rows[row].Names); continue; }
            foreach (var r in rows)
            {
                int at = r.Strips.FindIndex(k => k.Box.Contains(c.X, c.Y));
                if (at < 0) continue;
                var s = r.Strips[at];
                if (s.Prev.Contains(c.X, c.Y)) MoveNext(s.Name, -1);
                else if (s.Next.Contains(c.X, c.Y)) MoveNext(s.Name);
                else if (s.Hide.Contains(c.X, c.Y)) try { Members().Find(m => m.Name == s.Name)?.SetShown(false); } catch { }
                break;
            }
        }
        while (edits.TryDequeue(out var e))
        {
            if (e.Name == null) ResetLayout();
            else if (e.Step != 0) MoveNext(e.Name, e.Step);
            else if (e.Switch) { var m = All().Find(k => k.Name == e.Name); if (m != null) Toggle(m); }
            else if (e.Clear) ClearPart(e.Name);
            else SetPart(e.Name, e.Part);
            nextEditFeed = 0; // shown at once
        }
        if (editWins.Count > 0)
        {
            bool done = false;
            foreach (var w in editWins.Values) done |= w.Gone;
            if (done) EndEdit(); // Done on one monitor ends it on all
            else if (DateTime.UtcNow.Ticks >= nextEditFeed)
            {
                nextEditFeed = DateTime.UtcNow.Ticks + TimeSpan.TicksPerSecond / 4;
                FeedEditor();
            }
        }
#endif
    }

    /// <summary>Stop leading: takes down the bar windows this plugin kept (when another leads, or its second screen goes off).</summary>
    public void EndLead()
    {
        rows.Clear();
#if !LINUX
        CloseBars();
#endif
    }

    /// <summary>
    /// Moves a window to the next monitor (step -1: the previous one): its "Monitor" setting (game thread). The leader's: the others on its monitor on
    /// Auto would follow it, so they are kept where they are first. False when there is nowhere to go or it can't be moved.
    /// </summary>
    public bool MoveNext(string name, int step = 1)
    {
#if LINUX
        return false;
#else
        var ms = Read(false);
        var allowed = Monitors();
        if (allowed.Count < 2 || ms.Count == 0) return false;
        return MoveNext(name, ms, LeadersMonitor(ms[0], allowed, out _), allowed, step);
#endif
    }

    /// <summary>The same for these members and monitors.</summary>
    public static bool MoveNext(string name, List<Member> ms, Mon leaders, List<Mon> allowed, int step = 1)
    {
        var groups = Group(ms, leaders, allowed);
        int at = groups.FindIndex(g => g.Members.Exists(m => m.Name == name));
        if (at < 0) return false;
        string here = groups[at].Mon.Device;
        var me = groups[at].Members.Find(m => m.Name == name);
        if (me.Read<string>("Monitor", null) == null) return false; // it has no such setting
        // the one the windows on Auto follow: the leader, or under a manager on Auto (version 7) the first window
        bool led = me == ms[0] || (ms[0].Manager && ms.Count > 1 && me == ms[1] && string.IsNullOrEmpty(ms[0].Read("Monitor", "")));
        if (led)
            foreach (var m in groups[at].Members)
                if (m != me && m.Read<string>("Monitor", null) != here) m.Write("Monitor", here);
        var to = Next(allowed, here, step);
        if (!me.Write("Monitor", to.Device)) return false;
        // a box placed by hand that would lie on another one there gives way: the automatic place is free
        if (to.Device != here && GetPart(name, out var mine) && groups.Exists(g => g.Mon.Device == to.Device && g.Members.Exists(m => m != me && m.Shown && GetPart(m.Name, out var p) && Overlap(ToCells(p), ToCells(mine)))))
            ClearPart(name);
        if (led) try { AppDomain.CurrentDomain.SetData(ScreenKey, null); } catch { } // where it was no longer counts
        return true;
    }

    // ------------------------------------------------------------------ the preview (version 3: every plugin's settings)

#pragma warning disable CS0649 // never filled on Linux
    /// <summary>A window on the monitor for a settings preview: fractions of the whole monitor; Custom when placed by hand.</summary>
    public sealed class PreviewBox
    {
        public string Name; public Member Member; public float X, Y, W, H; public bool Custom;
        public bool Contains(float x, float y) => x >= X && y >= Y && x <= X + W && y <= Y + H;
    }

    /// <summary>One monitor in use, for a settings page: its width over height, the row of buttons, the area below it and each
    /// shown window on it, all as fractions of the monitor (version 5).</summary>
    public sealed class ScreenPreview
    {
        public Mon Mon; public float Aspect; public PreviewBox Bar, Area; public List<PreviewBox> Boxes = new List<PreviewBox>();
        /// <summary>Everyone on this monitor, hidden ones too.</summary>
        public List<Member> Members;
        /// <summary>For a page's tabs: "Screen 2".</summary>
        public string Title => "Screen " + Mon.Number;
    }
#pragma warning restore CS0649

    /// <summary>
    /// Every monitor in use as the leader lays it out, the leader's first; empty when no second screen is on (or on Linux).
    /// <paramref name="adjust"/> may change the members first (a page showing its own window as on while its setting is
    /// still off).
    /// </summary>
    public List<ScreenPreview> Previews(Action<List<Member>> adjust = null)
    {
        var l = new List<ScreenPreview>();
#if !LINUX
        var all = Read(true);
        adjust?.Invoke(all);
        var on = all.FindAll(m => m.Wanted);
        if (on.Count == 0) return l;
        if (on[0].Manager && on.Count == 1) return l;
        if (on.Count > 1) foreach (var m in on) m.Full = true; // on the shared screen every window fills its place
        var allowed = Monitors();
        var own = LeadersMonitor(on[0], allowed, out string side);
        foreach (var (mon, ms) in Group(on, own, allowed))
        {
            var r = mon.Bounds;
            var (b, windows) = Layout(r, ms, side);
            PreviewBox F(Box x, Member m) => new PreviewBox
            {
                Name = m?.Name, Member = m, X = (x.X - r.X) / (float)r.W, Y = (x.Y - r.Y) / (float)r.H, W = x.W / (float)r.W, H = x.H / (float)r.H,
                Custom = m != null && GetPart(m.Name, out _),
            };
            var p = new ScreenPreview { Mon = mon, Aspect = r.W / (float)Math.Max(1, r.H), Bar = F(b, null), Area = F(Area(r), null), Members = ms };
            foreach (var (m, x) in windows) p.Boxes.Add(F(x, m));
            l.Add(p);
        }
#endif
        return l;
    }

    /// <summary>The leader's monitor only, as before version 5 (see <see cref="Previews"/>). False when no second screen is on.</summary>
    public bool Preview(out float monitorAspect, out PreviewBox bar, out PreviewBox area, out List<PreviewBox> boxes, Action<List<Member>> adjust = null)
    {
        var l = Previews(adjust);
        if (l.Count == 0) { monitorAspect = 16f / 9; bar = area = null; boxes = new List<PreviewBox>(); return false; }
        monitorAspect = l[0].Aspect; bar = l[0].Bar; area = l[0].Area; boxes = l[0].Boxes;
        return true;
    }

#if !LINUX
    /// <summary>The leader's monitor: the one it laid out last (fresh), else its setting, else where it says its window is, else
    /// the first that may be used; null when there is none.</summary>
    private static Mon LeadersMonitor(Member leader, List<Mon> allowed, out string side)
    {
        side = leader?.Read<string>("Side", null) ?? "right";
        string last = null;
        try
        {
            var p = (AppDomain.CurrentDomain.GetData(ScreenKey) as string)?.Split('|');
            if (p != null && p.Length >= 7 && long.TryParse(p[6], out long t) && Math.Abs(DateTime.UtcNow.Ticks - t) < TimeSpan.TicksPerSecond * 3)
            {
                last = p[0];
                if (p.Length >= 8 && p[7].Length > 0) side = p[7];
            }
        }
        catch { }
        return PickFrom(allowed, last, leader?.Read<string>("Monitor", null), leader?.Read<string>("Device", null));
    }
#endif

    // ------------------------------------------------------------------ moving and sizing (version 3: the same everywhere)

    /// <summary>
    /// Moving and sizing the windows' boxes with a mouse, in fractions of the area below the bar: drag inside a box to move
    /// it, an edge or corner to size it, on the <see cref="Grid"/>. A settings preview and the
    /// on-screen editor both use it. <see cref="Commit"/> gets the box when the mouse comes up (default: saved at once,
    /// game thread).
    /// </summary>
    public sealed class Editor
    {
        public sealed class Item { public string Name; public Part Box; public bool Custom; }

        public readonly List<Item> Items = new List<Item>();
        public Action<string, Part> Commit = SetPart;
        /// <summary>The box picked last (and being dragged while <see cref="Busy"/>).</summary>
        public string Picked;
        public bool Busy => edges != 0;
        private int edges; // 1 left, 2 right, 4 top, 8 bottom; 15 moving; 16 two fingers
        private const int Pinching = 16;
        private float downX, downY;
        private Part start;

        /// <summary>The boxes to show (kept as they are while one is being dragged).</summary>
        public void Set(IEnumerable<Item> items)
        {
            if (Busy) return;
            Items.Clear();
            Items.AddRange(items);
        }

        private Item Find(string name) => Items.Find(i => i.Name == name);

        /// <summary>Which edges a press here would take (15: the whole box), on the top-most box; 0 outside them.</summary>
        public int EdgesAt(float x, float y, float handleX, float handleY, out Item item)
        {
            item = null;
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                var b = Items[i].Box;
                if (x < b.X - handleX || x > b.X + b.W + handleX || y < b.Y - handleY || y > b.Y + b.H + handleY) continue;
                int e = 0;
                if (Math.Abs(x - b.X) <= handleX) e |= 1; else if (Math.Abs(x - (b.X + b.W)) <= handleX) e |= 2;
                if (Math.Abs(y - b.Y) <= handleY) e |= 4; else if (Math.Abs(y - (b.Y + b.H)) <= handleY) e |= 8;
                if (e == 0 && !b.Contains(x, y)) continue;
                item = Items[i];
                return e == 0 ? 15 : e;
            }
            return 0;
        }

        /// <summary>The mouse went down at x, y (fractions of the area); true when it took a box.</summary>
        public bool Down(float x, float y, float handleX, float handleY)
        {
            edges = EdgesAt(x, y, handleX, handleY, out var item);
            if (edges == 0) return false;
            Picked = item.Name;
            downX = x; downY = y; start = item.Box;
            return true;
        }

        /// <summary>The mouse moved to x, y with the button held; true when a box changed.</summary>
        public bool Move(float x, float y)
        {
            if (edges == 0 || edges == Pinching) return false;
            var item = Find(Picked);
            if (item == null) { edges = 0; return false; }
            float dx = x - downX, dy = y - downY;
            var b = start;
            if (edges == 15)
            {
                b.X = start.X + dx; b.Y = start.Y + dy;
                b.X = Snap(Math.Max(0, Math.Min(1 - b.W, b.X))); b.Y = Snap(Math.Max(0, Math.Min(1 - b.H, b.Y)));
            }
            else
            {
                float l = start.X, t = start.Y, r = start.X + start.W, btm = start.Y + start.H;
                if ((edges & 1) != 0) l = Math.Max(0, Math.Min(r - MinPart, Snap(l + dx)));
                if ((edges & 2) != 0) r = Math.Min(1, Math.Max(l + MinPart, Snap(r + dx)));
                if ((edges & 4) != 0) t = Math.Max(0, Math.Min(btm - MinPart, Snap(t + dy)));
                if ((edges & 8) != 0) btm = Math.Min(1, Math.Max(t + MinPart, Snap(btm + dy)));
                b = new Part(l, t, r - l, btm - t);
            }
            b = Clamp(b);
            if (b.X == item.Box.X && b.Y == item.Box.Y && b.W == item.Box.W && b.H == item.Box.H) return false;
            item.Box = b;
            item.Custom = true;
            return true;
        }

        private float pinchX, pinchY, spreadX, spreadY;

        /// <summary>
        /// Two fingers are down (fractions of the area): they size the box the first one took, or the one under either of
        /// them. False when neither is on a box. Then <see cref="Pinch"/> as they move, and <see cref="Up"/>.
        /// </summary>
        public bool PinchDown(float ax, float ay, float bx, float by)
        {
            Item item = Busy ? Find(Picked) : null;
            if (item == null && EdgesAt(ax, ay, 0, 0, out item) == 0 && EdgesAt(bx, by, 0, 0, out item) == 0) return false;
            Picked = item.Name;
            edges = Pinching; start = item.Box;
            pinchX = (ax + bx) / 2; pinchY = (ay + by) / 2;
            spreadX = Math.Abs(ax - bx); spreadY = Math.Abs(ay - by);
            return true;
        }

        /// <summary>The two fingers moved: the box follows them, its width and height each by how far they spread that way.</summary>
        public bool Pinch(float ax, float ay, float bx, float by)
        {
            if (edges != Pinching) return false;
            var item = Find(Picked);
            if (item == null) { edges = 0; return false; }
            float w = Math.Max(MinPart, Math.Min(1, start.W + Math.Abs(ax - bx) - spreadX));
            float h = Math.Max(MinPart, Math.Min(1, start.H + Math.Abs(ay - by) - spreadY));
            float x = start.X + start.W / 2 + (ax + bx) / 2 - pinchX - w / 2, y = start.Y + start.H / 2 + (ay + by) / 2 - pinchY - h / 2;
            x = Math.Max(0, Math.Min(1 - w, x)); y = Math.Max(0, Math.Min(1 - h, y));
            float l = Snap(x), t = Snap(y);
            float right = Math.Min(1, Math.Max(l + MinPart, Snap(x + w))), bottom = Math.Min(1, Math.Max(t + MinPart, Snap(y + h)));
            var b = Clamp(new Part(l, t, right - l, bottom - t));
            if (b.X == item.Box.X && b.Y == item.Box.Y && b.W == item.Box.W && b.H == item.Box.H) return false;
            item.Box = b;
            item.Custom = true;
            return true;
        }

        /// <summary>The mouse came up: the dragged box is kept (<see cref="Commit"/>); true when one was being dragged.</summary>
        public bool Up()
        {
            if (edges == 0) return false;
            edges = 0;
            var item = Find(Picked);
            if (item != null && item.Custom) try { Commit?.Invoke(item.Name, item.Box); } catch { }
            return true;
        }

        /// <summary>The picked box nudged a cell the way of dx, dy (arrow keys) and kept.</summary>
        public bool Nudge(float dx, float dy)
        {
            var item = Find(Picked);
            if (item == null || Busy) return false;
            var b = item.Box; b.X += Math.Sign(dx) / (float)Grid; b.Y += Math.Sign(dy) / (float)Grid;
            item.Box = Clamp(b); item.Custom = true;
            try { Commit?.Invoke(item.Name, item.Box); } catch { }
            return true;
        }

        /// <summary>The picked box made bigger or smaller about its centre (the mouse wheel) and kept.</summary>
        public bool Scale(float factor)
        {
            var item = Find(Picked);
            if (item == null || Busy) return false;
            var b = item.Box;
            float d = (factor > 1 ? 1f : -1f) / Grid; // a cell on every side
            if (d < 0 && (b.W + 2 * d < MinPart || b.H + 2 * d < MinPart)) return false;
            b.X -= d; b.Y -= d; b.W += 2 * d; b.H += 2 * d;
            if (b.X < 0) { b.W += b.X; b.X = 0; }
            if (b.Y < 0) { b.H += b.Y; b.Y = 0; }
            b.W = Math.Min(b.W, 1 - b.X); b.H = Math.Min(b.H, 1 - b.Y);
            item.Box = Clamp(b); item.Custom = true;
            try { Commit?.Invoke(item.Name, item.Box); } catch { }
            return true;
        }
    }

    private const string EditingKey = "Protogen.SecondScreen.Hub.Editing";

    /// <summary>The layout is being edited on the second screen (by any plugin).</summary>
    public static bool EditingAny
    {
        get { try { return AppDomain.CurrentDomain.GetData(EditingKey) is string s && s.Length > 0; } catch { return false; } }
    }

    /// <summary>The preview's windows as the editor's items (fractions of the area below the bar).</summary>
    public static List<Editor.Item> EditorItems(PreviewBox area, List<PreviewBox> boxes)
    {
        var l = new List<Editor.Item>();
        if (area == null) return l;
        foreach (var b in boxes)
        {
            float y0 = Math.Max(b.Y, area.Y), y1 = b.Y + b.H; // a window that also takes the bar's strip: its box starts below it
            l.Add(new Editor.Item
            {
                Name = b.Name, Custom = b.Custom,
                Box = new Part((b.X - area.X) / area.W, (y0 - area.Y) / area.H, b.W / area.W, (y1 - y0) / area.H),
            });
        }
        return l;
    }

#if LINUX
    // no WinForms on Linux: no bar window and no editor on the second screen (the settings previews still work)
    public bool StartEdit() => false;
    public void EndEdit() { }
    public void EndEditAny() { }
    public bool Editing => false;
#else
    // ------------------------------------------------------------------ the bar window (when the leader's window isn't up)

    /// <summary>
    /// A window of the hub's on its own thread (version 9). The game thread never waits for it: what is asked of it before it is
    /// up (<see cref="Do"/>) is done as it comes up, the last asked only, and one closed before then closes at once.
    /// </summary>
    private sealed class Opened<T> where T : Form
    {
        private readonly object gate = new object();
        private readonly Action<T> shut;
        private T win;            // these three: under the gate
        private Action<T> first;
        private bool closed;
        private volatile bool gone;
        private long failedAt;

        /// <summary>It has closed, or never came up.</summary>
        public bool Gone => gone;
        /// <summary>The window, once it is up (it may have closed since: <see cref="Gone"/>).</summary>
        public T Up { get { lock (gate) return win; } }
        /// <summary>It ended with an error; it wasn't closed.</summary>
        public bool Failed => Interlocked.Read(ref failedAt) != 0;
        /// <summary>It failed less than five seconds ago: not worth another try yet.</summary>
        public bool JustFailed => Interlocked.Read(ref failedAt) is long t && t != 0 && Math.Abs(DateTime.UtcNow.Ticks - t) < 5 * TimeSpan.TicksPerSecond;

        public Opened(string name, Func<T> make, Action<T> shut)
        {
            this.shut = shut;
            var t = new Thread(() =>
            {
                try
                {
                    var f = make();
                    f.FormClosed += (s, e) => gone = true;
                    f.Shown += (s, e) =>
                    {
                        Action<T> a; bool c;
                        lock (gate) { win = f; a = first; first = null; c = closed; }
                        if (c) shut(f); else a?.Invoke(f);
                    };
                    Application.Run(f);
                }
                catch (Exception e) { Interlocked.Exchange(ref failedAt, DateTime.UtcNow.Ticks); Say(name + " failed: " + e.Message); }
                gone = true;
            }) { IsBackground = true, Name = name };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        public void Do(Action<T> a)
        {
            T f;
            lock (gate) { f = win; if (f == null) { first = a; return; } }
            a(f);
        }

        public void Shut()
        {
            T f;
            lock (gate) { closed = true; first = null; f = win; }
            gone = true;
            if (f != null) try { shut(f); } catch { }
        }
    }

    private readonly Dictionary<string, Opened<BarWindow>> barWins = new Dictionary<string, Opened<BarWindow>>(); // by monitor
    private readonly ConcurrentQueue<Point> clicks = new ConcurrentQueue<Point>();
    private string entryBar; // the monitor whose row is the second screen's one entry in Alt+Tab and the taskbar (version 10)

    private void ShowBar(string device, Box screen, Box bar, List<Member> ms, List<Strip> strips)
    {
        // the row that stood for them all in Alt+Tab has gone: this one is opened again as that
        if (entryBar == null && barWins.ContainsKey(device)) CloseBar(device);
        if (!barWins.TryGetValue(device, out var barWin) || barWin.Gone)
        {
            if (barWin != null && barWin.JustFailed) return;
            if (entryBar == null || !barWins.ContainsKey(entryBar)) entryBar = device;
            bool entry = entryBar == device;
            barWins[device] = barWin = new Opened<BarWindow>("Protogen second screen bar", () => new BarWindow(clicks, entry), f => f.Shut());
        }
        Box In(Box b) => new Box(b.X - screen.X, b.Y - screen.Y, b.W, b.H);
        var row = In(bar);
        var buttons = Buttons(row, ms);
        var over = strips.ConvertAll(s => new Strip { Name = s.Name, Box = In(s.Box), Hide = In(s.Hide), Prev = s.Prev.W > 0 ? In(s.Prev) : s.Prev, Next = s.Next.W > 0 ? In(s.Next) : s.Next });
        barWin.Do(f => f.Show(screen, row, buttons, over));
    }

    private void CloseBar(string device)
    {
        if (!barWins.TryGetValue(device, out var b)) return;
        barWins.Remove(device);
        if (entryBar == device) entryBar = null;
        try { b.Shut(); } catch { }
    }

    private void CloseBars()
    {
        foreach (var d in new List<string>(barWins.Keys)) CloseBar(d);
    }

    /// <summary>Closes a window of the hub's by itself when its plugin hasn't updated it for four seconds: it isn't being
    /// updated any more (the world was left), so nobody else would (version 6; the window's own thread).</summary>
    private static void CloseWhenLeft(Form f, Func<long> fed)
    {
        var timer = new System.Windows.Forms.Timer { Interval = 500 };
        timer.Tick += (s, e) => { if (DateTime.UtcNow.Ticks - fed() > 4 * TimeSpan.TicksPerSecond) { timer.Stop(); f.Close(); } };
        f.FormClosed += (s, e) => timer.Dispose();
        timer.Start();
    }

    /// <summary>The row of buttons across the top of a monitor and the strip above each window, on its own thread: one window
    /// the size of the monitor, cut (its Region) to just those, so everything else shows and is clicked through it.</summary>
    private sealed class BarWindow : Form
    {
        private readonly ConcurrentQueue<Point> clicks;
        private List<Button> buttons = new List<Button>(); // these four: the window's own thread
        private List<Strip> strips = new List<Strip>();
        private Box row;
        private string cut = "";
        private long fed = DateTime.UtcNow.Ticks; // the last Show
        private readonly bool entry;

        /// <summary><paramref name="entry"/>: the whole second screen's one entry in Alt+Tab and the taskbar (version 10).</summary>
        public BarWindow(ConcurrentQueue<Point> clicks, bool entry)
        {
            this.clicks = clicks;
            this.entry = entry;
            CloseWhenLeft(this, () => Interlocked.Read(ref fed));
            FormBorderStyle = FormBorderStyle.None;
            MinimizeBox = false; // its taskbar button must not put the row away
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(14, 18, 24);
            Text = "Protogen Systems - second screen";
            DoubleBuffered = true;
            Bounds = new Rectangle(-10000, -10000, 10, 10);
            HandleCreated += (s, e) => TouchReady(this);
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle = Listed(cp.ExStyle, !entry); return cp; }
        }

        /// <summary>Picked in Alt+Tab or the taskbar (a click on it never activates it): every window comes to the front.</summary>
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (entry) RaiseAll(Handle);
        }

        protected override void WndProc(ref Message m)
        {
            if (PointerMessage(this, ref m, (id, k, at) => { if (k == TouchKind.Down) clicks.Enqueue(new Point(Left + at.X, Top + at.Y)); })) return;
            base.WndProc(ref m);
        }

        /// <summary>Any thread: stand on this monitor (desktop pixels) with this row, its buttons and these strips (in it).</summary>
        public void Show(Box screen, Box bar, List<Button> list, List<Strip> over)
        {
            Interlocked.Exchange(ref fed, DateTime.UtcNow.Ticks);
            try
            {
                BeginInvoke(new Action(() =>
                {
                    buttons = list; strips = over; row = bar;
                    var key = new StringBuilder().Append(bar.W).Append(',').Append(bar.H);
                    foreach (var s in over) key.Append('|').Append(s.Box.X).Append(',').Append(s.Box.Y).Append(',').Append(s.Box.W).Append(',').Append(s.Box.H);
                    if (key.ToString() != cut)
                    {
                        cut = key.ToString();
                        var r = new Region(new Rectangle(bar.X, bar.Y, bar.W, bar.H));
                        foreach (var s in over) r.Union(new Rectangle(s.Box.X, s.Box.Y, s.Box.W, s.Box.H));
                        var was = Region;
                        Region = r;
                        was?.Dispose();
                    }
                    var at = new Rectangle(screen.X, screen.Y, screen.W, screen.H);
                    if (Bounds != at) Bounds = at;
                    Invalidate();
                }));
            }
            catch { }
        }

        public void Shut()
        {
            try { BeginInvoke(new Action(Close)); } catch { }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            clicks.Enqueue(new Point(Left + e.X, Top + e.Y));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            DrawBarBack(g, new Rectangle(row.X, row.Y, row.W, row.H));
            if (!EditingAny) foreach (var b in buttons) DrawButton(g, b); // the editor over it is see-through
            foreach (var s in strips) DrawStrip(g, s);
        }
    }

    // ------------------------------------------------------------------ one look (version 4): the frame, the row, the buttons

    /// <summary>The second screen's colours: behind everything, a thin line, the accent, what is picked, and text.</summary>
    public static readonly Color Back = Color.FromArgb(6, 10, 16), Line = Color.FromArgb(38, 84, 108), Accent = Color.FromArgb(92, 214, 255),
        Hot = Color.FromArgb(255, 191, 90), Ink = Color.FromArgb(222, 240, 250), Dim = Color.FromArgb(120, 142, 158);

    /// <summary>A box with its top-left and bottom-right corners cut.</summary>
    public static GraphicsPath CutBox(RectangleF r, float cut)
    {
        cut = Math.Max(0.5f, Math.Min(cut, Math.Min(r.Width, r.Height) / 3));
        var p = new GraphicsPath();
        p.AddPolygon(new[]
        {
            new PointF(r.X + cut, r.Y), new PointF(r.Right, r.Y), new PointF(r.Right, r.Bottom - cut),
            new PointF(r.Right - cut, r.Bottom), new PointF(r.X, r.Bottom), new PointF(r.X, r.Y + cut),
        });
        return p;
    }

    /// <summary>
    /// The border every window on the second screen draws last, over its own picture (its pixels; below the row of buttons
    /// when it draws that): a dark margin, a thin line with two cut corners, and bright brackets at the corners.
    /// </summary>
    public static void DrawFrame(Graphics g, Rectangle r) => DrawFrame(g, r, Accent, Line, 4);

    /// <summary>The same border in other colours; margin: how far in from the edge the line stands (what is outside it is dark).</summary>
    public static void DrawFrame(Graphics g, Rectangle r, Color accent, Color line, int margin)
    {
        if (r.Width < 24 || r.Height < 24) return;
        var st = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var b = new RectangleF(r.X + margin + 0.5f, r.Y + margin + 0.5f, r.Width - 2 * margin - 1, r.Height - 2 * margin - 1);
            float cut = Math.Max(6, Math.Min(16, Math.Min(b.Width, b.Height) / 16)), arm = Math.Max(10, Math.Min(46, Math.Min(b.Width, b.Height) / 7));
            using (var path = CutBox(b, cut))
            {
                if (margin > 0)
                    using (var outside = new GraphicsPath(FillMode.Alternate))
                    using (var back = new SolidBrush(Back))
                    {
                        outside.AddRectangle(r);
                        outside.AddPath(path, false);
                        g.FillPath(back, outside);
                    }
                using (var pen = new Pen(line, 1)) g.DrawPath(pen, path);
            }
            using (var glow = new Pen(Color.FromArgb(46, accent), 5))
            using (var pen = new Pen(accent, 2))
            {
                foreach (var p in new[] { glow, pen })
                {
                    g.DrawLines(p, new[] { new PointF(b.X, b.Y + cut + arm), new PointF(b.X, b.Y + cut), new PointF(b.X + cut, b.Y), new PointF(b.X + cut + arm, b.Y) });
                    g.DrawLines(p, new[] { new PointF(b.Right, b.Bottom - cut - arm), new PointF(b.Right, b.Bottom - cut), new PointF(b.Right - cut, b.Bottom), new PointF(b.Right - cut - arm, b.Bottom) });
                }
                float small = arm / 2;
                g.DrawLines(pen, new[] { new PointF(b.Right - small, b.Y), new PointF(b.Right, b.Y), new PointF(b.Right, b.Y + small) });
                g.DrawLines(pen, new[] { new PointF(b.X, b.Bottom - small), new PointF(b.X, b.Bottom), new PointF(b.X + small, b.Bottom) });
            }
        }
        finally { g.Restore(st); }
    }

    /// <summary>Behind the row of buttons.</summary>
    public static void DrawBarBack(Graphics g, Rectangle r)
    {
        using (var back = new SolidBrush(Back)) g.FillRectangle(back, r);
        using (var pen = new Pen(Line, 1)) g.DrawLine(pen, r.X, r.Bottom - 1, r.Right, r.Bottom - 1);
    }

    /// <summary>One button of the row, in the window's pixels: lit while that plugin's window is up; the editor's in amber.</summary>
    public static void DrawButton(Graphics g, Button b)
        => DrawKey(g, new Rectangle(b.Box.X, b.Box.Y, b.Box.W, b.Box.H), b.Edit ? (b.Shown ? "DONE" : "EDIT LAYOUT") : b.Name.ToUpperInvariant() + (b.Waiting ? "  \u00B7 AUTO" : ""),
            b.Shown, b.Edit ? Hot : Accent, b.Edit ? (Color?)null : b.Shown ? Accent : b.Waiting ? Hot : Color.FromArgb(70, 84, 96));

    private static void DrawStrip(Graphics g, Strip s)
    {
        var r = new Rectangle(s.Box.X, s.Box.Y, s.Box.W, s.Box.H);
        using (var back = new SolidBrush(Back)) g.FillRectangle(back, r);
        int end = s.Prev.W > 0 ? s.Prev.X : s.Hide.X;
        using (var f = new Font("Segoe UI", Math.Max(9, r.Height * 0.46f), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var tb = new SolidBrush(Dim))
        using (var fmt = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            g.DrawString(s.Name.ToUpperInvariant(), f, tb, new RectangleF(r.X + r.Height * 0.35f, r.Y, Math.Max(1, end - r.X - r.Height * 0.5f), r.Height), fmt);
        DrawIconKey(g, s.Prev, Glyph.Prev);
        DrawIconKey(g, s.Next, Glyph.Next);
        DrawIconKey(g, s.Hide, Glyph.Close);
    }

    private enum Glyph { Prev, Next, Close }

    /// <summary>A small key with an arrow or a cross on it.</summary>
    private static void DrawIconKey(Graphics g, Box b, Glyph icon)
    {
        if (b.W < 8 || b.H < 8) return;
        var c = icon == Glyph.Close ? Dim : Accent;
        float x = b.X + 2, y = b.Y + 2, w = b.W - 4, h = b.H - 4, cx = x + w / 2, cy = y + h / 2, u = Math.Min(w, h) * 0.26f;
        using (var path = CutBox(new RectangleF(x, y, w, h), h * 0.28f))
        using (var fill = new SolidBrush(Color.FromArgb(14, 20, 28)))
        using (var edge = new Pen(Color.FromArgb(110, c), 1)) { g.FillPath(fill, path); g.DrawPath(edge, path); }
        if (icon == Glyph.Close)
            using (var pen = new Pen(c, Math.Max(1.5f, h * 0.08f))) { g.DrawLine(pen, cx - u, cy - u, cx + u, cy + u); g.DrawLine(pen, cx - u, cy + u, cx + u, cy - u); }
        else
        {
            float d = icon == Glyph.Prev ? -u : u;
            using (var full = new SolidBrush(c)) g.FillPolygon(full, new[] { new PointF(cx + d, cy), new PointF(cx - d * 0.7f, cy - u), new PointF(cx - d * 0.7f, cy + u) });
        }
    }

    /// <summary>A key with cut corners: lit or not, in this colour, with a light at its left when given one.</summary>
    private static void DrawKey(Graphics g, Rectangle r, string text, bool lit, Color c, Color? light)
    {
        if (r.Width < 8 || r.Height < 8) return;
        var st = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = CutBox(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), r.Height * 0.28f))
            using (var fill = new SolidBrush(lit ? Color.FromArgb(46, c) : Color.FromArgb(14, 20, 28)))
            using (var edge = new Pen(lit ? c : Color.FromArgb(110, c), 1))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }
            float at = r.X + r.Height * 0.35f;
            if (light != null)
            {
                float h = r.Height * 0.4f, w = Math.Max(3, r.Height * 0.12f);
                using (var lamp = new SolidBrush(light.Value)) g.FillRectangle(lamp, at, r.Y + (r.Height - h) / 2, w, h);
                at += w;
            }
            using var f = new Font("Segoe UI", Math.Max(8, r.Height * 0.38f), FontStyle.Bold, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(lit ? Ink : Dim);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            if (light == null) at = r.X + r.Height * 0.1f;
            g.DrawString(text, f, tb, new RectangleF(at, r.Y, Math.Max(1, r.Right - r.Height * (light == null ? 0.1f : 0.2f) - at), r.Height), fmt);
        }
        finally { g.Restore(st); }
    }

    // ------------------------------------------------------------------ touch (version 4: every window on the second screen)

    public enum TouchKind : byte { Down, Move, Up, Lost }

    [DllImport("user32.dll")] private static extern bool GetPointerType(uint pointerId, out int pointerType);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetProp(IntPtr hWnd, string lpString, IntPtr hData);
    [DllImport("user32.dll")] private static extern IntPtr GetMessageExtraInfo();

    /// <summary>Once the window's handle exists: no press-and-hold ring, flicks or tap marks from Windows' touch service;
    /// and it is marked as the second screen's (version 10).</summary>
    public static void TouchReady(Form w)
    {
        try { SetProp(w.Handle, "MicrosoftTabletPenServiceProperty", (IntPtr)0x00010019); SetProp(w.Handle, OursProp, (IntPtr)1); } catch { }
    }

    // ------------------------------------------------------------------ one entry in Alt+Tab (version 10)

    private const string OursProp = "Protogen.SecondScreen";
    private const int NoActivate = 0x08000000, AppWindow = 0x00040000, ToolWindow = 0x00000080;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr hWnd, string lpString);
    [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr hWnd, out int processId);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int index);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int w, int h, uint flags);
    private delegate bool WindowProc(IntPtr hWnd, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowProc proc, IntPtr data);

    /// <summary>
    /// The extended style for a window's CreateParams: it never takes the focus from the game. While it fills its place
    /// (<paramref name="fills"/>) it isn't in Alt+Tab or the taskbar: the row of buttons is there for them all. As a normal window it is.
    /// </summary>
    public static int Listed(int exStyle, bool fills) => (exStyle & ~(AppWindow | ToolWindow)) | NoActivate | (fills ? ToolWindow : AppWindow);

    /// <summary>After an open window went from filling its place to a normal window or back (its own thread): the taskbar only
    /// looks at the style of a window as it appears.</summary>
    public static void Relist(Form w)
    {
        try { if (w.IsHandleCreated && w.Visible) { w.Hide(); w.Show(); } } catch { }
    }

    /// <summary>Every second screen window that fills its place, to the front: just under the rows, the first of which is this one.</summary>
    private static void RaiseAll(IntPtr row)
    {
        try
        {
            int me;
            using (var p = System.Diagnostics.Process.GetCurrentProcess()) me = p.Id;
            var panels = new List<IntPtr>();
            var others = new List<IntPtr>();
            EnumWindows((h, d) =>
            {
                GetWindowThreadProcessId(h, out int of);
                if (of != me || h == row || !IsWindowVisible(h) || GetProp(h, OursProp) == IntPtr.Zero) return true;
                int style = GetWindowLong(h, -20); // GWL_EXSTYLE
                if ((style & ToolWindow) == 0 || (style & 8) != 0) return true; // a normal window has its own entry; the editor is on top anyway
                (Control.FromHandle(h) is BarWindow ? others : panels).Add(h);
                return true;
            }, IntPtr.Zero);
            var under = row;
            others.AddRange(panels);
            foreach (var h in others) if (SetWindowPos(h, under, 0, 0, 0, 0, 0x0013)) under = h; // no move, no size, no activation
        }
        catch { }
    }

    /// <summary>
    /// First thing in a window's WndProc; true: handled, don't pass it on. Fingers and pens go to <paramref name="touch"/>
    /// (pointer id, what it did, where in the window; null: they are only kept from the game), so Windows makes no mouse
    /// input out of them, and a click or touch never takes the focus from the game. A real mouse comes as before.
    /// </summary>
    public static bool PointerMessage(Form w, ref Message m, Action<int, TouchKind, Point> touch)
    {
        switch (m.Msg)
        {
            case 0x0021: m.Result = (IntPtr)3; return true; // WM_MOUSEACTIVATE: MA_NOACTIVATE
            case 0x024B: m.Result = (IntPtr)3; return true; // WM_POINTERACTIVATE: PA_NOACTIVATE
            case 0x0245: case 0x0246: case 0x0247: case 0x024C: // WM_POINTERUPDATE, DOWN, UP, CAPTURECHANGED
                int id = (int)((long)m.WParam & 0xFFFF);
                if (!GetPointerType((uint)id, out int type) || (type != 2 && type != 3)) return false; // PT_TOUCH, PT_PEN
                long lp = (long)m.LParam;
                var kind = m.Msg == 0x0246 ? TouchKind.Down : m.Msg == 0x0245 ? TouchKind.Move : m.Msg == 0x0247 ? TouchKind.Up : TouchKind.Lost;
                try { touch?.Invoke(id, kind, m.Msg == 0x024C ? Point.Empty : w.PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)))); } catch { }
                m.Result = IntPtr.Zero;
                return true;
        }
        // mouse messages Windows still made out of a touch
        return m.Msg >= 0x0200 && m.Msg <= 0x020E && ((long)GetMessageExtraInfo() & 0xFFFFFF00L) == 0xFF515700L;
    }

    // ------------------------------------------------------------------ editing on the second screen (version 3)

    private readonly Dictionary<string, Opened<EditWindow>> editWins = new Dictionary<string, Opened<EditWindow>>(); // by monitor
    private long nextEditFeed, lastTick;
    private struct EditOp { public string Name; public Part Part; public bool Clear, Switch; public int Step; }
    private readonly ConcurrentQueue<EditOp> edits = new ConcurrentQueue<EditOp>();

    private void SetEditing(bool on)
    {
        try
        {
            if (on) AppDomain.CurrentDomain.SetData(EditingKey, Name);
            else if (AppDomain.CurrentDomain.GetData(EditingKey) as string == Name) AppDomain.CurrentDomain.SetData(EditingKey, null);
        }
        catch { }
    }

    /// <summary>This plugin's overlay is up.</summary>
    public bool Editing => editWins.Count > 0;

    /// <summary>
    /// Puts the layout editor over every monitor in use (game thread): each shown window as a box to drag or size, with keys to
    /// move it to another monitor or switch it off; the list of all windows, Reset and Done at the top. It takes no focus from
    /// the game. False when there is no monitor for it, or while this plugin isn't running (no world: nothing would work it).
    /// </summary>
    public bool StartEdit()
    {
        if (Math.Abs(DateTime.UtcNow.Ticks - lastTick) > 2 * TimeSpan.TicksPerSecond) return false;
        if (Editing)
        {
            bool left = !EditingAny;
            foreach (var w in editWins.Values) left |= w.Gone;
            if (!left) return true;
            EndEdit(); // it closed by itself: opened again
        }
        if (EditingAny) return false; // another plugin's overlay is up
        SetEditing(true);
        FeedEditor();
        if (!Editing) SetEditing(false);
        return Editing;
    }

    /// <summary>Takes this plugin's editor down.</summary>
    public void EndEdit()
    {
        foreach (var w in editWins.Values) try { w.Shut(); } catch { }
        editWins.Clear();
        SetEditing(false);
    }

    /// <summary>Ends editing, whichever plugin's overlay it is (its own Tick sees the flag go and closes it).</summary>
    public void EndEditAny()
    {
        if (Editing) { EndEdit(); return; }
        try { AppDomain.CurrentDomain.SetData(EditingKey, null); } catch { }
    }

    /// <summary>An overlay on each monitor in use, with its windows as they are now; those no longer in use close.</summary>
    private void FeedEditor()
    {
        var free = EditingAny ? Monitors() : new List<Mon>(); // the flag gone: ended from another plugin's row
        if (free.Count == 0) { EndEdit(); return; }
        var l = Previews();
        if (l.Count == 0) // every window is off: one empty monitor, to switch them on again from
        {
            var m = free.Find(k => editWins.ContainsKey(k.Device)) ?? free[0];
            var r = m.Bounds; var a = Area(r);
            l.Add(new ScreenPreview { Mon = m, Area = new PreviewBox { Y = (a.Y - r.Y) / (float)r.H, W = 1, H = a.H / (float)r.H } });
        }
        bool several = free.Count > 1;
        var all = All().ConvertAll(m => new KeyValuePair<string, string>(m.Name, StateOf(m)));
        foreach (var d in new List<string>(editWins.Keys))
            if (!l.Exists(p => p.Mon.Device == d)) { var old = editWins[d]; editWins.Remove(d); try { old.Shut(); } catch { } }
        foreach (var p in l)
        {
            var r = new Rectangle(p.Mon.Bounds.X, p.Mon.Bounds.Y, p.Mon.Bounds.W, p.Mon.Bounds.H);
            if (!editWins.TryGetValue(p.Mon.Device, out var w))
            {
                w = new Opened<EditWindow>("Protogen second screen editor", () => new EditWindow(r, edits, () => SetEditing(false)), f => f.Shut());
                editWins[p.Mon.Device] = w;
            }
            var area = p.Area; var items = EditorItems(p.Area, p.Boxes);
            w.Do(f => f.Feed(r, area, items, several, all));
        }
    }

    /// <summary>
    /// The editor over the second screen, on its own thread: a dark veil with each shown window as a box on the grid, and Displays (every window's switch), Reset layout and
    /// Done along the top. Changes go to the game thread through the queue (saved there).
    /// </summary>
    private sealed class EditWindow : Form
    {
        private readonly ConcurrentQueue<EditOp> edits;
        private readonly Editor editor = new Editor();
        private volatile bool shut; // closed by the hub, which ends the editing itself
        private long fed = DateTime.UtcNow.Ticks; // the last Feed
        private Rectangle bounds;
        private PreviewBox area;
        private Rectangle resetBtn, doneBtn, listBtn;
        private List<KeyValuePair<string, string>> all = new List<KeyValuePair<string, string>>(); // every window and its state
        private bool listOpen;
        private bool several;
        private long keepUntil; // just let go: the game thread hasn't saved the box yet, so its older boxes are skipped

        /// <summary><paramref name="left"/>: it closed by itself (Done, or its plugin stopped updating it), on its own thread.
        /// The editing ends there and then: with no world no Tick would come to end it.</summary>
        public EditWindow(Rectangle bounds, ConcurrentQueue<EditOp> edits, Action left)
        {
            CloseWhenLeft(this, () => Interlocked.Read(ref fed));
            this.edits = edits;
            this.bounds = bounds;
            editor.Commit = (n, p) => edits.Enqueue(new EditOp { Name = n, Part = p });
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(8, 10, 14);
            Opacity = 0.82;
            TopMost = true;
            Text = "Protogen Systems - second screen layout";
            DoubleBuffered = true;
            Bounds = bounds;
            FormClosed += (s, e) => { if (!shut) left(); };
            HandleCreated += (s, e) => TouchReady(this);
        }

        protected override bool ShowWithoutActivation => true;

        protected override void WndProc(ref Message m)
        {
            if (PointerMessage(this, ref m, Touch)) return;
            base.WndProc(ref m);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x00000008 /* WS_EX_TOPMOST */ | 0x00000080 /* WS_EX_TOOLWINDOW */;
                return cp;
            }
        }

        /// <summary>Any thread: the monitor, the area below the bar and the windows (kept while one is being dragged).</summary>
        public void Feed(Rectangle b, PreviewBox a, List<Editor.Item> items, bool several, List<KeyValuePair<string, string>> all)
        {
            Interlocked.Exchange(ref fed, DateTime.UtcNow.Ticks);
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (b != bounds) { bounds = b; Bounds = b; }
                    area = a;
                    this.several = several;
                    this.all = all;
                    if (editor.Busy || DateTime.UtcNow.Ticks < keepUntil) return;
                    editor.Set(items);
                    Invalidate();
                }));
            }
            catch { }
        }

        public void Shut()
        {
            shut = true;
            try { BeginInvoke(new Action(Close)); } catch { }
        }

        private RectangleF AreaPx => area == null ? new RectangleF(0, 0, ClientSize.Width, ClientSize.Height)
            : new RectangleF(area.X * ClientSize.Width, area.Y * ClientSize.Height, area.W * ClientSize.Width, area.H * ClientSize.Height);

        private void ToArea(Point p, out float fx, out float fy)
        {
            var a = AreaPx;
            fx = (p.X - a.X) / Math.Max(1, a.Width);
            fy = (p.Y - a.Y) / Math.Max(1, a.Height);
        }

        private float HandleX => 10f / Math.Max(1, AreaPx.Width);
        private float HandleY => 10f / Math.Max(1, AreaPx.Height);

        /// <summary>The picked box in the window's pixels, with room for its edge: only that is painted again as it moves.</summary>
        private Rectangle PickedPx()
        {
            var it = editor.Items.Find(i => i.Name == editor.Picked);
            if (it == null) return Rectangle.Empty;
            var a = AreaPx;
            var r = Rectangle.Ceiling(new RectangleF(a.X + it.Box.X * a.Width, a.Y + it.Box.Y * a.Height, it.Box.W * a.Width, it.Box.H * a.Height));
            r.Inflate(8, 8);
            return r;
        }

        private void Changed(Rectangle was)
        {
            Invalidate(was);
            Invalidate(PickedPx());
        }

        private bool keyed; // the last press was on a box's key: a second one isn't a double-click on the box

        private Rectangle BoxPx(Editor.Item it)
        {
            var a = AreaPx;
            return Rectangle.Round(new RectangleF(a.X + it.Box.X * a.Width, a.Y + it.Box.Y * a.Height, it.Box.W * a.Width, it.Box.H * a.Height));
        }

        /// <summary>The keys along the bottom of a box: previous and next monitor (with several to use), and off.</summary>
        private void Keys(Rectangle r, out Rectangle prev, out Rectangle next, out Rectangle off)
        {
            int n = several ? 3 : 1, gap = 6, w = Math.Min(64, (r.Width - 32) / n - gap), h = Math.Min(40, r.Height / 3), y = r.Bottom - h - 14, x = r.X + (r.Width - n * (w + gap) + gap) / 2;
            prev = next = Rectangle.Empty;
            if (several) { prev = new Rectangle(x, y, w, h); next = new Rectangle(x + w + gap, y, w, h); x += 2 * (w + gap); }
            off = new Rectangle(x, y, w, h);
        }

        /// <summary>The list of every window, under its button: two columns of switches.</summary>
        private Rectangle ListBox(out int w, out int h)
        {
            int rows = (all.Count + 1) / 2, top = Math.Max(24, (int)AreaPx.Y);
            w = Math.Min(300, (ClientSize.Width - 40) / 2);
            h = Math.Max(26, Math.Min(46, (ClientSize.Height - top - 40) / Math.Max(1, rows)));
            return new Rectangle(ClientSize.Width - 2 * w - 24, top + 4, 2 * w + 20, rows * h + 14);
        }

        private Rectangle ListKey(int i)
        {
            var b = ListBox(out int w, out int h);
            int rows = (all.Count + 1) / 2;
            return new Rectangle(b.X + 8 + i / rows * (w + 4), b.Y + 8 + i % rows * h, w - 4, h - 4);
        }

        private bool Press(Point at, float handle)
        {
            keyed = false;
            if (doneBtn.Contains(at)) { Shut(); return false; }
            if (listBtn.Contains(at)) { listOpen = !listOpen; Invalidate(); return false; }
            if (listOpen)
            {
                var box = ListBox(out _, out _);
                if (box.Contains(at))
                {
                    for (int i = 0; i < all.Count; i++) if (ListKey(i).Contains(at)) { keepUntil = 0; edits.Enqueue(new EditOp { Name = all[i].Key, Switch = true }); break; }
                    return false;
                }
                listOpen = false;
                Invalidate();
            }
            if (resetBtn.Contains(at)) { keepUntil = 0; edits.Enqueue(new EditOp { Name = null }); return false; }
            // the keys on the boxes, the picked one's first: it is drawn on top
            var order = new List<Editor.Item>(editor.Items);
            order.Reverse();
            order.Sort((p, q) => (q.Name == editor.Picked ? 1 : 0) - (p.Name == editor.Picked ? 1 : 0));
            foreach (var it in order)
            {
                var r = BoxPx(it);
                if (!r.Contains(at)) continue;
                Keys(r, out var prev, out var next, out var off);
                bool p = prev.Contains(at), n = next.Contains(at), o = off.Contains(at);
                if (!p && !n && !o) break;
                keepUntil = 0;
                edits.Enqueue(o ? new EditOp { Name = it.Name, Switch = true } : new EditOp { Name = it.Name, Step = p ? -1 : 1 });
                lastTapTicks = 0; keyed = true;
                return false;
            }
            ToArea(at, out float fx, out float fy);
            bool took = editor.Down(fx, fy, handle / Math.Max(1, AreaPx.Width), handle / Math.Max(1, AreaPx.Height));
            Invalidate();
            return took;
        }

        private void Release()
        {
            if (!editor.Up()) return;
            keepUntil = DateTime.UtcNow.Ticks + TimeSpan.TicksPerSecond / 2;
            Invalidate();
        }

        /// <summary>Back to its automatic place: the box at this point.</summary>
        private void Automatic(Point at)
        {
            if (keyed || at.Y < AreaPx.Y || (listOpen && ListBox(out _, out _).Contains(at))) return;
            ToArea(at, out float fx, out float fy);
            if (editor.EdgesAt(fx, fy, 0, 0, out var item) == 0 || item == null) return;
            keepUntil = 0;
            edits.Enqueue(new EditOp { Name = item.Name, Clear = true });
        }

        // the fingers down, in the order they came: one drags, two size the box between them
        private readonly List<KeyValuePair<int, Point>> fingers = new List<KeyValuePair<int, Point>>();
        private bool pinched, moved;
        private Point tapAt, lastTap;
        private long lastTapTicks;

        private void Touch(int id, TouchKind kind, Point at)
        {
            int i = fingers.FindIndex(f => f.Key == id);
            switch (kind)
            {
                case TouchKind.Down:
                    if (i >= 0) fingers.RemoveAt(i);
                    fingers.Add(new KeyValuePair<int, Point>(id, at));
                    if (fingers.Count == 1) { pinched = moved = false; tapAt = at; Press(at, 22); }
                    else if (fingers.Count == 2 && !pinched) { pinched = true; TwoFingers(true); }
                    break;
                case TouchKind.Move:
                    if (i < 0) return;
                    fingers[i] = new KeyValuePair<int, Point>(id, at);
                    if (pinched) { if (fingers.Count >= 2 && i < 2) TwoFingers(false); return; }
                    // a tap wobbles: the box only follows once the finger has really moved
                    if (!moved && Math.Abs(at.X - tapAt.X) + Math.Abs(at.Y - tapAt.Y) < 10) return;
                    moved = true;
                    var was = PickedPx();
                    ToArea(at, out float fx, out float fy);
                    if (editor.Move(fx, fy)) Changed(was);
                    break;
                default:
                    if (i < 0) return;
                    fingers.RemoveAt(i);
                    if (pinched && i < 2) { Release(); if (fingers.Count == 0) pinched = false; return; }
                    if (pinched || fingers.Count > 0) return;
                    Release();
                    if (kind != TouchKind.Up || moved) { lastTapTicks = 0; return; }
                    long now = DateTime.UtcNow.Ticks;
                    if (now - lastTapTicks < TimeSpan.TicksPerSecond * 4 / 10 && Math.Abs(tapAt.X - lastTap.X) + Math.Abs(tapAt.Y - lastTap.Y) < 60) { lastTapTicks = 0; Automatic(tapAt); }
                    else { lastTapTicks = now; lastTap = tapAt; }
                    break;
            }
        }

        private void TwoFingers(bool first)
        {
            ToArea(fingers[0].Value, out float ax, out float ay);
            ToArea(fingers[1].Value, out float bx, out float by);
            if (first) { editor.PinchDown(ax, ay, bx, by); Invalidate(); return; }
            var was = PickedPx();
            if (editor.Pinch(ax, ay, bx, by)) Changed(was);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && fingers.Count == 0 && Press(e.Location, 10)) Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (fingers.Count > 0) return;
            ToArea(e.Location, out float fx, out float fy);
            if (editor.Busy) { var was = PickedPx(); if (editor.Move(fx, fy)) Changed(was); return; }
            int edges = editor.EdgesAt(fx, fy, HandleX, HandleY, out _);
            Cursor = edges == 15 ? Cursors.SizeAll : (edges & 3) != 0 && (edges & 12) != 0 ? (((edges & 1) != 0) == ((edges & 4) != 0) ? Cursors.SizeNWSE : Cursors.SizeNESW)
                : (edges & 3) != 0 ? Cursors.SizeWE : (edges & 12) != 0 ? Cursors.SizeNS : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (fingers.Count > 0 || !editor.Busy) return;
            Capture = false;
            Release();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            Automatic(e.Location);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var a = AreaPx;
            int barH = Math.Max(24, (int)a.Y);
            float px = Math.Max(11, barH * 0.42f);
            using var font = new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel);
            using var small = new Font("Segoe UI", px * 0.8f, FontStyle.Regular, GraphicsUnit.Pixel);
            // the grid
            using (var thin = new Pen(Color.FromArgb(26, 40, 52), 1))
            using (var thick = new Pen(Color.FromArgb(44, 70, 90), 1))
                for (int i = 0; i <= Grid; i++)
                {
                    var pen = i % 6 == 0 ? thick : thin;
                    float x = a.X + a.Width * i / Grid, y = a.Y + a.Height * i / Grid;
                    g.DrawLine(pen, x, a.Y, x, a.Bottom);
                    g.DrawLine(pen, a.X, y, a.Right, y);
                }
            // the top: what to do, Displays, Reset layout, Done
            int pad = Math.Max(3, barH / 8), bw = Math.Max(110, barH * 4);
            doneBtn = new Rectangle(ClientSize.Width - pad - bw, pad, bw, barH - 2 * pad);
            resetBtn = new Rectangle(doneBtn.X - pad - bw, pad, bw, barH - 2 * pad);
            listBtn = new Rectangle(resetBtn.X - pad - bw, pad, bw, barH - 2 * pad);
            DrawBarBack(g, new Rectangle(0, 0, ClientSize.Width, barH));
            DrawKey(g, listBtn, "DISPLAYS " + all.FindAll(k => k.Value != "off").Count + "/" + all.Count, listOpen, Accent, null);
            DrawKey(g, resetBtn, "RESET LAYOUT", false, Accent, null);
            DrawKey(g, doneBtn, "DONE", true, Hot, null);
            using (var hint = new SolidBrush(Ink))
                g.DrawString("Drag a window to move it, an edge or two fingers to size it. Double-tap: automatic place. Displays: switch windows on and off.",
                    small, hint, new RectangleF(pad * 3, 0, Math.Max(10, listBtn.X - pad * 6), barH), new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
            // the windows, the picked one on top
            foreach (var it in editor.Items) if (it.Name != editor.Picked) PaintItem(g, a, it, font, false);
            foreach (var it in editor.Items) if (it.Name == editor.Picked) PaintItem(g, a, it, font, true);
            if (editor.Items.Count == 0)
                using (var hint = new SolidBrush(Ink))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("Nothing is shown here. Press DISPLAYS to switch windows on.", font, hint, a, fmt);
            if (!listOpen) return;
            var list = ListBox(out _, out _);
            using (var back = new SolidBrush(Back)) g.FillRectangle(back, list);
            using (var pen = new Pen(Accent, 1)) g.DrawRectangle(pen, list);
            for (int i = 0; i < all.Count; i++)
            {
                string st = all[i].Value;
                DrawKey(g, ListKey(i), all[i].Key.ToUpperInvariant() + (st == "off" || st == "shown" ? "" : "  \u00B7 " + st.ToUpperInvariant()), st != "off", Accent,
                    st == "off" ? Color.FromArgb(70, 84, 96) : st == "shown" ? Accent : Hot);
            }
        }

        private void PaintItem(Graphics g, RectangleF a, Editor.Item it, Font font, bool picked)
        {
            PaintBox(g, a, it, font, picked);
            Keys(BoxPx(it), out var prev, out var next, out var off);
            Box B(Rectangle r) => new Box(r.X, r.Y, r.Width, r.Height);
            DrawIconKey(g, B(prev), Glyph.Prev);
            DrawIconKey(g, B(next), Glyph.Next);
            DrawKey(g, off, "OFF", false, Hot, null);
        }

        private static void PaintBox(Graphics g, RectangleF a, Editor.Item it, Font font, bool picked)
        {
            var r = Rectangle.Round(new RectangleF(a.X + it.Box.X * a.Width, a.Y + it.Box.Y * a.Height, it.Box.W * a.Width, it.Box.H * a.Height));
            var c = picked ? Hot : Accent;
            using (var fill = new SolidBrush(picked ? Color.FromArgb(58, 44, 20) : Color.FromArgb(14, 34, 50))) g.FillRectangle(fill, r);
            DrawFrame(g, r, c, Color.FromArgb(120, c), 0);
            using (var tb = new SolidBrush(Ink))
            using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(it.Name.ToUpperInvariant() + "\n" + (int)Math.Round(it.Box.W * 100) + "% x " + (int)Math.Round(it.Box.H * 100) + "%" + (it.Custom ? "" : " (automatic)"), font, tb, new Rectangle(r.X + 6, r.Y + 6, r.Width - 12, Math.Max(10, r.Height * 2 / 3 - 14)), fmt);
            using (var hb = new SolidBrush(c)) g.FillRectangle(hb, r.Right - 12, r.Bottom - 12, 8, 8);
        }
    }

    // ------------------------------------------------------------------ panels from any plugin (version 5)

    /// <summary>
    /// The panels any plugin may add, in one AppDomain list: object[] { string Name, Func&lt;bool&gt; Wanted,
    /// Action&lt;Graphics, int, int&gt; Draw, Action&lt;int, int, int&gt; Input (or null), int FramesPerSecond }. All are called on the
    /// game thread. Draw gets a cleared picture and its size. Input gets 0 down, 1 move, 2 up, and where in the picture.
    /// SecondScreenPanel.cs is the one file such a plugin copies.
    /// </summary>
    public const string PanelsKey = "Protogen.SecondScreen.Panels.1";
    /// <summary>Which copy hosts them: "name|ticks", said again while it runs.</summary>
    private const string PanelHostKey = "Protogen.SecondScreen.Panels.Host";
    /// <summary>The panels' order: after every plugin's own windows.</summary>
    public const int PanelOrder = 100;

    private readonly List<Panel> panels = new List<Panel>();
    private long nextHost;
    private bool hosting;

    /// <summary>Every frame, from Tick: the first copy running hosts the panels; another takes over when it has stopped for two seconds.</summary>
    private void HostPanels()
    {
        long now = DateTime.UtcNow.Ticks;
        if (now >= nextHost)
        {
            nextHost = now + TimeSpan.TicksPerSecond / 4;
            try
            {
                var p = (AppDomain.CurrentDomain.GetData(PanelHostKey) as string)?.Split('|');
                hosting = p == null || p.Length < 2 || p[0] == Name || !long.TryParse(p[1], out long t) || Math.Abs(now - t) > TimeSpan.TicksPerSecond * 2;
                if (hosting) AppDomain.CurrentDomain.SetData(PanelHostKey, Name + "|" + now);
            }
            catch { hosting = false; }
            if (hosting) FindPanels(); else DropPanels();
        }
        foreach (var p in panels) try { p.Update(now); } catch { }
    }

    private void FindPanels()
    {
        object[][] copy = null;
        try { if (AppDomain.CurrentDomain.GetData(PanelsKey) is List<object[]> l) lock (l) copy = l.ToArray(); } catch { }
        copy = copy ?? new object[0][];
        for (int i = panels.Count - 1; i >= 0; i--)
            if (Array.IndexOf(copy, panels[i].Entry) < 0) { panels[i].Drop(); panels.RemoveAt(i); }
        foreach (var e in copy)
        {
            if (panels.Exists(p => p.Entry == e) || e == null || e.Length < 3 || !(e[0] is string name) || !(e[1] is Func<bool> wanted) || !(e[2] is Action<Graphics, int, int> draw)) continue;
            name = name.Replace('|', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (name.Length > 40) name = name.Substring(0, 40);
            if (name.Length == 0 || Read(true).Exists(m => m.Name == name && m.Order != PanelOrder)) continue; // a plugin's own window has the name (one left by a host that stopped is replaced)
            panels.Add(new Panel(e, name, wanted, draw, e.Length > 3 ? e[3] as Action<int, int, int> : null, e.Length > 4 && e[4] is int fps ? fps : 4));
        }
    }

    private void DropPanels()
    {
        foreach (var p in panels) p.Drop();
        panels.Clear();
    }

    /// <summary>The panels' settings, Storage\Protogen\SecondScreenPanels.txt: name|on 0/1|share|monitor.</summary>
    private static string PanelsPath => LayoutPath is string p ? Path.Combine(Path.GetDirectoryName(p), "SecondScreenPanels.txt") : null;

    /// <summary>Every panel's saved settings; null when they can't be read (the file must not be written then).</summary>
    private static List<string[]> ReadPanels()
    {
        string path = PanelsPath;
        if (path == null) return null;
        var l = new List<string[]>();
        try
        {
            if (File.Exists(path))
                foreach (var line in File.ReadAllLines(path)) { var p = line.Split('|'); if (p.Length >= 4 && !line.StartsWith("#")) l.Add(p); }
        }
        catch (Exception e) { Say("the panels' settings can't be read, so the file is left as it is: " + e.Message); return null; }
        return l;
    }

    /// <summary>A panel hosted here: its window, its settings and its place among the members.</summary>
    private sealed class Panel
    {
        public readonly object[] Entry;
        private readonly string name;
        private readonly Func<bool> wanted;
        private readonly Action<Graphics, int, int> draw;
        private readonly Action<int, int, int> input;
        private readonly long every;
        private readonly SecondScreenHub hub;
        private Opened<PanelWindow> opened; // null while closed
        private Box place;
        private bool on = true, hidden, placed;
        private int share = 30, failed;
        private string monitor = "";
        private long nextPoll, nextDraw, nextFile;
        private bool loaded, unsaved; // the saved settings have been read; there are changes the file doesn't have yet
        private readonly HashSet<string> chosen = new HashSet<string>(); // changed before they were read: these stay as they are

        public Panel(object[] entry, string name, Func<bool> wanted, Action<Graphics, int, int> draw, Action<int, int, int> input, int fps)
        {
            Entry = entry; this.name = name; this.wanted = wanted; this.draw = draw; this.input = input;
            every = TimeSpan.TicksPerSecond / Math.Max(1, Math.Min(20, fps));
            Sync();
            hub = new SecondScreenHub(name, PanelOrder, Wanted, () => IsOpen, show => { hidden = !show; if (hidden) Close(); }, () => share,
                (d, x, y, w, h) => { place = new Box(x, y, w, h); placed = true; opened?.Up?.Stand(place); }, () => IsOpen, Get, Set) { isPanel = true };
            hub.Load();
        }

        private bool IsOpen => opened != null && !opened.Gone && opened.Up is PanelWindow w && !w.Gone;

        /// <summary>Reads the saved settings if they haven't been, and saves what was changed. What can't be done now is tried again in two seconds.</summary>
        private void Sync()
        {
            nextFile = DateTime.UtcNow.Ticks + 2 * TimeSpan.TicksPerSecond;
            var l = ReadPanels();
            if (l == null) return;
            if (!loaded)
            {
                loaded = true;
                var saved = l.Find(p => p[0] == name);
                if (saved != null)
                {
                    if (!chosen.Contains("On")) on = saved[1] != "0";
                    if (!chosen.Contains("Share") && int.TryParse(saved[2], out int s)) share = Math.Max(10, Math.Min(70, s));
                    if (!chosen.Contains("Monitor")) monitor = saved[3];
                }
            }
            if (!unsaved) return;
            try
            {
                l.RemoveAll(p => p[0] == name);
                l.Add(new[] { name, on ? "1" : "0", share.ToString(CultureInfo.InvariantCulture), monitor });
                WriteFile(PanelsPath, string.Join("\n", l.ConvertAll(p => string.Join("|", p))) + "\n");
                unsaved = false;
            }
            catch (Exception e) { Say("the panels' settings can't be saved: " + e.Message); }
        }

        private bool Wanted()
        {
            if (!on || !Available) return false;
            try { return wanted(); } catch { return false; }
        }

        private object Get(string key)
        {
            switch (key)
            {
                case "On": return on;
                case "Share": return share;
                case "Monitor": return monitor;
                case "Device": return Pick(monitor)?.Device ?? "";
                default: return null;
            }
        }

        private void Set(string key, object value)
        {
            if (key == "On" && value is bool b) { on = b; hidden = false; }
            else if (key == "Share" && value is int s) share = Math.Max(10, Math.Min(70, s));
            else if (key == "Monitor" && value is string d) monitor = d;
            else return;
            if (!loaded) chosen.Add(key);
            unsaved = true;
            Sync();
        }

        /// <summary>Every frame (game thread).</summary>
        public void Update(long now)
        {
            hub.Tick();
            if (now >= nextPoll)
            {
                nextPoll = now + TimeSpan.TicksPerSecond / 2;
                if ((!loaded || unsaved) && now >= nextFile) Sync();
                bool want = Wanted();
                if (!want) { hidden = false; Close(); }
                else if (opened != null && opened.Gone && !opened.JustFailed) { hidden = !opened.Failed; opened = null; } // closed: stays so; failed: tried again
                if (want && !hidden && opened == null)
                {
                    var m = Pick(monitor);
                    if (m != null) Open(placed && hub.Placed ? place : Area(m.Bounds));
                }
                if (want && hub.Leads()) hub.Lead(Pick(monitor)?.Device, 0, 0, 0, 0, "right", false);
                else hub.EndLead();
                if (IsOpen && placed) opened.Up.Stand(place);
            }
            if (!IsOpen) return;
            var win = opened.Up;
            win.KeepAlive(now);
            while (win.Inputs.TryDequeue(out var i)) try { input?.Invoke(i.Kind, i.X, i.Y); } catch { }
            if (now < nextDraw) return;
            long took = DateTime.UtcNow.Ticks;
            if (failed < 5)
                try { if (win.Draw(draw)) failed = 0; }
                catch (Exception e)
                {
                    failed++;
                    string text = name + (failed < 5 ? ": " : " stopped drawing: ") + e.Message;
                    try { win.Draw((g, w, h) => { using (var f = new Font("Segoe UI", 14, GraphicsUnit.Pixel)) using (var b = new SolidBrush(Hot)) g.DrawString(text, f, b, new RectangleF(8, 8, Math.Max(1, w - 16), Math.Max(1, h - 16))); }); } catch { }
                }
            took = DateTime.UtcNow.Ticks - took;
            nextDraw = now + Math.Max(every, took * 20); // a slow one is drawn less often: 5 % of the game's time at most
        }

        /// <summary>The window is made and run on its own thread; the game doesn't wait for it.</summary>
        private void Open(Box at) => opened = new Opened<PanelWindow>("Protogen second screen panel " + name, () => new PanelWindow(name, at), w => w.Shut());

        private void Close()
        {
            if (opened == null || opened.JustFailed) return; // one that just failed is kept, so that it isn't tried again at once
            opened.Shut();
            opened = null;
        }

        public void Drop()
        {
            Close();
            if (unsaved) Sync();
            hub.Unload();
        }
    }

    /// <summary>A panel's window, on its own thread: shows the last picture drawn, in the second screen's frame.</summary>
    private sealed class PanelWindow : Form
    {
        public struct In { public int Kind, X, Y; }
        public readonly ConcurrentQueue<In> Inputs = new ConcurrentQueue<In>();
        /// <summary>When the host last ran: a window whose host has stopped closes itself.</summary>
        public void KeepAlive(long now) => Interlocked.Exchange(ref alive, now);
        public bool Gone => gone;
        private const int Edge = 8; // the frame's room round the picture
        private readonly object gate = new object();
        private Bitmap shown, spare;
        private long alive = DateTime.UtcNow.Ticks;
        private volatile bool gone, up;
        private volatile int cw, ch;
        private Box at;
        private int finger = -1;
        private readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer { Interval = 1000 };

        public PanelWindow(string name, Box at)
        {
            this.at = at;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = Back;
            Text = name;
            DoubleBuffered = true;
            Bounds = new Rectangle(at.X, at.Y, at.W, at.H);
            HandleCreated += (s, e) => TouchReady(this);
            Shown += (s, e) => { cw = ClientSize.Width; ch = ClientSize.Height; up = true; if (gone) Close(); };
            Resize += (s, e) => { cw = ClientSize.Width; ch = ClientSize.Height; Invalidate(); };
            FormClosed += (s, e) => gone = true;
            watch.Tick += (s, e) => { if (DateTime.UtcNow.Ticks - Interlocked.Read(ref alive) > TimeSpan.TicksPerSecond * 4) Close(); };
            watch.Start();
            FormClosed += (s, e) => watch.Dispose();
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle = Listed(cp.ExStyle, true); return cp; }
        }

        protected override void WndProc(ref Message m)
        {
            if (PointerMessage(this, ref m, Touch)) return;
            base.WndProc(ref m);
        }

        private void Touch(int id, TouchKind kind, Point p)
        {
            if (kind == TouchKind.Down) { if (finger >= 0) return; finger = id; }
            else if (id != finger) return;
            if (kind == TouchKind.Up || kind == TouchKind.Lost) finger = -1;
            Add(kind == TouchKind.Down ? 0 : kind == TouchKind.Move ? 1 : 2, p);
        }

        private void Add(int kind, Point p) { if (Inputs.Count < 200) Inputs.Enqueue(new In { Kind = kind, X = p.X - Edge, Y = p.Y - Edge }); }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) Add(0, e.Location); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) Add(1, e.Location); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) Add(2, e.Location); }

        /// <summary>Game thread: stand here (desktop pixels).</summary>
        public void Stand(Box b)
        {
            if (!up || (b.X == at.X && b.Y == at.Y && b.W == at.W && b.H == at.H)) return;
            at = b;
            try { BeginInvoke(new Action(() => Bounds = new Rectangle(b.X, b.Y, b.W, b.H))); } catch { }
        }

        /// <summary>Game thread: the next picture; false while the window isn't ready.</summary>
        public bool Draw(Action<Graphics, int, int> draw)
        {
            int w = cw - 2 * Edge, h = ch - 2 * Edge;
            if (!up || gone || w < 16 || h < 16) return false;
            if (spare == null || spare.Width != w || spare.Height != h) { spare?.Dispose(); spare = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); }
            using (var g = Graphics.FromImage(spare))
            {
                g.Clear(Back);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                draw(g, w, h);
            }
            lock (gate) { var was = shown; shown = spare; spare = was; }
            try { BeginInvoke(new Action(Invalidate)); } catch { }
            return true;
        }

        public void Shut()
        {
            gone = true;
            if (up) try { BeginInvoke(new Action(Close)); } catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            lock (gate) if (shown != null) e.Graphics.DrawImageUnscaled(shown, Edge, Edge);
            DrawFrame(e.Graphics, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
        }
    }
#endif
}
