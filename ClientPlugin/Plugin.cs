using System;
using HarmonyLib;
using VRage.Plugins;
using VRage.Utils;

namespace ProtogenHullView;

/// <summary>
/// Protogen Systems Damage Control (was Damage Control): a hull and damage-control panel. It draws the
/// ship you fly as line art (plan over profile, from the blocks' own models) with damaged, offline and lost blocks marked,
/// and keeps a damage log. Everything is read from your own grid on your PC; nothing runs on the server.
/// </summary>
// ReSharper disable once UnusedType.Global
public class Plugin : IPlugin
{
    public const string Id = "ProtogenDamageControl";
    public const string Title = "Damage Control";
    private Harmony harmony;

    /// <summary>Called by Pulsar before Init when the plugin comes from the hub: the folder holding the Art files
    /// (the manifest's AssetFolder). A local build has the art inside the DLL instead.</summary>
    public void LoadAssets(string folder) => ThemeArt.AssetFolder = folder;

    public void Init(object gameInstance)
    {
        try
        {
            harmony = new Harmony(Id);
            harmony.PatchAll(typeof(Plugin).Assembly);
            LcdTextureGuard.Apply();
            HudAreas.Load();
        }
        catch (Exception e) { Log.Write("patching failed, the panel won't draw: " + e); }
        PanelMouse.Init();
        try { SecondScreen.Load(); } catch (Exception e) { Log.Write("second screen hub failed: " + e.Message); }
    }

    public void Update()
    {
        try { if (harmony != null) GamePlayDrawPatch.Apply(harmony); }
        catch (Exception e) { Log.Write("patching Draw failed, the panel won't draw: " + e); }
        try
        {
            HullConfig.Poll();
            HullOverlay.CheckToggleKey();
            PanelMouse.Update();
            HudAreas.Tick();
            LcdApps.Update();
            SecondScreen.Update();
        }
        catch (Exception e) { Log.Throttled("update failed: " + e.Message); }
    }

    /// <summary>Pulsar's Config button.</summary>
    // ReSharper disable once UnusedMember.Global
    public void OpenConfigDialog() => SettingsScreen.Open();

    public void Dispose()
    {
        PanelMouse.Dispose();
        HudAreas.Unload();
        StarMapSignal.Unload();
        try { harmony?.UnpatchAll(Id); } catch { }
        LcdTextureGuard.Remove();
        try { SecondScreen.Reset(); } catch { }
        try { SecondScreen.Unload(); } catch { }
        try { HullMonitor.Reset(); } catch { }
    }

    internal static class Log
    {
        private static DateTime next;
        public static void Write(string msg)
        {
            try { MyLog.Default?.WriteLineAndConsole(Id + ": " + msg); } catch { }
        }
        public static void Throttled(string msg)
        {
            if (DateTime.UtcNow < next) return;
            next = DateTime.UtcNow.AddSeconds(10);
            Write(msg);
        }
    }
}
