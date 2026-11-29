using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace MissionPlanner.OpsGCS.Core
{
    /// <summary>What a stored mission is, kept beside it as name.meta.json.</summary>
    public class MissionMeta
    {
        public string Name;

        /// <summary>saved (by the operator), written (to a vehicle), read (from a vehicle), imported (file found in the folder).</summary>
        public string Source = "saved";

        public string Vehicle;
        public DateTime SavedUtc;
        public int Items;
        public double RouteM;
        public string Hash;
    }

    public class MissionEntry
    {
        public string Id;
        public MissionMeta Meta;
    }

    /// <summary>
    /// The mission library: QGC WPL 110 files (.waypoints, which Mission Planner opens too) in one folder,
    /// each with a small metadata file. Ids are plain file names inside the folder, never paths. Removed
    /// missions go to a _removed folder, not away. Pure apart from the file system, and tested.
    /// </summary>
    public class MissionRepo
    {
        public const string Ext = ".waypoints";
        private const string MetaExt = ".meta.json";
        public readonly string Root;

        public MissionRepo(string root)
        {
            Root = root;
        }

        private void Ensure()
        {
            Directory.CreateDirectory(Root);
        }

        /// <summary>A safe id from a mission name: letters, digits, space, dash, underscore, dot; short.</summary>
        public static string Slug(string name)
        {
            var sb = new StringBuilder();
            foreach (var c in (name ?? "").Trim())
                sb.Append(char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' || c == '.' ? c : '_');
            var s = sb.ToString().Trim(' ', '.');
            if (s.Length > 60)
                s = s.Substring(0, 60).Trim(' ', '.');
            return s.Length == 0 ? "mission" : s;
        }

        /// <summary>True for an id that names a file directly inside the folder.</summary>
        public static bool IsSafeId(string id)
        {
            return !string.IsNullOrEmpty(id) && id.EndsWith(Ext, StringComparison.OrdinalIgnoreCase) &&
                   id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && id.IndexOf("..", StringComparison.Ordinal) < 0 &&
                   Path.GetFileName(id) == id;
        }

        public static string HashOf(string text)
        {
            // line endings and trailing space do not make a different mission
            var norm = string.Join("\n", (text ?? "").Replace("\r", "").Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0));
            using (var sha = SHA1.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(norm))).Replace("-", "").ToLowerInvariant();
        }

        public static bool LooksLikeWaypoints(string text)
        {
            return text != null && text.TrimStart().StartsWith("QGC WPL 1", StringComparison.Ordinal);
        }

        public List<MissionEntry> List()
        {
            var list = new List<MissionEntry>();
            if (!Directory.Exists(Root))
                return list;
            foreach (var path in Directory.GetFiles(Root, "*" + Ext))
            {
                var id = Path.GetFileName(path);
                list.Add(new MissionEntry { Id = id, Meta = ReadMeta(id) ?? Imported(path) });
            }

            return list.OrderByDescending(e => e.Meta.SavedUtc).ToList();
        }

        private MissionMeta ReadMeta(string id)
        {
            var mp = Path.Combine(Root, Path.GetFileNameWithoutExtension(id) + MetaExt);
            if (!File.Exists(mp))
                return null;
            try
            {
                return JsonConvert.DeserializeObject<MissionMeta>(File.ReadAllText(mp));
            }
            catch
            {
                return null;
            }
        }

        /// <summary>A .waypoints file someone dropped into the folder: describe it from the file itself.</summary>
        private static MissionMeta Imported(string path)
        {
            var m = new MissionMeta
            {
                Name = Path.GetFileNameWithoutExtension(path).Replace('_', ' '),
                Source = "imported",
                SavedUtc = File.GetLastWriteTimeUtc(path)
            };
            try
            {
                m.Items = Math.Max(0, File.ReadAllLines(path).Count(l => l.Trim().Length > 0) - 2);
            }
            catch
            {
                // unreadable: listed, and loading will say why
            }

            return m;
        }

        public string Load(string id)
        {
            if (!IsSafeId(id))
                throw new ArgumentException("bad mission id");
            return File.ReadAllText(Path.Combine(Root, id));
        }

        public MissionMeta Meta(string id)
        {
            if (!IsSafeId(id))
                throw new ArgumentException("bad mission id");
            return ReadMeta(id) ?? Imported(Path.Combine(Root, id));
        }

        /// <summary>
        /// Stores a mission. With an id it replaces that entry; without one it makes a new entry named
        /// after the mission. A copy read from or written to a vehicle that is identical to the newest
        /// copy already kept for that vehicle is not stored again: the existing id comes back.
        /// </summary>
        public string Save(string text, MissionMeta meta, string replaceId = null)
        {
            if (!LooksLikeWaypoints(text))
                throw new ArgumentException("not a QGC WPL waypoint file");
            if (meta == null)
                throw new ArgumentNullException("meta");
            Ensure();
            meta.Hash = HashOf(text);
            if (meta.SavedUtc == default(DateTime))
                meta.SavedUtc = DateTime.UtcNow;

            if (replaceId == null && (meta.Source == "read" || meta.Source == "written"))
            {
                var same = List().FirstOrDefault(e => e.Meta.Source == meta.Source && e.Meta.Vehicle == meta.Vehicle);
                if (same != null && same.Meta.Hash == meta.Hash)
                    return same.Id;
            }

            string id;
            if (replaceId != null)
            {
                if (!IsSafeId(replaceId))
                    throw new ArgumentException("bad mission id");
                id = replaceId;
            }
            else
            {
                var stem = Slug(meta.Name);
                if (meta.Source == "read" || meta.Source == "written")
                    stem = meta.SavedUtc.ToLocalTime().ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture) + " " + meta.Source + " " + stem;
                id = stem + Ext;
                for (int n = 2; File.Exists(Path.Combine(Root, id)); n++)
                    id = stem + " (" + n + ")" + Ext;
            }

            File.WriteAllText(Path.Combine(Root, id), text);
            File.WriteAllText(Path.Combine(Root, Path.GetFileNameWithoutExtension(id) + MetaExt), JsonConvert.SerializeObject(meta, Formatting.Indented));
            return id;
        }

        /// <summary>Moves a mission and its metadata into _removed (recoverable from the folder).</summary>
        public void Remove(string id)
        {
            if (!IsSafeId(id))
                throw new ArgumentException("bad mission id");
            var bin = Path.Combine(Root, "_removed");
            Directory.CreateDirectory(bin);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + " ";
            var src = Path.Combine(Root, id);
            if (File.Exists(src))
                File.Move(src, Path.Combine(bin, stamp + id));
            var meta = Path.Combine(Root, Path.GetFileNameWithoutExtension(id) + MetaExt);
            if (File.Exists(meta))
                File.Move(meta, Path.Combine(bin, stamp + Path.GetFileName(meta)));
        }
    }
}
