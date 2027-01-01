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

        public static Task Download(string tag)
        {
            var existing = tag == Code ? active : null;
            return Task.Run(() => LanguagePacks.Install(tag, Folder, LanguagePacks.Fetch, existing));
        }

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

        internal static Dictionary<string, string> Fetch(string tag)
        {
            // Published builds use the matching Git revision, even if the branch moves.
            var info = Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
            string revision = info == null ? "" : info.InformationalVersion.Split('+').Last();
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

        internal static void Install(string tag, string folder, Func<string, Dictionary<string, string>> fetch,
            Dictionary<string, string> existing = null)
        {
            if (!Available.Contains(tag)) throw new ArgumentException("Unknown language");
            var data = fetch(tag);
            if (!data.ContainsKey("Language")) throw new InvalidDataException();
            if (existing != null)
                foreach (var pair in existing) data[pair.Key] = pair.Value;
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, tag + ".json");
            string temp = Path.Combine(folder, Path.GetRandomFileName());
            try
            {
                File.WriteAllText(temp, new JavaScriptSerializer().Serialize(data), new UTF8Encoding(false));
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
