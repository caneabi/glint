using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Glint
{
    static class L
    {
        public static string Code = "en";
#if SELFTEST
        public static bool En { get { return Code == "en"; } }
#endif
        public static readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> installed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static Dictionary<string, string> active;
        static string Folder { get { return Path.Combine(Settings.Dir, "Languages"); } }

        static L() => Init(Settings.Current.Language);

        public static void Init(string setting)
        {
            Load(setting, CultureInfo.CurrentUICulture, Folder);
        }

        internal static void Load(string setting, CultureInfo culture, string folder)
        {
            Names.Clear();
            Names.Add("auto", "Auto");
            Names.Add("en", "English");
            installed.Clear();
            foreach (string tag in LanguagePacks.Available) Register(tag, null);
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
                    Register(Path.GetFileNameWithoutExtension(file), file);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            string requested = string.IsNullOrEmpty(setting) || string.Equals(setting, "auto", StringComparison.OrdinalIgnoreCase)
                ? culture.Name : setting;
            Code = "en";
            active = null;
            while (!string.IsNullOrEmpty(requested))
            {
                if (requested.Equals("en", StringComparison.OrdinalIgnoreCase)) break;
                string path;
                if (installed.TryGetValue(requested, out path))
                {
                    try
                    {
                        using (var stream = File.OpenRead(path)) active = LanguagePacks.Read(stream);
                        Code = Path.GetFileNameWithoutExtension(path);
                        break;
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
                    { installed.Remove(requested); }
                }
                int dash = requested.LastIndexOf('-');
                if (dash < 0) break;
                requested = requested.Substring(0, dash);
            }
        }

        static void Register(string tag, string path)
        {
            if (!LanguagePacks.ValidTag(tag)) return;
            try
            {
                var culture = CultureInfo.GetCultureInfo(tag);
                Names[tag] = culture.NativeName;
                if (path != null) installed[tag] = path;
            }
            catch (CultureNotFoundException) { }
        }

        public static bool NeedsDownload(string tag)
        {
#if GLINT_PACKED_ENGLISH
            if (tag == Code && active != null && LanguagePacks.Available.Contains(tag))
                return englishText.Any(key => !active.ContainsKey(key));
#endif
            return LanguagePacks.Available.Contains(tag, StringComparer.OrdinalIgnoreCase) && !installed.ContainsKey(tag);
        }

        public static Task Download(string tag) => Task.Run(() =>
            LanguagePacks.Install(tag, Folder, LanguagePacks.Fetch, LanguagePacks.Revision));

        internal static List<string> UpdateInstalled() =>
            LanguagePacks.UpdateInstalled(Folder, LanguagePacks.Revision, LanguagePacks.Fetch);

#if GLINT_PACKED_ENGLISH
        static readonly string[] englishText = ReadEnglish();

        static string[] ReadEnglish()
        {
            using (var stream = typeof(L).Assembly.GetManifestResourceStream("Glint.English"))
            using (var unpack = new DeflateStream(stream, CompressionMode.Decompress))
            using (var reader = new BinaryReader(unpack))
            {
                var text = new string[reader.ReadInt32()];
                for (int i = 0; i < text.Length; i++) text[i] = reader.ReadString();
                return text;
            }
        }

        public static string T(int key) => T(englishText[key]);
#endif

        public static string T(string english)
        {
            string translated;
            return active != null && active.TryGetValue(english, out translated) ? translated : english;
        }
    }

    static class LanguagePacks
    {
        const int Limit = 512 * 1024;
        static readonly Assembly Assembly = typeof(L).Assembly;
        public static readonly string[] Available = Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(a => a.Key == "LanguagePacks").SelectMany(a => a.Value.Split(',')).Where(ValidTag).ToArray();

        internal static bool ValidTag(string tag)
        {
            return Regex.IsMatch(tag, @"^[a-zA-Z]{2,3}(-[a-zA-Z0-9]{2,8})*$") && !tag.Equals("en", StringComparison.OrdinalIgnoreCase);
        }

        internal static readonly string Revision = Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+').Last() ?? "";

        internal static Dictionary<string, string> Fetch(string tag)
        {
            // Published builds use the matching Git revision, even if the branch moves.
            string revision = Revision;
            if (!Regex.IsMatch(revision, "^[0-9a-fA-F]{40}$"))
                revision = Settings.Current.UpdateChannel == "nightly" ? "refs/heads/nightly" : "refs/heads/main";
            var req = (HttpWebRequest)WebRequest.Create("https://raw.githubusercontent.com/caneabi/glint/" + revision + "/languages/" + tag + ".json");
            req.UserAgent = "Glint";
            req.Timeout = req.ReadWriteTimeout = 15000;
            req.AllowAutoRedirect = false;
            using (var response = (HttpWebResponse)req.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.OK) throw new InvalidDataException();
                using (var stream = response.GetResponseStream()) return Read(stream);
            }
        }

        internal static Dictionary<string, string> Read(Stream stream)
        {
            try
            {
                using (var reader = new StreamReader(new MemoryStream(stream.ReadLimited(Limit)), new UTF8Encoding(false, true)))
                {
                    var data = new JavaScriptSerializer { RecursionLimit = 4 }.Deserialize<Dictionary<string, string>>(reader.ReadToEnd());
                    var valid = data?.Where(pair => Valid(pair.Key, pair.Value)).ToDictionary(pair => pair.Key, pair => pair.Value);
                    if (valid == null || valid.Count == 0) throw new InvalidDataException();
                    return valid;
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is FormatException ||
                ex is InvalidCastException || ex is NotSupportedException || ex is OverflowException)
            { throw new InvalidDataException("Invalid language pack", ex); }
        }

        internal static List<string> UpdateInstalled(string folder, string revision, Func<string, Dictionary<string, string>> fetch)
        {
            var updated = new List<string>();
            if (!Regex.IsMatch(revision, "^[0-9a-fA-F]{40}$")) return updated;
            foreach (var tag in Available)
            {
                try
                {
                    if (Install(tag, folder, fetch, revision, true)) updated.Add(tag);
                }
                catch (Exception ex) { Log.Error("Language update " + tag, ex); }
            }
            return updated;
        }

        static readonly object gate = new object();

        internal static bool Install(string tag, string folder, Func<string, Dictionary<string, string>> fetch,
            string revision = "", bool automatic = false)
        {
            if (!Available.Contains(tag)) throw new ArgumentException("Unknown language");
            string target = Path.Combine(folder, tag + ".json");
            string baseline = Path.Combine(folder, tag + ".base");
            lock (gate)
            {
                if (automatic && !File.Exists(target)) return false;
                var previous = new Dictionary<string, string>();
                if (File.Exists(baseline))
                {
                    try { using (var stream = File.OpenRead(baseline)) previous = Read(stream); }
                    catch (InvalidDataException) { }
                }
                if (automatic && previous.TryGetValue("$revision", out var last) && last == revision) return false;
                var data = fetch(tag);
                if (!data.ContainsKey("Language")) throw new InvalidDataException();
                var merged = new Dictionary<string, string>(data);
                if (File.Exists(target))
                {
                    // Without a baseline, treat all existing wording as local edits.
                    try
                    {
                        using (var stream = File.OpenRead(target))
                            foreach (var pair in Read(stream))
                                if (!previous.TryGetValue(pair.Key, out var text) || text != pair.Value)
                                    merged[pair.Key] = pair.Value;
                    }
                    catch (InvalidDataException) when (!automatic) { }
                }
                else if (automatic) return false;
                Directory.CreateDirectory(folder);
                Save(target, merged);
                if (revision.Length != 0)
                    Save(baseline, new Dictionary<string, string>(data) { ["$revision"] = revision });
                return true;
            }
        }

        static void Save(string target, Dictionary<string, string> data)
        {
            string folder = Path.GetDirectoryName(target);
            string temp = Path.Combine(folder, Path.GetRandomFileName());
            try
            {
                var bytes = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(data));
                if (bytes.Length > Limit) throw new InvalidDataException();
                File.WriteAllBytes(temp, bytes);
                if (File.Exists(target)) File.Replace(temp, target, null);
                else File.Move(temp, target);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        static bool Valid(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 2048) return false;
            // Keep the exact composite format tokens, allowing translators to reorder them.
            const string token = @"\{\d+(:[0-9.]+)?\}|[{}]";
            return Regex.Matches(key, token).Cast<Match>().Select(m => m.Value).OrderBy(x => x)
                .SequenceEqual(Regex.Matches(value, token).Cast<Match>().Select(m => m.Value).OrderBy(x => x));
        }

    }
}
