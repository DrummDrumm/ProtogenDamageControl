using System;
using System.Collections.Generic;
using System.IO;
using Sandbox.Definitions;
using VRage.FileSystem;
using VRage.Game;
using VRage.Utils;

namespace ProtogenHullView;

/// <summary>
/// Finds the picture for an image name, for the HUD only. In order:
///  "Hud:Name" = one of the game's HUD icons (GUI textures);
///  1. a file in Storage\ProtogenHullView\Images (the ship pictures are in Images\Ships), dds before png/jpg;
///  2. an LCD texture the game knows (built-in ones, and any a mod or another plugin added);
/// Frame sprites are named "ScriptHud_X" and are looked for as Images\Sprites\X.
/// </summary>
internal static class ImageResolver
{
    internal sealed class Resolved
    {
        public string HudPath;     // texture path for MyRenderProxy (rooted, or relative to Content)
        public string SpriteName;  // LCD sprite id (LCD apps)
        public float Aspect = 1;
        public bool Ok;
    }

    private static readonly Dictionary<string, Resolved> cache = new Dictionary<string, Resolved>(StringComparer.OrdinalIgnoreCase);
    // Set when a picture couldn't be added yet because the world is still loading: it isn't cached, so it's tried again.
    [ThreadStatic] private static bool deferred;
    private static readonly string[] Extensions = { "", ".dds", ".png", ".jpg", ".jpeg" };
    private const string SpritePrefix = "ScriptHud_";

    public static Resolved Get(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return new Resolved();
        if (cache.TryGetValue(name, out var r)) return r;
        deferred = false;
        r = Resolve(name.Trim());
        if (!deferred) cache[name] = r;
        return r;
    }

    /// <summary>Forget everything (new pictures, new settings).</summary>
    public static void Invalidate() => cache.Clear();

    private static Resolved Resolve(string name)
    {
        var r = new Resolved();
        if (name.StartsWith("Hud:", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (VRage.Game.GUI.MyGuiTextures.Static.TryGetTexture(MyStringHash.GetOrCompute(name.Substring(4)), out var tex) && !string.IsNullOrEmpty(tex?.Path))
                {
                    r.HudPath = tex.Path;
                    r.Ok = true;
                }
            }
            catch { }
            return r;
        }

        if (name.StartsWith("Block:", StringComparison.OrdinalIgnoreCase))
        {
            // a block's own picture: a texture of the game's or of a mod, by its path
            try
            {
                string icon = name.Substring(6);
                string full = MwmMesh.Find(Path.IsPathRooted(icon) ? icon : Path.Combine(MyFileSystem.ContentPath, icon));
                if (full != null)
                {
                    r.HudPath = full;
                    r.Aspect = Aspect(full);
                    r.SpriteName = Register("HullView_Block_" + Clean(Path.GetFileNameWithoutExtension(full)) + "_" + (uint)full.ToLowerInvariant().GetHashCode(), full);
                    r.Ok = true;
                }
            }
            catch { }
            return r;
        }

        if (File(HullConfig.ImagesFolder, name, r)) return r;

        MyLCDTextureDefinition def = null;
        try { def = MyDefinitionManager.Static?.GetDefinition<MyLCDTextureDefinition>(MyStringHash.GetOrCompute(name)); } catch { }
        var path = def?.SpritePath ?? def?.TexturePath;
        if (!string.IsNullOrEmpty(path))
        {
            r.HudPath = Path.IsPathRooted(path) ? path : Path.Combine(MyFileSystem.ContentPath, path);
            r.HudPath = MwmMesh.Find(r.HudPath) ?? r.HudPath;
            r.Aspect = Aspect(r.HudPath);
            r.SpriteName = name;
            r.Ok = true;
            return r;
        }

        return r;
    }

    private static bool File(string folder, string name, Resolved r)
    {
        try
        {
            if (!Directory.Exists(folder)) return false;
            var tries = new List<string> { name };
            if (name.StartsWith(SpritePrefix, StringComparison.OrdinalIgnoreCase)) tries.Add(Path.Combine("Sprites", name.Substring(SpritePrefix.Length)));
            foreach (var n in tries)
                foreach (var ext in Extensions)
                {
                    var f = Path.Combine(folder, n + ext);
                    if (ext.Length == 0 && Path.GetExtension(f).Length == 0) continue;
                    if (!System.IO.File.Exists(f)) continue;
                    r.HudPath = f;
                    r.Aspect = Aspect(f);
                    r.SpriteName = Register("HullView_" + Clean(n), f);
                    r.Ok = true;
                    return true;
                }
        }
        catch { }
        return false;
    }

    private static string Clean(string n)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char ch in n) sb.Append(char.IsLetterOrDigit(ch) ? ch : '_');
        return sb.ToString();
    }

    /// <summary>Adds an LCD texture definition on this PC, so LCD sprites can draw the picture. Returns the sprite id.</summary>
    private static string Register(string id, string file)
    {
        try
        {
            var mgr = MyDefinitionManager.Static;
            if (mgr == null) return null;
            // While a world loads, grids read the definition table on several threads; adding to it then makes the
            // game's LCD texture list throw and the world fail to load. Wait until the session is ready.
            var session = Sandbox.Game.World.MySession.Static;
            if (session == null || !session.Ready) { deferred = true; return null; }
            var defId = new MyDefinitionId(typeof(MyObjectBuilder_LCDTextureDefinition), id);
            var old = mgr.GetDefinition<MyLCDTextureDefinition>(MyStringHash.GetOrCompute(id));
            if (old != null && string.Equals(old.TexturePath, file, StringComparison.OrdinalIgnoreCase)) return id;
            var def = new MyLCDTextureDefinition { Id = defId, TexturePath = file, SpritePath = file, Selectable = false, Public = false };
            var set = HarmonyLib.AccessTools.Field(typeof(MyDefinitionManagerBase), "m_definitions").GetValue(mgr) as MyDefinitionSet;
            set?.AddOrReplaceDefinition(def);
            var byIdField = set == null ? null : HarmonyLib.AccessTools.Field(set.GetType(), "m_definitionsById");
            if (byIdField?.GetValue(set) is System.Collections.IDictionary byId) byId[defId] = def;
            return id;
        }
        catch (Exception e)
        {
            Plugin.Log.Throttled("couldn't add LCD sprite " + id + ": " + e.Message);
            return null;
        }
    }

    /// <summary>Width / height from a PNG or DDS header; 1 when it can't be read.</summary>
    private static float Aspect(string path)
    {
        try
        {
            using (var f = System.IO.File.OpenRead(path))
            {
                var b = new byte[24];
                if (f.Read(b, 0, 24) == 24)
                {
                    float a = 0;
                    if (b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G')
                    {
                        int w = (b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19];
                        int h = (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23];
                        a = h > 0 ? (float)w / h : 0;
                    }
                    else if (b[0] == 'D' && b[1] == 'D' && b[2] == 'S' && b[3] == ' ')
                    {
                        int h = BitConverter.ToInt32(b, 12), w = BitConverter.ToInt32(b, 16);
                        a = h > 0 ? (float)w / h : 0;
                    }
                    if (a > 0.05f && a < 20f) return a;
                }
            }
        }
        catch { }
        return 1f;
    }
}
