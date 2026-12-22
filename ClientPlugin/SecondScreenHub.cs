using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
#if !LINUX
using System.Drawing;
using System.Windows.Forms;
#endif

// Shared by the Protogen Systems plugins: copy this file in unchanged (only the namespace line may differ). Each copy is
// compiled into its own plugin, so the plugins never use each other's types: they meet in one AppDomain list of entries
// made only of BCL types.
namespace ProtogenHullView;

/// <summary>
/// One second screen for all the Protogen plugins ("Protogen.SecondScreen.Hub.1"). Each plugin with a second-screen
/// window joins with an entry; the leader (the lowest Order, then Name, among those whose second screen is on) lays the
/// screen out, tells every shown window where to stand, and keeps a row of buttons across the top, one per plugin, to
/// show or hide each one's window. With the leader's window up, its own window draws that row (<see cref="Buttons"/>);
/// otherwise the leader opens a thin bar window for it. A window not placed for two seconds places itself again.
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
/// Rules for members: SetShown(false) hides the window without switching the second screen off (not saved, so the bar
/// can bring it back and the next world opens it again); SetShown and Place come on the game thread only; ignore Place
/// while not Full; while placed by the hub (<see cref="Placed"/>) stop writing the older pairwise notes.
/// </summary>
internal sealed class SecondScreenHub
{
    public const string Key = "Protogen.SecondScreen.Hub.1";
    /// <summary>The plugins' order: the lowest one present leads.</summary>
    public const int MapOrder = 0, DamageControlOrder = 10, DockingOrder = 20, VirtualDisplaysOrder = 30;

    private readonly object[] entry;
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
        CloseBar();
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

    /// <summary>Everyone whose second screen is on, leader first. Entries that fail to answer are left out.</summary>
    public List<Member> Members() => Read(false);

    /// <summary>Every member, its second screen on or off (Wanted), in the leader's order: for a settings page.</summary>
    public List<Member> All() => Read(true);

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
        var m = Members();
        return m.Count > 0 && m[0].Name == Name;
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

    /// <summary>A button in the row: the plugin it shows or hides, lit while its window is up.</summary>
    public struct Button { public string Name; public bool Shown; public Box Box; }

    /// <summary>
    /// The screen laid out: the row of buttons across the top (or across the top of the leader's window when
    /// <paramref name="barInLeader"/>), then the shown windows below. The map (Share 0) takes the rest beside a column of
    /// the others on <paramref name="side"/> ("left", "right", "top", "bottom"), as wide as the biggest Share; without a
    /// map they split the screen side by side.
    /// </summary>
    public static (Box Bar, List<(Member M, Box Box)> Windows) Layout(Box screen, List<Member> members, string side, bool barInLeader)
    {
        int barH = BarHeight(screen.H);
        var bar = new Box(screen.X, screen.Y, screen.W, barH);
        var area = new Box(screen.X, screen.Y + barH, screen.W, screen.H - barH);
        var shown = members.FindAll(m => m.Shown && m.Full); // a normal window the player moves stays where they put it
        var placed = new List<(Member, Box)>();
        if (shown.Count == 0) return (bar, placed);
        var map = shown.Find(m => m.Share <= 0);
        var rest = shown.FindAll(m => m != map);
        if (map != null)
        {
            Box mapBox = area, col = default;
            if (rest.Count > 0)
            {
                int pct = 10;
                foreach (var m in rest) pct = Math.Max(pct, Math.Min(70, m.Share));
                if (side != "left" && side != "top" && side != "bottom") side = "right"; // "off" or unknown
                bool across = side == "top" || side == "bottom";
                int size = (across ? area.H : area.W) * pct / 100;
                switch (side)
                {
                    case "left": col = new Box(area.X, area.Y, size, area.H); mapBox = new Box(area.X + size, area.Y, area.W - size, area.H); break;
                    case "top": col = new Box(area.X, area.Y, area.W, size); mapBox = new Box(area.X, area.Y + size, area.W, area.H - size); break;
                    case "bottom": col = new Box(area.X, area.Y + area.H - size, area.W, size); mapBox = new Box(area.X, area.Y, area.W, area.H - size); break;
                    default: col = new Box(area.X + area.W - size, area.Y, size, area.H); mapBox = new Box(area.X, area.Y, area.W - size, area.H); break;
                }
                Split(col, rest, across, placed);
            }
            placed.Insert(0, (map, mapBox));
        }
        else Split(area, rest, false, placed);
        // the bar inside the leader's window: that window also takes the bar's strip above it
        if (barInLeader && placed.Count > 0 && placed[0].Item1 == members[0] && members[0].Full)
        {
            var b = placed[0].Item2;
            if (b.Y == area.Y) placed[0] = (placed[0].Item1, new Box(b.X, screen.Y, b.W, b.H + barH));
            bar = new Box(b.X, screen.Y, b.W, barH);
            // the bar is only as wide as the leader's window: the windows beside it along the top take the strip above them
            // too, so no desktop shows there
            for (int i = 1; i < placed.Count; i++)
            {
                var o = placed[i].Item2;
                if (o.Y == area.Y) placed[i] = (placed[i].Item1, new Box(o.X, screen.Y, o.W, o.H + barH));
            }
        }
        return (bar, placed);
    }

    private static void Split(Box b, List<Member> ms, bool across, List<(Member, Box)> into)
    {
        int n = ms.Count;
        for (int i = 0; i < n; i++)
        {
            if (across) { int w0 = b.W * i / n, w1 = b.W * (i + 1) / n; into.Add((ms[i], new Box(b.X + w0, b.Y, w1 - w0, b.H))); }
            else if (b.H >= b.W) { int h0 = b.H * i / n, h1 = b.H * (i + 1) / n; into.Add((ms[i], new Box(b.X, b.Y + h0, b.W, h1 - h0))); }
            else { int w0 = b.W * i / n, w1 = b.W * (i + 1) / n; into.Add((ms[i], new Box(b.X + w0, b.Y, w1 - w0, b.H))); }
        }
    }

    /// <summary>The row of buttons in a bar box, one per plugin with its second screen on, leader first.</summary>
    public static List<Button> Buttons(Box bar, List<Member> members)
    {
        var l = new List<Button>();
        int n = members.Count;
        if (n == 0) return l;
        int pad = Math.Max(3, bar.H / 8), w = Math.Min(260, (bar.W - pad) / n - pad);
        for (int i = 0; i < n; i++)
            l.Add(new Button { Name = members[i].Name, Shown = members[i].Shown, Box = new Box(bar.X + pad + i * (w + pad), bar.Y + pad, w, bar.H - 2 * pad) });
        return l;
    }

    /// <summary>A click at x, y (desktop pixels) on the row: shows or hides that plugin's window. Game thread only.</summary>
    public bool Click(int x, int y, Box bar)
    {
        var ms = Members();
        foreach (var b in Buttons(bar, ms))
            if (b.Box.Contains(x, y))
            {
                var m = ms.Find(k => k.Name == b.Name);
                try { m?.SetShown(!m.Shown); } catch { }
                return true;
            }
        return false;
    }

    // ------------------------------------------------------------------ leading (game thread, every half second)

    /// <summary>The bar's box after the last <see cref="Lead"/> (desktop pixels), for a leader that draws it itself.</summary>
    public Box Bar { get; private set; }

    /// <summary>
    /// The leader's turn: lays out the monitor <paramref name="device"/> (bounds in desktop pixels) and places every
    /// shown window, this plugin's too. <paramref name="barInWindow"/>: this plugin's window is up and draws the buttons
    /// itself; otherwise the hub keeps its own bar window. Returns the members, for drawing the buttons.
    /// </summary>
    public List<Member> Lead(string device, int x, int y, int w, int h, string side, bool barInWindow)
    {
        var ms = Members();
        if (ms.Count == 0 || ms[0].Name != Name) { CloseBarIfAny(); return ms; }
        bool inWindow = barInWindow && ms[0].Shown && ms[0].Full;
        var (bar, windows) = Layout(new Box(x, y, w, h), ms, side ?? "right", inWindow);
        Bar = bar;
        foreach (var (m, b) in windows)
            try { m.Place(device, b.X, b.Y, b.W, b.H); } catch { }
#if !LINUX
        if (inWindow) CloseBar(); else ShowBar(bar, ms);
#endif
        return ms;
    }

    /// <summary>Every frame (game thread): clicks on the hub's own bar window.</summary>
    public void Tick()
    {
#if !LINUX
        while (clicks.TryDequeue(out var c)) Click(c.X, c.Y, Bar);
#endif
    }

    /// <summary>Stop leading: takes down the bar window this plugin kept (when the screen stops being shared, or its second screen goes off).</summary>
    public void EndLead() => CloseBarIfAny();

    private void CloseBarIfAny()
    {
#if !LINUX
        CloseBar();
#endif
    }

#if !LINUX
    // ------------------------------------------------------------------ the bar window (when the leader's window isn't up)

    private BarWindow barWin;
    private readonly ConcurrentQueue<Point> clicks = new ConcurrentQueue<Point>();

    private void ShowBar(Box bar, List<Member> ms)
    {
        if (barWin == null || barWin.Gone)
        {
            var ready = new ManualResetEventSlim();
            BarWindow made = null;
            var t = new Thread(() =>
            {
                try { made = new BarWindow(clicks); ready.Set(); Application.Run(made); }
                catch { ready.Set(); }
            }) { IsBackground = true, Name = "Protogen second screen bar" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            ready.Wait(2000);
            barWin = made;
            if (barWin == null) return;
        }
        barWin.Show(bar, Buttons(new Box(0, 0, bar.W, bar.H), ms));
    }

    private void CloseBar()
    {
        var b = barWin;
        barWin = null;
        try { b?.Shut(); } catch { }
    }

    /// <summary>The thin bar of buttons across the top of the second screen, on its own thread.</summary>
    private sealed class BarWindow : Form
    {
        private readonly ConcurrentQueue<Point> clicks;
        private volatile List<Button> buttons = new List<Button>();
        private volatile bool gone;
        public bool Gone => gone;

        public BarWindow(ConcurrentQueue<Point> clicks)
        {
            this.clicks = clicks;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(14, 18, 24);
            Text = "Protogen Systems - second screen";
            DoubleBuffered = true;
            Bounds = new Rectangle(-10000, -10000, 10, 10);
            FormClosed += (s, e) => gone = true;
        }

        protected override bool ShowWithoutActivation => true;

        /// <summary>Any thread: stand at bar (desktop pixels) with these buttons (bar-relative).</summary>
        public void Show(Box bar, List<Button> list)
        {
            buttons = list;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    var r = new Rectangle(bar.X, bar.Y, bar.W, bar.H);
                    if (Bounds != r) Bounds = r;
                    Invalidate();
                }));
            }
            catch { }
        }

        public void Shut()
        {
            gone = true;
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
            foreach (var b in buttons) DrawButton(g, b);
        }

        /// <summary>One button: lit (cyan, "shown") while that plugin's window is up, dim otherwise.</summary>
        internal static void DrawButton(Graphics g, Button b)
        {
            var r = new Rectangle(b.Box.X, b.Box.Y, b.Box.W, b.Box.H);
            using (var fill = new SolidBrush(b.Shown ? Color.FromArgb(28, 70, 92) : Color.FromArgb(30, 34, 40))) g.FillRectangle(fill, r);
            using (var edge = new Pen(b.Shown ? Color.FromArgb(110, 210, 255) : Color.FromArgb(90, 96, 104), 1.5f)) g.DrawRectangle(edge, r);
            using var f = new Font("Segoe UI", Math.Max(8, r.Height * 0.42f), FontStyle.Bold, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(b.Shown ? Color.FromArgb(225, 245, 255) : Color.FromArgb(150, 156, 164));
            var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString((b.Shown ? "\u25CF " : "\u25CB ") + b.Name, f, tb, r, fmt);
        }
    }

    /// <summary>For a leader that draws the row in its own window: one button, in that window's pixels.</summary>
    public static void DrawButton(Graphics g, Button b) => BarWindow.DrawButton(g, b);
#endif
}
