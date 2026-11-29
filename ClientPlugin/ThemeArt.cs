using System;
using System.IO;
using System.Reflection;

namespace ProtogenHullView;

/// <summary>
/// The themes' art ships inside the plugin (frame sprites, insignias, watermarks) and is written to
/// Storage\ProtogenHullView\Images on load, where the game can read it as textures. A file is rewritten only when it is
/// missing or a different size, so your own replacements of the same size stay. The Tactical noise backgrounds are made
/// in code (NoiseArt) the first time.
/// </summary>
internal static class ThemeArt
{
    private const string Prefix = "Art/";

    public static void Unpack(string imagesFolder)
    {
        try
        {
            Directory.CreateDirectory(imagesFolder);
            var asm = Assembly.GetExecutingAssembly();
            foreach (var res in asm.GetManifestResourceNames())
            {
                var name = res.Replace('\\', '/');
                if (!name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var file = Path.Combine(imagesFolder, name.Substring(Prefix.Length).Replace('/', Path.DirectorySeparatorChar));
                using (var s = asm.GetManifestResourceStream(res))
                {
                    if (s == null) continue;
                    if (File.Exists(file) && new FileInfo(file).Length == s.Length) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    using (var f = File.Create(file)) s.CopyTo(f);
                }
            }
            foreach (var n in new[] { NoiseArt.Tactical, NoiseArt.TacticalAlt })
            {
                var dds = Path.Combine(imagesFolder, n + ".dds");
                if (File.Exists(dds)) continue;
                var pic = NoiseArt.Make(n);
                File.WriteAllBytes(dds, ShipWireframe.Dds(pic));
                File.WriteAllBytes(Path.Combine(imagesFolder, n + ".png"), ShipWireframe.Png(pic));
            }
        }
        catch (Exception e) { Plugin.Log.Write("couldn't write the theme art: " + e.Message); }
    }
}
