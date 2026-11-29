using System;
using System.Collections.Generic;

namespace ProtogenHullView;

/// <summary>Lays the panels out on the second screen: as large as they all fit, side by side or stacked, whichever is larger.</summary>
internal static class ScreenLayout
{
    private const float Gap = 12f; // between panels, in panel units

    /// <summary>Draws the panels into list (already cleared to the window's size). widths: each panel's width in units.</summary>
    public static void Draw(FrameList list, PanelRenderer r, IList<HudPanel> panels, IList<float> widths)
    {
        int n = panels.Count;
        if (n == 0) return;
        var hs = new float[n];
        float sumW = 0, maxW = 0, sumH = 0, maxH = 0;
        for (int i = 0; i < n; i++)
        {
            r.PW = widths[i];
            hs[i] = Math.Max(1f, r.Measure(panels[i]));
            sumW += widths[i]; maxW = Math.Max(maxW, widths[i]); sumH += hs[i]; maxH = Math.Max(maxH, hs[i]);
        }
        float room = 0.96f, W = list.Width * room, H = list.Height * room;
        float rowW = sumW + Gap * (n - 1), colH = sumH + Gap * (n - 1);
        float kRow = Math.Min(W / rowW, H / maxH), kCol = Math.Min(W / maxW, H / colH);
        bool row = kRow >= kCol;
        float k = Math.Max(0.2f, row ? kRow : kCol);
        r.K = k;
        float x = (list.Width - (row ? rowW : maxW) * k) / 2, y = (list.Height - (row ? maxH : colH) * k) / 2;
        for (int i = 0; i < n; i++)
        {
            r.PW = widths[i];
            float px = row ? x : (list.Width - widths[i] * k) / 2, py = row ? (list.Height - hs[i] * k) / 2 : y;
            r.Draw(list, panels[i], (float)Math.Round(px), (float)Math.Round(py));
            if (row) x += (widths[i] + Gap) * k; else y += (hs[i] + Gap) * k;
        }
        r.PW = PanelRenderer.Width;
    }

    /// <summary>
    /// The panels alone, k px a unit, side by side or stacked: the list is cleared to just their size (the Second
    /// Screen app scales the drawing to its view).
    /// </summary>
    public static void Tight(FrameList list, PanelRenderer r, IList<HudPanel> panels, IList<float> widths, float k, bool stacked)
    {
        int n = panels.Count;
        var hs = new float[n];
        float sumW = 0, maxW = 0, sumH = 0, maxH = 0;
        for (int i = 0; i < n; i++)
        {
            r.PW = widths[i];
            hs[i] = Math.Max(1f, r.Measure(panels[i]));
            sumW += widths[i]; maxW = Math.Max(maxW, widths[i]); sumH += hs[i]; maxH = Math.Max(maxH, hs[i]);
        }
        float edge = Gap / 2, gaps = Gap * (n - 1);
        float w = (stacked ? maxW : sumW + gaps) + edge * 2, h = (stacked ? sumH + gaps : maxH) + edge * 2;
        list.Clear((int)Math.Ceiling(w * k), (int)Math.Ceiling(h * k));
        r.K = k;
        float x = edge, y = edge;
        for (int i = 0; i < n; i++)
        {
            r.PW = widths[i];
            float px = stacked ? (w - widths[i]) / 2 : x, py = stacked ? y : edge;
            r.Draw(list, panels[i], (float)Math.Round(px * k), (float)Math.Round(py * k));
            if (stacked) y += hs[i] + Gap; else x += widths[i] + Gap;
        }
        r.PW = PanelRenderer.Width;
    }

    /// <summary>A line of text in the middle (no ship, the plugin off...).</summary>
    public static void Message(FrameList list, string text)
    {
        float px = Math.Max(16f, list.Height / 36f);
        px = Math.Min(px, list.Width * 0.9f / Math.Max(1f, list.TextWidth(text, 1f, false) + 1));
        list.Text(text, list.Width / 2f, list.Height / 2f - px / 2, px, new HudColor(184, 198, 208), TextAlign.Center, false);
    }

    /// <summary>
    /// The window's share of a monitor beside the System Map: a strip along one side. side: left, right, top or bottom;
    /// percent of the monitor's width (left, right) or height.
    /// </summary>
    public static (int X, int Y, int W, int H) Strip(int x, int y, int w, int h, string side, int percent, out int px)
    {
        percent = Math.Max(10, Math.Min(70, percent));
        switch (side)
        {
            case "left": px = w * percent / 100; return (x, y, px, h);
            case "top": px = h * percent / 100; return (x, y, w, px);
            case "bottom": px = h * percent / 100; return (x, y + h - px, w, px);
            default: px = w * percent / 100; return (x + w - px, y, px, h);
        }
    }
}
