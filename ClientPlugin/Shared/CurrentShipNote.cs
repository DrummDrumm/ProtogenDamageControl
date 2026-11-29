using System;
using System.Globalization;
using System.IO;

namespace ProtogenHullView;

/// <summary>
/// Which of the pictures in Images\Ships are the ship you're in: the plugin writes current.txt when it has drawn them,
/// and the editor's Ship tab picks them up without loading a blueprint (A11). Only on this PC.
/// </summary>
public static class CurrentShipNote
{
    public const string FileName = "current.txt";

    public sealed class Note
    {
        public string Name = "";
        public int Shape;
        public string CoreClass = "";
        public DateTime Written;
    }

    public static void Write(string shipsFolder, string name, int shape, string coreClass)
    {
        try
        {
            Directory.CreateDirectory(shipsFolder);
            File.WriteAllText(Path.Combine(shipsFolder, FileName),
                "name=" + Clean(name) + "\nshape=" + ((uint)shape).ToString("x8") + "\nclass=" + Clean(coreClass) + "\n");
        }
        catch { }
    }

    /// <summary>The note, or null if there's none (or it can't be read).</summary>
    public static Note Read(string shipsFolder)
    {
        try
        {
            string f = Path.Combine(shipsFolder, FileName);
            if (!File.Exists(f)) return null;
            var n = new Note { Written = File.GetLastWriteTimeUtc(f) };
            bool shape = false;
            foreach (var raw in File.ReadAllLines(f))
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                string k = raw.Substring(0, eq).Trim(), v = raw.Substring(eq + 1).Trim();
                if (k == "name") n.Name = v;
                else if (k == "class") n.CoreClass = v;
                else if (k == "shape" && uint.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var u)) { n.Shape = unchecked((int)u); shape = true; }
            }
            return shape ? n : null;
        }
        catch { return null; }
    }

    private static string Clean(string s) => (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
}
