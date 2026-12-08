using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sandbox.Game.GUI;
using Sandbox.Game.Gui;
using Sandbox.Game.World;
using Sandbox.Graphics;
using Sandbox.Graphics.GUI;
using VRage;
using VRage.Game.ObjectBuilders.Definitions;
using VRage.Utils;
using VRageMath;

namespace ProtogenHullView
{
    /// <summary>
    /// The game's own HUD parts as shared HUD areas (see HudAreasApi.cs), under the owner "Game HUD": the toolbar, the status
    /// plates, the gravity indicator, chat, the block info and the objectives, read from the HUD as it is now, so a modded HUD
    /// or another HUD scale reads right. Copy it beside HudAreasApi.cs and change the namespace; call Load() once in your
    /// plugin's Init. Only the first plugin to load it puts it in the table, so the game's parts are listed once however many
    /// plugins carry it. There's nothing to show until a world is loaded (the HUD isn't made before).
    /// </summary>
    public static class HudAreasVanilla
    {
        public const string Owner = "Game HUD";
        private static HudAreasApi api;

        public static void Load()
        {
            if (api != null || HudAreasApi.Has(Owner)) return;
            api = new HudAreasApi(Owner, Areas, "the game's own HUD: it can't be moved (Tab shows or hides it)");
            api.Load();
        }

        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static FieldInfo statControlsField, bindingsField, builderField;
        private static readonly Dictionary<string, FieldInfo> controlFields = new Dictionary<string, FieldInfo>();

        private static List<MyTuple<string, Vector4, bool>> Areas()
        {
            var list = new List<MyTuple<string, Vector4, bool>>();
            var hud = MyGuiScreenHudSpace.Static;
            var full = MyGuiManager.GetFullscreenRectangle();
            if (hud == null || MySession.Static == null || full.Width <= 0 || full.Height <= 0) return list;
            bool hudOn = MyHud.IsVisible && !MyHud.MinimalHud;

            // the status plates: each group of stat controls, as far as its pictures and bars reach
            var groups = new List<MyTuple<string, RectangleF, bool, bool>>();
            try
            {
                statControlsField ??= typeof(MyGuiScreenHudSpace).GetField("m_statControls", Any);
                bindingsField ??= typeof(MyStatControls).GetField("m_bindings", Any);
                builderField ??= typeof(MyStatControls).GetField("m_objectBuilder", Any);
                if (statControlsField?.GetValue(hud) is IEnumerable controls)
                    foreach (MyStatControls sc in controls)
                    {
                        if (sc == null || !(bindingsField?.GetValue(sc) is IEnumerable bindings)) continue;
                        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                        string background = null, first = null;
                        foreach (var b in bindings)
                        {
                            var t = b.GetType();
                            var control = t.GetField("Control", Any)?.GetValue(b) as IMyStatControl;
                            if (control == null || control.GetType().Name.IndexOf("Text", StringComparison.Ordinal) >= 0) continue;
                            if (t.GetField("Style", Any)?.GetValue(b) is MyObjectBuilder_ImageStatVisualStyle image)
                            {
                                string tex = image.Texture.String;
                                first ??= tex;
                                if (background == null && image.Category == VisualStyleCategory.Background) background = tex;
                            }
                            x0 = Math.Min(x0, control.Position.X); y0 = Math.Min(y0, control.Position.Y);
                            x1 = Math.Max(x1, control.Position.X + control.Size.X); y1 = Math.Max(y1, control.Position.Y + control.Size.Y);
                        }
                        if (x1 <= x0 || y1 <= y0) continue;
                        bool shown = false;
                        try { shown = (builderField?.GetValue(sc) as MyObjectBuilder_StatControls)?.VisibleCondition?.Eval() ?? false; } catch { }
                        string name = PlateName(background ?? first);
                        groups.Add(MyTuple.Create(name, new RectangleF(x0, y0, x1 - x0, y1 - y0), shown, background != null));
                    }
            }
            catch { }
            // a group inside a plate (the suit's bars) is part of that plate; of two plates in one place, keep the one showing
            for (int i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                bool skip = false;
                for (int j = 0; j < groups.Count && !skip; j++)
                {
                    if (j == i) continue;
                    var o = groups[j];
                    if (!g.Item4 && o.Item4 && Inside(g.Item2, o.Item2)) skip = true;
                    else if (g.Item1 == o.Item1 && !g.Item3 && o.Item3) skip = true;
                    else if (g.Item1 == o.Item1 && g.Item3 == o.Item3 && j < i) skip = true;
                }
                if (!skip) Add(list, g.Item1, g.Item2, hudOn && g.Item3, full);
            }

            Control(list, hud, "m_toolbarControl", "Toolbar", hudOn, full);
            Control(list, hud, "m_chatControl", "Chat", true, full);
            Control(list, hud, "m_blockInfo", "Block info", hudOn, full);
            Control(list, hud, "m_questlogControl", "Objectives", hudOn, full);

            try
            {
                var g = MyHud.HudDefinition?.GravityIndicator;
                if (g != null)
                {
                    float scale = MyHud.HudDefinition.CustomUIScale ?? MyGuiManager.GetSafeScreenScale();
                    var size = g.SizePx * scale;
                    var pos = MyUtils.AlignCoord(g.OffsetPx * scale, new Vector2(full.Width, full.Height), g.OriginAlign);
                    bool shown = false;
                    try { shown = g.VisibleCondition == null || g.VisibleCondition.Eval(); } catch { }
                    Add(list, "Gravity indicator", new RectangleF(full.X + pos.X, full.Y + pos.Y, size.X, size.Y), hudOn && shown, full);
                }
            }
            catch { }
            return list;
        }

        private static string PlateName(string texture)
        {
            switch (texture)
            {
                case "LeftPlate": return "Suit status";
                case "CenterPlate":
                case "CenterPlateController": return "Inventory and air";
                case "RightPlate": return "Ship status";
                case "Suffocating":
                case "HealthLow":
                case "Capacity": return "Warnings";
                default: return "Status";
            }
        }

        private static bool Inside(RectangleF a, RectangleF b) =>
            a.X >= b.X - 4 && a.Y >= b.Y - 4 && a.X + a.Width <= b.X + b.Width + 4 && a.Y + a.Height <= b.Y + b.Height + 4;

        private static void Control(List<MyTuple<string, Vector4, bool>> list, MyGuiScreenHudSpace hud, string field, string name, bool hudOn,
            Rectangle full)
        {
            try
            {
                if (!controlFields.TryGetValue(field, out var fi)) controlFields[field] = fi = typeof(MyGuiScreenHudSpace).GetField(field, Any);
                if (!(fi?.GetValue(hud) is MyGuiControlBase c)) return;
                var tl = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(c.GetPositionAbsoluteTopLeft());
                var br = MyGuiManager.GetScreenCoordinateFromNormalizedCoordinate(c.GetPositionAbsoluteTopLeft() + c.Size);
                Add(list, name, new RectangleF(tl.X, tl.Y, br.X - tl.X, br.Y - tl.Y), hudOn && c.Visible, full);
            }
            catch { }
        }

        /// <summary>A rectangle in screen pixels as fractions of the display, kept on it; left out if nothing of it is.</summary>
        private static void Add(List<MyTuple<string, Vector4, bool>> list, string name, RectangleF px, bool visible, Rectangle full)
        {
            float x0 = MathHelper.Clamp((px.X - full.X) / full.Width, 0, 1), y0 = MathHelper.Clamp((px.Y - full.Y) / full.Height, 0, 1);
            float x1 = MathHelper.Clamp((px.X + px.Width - full.X) / full.Width, 0, 1), y1 = MathHelper.Clamp((px.Y + px.Height - full.Y) / full.Height, 0, 1);
            if (x1 - x0 < 0.003f || y1 - y0 < 0.003f) return;
            list.Add(MyTuple.Create(name, new Vector4(x0, y0, x1 - x0, y1 - y0), visible));
        }
    }
}
