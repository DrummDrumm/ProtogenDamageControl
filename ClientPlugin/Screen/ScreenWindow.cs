// Windows only (WinForms / GDI+): Pulsar defines LINUX on Linux, where these libraries are not there.
#if !LINUX
using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace ProtogenHullView;

/// <summary>
/// The second screen: a plain window on its own thread that plays back the frames the game thread records
/// (<see cref="FrameList"/>). It never takes the focus from the game (WS_EX_NOACTIVATE): clicking it leaves your
/// keyboard and mouse in the cockpit. Without a border it fills the place the game thread gives it (a whole monitor,
/// or its share of one beside the System Map); a double-click makes it a normal window you can move and size, and
/// another puts it back.
/// </summary>
internal sealed class ScreenWindow : Form
{
    private readonly ConcurrentQueue<FrameList> free = new ConcurrentQueue<FrameList>();
    private FrameList ready, shown;
    private readonly GdiPainter painter = new GdiPainter();
    private readonly System.Windows.Forms.Timer timer;
    private volatile int width, height;
    private volatile bool gone, full;
    private volatile string display = "";
    private Rectangle place, normal;
    private bool placing, maximized, maxHeld;
    private volatile string windowed = "";

    /// <summary>The window's drawing area (px), for the game thread.</summary>
    public int ClientW => width;
    public int ClientH => height;
    /// <summary>The monitor most of it is on (its Windows device name).</summary>
    public string Display => display;
    /// <summary>Closed (by you, or Windows): the game thread lets it go.</summary>
    public bool Gone => gone;
    /// <summary>Without a border, in the place it was given (false: a normal window, where you put it).</summary>
    public bool Full => full;
    /// <summary>Where it stands as a normal window, to keep in the settings: "x,y,w,h,max" (empty until it has been one).</summary>
    public string Windowed => windowed;

    /// <summary>Reads <see cref="Windowed"/> back.</summary>
    public static bool ParseWindowed(string text, out Rectangle r, out bool max)
    {
        r = default; max = false;
        var p = (text ?? "").Split(',');
        if (p.Length < 4 || !int.TryParse(p[0], out int x) || !int.TryParse(p[1], out int y) || !int.TryParse(p[2], out int w) || !int.TryParse(p[3], out int h) || w < 100 || h < 80) return false;
        r = new Rectangle(x, y, w, h); max = p.Length > 4 && p[4] == "1";
        return true;
    }

    public static Action<string> Log = s => { };

    private ScreenWindow(Rectangle place, bool full, string windowedAt)
    {
        this.place = place;
        if (ParseWindowed(windowedAt, out normal, out maximized)) windowed = windowedAt;
        for (int i = 0; i < 3; i++) free.Enqueue(new FrameList());
        painter.Log = s => Log(s);
        Text = "Damage Control";
        BackColor = Color.Black;
        StartPosition = FormStartPosition.Manual;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Fill(full);
        timer = new System.Windows.Forms.Timer { Interval = 15 };
        timer.Tick += (s, e) => { if (Volatile.Read(ref ready) != null) Invalidate(); };
        timer.Start();
    }

    private void Fill(bool wantFull)
    {
        bool was = full;
        full = wantFull;
        placing = true;
        try
        {
            if (wantFull) { WindowState = FormWindowState.Normal; FormBorderStyle = FormBorderStyle.None; Bounds = place; }
            else
            {
                var s = Screen.FromRectangle(place).WorkingArea;
                FormBorderStyle = FormBorderStyle.Sizable;
                int w = Math.Min(900, s.Width - 80), h = Math.Min(700, s.Height - 80);
                var b = new Rectangle(s.X + (s.Width - w) / 2, s.Y + (s.Height - h) / 2, w, h);
                if (normal.Width > 0)
                {
                    // where it last stood as a normal window, if that is still on this monitor; else that size, centred here
                    w = Math.Min(normal.Width, s.Width); h = Math.Min(normal.Height, s.Height);
                    var t = Rectangle.Intersect(normal, s);
                    b = Screen.FromRectangle(normal).DeviceName == Screen.FromRectangle(place).DeviceName && t.Width >= 100 && t.Height >= 60
                        ? new Rectangle(normal.X, normal.Y, w, h)
                        : new Rectangle(s.X + (s.Width - w) / 2, s.Y + (s.Height - h) / 2, w, h);
                }
                // maximised as it was left, but not with one monitor: it would cover the game. That is kept (maxHeld)
                // for when the other monitor is back, unless the player maximises it themselves in the meantime.
                bool max = maximized || maxHeld;
                maxHeld = max && Screen.AllScreens.Length == 1;
                Bounds = b;
                if (max && !maxHeld) WindowState = FormWindowState.Maximized;
            }
        }
        finally { placing = false; }
        Sizes(); Track();
        if (was != wantFull) SecondScreenHub.Relist(this);
    }

    private void Sizes() { width = Math.Max(1, ClientSize.Width); height = Math.Max(1, ClientSize.Height); }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Sizes(); Track(); }
    protected override void OnMove(EventArgs e) { base.OnMove(e); Track(); }

    private void Track()
    {
        try
        {
            if (placing || WindowState == FormWindowState.Minimized) return;
            display = Screen.FromRectangle(Bounds).DeviceName;
            if (full) return;
            maximized = WindowState == FormWindowState.Maximized;
            if (maximized) maxHeld = false;
            if (!maximized) normal = Bounds;
            if (normal.Width > 0) windowed = normal.X + "," + normal.Y + "," + normal.Width + "," + normal.Height + "," + (maximized || maxHeld ? "1" : "0");
        }
        catch { }
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle = SecondScreenHub.Listed(p.ExStyle, full); return p; }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SecondScreenHub.TouchReady(this); // no press-and-hold ring or tap marks from Windows' touch service
    }

    /// <summary>
    /// A click or touch never takes the focus from the game, and a finger on this window makes no mouse input that would
    /// reach the game (the shared second screen's helper, SecondScreenHub.PointerMessage). Nothing here is tapped.
    /// </summary>
    protected override void WndProc(ref Message m)
    {
        if (SecondScreenHub.PointerMessage(this, ref m, null)) return;
        base.WndProc(ref m);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (!full) place = Screen.FromRectangle(Bounds).Bounds; // back to filling the monitor it was moved to
        Fill(!full);
    }

    /// <summary>Game thread: fill its monitor or become a normal window, as a double-click does.</summary>
    public void SetFull(bool on)
    {
        try
        {
            if (!IsHandleCreated || gone) return;
            BeginInvoke(new Action(() =>
            {
                if (on == full) return;
                if (!full) place = Screen.FromRectangle(Bounds).Bounds;
                Fill(on);
            }));
        }
        catch { }
    }

    /// <summary>
    /// Game thread: a normal window back onto this monitor (it was dragged onto the game's): centred, no bigger than it.
    /// </summary>
    public void MoveOnto(Rectangle mon)
    {
        try
        {
            if (!IsHandleCreated || gone) return;
            BeginInvoke(new Action(() =>
            {
                if (full) return;
                if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
                int w = Math.Min(Width, mon.Width), h = Math.Min(Height, mon.Height);
                Bounds = new Rectangle(mon.X + (mon.Width - w) / 2, mon.Y + (mon.Height - h) / 2, w, h);
            }));
        }
        catch { }
    }

    /// <summary>Game thread: where it stands while it has no border. Nothing moves while it is a normal window.</summary>
    public void Place(Rectangle r)
    {
        try
        {
            if (!IsHandleCreated || gone) return;
            BeginInvoke(new Action(() =>
            {
                if (place == r && Bounds == r) return;
                place = r;
                if (full) Fill(true);
            }));
        }
        catch { }
    }

    /// <summary>Game thread: a list to record the next frame into, or null while the window is still behind.</summary>
    public FrameList TakeFree() => free.TryDequeue(out var l) ? l : null;

    /// <summary>Game thread: the frame is recorded; the window shows it next.</summary>
    public void Publish(FrameList l)
    {
        var old = Interlocked.Exchange(ref ready, l);
        if (old != null) free.Enqueue(old);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var next = Interlocked.Exchange(ref ready, null);
        if (next != null) { if (shown != null) free.Enqueue(shown); shown = next; }
        var g = e.Graphics;
        if (shown == null)
        {
            g.Clear(Color.Black);
            using (var f = new Font("Segoe UI", 16, GraphicsUnit.Pixel)) g.DrawString("Damage Control: waiting for the game...", f, Brushes.Gray, 20, 20);
        }
        else
        {
            try { painter.Paint(g, shown); }
            catch (Exception ex) { Log("second screen paint failed: " + ex.Message); }
        }
        // the shared second screen's border: the same thin frame round every Protogen window there
        try { SecondScreenHub.DrawFrame(g, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height)); } catch { }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        gone = true;
        timer.Stop();
        painter.Dispose();
        base.OnFormClosed(e);
    }

    /// <summary>From any thread.</summary>
    public void CloseSoon()
    {
        gone = true;
        try { if (IsHandleCreated) BeginInvoke(new Action(Close)); } catch { }
    }

    /// <summary>Starts a window on its own thread (its message loop); returns it once its handle exists, or null.</summary>
    public static ScreenWindow Start(Rectangle place, bool full, string windowedAt = "")
    {
        ScreenWindow w = null;
        var made = new ManualResetEventSlim(); // not disposed: the window's thread may still set it
        var t = new Thread(() =>
        {
            try
            {
                w = new ScreenWindow(place, full, windowedAt);
                w.HandleCreated += (s, e) => made.Set();
                w.Show();
                made.Set();
                Application.Run(w);
            }
            catch (Exception e) { Log("second screen failed: " + e); made.Set(); }
        }) { IsBackground = true, Name = "Damage Control second screen" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        made.Wait(5000);
        return w != null && !w.gone ? w : null;
    }
}
#endif
