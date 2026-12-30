using System;
using System.Collections.Generic;
using System.IO;
using VRage.FileSystem;

namespace ProtogenHullView;

/// <summary>
/// Reads a block's 3D model (the game's .mwm file, from the game's Content folder or a mod you have) and keeps only its
/// feature edges: the lines where the surface folds or ends, which is what a wireframe drawing shows. Read-only, on your PC.
/// The format follows the game's own MyModelImporter (tag index, "Vertices" as packed half floats, "MeshParts" index lists).
/// </summary>
public sealed class MwmMesh
{
    /// <summary>Edges as pairs of points in the model's own space (metres, X right, Y up, Z back).</summary>
    public readonly List<(float X, float Y, float Z)> A = new List<(float, float, float)>(), B = new List<(float, float, float)>();
    public int Triangles;
    /// <summary>All the edges' lengths together (metres), and the mean area of the model's box's three faces (square metres):
    /// how crowded its lines are, so a very detailed model can be drawn fainter and not as a solid patch.</summary>
    public float Length, FaceArea;
    public int Count => A.Count;
    /// <summary>The surface: welded corner points (x, y, z each) and triangles (three corner numbers each), glass left out.</summary>
    public float[] Pos = new float[0];
    public int[] Tri = new int[0];

    private static readonly Dictionary<string, MwmMesh> cache = new Dictionary<string, MwmMesh>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The model's edges, read once per file. Null if it can't be read.</summary>
    public static MwmMesh Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        lock (cache)
        {
            if (cache.TryGetValue(path, out var m)) return m;
            try { var file = Find(path); m = file != null ? Read(file) : null; } catch { m = null; }
            cache[path] = m;
            return m;
        }
    }

    /// <summary>
    /// The file a game or mod path means, or null if there's none. Definitions write their paths with backslashes and in any
    /// case: Windows takes them as they are, on Linux (case-sensitive, '/') each folder's real name is looked up. What that
    /// misses (the C:\ style mod paths of the native Linux build) the game's own file system finds, as Virtual Displays does.
    /// </summary>
    public static string Find(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        char sep = Path.DirectorySeparatorChar;
        string native = path.Replace('\\', sep).Replace('/', sep);
        if (File.Exists(native)) return native;
        return sep == '\\' ? null : FindByName(native) ?? FromGame(path);
    }

    /// <summary>
    /// A full path, also in Windows' "C:\" form, which the native Linux build keeps for mod paths and which Path.IsPathRooted
    /// doesn't count as rooted there. On Windows the same as Path.IsPathRooted for these paths.
    /// </summary>
    public static bool Rooted(string path) =>
        !string.IsNullOrEmpty(path) && (Path.IsPathRooted(path) ||
        path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/'));

    /// <summary>The real file the game's file system opens for a path, or the path itself if it opens one that isn't a plain file.</summary>
    private static string FromGame(string path)
    {
        try
        {
            if (!MyFileSystem.FileExists(path)) return null;
            using var s = MyFileSystem.OpenRead(path);
            return s == null ? null : s is FileStream f && File.Exists(f.Name) ? f.Name : path;
        }
        catch { return null; }
    }

    private static string FindByName(string path)
    {
        char sep = Path.DirectorySeparatorChar;
        string at = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(at)) return null;
        foreach (var part in path.Substring(at.Length).Split(new[] { sep }, StringSplitOptions.RemoveEmptyEntries))
        {
            string next = Path.Combine(at, part);
            if (!File.Exists(next) && !Directory.Exists(next))
            {
                next = null;
                if (Directory.Exists(at))
                    foreach (var entry in Directory.EnumerateFileSystemEntries(at))
                        if (string.Equals(Path.GetFileName(entry), part, StringComparison.OrdinalIgnoreCase)) { next = entry; break; }
                if (next == null) return null;
            }
            at = next;
        }
        return File.Exists(at) ? at : null;
    }

    private static byte[] Bytes(string path)
    {
        if (File.Exists(path)) return File.ReadAllBytes(path);
        using var file = MyFileSystem.OpenRead(path) ?? throw new FileNotFoundException(path);
        using var all = new MemoryStream();
        file.CopyTo(all);
        return all.ToArray();
    }

    public static void ClearCache() { lock (cache) cache.Clear(); }

    private static MwmMesh Read(string path, int depth = 0)
    {
        using var r = new BinaryReader(new MemoryStream(Bytes(path)));
        r.ReadString();                                   // "Debug"
        int n = r.ReadInt32(); int version = 0;
        for (int i = 0; i < n; i++)
        {
            var s = r.ReadString();
            if (i == 0 && s.StartsWith("Version:")) int.TryParse(s.Substring(8), out version);
        }
        if (version < 1066002) return ReadOld(r, version);   // old files (older mods): no tag index, the parts follow in a set order
        var index = new Dictionary<string, int>();
        int tags = r.ReadInt32();
        for (int i = 0; i < tags; i++) { var k = r.ReadString(); index[k] = r.ReadInt32(); }
        if (!index.TryGetValue("Vertices", out int vAt) || !index.TryGetValue("MeshParts", out int pAt))
        {
            // newer game models keep the geometry in another file (Camera.mwm -> Models\Cubes\large\Camera_LOD0)
            if (depth > 2 || !index.TryGetValue("GeometryDataAsset", out int gAt)) return null;
            r.BaseStream.Seek(gAt, SeekOrigin.Begin); r.ReadString();
            string asset = r.ReadString().Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
            if (asset.Length == 0) return null;
            if (!asset.EndsWith(".mwm", StringComparison.OrdinalIgnoreCase)) asset += ".mwm";
            // beside this file, else from the folder that holds this file's Models folder
            string from = path.Replace('\\', Path.DirectorySeparatorChar);
            string beside = Find(Path.Combine(Path.GetDirectoryName(from) ?? "", Path.GetFileName(asset)));
            if (beside != null) return Read(beside, depth + 1);
            int at = from.LastIndexOf(Path.DirectorySeparatorChar + "Models" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            string rooted = at < 0 ? null : Find(Path.Combine(from.Substring(0, at), asset));
            return rooted != null ? Read(rooted, depth + 1) : null;
        }

        r.BaseStream.Seek(vAt, SeekOrigin.Begin); r.ReadString();
        long vData = r.BaseStream.Position;
        r.BaseStream.Seek(pAt, SeekOrigin.Begin); r.ReadString();
        return Build(r, version, vData, r.BaseStream.Position);
    }

    /// <summary>An old model file: dummies, vertices, normals, texture coordinates and so on, one after another.</summary>
    private static MwmMesh ReadOld(BinaryReader r, int version)
    {
        void Skip(long n) => r.BaseStream.Seek(n, SeekOrigin.Current);
        r.ReadString();                                   // "Dummies"
        int nd = r.ReadInt32();
        for (int i = 0; i < nd; i++)
        {
            r.ReadString(); Skip(64);
            int nc = r.ReadInt32();
            for (int k = 0; k < nc; k++) { r.ReadString(); r.ReadString(); }
        }
        r.ReadString();                                   // "Vertices"
        long vData = r.BaseStream.Position;
        Skip(8L * r.ReadInt32());
        for (int i = 0; i < 5; i++) { r.ReadString(); Skip(4L * r.ReadInt32()); }   // normals, texcoords, binormals, tangents, texcoords 2
        foreach (int size in new[] { 1, 4, 4, 1, 1, 4, 4, 24, 16, 1 }) { r.ReadString(); Skip(size); }   // scale flags, bounds, winding
        r.ReadString();                                   // "MeshParts"
        return Build(r, version, vData, r.BaseStream.Position);
    }

    private static MwmMesh Build(BinaryReader r, int version, long vData, long pData)
    {
        r.BaseStream.Seek(vData, SeekOrigin.Begin);
        int nv = r.ReadInt32();
        var v = new (float X, float Y, float Z)[nv];
        for (int i = 0; i < nv; i++)
        {
            ulong p = r.ReadUInt64();
            float x = Half((ushort)p), y = Half((ushort)(p >> 16)), z = Half((ushort)(p >> 32)), w = Half((ushort)(p >> 48));
            v[i] = (x * w, y * w, z * w);
        }

        r.BaseStream.Seek(pData, SeekOrigin.Begin);
        var tris = new List<int>();
        int parts = r.ReadInt32();
        for (int i = 0; i < parts; i++)
        {
            r.ReadInt32();                                // material hash
            if (version < 1052001) r.ReadInt32();
            int ni = r.ReadInt32();
            int start = tris.Count;
            for (int k = 0; k < ni; k++) tris.Add(r.ReadInt32());
            bool glass = false;
            if (r.ReadBoolean() && !SkipMaterial(r, version, out glass)) break;
            if (glass) tris.RemoveRange(start, tris.Count - start);   // glass is see-through: no lines
        }
        var m = new MwmMesh { Triangles = tris.Count / 3 };
        Edges(v, tris, m);
        return m;
    }

    private static bool SkipMaterial(BinaryReader r, int version, out bool glass)
    {
        glass = false;
        r.ReadString();                                   // material name
        if (version < 1052002) { r.ReadString(); r.ReadString(); }
        else { int n = r.ReadInt32(); for (int i = 0; i < n; i++) { r.ReadString(); r.ReadString(); } }
        if (version >= 1068001) { int n = r.ReadInt32(); for (int i = 0; i < n; i++) { r.ReadString(); r.ReadString(); } }
        if (version < 1157001) for (int i = 0; i < 7; i++) r.ReadSingle();
        string tech = version < 1052001 ? r.ReadInt32().ToString() : r.ReadString();
        if (tech == "GLASS")
        {
            glass = true;
            if (version >= 1043001) { r.ReadString(); r.ReadString(); r.ReadBoolean(); }
            else return false;                            // too old to follow
        }
        return true;
    }

    /// <summary>Keeps edges where the two faces meet at more than about 25 degrees, and open edges.</summary>
    private static void Edges((float X, float Y, float Z)[] v, List<int> t, MwmMesh m)
    {
        // weld vertices that share a position (models split them for normals and UVs)
        var weld = new Dictionary<(int, int, int), int>();
        var id = new int[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            var key = ((int)Math.Round(v[i].X * 1000), (int)Math.Round(v[i].Y * 1000), (int)Math.Round(v[i].Z * 1000));
            if (!weld.TryGetValue(key, out int w)) weld[key] = w = i;
            id[i] = w;
        }
        var faces = new Dictionary<(int, int), (float X, float Y, float Z, int N)>();
        var normals = new List<(float, float, float)>();
        for (int i = 0; i + 2 < t.Count; i += 3)
        {
            int a = t[i], b = t[i + 1], c = t[i + 2];
            if (a >= v.Length || b >= v.Length || c >= v.Length) continue;
            var n = Normal(v[a], v[b], v[c]);
            if (n.X == 0 && n.Y == 0 && n.Z == 0) continue;
            Add(faces, m, v, id[a], id[b], n); Add(faces, m, v, id[b], id[c], n); Add(faces, m, v, id[c], id[a], n);
        }
        // an edge used by only one face is an open edge: draw it
        foreach (var kv in faces)
            if (kv.Value.N == 1) { m.A.Add(v[kv.Key.Item1]); m.B.Add(v[kv.Key.Item2]); }
        // the surface, on the welded corners only
        var map = new Dictionary<int, int>();
        var pos = new List<float>(); var tri = new List<int>();
        int Corner(int i)
        {
            if (map.TryGetValue(i, out int k)) return k;
            k = map[i] = pos.Count / 3;
            pos.Add(v[i].X); pos.Add(v[i].Y); pos.Add(v[i].Z);
            return k;
        }
        for (int i = 0; i + 2 < t.Count; i += 3)
        {
            int a = t[i], b = t[i + 1], c = t[i + 2];
            if (a >= v.Length || b >= v.Length || c >= v.Length) continue;
            int wa = id[a], wb = id[b], wc = id[c];
            if (wa == wb || wb == wc || wa == wc) continue;
            tri.Add(Corner(wa)); tri.Add(Corner(wb)); tri.Add(Corner(wc));
        }
        m.Pos = pos.ToArray(); m.Tri = tri.ToArray();
        float x0 = float.MaxValue, y0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue, z1 = float.MinValue;
        double len = 0;
        for (int i = 0; i < m.A.Count; i++)
        {
            var a = m.A[i]; var b = m.B[i];
            len += Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));
            x0 = Math.Min(x0, Math.Min(a.X, b.X)); y0 = Math.Min(y0, Math.Min(a.Y, b.Y)); z0 = Math.Min(z0, Math.Min(a.Z, b.Z));
            x1 = Math.Max(x1, Math.Max(a.X, b.X)); y1 = Math.Max(y1, Math.Max(a.Y, b.Y)); z1 = Math.Max(z1, Math.Max(a.Z, b.Z));
        }
        m.Length = (float)len;
        if (m.A.Count > 0) { float dx = x1 - x0, dy = y1 - y0, dz = z1 - z0; m.FaceArea = (dx * dy + dy * dz + dx * dz) / 3; }
    }

    private const float Crease = 0.906f;   // cos 25 degrees

    private static void Add(Dictionary<(int, int), (float X, float Y, float Z, int N)> faces, MwmMesh m, (float X, float Y, float Z)[] v, int a, int b, (float X, float Y, float Z) n)
    {
        if (a == b) return;
        var k = a < b ? (a, b) : (b, a);
        if (!faces.TryGetValue(k, out var f)) { faces[k] = (n.X, n.Y, n.Z, 1); return; }
        if (f.N == 1)
        {
            float dot = f.X * n.X + f.Y * n.Y + f.Z * n.Z;
            if (Math.Abs(dot) < Crease) { m.A.Add(v[k.Item1]); m.B.Add(v[k.Item2]); }
        }
        faces[k] = (f.X, f.Y, f.Z, f.N + 1);
    }

    private static (float X, float Y, float Z) Normal((float X, float Y, float Z) a, (float X, float Y, float Z) b, (float X, float Y, float Z) c)
    {
        float ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
        float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
        float l = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
        return l < 1e-9f ? (0, 0, 0) : (nx / l, ny / l, nz / l);
    }

    /// <summary>IEEE half float to float.</summary>
    public static float Half(ushort h)
    {
        int s = (h >> 15) & 1, e = (h >> 10) & 31, f = h & 1023;
        float v = e == 0 ? f / 1024f * (float)Math.Pow(2, -14) : e == 31 ? float.PositiveInfinity : (1 + f / 1024f) * (float)Math.Pow(2, e - 15);
        return s == 1 ? -v : v;
    }
}
