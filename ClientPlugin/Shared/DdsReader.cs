using System;

namespace ProtogenHullView;

/// <summary>
/// Reads the top level of a DDS picture into plain pixels (B, G, R, A a pixel), for the second screen's window, which
/// draws with Windows and not with the game. Reads what the plugin writes and what its art and the game's icons are
/// saved as: 32-bit uncompressed, BC1, BC2, BC3 and BC7. Anything else: false.
/// </summary>
public static class DdsReader
{
    public static bool Read(byte[] f, out int w, out int h, out byte[] bgra)
    {
        w = h = 0; bgra = null;
        try
        {
            if (f == null || f.Length < 128 || f[0] != 'D' || f[1] != 'D' || f[2] != 'S' || f[3] != ' ') return false;
            h = BitConverter.ToInt32(f, 12); w = BitConverter.ToInt32(f, 16);
            if (w <= 0 || h <= 0 || w > 16384 || h > 16384) return false;
            int pfFlags = BitConverter.ToInt32(f, 80), fourCC = BitConverter.ToInt32(f, 84), bits = BitConverter.ToInt32(f, 88);
            uint rMask = BitConverter.ToUInt32(f, 92);
            int at = 128, kind; // kind: 0 BGRA, 1 RGBA, 2 BC1, 3 BC2, 4 BC3, 5 BC7
            if ((pfFlags & 0x4) != 0)
            {
                if (fourCC == 0x30315844) // "DX10"
                {
                    if (f.Length < 148) return false;
                    int fmt = BitConverter.ToInt32(f, 128);
                    at = 148;
                    switch (fmt)
                    {
                        case 87: case 88: case 90: case 91: kind = 0; break;
                        case 27: case 28: case 29: kind = 1; break;
                        case 70: case 71: case 72: kind = 2; break;
                        case 73: case 74: case 75: kind = 3; break;
                        case 76: case 77: case 78: kind = 4; break;
                        case 97: case 98: case 99: kind = 5; break;
                        default: return false;
                    }
                }
                else if (fourCC == 0x31545844) kind = 2;                          // DXT1
                else if (fourCC == 0x32545844 || fourCC == 0x33545844) kind = 3;  // DXT2, DXT3
                else if (fourCC == 0x34545844 || fourCC == 0x35545844) kind = 4;  // DXT4, DXT5
                else return false;
            }
            else if (bits == 32) kind = rMask == 0x000000FF ? 1 : 0;
            else return false;

            bgra = new byte[w * h * 4];
            if (kind <= 1)
            {
                if (f.Length < at + w * h * 4) return false;
                Buffer.BlockCopy(f, at, bgra, 0, w * h * 4);
                if (kind == 1) for (int i = 0; i < bgra.Length; i += 4) { byte t = bgra[i]; bgra[i] = bgra[i + 2]; bgra[i + 2] = t; }
                if ((pfFlags & 0x1) == 0 && (pfFlags & 0x4) == 0) for (int i = 3; i < bgra.Length; i += 4) bgra[i] = 255; // no alpha stored
                return true;
            }
            int bw = (w + 3) / 4, bh = (h + 3) / 4, size = kind == 2 ? 8 : 16;
            if (f.Length < at + bw * bh * size) return false;
            var px = new byte[64]; // one block: 16 pixels, R G B A
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    int o = at + (by * bw + bx) * size;
                    switch (kind)
                    {
                        case 2: Bc1(f, o, px, true); break;
                        case 3:
                            Bc1(f, o + 8, px, false);
                            for (int i = 0; i < 16; i++) px[i * 4 + 3] = (byte)(((f[o + i / 2] >> (i % 2 * 4)) & 15) * 17);
                            break;
                        case 4: Bc1(f, o + 8, px, false); Bc3Alpha(f, o, px); break;
                        default: Bc7(f, o, px); break;
                    }
                    for (int j = 0; j < 4; j++)
                    {
                        int y = by * 4 + j;
                        if (y >= h) break;
                        for (int i = 0; i < 4; i++)
                        {
                            int x = bx * 4 + i;
                            if (x >= w) break;
                            int s = (j * 4 + i) * 4, d = (y * w + x) * 4;
                            bgra[d] = px[s + 2]; bgra[d + 1] = px[s + 1]; bgra[d + 2] = px[s]; bgra[d + 3] = px[s + 3];
                        }
                    }
                }
            return true;
        }
        catch { bgra = null; return false; }
    }

    private static void Bc1(byte[] f, int o, byte[] px, bool punch)
    {
        int c0 = f[o] | f[o + 1] << 8, c1 = f[o + 2] | f[o + 3] << 8;
        var r = new int[4]; var g = new int[4]; var b = new int[4]; var a = new[] { 255, 255, 255, 255 };
        r[0] = (c0 >> 11) * 255 / 31; g[0] = ((c0 >> 5) & 63) * 255 / 63; b[0] = (c0 & 31) * 255 / 31;
        r[1] = (c1 >> 11) * 255 / 31; g[1] = ((c1 >> 5) & 63) * 255 / 63; b[1] = (c1 & 31) * 255 / 31;
        if (c0 > c1 || !punch)
        {
            r[2] = (2 * r[0] + r[1] + 1) / 3; g[2] = (2 * g[0] + g[1] + 1) / 3; b[2] = (2 * b[0] + b[1] + 1) / 3;
            r[3] = (r[0] + 2 * r[1] + 1) / 3; g[3] = (g[0] + 2 * g[1] + 1) / 3; b[3] = (b[0] + 2 * b[1] + 1) / 3;
        }
        else
        {
            r[2] = (r[0] + r[1]) / 2; g[2] = (g[0] + g[1]) / 2; b[2] = (b[0] + b[1]) / 2;
            a[3] = 0;
        }
        for (int i = 0; i < 16; i++)
        {
            int k = (f[o + 4 + i / 4] >> (i % 4 * 2)) & 3;
            px[i * 4] = (byte)r[k]; px[i * 4 + 1] = (byte)g[k]; px[i * 4 + 2] = (byte)b[k]; px[i * 4 + 3] = (byte)a[k];
        }
    }

    private static void Bc3Alpha(byte[] f, int o, byte[] px)
    {
        int a0 = f[o], a1 = f[o + 1];
        var a = new int[8];
        a[0] = a0; a[1] = a1;
        if (a0 > a1) for (int i = 1; i < 7; i++) a[i + 1] = ((7 - i) * a0 + i * a1 + 3) / 7;
        else { for (int i = 1; i < 5; i++) a[i + 1] = ((5 - i) * a0 + i * a1 + 2) / 5; a[6] = 0; a[7] = 255; }
        ulong bits = 0;
        for (int i = 0; i < 6; i++) bits |= (ulong)f[o + 2 + i] << (8 * i);
        for (int i = 0; i < 16; i++) px[i * 4 + 3] = (byte)a[(int)(bits >> (3 * i)) & 7];
    }

    // ------------------------------------------------------------------ BC7

    // per mode: subsets, partition bits, rotation bits, index selection bits, colour bits, alpha bits, a p-bit per
    // endpoint, a p-bit per subset, index bits, second index bits
    private static readonly int[][] Modes =
    {
        new[] { 3, 4, 0, 0, 4, 0, 1, 0, 3, 0 },
        new[] { 2, 6, 0, 0, 6, 0, 0, 1, 3, 0 },
        new[] { 3, 6, 0, 0, 5, 0, 0, 0, 2, 0 },
        new[] { 2, 6, 0, 0, 7, 0, 1, 0, 2, 0 },
        new[] { 1, 0, 2, 1, 5, 6, 0, 0, 2, 3 },
        new[] { 1, 0, 2, 0, 7, 8, 0, 0, 2, 2 },
        new[] { 1, 0, 0, 0, 7, 7, 1, 0, 4, 0 },
        new[] { 2, 6, 0, 0, 5, 5, 1, 0, 2, 0 },
    };

    private static readonly int[] W2 = { 0, 21, 43, 64 }, W3 = { 0, 9, 18, 27, 37, 46, 55, 64 },
        W4 = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };

    // which subset each of a block's 16 pixels is in, per partition: two subsets, then three
    private const string P2 =
        "0011001100110011" + "0001000100010001" + "0111011101110111" + "0001001100110111" + "0000000100010011" + "0011011101111111" + "0001001101111111" + "0000000100110111" +
        "0000000000010011" + "0011011111111111" + "0000000101111111" + "0000000000010111" + "0001011111111111" + "0000000011111111" + "0000111111111111" + "0000000000001111" +
        "0000100011101111" + "0111000100000000" + "0000000010001110" + "0111001100010000" + "0011000100000000" + "0000100011001110" + "0000000010001100" + "0111001100110001" +
        "0011000100010000" + "0000100010001100" + "0110011001100110" + "0011011001101100" + "0001011111101000" + "0000111111110000" + "0111000110001110" + "0011100110011100" +
        "0101010101010101" + "0000111100001111" + "0101101001011010" + "0011001111001100" + "0011110000111100" + "0101010110101010" + "0110100101101001" + "0101101010100101" +
        "0111001111001110" + "0001001111001000" + "0011001001001100" + "0011101111011100" + "0110100110010110" + "0011110011000011" + "0110011010011001" + "0000011001100000" +
        "0100111001000000" + "0010011100100000" + "0000001001110010" + "0000010011100100" + "0110110010010011" + "0011011011001001" + "0110001110011100" + "0011100111000110" +
        "0110110011001001" + "0110001100111001" + "0111111010000001" + "0001100011100111" + "0000111100110011" + "0011001111110000" + "0010001011101110" + "0100010001110111";
    private const string P3 =
        "0011001102212222" + "0001001122112221" + "0000200122112211" + "0222002200110111" + "0000000011221122" + "0011001100220022" + "0022002211111111" + "0011001122112211" +
        "0000000011112222" + "0000111111112222" + "0000111122222222" + "0012001200120012" + "0112011201120112" + "0122012201220122" + "0011011211221222" + "0011200122002220" +
        "0001001101121122" + "0111001120012200" + "0000112211221122" + "0022002200221111" + "0111011102220222" + "0001000122212221" + "0000001101220122" + "0000110022102210" +
        "0122012200110000" + "0012001211222222" + "0110122112210110" + "0000011012211221" + "0022110211020022" + "0110011020022222" + "0011012201220011" + "0000200022112221" +
        "0000000211221222" + "0222002200120011" + "0011001200220222" + "0120012001200120" + "0000111122220000" + "0120120120120120" + "0120201212010120" + "0011220011220011" +
        "0011112222000011" + "0101010122222222" + "0000000021212121" + "0022112200221122" + "0022001100220011" + "0220122102201221" + "0101222222220101" + "0000212121212121" +
        "0101010101012222" + "0222011102220111" + "0002111200021112" + "0000211221122112" + "0222011101110222" + "0002111211120002" + "0110011001102222" + "0000000021122112" +
        "0110011022222222" + "0022001100110022" + "0022112211220022" + "0000000000002112" + "0002000100020001" + "0222122202221222" + "0101222222222222" + "0111201122012220";

    private static readonly byte[] Anchor2 =
    {
        15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2,
        15, 15, 6, 8, 2, 8, 15, 15, 2, 8, 2, 2, 2, 15, 15, 6, 6, 2, 6, 8, 15, 15, 2, 2, 15, 15, 15, 15, 15, 2, 2, 15,
    };
    private static readonly byte[] Anchor3a =
    {
        3, 3, 15, 15, 8, 3, 15, 15, 8, 8, 6, 6, 6, 5, 3, 3, 3, 3, 8, 15, 3, 3, 6, 10, 5, 8, 8, 6, 8, 5, 15, 15,
        8, 15, 3, 5, 6, 10, 8, 15, 15, 3, 15, 5, 15, 15, 15, 15, 3, 15, 5, 5, 5, 8, 5, 10, 5, 10, 8, 13, 15, 12, 3, 3,
    };
    private static readonly byte[] Anchor3b =
    {
        15, 8, 8, 3, 15, 15, 3, 8, 15, 15, 15, 15, 15, 15, 15, 8, 15, 8, 15, 3, 15, 8, 15, 8, 3, 15, 6, 10, 15, 15, 10, 8,
        15, 3, 15, 10, 10, 8, 9, 10, 6, 15, 8, 15, 3, 6, 6, 8, 15, 3, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 3, 15, 15, 8,
    };

    private struct Bits
    {
        public byte[] F; public int O, Pos;
        public int Get(int n)
        {
            int v = 0;
            for (int i = 0; i < n; i++, Pos++) v |= ((F[O + (Pos >> 3)] >> (Pos & 7)) & 1) << i;
            return v;
        }
    }

    /// <summary>One BC7 block (16 bytes at o) into px: 16 pixels of R, G, B, A.</summary>
    public static void Bc7(byte[] f, int o, byte[] px)
    {
        int mode = 0;
        while (mode < 8 && (f[o] >> mode & 1) == 0) mode++;
        if (mode == 8) { Array.Clear(px, 0, 64); return; }
        var m = Modes[mode];
        int subsets = m[0], cb = m[4], ab = m[5], ib = m[8], ib2 = m[9];
        var b = new Bits { F = f, O = o, Pos = mode + 1 };
        int part = b.Get(m[1]), rot = b.Get(m[2]), sel = b.Get(m[3]);
        int n = subsets * 2;
        var e = new int[6, 4];
        for (int c = 0; c < 3; c++) for (int i = 0; i < n; i++) e[i, c] = b.Get(cb);
        for (int i = 0; i < n; i++) e[i, 3] = ab > 0 ? b.Get(ab) : 255;
        int cBits = cb, aBits = ab;
        if (m[6] != 0 || m[7] != 0)
        {
            for (int i = 0; i < n; i++)
            {
                int p = (m[6] != 0 || (i & 1) == 0) ? b.Get(1) : -1;
                if (p < 0) p = e[i - 1, 0] & 1; // the subset's shared bit, already put on its first endpoint
                for (int c = 0; c < 3; c++) e[i, c] = e[i, c] << 1 | p;
                if (ab > 0) e[i, 3] = e[i, 3] << 1 | p;
            }
            cBits++; if (ab > 0) aBits++;
        }
        for (int i = 0; i < n; i++)
        {
            for (int c = 0; c < 3; c++) { int v = e[i, c] << (8 - cBits); e[i, c] = v | v >> cBits; }
            if (ab > 0) { int v = e[i, 3] << (8 - aBits); e[i, 3] = v | v >> aBits; }
        }
        string table = subsets == 2 ? P2 : P3;
        int an1 = subsets == 2 ? Anchor2[part] : subsets == 3 ? Anchor3a[part] : -1, an2 = subsets == 3 ? Anchor3b[part] : -1;
        var i1 = new int[16]; var i2 = new int[16];
        for (int i = 0; i < 16; i++) i1[i] = b.Get(i == 0 || i == an1 || i == an2 ? ib - 1 : ib);
        if (ib2 > 0) for (int i = 0; i < 16; i++) i2[i] = b.Get(i == 0 ? ib2 - 1 : ib2);
        int[] w1 = ib == 2 ? W2 : ib == 3 ? W3 : W4, w2 = ib2 == 2 ? W2 : W3;
        for (int i = 0; i < 16; i++)
        {
            int s = subsets == 1 ? 0 : table[part * 16 + i] - '0';
            int wc, wa;
            if (ib2 == 0) wc = wa = w1[i1[i]];
            else if (sel == 0) { wc = w1[i1[i]]; wa = w2[i2[i]]; }
            else { wc = w2[i2[i]]; wa = w1[i1[i]]; }
            int r = (e[s * 2, 0] * (64 - wc) + e[s * 2 + 1, 0] * wc + 32) >> 6;
            int g = (e[s * 2, 1] * (64 - wc) + e[s * 2 + 1, 1] * wc + 32) >> 6;
            int bl = (e[s * 2, 2] * (64 - wc) + e[s * 2 + 1, 2] * wc + 32) >> 6;
            int a = (e[s * 2, 3] * (64 - wa) + e[s * 2 + 1, 3] * wa + 32) >> 6;
            int t;
            if (rot == 1) { t = a; a = r; r = t; } else if (rot == 2) { t = a; a = g; g = t; } else if (rot == 3) { t = a; a = bl; bl = t; }
            px[i * 4] = (byte)r; px[i * 4 + 1] = (byte)g; px[i * 4 + 2] = (byte)bl; px[i * 4 + 3] = (byte)a;
        }
    }
}
