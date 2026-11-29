using System;
using System.Collections.Generic;
using System.IO;
using Sandbox.Game.Gui;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using Sandbox.ModAPI;
using VRage.FileSystem;
using VRage.Input;
using VRageMath;

namespace ProtogenHullView;

/// <summary>
/// The mouse cursor every Protogen Systems plugin shares: hold one binding (Ctrl+Alt unless changed; a key or a side
/// mouse button works too), click, and let go to return to the game. This file is the same in each plugin apart from its
/// namespace. They meet through a settings file (the binding) and the AppDomain (the one cursor screen, and who has a
/// drag), so they need no references to each other.
/// </summary>
internal static class SharedCursor
{
    public const string Name = "ProtogenCursor";
    public const string Default = "Ctrl+Alt";
    private const string ScreenKey = "Protogen.Cursor.Screen", ClaimKey = "Protogen.Cursor.Claim", ListenKey = "Protogen.Cursor.Listeners";

    // ---- the binding, shared by all the plugins

    private static string bind;
    private static DateTime nextRead, written;

    private static string FilePath => Path.Combine(MyFileSystem.UserDataPath, "Storage", "ProtogenCursor.cfg");

    /// <summary>"Ctrl+Alt", "Mouse 4", "Ctrl+Mouse 5", "F2", ... Reread when another plugin changes it.</summary>
    public static string Binding
    {
        get
        {
            var now = DateTime.UtcNow;
            if (bind != null && now < nextRead) return bind;
            nextRead = now.AddSeconds(1);
            try
            {
                var path = FilePath;
                if (!File.Exists(path)) return bind = Default;
                var time = File.GetLastWriteTimeUtc(path);
                if (bind != null && time == written) return bind;
                written = time;
                string text = File.ReadAllText(path).Trim();
                return bind = text.Length > 0 ? text : Default;
            }
            catch { return bind ??= Default; }
        }
        set
        {
            bind = string.IsNullOrWhiteSpace(value) ? Default : value.Trim();
            try
            {
                var path = FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, bind);
                written = File.GetLastWriteTimeUtc(path);
            }
            catch { }
        }
    }

    private static void Parse(string text, out bool ctrl, out bool alt, out bool shift, out string key)
    {
        ctrl = alt = shift = false;
        key = null;
        foreach (var raw in text.Split('+'))
        {
            var part = raw.Trim();
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) ctrl = true;
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) alt = true;
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) shift = true;
            else if (part.Length > 0) key = part;
        }
    }

    private static bool Down(IMyInput input, string key)
    {
        switch (key.ToLowerInvariant())
        {
            case "mouse 3": return input.IsMiddleMousePressed();
            case "mouse 4": return input.IsXButton1MousePressed();
            case "mouse 5": return input.IsXButton2MousePressed();
            default: return Enum.TryParse(key, true, out MyKeys k) && k != MyKeys.None && input.IsKeyPress(k);
        }
    }

    /// <summary>
    /// The binding is held. Extra modifiers are fine while the cursor is up (Shift+click), but a binding of modifiers
    /// alone brings it up only with exactly those, so Ctrl+Alt+Shift+something stays a hotkey.
    /// </summary>
    public static bool Held(IMyInput input, bool exact = false)
    {
        if (input == null) return false;
        Parse(Binding, out bool ctrl, out bool alt, out bool shift, out string key);
        bool c = input.IsAnyCtrlKeyPressed(), a = input.IsAnyAltKeyPressed(), s = input.IsAnyShiftKeyPressed();
        if ((ctrl && !c) || (alt && !a) || (shift && !s)) return false;
        if (key != null) return Down(input, key);
        if (!ctrl && !alt && !shift) return false;
        return !exact || (c == ctrl && a == alt && s == shift);
    }

    // ---- the cursor

    private static int heldFor;

    /// <summary>The shared cursor is up (this plugin's or another's).</summary>
    public static bool IsUp => MyScreenManager.GetScreenWithFocus()?.GetFriendlyName() == Name;

    /// <summary>Where it points, in display pixels.</summary>
    public static Vector2 Mouse => MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(MyGuiManager.MouseCursorPosition);

    /// <summary>
    /// Call every update. wanted = this plugin has something to click right now: the cursor then comes up while the binding
    /// is held. Returns whether the cursor is up, whoever brought it.
    /// </summary>
    public static bool Offer(bool wanted)
    {
        var input = MyInput.Static;
        if (IsUp) return true;
        if (!wanted || !Held(input, true) || (MyAPIGateway.Gui?.ChatEntryVisible ?? false)) { heldFor = 0; return false; }
        // a few updates' grace, so a quick hotkey on the same modifiers doesn't flash the cursor
        if (++heldFor >= 4 && MyScreenManager.GetScreenWithFocus() is MyGuiScreenGamePlay && AppDomain.CurrentDomain.GetData(ScreenKey) == null) Open();
        return false;
    }

    private static Dictionary<string, Action> Listeners
    {
        get
        {
            if (AppDomain.CurrentDomain.GetData(ListenKey) is Dictionary<string, Action> d) return d;
            d = new Dictionary<string, Action>();
            AppDomain.CurrentDomain.SetData(ListenKey, d);
            return d;
        }
    }

    /// <summary>handler runs once per input frame while the cursor is up, whichever plugin brought it: read the mouse there.</summary>
    public static void Listen(string owner, Action handler) => Listeners[owner] = handler;

    public static void Unlisten(string owner) => Listeners.Remove(owner);

    private static void Open()
    {
        try
        {
            var screen = new Screen();
            screen.Closed += (s, unloading) => AppDomain.CurrentDomain.SetData(ScreenKey, null);
            AppDomain.CurrentDomain.SetData(ScreenKey, screen);
            MyGuiSandbox.AddScreen(screen);
        }
        catch { AppDomain.CurrentDomain.SetData(ScreenKey, null); }
    }

    /// <summary>
    /// Takes (or keeps) the mouse for one plugin's drag or click, so panels of two plugins lying on each other don't
    /// both move. Call every update while it lasts: an unrefreshed claim lapses.
    /// </summary>
    public static bool Claim(string owner)
    {
        long now = DateTime.UtcNow.Ticks;
        if (AppDomain.CurrentDomain.GetData(ClaimKey) is object[] c && (string)c[0] != owner && now - (long)c[1] < TimeSpan.TicksPerSecond / 5) return false;
        AppDomain.CurrentDomain.SetData(ClaimKey, new object[] { owner, now });
        return true;
    }

    public static void Release(string owner)
    {
        if (AppDomain.CurrentDomain.GetData(ClaimKey) is object[] c && (string)c[0] == owner) AppDomain.CurrentDomain.SetData(ClaimKey, null);
    }

    /// <summary>Only the mouse cursor: whatever is clicked is drawn by the game screen under it.</summary>
    private sealed class Screen : MyGuiScreenBase
    {
        public Screen() : base(new Vector2(0.5f, 0.5f), null, null, false, null, 0f, 0f)
        {
            EnabledBackgroundFade = false;
            CloseButtonEnabled = false;
            DrawMouseCursor = true;
            m_canShareInput = false;
            CanHideOthers = false;
        }

        // not plain Name: in here that's the screen's own property, which calls this, and the game dies of a stack overflow
        public override string GetFriendlyName() => SharedCursor.Name;

        public override void HandleInput(bool receivedFocusInThisUpdate)
        {
            var input = MyInput.Static;
            if (input == null || input.IsNewKeyPressed(MyKeys.Escape) || !Held(input)) { CloseScreen(); return; }
            foreach (var handler in new List<Action>(Listeners.Values))
                try { handler(); } catch { }
        }
    }

    // ---- choosing a new binding (settings windows)

    private static int captureMods;
    private static List<MyKeys> captureKeys;

    /// <summary>Start listening for a new binding.</summary>
    public static void BeginCapture() => captureMods = 0;

    /// <summary>
    /// Call from a settings screen's HandleInput while listening. Returns true when done (the binding is saved, or Esc
    /// left it alone): press a key or mouse button 3-5, with or without modifiers, or press modifiers alone and let go.
    /// Delete puts Ctrl+Alt back.
    /// </summary>
    public static bool Capture(IMyInput input)
    {
        if (input == null) return false;
        if (input.IsNewKeyPressed(MyKeys.Escape)) return true;
        if (input.IsNewKeyPressed(MyKeys.Delete) || input.IsNewKeyPressed(MyKeys.Back)) { Binding = Default; return true; }

        bool c = input.IsAnyCtrlKeyPressed(), a = input.IsAnyAltKeyPressed(), s = input.IsAnyShiftKeyPressed();
        string mods = (c ? "Ctrl+" : "") + (a ? "Alt+" : "") + (s ? "Shift+" : "");
        if (input.IsNewMiddleMousePressed()) { Binding = mods + "Mouse 3"; return true; }
        if (input.IsNewXButton1MousePressed()) { Binding = mods + "Mouse 4"; return true; }
        if (input.IsNewXButton2MousePressed()) { Binding = mods + "Mouse 5"; return true; }

        if (captureKeys == null)
        {
            captureKeys = new List<MyKeys>();
            foreach (MyKeys k in Enum.GetValues(typeof(MyKeys)))
            {
                string n = k.ToString();
                // not the mouse buttons (the first few codes), modifiers or the Windows keys
                if ((byte)k > 7 && !n.Contains("Shift") && !n.Contains("Control") && !n.Contains("Alt") && !n.Contains("Windows") && k != MyKeys.Apps)
                    captureKeys.Add(k);
            }
        }
        foreach (var k in captureKeys)
            if (input.IsNewKeyPressed(k)) { Binding = mods + k; return true; }

        captureMods |= (c ? 1 : 0) | (a ? 2 : 0) | (s ? 4 : 0);
        if (c || a || s || captureMods == 0) return false;
        Binding = (((captureMods & 1) != 0 ? "Ctrl+" : "") + ((captureMods & 2) != 0 ? "Alt+" : "") + ((captureMods & 4) != 0 ? "Shift+" : "")).TrimEnd('+');
        return true;
    }
}
