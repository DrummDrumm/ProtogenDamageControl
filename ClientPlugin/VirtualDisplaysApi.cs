using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using VRage;
using VRage.Game.ModAPI;
using VRageMath;

namespace ProtogenVirtualDisplays.Api
{
    /// <summary>
    /// Client for Protogen Systems - Virtual Displays. Copy this file into your plugin or mod (client-side scripts); it uses
    /// only types the mod whitelist allows. Nothing here talks to the server: it all runs on the player's PC.
    ///
    /// Use:
    ///   var vd = new VirtualDisplaysApi();
    ///   vd.Load(() => vd.AddApps("MyPlugin", Apps, Draw));   // in LoadData / BeforeStart; runs again whenever Virtual Displays (re)starts
    ///   ...
    ///   if (vd.Showing()) { /* the virtual screens are up in the cockpit: a HUD may want to step aside */ }
    ///   vd.Unload();                                          // in UnloadData (also removes your apps)
    ///
    /// Apps: your apps show in every seat's App list (terminal, "Virtual Screens"). Each entry is Key (saved in the seat's
    /// desk, keep it stable), Label (shown in the list) and Tip. When a virtual screen shows one of your keys, Draw is called
    /// every frame with the seat, the key, the screen's slot (0-11 virtual screens, 12-19 HUD panels, 20-27 the HUD tab's preview of them; keep any per-slot state apart), its rect on the display (x, y, width, height in screen
    /// pixels, the same pixels MyRenderProxy.DrawSprite uses) and the background opacity (0-1). Draw it there with the HUD's
    /// sprites and return true; return false when the key isn't yours. Virtual Displays draws the screen's backing under it
    /// and its edge over it. Cache your drawing: the rect moves every frame as the player's head turns.
    ///
    /// Opacity is the player's background setting for that screen; follow it so your app looks like the built-in ones:
    /// - 1: solid. Draw your app as usual (your own backing may stay; it's covered by the screen's anyway).
    /// - 0: transparent ("Transparent panels" on the HUD, or a screen's Background at None). Leave out your own backing and
    ///   your dark filled boxes (panel shading, row and button backgrounds): draw only lines, text, pictures and bright
    ///   marks (bars, warnings, lit buttons), so the game shows through round them.
    /// - Between: draw your backing at that opacity, and your dark boxes at 0.25 + 0.75 × opacity of their usual strength.
    /// </summary>
    public class VirtualDisplaysApi
    {
        /// <summary>"PROTOVDS".</summary>
        public const long Channel = 0x50524F544F564453;
        public const string Request = "ProtogenVirtualDisplays.Request";
        public const int SupportedVersion = 1;

        private Action onReady;
        private bool registered;
        // the game's utilities outlive the world, but MyAPIGateway.Utilities is cleared when it closes: unregister on the
        // one we registered on, or a late Unload leaves our handler in place for the next world
        private IMyUtilities utilities;

        public bool IsReady { get; private set; }
        public int Version { get; private set; }

        private Func<bool> showing, open;
        private Func<string, string> command;
        private Func<string> describe;
        private Action<string, Func<IMyCubeBlock, List<MyTuple<string, string, string>>>, Func<IMyCubeBlock, string, int, Vector4, float, bool>> addApps;
        private Action<string> removeApps;
        private Action<Dictionary<string, object>> setTheme;
        private Action<string, Func<Sandbox.ModAPI.IMyCameraBlock, string, Vector4, float, bool>> setCameraOverlay;
        private Action<string, Func<IMyCubeGrid, float, List<Vector3I>, Dictionary<string, object>>> setShipPictures;
        private string overlayName, picturesName;
        private readonly List<string> added = new List<string>();

        /// <summary>Starts listening and asks Virtual Displays for its API. onReady runs (on the game thread) each time it arrives.</summary>
        public void Load(Action onReady = null)
        {
            this.onReady = onReady;
            if (!registered)
            {
                utilities = MyAPIGateway.Utilities;
                utilities.RegisterMessageHandler(Channel, OnMessage);
                registered = true;
            }
            utilities.SendModMessage(Channel, Request);
        }

        public void Unload()
        {
            try { foreach (var name in added) if (removeApps != null) removeApps(name); } catch { }
            try { if (overlayName != null && setCameraOverlay != null) setCameraOverlay(overlayName, null); } catch { }
            try { if (picturesName != null && setShipPictures != null) setShipPictures(picturesName, null); } catch { }
            overlayName = null; picturesName = null;
            added.Clear();
            try { if (registered && utilities != null) utilities.UnregisterMessageHandler(Channel, OnMessage); } catch { }
            registered = false;
            utilities = null;
            IsReady = false;
            onReady = null;
        }

        private void OnMessage(object message)
        {
            var table = message as IReadOnlyDictionary<string, Delegate>;
            if (table == null) return;
            Delegate v;
            int version = table.TryGetValue("Version", out v) && v is Func<int> ? ((Func<int>)v)() : 0;
            if (version < 1 || version > SupportedVersion) return;
            Version = version;
            Get(table, "Showing", out showing);
            Get(table, "Open", out open);
            Get(table, "Command", out command);
            Get(table, "Describe", out describe);
            Get(table, "AddApps", out addApps);
            Get(table, "RemoveApps", out removeApps);
            Get(table, "SetTheme", out setTheme);
            Get(table, "SetCameraOverlay", out setCameraOverlay);
            Get(table, "SetShipPictures", out setShipPictures);
            IsReady = true;
            // every time: Virtual Displays forgets its app providers when a world unloads
            if (onReady != null) onReady();
        }

        private static void Get<T>(IReadOnlyDictionary<string, Delegate> table, string name, out T field) where T : class
        {
            Delegate d;
            field = table.TryGetValue(name, out d) ? d as T : null;
        }

        /// <summary>The virtual screens are up in the cockpit now (switched on for this seat, first person).</summary>
        public bool Showing() { return showing != null && showing(); }

        /// <summary>The seat you're in has its virtual screens switched on (they may be hidden in third person).</summary>
        public bool Open() { return open != null && open(); }

        /// <summary>Runs a /vd command ("", "on", "off", "distance 0.8", ...) and returns the message it would show.</summary>
        public string Command(string args) { return command != null ? command(args ?? "") : ""; }

        /// <summary>One line on the desk's settings and the /vd commands.</summary>
        public string Describe() { return describe != null ? describe() : ""; }

        /// <summary>
        /// Offers your apps on the virtual screens (see the class notes). name identifies you; adding again under the same
        /// name replaces the earlier ones. apps(seat) lists Key, Label, Tip; draw(seat, key, slot, rect, opacity) draws one.
        /// </summary>
        public void AddApps(string name, Func<IMyCubeBlock, List<MyTuple<string, string, string>>> apps, Func<IMyCubeBlock, string, int, Vector4, float, bool> draw)
        {
            if (addApps == null || string.IsNullOrEmpty(name)) return;
            addApps(name, apps, draw);
            if (!added.Contains(name)) added.Add(name);
        }

        public void RemoveApps(string name)
        {
            if (removeApps != null) removeApps(name);
            added.Remove(name);
        }

        /// <summary>
        /// Hands over your colours, so the screens' backing, edges and messages match your HUD: Main, Dim, Accent, Text,
        /// Background as VRageMath.Color (or Vector4 0-1, or "r,g,b"), and Font, NumberFont. null = back to the defaults.
        /// </summary>
        public void SetTheme(Dictionary<string, object> theme) { if (setTheme != null) setTheme(theme); }

        /// <summary>
        /// Draws the overlay on the virtual screens' camera block feeds instead of their plain frame and crosshair.
        /// draw(camera, caption, rect, fovRadians) is called every frame a camera screen shows a picture: rect is the
        /// picture's place in screen pixels (as for AddApps), caption the screen's name for it ("CAMS 2/3: CAM B" for a
        /// group). Return false to have the plain overlay drawn. null takes yours away. False when this Virtual Displays
        /// is too old to have it.
        /// </summary>
        public bool SetCameraOverlay(string name, Func<Sandbox.ModAPI.IMyCameraBlock, string, Vector4, float, bool> draw)
        {
            if (setCameraOverlay == null || string.IsNullOrEmpty(name)) return false;
            setCameraOverlay(name, draw);
            overlayName = draw == null ? null : name;
            return true;
        }

        /// <summary>
        /// Hands over pictures of the player's ships for the screens that draw one (the hull console, power distribution).
        /// pictures(grid, aspect, cells) gets the area's width / height and a list of block cells (Min, Max pairs, grid
        /// cells) to place, and returns null (nothing yet) or: "Hud" (texture path for HUD sprites), "Sprite" (LCD sprite
        /// id or ""), "Aspect" (picture width / height), "Stamp" (changes when the picture does), "Boxes" (List of Vector4
        /// x, y, w, h as fractions of the picture, one per cell pair), "Marks" (List of Vector4) with "MarkStates" (List of
        /// int: 2 damaged, 3 offline, 4 missing) and "Callouts" (List of MyTuple of string and Vector4) and "Content" (Vector4: the box round the drawn ship, so the margins can be left out). null takes yours
        /// away. False when this Virtual Displays is too old to have it.
        /// </summary>
        public bool SetShipPictures(string name, Func<IMyCubeGrid, float, List<Vector3I>, Dictionary<string, object>> pictures)
        {
            if (setShipPictures == null || string.IsNullOrEmpty(name)) return false;
            setShipPictures(name, pictures);
            picturesName = pictures == null ? null : name;
            return true;
        }
    }
}
