using System;
using System.Collections.Generic;
using System.Linq;

namespace ProtogenHullView;

/// <summary>
/// A key combination written as text, like "Ctrl+\" or "Alt+F2" or "None". Game-free so it can be tested; the plugin turns
/// <see cref="Key"/> into the game's MyKeys name. Key names are the game's (A-Z, D0-D9, F1-F12, NumPad0, OemPipe...) or
/// one of the punctuation characters below.
/// </summary>
public readonly struct HotKey
{
    public readonly bool Ctrl, Alt, Shift;
    /// <summary>The game's key name (MyKeys), or "" for no key.</summary>
    public readonly string Key;

    public HotKey(bool ctrl, bool alt, bool shift, string key) { Ctrl = ctrl; Alt = alt; Shift = shift; Key = key ?? ""; }

    public bool IsNone => Key.Length == 0;

    /// <summary>A plain default: Ctrl+\ . No key the game binds by default (Tab, H...) is used, because the game's
    /// own controls fire whatever modifiers are held, and Alt+Tab belongs to Windows.</summary>
    public const string Default = "Ctrl+\\";

    private static readonly Dictionary<string, string> Chars = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["\\"] = "OemPipe", ["/"] = "OemQuestion", ["'"] = "OemQuotes", ["`"] = "OemTilde", [";"] = "OemSemicolon",
        ["["] = "OemOpenBrackets", ["]"] = "OemCloseBrackets", [","] = "OemComma", ["."] = "OemPeriod", ["-"] = "OemMinus", ["="] = "OemPlus"
    };

    /// <summary>Keys the game binds by default (Space Engineers 1, MySandboxGame default controls). Shown as a warning in the editors.</summary>
    private static readonly HashSet<string> GameKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "A","B","C","D","E","F","G","H","I","J","K","L","M","N","O","P","Q","R","S","T","U","V","W","X","Y","Z",
        "D0","D1","D2","D3","D4","D5","D6","D7","D8","D9","F1","F3","F4","F5","F6","F7","F8","F9","F10",
        "Tab","Space","Enter","Back","Delete","Insert","Home","End","PageUp","PageDown","Pause","CapsLock",
        "Up","Down","Left","Right","Add","Subtract","Multiply","Divide",
        "OemTilde","OemMinus","OemOpenBrackets","OemCloseBrackets","OemComma","OemPeriod","OemSemicolon"
    };

    /// <summary>"Ctrl+Shift+\" -> Ctrl, Shift, OemPipe. Blank, "None" or "Off" = no key. Null when it can't be read.</summary>
    public static HotKey? Parse(string text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0 || text.Equals("None", StringComparison.OrdinalIgnoreCase) || text.Equals("Off", StringComparison.OrdinalIgnoreCase))
            return new HotKey(false, false, false, "");
        bool ctrl = false, alt = false, shift = false;
        string key = null;
        // split on "+", but "Ctrl++" means the + key's neighbour "=" isn't meant: treat a trailing "+" as the key "="
        var parts = text.Split('+').Select(p => p.Trim()).ToList();
        if (text.EndsWith("+") && parts.Count >= 2) { parts.RemoveAt(parts.Count - 1); parts[parts.Count - 1] = "="; }
        foreach (var raw in parts)
        {
            var p = raw;
            if (p.Length == 0) return null;
            switch (p.ToLowerInvariant())
            {
                case "ctrl": case "control": ctrl = true; continue;
                case "alt": alt = true; continue;
                case "shift": shift = true; continue;
            }
            if (key != null) return null;
            if (Chars.TryGetValue(p, out var named)) key = named;
            else if (p.Length == 1 && char.IsLetter(p[0])) key = p.ToUpperInvariant();
            else if (p.Length == 1 && char.IsDigit(p[0])) key = "D" + p;
            else key = p;
        }
        if (key == null) return null;
        return new HotKey(ctrl, alt, shift, key);
    }

    /// <summary>"Ctrl+\" (the way it's written in the settings and shown to you).</summary>
    public override string ToString()
    {
        if (IsNone) return "None";
        string key = Key;
        string k = Chars.FirstOrDefault(c => c.Value.Equals(key, StringComparison.OrdinalIgnoreCase)).Key ?? key;
        if (k.Length == 2 && k[0] == 'D' && char.IsDigit(k[1])) k = k.Substring(1);
        return (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + k;
    }

    /// <summary>A warning for keys that won't work well, or null.</summary>
    public string Warning()
    {
        if (IsNone) return null;
        if (Alt && Key.Equals("Tab", StringComparison.OrdinalIgnoreCase)) return "Alt+Tab switches windows in Windows, so the game never sees it.";
        if (GameKeys.Contains(Key)) return Key + " is one of the game's own keys: the game's action happens too, whatever Ctrl/Alt/Shift you hold.";
        return null;
    }
}
