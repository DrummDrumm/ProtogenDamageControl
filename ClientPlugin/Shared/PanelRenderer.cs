using System;
using System.Collections.Generic;

namespace ProtogenHullView;

public enum TextAlign { Left, Center, Right }
/// <summary>RightTriangle has its right angle bottom left (the game's "RightTriangle" sprite).</summary>
public enum HudShape { Circle, Ring, Triangle, RightTriangle }

/// <summary>Drawing surface in pixels. The HUD, LCD scripts and the editor app each implement it.</summary>
public interface ICanvas
{
    /// <summary>Filled rectangle; x,y = top-left; rotation (radians) is around the centre.</summary>
    void Rect(float x, float y, float w, float h, HudColor color, float rotation = 0);
    void Shape(HudShape shape, float x, float y, float w, float h, HudColor color, float rotation = 0);
    /// <summary>Draws an image from the Images folder. Returns false when it isn't available.</summary>
    bool Image(string file, float x, float y, float w, float h, HudColor color);
    /// <summary>Width / height of an image, or 1 when unknown.</summary>
    float ImageAspect(string file);
    /// <summary>Text with its top at y; px = line height in pixels.</summary>
    void Text(string text, float x, float y, float px, HudColor color, TextAlign align, bool mono);
    float TextWidth(string text, float px, bool mono);
}

/// <summary>A canvas that can clip (the HUD: LCD screens and the editor clip by themselves).</summary>
public interface IClipCanvas
{
    /// <summary>Only draw inside this rectangle until the matching PopClip.</summary>
    void PushClip(float x, float y, float w, float h);
    void PopClip();
}

/// <summary>Lays out and draws panels. All sizes are in panel units; K converts units to pixels.</summary>
public sealed class PanelRenderer
{
    public const float Width = 260f;
    /// <summary>This panel's width in units (its layout's width; Width unless resized). Set before Measure / Draw.</summary>
    public float PW = Width;
    public const float Pad = 8f, TitleH = 24f;
    /// <summary>The map panel's map side, in panel units.</summary>
    public const float MapSide = Width - 2 * Pad;

    public HudTheme Theme;
    /// <summary>Pixels per panel unit.</summary>
    public float K = 1f;
    /// <summary>Draw the background (false = see-through, like a HUD LCD).</summary>
    public bool Background = true;
    /// <summary>How solid the panel's own backing is, 0 to 1 (1 = as the theme has it). Its dark boxes (the plate behind
    /// the readouts, the box behind the title) follow it less steeply, and go at 0. For a host that has its own backing
    /// setting (a Virtual Displays screen).</summary>
    public float Solid = 1f;
    private float Dark => Solid <= 0.005f ? 0f : Solid >= 0.995f ? 1f : 0.25f + 0.75f * Solid;
    /// <summary>Draw square panels whatever the theme's shape (LCD screens).</summary>
    public bool Squared;
    private PanelShape sil = PanelShape.Square;
    private bool shaped;
    private float ph;

    private ICanvas c;
    private float ox, oy, alpha = 1f;

    /// <summary>After drawing a FreeHeight panel: where each item went, in pixels (for editors that let you drag them).</summary>
    public readonly List<(HudItem Item, float X, float Y, float W, float H)> Placed = new List<(HudItem, float, float, float, float)>();

    public PanelRenderer(HudTheme theme) { Theme = theme; }

    // ------------------------------------------------------------------ layout

    /// <summary>Panel height in units.</summary>
    public float Measure(HudPanel p)
    {
        if (p.FreeHeight > 0) return p.FreeHeight;
        if (p.Bare && p.Hull != null) return HullRenderer.Height(p.Hull, MapSide);
        return MeasureBody(p) + (UnnCard(Theme) ? UnnFoot : 0) + (string.IsNullOrEmpty(p.Footnote) ? 0 : FootH);
    }

    private float MeasureBody(HudPanel p)
    {
        float h = TitleH + 4 + TopBody(p);
        int i = 0;
        while (i < p.Items.Count)
        {
            var it = p.Items[i];
            if (it.Kind == ItemKind.Status) { h += StatusH; i += Group(p.Items, i); continue; }
            if (it.Kind == ItemKind.Light || it.Kind == ItemKind.Dial)
            {
                int n = Group(p.Items, i);
                int perRow = it.Kind == ItemKind.Light ? 3 : 4;
                int rows = (n + perRow - 1) / perRow;
                h += rows * (it.Kind == ItemKind.Light ? 20 : DialSize(Math.Min(n, perRow)) + 18);
                i += n;
                continue;
            }
            h += ItemHeight(it);
            i++;
        }
        return h + Pad - 2;
    }

    /// <summary>Room for a hull panel's silhouette (with space above it for the nose marks), 0 for other panels.</summary>
    private static float HullBody(HudPanel p) => p.Hull == null ? 0 : 10 + HullRenderer.Height(p.Hull, MapSide);

    /// <summary>Room above the lines: the hull picture.</summary>
    private static float TopBody(HudPanel p) => HullBody(p);

    private static float ItemHeight(HudItem it)
    {
        switch (it.Kind)
        {
            case ItemKind.Banner: return 34;
            case ItemKind.Warning: return 25;
            case ItemKind.Bar: return 27;
            case ItemKind.Row: return 17;
            case ItemKind.Text: return 17;
            case ItemKind.Heading: return 20;
            case ItemKind.Separator: return 9;
            case ItemKind.Image: return it.Height + 6;
        }
        return 17;
    }

    private static int Group(List<HudItem> items, int start)
    {
        int n = 0;
        while (start + n < items.Count && items[start + n].Kind == items[start].Kind) n++;
        return n;
    }

    private float DialSize(int n) => Math.Min(62f, (PW - 2 * Pad - (n - 1) * 10f) / n);

    // ------------------------------------------------------------------ drawing

    /// <summary>Draws a panel with its top-left corner at (x, y) pixels. Returns its height in pixels.</summary>
    public float Draw(ICanvas canvas, HudPanel p, float x, float y)
    {
        c = canvas; ox = x; oy = y;
        drawKey = p.Key;
        var t = Theme;
        float h = Measure(p);
        alpha = t.Opacity;
        if (p.Bare && p.Hull != null)
        {
            // ship only: the picture and nothing else
            Placed.Clear();
            if (p.Stale) alpha *= 0.45f;
            HullRenderer.Bare = true;
            try { HullRenderer.Draw(c, p.Hull, t, ox + Pad * K, oy, MapSide * K, K, alpha); }
            finally { HullRenderer.Bare = false; }
            alpha = t.Opacity;
            return h * K;
        }
        bool info = t.Style == HudStyle.Infographic;
        bool bar = !(p.FreeHeight > 0 && p.NoTitleBar);
        float top = bar ? TitleH : 0;
        Placed.Clear();

        // background, backdrop, logo watermark
        bool outline = t.Outline;
        sil = Squared || !outline ? PanelShape.Square : PanelShape.Of(t, PW, h);
        shaped = !sil.IsSquare; ph = h;
        if (Background && Solid > 0.005f) { if (outline) Fill(0, h, t.Background.WithAlpha(t.BackgroundOpacity * Math.Min(1f, Solid))); else Shadow(top, h); }
        framed = outline && info && t.Backdrop && t.Frame.Length > 0;
        unn = UnnCard(t);
        // the backgrounds: one behind the ship's pictures, one behind the readouts (a slim strip keeps the theme's own)
        if (outline && info && t.Backdrop) Backdrop(h, false);
        if (bar && h - top > 40)
        {
            float foot0 = string.IsNullOrEmpty(p.Footnote) ? 0 : FootH;
            float split = p.Hull != null && p.FreeHeight <= 0 ? Math.Min(h, TitleH + 4 + foot0 + HullBody(p) + 3) : top;
            string hb = HullRenderer.Pattern, ib = HullRenderer.InfoPattern;
            float hs = HullRenderer.PatternStrength, ist = HullRenderer.InfoPatternStrength;
            if (hb == ib && (hb == "theme" || Math.Abs(hs - ist) < 0.005f)) Region(hb, hs, top, h, outline && info);      // one piece, no seam
            else { Region(hb, hs, top, split, outline && info); Region(ib, ist, split, h, outline && info); }
            // a dark plate over the readouts' background, so the text stands clear of it
            if (Background && Dark > 0 && ib != "none" && h - split > 12)
            {
                float inX = shaped ? Pad : 2, inB = shaped ? Pad + 2 : 2;
                R(inX, split, PW - 2 * inX, h - split - inB, t.Background.WithAlpha(InfoPlate * Dark));
            }
        }
        else if (outline && info && t.Backdrop) GridLines(h, Math.Min(1, 0.10f * t.BackdropStrength), TitleH, h);
        if (!outline) { }
        else if (!info) { if (shaped) Path(sil.Outline(PW, h), 1f, t.Dim.WithAlpha(0.6f), true); else Frame(0, 0, PW, h, 1f, t.Dim.WithAlpha(0.6f)); }
        foreach (var (img, at) in Marks(t, PW / Math.Max(1, h - top)))
            if (at == LogoPlacement.Watermark)
            {
                // fit inside the panel body whatever the image's shape; your ship's wireframe is thin line art, so it's
                // drawn bigger and stronger than a logo
                bool ship = ShipSchematic.IsPicture(img);
                if (t.LogoStretch && img == t.Logo)
                {
                    // a theme's noise picture is its background: Region draws it (a slim strip here)
                    if (bar && h - top > 40) continue;
                    var col = (t.LogoTint ? t.Main : HudColor.White).WithAlpha(alpha * t.LogoOpacity * 0.5f);
                    c.Image(img, ox, oy + top * K, PW * K, (h - top) * K, col);
                    continue;
                }
                float fill = ship ? 0.94f : 0.8f;
                float s = Math.Min(PW * fill / Math.Max(0.2f, c.ImageAspect(img)), (h - top) * fill) * Math.Min(1.5f, ship ? 1 : t.LogoSize);
                Img(img, (PW - s * c.ImageAspect(img)) / 2, top + (h - top - s) / 2, s, t.LogoOpacity * (ship ? 0.42f : 0.18f));
            }

        FreeMarks(h, false);

        // title bar
        if (bar) TitleBar(p, info);

        // the ship class footnote sits at the top left, under the title (the brand text), clear of the corner logos, the
        // UNN plate and the frames at the foot; the body moves down to make room for it
        bool foot = !string.IsNullOrEmpty(p.Footnote);
        float footShift = foot && bar ? FootH : 0;
        float oy0 = oy;
        if (footShift > 0 && p.FreeHeight <= 0) oy += footShift * K;

        // items
        if (p.Stale) alpha *= 0.45f;
        if (p.FreeHeight > 0 && p.Items.Count > 0 && p.Items[0].Kind == ItemKind.Status) StatusRow(p.Items, 0, p.Items.Count, top + (h - top - StatusH) / 2 + 1);
        else if (p.FreeHeight > 0) FreeItems(p, top + footShift, h);
        else
        {
            if (p.Hull != null) HullRenderer.Draw(c, p.Hull, t, ox + Pad * K, oy + (TitleH + 4 + 10) * K, MapSide * K, K, alpha);
            Column(p);
        }
        oy = oy0;
        alpha = t.Opacity;
        if (foot) Footnote(p, top, h, bar);

        float cx = PW - Pad;
        foreach (var (img, at) in Marks(t))
            if (at == LogoPlacement.Corner)
            {
                float s = 22 * t.LogoSize;
                float w = s * c.ImageAspect(img);
                if (w > 110) { s *= 110 / w; w = 110; }
                if (Img(img, cx - w, h - Pad - s + 2, s, t.LogoOpacity)) cx -= w + 4;
            }
        if (!outline) { }
        else if (unn) UnnFrame(h);
        else if (info && t.Backdrop && shaped) ShapeEdges(h);
        else if (info && t.Backdrop && !(framed && FrameEdges(h))) Brackets(h);
        FreeMarks(h, true);
        return h * K;
    }

    /// <summary>Free placement: the logo and the insignia at their own spots on the panel (centre X, Y as 0..1), kept
    /// inside it; front = the ones drawn over the panel's contents, else the ones behind them.</summary>
    private void FreeMarks(float h, bool front)
    {
        var t = Theme;
        void One(string img, float fx, float fy, bool inFront, float size = 1)
        {
            if (inFront != front) return;
            img = ShipSchematic.Resolve(img, PW / Math.Max(1, h));
            float asp = Math.Max(0.1f, c.ImageAspect(img));
            float s = Math.Min(30 * t.LogoSize * size, h * 0.95f);
            if (s * asp > PW * 0.95f) s = PW * 0.95f / asp;
            float w = s * asp;
            float x = Math.Max(0, Math.Min(PW - w, fx * PW - w / 2)), y = Math.Max(0, Math.Min(h - s, fy * h - s / 2));
            Img(img, x, y, s, t.LogoOpacity);
        }
        if (LogoHere(t) && t.LogoPlacement == LogoPlacement.Free) One(t.Logo, t.LogoX, t.LogoY, t.LogoFront);
        if (InsigniaHere(t) && t.InsigniaPlacement == LogoPlacement.Free) One(t.Insignia, t.InsigniaX, t.InsigniaY, t.InsigniaFront);
        // added copies of the logo / insignia follow its panel list; other added pictures go on every panel
        foreach (var m in t.Marks)
        {
            if (m.Image.Length == 0) continue;
            if (m.Image == t.Logo && !HudTheme.ShowsOn(t.LogoPanels, drawKey)) continue;
            if (m.Image == t.Insignia && m.Image != t.Logo && !HudTheme.ShowsOn(t.InsigniaPanels, drawKey)) continue;
            One(m.Image, m.X, m.Y, m.Front, m.Size);
        }
    }

    /// <summary>
    /// The ship class footnote: small and dim at the top left, just under the title bar (or under the brand text when a free
    /// brand panel has no title bar), inside the panel's cut corner and left of the UNN title plate's tail.
    /// </summary>
    private void Footnote(HudPanel p, float top, float h, bool bar)
    {
        var t = Theme;
        float fy = top + 1, fx = Pad;
        if (!bar)
        {
            // a free brand panel without a title bar: under its brand text, lined up with it
            foreach (var pl in Placed)
                if (pl.Item.Tag == "title")
                {
                    fx = (pl.X - ox) / K;
                    fy = (pl.Y + pl.H - oy) / K + 1;
                    break;
                }
            fy = Math.Max(1, Math.Min(h - FootH - 1, fy));
        }
        if (shaped) fx = Math.Max(fx, Pad + sil.Left(fy, h)) ;
        float room = Math.Max(30, PW * 0.5f - fx);
        string text = Fit(p.Footnote, 8.5f, room, false);
        T(text, fx, fy, 8.5f, t.Dim, TextAlign.Left, false);
        R(fx, fy + FootH - 1.5f, Math.Min(room, TW(text, 8.5f, false)), 0.6f, t.Dim.WithAlpha(0.35f));
    }

    private void TitleBar(HudPanel p, bool info)
    {
        var t = Theme;
        float tx = Pad;
        foreach (var (img, at) in Marks(t))
            if (at == LogoPlacement.Title)
            {
                float s = 16 * Math.Min(1.4f, t.LogoSize);
                float w = s * c.ImageAspect(img);
                if (w > 90) { s *= 90 / w; w = 90; }
                if (Img(img, tx, (TitleH - s) / 2 + 1, s, t.LogoOpacity)) tx += w + 5;
            }
        string title = t.UppercaseTitles ? p.Title.ToUpperInvariant() : p.Title;
        string right = p.Stale ? "SIGNAL LOST" : p.Right;
        // the corporate frame has a "+" at the right end of its title bar: keep the right-hand text clear of it
        float rightX = PW - Pad - (info && framed && t.Frame == "corporate" ? 12 : 0);
        float rightW = right.Length > 0 ? TW(right, 10, false) + 6 + (PW - Pad - rightX) : 0;
        string shown = Fit(title, 13, PW - tx - Pad - rightW, false);
        if (!t.Outline)
        {
            // no outline: a small dark box behind the title text (and the right-hand text) so it reads over the world
            var box = t.Background.WithAlpha(Math.Max(0.45f, t.BackgroundOpacity) * Dark);
            float tw = TW(shown, 13, false);
            if (tw > 0) { R(tx - 4, 3, tw + 8, TitleH - 7, box); R(tx - 4, TitleH - 4, Math.Min(tw + 8, 42), 1.5f, t.Main); }
            if (right.Length > 0) { float rw = TW(right, 10, false); R(rightX - rw - 4, 5, rw + 8, TitleH - 10, box); }
        }
        else if (!info) Fill(0, TitleH - 3, t.Main.WithAlpha(0.22f));
        T(shown, tx, 5, 13, info ? t.Main : t.Text, TextAlign.Left, false);
        if (right.Length > 0) T(right, rightX, 7, 10, p.Stale ? t.Warn : t.Accent, TextAlign.Right, false);
        if (!t.Outline) { }
        else if (unn) UnnTitle();
        else if (info && !(framed && TitlePiece()))
        {
            R(Pad, TitleH - 3, PW - 2 * Pad, 1, t.Dim);
            R(Pad, TitleH - 4, 42, 2.5f, t.Main);
            R(Pad + 45, TitleH - 4, 4, 2.5f, t.Accent);
        }
    }

    private void Column(HudPanel p)
    {
        float cy = TitleH + 4 + TopBody(p);
        int i = 0;
        while (i < p.Items.Count)
        {
            var it = p.Items[i];
            if (it.Kind == ItemKind.Status) { int m = Group(p.Items, i); StatusRow(p.Items, i, m, cy); cy += StatusH; i += m; continue; }
            if (it.Kind == ItemKind.Light || it.Kind == ItemKind.Dial)
            {
                int n = Group(p.Items, i);
                int perRow = it.Kind == ItemKind.Light ? 3 : 4;
                for (int r = 0; r < n; r += perRow)
                {
                    int m = Math.Min(perRow, n - r);
                    if (it.Kind == ItemKind.Light) { Lights(p.Items, i + r, m, cy); cy += 20; }
                    else { Dials(p.Items, i + r, m, cy); cy += DialSize(m) + 18; }
                }
                i += n;
                continue;
            }
            Item(it, cy);
            cy += ItemHeight(it);
            i++;
        }
    }

    /// <summary>Each item centred on its own X, Y within the body (from top to h), kept inside the panel.</summary>
    private void FreeItems(HudPanel p, float top, float h)
    {
        var t = Theme;
        float bodyH = h - top;
        foreach (var it in p.Items)
        {
            float cx = it.X * PW, cy = top + it.Y * bodyH;
            float w, ih;
            if (it.Kind == ItemKind.Image)
            {
                ih = Math.Min(it.Height, bodyH - 4);
                w = ih * c.ImageAspect(it.Image);
                if (w > PW - 2 * Pad) { ih *= (PW - 2 * Pad) / w; w = PW - 2 * Pad; }
            }
            else
            {
                ih = it.Height;
                w = Math.Min(TW(it.Label, ih, false), PW - 2 * Pad);
            }
            float x = Math.Max(Pad / 2, Math.Min(PW - Pad / 2 - w, cx - w / 2));
            float y = Math.Max(top + 1, Math.Min(h - 1 - ih, cy - ih / 2));
            if (it.Kind == ItemKind.Image)
            {
                if (!Img(it.Image, x, y, ih, 1f, it.Color))
                    T(Fit("[image " + it.Image + "]", 10, PW - 2 * Pad, false), x, y, 10, t.Dim, TextAlign.Left, false);
            }
            else
            {
                var col = it.Color ?? (it.Level < 0 ? t.Dim : it.Level > 0 ? t.Accent : t.Text);
                T(Fit(it.Label, ih, PW - 2 * Pad, false), x + w / 2, y, ih, col, TextAlign.Center, false);
            }
            Placed.Add((it, ox + x * K, oy + y * K, w * K, ih * K));
        }
    }

    private void Item(HudItem it, float y)
    {
        var t = Theme;
        float w = PW - 2 * Pad;
        switch (it.Kind)
        {
            case ItemKind.Banner:
            {
                var col = it.Color ?? t.Main;
                if (t.Style == HudStyle.Infographic)
                {
                    Frame(Pad, y + 2, w, 28, 1f, col.WithAlpha(0.8f));
                    R(Pad, y + 2, 6, 2, t.Accent); R(Pad + w - 6, y + 28, 6, 2, t.Accent);
                    R(Pad + 1, y + 3, w - 2, 26, col.WithAlpha(0.12f));
                }
                else R(Pad, y + 2, w, 28, col.WithAlpha(0.35f));
                if (it.Label.Length > 0) T(it.Label, Pad + 6, y + 4, 8, t.Dim, TextAlign.Left, false);
                T(Fit(it.Value, 15, w - 16, false), Pad + w / 2, y + 9, 15, t.Style == HudStyle.Infographic ? col : t.Text, TextAlign.Center, false);
                break;
            }
            case ItemKind.Warning:
            {
                var col = it.Color ?? t.WarningColor(it.Level);
                if (t.Style == HudStyle.Infographic)
                {
                    R(Pad, y + 1, 3, 20, col);
                    Frame(Pad + 5, y + 1, w - 5, 20, 1f, col.WithAlpha(0.55f));
                    R(Pad + 6, y + 2, w - 7, 18, col.WithAlpha(0.10f));
                }
                else R(Pad, y + 1, w, 20, col.WithAlpha(0.32f));
                T(Fit(it.Label, 11, w - 16, false), Pad + 11, y + 5, 11, t.Style == HudStyle.Infographic ? col : t.Text, TextAlign.Left, false);
                break;
            }
            case ItemKind.Bar:
            {
                var col = it.Color ?? t.LevelColor(it.Pct, it.Inverse);
                float vw = TW(it.Value, 11, true);
                string label = it.Sub.Length > 0 ? it.Label + "  " : it.Label;
                float lw = Math.Max(20, w - vw - 8);
                string fitted = Fit(label, 11, lw, false);
                T(fitted, Pad, y + 1, 11, t.Text, TextAlign.Left, false);
                if (it.Sub.Length > 0 && fitted == label)
                    T(Fit(it.Sub, 9, lw - TW(label, 11, false), false), Pad + TW(label, 11, false), y + 3, 9, t.Dim, TextAlign.Left, false);
                T(it.Value, Pad + w, y + 1, 11, col, TextAlign.Right, true);
                Strip(Pad, y + 16, w, 6, it.Pct, col);
                break;
            }
            case ItemKind.Row:
            {
                float vw = TW(it.Value, 11, true);
                T(Fit(it.Label, 11, w - vw - 8, false), Pad, y + 1, 11, t.Dim, TextAlign.Left, false);
                T(Fit(it.Value, 11, w - 30, true), Pad + w, y + 1, 11, it.Color ?? t.Text, TextAlign.Right, true);
                break;
            }
            case ItemKind.Text:
            {
                var col = it.Color ?? (it.Level < 0 ? t.Dim : it.Level > 0 ? t.Accent : t.Text);
                T(Fit(it.Label, 11, w, false), Pad, y + 1, 11, col, TextAlign.Left, false);
                break;
            }
            case ItemKind.Heading:
            {
                var col = it.Color ?? t.Main;
                string s = it.Label.ToUpperInvariant();
                float sw = TW(s, 10, false);
                T(Fit(s, 10, w, false), Pad, y + 5, 10, col, TextAlign.Left, false);
                if (sw + 6 < w) R(Pad + sw + 6, y + 11, w - sw - 6, 1, t.Dim);
                break;
            }
            case ItemKind.Separator:
                if (!(framed && Piece("Divider", Pad, y + 1.5f, w, 6)))
                    R(Pad, y + 4, w, 1, t.Dim.WithAlpha(0.7f));
                break;
            case ItemKind.Image:
            {
                float ih = it.Height, iw = ih * c.ImageAspect(it.Image);
                if (iw > w) { ih *= w / iw; iw = w; }   // wide images (MCRN lettering) shrink to fit
                if (!Img(it.Image, Pad + (w - iw) / 2, y + 3 + (it.Height - ih) / 2, ih, 1f, it.Color))
                    T(Fit("[image " + it.Image + "]", 10, w, false), Pad, y + 3, 10, t.Dim, TextAlign.Left, false);
                break;
            }
        }
    }

    /// <summary>How the status board is drawn: "icons" (your blocks' own game icons), "lines" (line art), "badges"
    /// (solid tiles), "rings" (a ring showing how much still works, with a count) or "slim" (one text-high row).</summary>
    public static string StatusStyle = "badges";
    public static readonly string[] StatusStyles = { "icons", "lines", "badges", "rings", "slim" };

    /// <summary>Height of the status board's row, panel units.</summary>
    public static float StatusH
    {
        get
        {
            switch (StatusStyle)
            {
                case "slim": return 16f;
                case "rings": return 37f;
                case "icons": return 39f;
                case "lines": return 31f;
                default: return 33f;
            }
        }
    }

    /// <summary>The status board's colours, the same in every theme so they read at a glance: good, minor damage, major
    /// damage or lost function, all lost.</summary>
    public static readonly HudColor[] StatusColors =
        { new HudColor(70, 220, 110), new HudColor(255, 180, 40), new HudColor(255, 60, 50), new HudColor(120, 126, 134) };

    /// <summary>A picture in panel units, tinted; false when it isn't available.</summary>
    private bool Pic(string file, float x, float y, float w, float h, HudColor col, float a = 1f) =>
        !string.IsNullOrEmpty(file) && c.Image(file, ox + x * K, oy + y * K, w * K, h * K, col.WithAlpha(alpha * a));

    /// <summary>The status board: one system per slot across the panel, in the chosen style. The icons are sprites in
    /// Images\Status (fill_x, line_x, badge, ring_01..12); a system with none left working is struck through.</summary>
    private void StatusRow(List<HudItem> items, int start, int n, float y)
    {
        float slot = (PW - 2 * Pad) / Math.Max(1, n);
        string style = StatusStyle;
        var dark = Theme.Background;
        for (int j = 0; j < n; j++)
        {
            var it = items[start + j];
            int level = Math.Max(0, Math.Min(3, it.Level));
            var col = StatusColors[level];
            bool lost = level == 3;
            float x0 = Pad + j * slot, cx = x0 + slot / 2;
            string fill = "Status/fill_" + it.Tag;
            switch (style)
            {
                case "slim":
                {
                    float w = slot - 2;
                    R(x0 + 1, y + 1, w, 12, col.WithAlpha(0.16f));
                    R(x0 + 1, y + 1, 1.5f, 12, col);
                    Pic(fill, x0 + 4.5f, y + 2.5f, 9, 9, col);
                    T(Fit(it.Sub, 6.4f, w - 15, false), x0 + 15.5f, y + 3.4f, 6.4f, col, TextAlign.Left, false);
                    if (lost) R(x0 + 3.5f, y + 6.6f, w - 4, 0.8f, col);
                    break;
                }
                case "rings":
                {
                    float d = 24, ix = cx - d / 2, iy = y + 1;
                    int step = (int)Math.Round(Math.Max(0, Math.Min(100, it.Pct)) / 100.0 * 12);
                    if (step == 0 && it.Pct > 0) step = 1;
                    if (step == 12 && it.Pct < 99.95) step = 11;
                    Pic("Status/ring_12", ix, iy, d, d, col, 0.25f);
                    if (step > 0) Pic("Status/ring_" + step.ToString("00"), ix, iy, d, d, col);
                    Pic(fill, cx - 6, iy + 6, 12, 12, col);
                    T(Fit(it.Sub + " " + it.Value, 6.2f, slot - 1, false), cx, iy + d + 2.5f, 6.2f, col, TextAlign.Center, false);
                    break;
                }
                case "icons":
                {
                    float tw = Math.Min(28, slot - 4), th = 24;
                    R(cx - tw / 2, y + 1, tw, th, col.WithAlpha(0.13f));
                    // the picture of the ship's own block of that kind, as the build menu shows it; the drawn icon when there is none
                    if (!Pic(it.Image, cx - 11, y + 2, 22, 22, col)) Pic(fill, cx - 9, y + 4, 18, 18, col);
                    R(cx - tw / 2, y + 2 + th, tw, 1.6f, col);
                    if (lost) R(cx - tw / 2 - 1, y + 1 + th / 2 - 0.7f, tw + 2, 1.4f, col, 0.7f);
                    T(Fit(it.Label, 6.6f, slot - 1, false), cx, y + 30f, 6.6f, col, TextAlign.Center, false);
                    break;
                }
                case "lines":
                    Pic("Status/line_" + it.Tag, cx - 9, y + 1, 18, 18, col);
                    if (lost) R(cx - 11, y + 9.4f, 22, 1.2f, col, 0.7f);
                    T(Fit(it.Label, 6.6f, slot - 1, false), cx, y + 21.5f, 6.6f, col, TextAlign.Center, false);
                    break;
                default:   // badges
                    Pic("Status/badge", cx - 11, y + 1, 22, 20, col);
                    Pic(fill, cx - 7, y + 4, 14, 14, dark);
                    if (lost) R(cx - 12, y + 10.2f, 24, 1.6f, dark, 0.7f);
                    T(Fit(it.Label, 6.6f, slot - 1, false), cx, y + 23.5f, 6.6f, col, TextAlign.Center, false);
                    break;
            }
        }
    }

    private void Lights(List<HudItem> items, int start, int n, float y)
    {
        var t = Theme;
        float slot = (PW - 2 * Pad) / 3f;
        for (int j = 0; j < n; j++)
        {
            var it = items[start + j];
            float x = Pad + j * slot;
            var on = it.Color ?? (it.Level >= 2 ? t.Bad : it.Level == 1 ? t.Warn : t.Good);
            if (Theme.Style == HudStyle.Infographic)
            {
                S(HudShape.Ring, x, y + 3, 12, 12, it.On ? on : t.Dim);
                if (it.On) S(HudShape.Circle, x + 3, y + 6, 6, 6, on);
            }
            else S(HudShape.Circle, x, y + 3, 12, 12, it.On ? on : t.Dim.WithAlpha(0.5f));
            T(Fit(it.Label, 10, slot - 20, false), x + 17, y + 3, 10, it.On ? t.Text : t.Dim, TextAlign.Left, false);
        }
    }

    private void Dials(List<HudItem> items, int start, int n, float y)
    {
        var t = Theme;
        float d = DialSize(n);
        float total = n * d + (n - 1) * 10;
        float x0 = (PW - total) / 2;
        for (int j = 0; j < n; j++)
        {
            var it = items[start + j];
            float cx = x0 + j * (d + 10) + d / 2, cyy = y + 2 + d / 2;
            var col = it.Color ?? t.LevelColor(it.Pct, it.Inverse);
            Ring(cx, cyy, d / 2 - 2, Math.Max(2.5f, d / 12), it.Pct, col);
            string v = it.Pct < 0 ? "-" : Math.Round(it.Pct).ToString(System.Globalization.CultureInfo.InvariantCulture);
            T(v, cx, cyy - 7, 13, t.Text, TextAlign.Center, true);
            T("%", cx, cyy + 5, 7, t.Dim, TextAlign.Center, false);
            T(Fit(it.Label.ToUpperInvariant(), 9, d + 8, false), cx, y + d + 4, 9, t.Dim, TextAlign.Center, false);
        }
    }

    /// <summary>A 300° ring of segments, filled clockwise from the lower left.</summary>
    private void Ring(float cx, float cy, float r, float th, double pct, HudColor col)
    {
        var t = Theme;
        bool info = t.Style == HudStyle.Infographic;
        int n = info ? 24 : 48;
        float a0 = (float)(Math.PI * 2 / 3), span = (float)(Math.PI * 5 / 3);
        int filled = pct < 0 ? 0 : (int)Math.Round(Math.Min(100, pct) / 100 * n);
        float seg = span * r / n * (info ? 0.72f : 1.05f);
        for (int i = 0; i < n; i++)
        {
            float a = a0 + span * (i + 0.5f) / n;
            float px = cx + r * (float)Math.Cos(a), py = cy + r * (float)Math.Sin(a);
            HudColor sc = i < filled ? (info && i == filled - 1 ? t.Accent : col) : t.Dim.WithAlpha(info ? 0.45f : 0.3f);
            R(px - seg / 2, py - th / 2, seg, th, sc, a + (float)Math.PI / 2);
        }
        if (info)
        {
            // inner tick ring
            for (int i = 0; i <= 10; i++)
            {
                float a = a0 + span * i / 10;
                float rr = r - th - 3;
                R(cx + rr * (float)Math.Cos(a) - 1.5f, cy + rr * (float)Math.Sin(a) - 0.5f, 3, 1, t.Dim, a);
            }
        }
    }

    private void Strip(float x, float y, float w, float h, double pct, HudColor col)
    {
        var t = Theme;
        if (t.Style == HudStyle.Infographic)
        {
            int n = 25;
            float g = 1.5f, sw = (w - (n - 1) * g) / n;
            int filled = pct < 0 ? 0 : (int)Math.Round(Math.Min(100, pct) / 100 * n);
            for (int i = 0; i < n; i++)
                R(x + i * (sw + g), y, sw, h, i < filled ? (i == filled - 1 ? t.Accent : col) : t.Dim.WithAlpha(0.35f));
        }
        else
        {
            R(x, y, w, h, t.Dim.WithAlpha(0.35f));
            if (pct > 0) R(x, y, w * (float)Math.Min(100, pct) / 100, h, col);
        }
    }

    private void Backdrop(float h, bool grid)
    {
        var t = Theme;
        // notch on the right edge (a framed theme draws its own tab there)
        if (unn) return;   // the UNN card's outline has its own step on the right
        if (framed && Piece("Tab", PW - 6, TitleH + 6, 6, 24)) return;
        R(PW - 2, TitleH + 6, 2, Math.Min(30, h - TitleH - 12), t.Main.WithAlpha(Math.Min(1, 0.35f * t.BackdropStrength)));
    }

    /// <summary>How dark the plate over the readouts' background is (the theme's background colour at this strength).</summary>
    public static float InfoPlate = 0.62f;

    /// <summary>One background over the rows y0..y1 of the panel: the theme's own (its grid and noise picture), a theme's
    /// (grid, the noise pictures) or a style's (scan to deck). Nothing for "none".</summary>
    private void Region(string name, float strength, float y0, float y1, bool themed)
    {
        var t = Theme;
        if (y1 - y0 < 12 || name == "none") return;
        float s = Math.Max(0.1f, Math.Min(1f, strength));
        float inX = shaped ? Pad : 2, inB = shaped ? Pad + 2 : 2;
        float yb = Math.Min(y1, ph - inB);
        if (name == "theme")
        {
            if (themed && t.Backdrop) GridLines(ph, Math.Min(1, 0.10f * t.BackdropStrength), y0, y1);
            if (t.LogoStretch && LogoHere(t) && t.LogoPlacement == LogoPlacement.Watermark)
                c.Image(t.Logo, ox, oy + y0 * K, PW * K, (y1 - y0) * K, (t.LogoTint ? t.Main : HudColor.White).WithAlpha(alpha * t.LogoOpacity * 0.5f));
        }
        else if (name == "grid") GridLines(ph, Math.Min(1, 0.17f * s), y0, y1);
        else if (name == "static" || name == "blocks")
            c.Image(name == "static" ? NoiseArt.Tactical : NoiseArt.TacticalAlt, ox, oy + y0 * K, PW * K, (y1 - y0) * K, t.Main.WithAlpha(alpha * Math.Min(1, 0.85f * s)));
        else
            HullRenderer.PanelPattern(c, t, name, s, ox + inX * K, oy + (y0 + 2) * K, (PW - 2 * inX) * K, (yb - y0 - 2) * K, K, alpha, Background);
    }

    /// <summary>The faint 20-unit grid behind a panel's body, between the rows y0 and y1.</summary>
    private void GridLines(float h, float a, float y0, float y1)
    {
        var t = Theme;
        var g = t.Dim.WithAlpha(a);
        // grid lines stop at the panel's cut corners
        for (float gx = 20; gx < PW; gx += 20)
        {
            float yb = Math.Min(y1, h - 2 - (shaped ? Math.Max(0, sil.BL - gx) + Math.Max(0, sil.BR - (PW - gx)) : 0));
            float yt = Math.Max(TitleH, y0);
            if (yb > yt) R(gx, yt, 0.6f, yb - yt, g);
        }
        for (float gy = TitleH + 20; gy < Math.Min(h - 2, y1); gy += 20)
        {
            if (gy < y0) continue;
            float x0 = shaped ? Math.Max(2, sil.Left(gy, h) + 2) : 2, x1 = shaped ? Math.Min(PW - 2, sil.Right(gy, PW, h) - 2) : PW - 2;
            if (x1 > x0) R(x0, gy, x1 - x0, 0.6f, g);
        }
    }

    // ------------------------------------------------------------------ the UNN card (drawn, no sprites)

    private bool unn;
    /// <summary>Room under a UNN card's content for its silver plate.</summary>
    public const float UnnFoot = 22;
    /// <summary>Room for a panel's footnote line.</summary>
    public const float FootH = 12;

    /// <summary>The UNN frame is a drawn card: a glowing outline with cut corners, a step in the right edge, a title
    /// bracket and a silver plate with the UN emblem in the bottom right corner.</summary>
    public static bool UnnCard(HudTheme t) => t != null && t.Outline && t.Style == HudStyle.Infographic && t.Backdrop && t.Frame == "unn";

    /// <summary>The picture on the UNN plate: the UNN emblem from the Images folder if it's there, else the theme's insignia.</summary>
    public const string UnnEmblem = "UNN_Emblem";

    /// <summary>A line from one point to another (panel units), as a turned rectangle.</summary>
    private void Line(float x1, float y1, float x2, float y2, float th, HudColor col)
    {
        float dx = x2 - x1, dy = y2 - y1, len = (float)Math.Sqrt(dx * dx + dy * dy);
        if (len < 0.01f) return;
        R((x1 + x2) / 2 - len / 2, (y1 + y2) / 2 - th / 2, len, th, col, (float)Math.Atan2(dy, dx));
    }

    private void Path(System.Collections.Generic.IList<(float X, float Y)> pts, float th, HudColor col, bool closed)
    {
        for (int i = 0; i + 1 < pts.Count; i++) Line(pts[i].X, pts[i].Y, pts[i + 1].X, pts[i + 1].Y, th, col);
        if (closed && pts.Count > 2) Line(pts[pts.Count - 1].X, pts[pts.Count - 1].Y, pts[0].X, pts[0].Y, th, col);
    }

    /// <summary>A filled rectangle with its top left corner cut at 45 degrees.</summary>
    private void CutRect(float x, float y, float w, float h, float cut, HudColor col)
    {
        R(x + cut, y, w - cut, h, col);
        R(x, y + cut, cut, h - cut, col);
        float d = cut * 1.41421f;
        R(x + cut - d / 2, y + cut - d / 2, d, d, col, (float)(Math.PI / 4));
    }

    private void UnnFrame(float h)
    {
        var t = Theme;
        float s = Math.Min(1, 0.95f * t.BackdropStrength + 0.05f);
        var line = HudColor.Lerp(t.Main, HudColor.White, 0.25f);
        // the Alt (square) look keeps square corners and a flat plate with no step
        bool sq = sil.IsSquare;
        float cc = sq ? 0 : 7, d = 5;
        // the plate: a low, dim grey block in the bottom right (a small tab on top of it in the cut-corner look)
        float bw = 50, bh = 15, tw = sq ? 0 : 18, th = sq ? 0 : 5;
        float bx = PW - bw, by = h - bh, tx = PW - tw, ty = by - th;
        var silver = new HudColor(150, 156, 166); var shine = new HudColor(200, 206, 214);
        float pa = 0.45f * s;
        if (!sq) CutRect(tx, ty, tw, th + 2, 3, silver.WithAlpha(pa));
        if (sq) R(bx, by, bw, bh, silver.WithAlpha(pa)); else CutRect(bx, by, bw, bh, 5, silver.WithAlpha(pa));
        R(bx + (sq ? 3 : 6), by + 1.5f, bw - (sq ? 6 : 9), 0.8f, shine.WithAlpha(0.4f * s));
        float eh = bh - 3;
        var blue = new HudColor(40, 90, 200).WithAlpha(0.8f);
        if (!Img(UnnEmblem, bx + bw * 0.55f - eh * c.ImageAspect(UnnEmblem) / 2, by + 1.5f, eh, 0.75f, blue) && t.Insignia.Length > 0)
            Img(t.Insignia, bx + bw * 0.55f - eh * c.ImageAspect(t.Insignia) / 2, by + 1.5f, eh, 0.75f, blue);

        // the outline, clockwise from the top left, around the plate
        var pts = new System.Collections.Generic.List<(float X, float Y)> { (cc, 0), (PW - cc, 0), (PW, cc) };
        float s1 = TitleH + (h - TitleH - UnnFoot) * 0.22f, s2 = TitleH + (h - TitleH - UnnFoot) * 0.62f;
        if (!sq && s2 + d + 6 < ty && s1 > cc + 4) { pts.Add((PW, s1)); pts.Add((PW - d, s1 + d)); pts.Add((PW - d, s2)); pts.Add((PW, s2 + d)); }
        if (sq) { pts.Add((PW, h)); }
        else { pts.Add((PW, ty)); pts.Add((tx + 3, ty)); pts.Add((tx, ty + 3)); pts.Add((tx, by)); pts.Add((bx + 5, by)); pts.Add((bx, by + 5)); pts.Add((bx, h)); }
        pts.Add((cc, h)); pts.Add((0, h - cc)); pts.Add((0, cc));
        // glow, then the bright core
        Path(pts, 4.5f, t.Main.WithAlpha(0.10f * s), true);
        Path(pts, 2.4f, t.Main.WithAlpha(0.30f * s), true);
        Path(pts, 1.1f, line.WithAlpha(0.95f * s), true);
        // the inner line down the left and along the top
        R(3, cc + 2, 0.7f, h - 2 * cc - 4, t.Main.WithAlpha(0.45f * s));
        R(cc + 2, 3, PW * 0.5f, 0.7f, t.Main.WithAlpha(0.45f * s));
    }

    /// <summary>The UNN title bracket: a line under the title that steps down, then two small squares.</summary>
    private void UnnTitle()
    {
        var t = Theme;
        float y = TitleH - 3, x0 = Pad - 2, x1 = PW * 0.52f;
        var col = t.Main.WithAlpha(0.9f);
        R(x0, 6, 1.4f, y - 6 + 1.4f, col);
        R(x0, y, x1 - x0, 1.4f, col);
        Line(x1, y + 0.7f, x1 + 4, y + 4.7f, 1.4f, col);
        R(x1 + 4, y + 4, 26, 1.4f, col);
        R(x1 + 34, y + 2.5f, 3, 3, t.Accent.WithAlpha(0.9f));
        R(x1 + 40, y + 2.5f, 3, 3, t.Accent.WithAlpha(0.9f));
    }

    // ------------------------------------------------------------------ theme frame art (SDX2 Star Map sprites)

    private bool framed;
    private static readonly string[] FramePrefix = { "", "", "UNN_", "MCRN_", "OPA_", "CORP_" };

    /// <summary>The sprite name of one frame piece for a frame, e.g. "ScriptHud_SDX2Hud_MCRN_Title".</summary>
    public static string FramePiece(string frame, string piece, bool accent = false) =>
        "ScriptHud_SDX2Hud_" + FramePrefix[Math.Max(0, Array.IndexOf(HudTheme.Frames, frame))] + piece + (accent ? "Accent" : "");

    /// <summary>Draws one frame piece in panel units: its line layer in Main, its accent layer in Accent. False when
    /// the sprites aren't there (the caller then draws its plain vector look).</summary>
    private bool Piece(string piece, float x, float y, float w, float h)
    {
        var t = Theme;
        float a = alpha * Math.Min(1, 0.9f * t.BackdropStrength);
        if (!c.Image(FramePiece(t.Frame, piece), ox + x * K, oy + y * K, w * K, h * K, t.Main.WithAlpha(a))) return false;
        c.Image(FramePiece(t.Frame, piece, true), ox + x * K, oy + y * K, w * K, h * K, t.Accent.WithAlpha(a));
        return true;
    }

    /// <summary>Corner pieces and the footer strip. False when the sprites aren't there.</summary>
    private bool FrameEdges(float h)
    {
        float s = Math.Min(20, h / 2);
        if (!Piece("CornerTL", 0, 0, s, s)) return false;
        Piece("CornerTR", PW - s, 0, s, s);
        Piece("CornerBL", 0, h - s, s, s);
        Piece("CornerBR", PW - s, h - s, s, s);
        if (h > TitleH + 30) Piece("Footer", 40, h - 8, PW - 80, 6);
        return true;
    }

    /// <summary>The frame's title trim, squeezed between a shaped panel's top corners. False when the sprites aren't
    /// there or the panel has a title tab (the plain underline suits that better).</summary>
    private bool TitlePiece()
    {
        if (!shaped) return Piece("Title", 0, 0, PW, TitleH);
        if (sil.Drop > 0) return false;
        return Piece("Title", sil.TL, 0, PW - sil.TL - sil.TR, TitleH);
    }

    /// <summary>No outline: a dark shadow behind the panel's contents (under the title), its edges fading out over a
    /// few units so it has no hard border.</summary>
    private void Shadow(float top, float h)
    {
        var t = Theme;
        float a = Math.Max(0.35f, t.BackgroundOpacity) * Math.Min(1f, Solid), y0 = top > 0 ? top + 1 : 0;
        const float e = 2.5f;   // width of each fading ring
        float[] fade = { 0.25f, 0.55f };
        for (int i = 0; i < fade.Length; i++)
        {
            float x0 = i * e, x1 = PW - i * e, ya = y0 + i * e, yb = h - i * e;
            var col = t.Background.WithAlpha(a * fade[i]);
            R(x0, ya, x1 - x0, e, col); R(x0, yb - e, x1 - x0, e, col);
            R(x0, ya + e, e, yb - ya - 2 * e, col); R(x1 - e, ya + e, e, yb - ya - 2 * e, col);
        }
        float m = fade.Length * e;
        if (h - m > y0 + m) R(m, y0 + m, PW - 2 * m, h - y0 - 2 * m, t.Background.WithAlpha(a));
    }

    /// <summary>Fills the panel's shape between two heights (units) without overlaps.</summary>
    private void Fill(float y0, float y1, HudColor col)
    {
        if (!shaped) { R(0, y0, PW, y1 - y0, col); return; }
        sil.Fill(PW, ph, y0, y1, (x, y, w, hh) => R(x, y, w, hh, col), (x, y, s, k) => S(HudShape.RightTriangle, x, y, s, s, col, PanelShape.Rotation(k)));
    }

    /// <summary>A shaped panel's edge: a soft glow and a fine line round the outline, the corner cuts picked out in the
    /// accent colour, and the frame's footer strip.</summary>
    private void ShapeEdges(float h)
    {
        var t = Theme;
        float s = Math.Min(1, 0.9f * t.BackdropStrength);
        var pts = sil.Outline(PW, h);
        Path(pts, 3.4f, t.Main.WithAlpha(0.10f * s), true);
        Path(pts, 1.1f, t.Main.WithAlpha(0.8f * s), true);
        for (int i = 0; i < pts.Count; i++)
        {
            var a = pts[i]; var b = pts[(i + 1) % pts.Count];
            if (Math.Abs(a.X - b.X) > 0.01f && Math.Abs(a.Y - b.Y) > 0.01f) Line(a.X, a.Y, b.X, b.Y, 2.4f, t.Accent.WithAlpha(0.9f * s));
        }
        if (framed && h > TitleH + 30) Piece("Footer", 40, h - 8, PW - 80, 6);
    }

    private void Brackets(float h)
    {
        var col = Theme.Main.WithAlpha(Math.Min(1, 0.85f * Theme.BackdropStrength));
        float L = 12, th = 1.6f;
        R(0, 0, L, th, col); R(0, 0, th, L, col);
        R(PW - L, 0, L, th, col); R(PW - th, 0, th, L, col);
        R(0, h - th, L, th, col); R(0, h - L, th, L, col);
        R(PW - L, h - th, L, th, col); R(PW - th, h - L, th, L, col);
    }

    private void Frame(float x, float y, float w, float h, float th, HudColor col)
    {
        R(x, y, w, th, col); R(x, y + h - th, w, th, col);
        R(x, y, th, h, col); R(x + w - th, y, th, h, col);
    }

    // ------------------------------------------------------------------ unit helpers

    private void R(float x, float y, float w, float h, HudColor col, float rot = 0) =>
        c.Rect(ox + x * K, oy + y * K, w * K, h * K, col.WithAlpha(alpha), rot);

    private void S(HudShape s, float x, float y, float w, float h, HudColor col, float rot = 0) =>
        c.Shape(s, ox + x * K, oy + y * K, w * K, h * K, col.WithAlpha(alpha), rot);

    /// <summary>The theme's logo and insignia with where each goes.</summary>
    /// <param name="aspect">The space's width / height, for the "Ship" logo (wide spaces get the plan, tall ones the top view).</param>
    private System.Collections.Generic.IEnumerable<(string, LogoPlacement)> Marks(HudTheme t, float aspect = 3)
    {
        if (LogoHere(t)) yield return (ShipSchematic.Resolve(t.Logo, aspect), t.LogoPlacement);
        if (InsigniaHere(t)) yield return (ShipSchematic.Resolve(t.Insignia, aspect), t.InsigniaPlacement);
    }

    /// <summary>The panel being drawn (for the logo's / insignia's "which panels" lists).</summary>
    private string drawKey = "";
    private bool LogoHere(HudTheme t) => t.Logo.Length > 0 && t.LogoPlacement != LogoPlacement.None && HudTheme.ShowsOn(t.LogoPanels, drawKey);
    private bool InsigniaHere(HudTheme t) => t.Insignia.Length > 0 && t.InsigniaPlacement != LogoPlacement.None && t.Insignia != t.Logo
        && HudTheme.ShowsOn(t.InsigniaPanels, drawKey);

    private bool Img(string file, float x, float y, float h, float opacity, HudColor? tint = null)
    {
        float w = h * c.ImageAspect(file);
        var col = tint ?? (Theme.LogoTint && (file == Theme.Logo || ShipSchematic.IsShipLogo(Theme.Logo) && ShipSchematic.IsPicture(file)) ? Theme.Main : HudColor.White);
        return c.Image(file, ox + x * K, oy + y * K, w * K, h * K, col.WithAlpha(alpha * opacity));
    }

    private void T(string s, float x, float y, float size, HudColor col, TextAlign align, bool mono)
    {
        if (string.IsNullOrEmpty(s)) return;
        c.Text(s, ox + x * K, oy + y * K, size * K, col.WithAlpha(alpha), align, mono);
    }

    private float TW(string s, float size, bool mono) => string.IsNullOrEmpty(s) ? 0 : c.TextWidth(s, size * K, mono) / K;

    /// <summary>Shortens text with "…" until it fits maxW units.</summary>
    private string Fit(string s, float size, float maxW, bool mono)
    {
        if (string.IsNullOrEmpty(s) || TW(s, size, mono) <= maxW) return s ?? "";
        int lo = 0, hi = s.Length;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (TW(s.Substring(0, mid) + "…", size, mono) <= maxW) lo = mid; else hi = mid - 1;
        }
        return lo <= 0 ? "" : s.Substring(0, lo).TrimEnd() + "…";
    }


}
