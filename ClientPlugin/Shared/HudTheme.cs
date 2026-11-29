using System.Linq;
using System;
using System.Collections.Generic;

namespace ProtogenHullView;

public enum HudStyle { Infographic, Classic }

/// <summary>Where a theme's logo image is drawn on each panel.</summary>
/// <summary>Where the logo or insignia goes on every panel. Free = at its own spot (X, Y), behind the panel's contents or in front.</summary>
public enum LogoPlacement { None, Title, Watermark, Corner, Free }

/// <summary>A picture placed freely on every panel: its centre (X, Y as 0..1 of the panel), size (1 = the logo size),
/// and whether it's drawn in front of the panel's contents (else behind them).</summary>
public sealed class PanelMark
{
    public string Image = "";
    public float X = 0.5f, Y = 0.5f, Size = 1f;
    public bool Front;
    public PanelMark Copy() => (PanelMark)MemberwiseClone();

    /// <summary>"image|x|y|size|front" for the settings file.</summary>
    public override string ToString() => string.Join("|", Image.Replace("|", ""), F(X), F(Y), F(Size), Front ? "1" : "0");
    private static string F(float v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    public static PanelMark Parse(string s)
    {
        var p = (s ?? "").Split('|');
        if (p.Length < 3 || p[0].Trim().Length == 0) return null;
        float N(int i, float d) => i < p.Length && float.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : d;
        return new PanelMark
        {
            Image = p[0].Trim(), X = Math.Max(0, Math.Min(1, N(1, 0.5f))), Y = Math.Max(0, Math.Min(1, N(2, 0.5f))),
            Size = Math.Max(0.2f, Math.Min(6, N(3, 1))), Front = p.Length > 4 && p[4].Trim() == "1",
        };
    }
}

/// <summary>How the brand panel arranges its parts: Stacked = title bar plus a column (the original look); Free = each part at its own spot.</summary>
public enum BrandLayout { Stacked, Free }

/// <summary>One part of the brand panel (brand text, subtext, logo, insignia): shown or not, and in Free layout its centre
/// (X, Y as 0..1 of the panel) and size.</summary>
public struct BrandSpot
{
    public bool Show;
    public float X, Y, Size;

    public BrandSpot(bool show, float x, float y, float size) { Show = show; X = x; Y = y; Size = size; }

    public BrandSpot Normalized() => new BrandSpot(Show, Clamp01(X, 0.5f), Clamp01(Y, 0.5f),
        float.IsNaN(Size) || float.IsInfinity(Size) ? 1f : Math.Max(0.2f, Math.Min(4f, Size)));

    private static float Clamp01(float v, float fallback) => float.IsNaN(v) || float.IsInfinity(v) ? fallback : Math.Max(0f, Math.Min(1f, v));

    /// <summary>"on,0.50,0.20,1.00".</summary>
    public override string ToString() => (Show ? "on" : "off") + "," + F(X) + "," + F(Y) + "," + F(Size);

    public static BrandSpot Parse(string s, BrandSpot fallback)
    {
        var parts = (s ?? "").Split(',');
        var r = fallback;
        if (parts.Length > 0)
        {
            var v = parts[0].Trim().ToLowerInvariant();
            if (v == "on" || v == "true" || v == "1") r.Show = true;
            else if (v == "off" || v == "false" || v == "0") r.Show = false;
        }
        if (parts.Length > 1) r.X = P(parts[1], r.X);
        if (parts.Length > 2) r.Y = P(parts[2], r.Y);
        if (parts.Length > 3) r.Size = P(parts[3], r.Size);
        return r.Normalized();
    }

    private static string F(float v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    private static float P(string v, float fallback) =>
        float.TryParse(v.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : fallback;
}

/// <summary>Colours, fonts, sizes and branding. Shared by the HUD, the LCD scripts and the editor app.</summary>
public sealed class HudTheme
{
    public string Name = "Custom";
    public HudStyle Style = HudStyle.Infographic;

    public HudColor Main = new HudColor(255, 176, 0);
    public HudColor Dim = new HudColor(120, 84, 20);
    public HudColor Accent = new HudColor(255, 110, 20);
    public HudColor Good = new HudColor(120, 220, 90);
    public HudColor Warn = new HudColor(255, 190, 40);
    public HudColor Bad = new HudColor(240, 60, 50);
    public HudColor Text = new HudColor(255, 226, 170);
    public HudColor Background = new HudColor(10, 8, 4);

    /// <summary>Opacity of the panel background (0 = see-through).</summary>
    public float BackgroundOpacity = 0.55f;
    /// <summary>Opacity of everything drawn on the HUD.</summary>
    public float Opacity = 1f;
    /// <summary>Size of every HUD panel (each panel also has its own scale).</summary>
    public float Scale = 1f;
    public string Font = "White";
    public string NumberFont = "Monospace";
    public bool UppercaseTitles = true;

    /// <summary>Infographic style only: faint grid and corner brackets behind each panel.</summary>
    public bool Backdrop = true;
    public float BackdropStrength = 1f;
    /// <summary>Infographic style with Backdrop on: the panel frame art (corners, title trim, footer, edge tab,
    /// dividers) from the SDX2 Star Map sprites: "", "tactical", "unn", "mcrn", "opa" or "corporate".
    /// Falls back to the plain brackets when the sprites aren't installed.</summary>
    public string Frame = "";
    public static readonly string[] Frames = { "", "tactical", "unn", "mcrn", "opa", "corporate" };
    /// <summary>The panel outline on the game HUD, the Bridge and the editor (PanelShape.Names): "auto" picks one by the
    /// frame. LCD screens always draw square panels.</summary>
    public string Shape = "auto";
    /// <summary>Draw each panel's outline and frame. Off: no outline, just a soft shadow behind the panel's contents and a
    /// small dark box behind the title text.</summary>
    public bool Outline = true;

    /// <summary>Image file name in the Images folder (png or dds), or blank for none.</summary>
    public string Logo = "";
    public LogoPlacement LogoPlacement = LogoPlacement.None;
    public float LogoSize = 1f;
    public float LogoOpacity = 0.8f;
    /// <summary>A watermark logo that's a background texture: stretched over the whole panel body instead of fitted.</summary>
    public bool LogoStretch;
    /// <summary>Tint the logo with the Main colour instead of drawing its own colours.</summary>
    public bool LogoTint;

    /// <summary>Second image for a nation or faction insignia (for example "SDX_UN", "SDX_MCRN", "SDX_OPA"), shown
    /// next to the logo on the brand panel and at its own place on every panel. Never tinted.</summary>
    public string Insignia = "";
    public LogoPlacement InsigniaPlacement = LogoPlacement.None;

    /// <summary>Free placement: the logo's and the insignia's centre on each panel (0..1 across and down), and whether
    /// each is drawn in front of the panel's contents (else behind them, over the background).</summary>
    public float LogoX = 0.5f, LogoY = 0.55f, InsigniaX = 0.85f, InsigniaY = 0.8f;
    public bool LogoFront, InsigniaFront;

    /// <summary>Which panels get the logo / the insignia: panel keys, comma separated. Empty = every panel.</summary>
    public string LogoPanels = "", InsigniaPanels = "";

    /// <summary>Whether a "which panels" list (LogoPanels / InsigniaPanels) includes this panel. Empty = every panel.</summary>
    public static bool ShowsOn(string list, string key)
    {
        if (string.IsNullOrWhiteSpace(list) || string.IsNullOrEmpty(key)) return true;
        foreach (var s in list.Split(','))
            if (s.Trim().Equals(key, System.StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Extra pictures placed freely on every panel (as many as you like), each at its own spot.</summary>
    public List<PanelMark> Marks = new List<PanelMark>();

    /// <summary>Text for the "Brand" panel (for example your callsign or faction tag). Blank hides the panel.</summary>
    public string BrandText = ShipIdentity.DefaultBrand;
    public string BrandSubtext = "";

    /// <summary>Brand panel arrangement and its four parts (each can be switched off on its own).</summary>
    public BrandLayout BrandLayout = BrandLayout.Stacked;
    public BrandSpot BrandTitle = DefaultBrandTitle;
    public BrandSpot BrandSub = DefaultBrandSub;
    public BrandSpot BrandLogo = DefaultBrandLogo;
    public BrandSpot BrandInsignia = DefaultBrandInsignia;
    /// <summary>Free layout: show the title bar (with the brand text in it when the brand text's spot is "in the title bar").</summary>
    public bool BrandTitleBar = true;
    /// <summary>Free layout: panel height in panel units (the width is always 260).</summary>
    public float BrandHeight = 120f;

    public static readonly BrandSpot DefaultBrandTitle = new BrandSpot(true, 0.5f, 0.16f, 1f);
    public static readonly BrandSpot DefaultBrandSub = new BrandSpot(true, 0.5f, 0.88f, 1f);
    public static readonly BrandSpot DefaultBrandLogo = new BrandSpot(true, 0.3f, 0.52f, 1f);
    public static readonly BrandSpot DefaultBrandInsignia = new BrandSpot(true, 0.7f, 0.52f, 1f);

    /// <summary>The brand panel's parts back where they start.</summary>
    public void ResetBrandLayout()
    {
        BrandTitle = DefaultBrandTitle; BrandSub = DefaultBrandSub; BrandLogo = DefaultBrandLogo; BrandInsignia = DefaultBrandInsignia;
        BrandTitleBar = true; BrandHeight = 120f;
    }

    public HudTheme Copy()
    {
        var t = (HudTheme)MemberwiseClone();
        t.Marks = Marks.Select(m => m.Copy()).ToList();
        return t;
    }

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(Name)) Name = "Custom";
        Name = Name.Trim().Replace("]", ")").Replace("[", "(");
        BackgroundOpacity = Clamp(BackgroundOpacity, 0f, 1f, 0.55f);
        Opacity = Clamp(Opacity, 0.1f, 1f, 1f);
        Scale = Clamp(Scale, 0.4f, 3f, 1f);
        BackdropStrength = Clamp(BackdropStrength, 0.1f, 3f, 1f);
        Frame = (Frame ?? "").Trim().ToLowerInvariant();
        if (Array.IndexOf(Frames, Frame) < 0) Frame = "";
        Shape = (Shape ?? "").Trim().ToLowerInvariant();
        if (Array.IndexOf(PanelShape.Names, Shape) < 0) Shape = "auto";
        LogoSize = Clamp(LogoSize, 0.2f, 4f, 1f);
        LogoOpacity = Clamp(LogoOpacity, 0f, 1f, 0.8f);
        LogoX = Clamp(LogoX, 0f, 1f, 0.5f); LogoY = Clamp(LogoY, 0f, 1f, 0.55f);
        InsigniaX = Clamp(InsigniaX, 0f, 1f, 0.85f); InsigniaY = Clamp(InsigniaY, 0f, 1f, 0.8f);
        if (string.IsNullOrWhiteSpace(Font)) Font = "White";
        if (string.IsNullOrWhiteSpace(NumberFont)) NumberFont = "Monospace";
        Logo = (Logo ?? "").Trim();
        Insignia = (Insignia ?? "").Trim();
        BrandText = (BrandText ?? "").Replace('\n', ' ');
        BrandSubtext = (BrandSubtext ?? "").Replace('\n', ' ');
        BrandTitle = BrandTitle.Normalized(); BrandSub = BrandSub.Normalized();
        BrandLogo = BrandLogo.Normalized(); BrandInsignia = BrandInsignia.Normalized();
        BrandHeight = Clamp(BrandHeight, 40f, 400f, 120f);
    }

    /// <summary>Colour for a fill level. Normal: high is good. Inverse (loads): high is bad.</summary>
    public HudColor LevelColor(double pct, bool inverse)
    {
        if (pct < 0) return Dim;
        if (inverse) return pct >= 90 ? Bad : pct >= 70 ? Warn : Good;
        return pct <= 20 ? Bad : pct <= 45 ? Warn : Good;
    }

    public HudColor WarningColor(int level) => level >= 2 ? Bad : level == 1 ? Warn : Main;

    /// <summary>Theme colour names usable in feeds: main, dim, accent, good, warn, bad, text, background.</summary>
    public bool TryNamedColor(string name, out HudColor color)
    {
        switch ((name ?? "").Trim().ToLowerInvariant())
        {
            case "main": color = Main; return true;
            case "dim": color = Dim; return true;
            case "accent": color = Accent; return true;
            case "good": case "ok": color = Good; return true;
            case "warn": case "warning": color = Warn; return true;
            case "bad": case "critical": case "alert": color = Bad; return true;
            case "text": color = Text; return true;
            case "background": case "bg": color = Background; return true;
        }
        return HudColor.TryParse(name, out color);
    }

    private static float Clamp(float v, float min, float max, float fallback) =>
        float.IsNaN(v) || float.IsInfinity(v) ? fallback : Math.Max(min, Math.Min(max, v));

    // ------------------------------------------------------------------ built-in presets

    public static readonly string[] ColorSlots = { "Main", "Dim", "Accent", "Good", "Warn", "Bad", "Text", "Background" };

    public HudColor GetSlot(string slot)
    {
        switch (slot)
        {
            case "Main": return Main;
            case "Dim": return Dim;
            case "Accent": return Accent;
            case "Good": return Good;
            case "Warn": return Warn;
            case "Bad": return Bad;
            case "Text": return Text;
            default: return Background;
        }
    }

    public void SetSlot(string slot, HudColor c)
    {
        switch (slot)
        {
            case "Main": Main = c; break;
            case "Dim": Dim = c; break;
            case "Accent": Accent = c; break;
            case "Good": Good = c; break;
            case "Warn": Warn = c; break;
            case "Bad": Bad = c; break;
            case "Text": Text = c; break;
            case "Background": Background = c; break;
        }
    }

    /// <summary>
    /// The theme a typed name means (/hull theme): the exact name, else the shortest name it starts ("Corp" = Corporate),
    /// else one whose words it starts ("tac alt" = Tactical (Alt)), else one containing it. Case and spaces don't
    /// matter. Null when nothing matches or it could be different themes (then <paramref name="also"/> lists them).
    /// </summary>
    public static HudTheme Match(IEnumerable<HudTheme> themes, string typed, out List<string> also)
    {
        also = new List<string>();
        var list = themes.Where(t => t != null).ToList();
        string Squash(string x) => new string((x ?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        string want = Squash(typed);
        if (want.Length == 0) return null;
        var exact = list.FirstOrDefault(t => Squash(t.Name) == want);
        if (exact != null) return exact;
        var words = (typed ?? "").ToLowerInvariant().Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        bool Words(HudTheme t)
        {
            var have = t.Name.ToLowerInvariant().Split(new[] { ' ', '-', '_', '(', ')' }, StringSplitOptions.RemoveEmptyEntries);
            int i = 0;
            foreach (var h in have) if (i < words.Length && h.StartsWith(words[i])) i++;
            return i == words.Length;
        }
        foreach (var test in new Func<HudTheme, bool>[] { t => Squash(t.Name).StartsWith(want), Words, t => Squash(t.Name).Contains(want) })
        {
            var hits = list.Where(test).OrderBy(t => t.Name.Length).ToList();
            if (hits.Count == 0) continue;
            // "OPA" over "OPA (custom)", "Tactical" over "Tactical (Alt)"; otherwise ask
            if (hits.Skip(1).All(h => Squash(h.Name).StartsWith(Squash(hits[0].Name)))) return hits[0];
            also = hits.Take(5).Select(h => h.Name).ToList();
            return null;
        }
        return null;
    }

    /// <summary>The frame themes that also come as an "(Alt)" preset: the same theme with the square panels it had
    /// before panel shapes (2026-11-11).</summary>
    public static readonly string[] AltFrames = { "unn", "mcrn", "opa", "corporate", "tactical" };

    public static List<HudTheme> Presets()
    {
        var list = new List<HudTheme>();
        foreach (var t in BasePresets())
        {
            list.Add(t);
            if (Array.IndexOf(AltFrames, t.Frame) < 0) continue;
            var alt = t.Copy();
            alt.Name = t.Name + " (Alt)";
            alt.Shape = "square";
            if (t.Logo == NoiseArt.Tactical) alt.Logo = NoiseArt.TacticalAlt;
            list.Add(alt);
        }
        list.AddRange(MapPresets());
        return list;
    }

    /// <summary>The SDX2 System Map's six themes as templates: each one's colours (accent, grid, trim, text and HUD panel)
    /// with the nearest panel frame, so the hull panel can match the map.</summary>
    private static List<HudTheme> MapPresets()
    {
        return new List<HudTheme>
        {
            // the System Map's blue chart
            new HudTheme
            {
                Name = "Map Classic", Frame = "", BackgroundOpacity = 0.9f,
                Main = new HudColor(79, 195, 247), Dim = new HudColor(58, 106, 140), Accent = new HudColor(255, 138, 61),
                Good = new HudColor(124, 252, 154), Warn = new HudColor(255, 210, 74), Bad = new HudColor(255, 82, 82),
                Text = new HudColor(216, 230, 240), Background = new HudColor(10, 18, 28)
            },
            // the System Map's MCRN red tactical HUD
            new HudTheme
            {
                Name = "Map Tachi", Frame = "mcrn", BackgroundOpacity = 0.9f,
                Main = new HudColor(255, 59, 47), Dim = new HudColor(138, 28, 20), Accent = new HudColor(255, 179, 71),
                Good = new HudColor(255, 210, 122), Warn = new HudColor(255, 200, 48), Bad = new HudColor(255, 32, 32),
                Text = new HudColor(255, 122, 92), Background = new HudColor(8, 2, 2)
            },
            // the System Map's UN Navy plotting chart
            new HudTheme
            {
                Name = "Map UNN", Frame = "unn", BackgroundOpacity = 0.9f,
                Main = new HudColor(142, 195, 255), Dim = new HudColor(74, 106, 160), Accent = new HudColor(232, 194, 90),
                Good = new HudColor(127, 232, 168), Warn = new HudColor(255, 233, 168), Bad = new HudColor(255, 90, 90),
                Text = new HudColor(230, 240, 255), Background = new HudColor(7, 18, 38)
            },
            // the System Map's salvage HUD
            new HudTheme
            {
                Name = "Map Belter", Frame = "opa", BackgroundOpacity = 0.9f,
                Main = new HudColor(255, 122, 26), Dim = new HudColor(106, 95, 68), Accent = new HudColor(46, 196, 182),
                Good = new HudColor(46, 196, 182), Warn = new HudColor(255, 210, 63), Bad = new HudColor(255, 48, 48),
                Text = new HudColor(242, 232, 212), Background = new HudColor(21, 19, 15)
            },
            // the System Map's cyan nav HUD
            new HudTheme
            {
                Name = "Map Protogen", Frame = "tactical", BackgroundOpacity = 0.9f,
                Main = new HudColor(95, 230, 238), Dim = new HudColor(30, 90, 96), Accent = new HudColor(255, 122, 217),
                Good = new HudColor(127, 232, 168), Warn = new HudColor(255, 216, 106), Bad = new HudColor(255, 74, 106),
                Text = new HudColor(220, 251, 255), Background = new HudColor(6, 18, 24)
            },
            // the System Map's green belt pilot chart
            new HudTheme
            {
                Name = "Map OPA", Frame = "opa", BackgroundOpacity = 0.9f,
                Main = new HudColor(95, 211, 106), Dim = new HudColor(58, 122, 58), Accent = new HudColor(242, 226, 90),
                Good = new HudColor(74, 232, 200), Warn = new HudColor(242, 226, 90), Bad = new HudColor(255, 90, 74),
                Text = new HudColor(224, 248, 220), Background = new HudColor(10, 20, 10)
            },
        };
    }

    private static List<HudTheme> BasePresets()
    {
        return new List<HudTheme>
        {
            new HudTheme { Name = "Amber" },
            new HudTheme
            {
                Name = "Cyan",
                Main = new HudColor(60, 200, 255), Dim = new HudColor(30, 95, 125), Accent = new HudColor(255, 140, 40),
                Good = new HudColor(60, 220, 140), Warn = new HudColor(250, 190, 50), Bad = new HudColor(240, 70, 60),
                Text = new HudColor(210, 240, 255), Background = new HudColor(4, 12, 20)
            },
            new HudTheme
            {
                Name = "Classic", Style = HudStyle.Classic, BackgroundOpacity = 0.75f,
                Main = new HudColor(90, 150, 230), Dim = new HudColor(118, 130, 150), Accent = new HudColor(240, 180, 40),
                Good = new HudColor(60, 200, 120), Warn = new HudColor(240, 180, 40), Bad = new HudColor(235, 70, 60),
                Text = new HudColor(222, 230, 242), Background = new HudColor(8, 12, 20)
            },
            new HudTheme
            {
                Name = "Phosphor",
                Main = new HudColor(90, 255, 120), Dim = new HudColor(30, 110, 50), Accent = new HudColor(200, 255, 90),
                Good = new HudColor(90, 255, 120), Warn = new HudColor(230, 230, 70), Bad = new HudColor(255, 80, 60),
                Text = new HudColor(190, 255, 200), Background = new HudColor(2, 10, 4)
            },
            new HudTheme
            {
                Name = "Mono", BackgroundOpacity = 0.4f,
                Main = new HudColor(235, 235, 235), Dim = new HudColor(110, 110, 110), Accent = new HudColor(255, 255, 255),
                Good = new HudColor(200, 200, 200), Warn = new HudColor(255, 200, 80), Bad = new HudColor(255, 80, 80),
                Text = new HudColor(240, 240, 240), Background = new HudColor(0, 0, 0)
            },
            // nation themes, with the SDX2 decal insignia (read from the SDX2: Core mod on your PC)
            new HudTheme
            {
                Name = "UNN", Insignia = "UNN_Emblem", InsigniaPlacement = LogoPlacement.Watermark, BrandSubtext = "UNITED NATIONS NAVY", Frame = "unn", BackgroundOpacity = 0.75f,
                Main = new HudColor(30, 185, 235), Dim = new HudColor(105, 155, 205), Accent = new HudColor(255, 125, 75),
                Good = new HudColor(30, 200, 245), Warn = new HudColor(255, 125, 75), Bad = new HudColor(255, 70, 60),
                Text = new HudColor(232, 242, 252), Background = new HudColor(5, 12, 24)
            },
            new HudTheme
            {
                Name = "MCRN", Insignia = "MCRN_CoatOfArms", InsigniaPlacement = LogoPlacement.Title, BrandSubtext = "MARTIAN CONGRESSIONAL REPUBLIC NAVY", Frame = "mcrn", BackgroundOpacity = 0.8f,
                Main = new HudColor(205, 60, 22), Dim = new HudColor(205, 120, 100), Accent = new HudColor(255, 190, 0),
                Good = new HudColor(255, 190, 0), Warn = new HudColor(255, 140, 30), Bad = new HudColor(255, 50, 30),
                Text = new HudColor(236, 233, 230), Background = new HudColor(12, 10, 10)
            },
            new HudTheme
            {
                Name = "OPA", Insignia = "SDX_OPA", InsigniaPlacement = LogoPlacement.Watermark, BrandSubtext = "OUTER PLANETS ALLIANCE", Frame = "opa", BackgroundOpacity = 0.75f,
                Main = new HudColor(225, 225, 228), Dim = new HudColor(95, 95, 100), Accent = new HudColor(255, 45, 40),
                Good = new HudColor(235, 235, 238), Warn = new HudColor(255, 120, 90), Bad = new HudColor(255, 30, 30),
                Text = new HudColor(242, 242, 242), Background = new HudColor(12, 12, 13)
            },
            new HudTheme
            {
                Name = "Corporate", Insignia = "ScriptHud_SDX2Map_CORP_Emblem", InsigniaPlacement = LogoPlacement.Title, BrandSubtext = "CORPORATE SECURITY", Frame = "corporate", BackgroundOpacity = 0.75f,
                Main = new HudColor(195, 212, 235), Dim = new HudColor(70, 92, 125), Accent = new HudColor(255, 215, 60),
                Good = new HudColor(100, 180, 255), Warn = new HudColor(255, 215, 60), Bad = new HudColor(235, 70, 70),
                Text = new HudColor(232, 238, 248), Background = new HudColor(5, 9, 18)
            },
            new HudTheme
            {
                Name = "Tactical", Frame = "tactical", Logo = NoiseArt.Tactical, LogoPlacement = LogoPlacement.Watermark, LogoTint = true, LogoOpacity = 1f, LogoStretch = true, BackgroundOpacity = 0.7f,
                Main = new HudColor(233, 228, 91), Dim = new HudColor(95, 100, 40), Accent = new HudColor(250, 170, 20),
                Good = new HudColor(144, 237, 103), Warn = new HudColor(250, 170, 20), Bad = new HudColor(225, 35, 30),
                Text = new HudColor(240, 238, 200), Background = new HudColor(7, 14, 3)
            },
        };
    }

    public static bool IsPreset(string name)
    {
        foreach (var p in Presets()) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
