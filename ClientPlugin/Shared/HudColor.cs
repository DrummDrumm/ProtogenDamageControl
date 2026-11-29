using System;
using System.Globalization;

namespace ProtogenHullView;

/// <summary>An RGBA colour that doesn't depend on the game, so the editor app can share this code.</summary>
public readonly struct HudColor : IEquatable<HudColor>
{
    public readonly byte R, G, B, A;

    public HudColor(int r, int g, int b, int a = 255)
    {
        R = Clamp(r); G = Clamp(g); B = Clamp(b); A = Clamp(a);
    }

    public static readonly HudColor White = new HudColor(255, 255, 255);
    public static readonly HudColor Black = new HudColor(0, 0, 0);
    public static readonly HudColor Transparent = new HudColor(0, 0, 0, 0);

    public HudColor WithAlpha(float alpha) => new HudColor(R, G, B, (int)Math.Round(A * Math.Max(0f, Math.Min(1f, alpha))));

    public static HudColor Lerp(HudColor a, HudColor b, float t)
    {
        t = Math.Max(0f, Math.Min(1f, t));
        return new HudColor((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t), (int)(a.A + (b.A - a.A) * t));
    }

    /// <summary>"r,g,b" or "r,g,b,a" (0-255), or "#rrggbb" / "#rrggbbaa".</summary>
    public static bool TryParse(string text, out HudColor color)
    {
        color = White;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (text.StartsWith("#"))
        {
            var hex = text.Substring(1);
            if ((hex.Length != 6 && hex.Length != 8) || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return false;
            if (hex.Length == 6) v = (v << 8) | 0xFF;
            color = new HudColor((int)(v >> 24) & 255, (int)(v >> 16) & 255, (int)(v >> 8) & 255, (int)v & 255);
            return true;
        }
        var parts = text.Split(',');
        if (parts.Length != 3 && parts.Length != 4) return false;
        var n = new int[4] { 0, 0, 0, 255 };
        for (int i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n[i])) return false;
        color = new HudColor(n[0], n[1], n[2], n[3]);
        return true;
    }

    public override string ToString() => A == 255
        ? string.Format(CultureInfo.InvariantCulture, "{0},{1},{2}", R, G, B)
        : string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", R, G, B, A);

    public string ToHex() => string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", R, G, B);

    public bool Equals(HudColor other) => R == other.R && G == other.G && B == other.B && A == other.A;
    public override bool Equals(object obj) => obj is HudColor c && Equals(c);
    public override int GetHashCode() => (R << 24) | (G << 16) | (B << 8) | A;

    private static byte Clamp(int v) => (byte)Math.Max(0, Math.Min(255, v));
}
