using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.Game.Entities;
using Sandbox.Game.Gui;
using Sandbox.Game.World;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using VRage.Game.Components;
using VRage.Input;
using VRageMath;

namespace ProtogenHullView;

/// <summary>Draws the hull and damage-control panels of the ship you're flying on the HUD.</summary>
internal static class HullOverlay
{
    private sealed class Cached
    {
        public readonly HudCanvas Canvas = new HudCanvas();
        public PanelKey Key;
        public bool Made;
        public float W, H;
    }

    /// <summary>What a recorded panel was made for. Compared field by field every frame, so nothing is built to compare.</summary>
    private struct PanelKey
    {
        public HudPanel Panel;
        public string Footnote;
        public float Width, FreeHeight;
        public int Version, Scale, ScreenW, ScreenH, Hull, Frame, Schematic;
        public bool Stale, HasHull;

        public bool Same(in PanelKey o) =>
            ReferenceEquals(Panel, o.Panel) && Width == o.Width && FreeHeight == o.FreeHeight && Version == o.Version && Scale == o.Scale &&
            ScreenW == o.ScreenW && ScreenH == o.ScreenH && Stale == o.Stale && HasHull == o.HasHull && Hull == o.Hull && Frame == o.Frame &&
            Schematic == o.Schematic && string.Equals(Footnote, o.Footnote, StringComparison.Ordinal);
    }

    private static readonly Dictionary<string, Cached> cache = new Dictionary<string, Cached>(StringComparer.OrdinalIgnoreCase);
    private static readonly PanelRenderer renderer = new PanelRenderer(HudTheme.Presets()[0]);
    private static MyCubeGrid lastGrid;
    private static double nextPrune;

    /// <summary>Set while the move screen is open; it draws the panels itself.</summary>
    public static bool Suspended;
    /// <summary>Where each panel was last drawn, for the mouse.</summary>
    internal static readonly Dictionary<string, (RectangleF Rect, double At)> Drawn = new Dictionary<string, (RectangleF, double)>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The ship whose panels are shown: the one you control, or (ShowOnFoot) the last one if you're near it.</summary>
    public static MyCubeGrid CurrentGrid()
    {
        var session = MySession.Static;
        if (session == null) return null;
        var grid = (session.ControlledEntity as MyShipController)?.CubeGrid;
        if (grid != null && !grid.Closed) { lastGrid = grid; return grid; }
        var s = HullConfig.Current;
        var me = session.LocalCharacter;
        if (!s.ShowOnFoot || lastGrid == null || lastGrid.Closed || me == null) return null;
        var box = lastGrid.PositionComp.WorldAABB;
        return box.Distance(me.PositionComp.GetPosition()) <= s.ShowOnFootRange ? lastGrid : null;
    }

    /// <summary>Pixels per panel unit for a panel.</summary>
    public static float K(PanelLayout l)
    {
        var screen = MyGuiManager.GetSafeFullscreenRectangle();
        return screen.Height / 1080f * HullConfig.Theme.Scale * (l?.Scale ?? 1f);
    }

    public static Vector2 TopLeft(PanelLayout l)
    {
        var screen = MyGuiManager.GetSafeFullscreenRectangle();
        return new Vector2(screen.Left + l.X * screen.Width, screen.Top + l.Y * screen.Height);
    }

    /// <summary>Hidden with the toggle key (until it's pressed again; not saved).</summary>
    public static bool KeyHidden;
    private static string keyText;
    private static HotKey? hotKey;
    private static MyKeys gameKey;

    /// <summary>Called every frame: the toggle key (ToggleKey, default Ctrl+Shift+\) shows/hides the panels.</summary>
    public static void CheckToggleKey()
    {
        var input = MyInput.Static;
        if (input == null || MySession.Static == null) return;
        var s = HullConfig.Current;
        if (keyText != s.ToggleKey)
        {
            keyText = s.ToggleKey;
            hotKey = HotKey.Parse(keyText);
            gameKey = MyKeys.None;
            if (hotKey.HasValue && !hotKey.Value.IsNone && !Enum.TryParse(hotKey.Value.Key, true, out gameKey)) gameKey = MyKeys.None;
            if (gameKey == MyKeys.None && hotKey.HasValue && !hotKey.Value.IsNone || !hotKey.HasValue)
                Plugin.Log.Write("Toggle key '" + keyText + "' isn't a key Damage Control knows; the panels have no toggle key.");
        }
        if (gameKey == MyKeys.None || !hotKey.HasValue) return;
        // only while you're flying or walking, not while typing in chat or a menu
        var focus = MyScreenManager.GetScreenWithFocus();
        if (!(focus is MyGuiScreenGamePlay) && focus?.GetFriendlyName() != SharedCursor.Name) return;
        var k = hotKey.Value;
        if (!input.IsNewKeyPressed(gameKey)) return;
        if (input.IsAnyCtrlKeyPressed() != k.Ctrl || input.IsAnyAltKeyPressed() != k.Alt || input.IsAnyShiftKeyPressed() != k.Shift) return;
        KeyHidden = !KeyHidden;
        MyAPIGateway.Utilities?.ShowNotification(KeyHidden ? "Damage Control hidden (" + k + " shows it)" : "Damage Control shown", 1500);
    }

    private static bool FirstPerson()
    {
        try { return MySession.Static?.CameraController?.IsInFirstPersonView == true; } catch { return false; }
    }

    /// <summary>The panels for the ship you fly (hull view, and the damage log when it's a panel of its own).</summary>
    public static List<HudPanel> Panels(MyCubeGrid grid)
    {
        var feed = HullMonitor.Feed(grid);
        return feed?.Panels ?? new List<HudPanel>();
    }

    /// <summary>
    /// A menu or another full screen has the focus (the pause menu, the terminal, a settings window, the 3D Star Map
    /// plugin's full-screen map): the panels aren't drawn then, they would lie over its buttons or show through it.
    /// The game view, the shared mouse cursor and chat don't count. Chat goes by its name, so a plugin's own chat
    /// window counts too. This plugin's own windows stop the panels themselves (Suspended).
    /// </summary>
    private static bool UnderMenu
    {
        get
        {
            try
            {
                var focus = MyScreenManager.GetScreenWithFocus();
                if (focus == null || focus is MyGuiScreenGamePlay) return false;
                string name = focus.GetFriendlyName() ?? "";
                return name != SharedCursor.Name && name.IndexOf("chat", StringComparison.OrdinalIgnoreCase) < 0;
            }
            catch { return false; }
        }
    }

    public static void Draw()
    {
        try
        {
            if (Suspended || MySession.Static == null || MyHud.CutsceneHud) return;
            var s = HullConfig.Current;
            if (!s.Enabled || KeyHidden) return;
            if (SecondScreen.HidesHud) return; // the panels are on the second screen
            if (StarMapSignal.MapOpen) return; // the Star Map mod's full-screen map has the screen
            if (UnderMenu) return; // a menu or a full-screen map has the screen
            if (s.HideWithGameHud && (!MyHud.IsVisible || MyHud.MinimalHud || MyHud.IsHudMinimal)) return;
            if (!s.ShowInFirstPerson && FirstPerson()) return;
            double now = HullMonitor.Now;
            if (now >= nextPrune) { nextPrune = now + 30; HullMonitor.Prune(); }
            var grid = CurrentGrid();
            if (grid == null) return;
            foreach (var p in Panels(grid))
            {
                var l = s.GetLayout(p.Key);
                if (l.Visible) Drawn[p.Key] = (DrawPanelOnScreen(p, l, TopLeft(l)), now);
            }
        }
        catch (Exception e) { Plugin.Log.Throttled("draw failed: " + e); }
    }

    /// <summary>
    /// Draws a placed panel, moved in where it would hang off the screen. Returns where it went and its size, in pixels.
    /// </summary>
    public static RectangleF DrawPanelOnScreen(HudPanel p, PanelLayout l, Vector2 at)
    {
        var c = Render(p, l);
        at = OnScreen(at, c.W, c.H);
        c.Canvas.Replay(at.X, at.Y);
        return new RectangleF(at.X, at.Y, c.W, c.H);
    }

    /// <summary>A top-left moved so a w x h box sits inside the screen (a box taller than the screen keeps its top on it).</summary>
    public static Vector2 OnScreen(Vector2 at, float w, float h)
    {
        var screen = MyGuiManager.GetSafeFullscreenRectangle();
        float x = Math.Max(screen.Left, Math.Min(at.X, screen.Left + screen.Width - w));
        float y = Math.Max(screen.Top, Math.Min(at.Y, screen.Top + screen.Height - h));
        return new Vector2(x, y);
    }

    /// <summary>The panel recorded once and replayed every frame; recorded again only when something it shows changed.</summary>
    private static Cached Render(HudPanel p, PanelLayout l)
    {
        var screen = MyGuiManager.GetSafeFullscreenRectangle();
        float k = K(l);
        float pw = PanelLayout.WidthOf(l);
        var key = new PanelKey
        {
            Panel = p, Footnote = p.Footnote, Width = pw, FreeHeight = p.FreeHeight, Version = HullConfig.Version,
            Scale = (int)Math.Round(k * 1000), ScreenW = (int)screen.Width, ScreenH = (int)screen.Height, Stale = p.Stale,
            HasHull = p.Hull != null, Hull = p.Hull?.Stamp ?? 0, Frame = p.Hull == null ? 0 : HullRenderer.TurnFrame(ShipSchematic.Current),
            Schematic = ShipSchematic.Current?.Stamp ?? 0,
        };
        if (!cache.TryGetValue(p.Key, out var c)) cache[p.Key] = c = new Cached();
        if (!c.Made || !c.Key.Same(key))
        {
            c.Key = key;
            c.Made = true;
            c.Canvas.Clear();
            renderer.Theme = HullConfig.Theme;
            renderer.K = k;
            renderer.PW = pw;
            renderer.Background = !HullConfig.Current.TransparentHud;
            HullRenderer.Transparent = HullConfig.Current.TransparentHud;
            HullRenderer.Pattern = HullConfig.Current.PanelBackground; HullRenderer.PatternStrength = HullConfig.Current.PanelBackgroundStrength; HullRenderer.InfoPattern = HullConfig.Current.InfoBackground; HullRenderer.InfoPatternStrength = HullConfig.Current.InfoBackgroundStrength;
            c.H = renderer.Draw(c.Canvas, p, 0, 0);
            renderer.PW = PanelRenderer.Width;
            c.W = pw * k;
        }
        return c;
    }

    public static void ClearCache() => cache.Clear();
}

/// <summary>
/// Draws the panels right after the game world, on the main thread (postfix of the gameplay screen's Draw).
/// Applied on the first update, not in Init: patching Draw compiles a copy of it on the spot, and that copy inlines
/// the small render calls inside it (sky, fog, post-processing) unless another plugin has patched them already. A
/// plugin that patches one of those in its own Init after ours would then never see its patch run (Drydock's
/// backdrop stayed on the world's sky). By the first update every plugin's Init is done.
/// </summary>
internal static class GamePlayDrawPatch
{
    private static bool applied;

    public static void Apply(HarmonyLib.Harmony harmony)
    {
        if (applied) return;
        applied = true;
        harmony.Patch(HarmonyLib.AccessTools.Method(typeof(MyGuiScreenGamePlay), nameof(MyGuiScreenGamePlay.Draw)),
            postfix: new HarmonyLib.HarmonyMethod(typeof(GamePlayDrawPatch), nameof(Postfix)));
    }

    private static void Postfix(bool __result)
    {
        if (__result) HullOverlay.Draw();
    }
}

/// <summary>World hooks and the /hull chat commands.</summary>
[MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
public class HullSession : MySessionComponentBase
{
    private const string Prefix = "/hull";

    public override void BeforeStart()
    {
        HullConfig.EnsureLoaded();
        ImageResolver.Invalidate();
        MyAPIUtilities.Static.MessageEntered += OnMessage;
        VdApps.Load();
    }

    protected override void UnloadData()
    {
        MyAPIUtilities.Static.MessageEntered -= OnMessage;
        VdApps.Unload();
        HullOverlay.ClearCache();
        SecondScreen.Reset();
        HullMonitor.Reset();
        HullOverlay.Suspended = false;
        // the block models read and what is kept on the card: not on the game thread, a drawing may still hold the card
        System.Threading.Tasks.Task.Run(() => { try { MwmMesh.ClearCache(); HullDraw.Retry(); } catch { } });
        base.UnloadData();
    }

    private static void OnMessage(string message, ref bool sendToOthers)
    {
        var parts = (message ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !parts[0].Equals(Prefix, StringComparison.OrdinalIgnoreCase)) return;
        sendToOthers = false;
        try { Run(parts); }
        catch (Exception e) { Say("That didn't work: " + e.Message); Plugin.Log.Write("command failed: " + e); }
    }

    private static void Run(string[] parts)
    {
        string a = parts.Length > 1 ? parts[1].ToLowerInvariant() : "";
        string rest = string.Join(" ", parts.Skip(2)).Trim();
        var g = HullOverlay.CurrentGrid();
        var cur = HullConfig.Current;
        switch (a)
        {
            case "reset": Say(HullMonitor.Reset(g)); break;
            case "clear": Say(HullMonitor.ClearLog(g)); break;
            case "axis": case "roll":
            {
                if (parts.Length > 2 && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float rdeg))
                    HullConfig.Change(s => s.TurnRoll = rdeg);
                Say("3D line art roll: " + (int)HullConfig.Current.TurnRoll + " degrees about the ship's length (-180 to 180, in steps of 6). " + Prefix + " roll 90.");
                break;
            }
            case "tilt":
            {
                if (parts.Length > 2 && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float deg))
                    HullConfig.Change(s => s.TurnTilt = deg);
                Say("3D line art tilt: " + (int)HullConfig.Current.TurnTilt + " degrees (-90 to 90, in steps of 6).");
                break;
            }
            case "level": case "levelturn":
            {
                string arg = parts.Length > 2 ? parts[2].ToLowerInvariant() : "";
                HullConfig.Change(s => s.TurnLevel = arg == "on" || (arg != "off" && !s.TurnLevel));
                Say(HullConfig.Current.TurnLevel ? "3D line art: the tilted ship turns about the picture's upright (level on the screen)." : "3D line art: the ship turns about its own vertical, seen from the tilt.");
                break;
            }
            case "spin":
                HullConfig.Change(s => s.Spin = !s.Spin);
                Say("3D line art " + (HullConfig.Current.Spin ? "turns." : "stays still."));
                break;
            case "view": case "static":
            {
                if (parts.Length > 2 && int.TryParse(parts[2], out int vn) && vn >= 1 && vn <= 4)
                {
                    float held = cur.Spin ? HullRenderer.SpinYaw(HullMonitor.Now) : cur.Yaw;
                    HullConfig.Change(s => s.SelectView(vn, held));
                    var v = HullConfig.Current;
                    Say("Static view " + vn + ": turn " + Math.Round(v.Yaw * 180 / Math.PI) + ", roll " + (int)v.TurnRoll + ", tilt " + (int)v.TurnTilt + " degrees. " + Prefix + " snapshot, roll and tilt change it.");
                }
                else Say(Prefix + " view 1 to 4: shows that static view (a still with its own turn, roll and tilt). Now: view " + cur.StaticView + (cur.Spin ? ", turning." : "."));
                break;
            }
            case "3d": case "snapshot": case "snap": case "still":
            {
                // /hull snapshot = hold the angle on show as a still; /hull snapshot 135 = hold that angle
                // (0 from starboard, 90 from ahead); /hull 3d spin = turn again
                string arg = parts.Length > 2 ? parts[2].ToLowerInvariant() : "";
                if (arg == "spin" || arg == "turn") HullConfig.Change(s => s.Spin = true);
                else if (float.TryParse(arg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float deg))
                    HullConfig.Change(s => { s.Spin = false; s.Yaw = (float)(((deg % 360) + 360) % 360 * Math.PI / 180); });
                else if (a != "3d")
                {
                    float held = cur.Spin ? HullRenderer.SpinYaw(HullMonitor.Now) : cur.Yaw;
                    HullConfig.Change(s => { s.Spin = false; s.Yaw = held; });
                }
                var n = HullConfig.Current;
                Say("Hull panel: 3D line art, " + (n.Spin ? "turning (/hull snapshot holds it)." : "a still at " + Math.Round(n.Yaw * 180 / Math.PI) + " degrees, drawn sharp in a few seconds (/hull spin turns it again)."));
                break;
            }
            case "color": case "colour":
            {
                string w = parts.Length > 2 ? parts[2].ToLowerInvariant() : "";
                w = w == "green" ? "phosphor" : w == "white" ? "mono" : w == "analysis" || w == "scan" ? "cream" : w == "mcrn" || w == "mars" ? "red" : w;
                if (Array.IndexOf(HullRenderer.ShipColors, w) < 0) { Say(Prefix + " color theme, cyan, amber, phosphor, mono, cream or red. Now: " + cur.ShipColor + "."); break; }
                HullConfig.Change(s => s.ShipColor = w);
                Say("Ship line colour: " + w + ".");
                break;
            }
            case "compress":
            {
                string w = parts.Length > 2 ? parts[2].ToLowerInvariant() : "";
                HullConfig.Change(s => s.CompressPictures = w == "on" || (w != "off" && !s.CompressPictures));
                Say(HullConfig.Current.CompressPictures ? "Hull pictures are saved compressed (new ones; a quarter of the size)." : "Hull pictures are saved uncompressed (new ones).");
                break;
            }
            case "on": case "off":
                HullConfig.Change(s => s.Enabled = a == "on");
                Say("Damage Control " + a + ".");
                break;
            case "one": case "two":
                HullConfig.Change(s => s.Combined = a == "one");
                Say(a == "one" ? "Hull and damage log in one Damage Control panel." : "Hull view and Damage Control as two panels.");
                break;
            case "shiponly": case "bare":
                HullConfig.Change(s => { s.ShipOnly = !s.ShipOnly; if (s.ShipOnly) s.LogOnly = false; });
                Say(HullConfig.Current.ShipOnly ? "Hull panel: the ship's picture only, no panel round it." : "Hull panel: the panel is back.");
                break;
            case "logonly":
                HullConfig.Change(s => { s.LogOnly = !s.LogOnly; if (s.LogOnly) s.ShipOnly = false; });
                Say(HullConfig.Current.LogOnly ? "Damage Control: the damage log only, no ship picture." : "Damage Control: the ship's picture is back.");
                break;
            case "boarddetail": case "details":
                HullConfig.Change(s => s.BoardDetail = !s.BoardDetail);
                Say(HullConfig.Current.BoardDetail ? "Status board: a line for each faulty system, with what it needs." : "Status board: icons only.");
                break;
            case "damagelabels": case "faultlabels":
                HullConfig.Change(s => s.DamageLabels = !s.DamageLabels);
                Say(HullConfig.Current.DamageLabels ? "Ship pictures: the worst-hit blocks are named." : "Ship pictures: damage marks without names.");
                break;
            case "minimal":
                HullConfig.Change(s => s.Minimal = !s.Minimal);
                Say(HullConfig.Current.Minimal ? "Hull panel: picture only." : "Hull panel: picture and damage lines.");
                break;
            case "background":
            case "bg":
            case "infobg":
            case "readouts":
            {
                bool forInfo = a == "infobg" || a == "readouts";
                var words = rest.Trim().ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                string name = words.Length > 0 ? words[0] : "";
                if (name == "off") name = "none";
                float pct;
                bool hasPct = float.TryParse(words.Length > 1 ? words[1] : name, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pct);
                bool known = Array.IndexOf(HullRenderer.PatternNames, name) >= 0;
                string what = forInfo ? "Readouts background" : "Hull view background";
                if (!known && !hasPct)
                {
                    Say(Prefix + (forInfo ? " infobg " : " background ") + string.Join(" | ", HullRenderer.PatternNames) + " [10-100]: " + what.ToLowerInvariant() + " (theme = the theme's own). Now: "
                        + (forInfo ? cur.InfoBackground : cur.PanelBackground) + " at " + (int)Math.Round((forInfo ? cur.InfoBackgroundStrength : cur.PanelBackgroundStrength) * 100) + "%.");
                    break;
                }
                float str = Math.Max(0.1f, Math.Min(1f, pct > 1f ? pct / 100f : pct));
                HullConfig.Change(s =>
                {
                    if (forInfo) { if (known) s.InfoBackground = name; if (hasPct) s.InfoBackgroundStrength = str; }
                    else { if (known) s.PanelBackground = name; if (hasPct) s.PanelBackgroundStrength = str; }
                });
                var now2 = HullConfig.Current;
                Say(what + ": " + (forInfo ? now2.InfoBackground : now2.PanelBackground) + " at " + (int)Math.Round((forInfo ? now2.InfoBackgroundStrength : now2.PanelBackgroundStrength) * 100) + "%.");
                break;
            }
            case "board":
            {
                string want = rest.Trim().ToLowerInvariant();
                if (want == "strip") want = "own";
                if (Array.IndexOf(PanelRenderer.StatusStyles, want) >= 0)
                {
                    HullConfig.Change(s => { s.StatusStyle = want; if (s.StatusBoard == "off") s.StatusBoard = "panel"; });
                    Say("Status board style: " + want + ".");
                    break;
                }
                if (Array.IndexOf(HullSettings.StatusBoards, want) < 0)
                    want = HullSettings.StatusBoards[(Array.IndexOf(HullSettings.StatusBoards, cur.StatusBoard) + 1) % HullSettings.StatusBoards.Length];
                HullConfig.Change(s => s.StatusBoard = want);
                Say(want == "off" ? "Status board off." : want == "own" ? "Status board: a strip of its own (/hull move places it)." : "Status board: in the panel.");
                break;
            }
            case "intact":
            case "hullbar":
                HullConfig.Change(s => s.HullBar = !s.HullBar);
                Say(HullConfig.Current.HullBar ? "Hull intact bar: shown." : "Hull intact bar: hidden.");
                break;
            case "labels":
                HullConfig.Change(s => s.Labels = !s.Labels);
                Say(HullConfig.Current.Labels ? "Ship pictures: command deck, engineering and main drives labelled." : "Ship pictures: no labels.");
                break;
            case "drives": case "outline": case "bold": case "plates":
                Say("That look was removed. The looks are lines, xray, blend, glow and streak.");
                break;
            case "angles": case "wireframe": case "flat": case "2d": case "pictures": case "views":
                Say("The flat sides were removed. /hull snapshot holds the 3D picture as a still (/hull snapshot 90 from ahead).");
                break;
            case "gpu": case "card":
            {
                string arg = parts.Length > 2 ? parts[2].ToLowerInvariant() : "";
                if (arg == "on" || arg == "off")
                {
                    HullConfig.Change(s => s.GpuDraw = arg == "on");
                    if (arg == "on") HullDraw.Retry();
                }
                Say("Hull pictures on the graphics card: " + HullDraw.State + ". /hull gpu on|off, /hull gputest times both ways.");
                break;
            }
            case "screen": case "second": case "secondscreen":
            {
                // /hull screen [on|off] | share off|left|right|top|bottom [percent] | hud [on|off] | monitor <n> | layout <name> | board <name>
                string arg = parts.Length > 2 ? parts[2].ToLowerInvariant() : "";
                string arg2 = parts.Length > 3 ? parts[3].ToLowerInvariant() : "";
                if (!SecondScreen.Available) { Say("Second screen: " + SecondScreen.Unavailable + "."); break; }
                if (arg == "on" || arg == "off") SecondScreen.Set(arg == "on");
                else if (arg == "share")
                {
                    int.TryParse(parts.Length > 4 ? parts[4] : "", out int pct);
                    if (Array.IndexOf(SecondScreen.Shares, arg2) >= 0) HullConfig.Change(s => { s.SecondScreenShare = arg2; if (pct > 0) s.SecondScreenSharePercent = pct; });
                    else if (int.TryParse(arg2, out pct)) HullConfig.Change(s => s.SecondScreenSharePercent = pct);
                }
                else if (arg == "layout" && Array.IndexOf(HullSettings.ScreenLayouts, arg2) >= 0) HullConfig.Change(s => s.SecondScreenLayout = arg2);
                else if (arg == "board" && Array.IndexOf(HullSettings.ScreenBoards, arg2) >= 0) HullConfig.Change(s => s.SecondScreenBoard = arg2);
                else if (arg == "hud") HullConfig.Change(s => s.SecondScreenHud = arg2 == "on" || (arg2 != "off" && !s.SecondScreenHud));
                else if (arg == "monitor" && int.TryParse(arg2, out int mon)) { HullConfig.Change(s => { s.SecondScreenMonitor = mon; s.SecondScreenLast = ""; }); SecondScreen.Reset(); }
                else if (arg == "") SecondScreen.Set(!SecondScreen.IsOpen);
                var n = HullConfig.Current;
                Say("Second screen: " + SecondScreen.State + ". Sharing with the 3D Star Map: " + n.SecondScreenShare + (n.SecondScreenShare == "off" ? "" : " " + n.SecondScreenSharePercent + "%") +
                    ". On the HUD too: " + (n.SecondScreenHud ? "yes" : "no") + ". Layout: " + n.SecondScreenLayout + ". Status board: " + n.SecondScreenBoard + ". " +
                    Prefix + " screen on|off, share off|left|right|top|bottom [percent], hud, monitor <n>, layout hud|two|one|compact|ship|log, board hud|off|panel|own.");
                break;
            }
            case "gputest": case "drawtest":
                Say(HullMonitor.DrawTest(g, line => { try { Sandbox.MySandboxGame.Static?.Invoke(() => Say(line), "DamageControl"); } catch { } }));
                break;
            case "ahead": case "saveahead":
            {
                string arg = parts.Length > 2 ? parts[2].ToLowerInvariant() : "";
                HullConfig.Change(s => s.SaveAhead = arg == "on" || (arg != "off" && !s.SaveAhead));
                Say(HullConfig.Current.SaveAhead ? "Hull panel: every look is drawn and saved ahead (about 75 MB a ship)." : "Hull panel: only the look on show is drawn and saved.");
                break;
            }
            case "lines": case "xray": case "blend": case "glow": case "streak":
                HullConfig.Change(s => { s.ShipLook = a; s.Wireframe = true; });
                Say(LookText(a));
                break;
            case "style":
            {
                string st = rest.Split(' ')[0].ToLowerInvariant();
                if (st.Length == 0 || Array.IndexOf(HullRenderer.StyleNames, st) < 0)
                {
                    Say(Prefix + " style " + string.Join(" | ", HullRenderer.StyleNames) + " (add 'keep' to keep the current picture look). Now: " + cur.Style + ".");
                    break;
                }
                bool keep = rest.IndexOf("keep", StringComparison.OrdinalIgnoreCase) >= 0;
                string look = keep ? null : HullRenderer.ShipLookFor(st);
                HullConfig.Change(s => { s.Style = st; s.Wireframe = true; if (look != null) s.ShipLook = look; });
                Say("Damage panel style: " + st + (look != null ? ", pictures drawn as " + look + " (" + Prefix + " lines/blend/xray/glow/streak changes that)." : "."));
                break;
            }
            case "theme": case "use":
                Theme(rest);
                break;
            case "settings": case "config": case "options":
                SettingsScreen.Open();
                break;
            case "help":
                SettingsScreen.Open(SettingsScreen.HelpPage_);
                break;
            case "move": case "layout":
                MyGuiSandbox.AddScreen(new MoveScreen());
                break;
            case "key":
                if (rest.Length == 0) Say("Toggle key: " + cur.ToggleKey + ". " + Prefix + " key Ctrl+Shift+\\ (or none) changes it.");
                else
                {
                    var hk = HotKey.Parse(rest);
                    if (!hk.HasValue) Say("'" + rest + "' isn't a key Damage Control knows (try Ctrl+Shift+\\, Alt+H or none).");
                    else { HullConfig.Change(s => s.ToggleKey = hk.Value.IsNone ? "none" : hk.Value.ToString()); Say("Toggle key: " + HullConfig.Current.ToggleKey + "."); }
                }
                break;
            case "reload":
                HullConfig.Reload();
                HullOverlay.ClearCache();
                Say("Settings read again from " + HullConfig.FilePath + ".");
                break;
            default:
                Say(Prefix + " settings | help | screen (the panels on a second screen) | reset (the ship as it is now counts as whole) | clear (empty the damage log) | spin | one | two | minimal | style <name> | lines | blend | xray | glow | streak | snapshot | theme <name> | move | key | on | off | reload. Now: " +
                    (cur.Enabled ? "on" : "off") + ", " + (cur.Spin ? "turning" : "still") + ", " + cur.ShipLook + ", style " + cur.Style + ", theme " + HullConfig.Theme.Name + ".");
                break;
        }
    }

    private static void Theme(string name)
    {
        var all = HullConfig.AllThemes();
        if (name.Length == 0)
        {
            Say("Theme: " + HullConfig.Theme.Name + ". " + Prefix + " theme <name>. Themes: " + string.Join(", ", all.Select(t => t.Name)) + ".");
            return;
        }
        var t = all.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                ?? all.FirstOrDefault(x => x.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase));
        if (t == null) { Say("No theme called '" + name + "'. Themes: " + string.Join(", ", all.Select(x => x.Name)) + "."); return; }
        HullConfig.Change(s => s.Theme = t.Name);
        Say("Theme: " + HullConfig.Theme.Name + ".");
    }

    private static string LookText(string a)
    {
        switch (a)
        {
            case "lines": return "Ship pictures: shape and structure lines.";
            case "blend": return "Ship pictures: shape lines with shading, outside fittings and a faint x-ray (thin parts see-through).";
            case "glow": return "Ship pictures: x-ray with a soft glow around the lines.";
            case "streak": return "Ship pictures: x-ray with the bright lines streaked along the ship.";
            default: return "Ship pictures: every block's edges (x-ray).";
        }
    }

    private static void Say(string text) => MyAPIGateway.Utilities?.ShowMessage("Hull", text);
}
