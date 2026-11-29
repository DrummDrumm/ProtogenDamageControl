using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using SharpDX.D3DCompiler;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using SharpDX.Mathematics.Interop;
using D3DBuffer = SharpDX.Direct3D11.Buffer;
using D3DDevice = SharpDX.Direct3D11.Device;

namespace ProtogenHullView;

/// <summary>
/// The ship's 3D line art drawn on the graphics card: the same drawing as ShipSurface.RenderMany from an angle
/// (surfaces into a depth buffer, edge lines laid over them per look, scaled down through the light curve), with the
/// surfaces and the lines drawn by Direct3D 11.
///
/// It has a Direct3D device of its own, on the game's graphics card, used only from the plugin's drawing threads (one
/// at a time). The game's own device and its render thread are never touched, so a drawing can't hold up a frame; the
/// two only share the card's time. The ship's surfaces and lines are placed in the grid once (ShipSurface.Bake) and
/// kept on the card; each angle is then a handful of draw calls and one small read-back.
///
/// Render returns null when it can't draw (no device, a shader that won't compile, a lost device, a look it doesn't
/// do): the caller then draws on the processor. After two failures in a row it stays off until Reset.
/// </summary>
internal static class GpuHull
{
    /// <summary>The graphics card to use (the game's); null or a null result = the system's default card.</summary>
    public static Func<Adapter> GameAdapter;
    public static Action<string> Log;

    private static readonly object gate = new object();
    private static D3DDevice device;
    private static DeviceContext ctx;
    private static int failures;
    private static bool told;

    /// <summary>Why the last drawing failed; blank when it didn't.</summary>
    public static string LastError = "";
    /// <summary>The card in use, once a device was made.</summary>
    public static string Card = "";
    /// <summary>Off after two failures in a row (until Reset).</summary>
    public static bool Broken => failures >= 2;
    /// <summary>Pictures drawn, and the time spent on them (placing the ship in the grid included), since the last Reset.</summary>
    public static int Drawn; public static double DrawnMs, BakeMs;

    // shaders and states
    private static VertexShader vsSurf, vsLine, vsFull;
    private static PixelShader psSurf, psBack, psLine, psCol, psAll, psFin;
    private static InputLayout surfLayout, lineLayout;
    private static D3DBuffer cb;
    private static RasterizerState solid, wire, scissor;
    private static DepthStencilState depthOn, depthOff;
    private static BlendState blendOff, blendAdd, blendMin;
    private static readonly float[] c = new float[32];

    // the ship on the card
    private static object bakedFor; private static int bakedKey; private static bool baked;
    private static readonly List<(D3DBuffer Vb, D3DBuffer Ib, int Count)> surfaces = new List<(D3DBuffer, D3DBuffer, int)>();
    private static readonly List<(D3DBuffer Vb, int Count)> lineSets = new List<(D3DBuffer, int)>();
    private static double[] lo, hi;

    // the pictures being drawn on
    private static int tw, th, tW, tH;
    private static Texture2D surfTex, depthTex, linesTex, backTex, colTex, allTex, outTex, stage;
    private static RenderTargetView surfRt, linesRt, backRt, colRt, allRt, outRt;
    private static ShaderResourceView surfSr, linesSr, backSr, colSr, allSr;
    private static DepthStencilView depthView;

    private const float Uncovered = -1e30f;

    /// <summary>Lets the card be tried again after failures, and drops everything kept on it.</summary>
    public static void Reset()
    {
        lock (gate) { DisposeAll(); failures = 0; told = false; LastError = ""; Drawn = 0; DrawnMs = 0; BakeMs = 0; }
    }

    /// <summary>The looks drawn here: the three the turning pictures are made from.</summary>
    public static bool Draws(ShipWireframe.Look basis) => basis == ShipWireframe.Look.Lines || basis == ShipWireframe.Look.Xray || basis == ShipWireframe.Look.Blend;

    /// <summary>
    /// The ship from one angle in several basis looks (as ShipWireframe.RenderTurnBases). Null when the card couldn't
    /// draw it. stop: asked while the ship is placed in the grid (a new ship takes a moment); null is returned when it says so.
    /// </summary>
    public static ShipWireframe.Picture[] Render(IList<ShipPart> parts, HullAxes axes, ShipWireframe.TurnView turn, int maxPx, Func<string, MwmMesh> load,
                                                 ShipWireframe.Look[] bases, Func<bool> stop = null)
    {
        if (parts == null || parts.Count == 0 || turn == null || bases == null || bases.Length == 0 || Broken) return null;
        foreach (var b in bases) if (!Draws(b)) return null;
        lock (gate)
        {
            if (Broken) return null;
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                EnsureDevice();
                if (!EnsureShip(parts, load, stop)) return null;      // stopped: not a failure
                var pics = Draw(axes ?? new HullAxes(), turn, maxPx, bases);
                failures = 0; LastError = "";
                Drawn += bases.Length; DrawnMs += sw.Elapsed.TotalMilliseconds;
                return pics;
            }
            catch (Exception e)
            {
                failures++;
                LastError = e.GetType().Name + ": " + e.Message;
                if (!told || Broken) { told = true; Log?.Invoke("GPU drawing failed (" + (Broken ? "now off, the processor draws instead" : "will try once more") + "): " + e); }
                DisposeAll();
                return null;
            }
        }
    }

    // ------------------------------------------------------------------ the device

    private static void EnsureDevice()
    {
        if (device != null) return;
        Adapter adapter = null;
        try { adapter = GameAdapter?.Invoke(); } catch { adapter = null; }
        try
        {
            device = adapter != null ? new D3DDevice(adapter, DeviceCreationFlags.None, FeatureLevel.Level_11_0)
                                     : new D3DDevice(DriverType.Hardware, DeviceCreationFlags.None, FeatureLevel.Level_11_0);
            try
            {
                if (adapter != null) Card = adapter.Description.Description;
                else using (var d = device.QueryInterface<SharpDX.DXGI.Device>()) using (var a = d.Adapter) Card = a.Description.Description;
            }
            catch { Card = "?"; }
        }
        finally { adapter?.Dispose(); }
        ctx = device.ImmediateContext;

        string src = Source();
        byte[] Compile(string entry, string profile)
        {
            var r = ShaderBytecode.Compile(src, entry, profile, ShaderFlags.OptimizationLevel3, EffectFlags.None, "ProtogenDamageControl");
            if (r.Bytecode == null || r.HasErrors) throw new InvalidOperationException("shader " + entry + ": " + r.Message);
            return r.Bytecode.Data;
        }
        var bSurf = Compile("VSurf", "vs_5_0"); var bLine = Compile("VLine", "vs_5_0");
        vsSurf = new VertexShader(device, bSurf); vsLine = new VertexShader(device, bLine); vsFull = new VertexShader(device, Compile("VFull", "vs_5_0"));
        psSurf = new PixelShader(device, Compile("PSurf", "ps_5_0")); psBack = new PixelShader(device, Compile("PBack", "ps_5_0"));
        psLine = new PixelShader(device, Compile("PLine", "ps_5_0")); psCol = new PixelShader(device, Compile("PCol", "ps_5_0"));
        psAll = new PixelShader(device, Compile("PAll", "ps_5_0")); psFin = new PixelShader(device, Compile("PFin", "ps_5_0"));
        surfLayout = new InputLayout(device, bSurf, new[] { new InputElement("POSITION", 0, Format.R32G32B32_Float, 0, 0) });
        lineLayout = new InputLayout(device, bLine, new[] { new InputElement("POSITION", 0, Format.R32G32B32_Float, 0, 0), new InputElement("TEXCOORD", 0, Format.R32G32B32_Float, 12, 0) });
        cb = new D3DBuffer(device, c.Length * 4, ResourceUsage.Default, BindFlags.ConstantBuffer, CpuAccessFlags.None, ResourceOptionFlags.None, 0);

        RasterizerState Raster(FillMode fill, bool scissorOn) => new RasterizerState(device, new RasterizerStateDescription
            { FillMode = fill, CullMode = CullMode.None, IsDepthClipEnabled = true, IsScissorEnabled = scissorOn });
        solid = Raster(FillMode.Solid, false); wire = Raster(FillMode.Wireframe, false); scissor = Raster(FillMode.Solid, true);
        depthOn = new DepthStencilState(device, new DepthStencilStateDescription { IsDepthEnabled = true, DepthWriteMask = DepthWriteMask.All, DepthComparison = Comparison.Less });
        depthOff = new DepthStencilState(device, new DepthStencilStateDescription { IsDepthEnabled = false, DepthWriteMask = DepthWriteMask.Zero, DepthComparison = Comparison.Always });
        BlendState Blend(bool on, BlendOperation op)
        {
            var d = new BlendStateDescription();
            d.RenderTarget[0] = new RenderTargetBlendDescription
            {
                IsBlendEnabled = on, SourceBlend = BlendOption.One, DestinationBlend = BlendOption.One, BlendOperation = op,
                SourceAlphaBlend = BlendOption.One, DestinationAlphaBlend = BlendOption.One, AlphaBlendOperation = op, RenderTargetWriteMask = ColorWriteMaskFlags.All,
            };
            return new BlendState(device, d);
        }
        blendOff = Blend(false, BlendOperation.Add); blendAdd = Blend(true, BlendOperation.Add); blendMin = Blend(true, BlendOperation.Minimum);
    }

    private static void Drop<T>(ref T x) where T : class, IDisposable { try { x?.Dispose(); } catch { } x = null; }

    private static void DisposeShip()
    {
        foreach (var s in surfaces) { try { s.Vb.Dispose(); s.Ib.Dispose(); } catch { } }
        foreach (var l in lineSets) { try { l.Vb.Dispose(); } catch { } }
        surfaces.Clear(); lineSets.Clear(); baked = false; bakedFor = null;
    }

    private static void DisposeTargets()
    {
        Drop(ref surfRt); Drop(ref linesRt); Drop(ref backRt); Drop(ref colRt); Drop(ref allRt); Drop(ref outRt);
        Drop(ref surfSr); Drop(ref linesSr); Drop(ref backSr); Drop(ref colSr); Drop(ref allSr); Drop(ref depthView);
        Drop(ref surfTex); Drop(ref depthTex); Drop(ref linesTex); Drop(ref backTex); Drop(ref colTex); Drop(ref allTex); Drop(ref outTex); Drop(ref stage);
        tw = th = tW = tH = 0;
    }

    private static void DisposeAll()
    {
        try { ctx?.ClearState(); } catch { }
        DisposeShip(); DisposeTargets();
        Drop(ref vsSurf); Drop(ref vsLine); Drop(ref vsFull); Drop(ref psSurf); Drop(ref psBack); Drop(ref psLine); Drop(ref psCol); Drop(ref psAll); Drop(ref psFin);
        Drop(ref surfLayout); Drop(ref lineLayout); Drop(ref cb); Drop(ref solid); Drop(ref wire); Drop(ref scissor); Drop(ref depthOn); Drop(ref depthOff);
        Drop(ref blendOff); Drop(ref blendAdd); Drop(ref blendMin);
        Drop(ref ctx); Drop(ref device);
    }

    // ------------------------------------------------------------------ the ship

    private static bool EnsureShip(IList<ShipPart> parts, Func<string, MwmMesh> load, Func<bool> stop)
    {
        if (baked && ReferenceEquals(bakedFor, parts)) return true;
        int key = ShipWireframe.ShapeWith(parts.Count * 7919 + (load == null ? 1 : 0), parts);
        if (baked && key == bakedKey) { bakedFor = parts; return true; }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var b = ShipSurface.Bake(parts, load, stop);
        if (b == null) return false;
        DisposeShip();
        foreach (var (pos, idx) in b.Surfaces)
            surfaces.Add((D3DBuffer.Create(device, BindFlags.VertexBuffer, pos), D3DBuffer.Create(device, BindFlags.IndexBuffer, idx), idx.Length));
        foreach (var l in b.Lines)
            lineSets.Add((D3DBuffer.Create(device, BindFlags.VertexBuffer, l), l.Length / ShipSurface.LineFloats));
        lo = b.Lo; hi = b.Hi;
        baked = true; bakedKey = key; bakedFor = parts;
        BakeMs += sw.Elapsed.TotalMilliseconds;
        return true;
    }

    // ------------------------------------------------------------------ the pictures drawn on

    private static void Target(int w, int h, Format f, out Texture2D tex, out RenderTargetView rt, out ShaderResourceView sr, bool read = true)
    {
        tex = new Texture2D(device, new Texture2DDescription
        {
            Width = w, Height = h, MipLevels = 1, ArraySize = 1, Format = f, SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default, BindFlags = BindFlags.RenderTarget | (read ? BindFlags.ShaderResource : BindFlags.None),
        });
        rt = new RenderTargetView(device, tex);
        sr = read ? new ShaderResourceView(device, tex) : null;
    }

    private static void EnsureTargets(int w, int h, int W, int H)
    {
        if (surfTex != null && tw == w && th == h && tW == W && tH == H) return;
        DisposeTargets();
        Target(w, h, Format.R32G32B32A32_Float, out surfTex, out surfRt, out surfSr);
        Target(w, h, Format.R32_Float, out linesTex, out linesRt, out linesSr);
        Target(w, h, Format.R32_Float, out backTex, out backRt, out backSr);
        Target(w, 1, Format.R32G32_Float, out colTex, out colRt, out colSr);
        Target(1, 1, Format.R32G32_Float, out allTex, out allRt, out allSr);
        Target(W, H, Format.R8_UNorm, out outTex, out outRt, out _, false);
        depthTex = new Texture2D(device, new Texture2DDescription
        {
            Width = w, Height = h, MipLevels = 1, ArraySize = 1, Format = Format.D32_Float, SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default, BindFlags = BindFlags.DepthStencil,
        });
        depthView = new DepthStencilView(device, depthTex);
        stage = new Texture2D(device, new Texture2DDescription
        {
            Width = W, Height = H, MipLevels = 1, ArraySize = 1, Format = Format.R8_UNorm, SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging, BindFlags = BindFlags.None, CpuAccessFlags = CpuAccessFlags.Read,
        });
        tw = w; th = h; tW = W; tH = H;
    }

    // ------------------------------------------------------------------ one angle

    private static void View(int w, int h) => ctx.Rasterizer.SetViewport(new RawViewportF { X = 0, Y = 0, Width = w, Height = h, MinDepth = 0, MaxDepth = 1 });
    private static void Constants() { ctx.UpdateSubresource(c, cb); }
    private static void NoInputs() { ctx.PixelShader.SetShaderResources(0, new ShaderResourceView[] { null, null, null, null, null }); }

    private static void Full(PixelShader ps)
    {
        ctx.InputAssembler.InputLayout = null;
        ctx.InputAssembler.PrimitiveTopology = PrimitiveTopology.TriangleList;
        ctx.VertexShader.Set(vsFull); ctx.PixelShader.Set(ps);
        ctx.OutputMerger.SetBlendState(blendOff); ctx.OutputMerger.SetDepthStencilState(depthOff);
    }

    private static ShipWireframe.Picture[] Draw(HullAxes axes, ShipWireframe.TurnView turn, int maxPx, ShipWireframe.Look[] bases)
    {
        ShipSurface.Frame(turn, maxPx, out float cell, out int pad, out int W, out int H, out int S);
        int w = W * S, h = H * S;
        if (w > 8192 || h > 8192) throw new InvalidOperationException("picture too large for the card: " + w + " x " + h);
        EnsureTargets(w, h, W, H);

        // how near and far the ship reaches (cells towards the viewer), for the depth buffer
        double qLo = double.MaxValue, qHi = double.MinValue;
        for (int i = 0; i < 8; i++)
        {
            double q = turn.Dp[0] * ((i & 1) == 0 ? lo[0] : hi[0]) + turn.Dp[1] * ((i & 2) == 0 ? lo[1] : hi[1]) + turn.Dp[2] * ((i & 4) == 0 ? lo[2] : hi[2]);
            qLo = Math.Min(qLo, q); qHi = Math.Max(qHi, q);
        }
        qLo -= 2; qHi += 2;
        float qInv = (float)(1 / (qHi - qLo));
        bool blend = Array.IndexOf(bases, ShipWireframe.Look.Blend) >= 0;

        Array.Clear(c, 0, c.Length);
        c[0] = (float)turn.Ac[0]; c[1] = (float)turn.Ac[1]; c[2] = (float)turn.Ac[2]; c[3] = (float)turn.A0;
        c[4] = (float)turn.Dn[0]; c[5] = (float)turn.Dn[1]; c[6] = (float)turn.Dn[2]; c[7] = (float)turn.D1;
        c[8] = (float)turn.Dp[0]; c[9] = (float)turn.Dp[1]; c[10] = (float)turn.Dp[2]; c[11] = 0;
        c[12] = cell * S; c[13] = pad * S; c[14] = 2f / w; c[15] = 2f / h;
        c[16] = (float)qHi; c[17] = qInv; c[18] = cell; c[19] = 0;
        c[24] = S; c[25] = 0; c[26] = Math.Max(2, (int)(cell * S * 1.2f)); c[27] = ShipSurface.KExposure;
        c[28] = w; c[29] = h; c[30] = ShipSurface.DenseLines; c[31] = 1;
        Constants();
        ctx.VertexShader.SetConstantBuffer(0, cb); ctx.PixelShader.SetConstantBuffer(0, cb);
        NoInputs();

        // 1. the surfaces: depth towards the viewer and the face's direction, nearest wins
        void Surfaces()
        {
            ctx.InputAssembler.InputLayout = surfLayout;
            ctx.InputAssembler.PrimitiveTopology = PrimitiveTopology.TriangleList;
            foreach (var s in surfaces)
            {
                ctx.InputAssembler.SetVertexBuffers(0, new VertexBufferBinding(s.Vb, 12, 0));
                ctx.InputAssembler.SetIndexBuffer(s.Ib, Format.R32_UInt, 0);
                ctx.DrawIndexed(s.Count, 0, 0);
            }
        }
        View(w, h);
        ctx.ClearRenderTargetView(surfRt, new RawColor4(Uncovered, 0, 0, 0));
        ctx.ClearDepthStencilView(depthView, DepthStencilClearFlags.Depth, 1f, 0);
        ctx.OutputMerger.SetTargets(depthView, surfRt);
        ctx.OutputMerger.SetBlendState(blendOff); ctx.OutputMerger.SetDepthStencilState(depthOn);
        ctx.VertexShader.Set(vsSurf); ctx.PixelShader.Set(psSurf);
        ctx.Rasterizer.State = solid;
        Surfaces();
        // the triangles' edges again as lines, a little behind: they close the pin holes the card leaves where triangles
        // meet without sharing corners, and give a triangle smaller than a pixel its pixel (the software drawing's rules)
        c[11] = 0.05f * qInv; Constants();
        ctx.Rasterizer.State = wire;
        Surfaces();
        c[11] = 0; Constants();
        ctx.Rasterizer.State = solid;

        if (blend)
        {
            // the blend look's shading needs the far side too (how thick the ship is), and the nearest and farthest surface
            ctx.ClearRenderTargetView(backRt, new RawColor4(-Uncovered, 0, 0, 0));
            ctx.OutputMerger.SetTargets(backRt);
            ctx.OutputMerger.SetBlendState(blendMin); ctx.OutputMerger.SetDepthStencilState(depthOff);
            ctx.PixelShader.Set(psBack);
            Surfaces();
            Full(psCol);
            View(w, 1); ctx.OutputMerger.SetTargets(colRt);
            ctx.PixelShader.SetShaderResource(0, surfSr);
            ctx.Draw(3, 0);
            View(1, 1); ctx.OutputMerger.SetTargets(allRt);
            ctx.PixelShader.Set(psAll);
            ctx.PixelShader.SetShaderResource(4, colSr);
            ctx.Draw(3, 0);
            NoInputs();
        }

        var pics = new ShipWireframe.Picture[bases.Length];
        for (int li = 0; li < bases.Length; li++)
        {
            var look = bases[li];
            // 2. the lines of this look, added up: those in view, then (fainter) those behind the hull
            View(w, h);
            ctx.ClearRenderTargetView(linesRt, new RawColor4(0, 0, 0, 0));
            ctx.OutputMerger.SetTargets(linesRt);
            ctx.OutputMerger.SetBlendState(blendAdd); ctx.OutputMerger.SetDepthStencilState(depthOff);
            ctx.Rasterizer.State = solid;
            ctx.InputAssembler.InputLayout = lineLayout;
            ctx.InputAssembler.PrimitiveTopology = PrimitiveTopology.LineList;
            ctx.VertexShader.Set(vsLine); ctx.PixelShader.Set(psLine);
            ctx.PixelShader.SetShaderResource(0, surfSr);
            for (int pass = 0; pass < 2; pass++)
            {
                var k = ShipSurface.TurnPass(look, pass == 1);
                if (k == null) continue;
                c[19] = pass; c[20] = k[0]; c[21] = k[1]; c[22] = k[2]; c[23] = k[3]; Constants();
                // each line, then its two ends as points: the card leaves a line's last pixel out and drops a line shorter
                // than a pixel, where the software drawing counts both ends (about a sample and a half more per line)
                for (int ends = 0; ends < 2; ends++)
                {
                    c[31] = ends == 0 ? 1f : 0.75f; Constants();
                    ctx.InputAssembler.PrimitiveTopology = ends == 0 ? PrimitiveTopology.LineList : PrimitiveTopology.PointList;
                    foreach (var l in lineSets)
                    {
                        ctx.InputAssembler.SetVertexBuffers(0, new VertexBufferBinding(l.Vb, ShipSurface.LineFloats * 4, 0));
                        ctx.Draw(l.Count, 0);
                    }
                }
            }

            // 3. the surface's own edges (outline, steps, folds), the look's fill, scaled down through the light curve
            int mode = look == ShipWireframe.Look.Lines ? 0 : look == ShipWireframe.Look.Blend ? 1 : 2;
            c[25] = mode; Constants();
            Full(psFin);
            View(W, H); ctx.OutputMerger.SetTargets(outRt);
            ctx.PixelShader.SetShaderResources(0, surfSr, linesSr, backSr, allSr);
            ctx.Rasterizer.State = scissor;
            // the blend look's shadows look a long way back per pixel: drawn in strips, so no one call holds the card long
            long work = mode == 1 ? (long)w * h * (long)c[26] : 0;
            int strips = (int)Math.Max(1, Math.Min(H, work / 40000000 + 1));
            for (int s = 0; s < strips; s++)
            {
                ctx.Rasterizer.SetScissorRectangle(0, s * H / strips, W, (s + 1) * H / strips);
                ctx.Draw(3, 0);
                if (strips > 1) ctx.Flush();
            }
            ctx.Rasterizer.State = solid;
            NoInputs();
            ctx.OutputMerger.SetTargets((RenderTargetView)null);

            ctx.CopyResource(outTex, stage);
            var a = new byte[W * H];
            var box = ctx.MapSubresource(stage, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.None);
            try { for (int y = 0; y < H; y++) Marshal.Copy(box.DataPointer + y * box.RowPitch, a, y * W, W); }
            finally { ctx.UnmapSubresource(stage, 0); }
            pics[li] = new ShipWireframe.Picture { View = ShipWireframe.Side.Side, Axes = axes, W = W, H = H, Cell = cell, Pad = pad, At = turn, A = a };
        }
        // the large snapshot's pictures are a hundred megabytes on the card: not kept
        if (maxPx > 1400) DisposeTargets();
        return pics;
    }

    // ------------------------------------------------------------------ the shaders

    private static string F(float v) => v.ToString("R", CultureInfo.InvariantCulture);

    private static string Source() =>
        "#define SIL " + F(ShipSurface.KSil) + "\n#define STEP " + F(ShipSurface.KStep) + "\n#define FOLD " + F(ShipSurface.KFold) + "\n#define FILL " + F(ShipSurface.KFill) +
        "\n#define STEPCELLS " + F(ShipSurface.KStepCells) + "\n#define FOLDDOT " + F(ShipSurface.KFoldDot) + "\n#define BIAS " + F(ShipSurface.KBias) +
        "\n#define THINCELLS " + F(ShipSurface.KThinCells) + "\n" + @"
cbuffer C : register(b0)
{
    float4 Ac;      // across the picture (grid cells), w: the cell at the left edge
    float4 Dn;      // up the picture, w: the cell at the top edge
    float4 Dp;      // towards the viewer, w: pushed back this far in the depth buffer
    float4 Frame;   // pixels per cell, margin, 2 / width, 2 / height (all of the picture as drawn, before scaling down)
    float4 Depth;   // nearest depth, 1 / depth range, pixels per cell of the finished picture, 1 = the lines behind the hull
    float4 KindW;   // line strength by kind (plate, model, box), w: 1 = only fittings on the outside
    float4 Fin;     // samples per pixel each way, look (0 lines, 1 blend, 2 x-ray), how far a shadow reaches, exposure
    float4 Size;    // width, height as drawn; the most line per pixel before a model's lines are drawn fainter; w: strength of this draw
};
Texture2D<float4> Surf : register(t0);      // depth towards the viewer (cells; -1e30 = nothing), the face's direction
Texture2D<float> LinesT : register(t1);
Texture2D<float2> ColT : register(t4);
Texture2D<float> BackT : register(t2);
Texture2D<float2> AllT : register(t3);

float4 Place(float3 p, out float q)
{
    float a = dot(Ac.xyz, p), d = dot(Dn.xyz, p);
    q = dot(Dp.xyz, p);
    float px = Frame.y + (a - Ac.w + 0.5) * Frame.x, py = Frame.y + (Dn.w - d + 0.5) * Frame.x;
    return float4(px * Frame.z - 1, 1 - py * Frame.w, (Depth.x - q) * Depth.y, 1);
}

struct SV { float4 pos : SV_Position; float3 g : TEXCOORD0; float q : TEXCOORD1; };
SV VSurf(float3 p : POSITION)
{
    SV o; o.pos = Place(p, o.q); o.pos.z += Dp.w; o.g = p; return o;
}
float4 PSurf(SV i) : SV_Target
{
    // the face's direction from how the grid position changes across the screen: flat per triangle, and nothing
    // (no fold is found there) along a triangle's edge drawn as a line
    float3 dx = ddx(i.g), dy = ddy(i.g), n = cross(dx, dy);
    float l = length(n);
    float3 v = float3(0, 0, 0);
    if (l > 1e-3 * length(dx) * length(dy) && l > 0)
    {
        v = float3(dot(Ac.xyz, n), dot(Dn.xyz, n), dot(Dp.xyz, n)) / l;
        if (v.z < 0) v = -v;
    }
    return float4(i.q, v);
}
float4 PBack(SV i) : SV_Target { return float4(i.q, 0, 0, 0); }

struct LV { float4 pos : SV_Position; float q : TEXCOORD0; float w : TEXCOORD1; };
LV VLine(float3 p : POSITION, float3 a : TEXCOORD0)
{
    LV o; o.pos = Place(p, o.q);
    float w = a.x < 0.5 ? KindW.x : a.x < 1.5 ? KindW.y : KindW.z;
    if (KindW.w > 0.5 && a.z < 0.5) w = 0;
    if (a.y > 0)
    {
        float dens = a.y / Depth.z;
        if (dens > Size.z) w *= max(0.06, Size.z / dens);
    }
    o.w = w * Size.w;
    if (w <= 0) o.pos = float4(2, 2, 2, 1);
    return o;
}
float4 PLine(LV i) : SV_Target
{
    float d = Surf.Load(int3(int2(i.pos.xy), 0)).x;
    bool hidden = i.q < d - BIAS;
    if (hidden != (Depth.w > 0.5)) discard;
    return float4(i.w, 0, 0, 0);
}

float4 VFull(uint id : SV_VertexID) : SV_Position
{
    return float4(id == 1 ? 3.0 : -1.0, id == 2 ? 3.0 : -1.0, 0, 1);
}

// the nearest and farthest surface in view: down each column, then along the row of columns
float4 PCol(float4 pos : SV_Position) : SV_Target
{
    int x = (int)pos.x, n = (int)Size.y;
    float lo = 1e30, hi = -1e30;
    [loop] for (int y = 0; y < n; y++)
    {
        float q = Surf.Load(int3(x, y, 0)).x;
        if (q > -1e29) { lo = min(lo, q); hi = max(hi, q); }
    }
    return float4(lo, hi, 0, 0);
}
float4 PAll(float4 pos : SV_Position) : SV_Target
{
    int n = (int)Size.x;
    float lo = 1e30, hi = -1e30;
    [loop] for (int x = 0; x < n; x++)
    {
        float2 q = ColT.Load(int3(x, 0, 0));
        lo = min(lo, q.x); hi = max(hi, q.y);
    }
    return float4(lo, hi, 0, 0);
}

// the outline (the ship against space), a step (the surface drops away) or a fold, between a pixel and its neighbour
float Edge(float4 c, int2 p, int2 o, int2 size)
{
    int2 n = p + o;
    if (n.x < 0 || n.y < 0 || n.x >= size.x || n.y >= size.y) return 0;
    float4 m = Surf.Load(int3(n, 0));
    bool ci = c.x > -1e29, cj = m.x > -1e29;
    if (ci != cj) return SIL;
    if (!ci) return 0;
    float dd = c.x - m.x;
    if (abs(dd) > STEPCELLS) return dd > 0 ? STEP : STEP * 0.35;
    if (dot(c.yzw, c.yzw) < 0.25 || dot(m.yzw, m.yzw) < 0.25) return 0;
    float dt = dot(c.yzw, m.yzw);
    if (dt < FOLDDOT) return FOLD * min(1, (FOLDDOT - dt) / 0.25 + 0.35) * 0.6;
    return 0;
}

float4 PFin(float4 pos : SV_Position) : SV_Target
{
    int S = (int)Fin.x, mode = (int)Fin.y, reach = (int)Fin.z;
    int2 size = int2(Size.xy);
    int2 o = int2(pos.xy) * S;
    float2 mm = float2(0, 1);
    if (mode == 1) mm = AllT.Load(int3(0, 0, 0));
    float sum = 0;
    [loop] for (int j = 0; j < S; j++)
    {
        [loop] for (int i = 0; i < S; i++)
        {
            int2 p = o + int2(i, j);
            float4 c = Surf.Load(int3(p, 0));
            float acc = LinesT.Load(int3(p, 0));
            acc += Edge(c, p, int2(1, 0), size) + Edge(c, p, int2(-1, 0), size) + Edge(c, p, int2(0, 1), size) + Edge(c, p, int2(0, -1), size);
            if (c.x > -1e29)
            {
                if (mode == 0) acc += FILL;
                else if (mode == 1)
                {
                    // higher surfaces lighter, a shadow below each step (lit from the top left), thin parts fainter
                    float q = c.x, t = (q - mm.x) / max(1, mm.y - mm.x);
                    bool shadow = false;
                    [loop] for (int k = 1; k <= reach; k++)
                    {
                        int2 n = p - int2(k, k);
                        if (n.x < 0 || n.y < 0) break;
                        float dq = Surf.Load(int3(n, 0)).x;
                        if (dq > -1e29 && dq - q > STEPCELLS + k / Frame.x * 0.6) { shadow = true; break; }
                    }
                    float thin = saturate((THINCELLS - (q - BackT.Load(int3(p, 0)))) / (THINCELLS - 0.5));
                    acc += (shadow ? FILL * 0.1 : FILL * (0.25 + 0.8 * t)) * (1 - 0.8 * thin);
                }
            }
            sum += acc;
        }
    }
    float v = 1 - exp(-Fin.w * sum / (S * S) * 2);
    return float4(v, v, v, v);
}
";
}
