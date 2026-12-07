using System;
using System.Collections.Generic;
using VRage;
using VRageMath;

namespace ProtogenHullView
{
    /// <summary>
    /// Shared HUD areas: each Protogen Systems plugin tells the others where it draws on the HUD, so a settings window can
    /// show them as outlines while the player places its own panels, and the player can keep them apart. Copy this file into
    /// your plugin and change the namespace. It needs no other plugin to be loaded and runs on the player's PC only.
    ///
    /// Use:
    ///   hudAreas = new HudAreasApi("Suit HUD", MyAreas,     // your name, as players know it
    ///       "Suit HUD settings (Ctrl+Alt+S)");              // where the player moves your areas (optional)
    ///   hudAreas.Load();                                    // once, in your plugin's Init (a world needn't be loaded)
    ///   ...
    ///   foreach (var a in hudAreas.Others()) { /* outline a.Item3 in your preview, labelled a.Item1 + ": " + a.Item2 */ }
    ///   hudAreas.Unload();                                  // in your plugin's Dispose (optional)
    ///
    /// MyAreas returns your areas now: (name, rect, visible).
    /// - Name: what the player knows it as ("Suit status", "Panel 2 - Ship console", "Docking PiP").
    /// - Rect: x, y, width, height as fractions of MyGuiManager.GetFullscreenRectangle() (0..1 from its top-left), after your
    ///   own fitting, so any resolution reads the same. Don't report something drawn over the whole display (a full-screen
    ///   camera): it covers everything else while it's up, so there's nothing to keep clear of it. Previews skip any area
    ///   covering 90% of the display or more.
    /// - Visible: drawn right now (true), or set up but hidden right now (false: switched off, not in a seat, waiting for a
    ///   docking, no world loaded). Leave out what can't show at all, and parts that move about.
    /// It's called when another plugin asks (a settings window drawing its preview), not every frame, and may be called in
    /// the main menu with no world loaded. Keep it cheap and don't let it throw.
    ///
    /// Settings (optional): a short phrase telling the player where your areas are moved: your settings window and how to
    /// open it. Others() gives it with each area; "" if the plugin didn't say.
    ///
    /// How: the plugins meet in the AppDomain, as the shared cursor does. Key <see cref="Key"/> holds a
    /// Dictionary&lt;string, object[]&gt; by owner, each value { int version, Func&lt;List&lt;MyTuple&lt;string, Vector4, bool&gt;&gt;&gt;
    /// areas, string settings }; lock the dictionary to use it. Readers call the areas when they need them, so nothing goes
    /// stale and there's no message handler to leak.
    /// </summary>
    public class HudAreasApi
    {
        public const string Key = "Protogen.Hud.Areas";
        public const int Version = 1;

        private readonly string owner;
        private readonly Func<List<MyTuple<string, Vector4, bool>>> mine;
        private readonly string settings;

        public HudAreasApi(string owner, Func<List<MyTuple<string, Vector4, bool>>> areas, string settings = null)
        {
            this.owner = owner ?? "";
            mine = areas;
            this.settings = settings ?? "";
        }

        /// <summary>Puts your areas in the shared table (again, if you load twice).</summary>
        public void Load()
        {
            var table = Table();
            if (table == null || owner.Length == 0) return;
            lock (table) table[owner] = new object[] { Version, mine, settings };
        }

        public void Unload()
        {
            var table = Table();
            if (table == null) return;
            lock (table) table.Remove(owner);
        }

        /// <summary>
        /// The other plugins' areas now: (owner, name, rect, visible, settings: where to move it, or ""). A plugin whose areas
        /// fail is left out.
        /// </summary>
        public List<MyTuple<string, string, Vector4, bool, string>> Others()
        {
            var list = new List<MyTuple<string, string, Vector4, bool, string>>();
            var table = Table();
            if (table == null) return list;
            KeyValuePair<string, object[]>[] entries;
            lock (table)
            {
                entries = new KeyValuePair<string, object[]>[table.Count];
                ((ICollection<KeyValuePair<string, object[]>>)table).CopyTo(entries, 0);
            }
            foreach (var kv in entries)
            {
                if (kv.Key == owner || kv.Value == null || kv.Value.Length < 2) continue;
                var f = kv.Value[1] as Func<List<MyTuple<string, Vector4, bool>>>;
                if (f == null) continue;
                string where = kv.Value.Length > 2 ? kv.Value[2] as string ?? "" : "";
                List<MyTuple<string, Vector4, bool>> areas;
                try { areas = f(); } catch { continue; }
                if (areas == null) continue;
                foreach (var a in areas) list.Add(MyTuple.Create(kv.Key, a.Item1, a.Item2, a.Item3, where));
            }
            return list;
        }

        private static Dictionary<string, object[]> Table()
        {
            try
            {
                var domain = AppDomain.CurrentDomain;
                lock (domain)
                {
                    var table = domain.GetData(Key) as Dictionary<string, object[]>;
                    if (table == null)
                    {
                        table = new Dictionary<string, object[]>();
                        domain.SetData(Key, table);
                    }
                    return table;
                }
            }
            catch { return null; }
        }
    }
}
