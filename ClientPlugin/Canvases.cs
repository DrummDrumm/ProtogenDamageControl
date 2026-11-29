using System;
using System.Collections.Generic;
using VRage.Game.Definitions;
using VRage.Utils;
using VRageMath;
using VRageRender;

namespace ProtogenHullView;

/// <summary>
/// Draws on the HUD (screen pixels). Panels are recorded once and replayed every frame until
/// their content, the theme or the screen size changes.
/// </summary>
internal sealed class HudCanvas : ICanvas, IClipCanvas
{
    private const string Blank = "Textures\\GUI\\Blank.dds";
    private const string CircleTex = "Textures\\Sprites\\Circle.dds";
    private const string RingTex = "Textures\\Sprites\\Circle_Hollow.dds";
    private const string TriangleTex = "Textures\\Sprites\\Triangle.dds";
    private const string RightTriangleTex = "Textures\\Sprites\\Right_Triangle.dds";

    private struct Cmd
    {
        public bool IsText;
        public int Clip;         // 1 = push a scissor (Rect), -1 = pop it
        public string Tex;       // texture, or font for text
        public RectangleF Rect;  // text: X,Y = position, Width = scale
        public Color Color;
        public float Rotation;
        public string Text;
        public TextAlign Align;
    }

    private readonly List<Cmd> cmds = new List<Cmd>();
    private static readonly Dictionary<string, float> lineHeights = new Dictionary<string, float>();

    public void Clear() => cmds.Clear();

    /// <summary>Draws the recorded panel, moved by (dx, dy) pixels; into a render-target material's texture when target names one.</summary>
    public void Replay(float dx, float dy, string target = null)
    {
        int open = 0;
        foreach (var c in cmds)
        {
            if (c.Clip > 0)
            {
                var sr = new Rectangle((int)Math.Floor(c.Rect.X + dx), (int)Math.Floor(c.Rect.Y + dy), (int)Math.Ceiling(c.Rect.Width), (int)Math.Ceiling(c.Rect.Height));
                MyRenderProxy.SpriteScissorPush(sr, target);
                open++;
                continue;
            }
            if (c.Clip < 0) { if (open > 0) { MyRenderProxy.SpriteScissorPop(target); open--; } continue; }
            if (c.IsText)
            {
                float x = c.Rect.X + dx;
                if (c.Align != TextAlign.Left)
                {
                    float w = Measure(c.Tex, c.Text, c.Rect.Width);
                    x -= c.Align == TextAlign.Center ? w / 2 : w;
                }
                // whole pixels, so the glyphs aren't smeared across two (P3), over a soft dark edge for contrast
                int font = (int)MyStringHash.GetOrCompute(c.Tex);
                var at = new Vector2((float)Math.Round(x), (float)Math.Round(c.Rect.Y + dy));
                if (c.Color.A > 40)
                    MyRenderProxy.DrawString(font, at + Vector2.One, new Color(0, 0, 0, (int)(c.Color.A * 0.7f)), c.Text, c.Rect.Width, float.PositiveInfinity, true, target);
                MyRenderProxy.DrawString(font, at, c.Color, c.Text, c.Rect.Width, float.PositiveInfinity, true, target);
            }
            else
            {
                var r = new RectangleF(c.Rect.X + dx, c.Rect.Y + dy, c.Rect.Width, c.Rect.Height);
                MyRenderProxy.DrawSprite(c.Tex, ref r, null, c.Color, c.Rotation, true, false, target);
            }
        }
        while (open-- > 0) MyRenderProxy.SpriteScissorPop(target);
    }

    public void PushClip(float x, float y, float w, float h) => cmds.Add(new Cmd { Clip = 1, Rect = new RectangleF(x, y, w, h) });

    public void PopClip() => cmds.Add(new Cmd { Clip = -1 });

    public void Rect(float x, float y, float w, float h, HudColor color, float rotation = 0) => Add(Blank, x, y, w, h, color, rotation);

    public void Shape(HudShape shape, float x, float y, float w, float h, HudColor color, float rotation = 0) =>
        Add(shape == HudShape.Circle ? CircleTex : shape == HudShape.Ring ? RingTex : shape == HudShape.RightTriangle ? RightTriangleTex : TriangleTex, x, y, w, h, color, rotation);

    public bool Image(string file, float x, float y, float w, float h, HudColor color)
    {
        var img = ImageResolver.Get(file);
        if (!img.Ok) return false;
        Add(img.HudPath, x, y, w, h, color, 0);
        return true;
    }

    public float ImageAspect(string file) => ImageResolver.Get(file).Aspect;

    public void Text(string text, float x, float y, float px, HudColor color, TextAlign align, bool mono)
    {
        string font = Font(mono);
        cmds.Add(new Cmd { IsText = true, Tex = font, Rect = new RectangleF(x, y, Scale(font, px), 0), Color = Premul(color), Text = text, Align = align });
    }

    public float TextWidth(string text, float px, bool mono)
    {
        string font = Font(mono);
        return Measure(font, text, Scale(font, px));
    }

    private void Add(string tex, float x, float y, float w, float h, HudColor color, float rot)
    {
        if (color.A == 0 || w <= 0 || h <= 0) return;
        cmds.Add(new Cmd { Tex = tex, Rect = new RectangleF(x, y, w, h), Color = Premul(color), Rotation = rot });
    }

    private static string Font(bool mono) => mono ? HullConfig.Theme.NumberFont : HullConfig.Theme.Font;

    private static float Measure(string font, string text, float scale) => MyFontDefinition.MeasureStringRaw(font, text, scale).X;

    /// <summary>Font scale that gives a line of px pixels.</summary>
    private static float Scale(string font, float px)
    {
        if (!lineHeights.TryGetValue(font, out var lh))
        {
            lh = MyFontDefinition.MeasureStringRaw(font, "Ag", 1f).Y;
            if (lh <= 0) lh = 30f;
            lineHeights[font] = lh;
        }
        return px / lh;
    }

    /// <summary>The sprite renderer expects premultiplied alpha.</summary>
    private static Color Premul(HudColor c) => new Color(c.R * c.A / 255, c.G * c.A / 255, c.B * c.A / 255, c.A);
}
