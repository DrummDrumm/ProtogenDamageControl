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
    ///       "Suit HUD settings (Ctrl+Alt+S)",               // where the player moves your areas (optional)
    ///       MyTemporaryAreas,                               // ones that come and go (optional)
    ///       MoveArea);                                      // lets Virtual Displays' HUD tab move and resize them (optional)
    ///   hudAreas.Load();                                    // once, in your plugin's Init (a world needn't be loaded)
    ///   ...
    ///   foreach (var a in hudAreas.Others()) { /* outline a.Item3 in your preview, labelled a.Item1 + ": " + a.Item2;
    ///                                            dashed if a.Item6 (temporary) */ }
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
    /// Temporary areas (optional): the same as MyAreas, for parts that only come up for a while (a picture-in-picture while
    /// targeting or docking). Report them where they'll go even while they're not up (visible false then), so the player
    /// can see where they'll appear. Previews draw them dashed. Others() marks them with Item6 = true.
    ///
    /// Move (optional): MoveArea(name, rect) puts your area with that name (as MyAreas or MyTemporaryAreas gave it, without
    /// any "|where" part) at rect, the same fractions of the display, and saves it as if the player had moved it in your own
    /// settings. Keep it on the display and at your own size limits; ignore names you don't know. Virtual Displays' HUD tab,
    /// where the player lays out the whole HUD, drags and resizes other plugins' areas through it (Move / CanMove).
    /// Each plugin's own settings preview should be the whole display with its own parts drawn as they look, draggable and
    /// resizable there, and the other plugins' areas as outlines.
    ///
    /// The game's own HUD (toolbar, status plates, chat) is reported under the owner "Game HUD" by HudAreasVanilla.cs, if a
    /// plugin carries it; previews may draw it in grey.
    ///
    /// Settings (optional): a short phrase telling the player where your areas are moved: your settings window and how to
    /// open it. Others() gives it with each area; "" if the plugin didn't say. One area moved somewhere else (another
    /// plugin's window you report for it) can say so after a '|' in its name: "Target View window|Target View settings".
    ///
    /// How: the plugins meet in the AppDomain, as the shared cursor does. Key <see cref="Key"/> holds a
    /// Dictionary&lt;string, object[]&gt; by owner, each value { int version, Func&lt;List&lt;MyTuple&lt;string, Vector4, bool&gt;&gt;&gt;
    /// areas, string settings, Func (same type) temporary areas or null, Action&lt;string, Vector4&gt; move or null }; lock the dictionary to use it. Readers call the areas when they need them, so nothing goes
    /// stale and there's no message handler to leak.
    /// </summary>
    public class HudAreasApi
    {
        public const string Key = "Protogen.Hud.Areas";
        public const int Version = 1;

        private readonly string owner;
        private readonly Func<List<MyTuple<string, Vector4, bool>>> mine;
        private readonly string settings;
        private readonly Func<List<MyTuple<string, Vector4, bool>>> temporary;
        private readonly Action<string, Vector4> move;

        public HudAreasApi(string owner, Func<List<MyTuple<string, Vector4, bool>>> areas, string settings = null,
            Func<List<MyTuple<string, Vector4, bool>>> temporary = null, Action<string, Vector4> move = null)
        {
            this.owner = owner ?? "";
            mine = areas;
            this.settings = settings ?? "";
            this.temporary = temporary;
            this.move = move;
        }

        /// <summary>Whether that plugin lets others move and resize its areas.</summary>
        public static bool CanMove(string owner) => Mover(owner) != null;

        /// <summary>
        /// Asks that plugin to put its area (name as Others() gave it) at rect, fractions of the display. False if it doesn't
        /// take moves or failed. Others() shows the new place at its next refresh.
        /// </summary>
        public bool Move(string owner, string name, Vector4 rect)
        {
            var f = Mover(owner);
            if (f == null) return false;
            try { f(name, rect); }
            catch { return false; }
            last = null;
            return true;
        }

        private static Action<string, Vector4> Mover(string owner)
        {
            var table = Table();
            if (table == null || owner == null) return null;
            object[] v;
            lock (table) if (!table.TryGetValue(owner, out v)) return null;
            return v != null && v.Length > 4 ? v[4] as Action<string, Vector4> : null;
        }

        /// <summary>Whether some plugin has put areas in the table under this owner.</summary>
        public static bool Has(string owner)
        {
            var table = Table();
            if (table == null || owner == null) return false;
            lock (table) return table.ContainsKey(owner);
        }

        /// <summary>Puts your areas in the shared table (again, if you load twice).</summary>
        public void Load()
        {
            var table = Table();
            if (table == null || owner.Length == 0) return;
            lock (table) table[owner] = new object[] { Version, mine, settings, temporary, move };
        }

        public void Unload()
        {
            var table = Table();
            if (table == null) return;
            lock (table) table.Remove(owner);
        }

        /// <summary>How often Others() asks the plugins again; in between it gives the list it got last time.</summary>
        public const double RefreshSeconds = 0.25;
        private List<MyTuple<string, string, Vector4, bool, string, bool>> last;
        private DateTime lastAt;

        /// <summary>
        /// The other plugins' areas: (owner, name, rect, visible, settings: where to move it or "", temporary). A plugin whose
        /// areas fail is left out. Fine to call every frame from a preview: the plugins are asked at most four times a second
        /// (<see cref="RefreshSeconds"/>), and the same list is given back in between, so don't change it.
        /// </summary>
        public List<MyTuple<string, string, Vector4, bool, string, bool>> Others()
        {
            var now = DateTime.UtcNow;
            if (last != null && now >= lastAt && (now - lastAt).TotalSeconds < RefreshSeconds) return last;
            lastAt = now;
            var list = new List<MyTuple<string, string, Vector4, bool, string, bool>>();
            last = list;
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
                string where = kv.Value.Length > 2 ? kv.Value[2] as string ?? "" : "";
                Add(list, kv.Key, kv.Value[1] as Func<List<MyTuple<string, Vector4, bool>>>, where, false);
                if (kv.Value.Length > 3) Add(list, kv.Key, kv.Value[3] as Func<List<MyTuple<string, Vector4, bool>>>, where, true);
            }
            return list;
        }

        private static void Add(List<MyTuple<string, string, Vector4, bool, string, bool>> list, string owner,
            Func<List<MyTuple<string, Vector4, bool>>> f, string where, bool temp)
        {
            if (f == null) return;
            List<MyTuple<string, Vector4, bool>> areas;
            try { areas = f(); } catch { return; }
            if (areas == null) return;
            foreach (var a in areas)
            {
                string name = a.Item1 ?? "", moved = where;
                int bar = name.IndexOf('|');
                if (bar >= 0) { moved = name.Substring(bar + 1).Trim(); name = name.Substring(0, bar).Trim(); }
                list.Add(MyTuple.Create(owner, name, a.Item2, a.Item3, moved, temp));
            }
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
