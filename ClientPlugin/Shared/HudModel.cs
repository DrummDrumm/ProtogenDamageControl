using System.Collections.Generic;

namespace ProtogenHullView;

/// <summary>Switches: one little toggle per block, from Value as a string of 1 (on, loaded), e (on but empty), r (battery recharge),
/// d (battery discharge), 0 (off) and x (damaged).</summary>
/// Status: one icon of the systems status board (Tag = the icon, Level 0 good, 1 minor damage, 2 major damage, 3 all lost).
public enum ItemKind { Banner, Light, Warning, Dial, Bar, Row, Text, Heading, Separator, Image, Switches, Status }

/// <summary>One readout on a panel. Which fields are used depends on Kind.</summary>
public sealed class HudItem
{
    public ItemKind Kind;
    public string Label = "";
    public string Value = "";
    public string Sub = "";
    /// <summary>Fill level 0-100, or -1 for unknown.</summary>
    public double Pct = -1;
    public int Level;
    public bool On;
    /// <summary>High values are bad (loads, heat).</summary>
    public bool Inverse;
    /// <summary>Overrides the theme's colour for this item.</summary>
    public HudColor? Color;
    /// <summary>Image file name (Kind = Image), from the Images folder.</summary>
    public string Image = "";
    /// <summary>Image height in panel units (Kind = Image).</summary>
    public float Height = 40;
    /// <summary>Panels with FreeHeight: the item's centre as 0..1 of the panel body. Text items use Height as their size.</summary>
    public float X = 0.5f, Y = 0.5f;
    /// <summary>What the item is, for editors ("title", "sub", "logo", "insignia" on the brand panel).</summary>
    public string Tag = "";
}

/// <summary>One box on the HUD (or one LCD script).</summary>
public sealed class HudPanel
{
    /// <summary>Lower-case "feed.panel", e.g. "rsm.tanks". Used for layout and LCD script ids.</summary>
    public string Key = "";
    public string FeedId = "";
    public string PanelId = "";
    public string Title = "";
    /// <summary>Small text on the right of the title bar.</summary>
    public string Right = "";
    public readonly List<HudItem> Items = new List<HudItem>();
    /// <summary>Set when the feed hasn't changed within its time-to-live.</summary>
    public bool Stale;
    /// <summary>When above 0 the panel is this tall (panel units) and each item sits at its own X, Y instead of in a column.</summary>
    public float FreeHeight;
    /// <summary>Leave out the title bar (FreeHeight panels only).</summary>
    public bool NoTitleBar;
    /// <summary>A hull panel: the ship's silhouette with its damage below the title bar, then the items.</summary>
    public HullView Hull;
    /// <summary>Ship only: just the hull picture, with no panel, title, frame or background round it.</summary>
    public bool Bare;
    /// <summary>A small line at the panel's foot (the ship's class on the brand and hull panels). Blank = none.</summary>
    public string Footnote = "";
}

/// <summary>Everything one script sent.</summary>
public sealed class FeedData
{
    /// <summary>The script's abbreviation from the header, e.g. RSM or NAV.</summary>
    public string Id = "";
    /// <summary>The script's full name (N| line), e.g. Reedit Ship Management. Optional.</summary>
    public string Name = "";
    /// <summary>Seconds without a change before the feed counts as lost; 0 = never.</summary>
    public double Ttl;
    /// <summary>The block the script runs in (O| line), 0 if not sent. Not used by Damage Control.</summary>
    public long Source;
    /// <summary>The whole O| line split on '|' (the star map adds its screen and view after the id).</summary>
    public string[] SourceArgs = new string[0];
    public readonly List<HudPanel> Panels = new List<HudPanel>();
    /// <summary>Feed lines made locally for this feed, null if none.</summary>
    public string LocalBody;
}
