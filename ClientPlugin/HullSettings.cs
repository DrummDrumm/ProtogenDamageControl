using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ProtogenHullView;

/// <summary>Where one panel sits. X and Y are fractions of the screen (0-1) for the panel's top-left corner.</summary>
public sealed class PanelLayout
{
    public string Key = "";
    public float X, Y, Scale = 1f;
    /// <summary>Width in panel units; 0 = the default (PanelRenderer.Width).</summary>
    public float W;
    public bool Visible = true;

    public PanelLayout Copy() => (PanelLayout)MemberwiseClone();

    public const float MinW = 200f, MaxW = 900f;
    public static float WidthOf(PanelLayout l) => Math.Max(MinW, Math.Min(MaxW, l != null && l.W > 0 ? l.W : PanelRenderer.Width));
}

/// <summary>Damage Control's settings (Storage\ProtogenHullView\ProtogenHullView.ini).</summary>
public sealed class HullSettings
{
    public const string FileName = "ProtogenHullView.ini";
    public const string ImagesFolder = "Images";
    public const string ViewKey = HullTracker.ViewKey, LogKey = HullTracker.LogKey, StatusKey = HullTracker.StatusKey;
    /// <summary>The default show/hide key.</summary>
    public const string DefaultToggleKey = "Ctrl+Shift+\\";

    public bool Enabled = true;
    /// <summary>A built-in theme (Amber, UNN, MCRN, OPA...) or one of the [Theme ...] sections in this file.</summary>
    public string Theme = "Amber";
    public string ToggleKey = DefaultToggleKey;
    public bool HideWithGameHud;
    public bool ShowInFirstPerson = true;
    /// <summary>Keep showing the last ship's panel when you leave the cockpit, while you're within ShowOnFootRange metres.</summary>
    public bool ShowOnFoot;
    /// <summary>Drag, size and hide the panels with the shared mouse cursor (SharedCursor).</summary>
    public bool MouseOnPanels = true;
    public float ShowOnFootRange = 50f;

    /// <summary>The hull picture and the damage log as one "Damage Control" panel (hull.view) instead of two.</summary>
    public bool Combined = true;
    /// <summary>Only what's wrong under the picture (DamageLines worst blocks, LogLines log lines). Implies one panel.</summary>
    public bool Minimal;
    /// <summary>Only the ship's picture on screen: no panel, frame, background or text.</summary>
    public bool ShipOnly;
    /// <summary>Only the damage log (with the status board): no ship picture on the HUD.</summary>
    public bool LogOnly;
    /// <summary>Under the status board, a line for each system with a fault: its worst block and what it needs.</summary>
    public bool BoardDetail = true;
    /// <summary>Name the worst-hit system blocks on the ship's pictures, with a line to each mark.</summary>
    public bool DamageLabels = true;
    /// <summary>The HUD's layout: 0 two panels, 1 one panel, 2 compact, 3 ship only, 4 log only.</summary>
    public int Layout => ShipOnly ? 3 : LogOnly ? 4 : Minimal ? 2 : Combined ? 1 : 0;
    public int DamageLines = 2, LogLines = 3;
    /// <summary>The systems status board (an icon per critical system, green / amber / red / grey): "off", "panel" (a row
    /// at the top of the damage lines) or "own" (a slim strip of its own, hull.status, placed like the other panels).</summary>
    public string StatusBoard = "panel";
    public static readonly string[] StatusBoards = { "off", "panel", "own" };
    /// <summary>How the status board is drawn: icons (your blocks' game icons), lines, badges, rings or slim.</summary>
    public string StatusStyle = "badges";

    /// <summary>The panels' background: theme (the theme's own), none, grid, static, blocks, scan, blueprint, tactical, radar or deck.</summary>
    public string PanelBackground = "theme";
    /// <summary>How strongly that background shows, 0.1 to 1.</summary>
    public float PanelBackgroundStrength = 0.6f;
    /// <summary>The same two for the readouts (the text rows): their own background, apart from the one behind the ship's pictures.</summary>
    public string InfoBackground = "theme";
    public float InfoBackgroundStrength = 0.6f;
    /// <summary>Always true (the block model is gone); kept so older code paths and ini files still read.</summary>
    public bool Wireframe = true;
    /// <summary>The line art as one 3D picture that turns (Spin) or stays at Yaw, instead of the flat sides.</summary>
    public bool Turn3D;
    /// <summary>Draw and save the ship in every look ahead of need, so changing the look later is quick.</summary>
    public bool SaveAhead = true;
    /// <summary>Which sides the panel shows, each turned as set (ShipViews): "top@90" = top-down, nose right.</summary>
    public string Pictures = ShipViews.Default;
    /// <summary>lines | blend | outline | xray.</summary>
    public string ShipLook = "blend";
    /// <summary>How the damage panel draws the pictures: auto (from the theme), classic, scan, blueprint, tactical, radar, deck.</summary>
    public string Style = "auto";
    /// <summary>Kinds of block the pictures pick out (ShipHighlight.Groups, comma list; "none").</summary>
    public string ShipHighlight = global::ProtogenHullView.ShipHighlight.Default;
    /// <summary>The 3D line art turns (one turn in about 20 s); off = it stays at Yaw.</summary>
    public bool Spin = true;
    public float Yaw = 0.7f;
    /// <summary>What the 3D view turns the ship about (ShipWireframe.TurnAxes) and how far the view is tilted, in degrees.</summary>
    public string TurnAxis = "up";      // no longer used (the roll slider took its place)
    /// <summary>Degrees the ship is rolled about its length in the 3D pictures, -180..180 in steps of 6.</summary>
    public float TurnRoll;
    /// <summary>Draw the turning pictures on up to half the processor's cores (off: two).</summary>
    public bool FastDraw = true;
    /// <summary>Draw the 3D pictures on the graphics card (off, or when the card can't: on the processor).</summary>
    public bool GpuDraw = true;
    /// <summary>Show the panels in a window on a second screen (SecondScreen.cs).</summary>
    public bool SecondScreen;
    /// <summary>Which monitor the window fills: 0 = the last one it was on, else its number.</summary>
    public int SecondScreenMonitor;
    /// <summary>The monitor picked for the window (its Windows DeviceName; "" = Auto), and one for each panel's own window
    /// (version 5 of the shared second screen: several monitors). The number above is the older setting, turned into this once.</summary>
    public string SecondScreenDevice = "", SecondScreenShipMonitor = "", SecondScreenLogMonitor = "", SecondScreenStatusMonitor = "";
    /// <summary>The monitor it was last on (its Windows device name).</summary>
    public string SecondScreenLast = "";
    /// <summary>How the window last was: "full" (filling its monitor), "window" (a normal window), or empty (never opened).</summary>
    public string SecondScreenMode = "";
    /// <summary>Where it last stood as a normal window: "x,y,w,h,max" (max 1 = maximised).</summary>
    public string SecondScreenWindow = "";
    /// <summary>Share the monitor with the System Map's second-screen window: off, or the side this window takes
    /// (left, right, top, bottom), and how much of the monitor (percent).</summary>
    public string SecondScreenShare = "off";
    public int SecondScreenSharePercent = 30;
    /// <summary>Keep the panels on the HUD too while they are on the second screen.</summary>
    public bool SecondScreenHud;
    /// <summary>What the second screen shows, apart from the HUD: its layout (hud = the HUD's own, two, one, compact,
    /// ship) and its status board (hud = the HUD's own, off, panel, own).</summary>
    public string SecondScreenLayout = "hud", SecondScreenBoard = "hud";
    public static readonly string[] ScreenLayouts = { "hud", "two", "one", "compact", "ship", "log" };
    public static readonly string[] ScreenBoards = { "hud", "off", "panel", "own" };
    /// <summary>Which panels the second screen shows (the ship's picture, the damage log, the status board's own strip),
    /// and whether each shown panel gets a window of its own there (placed apart on the shared second screen).</summary>
    public bool SecondScreenShip = true, SecondScreenLog = true, SecondScreenStatus = true, SecondScreenSplit;
    /// <summary>True when the second screen shows the same panels as the HUD.</summary>
    public bool ScreenAsHud => SecondScreenLayout == "hud" && SecondScreenBoard == "hud";
    /// <summary>The layout on the second screen: 0 two panels, 1 one panel, 2 compact, 3 ship only, 4 log only.</summary>
    public int ScreenLayout => SecondScreenLayout == "hud" ? Layout : Math.Max(0, Array.IndexOf(ScreenLayouts, SecondScreenLayout) - 1);
    /// <summary>The status board on the second screen: off, panel or own.</summary>
    public string ScreenBoard => SecondScreenBoard == "hud" ? StatusBoard : SecondScreenBoard;
    /// <summary>The static view in use (1..4), and the four saved ones: "turn,roll,tilt" in degrees each, split by |; an
    /// empty one has not been set. Yaw, TurnRoll and TurnTilt are the one in use.</summary>
    public int StaticView = 1;
    public string StaticViews = "";

    private string[] ViewSlots()
    {
        var f = (StaticViews ?? "").Split('|');
        var o = new string[4];
        for (int i = 0; i < 4; i++) o[i] = i < f.Length ? f[i].Trim() : "";
        return o;
    }

    /// <summary>True when static view n (1..4) has been set.</summary>
    public bool HasView(int n) => n >= 1 && n <= 4 && ViewSlots()[n - 1].Length > 0;

    /// <summary>Static view n's saved turn, roll and tilt (degrees); false when it hasn't been set.</summary>
    public bool ViewAngles(int n, out int turn, out float roll, out float tilt)
    {
        turn = 0; roll = 0; tilt = 0;
        if (n < 1 || n > 4) return false;
        var q = ViewSlots()[n - 1].Split(',');
        var inv = System.Globalization.CultureInfo.InvariantCulture; var num = System.Globalization.NumberStyles.Float;
        if (q.Length != 3 || !float.TryParse(q[0], num, inv, out float t) || !float.TryParse(q[1], num, inv, out roll) || !float.TryParse(q[2], num, inv, out tilt)) return false;
        turn = ((int)Math.Round(t) % 360 + 360) % 360;
        return true;
    }

    /// <summary>Shows static view n as the still: its saved turn, roll and tilt, or (not set yet) the angle on show, which
    /// it then keeps.</summary>
    public void SelectView(int n, float shownYaw)
    {
        n = Math.Max(1, Math.Min(4, n));
        var q = ViewSlots()[n - 1].Split(',');
        var inv = System.Globalization.CultureInfo.InvariantCulture; var num = System.Globalization.NumberStyles.Float;
        if (q.Length == 3 && float.TryParse(q[0], num, inv, out float turn) && float.TryParse(q[1], num, inv, out float roll) && float.TryParse(q[2], num, inv, out float tilt))
        { Yaw = (float)(turn * Math.PI / 180); TurnRoll = roll; TurnTilt = tilt; }
        else Yaw = shownYaw;
        StaticView = n; Spin = false;
    }

    private void StoreView()
    {
        var o = ViewSlots();
        int deg = (((int)Math.Round(Yaw * 180 / Math.PI) % 360) + 360) % 360;
        o[StaticView - 1] = deg + "," + (int)TurnRoll + "," + (int)TurnTilt;
        StaticViews = string.Join("|", o);
    }
    /// <summary>The ship's line colour: theme (the theme's own), cyan, amber, phosphor, mono, cream or red.</summary>
    public string ShipColor = "theme";
    /// <summary>Save the pictures compressed (a quarter of the size).</summary>
    public bool CompressPictures = true;
    public float TurnTilt = 24;
    /// <summary>The ship is tilted and then turns about the picture's vertical, so the turning stays level on the
    /// screen. Off: it turns about its own vertical, seen from the tilt.</summary>
    public bool TurnLevel;
    /// <summary>Label the command deck, engineering and the main drives on the pictures.</summary>
    public bool Labels = true;
    /// <summary>The outline look draws round the drives themselves, without the armour skirting beside them.</summary>
    public bool OutlineDrives;
    /// <summary>The ship's SDX2 core class as a footnote on the panel.</summary>
    public bool ClassFootnote = true;
    /// <summary>Show the "Hull intact" bar with its block count.</summary>
    public bool HullBar = true;
    /// <summary>The HUD panels without their dark backing (lines, text and the ship only).</summary>
    public bool TransparentHud;
    /// <summary>The LCD scripts "Damage Control - Hull" and "Damage Control - Damage Log" in every LCD's script list (this PC only).</summary>
    public bool LcdApps = true;
    /// <summary>LCD apps leave the screen's own background showing (see-through on transparent LCDs).</summary>
    public bool TransparentLcd;

    /// <summary>The four LCD view apps ("Damage Control - View 1" .. 4): the sides each shows, written like Pictures.</summary>
    public string[] LcdViews = DefaultLcdViews();
    public static string[] DefaultLcdViews() => new[] { "top@90", "right", "front", "top@90,right" };

    public Dictionary<string, PanelLayout> Panels = new Dictionary<string, PanelLayout>(StringComparer.OrdinalIgnoreCase);
    public List<HudTheme> Themes = new List<HudTheme>();

    public static PanelLayout DefaultLayout(string key)
    {
        if (key.Equals(LogKey, StringComparison.OrdinalIgnoreCase)) return new PanelLayout { Key = key, X = 0.865f, Y = 0.011f };
        if (key.Equals(StatusKey, StringComparison.OrdinalIgnoreCase)) return new PanelLayout { Key = key, X = 0.865f, Y = 0.242f };
        return new PanelLayout { Key = key, X = 0.865f, Y = 0.288f };
    }

    public PanelLayout GetLayout(string key)
    {
        if (!Panels.TryGetValue(key, out var l)) Panels[key] = l = DefaultLayout(key);
        return l;
    }

    public HullSettings Copy()
    {
        var s = (HullSettings)MemberwiseClone();
        s.Panels = new Dictionary<string, PanelLayout>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in Panels) s.Panels[kv.Key] = kv.Value.Copy();
        s.Themes = Themes.Select(t => t.Copy()).ToList();
        s.LcdViews = (string[])LcdViews.Clone();
        return s;
    }

    /// <summary>Every option back to its default; panel places and custom themes are kept.</summary>
    public void ResetOptions()
    {
        var d = new HullSettings();
        Enabled = d.Enabled; Theme = d.Theme; ToggleKey = d.ToggleKey;
        HideWithGameHud = d.HideWithGameHud; ShowInFirstPerson = d.ShowInFirstPerson; ShowOnFoot = d.ShowOnFoot; MouseOnPanels = d.MouseOnPanels; ShowOnFootRange = d.ShowOnFootRange;
        Combined = d.Combined; Minimal = d.Minimal; ShipOnly = d.ShipOnly; LogOnly = d.LogOnly; BoardDetail = d.BoardDetail; DamageLines = d.DamageLines; LogLines = d.LogLines; Wireframe = d.Wireframe; Turn3D = d.Turn3D; SaveAhead = d.SaveAhead;
        Pictures = d.Pictures; ShipLook = d.ShipLook; Style = d.Style; ShipHighlight = d.ShipHighlight; Spin = d.Spin; Yaw = d.Yaw; TurnAxis = d.TurnAxis; TurnRoll = d.TurnRoll; TurnTilt = d.TurnTilt; TurnLevel = d.TurnLevel; StaticView = d.StaticView; StaticViews = d.StaticViews; FastDraw = d.FastDraw; GpuDraw = d.GpuDraw; ShipColor = d.ShipColor; CompressPictures = d.CompressPictures; ClassFootnote = d.ClassFootnote; HullBar = d.HullBar;
        TransparentHud = d.TransparentHud; LcdApps = d.LcdApps; TransparentLcd = d.TransparentLcd;
        LcdViews = DefaultLcdViews();
        StatusBoard = d.StatusBoard; StatusStyle = d.StatusStyle;
        PanelBackground = d.PanelBackground; PanelBackgroundStrength = d.PanelBackgroundStrength;
        InfoBackground = d.InfoBackground; InfoBackgroundStrength = d.InfoBackgroundStrength;
        Labels = d.Labels; DamageLabels = d.DamageLabels; OutlineDrives = d.OutlineDrives;
    }

    public void Normalize()
    {
        ShowOnFootRange = float.IsNaN(ShowOnFootRange) ? 50f : Math.Max(5f, Math.Min(500f, ShowOnFootRange));
        DamageLines = Math.Max(0, Math.Min(10, DamageLines));
        SecondScreenShare = (SecondScreenShare ?? "").Trim().ToLowerInvariant();
        if (Array.IndexOf(new[] { "left", "right", "top", "bottom" }, SecondScreenShare) < 0) SecondScreenShare = "off";
        SecondScreenSharePercent = Math.Max(10, Math.Min(70, SecondScreenSharePercent));
        SecondScreenMonitor = Math.Max(0, Math.Min(16, SecondScreenMonitor));
        SecondScreenLast = SecondScreenLast ?? "";
        SecondScreenLayout = (SecondScreenLayout ?? "").Trim().ToLowerInvariant();
        if (Array.IndexOf(ScreenLayouts, SecondScreenLayout) < 0) SecondScreenLayout = "hud";
        SecondScreenBoard = (SecondScreenBoard ?? "").Trim().ToLowerInvariant();
        if (Array.IndexOf(ScreenBoards, SecondScreenBoard) < 0) SecondScreenBoard = "hud";
        SecondScreenMode = SecondScreenMode == "full" || SecondScreenMode == "window" ? SecondScreenMode : "";
        SecondScreenWindow = SecondScreenWindow ?? "";
        LogLines = Math.Max(0, Math.Min(10, LogLines));
        Wireframe = true;
        StatusBoard = (StatusBoard ?? "").Trim().ToLowerInvariant();
        if (Array.IndexOf(StatusBoards, StatusBoard) < 0) StatusBoard = "panel";
        PanelBackground = HullRenderer.NormalizePattern(PanelBackground);
        if (float.IsNaN(PanelBackgroundStrength)) PanelBackgroundStrength = 0.6f;
        PanelBackgroundStrength = Math.Max(0.1f, Math.Min(1f, PanelBackgroundStrength));
        InfoBackground = HullRenderer.NormalizePattern(InfoBackground);
        if (float.IsNaN(InfoBackgroundStrength)) InfoBackgroundStrength = 0.6f;
        InfoBackgroundStrength = Math.Max(0.1f, Math.Min(1f, InfoBackgroundStrength));
        StatusStyle = (StatusStyle ?? "").Trim().ToLowerInvariant();
        if (Array.IndexOf(PanelRenderer.StatusStyles, StatusStyle) < 0) StatusStyle = "badges";
        Pictures = ShipViews.Normalize(Pictures);
        var lv = DefaultLcdViews();
        for (int i = 0; i < lv.Length; i++)
        {
            string n = LcdViews != null && i < LcdViews.Length ? ShipViews.Normalize(LcdViews[i]) : "";
            if (n.Length > 0) lv[i] = n;
        }
        LcdViews = lv;
        ShipLook = ShipWireframe.ParseLook(ShipLook).ToString().ToLowerInvariant();
        OutlineDrives = false;      // went with the outline look
        Style = HullRenderer.NormalizeStyle(Style);
        TurnAxis = "up";
        if (float.IsNaN(TurnRoll)) TurnRoll = 0;
        TurnRoll = (float)Math.Round(Math.Max(-180f, Math.Min(180f, TurnRoll)) / 6f) * 6f;
        Turn3D = true;      // the flat sides were removed: the picture is always the 3D line art, turning or held
        ShipColor = HullRenderer.ShipColors[Math.Max(0, Array.IndexOf(HullRenderer.ShipColors, (ShipColor ?? "").Trim().ToLowerInvariant()))];
        if (float.IsNaN(TurnTilt)) TurnTilt = 24;
        TurnTilt = (float)Math.Round(Math.Max(-90f, Math.Min(90f, TurnTilt)) / 6f) * 6f;      // steps of 6 degrees: fewer saved sets
        ShipHighlight = "none";      // picking out kinds of block was removed: every block is drawn alike
        if (float.IsNaN(Yaw)) Yaw = 0.7f;
        StaticView = Math.Max(1, Math.Min(4, StaticView));
        StoreView();      // the view in use keeps what the sliders are at
        if (string.IsNullOrWhiteSpace(Theme)) Theme = "Amber";
        foreach (var p in Panels.Values)
        {
            p.X = float.IsNaN(p.X) ? 0 : Math.Max(0, Math.Min(0.98f, p.X));
            p.Y = float.IsNaN(p.Y) ? 0 : Math.Max(0, Math.Min(0.98f, p.Y));
            p.Scale = float.IsNaN(p.Scale) || p.Scale <= 0 ? 1 : Math.Max(0.4f, Math.Min(3f, p.Scale));
            p.W = float.IsNaN(p.W) || p.W <= 0 ? 0 : Math.Max(PanelLayout.MinW, Math.Min(PanelLayout.MaxW, p.W));
        }
        foreach (var t in Themes) t.Normalize();
        Themes = Themes.Where(t => !HudTheme.IsPreset(t.Name)).GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()).ToList();
    }

    public List<HudTheme> AllThemes()
    {
        var list = HudTheme.Presets();
        list.AddRange(Themes);
        return list;
    }

    public HudTheme GetTheme(string name = null, IEnumerable<HudTheme> more = null)
    {
        name = name ?? Theme;
        foreach (var t in Themes) if (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) return t;
        if (more != null) foreach (var t in more) if (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) return t;
        foreach (var t in HudTheme.Presets()) if (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) return t;
        return HudTheme.Presets()[0];
    }
}

/// <summary>Reads and writes the ini. [Theme Name] sections hold custom themes.</summary>
public static class HullSettingsStore
{
    /// <summary>The plugin's folder under the game's user data folder (MyFileSystem.UserDataPath, so -appdata is respected).</summary>
    public static string DefaultFolder(string userDataPath)
    {
        if (string.IsNullOrEmpty(userDataPath)) throw new InvalidOperationException("the game's user data folder isn't known yet");
        string folder = Path.Combine(userDataPath, "Storage", Plugin.Id);
        // the plugin was named Damage Control: carry its settings, baselines and saved pictures over, once
        try
        {
            string old = Path.Combine(userDataPath, "Storage", "Protogen" + "HullView" + "Gpu");
            if (!Directory.Exists(folder) && Directory.Exists(old)) Directory.Move(old, folder);
        }
        catch { }
        return folder;
    }

    public static HullSettings Load(string path)
    {
        var s = new HullSettings();
        if (!File.Exists(path)) { s.Normalize(); return s; }
        Read(File.ReadAllLines(path, Encoding.UTF8), s, null);
        s.Normalize();
        return s;
    }

    private static void Read(IEnumerable<string> lines, HullSettings s, object _)
    {
        string section = "";
        HudTheme theme = null;
        PanelLayout panel = null;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;
            if (line.StartsWith("[") && line.EndsWith("]"))
            {
                section = line.Substring(1, line.Length - 2).Trim();
                theme = null; panel = null;
                if (section.StartsWith("Theme ", StringComparison.OrdinalIgnoreCase))
                {
                    theme = new HudTheme { Name = section.Substring(6).Trim() };
                    s.Themes.Add(theme);
                }
                else if (section.StartsWith("Panel ", StringComparison.OrdinalIgnoreCase))
                {
                    var key = section.Substring(6).Trim();
                    panel = HullSettings.DefaultLayout(key);
                    s.Panels[key] = panel;
                }
                continue;
            }
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var k = line.Substring(0, eq).Trim();
            var v = line.Substring(eq + 1).Trim();
            if (theme != null) ReadTheme(theme, k, v);
            else if (panel != null) ReadPanel(panel, k, v);
            else if (section.Equals("General", StringComparison.OrdinalIgnoreCase) || section.Equals("Hull", StringComparison.OrdinalIgnoreCase)) ReadGeneral(s, k, v);
        }
    }

    private static void ReadGeneral(HullSettings s, string k, string v)
    {
        switch (k)
        {
            case "Enabled": s.Enabled = Bool(v, s.Enabled); break;
            case "Theme": s.Theme = v; break;
            case "ToggleKey": s.ToggleKey = v; break;
            case "HideWithGameHud": s.HideWithGameHud = Bool(v, s.HideWithGameHud); break;
            case "ShowInFirstPerson": s.ShowInFirstPerson = Bool(v, s.ShowInFirstPerson); break;
            case "ShowOnFoot": s.ShowOnFoot = Bool(v, s.ShowOnFoot); break;
            case "MouseOnPanels": s.MouseOnPanels = Bool(v, s.MouseOnPanels); break;
            case "ShowOnFootRange": s.ShowOnFootRange = Float(v, s.ShowOnFootRange); break;
            case "Combined": s.Combined = Bool(v, s.Combined); break;
            case "Minimal": s.Minimal = Bool(v, s.Minimal); break;
            case "ShipOnly": s.ShipOnly = Bool(v, s.ShipOnly); break;
            case "LogOnly": s.LogOnly = Bool(v, s.LogOnly); break;
            case "BoardDetail": s.BoardDetail = Bool(v, s.BoardDetail); break;
            case "DamageLabels": s.DamageLabels = Bool(v, s.DamageLabels); break;
            case "StatusBoard": s.StatusBoard = v; break;
            case "StatusStyle": s.StatusStyle = v; break;
            case "Background": s.PanelBackground = v; break;
            case "BackgroundStrength": s.PanelBackgroundStrength = Float(v, s.PanelBackgroundStrength); break;
            case "InfoBackground": s.InfoBackground = v; break;
            case "InfoBackgroundStrength": s.InfoBackgroundStrength = Float(v, s.InfoBackgroundStrength); break;
            case "DamageLines": s.DamageLines = (int)Float(v, s.DamageLines); break;
            case "LogLines": s.LogLines = (int)Float(v, s.LogLines); break;
            case "Turn3D": s.Turn3D = Bool(v, s.Turn3D); break;
            case "SaveAhead": s.SaveAhead = Bool(v, s.SaveAhead); break;
            case "Pictures": s.Pictures = v; break;
            case "ShipLook": s.ShipLook = v; break;
            case "Style": s.Style = v; break;
            case "Spin": s.Spin = Bool(v, s.Spin); break;
            case "Yaw": s.Yaw = Float(v, s.Yaw); break;
            case "TurnAxis": s.TurnAxis = v; break;
            case "ShipColor": s.ShipColor = v; break;
            case "CompressPictures": s.CompressPictures = Bool(v, s.CompressPictures); break;
            case "TurnTilt": s.TurnTilt = Float(v, s.TurnTilt); break;
            case "TurnLevel": s.TurnLevel = Bool(v, s.TurnLevel); break;
            case "TurnRoll": s.TurnRoll = Float(v, s.TurnRoll); break;
            case "StaticView": s.StaticView = (int)Float(v, s.StaticView); break;
            case "StaticViews": s.StaticViews = v; break;
            case "FastDraw": s.FastDraw = Bool(v, s.FastDraw); break;
            case "GpuDraw": s.GpuDraw = Bool(v, s.GpuDraw); break;
            case "SecondScreen": s.SecondScreen = Bool(v, s.SecondScreen); break;
            case "SecondScreenMonitor": s.SecondScreenMonitor = (int)Float(v, s.SecondScreenMonitor); break;
            case "SecondScreenLast": s.SecondScreenLast = v; break;
            case "SecondScreenDevice": s.SecondScreenDevice = v; break;
            case "SecondScreenShipMonitor": s.SecondScreenShipMonitor = v; break;
            case "SecondScreenLogMonitor": s.SecondScreenLogMonitor = v; break;
            case "SecondScreenStatusMonitor": s.SecondScreenStatusMonitor = v; break;
            case "SecondScreenMode": s.SecondScreenMode = v; break;
            case "SecondScreenWindow": s.SecondScreenWindow = v; break;
            case "SecondScreenShare": s.SecondScreenShare = v; break;
            case "SecondScreenSharePercent": s.SecondScreenSharePercent = (int)Float(v, s.SecondScreenSharePercent); break;
            case "SecondScreenHud": s.SecondScreenHud = Bool(v, s.SecondScreenHud); break;
            case "SecondScreenLayout": s.SecondScreenLayout = v; break;
            case "SecondScreenBoard": s.SecondScreenBoard = v; break;
            case "SecondScreenShip": s.SecondScreenShip = Bool(v, s.SecondScreenShip); break;
            case "SecondScreenLog": s.SecondScreenLog = Bool(v, s.SecondScreenLog); break;
            case "SecondScreenStatus": s.SecondScreenStatus = Bool(v, s.SecondScreenStatus); break;
            case "SecondScreenSplit": s.SecondScreenSplit = Bool(v, s.SecondScreenSplit); break;
            case "ClassFootnote": s.ClassFootnote = Bool(v, s.ClassFootnote); break;
            case "HullBar": s.HullBar = Bool(v, s.HullBar); break;
            case "Labels": s.Labels = Bool(v, s.Labels); break;
            case "LcdView1": s.LcdViews[0] = v; break;
            case "LcdView2": s.LcdViews[1] = v; break;
            case "LcdView3": s.LcdViews[2] = v; break;
            case "LcdView4": s.LcdViews[3] = v; break;
            case "TransparentHud": s.TransparentHud = Bool(v, s.TransparentHud); break;
            case "LcdApps": s.LcdApps = Bool(v, s.LcdApps); break;
            case "TransparentLcd": s.TransparentLcd = Bool(v, s.TransparentLcd); break;
        }
    }

    private static void ReadPanel(PanelLayout p, string k, string v)
    {
        switch (k)
        {
            case "X": p.X = Float(v, p.X); break;
            case "Y": p.Y = Float(v, p.Y); break;
            case "Scale": p.Scale = Float(v, p.Scale); break;
            case "Width": p.W = Float(v, p.W); break;
            case "Visible": p.Visible = Bool(v, p.Visible); break;
        }
    }

    public static void Save(string path, HullSettings s)
    {
        var sb = new StringBuilder();
        sb.AppendLine("; Protogen Systems Damage Control settings. The plugin reloads this file when it changes; /hull in chat changes most of it.");
        sb.AppendLine("[General]");
        W(sb, "Enabled", s.Enabled);
        W(sb, "Theme", s.Theme);
        W(sb, "ToggleKey", s.ToggleKey);
        W(sb, "HideWithGameHud", s.HideWithGameHud);
        W(sb, "ShowInFirstPerson", s.ShowInFirstPerson);
        W(sb, "ShowOnFoot", s.ShowOnFoot);
        W(sb, "MouseOnPanels", s.MouseOnPanels);
        W(sb, "ShowOnFootRange", s.ShowOnFootRange);
        sb.AppendLine();
        sb.AppendLine("[Hull]");
        W(sb, "Combined", s.Combined);
        W(sb, "Minimal", s.Minimal);
        W(sb, "ShipOnly", s.ShipOnly);
        W(sb, "LogOnly", s.LogOnly);
        W(sb, "BoardDetail", s.BoardDetail);
        W(sb, "DamageLabels", s.DamageLabels);
        W(sb, "StatusBoard", s.StatusBoard);
        W(sb, "StatusStyle", s.StatusStyle);
        W(sb, "Background", s.PanelBackground);
        W(sb, "BackgroundStrength", s.PanelBackgroundStrength);
        W(sb, "InfoBackground", s.InfoBackground);
        W(sb, "InfoBackgroundStrength", s.InfoBackgroundStrength);
        W(sb, "DamageLines", s.DamageLines);
        W(sb, "LogLines", s.LogLines);
        W(sb, "Turn3D", s.Turn3D);
        W(sb, "SaveAhead", s.SaveAhead);
        W(sb, "Pictures", s.Pictures);
        W(sb, "ShipLook", s.ShipLook);
        W(sb, "Style", s.Style);
        W(sb, "Spin", s.Spin);
        W(sb, "Yaw", s.Yaw);
        W(sb, "TurnAxis", s.TurnAxis);
        W(sb, "ShipColor", s.ShipColor);
        W(sb, "CompressPictures", s.CompressPictures);
        W(sb, "TurnTilt", s.TurnTilt);
        W(sb, "TurnLevel", s.TurnLevel);
        W(sb, "TurnRoll", s.TurnRoll);
        W(sb, "StaticView", s.StaticView);
        W(sb, "StaticViews", s.StaticViews);
        W(sb, "FastDraw", s.FastDraw);
        W(sb, "GpuDraw", s.GpuDraw);
        W(sb, "SecondScreen", s.SecondScreen);
        W(sb, "SecondScreenMonitor", s.SecondScreenMonitor);
        W(sb, "SecondScreenLast", s.SecondScreenLast);
        W(sb, "SecondScreenDevice", s.SecondScreenDevice);
        W(sb, "SecondScreenShipMonitor", s.SecondScreenShipMonitor);
        W(sb, "SecondScreenLogMonitor", s.SecondScreenLogMonitor);
        W(sb, "SecondScreenStatusMonitor", s.SecondScreenStatusMonitor);
        W(sb, "SecondScreenMode", s.SecondScreenMode);
        W(sb, "SecondScreenWindow", s.SecondScreenWindow);
        W(sb, "SecondScreenShare", s.SecondScreenShare);
        W(sb, "SecondScreenSharePercent", s.SecondScreenSharePercent);
        W(sb, "SecondScreenHud", s.SecondScreenHud);
        W(sb, "SecondScreenLayout", s.SecondScreenLayout);
        W(sb, "SecondScreenBoard", s.SecondScreenBoard);
        W(sb, "SecondScreenShip", s.SecondScreenShip);
        W(sb, "SecondScreenLog", s.SecondScreenLog);
        W(sb, "SecondScreenStatus", s.SecondScreenStatus);
        W(sb, "SecondScreenSplit", s.SecondScreenSplit);
        W(sb, "ClassFootnote", s.ClassFootnote);
        W(sb, "HullBar", s.HullBar);
        W(sb, "Labels", s.Labels);
        W(sb, "TransparentHud", s.TransparentHud);
        W(sb, "LcdApps", s.LcdApps);
        W(sb, "TransparentLcd", s.TransparentLcd);
        for (int i = 0; i < s.LcdViews.Length; i++) W(sb, "LcdView" + (i + 1), s.LcdViews[i]);
        foreach (var p in s.Panels.Values.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            sb.AppendLine();
            sb.AppendLine("[Panel " + p.Key + "]");
            W(sb, "X", p.X); W(sb, "Y", p.Y); W(sb, "Scale", p.Scale);
            if (p.W > 0) W(sb, "Width", p.W);
            W(sb, "Visible", p.Visible);
        }
        foreach (var t in s.Themes)
        {
            sb.AppendLine();
            sb.AppendLine("[Theme " + t.Name + "]");
            WriteTheme(sb, t);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + ".tmp";
        File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(false));
        if (File.Exists(path)) File.Delete(path);
        File.Move(temp, path);
    }

    private static void WriteTheme(StringBuilder sb, HudTheme t)
    {
        foreach (var slot in HudTheme.ColorSlots) W(sb, slot, t.GetSlot(slot).ToString());
        W(sb, "Style", t.Style.ToString());
        W(sb, "BackgroundOpacity", t.BackgroundOpacity);
        W(sb, "Opacity", t.Opacity);
        W(sb, "Scale", t.Scale);
        W(sb, "Font", t.Font);
        W(sb, "NumberFont", t.NumberFont);
        W(sb, "UppercaseTitles", t.UppercaseTitles);
        W(sb, "Backdrop", t.Backdrop);
        W(sb, "BackdropStrength", t.BackdropStrength);
        W(sb, "Frame", t.Frame);
        W(sb, "Shape", t.Shape);
        W(sb, "Outline", t.Outline);
        W(sb, "Logo", t.Logo);
        W(sb, "LogoPlacement", t.LogoPlacement.ToString());
        W(sb, "LogoSize", t.LogoSize);
        W(sb, "LogoOpacity", t.LogoOpacity);
        W(sb, "LogoTint", t.LogoTint);
        W(sb, "LogoStretch", t.LogoStretch);
        W(sb, "Insignia", t.Insignia);
        W(sb, "InsigniaPlacement", t.InsigniaPlacement.ToString());
    }

    private static void ReadTheme(HudTheme t, string k, string v)
    {
        if (Array.IndexOf(HudTheme.ColorSlots, k) >= 0)
        {
            if (HudColor.TryParse(v, out var c)) t.SetSlot(k, c);
            return;
        }
        switch (k)
        {
            case "Style": if (Enum.TryParse(v, true, out HudStyle st)) t.Style = st; break;
            case "BackgroundOpacity": t.BackgroundOpacity = Float(v, t.BackgroundOpacity); break;
            case "Opacity": t.Opacity = Float(v, t.Opacity); break;
            case "Scale": t.Scale = Float(v, t.Scale); break;
            case "Font": t.Font = v; break;
            case "NumberFont": t.NumberFont = v; break;
            case "UppercaseTitles": t.UppercaseTitles = Bool(v, t.UppercaseTitles); break;
            case "Backdrop": t.Backdrop = Bool(v, t.Backdrop); break;
            case "BackdropStrength": t.BackdropStrength = Float(v, t.BackdropStrength); break;
            case "Frame": t.Frame = v; break;
            case "Shape": t.Shape = v; break;
            case "Outline": t.Outline = Bool(v, t.Outline); break;
            case "Logo": t.Logo = v; break;
            case "LogoPlacement": if (Enum.TryParse(v, true, out LogoPlacement lp)) t.LogoPlacement = lp; break;
            case "LogoSize": t.LogoSize = Float(v, t.LogoSize); break;
            case "LogoOpacity": t.LogoOpacity = Float(v, t.LogoOpacity); break;
            case "LogoTint": t.LogoTint = Bool(v, t.LogoTint); break;
            case "LogoStretch": t.LogoStretch = Bool(v, t.LogoStretch); break;
            case "Insignia": t.Insignia = v; break;
            case "InsigniaPlacement": if (Enum.TryParse(v, true, out LogoPlacement ip)) t.InsigniaPlacement = ip; break;
            case "LogoX": t.LogoX = Float(v, t.LogoX); break;
            case "LogoY": t.LogoY = Float(v, t.LogoY); break;
            case "LogoFront": t.LogoFront = Bool(v, t.LogoFront); break;
            case "InsigniaX": t.InsigniaX = Float(v, t.InsigniaX); break;
            case "InsigniaY": t.InsigniaY = Float(v, t.InsigniaY); break;
            case "InsigniaFront": t.InsigniaFront = Bool(v, t.InsigniaFront); break;
            case "LogoPanels": t.LogoPanels = v.Trim(); break;
            case "InsigniaPanels": t.InsigniaPanels = v.Trim(); break;
            case "Mark": { var m = PanelMark.Parse(v); if (m != null) t.Marks.Add(m); } break;
        }
    }

    private static void W(StringBuilder sb, string k, string v) => sb.Append(k).Append('=').AppendLine((v ?? "").Replace("\r", "").Replace("\n", " "));
    private static void W(StringBuilder sb, string k, bool v) => W(sb, k, v ? "true" : "false");
    private static void W(StringBuilder sb, string k, float v) => W(sb, k, v.ToString("0.###", CultureInfo.InvariantCulture));

    private static bool Bool(string v, bool fallback) => bool.TryParse(v, out var b) ? b : fallback;
    private static float Float(string v, float fallback) =>
        float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : fallback;
}
