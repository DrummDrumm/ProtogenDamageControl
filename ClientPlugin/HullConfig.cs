using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using VRage.FileSystem;

namespace ProtogenHullView;

/// <summary>The settings file (Storage\ProtogenHullView\ProtogenHullView.ini). Reloaded when it changes on disk.</summary>
internal static class HullConfig
{
    private static HullSettings current = new HullSettings();
    private static HudTheme theme = HudTheme.Presets()[0];
    private static bool loaded;
    private static DateTime lastWrite;
    private static long nextCheck;

    /// <summary>Goes up on every change, so caches know to redraw.</summary>
    public static int Version { get; private set; } = 1;

    public static HullSettings Current { get { EnsureLoaded(); return current; } }
    public static HudTheme Theme { get { EnsureLoaded(); return theme; } }

    public static string Folder => HullSettingsStore.DefaultFolder(MyFileSystem.UserDataPath);
    public static string FilePath => Path.Combine(Folder, HullSettings.FileName);
    public static string ImagesFolder => Path.Combine(Folder, HullSettings.ImagesFolder);
    public static string ShipsFolder => Path.Combine(ImagesFolder, "Ships");


    public static void EnsureLoaded()
    {
        if (loaded || string.IsNullOrEmpty(MyFileSystem.UserDataPath)) return;
        loaded = true;
        Reload();
        try { Directory.CreateDirectory(ShipsFolder); } catch { }
        ThemeArt.Unpack(ImagesFolder);
        if (!File.Exists(FilePath)) Save();
    }

    /// <summary>Called every frame; checks the files about once a second.</summary>
    public static void Poll()
    {
        EnsureLoaded();
        if (!loaded) return;
        long now = Stopwatch.GetTimestamp();
        if (now < nextCheck) return;
        nextCheck = now + Stopwatch.Frequency;
        try
        {
            var t = File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;
            if (t != lastWrite) Reload();
        }
        catch { }
    }

    public static void Reload()
    {
        try
        {
            current = HullSettingsStore.Load(FilePath);
            lastWrite = File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;
        }
        catch (Exception e) { Plugin.Log.Write("couldn't read " + FilePath + ": " + e.Message); }
        Applied();
    }

    /// <summary>Changes the settings, saves them and redraws.</summary>
    public static void Change(Action<HullSettings> change)
    {
        EnsureLoaded();
        var s = current.Copy();
        change(s);
        s.Normalize();
        current = s;
        Save();
        Applied();
    }

    /// <summary>Keeps something that isn't a display setting (where a window stands): saved, with nothing redrawn.</summary>
    public static void Keep(Action<HullSettings> change)
    {
        EnsureLoaded();
        var s = current.Copy();
        change(s);
        s.Normalize();
        current = s;
        Save();
    }

    private static void Save()
    {
        try
        {
            HullSettingsStore.Save(FilePath, current);
            lastWrite = File.GetLastWriteTimeUtc(FilePath);
        }
        catch (Exception e) { Plugin.Log.Write("couldn't save " + FilePath + ": " + e.Message); }
    }

    /// <summary>All themes /hull theme can pick: the built-in ones, then this file's.</summary>
    public static List<HudTheme> AllThemes() => current.AllThemes();

    private static void Applied()
    {
        theme = current.GetTheme(current.Theme, null);
        ShipIdentity.ShowClass = current.ClassFootnote;
        HullTracker.ShowIntact = current.HullBar;
        Version++;
        ImageResolver.Invalidate();
    }
}
