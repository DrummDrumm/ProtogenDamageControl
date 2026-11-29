using System;

namespace ProtogenHullView;

/// <summary>
/// A canvas that only records: the game thread draws the panels into it, and the second screen's window plays it back
/// on its own thread (<see cref="GdiPainter"/>), so the slow part (GDI+) never holds the game up. Text widths come from
/// <see cref="Measure"/> and pictures from <see cref="Resolve"/>, both asked on the game thread.
/// </summary>
internal sealed class FrameList : ICanvas, IClipCanvas
{
    public enum Op : byte { Rect, Shape, Image, Text, Push, Pop }
    public struct Cmd
    {
        public Op Op; public float X, Y, W, H, Rot; public HudColor Col; public string S;
        public HudShape Shape; public TextAlign Align; public bool Mono;
    }

    public Cmd[] Cmds = new Cmd[1024];
    public int Count;
    /// <summary>The size it was drawn for (px), and what is behind everything.</summary>
    public int Width, Height;
    public HudColor Back = new HudColor(5, 8, 12);

    /// <summary>Text, line height in px, monospace: its width in px.</summary>
    public Func<string, float, bool, float> Measure = (s, px, mono) => s.Length * px * 0.5f;
    /// <summary>A picture's name to its file and width / height; a null file when there is none.</summary>
    public Func<string, (string File, float Aspect)> Resolve = n => (null, 1f);

    public void Clear(int width, int height) { Count = 0; Width = width; Height = height; }

    private void Add(Cmd c)
    {
        if (Count == Cmds.Length) Array.Resize(ref Cmds, Count * 2);
        Cmds[Count++] = c;
    }

    public void Rect(float x, float y, float w, float h, HudColor color, float rotation = 0)
    {
        if (color.A == 0 || w <= 0 || h <= 0) return;
        Add(new Cmd { Op = Op.Rect, X = x, Y = y, W = w, H = h, Rot = rotation, Col = color });
    }

    public void Shape(HudShape shape, float x, float y, float w, float h, HudColor color, float rotation = 0)
    {
        if (color.A == 0 || w <= 0 || h <= 0) return;
        Add(new Cmd { Op = Op.Shape, Shape = shape, X = x, Y = y, W = w, H = h, Rot = rotation, Col = color });
    }

    public bool Image(string file, float x, float y, float w, float h, HudColor color)
    {
        var r = Resolve(file);
        if (r.File == null) return false;
        if (color.A == 0 || w <= 0 || h <= 0) return true;
        Add(new Cmd { Op = Op.Image, S = r.File, X = x, Y = y, W = w, H = h, Col = color });
        return true;
    }

    public float ImageAspect(string file) => Resolve(file).Aspect;

    public void Text(string text, float x, float y, float px, HudColor color, TextAlign align, bool mono)
    {
        if (string.IsNullOrEmpty(text) || color.A == 0) return;
        Add(new Cmd { Op = Op.Text, S = text, X = x, Y = y, H = px, Col = color, Align = align, Mono = mono });
    }

    public float TextWidth(string text, float px, bool mono) => string.IsNullOrEmpty(text) ? 0 : Measure(text, px, mono);

    public void PushClip(float x, float y, float w, float h) => Add(new Cmd { Op = Op.Push, X = x, Y = y, W = w, H = h });

    public void PopClip() => Add(new Cmd { Op = Op.Pop });
}
