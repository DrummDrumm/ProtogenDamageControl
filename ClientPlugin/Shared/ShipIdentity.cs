using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ProtogenHullView;

/// <summary>
/// Who you are and what you're flying, for the brand panel's text and the class footnote: your faction's name and tag,
/// the ship's name and its SDX2 ship core class (Skiff, Corvette, Hauler...). The plugin sets it from your own ship;
/// the editor from the loaded blueprint. Brand text can use {faction}, {tag}, {ship} and {class}.
/// </summary>
public static class ShipIdentity
{
    public static string Faction = "", Tag = "", Ship = "", CoreClass = "";
    /// <summary>Changes whenever any of them changes (for drawing caches).</summary>
    public static int Stamp;
    /// <summary>Show the class as a footnote on the brand and hull panels (the settings' ClassFootnote).</summary>
    public static bool ShowClass = true;

    /// <summary>The brand text a new theme starts with.</summary>
    public const string DefaultBrand = "{faction} {ship}";

    public static void Set(string faction, string tag, string ship, string coreClass)
    {
        faction ??= ""; tag ??= ""; ship ??= ""; coreClass ??= "";
        if (faction == Faction && tag == Tag && ship == Ship && coreClass == CoreClass) return;
        Faction = faction; Tag = tag; Ship = ship; CoreClass = coreClass;
        Stamp++;
    }

    /// <summary>"CORVETTE CLASS", or "" when the class isn't known or the footnote is off.</summary>
    public static string Footnote => ShowClass && CoreClass.Length > 0 ? CoreClass.ToUpperInvariant() + " CLASS" : "";

    private static readonly Regex Token = new Regex(@"\{(faction|tag|ship|class)\}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The text with its {tokens} filled in; tokens with nothing to fill leave no gaps behind.</summary>
    public static string Expand(string text)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('{') < 0) return text ?? "";
        var s = Token.Replace(text, m =>
        {
            switch (m.Groups[1].Value.ToLowerInvariant())
            {
                case "faction": return Faction;
                case "tag": return Tag;
                case "ship": return Ship;
                default: return CoreClass;
            }
        });
        s = Regex.Replace(s, @"\s{2,}", " ").Trim();
        // a separator left at either end (" - ", "|") when one side is empty
        return s.Trim('-', '|', '/', ':', ' ', '·');
    }

    public static bool HasTokens(string text) => !string.IsNullOrEmpty(text) && Token.IsMatch(text);

    /// <summary>
    /// The SDX2 ship core class from a grid's block subtypes: its sdx_shipcore* block's class, else "Skiff" for an SDX2
    /// ship with no core (the Ship Core mod's no-core class), else "" (not an SDX2 ship).
    /// </summary>
    public static string ClassOf(IEnumerable<string> subtypes)
    {
        bool sdx = false;
        string best = null;
        foreach (var st in subtypes)
        {
            if (string.IsNullOrEmpty(st)) continue;
            if (st.StartsWith("sdx_", StringComparison.OrdinalIgnoreCase)) sdx = true;
            if (!st.StartsWith("sdx_shipcore", StringComparison.OrdinalIgnoreCase)) continue;
            var name = ClassName(st.Substring("sdx_shipcore".Length));
            if (name == "Skiff" && best != null) continue;     // a real core wins over the no-core block
            best = name;
            if (name != "Skiff") break;
        }
        return best ?? (sdx ? "Skiff" : "");
    }

    private static string ClassName(string s)
    {
        switch (s.ToLowerInvariant())
        {
            case "nocore": case "": return "Skiff";
            case "stationadmin": return "Trade Station";
        }
        // "Battleship" -> "Battleship", "TradeStation" -> "Trade Station"
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (i > 0 && char.IsUpper(s[i]) && !char.IsUpper(s[i - 1])) sb.Append(' ');
            sb.Append(i == 0 ? char.ToUpperInvariant(s[i]) : s[i]);
        }
        return sb.ToString();
    }
}
