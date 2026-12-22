using System;
using System.Collections.Generic;
using System.Text;
#if !LINUX
using System.Drawing;
using System.Windows.Forms;
#endif
using Sandbox.Game.World;

namespace ProtogenHullView;

/// <summary>
/// The panels on a second screen (setting "On a second screen", /hull screen): a window of its own
/// (<see cref="ScreenWindow"/>) showing the same panels as the HUD, as large as they fit. The game thread records them
/// here, only when something they show changed; the window plays them back on its own thread.
/// Windows only: on Linux (Pulsar defines LINUX) there is no WinForms, so the window parts are left out and
/// <see cref="Available"/> is false.
/// Sharing with the System Map: the two plugins don't know each other's code. Each leaves a short note in the process
/// (AppDomain data): this one says which monitor and how wide a strip it wants, the map says which monitor its own
/// second-screen window fills. The map then leaves the strip free and this window stands in it.
/// </summary>
internal static class SecondScreen
{
    /// <summary>The notes: "device|side|pixels|ticks" from this plugin, "device|full 0/1|ticks" from the System Map.</summary>
    public const string SideNote = "Protogen.SecondScreen.Side", MapNote = "Protogen.SecondScreen.Map";
    /// <summary>
    /// Other windows that join this one (Ore Relay's Barge window): this plugin says where it stands while it fills its
    /// place ("device|x|y|w|h|ticks"); a guest says how much of it it takes ("device|percent|ticks") and stands along the
    /// bottom of a tall place or the right of a wide one. This window keeps the rest.
    /// </summary>
    public const string HostNote = "Protogen.SecondScreen.Host", GuestNote = "Protogen.SecondScreen.Guest";
    private static readonly PanelRenderer renderer = new PanelRenderer(HudTheme.Presets()[0]);

    public static readonly string[] Shares = { "off", "left", "right", "top", "bottom" };
    public static readonly string[] ShareLabels = { "Off (the whole screen)", "Left of the map", "Right of the map", "Above the map", "Below the map" };

    /// <summary>The panels are on the second screen and the setting leaves them off the HUD.</summary>
    public static bool HidesHud => IsOpen && !HullConfig.Current.SecondScreenHud;

#if LINUX
    /// <summary>The window is WinForms / GDI+, which Linux doesn't have: there the panels stay on the HUD and the LCDs.</summary>
    public static readonly bool Available = false;
    public const string Unavailable = "not available on Linux (the window needs Windows)";
    public static bool IsOpen => false;
    public static string State => Unavailable;
    public static void Set(bool on) { }
    public static string DeviceOf(int number) => "";
    public static void SetMonitor(string panelKey, string device) { }
    public static void Load() { }
    public static void Unload() { }
    public static SecondScreenHub Hub => null;
    public const string HubName = "Damage Control";
    public static void Relayout() { }
    public static bool HasMonitor => false;
    public static void Reset() { }
    public static void Update() { }
#else
    public static readonly bool Available = true;
    public const string Unavailable = "";
    private const double FrameTime = 1 / 20.0;
    private static ScreenWindow win;
    private static GdiPainter measurer;
    private static bool closedHere, opening, sharing, sharedFill;
    private static string seenAt = "";
    private static double nextPoll, lastFrame;
    private static string lastKey;

    /// <summary>
    /// The shared second screen (<see cref="SecondScreenHub"/>): with another Protogen plugin's second screen on too,
    /// the leader lays out the monitor and keeps a row of show / hide buttons across its top. Hidden with that button,
    /// the window closes but the setting stays on (not saved: the next world opens it again).
    /// </summary>
    private static SecondScreenHub hub;
    private static bool hidden;
    private static string hubDevice;
    private static Rectangle hubRect;
    private static double nextLead;

    /// <summary>The shared second screen, for the settings tab's preview and its buttons.</summary>
    public static SecondScreenHub Hub => hub;
    public const string HubName = "Damage Control";

    /// <summary>The layout changed (the settings tab): placed again at once.</summary>
    public static void Relayout() { nextLead = 0; nextPoll = 0; hub?.Replaced(); }

    /// <summary>
    /// A monitor the second screen may use (any but the one the game is on: <see cref="SecondScreenHub.Available"/>), looked
    /// up every half second. Without one the second screen stays off (its windows, the button row and the layout editor
    /// would cover the game); the setting is kept, and it opens once there is one.
    /// </summary>
    public static bool HasMonitor => available;
    private static bool available = true;
    private static bool TwoMonitors => available;
    private static void CountMonitors()
    {
        try { available = SecondScreenHub.Available; } catch { available = false; }
        // the older monitor setting (a number in Windows' list) becomes its DeviceName, once
        var s = HullConfig.Current;
        if (s.SecondScreenMonitor > 0)
        {
            string d = DeviceOf(s.SecondScreenMonitor);
            HullConfig.Change(x => { x.SecondScreenDevice = d; x.SecondScreenMonitor = 0; });
        }
    }

    /// <summary>The DeviceName of "Screen n" (Windows' list, from 1); "" (Auto) for 0 or one that isn't there.</summary>
    public static string DeviceOf(int number)
    {
        try { var all = Screen.AllScreens; return number >= 1 && number <= all.Length ? all[number - 1].DeviceName : ""; } catch { return ""; }
    }

    /// <summary>The settings tab and /hull screen monitor: a window's monitor (null key: the main window, else a panel's).</summary>
    public static void SetMonitor(string panelKey, string device)
    {
        if (panelKey == null) { HubSet("Monitor", device ?? ""); return; }
        foreach (var p in pieces) if (p.Key == panelKey) p.SetMonitor(device ?? "");
    }

    /// <summary>The monitor the main window goes on when nobody else places it: its setting, the map's (sharing with it), the last one.</summary>
    private static string PickDevice(HullSettings s, string also = null)
    {
        string map = s.SecondScreenShare != "off" && MapOn(out string dev, out _) ? dev : null;
        return SecondScreenHub.Pick(s.SecondScreenDevice, map, also, s.SecondScreenLast)?.Device;
    }

    private static Rectangle R(SecondScreenHub.Box b) => new Rectangle(b.X, b.Y, b.W, b.H);

    public static void Load()
    {
        CountMonitors();
        try
        {
            hub = new SecondScreenHub(HubName, SecondScreenHub.DamageControlOrder,
                () => HullConfig.Current.SecondScreen && MySession.Static != null && TwoMonitors,
                () => IsOpen,
                SetShown,
                () => HullConfig.Current.SecondScreenSharePercent,
                (d, x, y, w, h) =>
                {
                    hubDevice = d; hubRect = new Rectangle(x, y, w, h);
                    if (IsOpen && win.Full) win.Place(LeaveGuest(d, hubRect));
                },
                () => IsOpen && win.Full,
                HubGet, HubSet);
            hub.Load();
            foreach (var p in pieces) p.Join();
        }
        catch (Exception e) { Plugin.Log.Write("second screen hub failed: " + e.Message); hub = null; }
    }

    public static void Unload()
    {
        try { hub?.Unload(); } catch { }
        hub = null;
        foreach (var p in pieces) try { p.Leave(); } catch { }
    }

    /// <summary>The hub's button (game thread): show or hide the window without switching the setting.</summary>
    private static void SetShown(bool on)
    {
        if (on) { hidden = false; closedHere = false; if (HullConfig.Current.SecondScreen && MySession.Static != null) Open(); }
        else { hidden = true; if (win != null) Close(); }
    }

    /// <summary>
    /// The hub's settings keys (version 2), for another plugin's settings page (Virtual Displays' second-screen tab):
    /// On, Share, Fill, Monitor and Device (read only). Anything else: null.
    /// </summary>
    private static object HubGet(string key)
    {
        var s = HullConfig.Current;
        switch (key)
        {
            case "On": return s.SecondScreen;
            case "Share": return s.SecondScreenSharePercent;
            case "Fill":
                // the saved setting (rule 16): while shared every window fills, so the live state would always say on
                return s.SecondScreenMode != "window";
            case "Monitor": return s.SecondScreenDevice ?? "";
            case "Device": return IsOpen ? win.Display : PickDevice(s) ?? "";
            default: return null;
        }
    }

    /// <summary>Game thread: changes a setting from the hub, saved as the settings page does and applied now.</summary>
    private static void HubSet(string key, object value)
    {
        switch (key)
        {
            case "On":
                if (value is bool on && on != HullConfig.Current.SecondScreen) Set(on);
                break;
            case "Share":
                int pct = Convert.ToInt32(value);
                HullConfig.Change(s => s.SecondScreenSharePercent = pct); // clamped to 10-70 by Normalize
                nextPoll = 0; nextLead = 0; // placed again now
                break;
            case "Fill":
                if (!(value is bool fill)) break;
                HullConfig.Keep(s => s.SecondScreenMode = fill ? "full" : "window");
                if (IsOpen) win.SetFull(fill); // the next poll (half a second) sees it and places it
                nextLead = 0;
                break;
            case "Monitor":
                string dev = value as string ?? "";
                HullConfig.Change(s => { s.SecondScreenDevice = dev; s.SecondScreenMonitor = 0; s.SecondScreenLast = ""; });
                // at once: on the shared screen the leader moves it (the next lead); on its own it opens again there (the next frame)
                if (win != null && !(HubShared && win.Full)) { Close(); closedHere = false; }
                Relayout();
                break;
        }
    }

    private static bool HubShared => hub != null && hub.Shared;

    /// <summary>
    /// Every half second: lead the shared screen when this plugin is first in the order, on its own too, so a hidden
    /// window always has its button to bring it back (never with one monitor: the second screen is off then).
    /// </summary>
    private static void Lead(HullSettings s)
    {
        if (hub == null) return;
        // not leading (another plugin leads, or one monitor): take down any bar this plugin kept
        if (!TwoMonitors || !hub.Leads()) { hub.EndLead(); return; }
        // the monitor from the setting, never the one the window happens to stand on (a normal window dragged onto the
        // game's monitor would put the button row over the game); Lead lays out every monitor in use
        var mon = SecondScreenHub.Pick(s.SecondScreenDevice, s.SecondScreenLast);
        if (mon == null) { hub.EndLead(); return; }
        var b = mon.Bounds;
        hub.Lead(mon.Device, b.X, b.Y, b.W, b.H, s.SecondScreenShare, false);
    }

    public static bool IsOpen => win != null && !win.Gone;

    /// <summary>The setting / command: open or close it (saved, so it comes back with the next world).</summary>
    public static void Set(bool on)
    {
        closedHere = false;
        HullConfig.Change(s => s.SecondScreen = on);
        if (on && MySession.Static != null) Open(); else if (!on) Close();
    }

    public static string State
    {
        get
        {
            var s = HullConfig.Current;
            if (s.SecondScreen && !TwoMonitors) return "on. Needs a second monitor: it opens once one is connected";
            if (!IsOpen && s.SecondScreen && hidden) return "on, hidden (its button on the second screen brings it back)";
            if (!IsOpen) return s.SecondScreen ? "on, but no window could be opened" : "off";
            if (win.Full && hub != null && hub.Placed) return "on (sharing the second screen with the other Protogen plugins)";
            return "on" + (!win.Full ? " (a normal window; double-click it to fill the screen)" : sharing ? " (sharing the screen with the 3D Star Map, " + s.SecondScreenShare + ")" : "");
        }
    }

    private static void Open()
    {
        if (IsOpen || opening || !TwoMonitors) return;
        opening = true;
        try
        {
            var s = HullConfig.Current;
            var all = Screen.AllScreens;
            // on the shared screen: the monitor another leader placed it on (leading itself, its own pick)
            var scr = hub != null && hub.Placed && !hub.Leads() ? Find(all, hubDevice) : null;
            scr ??= Find(all, PickDevice(s)); // never the game's monitor
            if (scr == null) return;
            ScreenWindow.Log = Plugin.Log.Throttled;
            // as it was last: filling the monitor or a normal window (the first time: filling it)
            bool full = s.SecondScreenMode != "window";
            seenAt = s.SecondScreenWindow;
            win = ScreenWindow.Start(scr.Bounds, full, s.SecondScreenWindow);
            if (win == null) { Plugin.Log.Write("second screen: the window didn't start"); return; }
            lastKey = null; lastFrame = 0; nextPoll = 0;
            hub?.Replaced();
            measurer ??= new GdiPainter();
        }
        catch (Exception e) { Plugin.Log.Write("second screen failed to open: " + e); win = null; }
        finally { opening = false; }
    }

    private static Screen Find(Screen[] all, string device)
    {
        if (string.IsNullOrEmpty(device)) return null;
        foreach (var a in all) if (a.DeviceName == device) return a;
        return null;
    }

    private static void Close()
    {
        if (win != null) try { RememberWindow(HullConfig.Current, true); } catch { }
        win?.CloseSoon();
        win = null;
        sharing = false; sharedFill = false;
        Note(null);
        Host(null, default);
    }

    /// <summary>The world is closing: the window goes, the setting stays (it opens again with the next world).</summary>
    public static void Reset()
    {
        Close(); closedHere = false; hidden = false; hubDevice = null;
        foreach (var p in pieces) p.Stop();
        try { hub?.EndEdit(); } catch { }
    }

    private static void Note(string text)
    {
        try { AppDomain.CurrentDomain.SetData(SideNote, text); } catch { }
    }

    /// <summary>The System Map's own second-screen window, from its note: the monitor it is on and whether it fills it.</summary>
    private static bool MapOn(out string device, out bool full)
    {
        device = null; full = false;
        try
        {
            var parts = (AppDomain.CurrentDomain.GetData(MapNote) as string)?.Split('|');
            if (parts == null || parts.Length < 3 || !long.TryParse(parts[2], out long ticks)) return false;
            if (Math.Abs(DateTime.UtcNow.Ticks - ticks) > TimeSpan.TicksPerSecond * 4) return false; // an old note: the map has gone
            device = parts[0]; full = parts[1] == "1";
            return device.Length > 0;
        }
        catch { return false; }
    }

    /// <summary>Every frame, from Plugin.Update.</summary>
    public static void Update()
    {
        var s = HullConfig.Current;
        hub?.Tick(); // clicks on the hub's bar, when this plugin keeps it
        double now = HullMonitor.Now;
        if (now >= nextLead) { nextLead = now + 0.5; CountMonitors(); try { Lead(s); } catch (Exception e) { Plugin.Log.Throttled("second screen hub failed: " + e.Message); } }
        if (!s.SecondScreen) { closedHere = false; hidden = false; if (win != null) Close(); foreach (var p in pieces) p.Stop(); return; }
        try { UpdatePieces(s, now); } catch (Exception e) { Plugin.Log.Throttled("second screen panels failed: " + e.Message); }
        // one monitor (or one unplugged in play): the windows close, the setting stays; they open once a second one is there
        if (!TwoMonitors) { if (win != null) Close(); closedHere = false; return; }
        if (win == null)
        {
            if (!hidden && !closedHere && MySession.Static != null) { Open(); if (win == null) closedHere = true; }
            return;
        }
        if (win.Gone)
        {
            // closed with its own close button (or Alt+F4): only hidden, its button on the second screen brings it back
            try { RememberWindow(s, true); } catch { }
            win = null; sharing = false; Note(null); Host(null, default);
            hidden = true;
            return;
        }
        if (now >= nextPoll) { nextPoll = now + 0.5; Place(s); }
        if (now - lastFrame < FrameTime) return;
        Record(s, now);
    }

    /// <summary>Where the window stands while it has no border: its whole monitor, or its strip beside the map.</summary>
    private static void Place(HullSettings s)
    {
        try
        {
            sharing = false;
            // on the shared screen every window fills its place (the Fill setting is for a window on its own); not saved
            bool shared = HubShared;
            if (shared && !win.Full) { sharedFill = true; win.SetFull(true); }
            else if (!shared && sharedFill) { sharedFill = false; if (s.SecondScreenMode == "window") win.SetFull(false); }
            if (!win.Full && win.Display == SecondScreenHub.GameDevice)
            {
                // a normal window dragged onto the game's monitor goes back once the mouse button is up (not saved there)
                var back = Control.MouseButtons == MouseButtons.None ? SecondScreenHub.Pick(s.SecondScreenDevice, s.SecondScreenLast) : null;
                if (back != null) win.MoveOnto(R(back.Bounds));
                return;
            }
            RememberWindow(s);
            if (!win.Full) { Note(null); Host(null, default); Remember(s); return; }
            if (hub != null && hub.Placed && hubDevice != null)
            {
                // the shared screen's leader places it: keep to that place (again each poll, in case the window wasn't
                // ready the first time), and no Side note, so an older map build doesn't make room for it as well
                Note(null);
                win.Place(LeaveGuest(hubDevice, hubRect));
                return;
            }
            var all = Screen.AllScreens;
            var scr = Find(all, PickDevice(s, win.Display));
            if (scr == null) return;
            if (s.SecondScreenShare == "off") { Note(null); win.Place(LeaveGuest(scr.DeviceName, scr.Bounds)); Remember(s); return; }
            bool map = MapOn(out string dev, out bool mapFull);
            if (map) scr = Find(all, dev) ?? scr; // go where the map is
            var b = scr.Bounds;
            var strip = ScreenLayout.Strip(b.X, b.Y, b.Width, b.Height, s.SecondScreenShare, s.SecondScreenSharePercent, out int px);
            // the note stands whether or not the map is up yet: it makes room the moment it opens there
            Note(scr.DeviceName + "|" + s.SecondScreenShare + "|" + px + "|" + DateTime.UtcNow.Ticks);
            sharing = map && mapFull;
            win.Place(LeaveGuest(scr.DeviceName, sharing ? new Rectangle(strip.X, strip.Y, strip.W, strip.H) : b));
            if (!map) Remember(s);
        }
        catch (Exception e) { Plugin.Log.Throttled("second screen placing failed: " + e.Message); }
    }

    private static void Host(string device, Rectangle r)
    {
        try { AppDomain.CurrentDomain.SetData(HostNote, device == null ? null : device + "|" + r.X + "|" + r.Y + "|" + r.Width + "|" + r.Height + "|" + DateTime.UtcNow.Ticks); } catch { }
    }

    /// <summary>Notes the place this window fills, then leaves a joined window's part of it (when one is there).</summary>
    private static Rectangle LeaveGuest(string device, Rectangle r)
    {
        Host(device, r);
        try
        {
            var p = (AppDomain.CurrentDomain.GetData(GuestNote) as string)?.Split('|');
            if (p == null || p.Length < 3 || p[0] != device || !int.TryParse(p[1], out int pct) || !long.TryParse(p[2], out long ticks)) return r;
            if (Math.Abs(DateTime.UtcNow.Ticks - ticks) > TimeSpan.TicksPerSecond * 4) return r; // that window has gone
            pct = Math.Max(20, Math.Min(80, pct));
            if (r.Height >= r.Width) return new Rectangle(r.X, r.Y, r.Width, r.Height - r.Height * pct / 100);
            return new Rectangle(r.X, r.Y, r.Width - r.Width * pct / 100, r.Height);
        }
        catch { return r; }
    }

    /// <summary>The monitor the window is on is kept in the settings, so it opens there next time.</summary>
    private static void Remember(HullSettings s)
    {
        string d = win.Display;
        if (string.IsNullOrEmpty(d) || d == s.SecondScreenLast || d == SecondScreenHub.GameDevice) return;
        HullConfig.Change(x => x.SecondScreenLast = d);
    }

    /// <summary>
    /// Filling a monitor or a normal window, and where the normal window stands: kept too. The place is saved once it
    /// has stood still for one poll (or as the window closes), not while it is being dragged, and with nothing redrawn:
    /// it isn't a display setting.
    /// </summary>
    private static void RememberWindow(HullSettings s, bool closing = false)
    {
        string mode = sharedFill ? s.SecondScreenMode : win.Full ? "full" : "window", at = win.Windowed;
        bool still = closing || at == seenAt;
        seenAt = at;
        if (at.Length == 0 || !still) at = s.SecondScreenWindow;
        if (mode == s.SecondScreenMode && at == s.SecondScreenWindow) return;
        HullConfig.Keep(x => { x.SecondScreenMode = mode; x.SecondScreenWindow = at; });
    }

    private static void Record(HullSettings s, double now)
    {
        string message = Gather(s, out var panels);
        // each panel in a window of its own: this window keeps the first, the others go to theirs (Piece)
        if (panels != null && s.SecondScreenSplit && panels.Count > 1) panels = panels.GetRange(0, 1);
        RecordTo(win, ref lastKey, ref lastFrame, s, now, message, panels);
    }

    /// <summary>Records what a window shows, when it changed (the main window, or a panel's own).</summary>
    private static void RecordTo(ScreenWindow win, ref string lastKey, ref double lastFrame, HullSettings s, double now, string message, List<HudPanel> panels)
    {
        int w = win.ClientW, h = win.ClientH;
        string k = w + "x" + h + "|" + KeyOf(panels, message);
        if (k == lastKey) return;
        var list = win.TakeFree();
        if (list == null) return; // the window is still drawing the last one
        lastKey = k; lastFrame = now;
        list.Clear(w, h);
        list.Measure = measurer.TextWidth;
        list.Resolve = Resolve;
        try
        {
            if (message != null) ScreenLayout.Message(list, message);
            else Compose(s, (r, widths) => ScreenLayout.Draw(list, r, panels, widths), panels);
        }
        catch (Exception e) { Plugin.Log.Throttled("second screen draw failed: " + e); }
        win.Publish(list);
    }

    // ------------------------------------------------------------------ each panel in a window of its own

    /// <summary>
    /// "Each in its own window" (2nd Screen tab): the main window keeps the first panel shown, and each other one gets a
    /// window of its own, its own button in the second screen's row and its own box in the shared layout. These windows
    /// always fill the place the shared screen's leader gives them (with Damage Control's panels apart the screen is
    /// shared, so there is always a leader: the map, or this plugin).
    /// </summary>
    private sealed class Piece
    {
        public readonly string Key, Name;
        private readonly int order;
        public ScreenWindow Win;
        public bool Hidden, Wanted;
        public string Device, LastKey;
        public Rectangle Rect;
        public double LastFrame, NextPoll;
        private SecondScreenHub hub;

        public Piece(string key, string name, int order) { Key = key; Name = name; this.order = order; }

        /// <summary>This panel's own switch on the 2nd Screen tab.</summary>
        private bool Switch(HullSettings s) => Key == HullSettings.ViewKey ? s.SecondScreenShip : Key == HullSettings.LogKey ? s.SecondScreenLog : s.SecondScreenStatus;

        /// <summary>This panel window's own monitor ("" = Auto: with the others, on the leader's).</summary>
        private string Monitor(HullSettings s) => (Key == HullSettings.ViewKey ? s.SecondScreenShipMonitor : Key == HullSettings.LogKey ? s.SecondScreenLogMonitor : s.SecondScreenStatusMonitor) ?? "";

        /// <summary>Saved and applied at once: the leader moves it on its next lead.</summary>
        public void SetMonitor(string device)
        {
            HullConfig.Change(x =>
            {
                if (Key == HullSettings.ViewKey) x.SecondScreenShipMonitor = device; else if (Key == HullSettings.LogKey) x.SecondScreenLogMonitor = device; else x.SecondScreenStatusMonitor = device;
            });
            NextPoll = 0;
            Relayout();
        }

        /// <summary>
        /// The hub's settings keys for another plugin's tab: On (this panel's own switch, with "Each in its own window"),
        /// Monitor (its own), Device (read only); Share and Fill are Damage Control's own and go to the main window's.
        /// </summary>
        private object Get(string key)
        {
            var s = HullConfig.Current;
            switch (key)
            {
                case "On": return s.SecondScreen && Switch(s) && s.SecondScreenSplit; // (off with Damage Control's: switching it on brings both)
                case "Monitor": return Monitor(s);
                case "Device": return IsOpen ? Win.Display : Device ?? SecondScreenHub.Pick(Monitor(s), s.SecondScreenDevice, s.SecondScreenLast)?.Device ?? "";
                case "Share": case "Fill": return HubGet(key);
                default: return null;
            }
        }

        private void Set(string key, object value)
        {
            switch (key)
            {
                case "On":
                    if (!(value is bool on)) break;
                    // on: its switch and "each in its own window" (else it would stay in the main window); off: its switch alone
                    HullConfig.Change(s =>
                    {
                        if (Key == HullSettings.ViewKey) s.SecondScreenShip = on; else if (Key == HullSettings.LogKey) s.SecondScreenLog = on; else s.SecondScreenStatus = on;
                        if (on) { s.SecondScreenSplit = true; s.SecondScreen = true; }
                    });
                    if (on) Hidden = false;
                    Relayout();
                    break;
                case "Monitor": SetMonitor(value as string ?? ""); break;
                case "Share": case "Fill": HubSet(key, value); break;
            }
        }

        public bool IsOpen => Win != null && !Win.Gone;

        public void Join()
        {
            hub = new SecondScreenHub(Name, order, () => Wanted, () => IsOpen, on => { Hidden = !on; if (!on) Close(); },
                () => HullConfig.Current.SecondScreenSharePercent,
                (d, x, y, w, h) =>
                {
                    Device = d; Rect = new Rectangle(x, y, w, h);
                    if (IsOpen) { if (!Win.Full) Win.SetFull(true); Win.Place(Rect); }
                },
                () => IsOpen && Win.Full, Get, Set);
            hub.Load();
        }

        public void Leave() { try { hub?.Unload(); } catch { } hub = null; Close(); }

        /// <summary>The second screen is off or the world is closing: not wanted either, or the hub would count this window as the
        /// one that leads, and nobody would lay the screens out.</summary>
        public void Stop() { Wanted = false; Hidden = false; Close(); }

        public void Close()
        {
            Win?.CloseSoon();
            Win = null;
            LastKey = null;
        }

        public void Update(HullSettings s, double now, List<HudPanel> panels)
        {
            hub?.Tick();
            if (!Wanted) { Close(); Hidden = false; return; }
            if (Win != null && Win.Gone)
            {
                // its own close button: hidden, its button brings it back
                Win = null;
                Hidden = true;
                return;
            }
            if (Hidden) return;
            if (Win == null)
            {
                // where the leader placed it, else its own monitor (never the game's)
                var mon = SecondScreenHub.Pick(Monitor(s), s.SecondScreenDevice, s.SecondScreenLast);
                if (mon == null) return;
                Win = ScreenWindow.Start(hub != null && hub.Placed && Device != null ? Rect : R(mon.Bounds), true, "");
                if (Win == null) { Hidden = true; Plugin.Log.Write("second screen: the " + Name + " window didn't start"); return; }
                LastKey = null; LastFrame = 0; NextPoll = 0;
                hub?.Replaced();
                measurer ??= new GdiPainter();
                return;
            }
            if (now >= NextPoll)
            {
                NextPoll = now + 0.5;
                if (!Win.Full) Win.SetFull(true);
                if (hub != null && hub.Placed && Device != null) Win.Place(Rect);
            }
            if (now - LastFrame < FrameTime) return;
            var mine = panels.FindAll(p => p.Key == Key);
            RecordTo(Win, ref LastKey, ref LastFrame, s, now, mine.Count == 0 ? "Damage Control: nothing to show here." : null, mine.Count == 0 ? null : mine);
        }
    }

    /// <summary>The panels that can have windows of their own (the first one shown stays in the main window).</summary>
    private static readonly Piece[] pieces =
    {
        new Piece(HullSettings.ViewKey, "DC: Ship", SecondScreenHub.DamageControlOrder + 1),
        new Piece(HullSettings.LogKey, "DC: Damage log", SecondScreenHub.DamageControlOrder + 2),
        new Piece(HullSettings.StatusKey, "DC: Status board", SecondScreenHub.DamageControlOrder + 3),
    };

    private static void UpdatePieces(HullSettings s, double now)
    {
        List<HudPanel> panels = null;
        if (s.SecondScreenSplit && MySession.Static != null) Gather(s, out panels);
        panels ??= new List<HudPanel>();
        foreach (var p in pieces)
        {
            // wanted: split, its panel shown on the second screen now, and not the main window's (the first)
            p.Wanted = TwoMonitors && s.SecondScreenSplit && panels.Count > 1 && panels[0].Key != p.Key && panels.Exists(x => x.Key == p.Key);
            p.Update(s, now, panels);
        }
    }
#endif

    /// <summary>What there is to show: the panels, or (with none) the line to show instead.</summary>
    internal static string Gather(HullSettings s, out List<HudPanel> panels)
    {
        panels = null;
        if (MySession.Static == null) return "Damage Control: no world loaded.";
        if (!s.Enabled) return "Damage Control is off (/hull on).";
        var grid = HullOverlay.CurrentGrid();
        if (grid == null) return "Sit in a cockpit, seat or remote control to see your ship.";
        panels = HullMonitor.ScreenFeed(grid)?.Panels ?? new List<HudPanel>();
        if (panels.Count == 0) { panels = null; return "Damage Control: reading the ship..."; }
        // the 2nd Screen tab's switches: the ship's picture, the damage log, the status board's own strip
        panels = panels.FindAll(p => !(p.Key == HullSettings.ViewKey && !s.SecondScreenShip) && !(p.Key == HullSettings.LogKey && !s.SecondScreenLog)
            && !(p.Key == HullSettings.StatusKey && !s.SecondScreenStatus));
        if (panels.Count == 0) { panels = null; return "Every Damage Control panel is switched off for the second screen (2nd Screen tab)."; }
        return null;
    }

    /// <summary>Changes when what the panels show changes (a new feed, settings, the ship's picture turning).</summary>
    internal static string KeyOf(List<HudPanel> panels, string message)
    {
        var key = new StringBuilder().Append(HullConfig.Version).Append('|').Append(message);
        if (panels != null)
            foreach (var p in panels)
                key.Append('|').Append(p.Key).Append(p.Stale).Append(p.GetHashCode()).Append(p.Footnote).Append(p.FreeHeight)
                   .Append(p.Hull == null ? "" : p.Hull.Stamp + ":" + HullRenderer.TurnFrame(ShipSchematic.Current)).Append(ShipSchematic.Current?.Stamp ?? 0);
        return key.ToString();
    }

    /// <summary>Draws with the panels' own look and a solid background (the HUD's own setting is put back after).</summary>
    internal static void Compose(HullSettings s, Action<PanelRenderer, List<float>> draw, List<HudPanel> panels)
    {
        renderer.Theme = HullConfig.Theme;
        renderer.Background = true;
        HullRenderer.Transparent = false;
        HullRenderer.Pattern = s.PanelBackground; HullRenderer.PatternStrength = s.PanelBackgroundStrength; HullRenderer.InfoPattern = s.InfoBackground; HullRenderer.InfoPatternStrength = s.InfoBackgroundStrength;
        var widths = new List<float>();
        foreach (var p in panels) widths.Add(PanelLayout.WidthOf(s.GetLayout(p.Key)));
        try { draw(renderer, widths); }
        finally { HullRenderer.Transparent = s.TransparentHud; renderer.PW = PanelRenderer.Width; }
    }

    internal static (string, float) Resolve(string name)
    {
        var r = ImageResolver.Get(name);
        if (!r.Ok || string.IsNullOrEmpty(r.HudPath)) return (null, r.Aspect);
        string f = r.HudPath;
        try { if (!System.IO.Path.IsPathRooted(f)) f = System.IO.Path.Combine(VRage.FileSystem.MyFileSystem.ContentPath, f); } catch { }
        return (f, r.Aspect);
    }
}
