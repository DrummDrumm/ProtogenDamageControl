using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Sandbox;
using Sandbox.Game.World;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage.Game;
using VRage.Utils;
using VRageMath;

namespace ProtogenHullView;

/// <summary>
/// The settings window: Pulsar's Config button for the plugin, or /hull settings in game. Tabs split it into the panel,
/// the look, the second screen and help. Changes apply (and are saved) at once; the right side previews the panel as it will look.
/// Laid out like the Camera Overlays and System Map windows.
/// </summary>
internal sealed partial class SettingsScreen : MyGuiScreenBase
{
    private const float RowH = 0.046f, W = 0.86f, H = 0.97f, CtrlW = 0.17f;
    private const float MinBack = 0.96f;
    private static readonly Vector4 Tint = new Vector4(0.02f, 0.03f, 0.05f, 0.82f);
    private static readonly Vector4 Gold = new Vector4(1f, 0.75f, 0.35f, 1);
    private static readonly string[] Pages = { "Settings", "Style", "2nd Screen", "Help" };
    public const int HelpPage_ = 3;
    private static readonly string[] Turns = { "0°", "90°", "180°", "270°" };
    /// <summary>The Layout choice: what Combined, Minimal and ShipOnly add up to on the HUD.</summary>
    private static readonly string[] Layouts = { "Two panels", "One panel", "Compact", "Ship only", "Log only" };
    private static int LayoutOf(HullSettings s) => s.Layout;
    private static readonly string[] ScreenLayouts = { "Same as the HUD", "Two panels", "One panel", "Compact", "Ship only", "Log only" };
    private static readonly string[] ScreenBoards = { "Same as the HUD", "Off", "In the panel", "Own strip" };
    /// <summary>The 2nd Screen tab's preview shows the second screen's panels, the other tabs' the HUD's.</summary>
    private static bool OnScreenPage => page == 2;
    /// <summary>The Settings tab's preview is the whole screen to scale, where the panels are placed; the Style and
    /// 2nd Screen tabs show only the panels, as large as they fit.</summary>
    private static bool OnMapPage => page == 0;
    /// <summary>The controls are made anew before the next frame (not from inside a control's own event).</summary>
    private bool remake;
    // the preview is the whole screen to scale: our panels where they are (dragged to move, by the corner to size),
    // the other plugins' HUD parts and the game's as outlines
    private readonly Dictionary<string, RectangleF> mapRects = new Dictionary<string, RectangleF>(StringComparer.OrdinalIgnoreCase);
    private string mapDrag, mapHover;
    private bool mapSize, mapMoved;
    private Vector2 mapGrab;
    private float mapM = 1, mapX, mapY, mapW0, mapScale0;
    private const float MapCorner = 12;
    private static readonly string[] Keys = { "Ctrl+Shift+\\", "Alt+H", "Ctrl+Alt+H", "Ctrl+Shift+H", "none" };
    private static SettingsScreen open;
    /// <summary>The page shown (kept while the game runs).</summary>
    private static int page;
    private readonly HudCanvas overlay = new HudCanvas();
    private int columnStart;
    private float columnTop, y, labelX, controlX;
    /// <summary>Waiting for the shared mouse cursor's new binding.</summary>
    private bool binding;

    public override void HandleInput(bool receivedFocusInThisUpdate)
    {
        if (!binding)
        {
            bool taken = false;
            try { taken = LayoutInput() || MapInput(); } catch (Exception e) { mapDrag = null; Plugin.Log.Throttled("preview mouse: " + e.Message); }
            if (!taken) base.HandleInput(receivedFocusInThisUpdate);
            return;
        }
        try
        {
            if (!SharedCursor.Capture(VRage.Input.MyInput.Static)) return;
        }
        catch (Exception e) { Plugin.Log.Throttled("key capture: " + e.Message); }
        binding = false;
        RecreateControls(false);
    }
    private Vector4? preview; // x, y (from the window's middle), width, height
    private string note;
    private bool wasSuspended;

    public static bool IsOpen => open != null;

    public static void Open(int startPage = -1)
    {
        if (open != null) return;
        try
        {
            if (startPage >= 0) page = startPage;
            open = new SettingsScreen();
            MyGuiSandbox.AddScreen(open);
        }
        catch (Exception e) { open = null; Plugin.Log.Write("can't open the settings window: " + e.Message); }
    }

    private SettingsScreen() : base(new Vector2(0.5f, 0.5f), MyGuiConstants.SCREEN_BACKGROUND_COLOR, new Vector2(W, H), false, null,
        Math.Max(MinBack, MySandboxGame.Config.UIBkOpacity), Math.Max(MinBack, MySandboxGame.Config.UIOpacity))
    {
        EnabledBackgroundFade = true;
        CloseButtonEnabled = true;
        // only the preview draws the panel while this is up
        wasSuspended = HullOverlay.Suspended;
        HullOverlay.Suspended = true;
        Closed += (s, unloading) => { open = null; HullOverlay.Suspended = wasSuspended; HullOverlay.ClearCache(); };
        RecreateControls(true);
    }

    public override string GetFriendlyName() => "ProtogenHullViewSettings";

    private static void Set(Action<HullSettings> change)
    {
        try { HullConfig.Change(change); }
        catch (Exception e) { Plugin.Log.Throttled("setting failed: " + e.Message); }
    }

    public override void RecreateControls(bool constructor)
    {
        base.RecreateControls(constructor);
        preview = null;
        layoutPreview = null;
        if (page < 0 || page >= Pages.Length) page = 0;
        var caption = AddCaption("Protogen Systems Damage Control");
        float top = caption.Position.Y + caption.Size.Y / 2 + 0.02f;

        // ---- tabs
        float tabW = (W - 0.06f) / Pages.Length;
        for (int i = 0; i < Pages.Length; i++)
        {
            int p = i;
            var tab = new MyGuiControlButton(new Vector2(-W / 2 + 0.03f + tabW * i + tabW / 2, top), text: new StringBuilder(Pages[i]),
                originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP, onButtonClick: b => { page = p; RecreateControls(false); })
                { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(tabW - 0.006f, 0.04f), Checked = i == page };
            Controls.Add(tab);
            if (i == page)
                Controls.Add(new MyGuiControlPanel(new Vector2(tab.Position.X, top + 0.04f), new Vector2(tabW - 0.006f, 0.005f), Gold,
                    MyGuiConstants.BLANK_TEXTURE, originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP));
        }
        top += 0.065f;

        float leftL = -W / 2 + 0.03f, leftC = -0.2f, rightL = 0.04f;
        switch (page)
        {
            case 1: StylePage(top, leftL, leftC, rightL); break;
            case 2: ScreenPage(top, leftL, leftC, rightL); break;
            case 3: HelpPage(top); break;
            default: SettingsPage(top, leftL, leftC, rightL); break;
        }

        // ---- bottom
        float bottom = H / 2 - 0.025f;
        Controls.Add(new MyGuiControlButton(new Vector2(-0.1f, bottom), text: new StringBuilder("Defaults"),
            toolTip: "Reset every setting here. Panel places, custom themes and ship baselines are kept.", originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM,
            onButtonClick: b => { Set(s => s.ResetOptions()); note = "Settings back to their defaults."; RecreateControls(false); }));
        Controls.Add(new MyGuiControlButton(new Vector2(0.1f, bottom), text: new StringBuilder("Close"),
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM, onButtonClick: b => CloseScreen()));
        Controls.Add(new MyGuiControlButton(new Vector2(W / 2 - 0.03f, bottom), text: new StringBuilder("Discord"), toolTip: DiscordLink.Tip,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_BOTTOM, onButtonClick: b => DiscordLink.Open()));
        string foot = note ?? "Changes apply and are saved at once. /hull settings opens this window in game.";
        note = null;
        Controls.Add(new MyGuiControlLabel(new Vector2(0, bottom - 0.052f), text: foot,
            textScale: 0.7f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_BOTTOM) { ColorMask = new Vector4(0.7f, 0.7f, 0.7f, 1) });
    }

    // ------------------------------------------------------------------ pages

    /// <summary>The Settings tab: what the HUD shows and when, the LCD apps, and the whole screen to place the panels on.</summary>
    private void SettingsPage(float top, float leftL, float leftC, float rightL)
    {
        var s = HullConfig.Current;
        Column(leftL, leftC, top);
        Section("HUD");
        Check("Show Damage Control", "Everything this plugin draws: the panels on the HUD, the LCD apps and the second screen (/hull on, /hull off).",
            s.Enabled, v => { Set(x => x.Enabled = v); remake = true; });
        int layout = LayoutOf(s);
        Combo("Layout", "How the HUD shows the ship.\n" +
            "Two panels: the ship's picture and the damage log as two panels you can place apart.\n" +
            "One panel: both together in one Damage Control panel.\n" +
            "Compact: one panel with the picture and only what is wrong under it; you pick how many lines.\n" +
            "Ship only: just the ship's picture with its damage marks, no panel, title, frame, background or text (/hull shiponly).\n" +
            "Log only: the damage log and the status board, without the ship's picture (/hull logonly). The picture isn't drawn at all then, unless the second screen or an LCD shows it.",
            Layouts, layout, i =>
            {
                Set(x => { x.ShipOnly = i == 3; x.LogOnly = i == 4; x.Minimal = i == 2; if (i < 3) x.Combined = i != 0; });
                remake = true;
            });
        if (layout == 3) Note("Ship only has no panel, so no panel options.");
        else
        {
            Combo("Status board", "A row of icons, one per critical system: drives, RCS, power, tanks, helm, weapons and hull. Green: all good. " +
                "Amber: some damage, everything still works. Red: a block lost, broken or under half. Grey: none left. " +
                "Own strip is a slim panel of its own; drag it in the preview.",
                new[] { "Off", "In the panel", "Own strip" }, Math.Max(0, Array.IndexOf(HullSettings.StatusBoards, s.StatusBoard)),
                i => { Set(x => x.StatusBoard = HullSettings.StatusBoards[i]); remake = true; });
            if (s.StatusBoard != "off")
                Combo("Board style", "How the status board is drawn. Game icons: your own blocks' pictures from the build menu, tinted. Line art: thin outlines. " +
                    "Solid badges: coloured tiles. Ring gauges: a ring showing how much still works, with a count. Slim line: one text-high row.",
                    new[] { "Game icons", "Line art", "Solid badges", "Ring gauges", "Slim line" }, Math.Max(0, Array.IndexOf(PanelRenderer.StatusStyles, s.StatusStyle)),
                    i => Set(x => x.StatusStyle = PanelRenderer.StatusStyles[i]));
            if (layout != 2 && s.StatusBoard != "off")
                Check("Board details", "Under the status board, a line for each system with a fault: its worst block, what it needs (rebuild or weld) " +
                    "and how many more of that system have a fault (/hull details).", s.BoardDetail, v => Set(x => x.BoardDetail = v));
            if (layout == 2)
            {
                // only Compact takes these: the other layouts list the worst four blocks and six log lines
                Slider("Damage lines", s.DamageLines, 0, 10, v => Set(x => x.DamageLines = (int)Math.Round(v)), v => ((int)Math.Round(v)).ToString(),
                    "How many of the worst-hit blocks are listed under the picture.");
                Slider("Log lines", s.LogLines, 0, 10, v => Set(x => x.LogLines = (int)Math.Round(v)), v => ((int)Math.Round(v)).ToString(),
                    "How many lines of the damage log are shown.");
            }
            Check("Class footnote", "The ship's class under the panel: its ship core class on servers that use ship cores, else large ship, small ship or station.", s.ClassFootnote, v => Set(x => x.ClassFootnote = v));
            Check("Hull intact bar", "The \"Hull intact\" bar with its block count. Off leaves it out of the panel and the LCD damage log.", s.HullBar, v => Set(x => x.HullBar = v));
            Check("Transparent panel", "Leave out the panel's dark backing on the HUD: only the lines, text and ship are drawn.",
                s.TransparentHud, v => Set(x => x.TransparentHud = v));
        }
        EndColumn();

        Column(leftL, leftC, y + 0.02f);
        Section("LCD APPS");
        Check("LCD apps", "Add the Damage Control scripts to every LCD's script list (Edit text > Content: Script): Hull, Damage Log and View 1 to 4. " +
            "They show the ship the screen is on, on this PC only. The Help tab has more.",
            s.LcdApps, v => Set(x => x.LcdApps = v));
        Check("Transparent background", "LCD apps leave the screen's own background showing. On a transparent LCD you see through it.",
            s.TransparentLcd, v => Set(x => x.TransparentLcd = v));
        EndColumn();

        Column(leftL, leftC, y + 0.03f);
        Buttons((HullConfig.Current.MouseOnPanels ? "Mouse on panels: on" : "Mouse on panels: off",
                "With the mouse key held: drag a panel to move it, mouse wheel to size it (Shift+wheel: width), right click to hide it.", () =>
            {
                Set(x => x.MouseOnPanels = !x.MouseOnPanels);
                RecreateControls(false);
            }),
            (binding ? "Press, then let go..." : "Mouse key: " + SharedCursor.Binding,
                "Held for the mouse cursor; shared by all the Protogen plugins. Click, then press a key or a side mouse button, or hold modifiers and let go. Esc keeps it, Delete puts Ctrl+Alt back.", () =>
            {
                binding = true;
                SharedCursor.BeginCapture();
                RecreateControls(false);
            }));

        // the right side: the whole screen to place the panels on, when they show, and what is done to the ship's record
        float under = 0.012f + RowH * 0.9f + 5 * RowH + 0.02f + RowH * 1.3f;
        float ph = H / 2 - 0.125f - top - under - 0.03f;
        PreviewBox(rightL, top, ph);
        Column(rightL, rightL + 0.13f, top + ph + 0.03f);
        Section("WHEN IT SHOWS");
        CheckFirst("Hide with the game HUD", "Hide the panel when the game's HUD is hidden or minimal.", s.HideWithGameHud, v => Set(x => x.HideWithGameHud = v));
        CheckFirst("In first person", "Show the panel in first person as well as third.", s.ShowInFirstPerson, v => Set(x => x.ShowInFirstPerson = v));
        CheckFirst("On foot near the ship", "Keep showing your last ship's panel after you leave the seat, while you are close to it.",
            s.ShowOnFoot, v => { Set(x => x.ShowOnFoot = v); remake = true; });
        if (s.ShowOnFoot)
            Slider("On-foot range", s.ShowOnFootRange, 5, 500, v => Set(x => x.ShowOnFootRange = (float)Math.Round(v / 5) * 5), v => (Math.Round(v / 5) * 5) + " m",
                "How close you must be to the ship for the panel to show on foot.");
        else y += RowH;
        var keys = Keys.ToList();
        int ki = keys.FindIndex(k => string.Equals(k, s.ToggleKey, StringComparison.OrdinalIgnoreCase));
        if (ki < 0) { keys.Insert(0, s.ToggleKey); ki = 0; }
        Combo("Show/hide key", "The key that shows or hides the panel. Any other key: /hull key <keys>, e.g. /hull key Alt+J.",
            keys, ki, i => Set(x => x.ToggleKey = keys[i]));
        y += 0.02f;
        Buttons(("Place panels", "Drag, size and hide the panels over the game itself (/hull move). Enter saves, Esc cancels. A panel hidden there is shown again there.", () =>
            {
                wasSuspended = true; // the move screen shows the panels itself, and lets them draw again when it closes
                CloseScreen();
                // saved (Enter) or cancelled (Esc): back to this page
                MyGuiSandbox.AddScreen(new MoveScreen(() => Open(0)));
            }),
            ("Reset baseline", "Make the ship as it is now the baseline, so nothing counts as lost, and clear its log (/hull reset).", () =>
            {
                var g = MySession.Static != null ? HullOverlay.CurrentGrid() : null;
                note = g == null ? "Sit in a ship first." : HullMonitor.Reset(g);
                RecreateControls(false);
            }),
            ("Clear log", "Empty the damage log (/hull clear).", () =>
            {
                var g = MySession.Static != null ? HullOverlay.CurrentGrid() : null;
                note = g == null ? "Sit in a ship first." : HullMonitor.ClearLog(g);
                RecreateControls(false);
            }));
    }

    /// <summary>The Style tab: how the panels and the ship look, with the panels alone in the preview.</summary>
    private void StylePage(float top, float leftL, float leftC, float rightL)
    {
        var s = HullConfig.Current;
        Column(leftL, leftC, top);
        Section("LOOK");
        var styles = HullRenderer.StyleNames.ToList();
        Combo("Panel style", "Colours and how damage is marked; it also picks the ship look that goes with it (change that after, in Ship look). Auto picks from the theme: UNN and Corporate deck, MCRN tactical, OPA radar, the rest classic.",
            styles.Select(Cap).ToList(), Math.Max(0, styles.IndexOf(s.Style)), i =>
            {
                string st = styles[i];
                string look = HullRenderer.ShipLookFor(st);
                Set(x => { x.Style = st; if (look != null) x.ShipLook = look; });
                RecreateControls(false);
            });
        var looks = ShipWireframe.LookNames.ToList();
        Combo("Ship look", "How the ship itself is drawn. A new look redraws the pictures once. Picking a panel style sets it too.",
            looks.Select(LookLabel).ToList(), Math.Max(0, looks.IndexOf(s.ShipLook)), i => Set(x => { x.ShipLook = looks[i]; }));
        var themes = HullConfig.AllThemes().Select(t => t.Name).ToList();
        int ti = themes.FindIndex(n => string.Equals(n, HullConfig.Theme.Name, StringComparison.OrdinalIgnoreCase));
        Combo("Theme", "The panel's colours and frame.", themes, Math.Max(0, ti), i => Set(x => x.Theme = themes[i]));
        Combo("Ship colour", "The colour of the ship's lines: the theme's own, or cyan, amber, phosphor green, mono white, cream (the Scan style's) or MCRN red whatever the theme (/hull color amber).",
            HullRenderer.ShipColorLabels.ToList(), Math.Max(0, Array.IndexOf(HullRenderer.ShipColors, s.ShipColor)), i => Set(x => x.ShipColor = HullRenderer.ShipColors[i]));

        Section("BACKGROUND");
        Combo("Hull view", "What is drawn behind the ship's pictures. Theme's own: the one the theme comes with. Or none, or any theme's or style's background on this theme.",
            HullRenderer.PatternLabels, Math.Max(0, Array.IndexOf(HullRenderer.PatternNames, s.PanelBackground)), i => Set(x => x.PanelBackground = HullRenderer.PatternNames[i]));
        Slider("Strength", s.PanelBackgroundStrength * 100, 10, 100, v => Set(x => x.PanelBackgroundStrength = v / 100f), v => (int)Math.Round(v) + "%",
            "How strongly a picked background shows (not the theme's own).");
        Combo("Readouts", "What is drawn behind the readouts (the rows of text). It is dimmed so the text stands clear.",
            HullRenderer.PatternLabels, Math.Max(0, Array.IndexOf(HullRenderer.PatternNames, s.InfoBackground)), i => Set(x => x.InfoBackground = HullRenderer.PatternNames[i]));
        Slider("Strength", s.InfoBackgroundStrength * 100, 10, 100, v => Set(x => x.InfoBackgroundStrength = v / 100f), v => (int)Math.Round(v) + "%",
            "How strongly a picked readouts background shows (not the theme's own).");

        Section("DRAWING");
        Check("Save every look", "Once the ship is drawn, draws and saves it in the other looks too, in the background (a few minutes and about 75 MB a ship, one core). Changing the look later then only loads saved pictures. Off: each look is saved the first time it is shown (/hull ahead).",
            s.SaveAhead, v => Set(x => x.SaveAhead = v));
        Check("Fast drawing", "Draws the turning pictures on up to half your processor's cores, several times quicker. Off: two cores, if the game stutters while a ship is drawn. The pictures are the same either way.",
            s.FastDraw, v => Set(x => x.FastDraw = v));
        Check("Draw on the graphics card", "Draws the 3D pictures on the graphics card: a whole turning set in a second or two instead of up to a minute. Off, or if the card can't: the processor draws them, as before. The lines are the same but for a pixel here and there (/hull gpu, /hull gputest times both).",
            s.GpuDraw, v => { Set(x => x.GpuDraw = v); if (v) HullDraw.Retry(); });
        EndColumn();

        // the right side: the preview, and under it the angle it is seen from
        float under = 0.012f + RowH * 0.9f + 6 * RowH + RowH * 1.3f;
        float ph = Math.Max(0.2f, H / 2 - 0.125f - top - under - 0.03f);
        PreviewBox(rightL, top, ph);
        Column(rightL, rightL + 0.13f, top + ph + 0.03f);
        Section("3D VIEW");
        CheckFirst("Turns", "The line art turns slowly. Off: a still picture from one angle, drawn large and sharp (a few seconds the first time).", s.Spin, v => { Set(x => x.Spin = v); RecreateControls(false); });
        Slider("Turn", (float)(s.Yaw * 180 / Math.PI), 0, 354, v => Set(x => { x.Spin = false; x.Yaw = (float)(Math.Round(v / 6) * 6 * Math.PI / 180); }),
            v => (int)(Math.Round(v / 6) * 6) + " deg", "The still turned about the ship's vertical: seen from starboard at 0, from ahead at 90, from port at 180, from astern at 270. Moving it stops the turning.");
        Slider("Roll", s.TurnRoll, -180, 180, v => Set(x => x.TurnRoll = v), v => (int)(Math.Round(v / 6) * 6) + " deg",
            "The ship rolled about its length, in the still and in the turning view (which always turns like a turntable). Steps of 6 degrees; each is drawn once and saved (/hull roll 90).");
        Slider("Tilt", s.TurnTilt, -90, 90, v => Set(x => x.TurnTilt = v), v => (int)(Math.Round(v / 6) * 6) + " deg",
            "How far the view is tilted: from above or below the ship (90 looks straight down). Steps of 6 degrees; each is drawn once and saved.");
        CheckFirst("Level turning", "The ship is tilted first and then turns about the picture's upright, so the turning stays level on the screen whatever the tilt. Off: the ship turns about its own vertical and Tilt is how far above or below you watch it from, so the turning looks tipped. Each is drawn once and saved (/hull level).",
            s.TurnLevel, v => Set(x => x.TurnLevel = v));
        {
            var views = new (string, string, Action)[4];
            for (int i = 0; i < 4; i++)
            {
                int n = i + 1;
                bool on = !s.Spin && s.StaticView == n;
                views[i] = ((on ? "[View " + n + "]" : "View " + n) + (s.HasView(n) ? "" : " +"),
                    "Static view " + n + " of 4: a still of the ship with its own turn, roll and tilt. Click to show it; the sliders above then change it and it is kept. One marked + is not set yet and takes the angle on show now; the one in brackets is on show (/hull view " + n + ").",
                    () =>
                    {
                        float held = HullConfig.Current.Spin ? HullRenderer.SpinYaw(HullMonitor.Now) : HullConfig.Current.Yaw;
                        Set(x => x.SelectView(n, held));
                        RecreateControls(false);
                    });
            }
            Buttons(views);
        }
        CheckFirst("Labels", "Label the command deck, engineering and the main drives on the ship's pictures, with a dashed line to each.",
            s.Labels, v => Set(x => x.Labels = v));
        CheckFirst("Damage labels", "Name the worst-hit system blocks on the ship's pictures (up to three: lost first, then not working, then most damaged), " +
            "each in its mark's colour with a dashed line to the mark (/hull damagelabels).",
            s.DamageLabels, v => Set(x => x.DamageLabels = v));
    }

    /// <summary>The 2nd Screen tab: the panels in a window on a second screen, alone or beside the System Map.</summary>
    private void ScreenPage(float top, float leftL, float leftC, float rightL)
    {
        var s = HullConfig.Current;
        if (!SecondScreen.Available)
        {
            Controls.Add(new MyGuiControlLabel(new Vector2(leftL, top + 0.02f), text: "The second-screen window is " + SecondScreen.Unavailable + ". The panels stay on the HUD and the LCDs.", textScale: 0.7f,
                originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER) { ColorMask = new Vector4(0.75f, 0.75f, 0.75f, 1) });
            return;
        }
        Column(leftL, leftC, top);
        Section("SECOND SCREEN");
        Check("On a second screen", "Show the panels in a window of their own on another monitor, as large as they fit (/hull screen). Needs a second monitor: with one it stays off and opens once another is connected. " +
            "Double-click the window to switch between filling the screen and a normal window you can move and size. It never takes the keyboard or mouse from the game.",
            s.SecondScreen, v => { SecondScreen.Set(v); RecreateControls(false); });
        MonitorCombo("Monitor", "Which monitor the window goes on (never the one the game is on). Auto: with the other Protogen windows, else the one it was last on.",
            s.SecondScreenDevice, null);
        Check("On the HUD too", "Keep the panels on the game's HUD while they are on the second screen. Off: they are only on the second screen while its window is open.",
            s.SecondScreenHud, v => Set(x => x.SecondScreenHud = v));

        Section("WHAT IT SHOWS");
        Combo("Layout", "What the second screen shows, whatever the HUD shows (/hull screen layout).\n" +
            "Same as the HUD: follows Layout on the Settings tab.\n" +
            "Two panels: the ship's picture and the damage log side by side.\n" +
            "One panel: both in one Damage Control panel.\n" +
            "Compact: the picture with only what is wrong under it (the Settings tab's line counts).\n" +
            "Ship only: just the ship's picture with its damage marks.\n" +
            "Log only: the damage log and the status board, without the picture.",
            ScreenLayouts, Math.Max(0, Array.IndexOf(HullSettings.ScreenLayouts, s.SecondScreenLayout)),
            i => { Set(x => x.SecondScreenLayout = HullSettings.ScreenLayouts[i]); remake = true; });
        Combo("Status board", "The status board on the second screen, whatever the HUD shows (/hull screen board). " +
            "Same as the HUD: follows Status board on the Settings tab. Off: none. In the panel: under the picture. Own strip: a strip of its own. Ship only has no board.",
            ScreenBoards, Math.Max(0, Array.IndexOf(HullSettings.ScreenBoards, s.SecondScreenBoard)),
            i => { Set(x => x.SecondScreenBoard = HullSettings.ScreenBoards[i]); remake = true; });
        Check("Ship picture", "Show the ship's picture on the second screen. In One panel and Compact the picture's panel holds the damage list too, so this switches that whole panel.",
            s.SecondScreenShip, v => { Set(x => x.SecondScreenShip = v); SecondScreen.Relayout(); remake = true; });
        Check("Damage log", "Show the damage log panel on the second screen (in Two panels and Log only).",
            s.SecondScreenLog, v => { Set(x => x.SecondScreenLog = v); SecondScreen.Relayout(); remake = true; });
        Check("Status board strip", "Show the status board on the second screen when it has a strip of its own (Status board: Own strip).",
            s.SecondScreenStatus, v => { Set(x => x.SecondScreenStatus = v); SecondScreen.Relayout(); remake = true; });
        Check("Each in its own window", "Give each panel shown on the second screen a window of its own: each gets its own button in the second screen's row " +
            "and its own box in the shared layout, to place and size apart (drag them in the preview on the right, or Edit on 2nd screen).",
            s.SecondScreenSplit, v => { Set(x => x.SecondScreenSplit = v); SecondScreen.Relayout(); RecreateControls(false); });
        if (s.SecondScreenSplit)
        {
            // each panel's window on a monitor of its own choosing
            const string tip = " window goes on (never the one the game is on). Auto: with the others, on the leading window's monitor.";
            if (s.SecondScreenShip) MonitorCombo("Ship monitor", "Which monitor the ship's" + tip, s.SecondScreenShipMonitor, HullSettings.ViewKey);
            if (s.SecondScreenLog) MonitorCombo("Log monitor", "Which monitor the damage log's" + tip, s.SecondScreenLogMonitor, HullSettings.LogKey);
            if (s.SecondScreenStatus) MonitorCombo("Board monitor", "Which monitor the status board's" + tip, s.SecondScreenStatusMonitor, HullSettings.StatusKey);
        }

        Section("SHARE WITH THE SYSTEM MAP");
        Combo("Share the screen", "Share the monitor with the SDX2 3D Star Map's own second-screen window: the map leaves a strip free along one side and the panels stand in it. " +
            "The window goes to the monitor the map is on. While the map's window isn't open (or isn't filling its screen) the panels fill the whole screen. Needs a 3D Star Map build that knows about sharing.",
            SecondScreen.ShareLabels, Math.Max(0, Array.IndexOf(SecondScreen.Shares, s.SecondScreenShare)), i => Set(x => x.SecondScreenShare = SecondScreen.Shares[i]));
        Slider("Share", s.SecondScreenSharePercent, 10, 70, v => Set(x => x.SecondScreenSharePercent = (int)(Math.Round(v / 5) * 5)), v => (int)(Math.Round(v / 5) * 5) + "%",
            "How much of the monitor the panels take: of its width beside the map, of its height above or below it.");
        EndColumn();
        y += 0.02f;
        foreach (string line in new[]
        {
            "Now: " + SecondScreen.State + ".",
        })
        {
            Controls.Add(new MyGuiControlLabel(new Vector2(leftL, y), text: line, textScale: 0.7f,
                originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER) { ColorMask = new Vector4(0.75f, 0.75f, 0.75f, 1) });
            y += RowH * 0.75f;
        }
        // the shared second screen on the right, the panels' preview under it with the room that's left
        float end = SharedScreenControls(rightL, top);
        float room = H / 2 - 0.11f - end;
        if (room >= 0.12f) PreviewBox(rightL, end + 0.004f, room);
    }

    /// <summary>The Help tab: the topics of <see cref="HullHelp"/> in a scrolling box, above the window's bottom rows.</summary>
    private void HelpPage(float top)
    {
        float h = H / 2 - 0.025f - 0.09f - top;
        var box = new MyGuiControlMultilineText(new Vector2(-W / 2 + 0.03f, top), new Vector2(W - 0.06f, h), textScale: 0.75f,
            textAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP, drawScrollbarV: true, drawScrollbarH: false,
            textBoxAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP);
        box.OriginAlign = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP;
        var body = new Vector4(0.9f, 0.9f, 0.9f, 1);
        bool first = true;
        foreach (var (title, text) in HullHelp.Topics)
        {
            if (!first) box.AppendLine();
            first = false;
            box.AppendText(title, "White", 0.8f, Gold);
            box.AppendLine();
            foreach (var line in text.Split('\n'))
            {
                box.AppendText(line, "Blue", 0.72f, body);
                box.AppendLine();
            }
        }
        Controls.Add(box);
    }

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

    private static string LookLabel(string look)
    {
        switch (look)
        {
            case "lines": return "Lines";
            case "xray": return "X-ray";
            case "blend": return "Blend";
            case "glow": return "Glow (blueprint)";
            case "streak": return "Streak (radar)";
            default: return Cap(look);
        }
    }

    // ------------------------------------------------------------------ preview

    private void PreviewBox(float x, float top, float h)
    {
        float pw = W / 2 - x - 0.03f;
        Controls.Add(new MyGuiControlLabel(new Vector2(x, top + 0.012f), text: "PREVIEW", textScale: 0.75f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER)
            { ColorMask = Gold });
        var s = HullConfig.Current;
        var grey = new Vector4(0.7f, 0.7f, 0.7f, 1);
        // what the box shows, said beside its title: the layout, whose ship, and what is left out
        string what;
        if (!s.Enabled) what = "off";
        else if (OnMapPage) what = "whole screen: drag a panel to move it, its corner to size it";
        else
        {
            var g = MySession.Static != null ? SafeGrid() : null;
            bool live = false;
            try { live = g != null && (HullOverlay.Panels(g)?.Count ?? 0) > 0; } catch { }
            bool scr = OnScreenPage;
            int lay = scr ? s.ScreenLayout : LayoutOf(s);
            what = (scr ? "second screen: " : "") + Layouts[lay].ToLowerInvariant() + ", " + (live ? "your ship" : "an example ship");
        }
        Controls.Add(new MyGuiControlLabel(new Vector2(x + pw, top + 0.012f), text: what, textScale: 0.65f,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_CENTER) { ColorMask = grey });
        preview = new Vector4(x, top + 0.035f, pw, h - 0.035f);
        if (!s.Enabled)
        {
            // off: nothing is drawn in game, so nothing is drawn here (not the example ship)
            Controls.Add(new MyGuiControlLabel(new Vector2(x + pw / 2, top + 0.035f + (h - 0.035f) / 2 - 0.012f), text: "Damage Control is off.", textScale: 0.8f,
                originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER) { ColorMask = grey });
            Controls.Add(new MyGuiControlLabel(new Vector2(x + pw / 2, top + 0.035f + (h - 0.035f) / 2 + 0.014f), text: "Tick Show Damage Control on the Settings tab.", textScale: 0.65f,
                originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER) { ColorMask = grey });
        }
    }

    private static Sandbox.Game.Entities.MyCubeGrid SafeGrid()
    {
        try { return HullOverlay.CurrentGrid(); } catch { return null; }
    }

    /// <summary>The screen to scale in the preview box: our panels drawn small where they are on the HUD, and the other
    /// plugins' HUD panels as blue outlines with their names (faint when not drawn now).</summary>
    private void DrawMap(float x, float y, float w, float h)
    {
        var full = MyGuiManager.GetFullscreenRectangle();
        var safe = MyGuiManager.GetSafeFullscreenRectangle();
        if (full.Width <= 0 || full.Height <= 0) return;
        float m = Math.Min((w - 8) / full.Width, (h - 8) / full.Height);
        float mw = full.Width * m, mh = full.Height * m, mx = x + (w - mw) / 2, my = y + (h - mh) / 2;
        var edge = new HudColor(200, 200, 200, 120);
        overlay.Clear();
        overlay.Rect(mx, my, mw, mh, new HudColor(20, 24, 28, 255));
        overlay.Rect(mx, my, mw, 1, edge); overlay.Rect(mx, my + mh - 1, mw, 1, edge); overlay.Rect(mx, my, 1, mh, edge); overlay.Rect(mx + mw - 1, my, 1, mh, edge);
        HudAreas.Begin();
        foreach (var a in HudAreas.Others())
        {
            // kept on the map (an area can hang off the screen's edge)
            float rx = mx + Math.Max(0, a.Item3.X) * mw, ry = my + Math.Max(0, a.Item3.Y) * mh;
            float rw = Math.Min(mx + mw, mx + (a.Item3.X + a.Item3.Z) * mw) - rx, rh = Math.Min(my + mh, my + (a.Item3.Y + a.Item3.W) * mh) - ry;
            if (rw < 2 || rh < 2 || a.Item3.Z * a.Item3.W > 0.9f) continue;      // not what covers the whole screen
            HudAreas.Draw(overlay, a, new RectangleF(rx, ry, rw, rh), 9, 1, false);
        }
        overlay.Replay(0, 0);
        // our own panels as they look, small, at their places
        mapM = m; mapX = mx; mapY = my;
        mapRects.Clear();
        foreach (var p in PreviewPanels())
        {
            var real = HullConfig.Current.GetLayout(p.Key);
            if (!real.Visible) continue;
            var l = real.Copy();
            l.Scale = Math.Max(0.02f, real.Scale * m);
            var at = new Vector2(mx + (safe.Left - full.X + real.X * safe.Width) * m, my + (safe.Top - full.Y + real.Y * safe.Height) * m);
            mapRects[p.Key] = HullOverlay.DrawPanelOnScreen(p, l, at);
        }
        // each with a line round it and a corner to pull, lit under the mouse
        overlay.Clear();
        var theme = HullConfig.Theme;
        foreach (var kv in mapRects)
        {
            var r = kv.Value;
            bool hot = kv.Key == mapDrag || (mapDrag == null && kv.Key == mapHover);
            var c = hot ? theme.Accent : theme.Dim;
            overlay.Rect(r.X - 1, r.Y - 1, r.Width + 2, 1, c); overlay.Rect(r.X - 1, r.Y + r.Height, r.Width + 2, 1, c);
            overlay.Rect(r.X - 1, r.Y, 1, r.Height, c); overlay.Rect(r.X + r.Width, r.Y, 1, r.Height, c);
            overlay.Rect(r.X + r.Width - 6, r.Y + r.Height - 6, 7, 7, c);
        }
        overlay.Replay(0, 0);
    }

    /// <summary>
    /// The mouse on the preview's panels: drag one to move it, pull its bottom right corner to size it; kept when the
    /// button is let go. True while the mouse is busy there (the window's own controls don't get it then).
    /// </summary>
    private bool MapInput()
    {
        var input = VRage.Input.MyInput.Static;
        if (input == null || preview == null || !OnMapPage || !HullConfig.Current.Enabled) { mapDrag = null; mapHover = null; return false; }
        var mouse = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);
        if (mapDrag != null)
        {
            string key = mapDrag;
            var l = HullConfig.Current.GetLayout(key);
            if (!input.IsLeftMousePressed())
            {
                mapDrag = null;
                if (mapMoved) { var keep = l.Copy(); Set(x => x.Panels[key] = keep); }
                return true;
            }
            var full = MyGuiManager.GetFullscreenRectangle();
            var safe = MyGuiManager.GetSafeFullscreenRectangle();
            if (mapSize)
            {
                // the corner follows the mouse across: the height comes with the size
                float w = Math.Max(8, mouse.X - mapGrab.X);
                float scale = Math.Max(0.5f, Math.Min(3f, mapScale0 * w / Math.Max(1f, mapW0)));
                if (Math.Abs(scale - l.Scale) > 0.001f) { l.Scale = scale; mapMoved = true; }
            }
            else if (mapM > 0 && safe.Width > 0 && safe.Height > 0)
            {
                float rx = full.X + (mouse.X - mapGrab.X - mapX) / mapM, ry = full.Y + (mouse.Y - mapGrab.Y - mapY) / mapM;
                float nx = Math.Max(0, Math.Min(0.98f, (rx - safe.Left) / safe.Width)), ny = Math.Max(0, Math.Min(0.98f, (ry - safe.Top) / safe.Height));
                if (Math.Abs(nx - l.X) > 0.0005f || Math.Abs(ny - l.Y) > 0.0005f) { l.X = nx; l.Y = ny; mapMoved = true; }
            }
            return true;
        }
        mapHover = null;
        foreach (var kv in mapRects)
            if (kv.Value.Contains(mouse)) mapHover = kv.Key;
        if (mapHover == null || !input.IsNewLeftMousePressed()) return false;
        var at = mapRects[mapHover];
        mapDrag = mapHover; mapMoved = false;
        mapSize = mouse.X >= at.X + at.Width - MapCorner && mouse.Y >= at.Y + at.Height - MapCorner;
        mapGrab = mapSize ? new Vector2(at.X, at.Y) : mouse - new Vector2(at.X, at.Y);
        mapW0 = at.Width; mapScale0 = HullConfig.Current.GetLayout(mapDrag).Scale;
        return true;
    }

    private List<HudPanel> PreviewPanels()
    {
        var grid = MySession.Static != null ? SafeGrid() : null;
        bool scr = OnScreenPage;
        var list = grid == null ? null : scr ? HullMonitor.ScreenFeed(grid)?.Panels : HullOverlay.Panels(grid);
        if (list == null || list.Count == 0)
        {
            var s = HullConfig.Current;
            PanelRenderer.StatusStyle = s.StatusStyle;
            HullRenderer.Pattern = s.PanelBackground; HullRenderer.PatternStrength = s.PanelBackgroundStrength; HullRenderer.InfoPattern = s.InfoBackground; HullRenderer.InfoPatternStrength = s.InfoBackgroundStrength;
            int lay = scr ? s.ScreenLayout : LayoutOf(s);
            list = HullTracker.Example().Feed(HullConfig.Theme, lay == 1 || lay == 2, lay == 2, s.DamageLines, s.LogLines, scr ? s.ScreenBoard : s.StatusBoard, lay == 3, lay == 4, s.BoardDetail).Panels;
        }
        if (scr)
        {
            // the 2nd Screen tab's switches for each panel
            var c = HullConfig.Current;
            list = list.FindAll(p => !(p.Key == HullSettings.ViewKey && !c.SecondScreenShip) && !(p.Key == HullSettings.LogKey && !c.SecondScreenLog)
                && !(p.Key == HullSettings.StatusKey && !c.SecondScreenStatus));
        }
        return list;
    }

    public override bool Draw()
    {
        if (remake) { remake = false; RecreateControls(false); }
        if (!base.Draw()) return false;
        if (layoutPreview is Vector4 lp)
        {
            try { DrawLayout(lp); }
            catch (Exception e) { layoutPreview = null; Plugin.Log.Throttled("second screen layout preview failed: " + e.Message); }
        }
        if (preview is Vector4 pv)
        {
            try
            {
                var tl = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(pv.X, pv.Y));
                var br = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(GetPosition() + new Vector2(pv.X + pv.Z, pv.Y + pv.W));
                float bw = br.X - tl.X, bh = br.Y - tl.Y;
                overlay.Clear();
                overlay.Rect(tl.X, tl.Y, bw, bh, new HudColor(0, 0, 0, 150));
                overlay.Replay(0, 0);

                // the Settings tab: the whole screen to scale. Style and 2nd Screen: the panels alone, fitted to the box
                if (OnMapPage)
                {
                    if (HullConfig.Current.Enabled) DrawMap(tl.X, tl.Y, bw, bh);
                    Busy();
                    return true;
                }
                var all = HullConfig.Current.Enabled ? PreviewPanels() : new List<HudPanel>();
                var panels = all.FindAll(p => p.Key != HullSettings.StatusKey);
                var strip = all.Find(p => p.Key == HullSettings.StatusKey);
                var screen = MyGuiManager.GetSafeFullscreenRectangle();
                float unit = screen.Height / 1080f * HullConfig.Theme.Scale;
                // in the middle of the box, by the room they took last frame (fitW, fitH: 0 on the first)
                float gap = 8, top0 = tl.Y + gap + (fitH > 0 ? Math.Max(0, (bh - 2 * gap - fitH) / 2) : 0), py = top0, ph = bh - 2 * gap;
                float rowW = 0, rowH = 0, stripH = 0;
                if (strip != null)
                {
                    // the status board as a strip of its own: across the top, kept slim so the panels keep their room
                    var real = HullConfig.Current.GetLayout(strip.Key);
                    float sw = PanelLayout.WidthOf(real);
                    float ratio = ratios.TryGetValue(strip.Key, out var sr) ? sr : (PanelRenderer.StatusH + 8) / PanelRenderer.Width;
                    float k = Math.Min((bw - 2 * gap) / sw, (panels.Count > 0 ? 0.22f : 1f) * ph / Math.Max(1f, sw * ratio));
                    var l = real.Copy();
                    l.Scale = Math.Max(0.05f, k / unit);
                    l.Visible = true;
                    var r = HullOverlay.DrawPanelOnScreen(strip, l, new Vector2(tl.X + gap + (stripW > 0 ? Math.Max(0, (bw - 2 * gap - stripW) / 2) : 0), py));
                    if (r.Width > 0) ratios[strip.Key] = r.Height / r.Width;
                    stripW = r.Width; stripH = r.Height + gap;
                    py += r.Height + gap; ph -= r.Height + gap;
                }
                if (panels.Count > 0 && ph > 20)
                {
                    // panels side by side when there are two; fitted to the box's width and the height they took last frame
                    float slotW = (bw - gap * (panels.Count + 1)) / panels.Count;
                    float px = tl.X + gap + (fitW > 0 ? Math.Max(0, (bw - 2 * gap - fitW) / 2) : 0);
                    foreach (var p in panels)
                    {
                        var real = HullConfig.Current.GetLayout(p.Key);
                        float pw = PanelLayout.WidthOf(real);
                        float k = Math.Min(slotW / pw, ph / Math.Max(1f, pw * Ratio(p.Key)));
                        var l = real.Copy();
                        l.Scale = Math.Max(0.05f, k / unit);
                        l.Visible = true;
                        var r = HullOverlay.DrawPanelOnScreen(p, l, new Vector2(px, py));
                        if (r.Width > 0) ratios[p.Key] = r.Height / r.Width;
                        px += r.Width + gap;
                        rowW += r.Width + (rowW > 0 ? gap : 0); rowH = Math.Max(rowH, r.Height);
                    }
                }
                fitW = rowW; fitH = stripH + rowH;
            }
            catch (Exception e) { preview = null; Plugin.Log.Throttled("settings preview failed: " + e.Message); }
        }
        Busy();
        return true;
    }

    private double busySince = -1;

    /// <summary>A small marker beside the mouse while the ship's pictures are being drawn.</summary>
    private void Busy()
    {
        try
        {
            if (!HullMonitor.Drawing) { busySince = -1; return; }
            double now = DateTime.UtcNow.Ticks / 1e7;
            if (busySince < 0) busySince = now;
            double t = now - busySince;
            if (t < 0.25) return;      // not for a picture that only loads
            var m = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);
            float u = MyGuiManager.GetSafeFullscreenRectangle().Height / 1080f;
            var th = HullConfig.Theme;
            const string text = "Drawing ship";
            float px = 15 * u, dot = 5 * u, gap = 4 * u, pad = 6 * u;
            overlay.Clear();
            float tw = overlay.TextWidth(text, px, false), dots = 3 * dot + 2 * gap;
            float w = pad * 3 + dots + tw, h = px + pad * 2, x = m.X + 22 * u, y = m.Y + 22 * u;
            overlay.Rect(x, y, w, h, new HudColor(0, 0, 0, 200));
            overlay.Rect(x, y, 2 * u, h, th.Main);
            int on = (int)(t * 4) % 3;
            for (int i = 0; i < 3; i++)
                overlay.Rect(x + pad + i * (dot + gap), y + (h - dot) / 2, dot, dot, th.Main.WithAlpha(i == on ? 1f : 0.3f));
            overlay.Text(text, x + pad * 2 + dots, y + pad, px, th.Main, TextAlign.Left, false);
            overlay.Replay(0, 0);
        }
        catch { }
    }

    /// <summary>The room the fitted preview's panels took last frame: the row's width, the height with the strip, the strip's width.</summary>
    private float fitW, fitH, stripW;
    private readonly Dictionary<string, float> ratios = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
    private float Ratio(string key) => ratios.TryGetValue(key, out var r) ? r : 1.4f;

    // ------------------------------------------------------------------ layout helpers (as in the Camera Overlays window)

    private void Column(float label, float control, float top) { labelX = label; controlX = control; y = top; columnTop = top; columnStart = Controls.Count; }

    /// <summary>A dark panel behind the column just laid out, so its text reads on a bright screen.</summary>
    private void EndColumn()
    {
        float x0 = labelX - 0.012f, x1 = controlX + CtrlW + 0.05f, y0 = columnTop - 0.012f, y1 = y - RowH * 0.35f;
        Controls.Add(new MyGuiControlPanel(new Vector2(x0, y0), new Vector2(x1 - x0, y1 - y0), Tint, MyGuiConstants.BLANK_TEXTURE,
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP), columnStart);
    }

    /// <summary>A tooltip broken into lines, so a long one stays on the screen.</summary>
    private static string Wrap(string tip)
    {
        if (tip == null || tip.Length <= 76) return tip;
        var sb = new StringBuilder(); int line = 0;
        foreach (var word in tip.Split(' '))
        {
            if (line > 0 && line + 1 + word.Length > 76) { sb.Append((char)10); line = 0; }
            else if (line > 0) { sb.Append(' '); line++; }
            sb.Append(word); line += word.Length;
        }
        return sb.ToString();
    }

    private void Section(string title)
    {
        y += 0.012f;
        Controls.Add(new MyGuiControlLabel(new Vector2(labelX, y), text: title, textScale: 0.75f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER)
            { ColorMask = Gold });
        var sep = new MyGuiControlSeparatorList();
        sep.AddHorizontal(new Vector2(labelX, y + 0.018f), controlX + CtrlW + 0.055f - labelX);
        Controls.Add(sep);
        y += RowH * 0.9f;
    }

    /// <summary>A line of plain grey text in the column.</summary>
    private void Note(string text)
    {
        Controls.Add(new MyGuiControlLabel(new Vector2(labelX + 0.01f, y), text: text, textScale: 0.7f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER)
            { ColorMask = new Vector4(0.75f, 0.75f, 0.75f, 1) });
        y += RowH * 0.75f;
    }

    private void Label(string text, string tip)
    {
        var l = new MyGuiControlLabel(new Vector2(labelX + 0.01f, y), text: text, textScale: 0.75f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        if (tip != null) l.SetToolTip(Wrap(tip));
        Controls.Add(l);
    }

    private void Check(string text, string tip, bool value, Action<bool> set)
    {
        Label(text, tip);
        var c = new MyGuiControlCheckbox(new Vector2(controlX, y), toolTip: Wrap(tip), isChecked: value, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        c.IsCheckedChanged += cb => { try { set(cb.IsChecked); } catch (Exception e) { Plugin.Log.Throttled("setting failed: " + e.Message); } };
        Controls.Add(c);
        y += RowH;
    }

    private void Slider(string text, float value, float min, float max, Action<float> set, Func<float, string> show, string tip = null)
    {
        Label(text, tip);
        var sl = new MyGuiControlSlider(new Vector2(controlX, y), min, max, CtrlW - 0.03f, value, toolTip: Wrap(tip), originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        sl.Value = value;
        var v = new MyGuiControlLabel(new Vector2(controlX + CtrlW - 0.02f, y), text: show(value), textScale: 0.75f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        sl.ValueChanged += x => { v.Text = show(x.Value); try { set(x.Value); } catch (Exception e) { Plugin.Log.Throttled("setting failed: " + e.Message); } };
        Controls.Add(sl); Controls.Add(v);
        y += RowH;
    }

    /// <summary>A Monitor setting: Auto, then each monitor the second screen may use (the game's isn't listed); saved as its DeviceName.</summary>
    private void MonitorCombo(string text, string tip, string device, string panelKey)
    {
        var choices = SecondScreenHub.Choices();
        int at = Math.Max(0, choices.FindIndex(c => c.Key == (device ?? "")));
        Combo(text, tip, choices.ConvertAll(c => c.Value), at, i => { SecondScreen.SetMonitor(panelKey, choices[i].Key); remake = true; });
    }

    private void Combo(string text, string tip, IList<string> items, int selected, Action<int> set)
    {
        Label(text, tip);
        var c = new SolidCombobox(new Vector2(controlX, y), new Vector2(CtrlW + 0.04f, 0.04f), Wrap(tip));
        for (int i = 0; i < items.Count; i++) c.AddItem(i, items[i], sort: false);
        c.SelectItemByKey(selected, sendEvent: false);
        c.ItemSelected += () => { try { set((int)c.GetSelectedKey()); } catch (Exception e) { Plugin.Log.Throttled("setting failed: " + e.Message); } };
        Controls.Add(c);
        y += RowH;
    }

    /// <summary>A drop-down whose open list has a solid backing: the game's list is see-through, so the rows under it
    /// showed between its entries. The screen draws the open drop-down last, so the backing covers them.</summary>
    private sealed class SolidCombobox : MyGuiControlCombobox
    {
        private static readonly System.Reflection.MethodInfo OpenedArea = typeof(MyGuiControlCombobox).GetMethod("GetOpenedArea",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        public SolidCombobox(Vector2 position, Vector2 size, string tip)
            : base(position, size, toolTip: tip, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER) { }

        public override void Draw(float transitionAlpha, float backgroundTransitionAlpha)
        {
            if (IsOpen && OpenedArea != null)
            {
                try
                {
                    var area = (MyRectangle2D)OpenedArea.Invoke(this, null);
                    MyGuiManager.DrawSpriteBatch(MyGuiConstants.BLANK_TEXTURE, GetPositionAbsoluteTopLeft() + area.LeftTop, new Vector2(Size.X, area.Size.Y + 0.004f),
                        new Color(16, 22, 27) * transitionAlpha, MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_TOP);
                }
                catch { }
            }
            base.Draw(transitionAlpha, backgroundTransitionAlpha);
        }
    }

    /// <summary>A check box with its label after it (for narrow columns).</summary>
    private void CheckFirst(string text, string tip, bool value, Action<bool> set)
    {
        var c = new MyGuiControlCheckbox(new Vector2(labelX + 0.005f, y), toolTip: Wrap(tip), isChecked: value, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        c.IsCheckedChanged += cb => { try { set(cb.IsChecked); } catch (Exception e) { Plugin.Log.Throttled("setting failed: " + e.Message); } };
        Controls.Add(c);
        var l = new MyGuiControlLabel(new Vector2(labelX + 0.04f, y), text: text, textScale: 0.75f, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        l.SetToolTip(Wrap(tip));
        Controls.Add(l);
        y += RowH;
    }

    /// <summary>A side of the ship: drawn or not, and how far it is turned.</summary>
    private void SideRow(string text, bool on, int turn, Action<bool> setOn, Action<int> setTurn)
    {
        const string tip = "Draw this side of the ship on the panel, turned clockwise as set. The top view at 90° puts the nose to the right.";
        Label(text, tip);
        var c = new MyGuiControlCheckbox(new Vector2(controlX, y), toolTip: Wrap(tip), isChecked: on, originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        var turnBox = new MyGuiControlCombobox(new Vector2(controlX + 0.04f, y), new Vector2(0.09f, 0.04f), toolTip: "How far this side is turned, clockwise.",
            originAlign: MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER);
        for (int i = 0; i < Turns.Length; i++) turnBox.AddItem(i, Turns[i], sort: false);
        turnBox.SelectItemByKey(turn, sendEvent: false);
        turnBox.Enabled = on;
        c.IsCheckedChanged += cb => { setOn(cb.IsChecked); RecreateControls(false); };
        turnBox.ItemSelected += () => setTurn((int)turnBox.GetSelectedKey());
        Controls.Add(c); Controls.Add(turnBox);
        y += RowH;
    }

    private void Buttons(params (string Text, string Tip, Action Click)[] buttons)
    {
        float x = labelX + 0.004f, bw = (controlX + CtrlW + 0.05f - labelX - 0.014f) / buttons.Length;
        foreach (var b in buttons)
        {
            var click = b.Click;
            Controls.Add(new MyGuiControlButton(new Vector2(x + bw / 2, y + 0.008f), text: new StringBuilder(b.Text), toolTip: Wrap(b.Tip),
                originAlign: MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER, onButtonClick: _ => click())
                { VisualStyle = MyGuiControlButtonStyleEnum.Rectangular, Size = new Vector2(bw - 0.006f, 0.038f) });
            x += bw;
        }
        y += RowH * 1.3f;
    }
}
