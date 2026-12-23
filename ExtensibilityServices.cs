using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Vesper
{
    /// <summary>Evaluates saved smart-playlist rules against the live local library.</summary>
    public static class SmartPlaylistService
    {
        public static void EnsureDefaults(LibraryData library)
        {
            if (library == null) return;
            if (library.Playlists == null) library.Playlists = new List<Playlist>();
            AddIfMissing(library, "smart-top-rated", "Top Rated", "Tracks rated 4 stars or higher", "rating", "4");
            AddIfMissing(library, "smart-most-played", "Most Played", "Your most-played tracks", "plays", "1");
            AddIfMissing(library, "smart-recently-played", "Recently Played", "Tracks played in the last 30 days", "recent", "30");
            AddIfMissing(library, "smart-unrated", "Unrated", "Tracks without a personal rating", "unrated", "0");
            AddIfMissing(library, "smart-never-played", "Never Played", "Tracks not yet played", "neverplayed", "0");

            var sourceTracks = (library.Tracks ?? new List<Track>()).Where(t => t != null).ToList();
            var years = sourceTracks.Where(t => t.Year > 0).Select(t => t.Year).Distinct().OrderByDescending(y => y);
            foreach (int year in years)
                AddIfMissing(library, "smart-year-" + year, year + " Collection", "Tracks released in " + year, "year", year.ToString());

            // AeroTunes-inspired era browsing: group a decade of releases into
            // one live smart collection, without duplicating or moving any tracks.
            var decades = sourceTracks.Where(t => t.Year > 0)
                .Select(t => (t.Year / 10) * 10)
                .Distinct()
                .OrderByDescending(d => d);
            foreach (int decade in decades)
                AddIfMissing(library, "smart-decade-" + decade,
                    decade + "s Collection",
                    "Tracks released from " + decade + " through " + (decade + 9),
                    "decade", decade.ToString());

            var albumArtists = sourceTracks
                .Select(t => string.IsNullOrWhiteSpace(t.AlbumArtist) ? t.Artist : t.AlbumArtist)
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(a => a, StringComparer.OrdinalIgnoreCase);
            foreach (string albumArtist in albumArtists)
                AddIfMissing(library, "smart-album-artist-" + MakeSlug(albumArtist),
                    albumArtist + " Albums", "Albums by " + albumArtist, "albumartist", albumArtist);

            AddIfMissing(library, "smart-albums", "Album Collection",
                "All albums ordered by album artist, year, disc, and track number", "albums", "all");

            var genres = (library.Tracks ?? new List<Track>())
                .Where(t => t != null && !string.IsNullOrWhiteSpace(t.Genre))
                .Select(t => t.Genre.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g, StringComparer.OrdinalIgnoreCase);
            foreach (string genre in genres)
            {
                string slug = MakeSlug(genre);
                AddIfMissing(library, "smart-genre-" + slug, genre + " Mix", "Tracks tagged " + genre, "genre", genre);
            }
        }

        private static void AddIfMissing(LibraryData library, string id, string name, string description, string rule, string value)
        {
            var existing = library.Playlists.FirstOrDefault(p => p != null &&
                string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                if (string.Equals(existing.SmartRule, rule, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(existing.SmartRuleValue ?? string.Empty, value ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                    return;

                // Different genres or artists can collapse to the same display slug
                // (for example, "R&B" and "RB"). Preserve existing IDs and disambiguate
                // only the newly generated system collection.
                string identity = (rule ?? string.Empty) + "\0" + (value ?? string.Empty);
                string suffix;
                using (var sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(identity));
                    suffix = BitConverter.ToString(hash, 0, 5).Replace("-", string.Empty).ToLowerInvariant();
                }

                string baseId = id + "-" + suffix;
                id = baseId;
                int collision = 2;
                while ((existing = library.Playlists.FirstOrDefault(p => p != null &&
                    string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))) != null)
                {
                    if (string.Equals(existing.SmartRule, rule, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(existing.SmartRuleValue ?? string.Empty, value ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                        return;
                    id = baseId + "-" + collision++;
                }
            }

            library.Playlists.Add(new Playlist
            {
                Id = id,
                Name = name,
                Description = description,
                IsSystem = true,
                SmartRule = rule,
                SmartRuleValue = value
            });
        }

        private static string MakeSlug(string value)
        {
            var chars = (value ?? string.Empty).ToLowerInvariant().Where(char.IsLetterOrDigit).Take(40).ToArray();
            return chars.Length == 0 ? Guid.NewGuid().ToString("N").Substring(0, 8) : new string(chars);
        }

        public static List<Track> Evaluate(Playlist playlist, IEnumerable<Track> source)
        {
            var tracks = (source ?? Enumerable.Empty<Track>()).Where(t => t != null);
            if (playlist == null || !playlist.IsSmart) return new List<Track>();
            switch ((playlist.SmartRule ?? string.Empty).ToLowerInvariant())
            {
                case "rating":
                    return tracks.Where(t => t.UserRating >= ParseInt(playlist.SmartRuleValue, 4))
                        .OrderByDescending(t => t.UserRating).ThenByDescending(t => t.TimesPlayed).ToList();
                case "plays":
                    return tracks.Where(t => t.TimesPlayed >= ParseInt(playlist.SmartRuleValue, 1))
                        .OrderByDescending(t => t.TimesPlayed).ThenByDescending(t => ParseUtc(t.LastPlayedUtc)).ToList();
                case "recent":
                    int days = Math.Max(1, Math.Min(3650, ParseInt(playlist.SmartRuleValue, 30)));
                    DateTime cutoff = DateTime.UtcNow.AddDays(-days);
                    return tracks.Where(t => ParseUtc(t.LastPlayedUtc) >= cutoff)
                        .OrderByDescending(t => ParseUtc(t.LastPlayedUtc)).ToList();
                case "genre":
                    return tracks.Where(t => string.Equals((t.Genre ?? string.Empty).Trim(),
                        (playlist.SmartRuleValue ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase))
                        .OrderBy(t => t.Artist).ThenBy(t => t.Title).ToList();
                case "unrated":
                    return tracks.Where(t => t.UserRating <= 0)
                        .OrderBy(t => t.Artist).ThenBy(t => t.Album).ThenBy(t => t.Title).ToList();
                case "neverplayed":
                    return tracks.Where(t => t.TimesPlayed <= 0)
                        .OrderBy(t => t.Artist).ThenBy(t => t.Album).ThenBy(t => t.Title).ToList();
                case "year":
                    int year = ParseInt(playlist.SmartRuleValue, 0);
                    return tracks.Where(t => t.Year == year && year > 0)
                        .OrderBy(t => t.AlbumArtist ?? t.Artist).ThenBy(t => t.Album).ThenBy(t => t.TrackNumber).ToList();
                case "decade":
                    int decade = ParseInt(playlist.SmartRuleValue, -1);
                    return tracks.Where(t => decade >= 0 && decade <= 9990 &&
                        t.Year >= decade && t.Year <= decade + 9)
                        .OrderBy(t => t.Year).ThenBy(t => t.AlbumArtist ?? t.Artist)
                        .ThenBy(t => t.Album).ThenBy(t => t.TrackNumber).ToList();
                case "albumartist":
                    return tracks.Where(t => string.Equals(
                        (string.IsNullOrWhiteSpace(t.AlbumArtist) ? t.Artist : t.AlbumArtist) ?? string.Empty,
                        playlist.SmartRuleValue ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(t => t.Year).ThenBy(t => t.Album).ThenBy(t => t.TrackNumber).ToList();
                case "albums":
                    return tracks.Where(t => !string.IsNullOrWhiteSpace(t.Album))
                        .OrderBy(t => string.IsNullOrWhiteSpace(t.AlbumArtist) ? t.Artist : t.AlbumArtist)
                        .ThenByDescending(t => t.Year).ThenBy(t => t.Album)
                        .ThenBy(t => t.DiscNumber).ThenBy(t => t.TrackNumber).ThenBy(t => t.Title).ToList();
                default:
                    return new List<Track>();
            }
        }

        private static int ParseInt(string value, int fallback)
        {
            int result;
            return int.TryParse(value, out result) ? result : fallback;
        }

        private static DateTime ParseUtc(string value)
        {
            DateTime result;
            return DateTime.TryParse(value, null, System.Globalization.DateTimeStyles.AssumeUniversal |
                System.Globalization.DateTimeStyles.AdjustToUniversal, out result) ? result : DateTime.MinValue;
        }
    }

    public sealed class MusicBrainzRecording
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Release { get; set; }
        public string Date { get; set; }
    }

    /// <summary>Keyless MusicBrainz recording lookup. Requests are throttled to respect its API policy.</summary>
    public static class MusicBrainzService
    {
        private static readonly object RateGate = new object();
        private static DateTime _lastRequestUtc = DateTime.MinValue;

        public static Task<List<MusicBrainzRecording>> SearchRecordingsAsync(string title, string artist)
        {
            return Task.Run(() => SearchRecordings(title, artist));
        }

        public static List<MusicBrainzRecording> SearchRecordings(string title, string artist)
        {
            if (string.IsNullOrWhiteSpace(title)) return new List<MusicBrainzRecording>();
            string query = "recording:\"" + EscapeQuery(title.Trim()) + "\"";
            if (!string.IsNullOrWhiteSpace(artist))
                query += " AND artist:\"" + EscapeQuery(artist.Trim()) + "\"";
            string url = "https://musicbrainz.org/ws/2/recording/?fmt=json&limit=8&query=" + Uri.EscapeDataString(query);

            lock (RateGate)
            {
                int wait = 1000 - (int)(DateTime.UtcNow - _lastRequestUtc).TotalMilliseconds;
                if (wait > 0) Thread.Sleep(wait);
                _lastRequestUtc = DateTime.UtcNow;
            }

            try
            {
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.UserAgent = "WickedMusic/1.0 (MusicBrainz metadata lookup)";
                request.Accept = "application/json";
                request.Timeout = 9000;
                request.ReadWriteTimeout = 9000;
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream))
                {
                    var serializer = new JavaScriptSerializer();
                    var root = serializer.Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                    object raw;
                    if (root == null || !root.TryGetValue("recordings", out raw)) return new List<MusicBrainzRecording>();
                    var rows = raw as object[];
                    if (rows == null) return new List<MusicBrainzRecording>();
                    var results = new List<MusicBrainzRecording>();
                    foreach (var row in rows)
                    {
                        var item = row as Dictionary<string, object>;
                        if (item == null) continue;
                        var result = new MusicBrainzRecording
                        {
                            Id = GetString(item, "id"),
                            Title = GetString(item, "title"),
                            Artist = ReadArtistCredit(item),
                            Release = ReadFirstRelease(item, "title"),
                            Date = ReadFirstRelease(item, "date")
                        };
                        if (!string.IsNullOrWhiteSpace(result.Id)) results.Add(result);
                    }
                    return results;
                }
            }
            catch { return new List<MusicBrainzRecording>(); }
        }

        private static string EscapeQuery(string value)
        {
            return (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static string GetString(Dictionary<string, object> item, string key)
        {
            object value;
            return item != null && item.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : string.Empty;
        }

        private static string ReadArtistCredit(Dictionary<string, object> item)
        {
            object raw;
            if (!item.TryGetValue("artist-credit", out raw)) return string.Empty;
            var rows = raw as object[];
            if (rows == null) return string.Empty;
            var names = new List<string>();
            foreach (var row in rows)
            {
                var part = row as Dictionary<string, object>;
                if (part == null) continue;
                string name = GetString(part, "name");
                if (string.IsNullOrWhiteSpace(name))
                {
                    object artistRaw;
                    if (part.TryGetValue("artist", out artistRaw))
                        name = GetString(artistRaw as Dictionary<string, object>, "name");
                }
                if (!string.IsNullOrWhiteSpace(name)) names.Add(name);
            }
            return string.Join(string.Empty, names);
        }

        private static string ReadFirstRelease(Dictionary<string, object> item, string field)
        {
            object raw;
            if (!item.TryGetValue("releases", out raw)) return string.Empty;
            var rows = raw as object[];
            if (rows == null || rows.Length == 0) return string.Empty;
            return GetString(rows[0] as Dictionary<string, object>, field);
        }
    }

    /// <summary>Stable extension contracts for future optional Wicked Music plugins.</summary>
    public interface IWickedMusicPlugin
    {
        string Id { get; }
        string Name { get; }
        string Version { get; }
        void Initialize(IWickedMusicPluginHost host);
        void Shutdown();
    }

    public interface IWickedMusicPluginHost
    {
        string DataDirectory { get; }
        void RegisterFeature(string id, string displayName, Action openAction);
    }

    /// <summary>
    /// Optional provider contract for trusted extensions. Search runs on a worker thread;
    /// implementations must honor cancellation and return only playable or clearly
    /// preview-limited Track records with accurate source and attribution metadata.
    /// </summary>
    public interface IWickedMusicSearchProvider
    {
        string Id { get; }
        string DisplayName { get; }
        IList<Track> Search(string query, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Optional host capability. Existing feature-only hosts remain source-compatible;
    /// a host implementing this interface can accept provider registrations.
    /// </summary>
    public interface IWickedMusicSearchProviderHost : IWickedMusicPluginHost
    {
        void RegisterSearchProvider(IWickedMusicSearchProvider provider);
        void UnregisterSearchProvider(string providerId);
    }

    /// <summary>
    /// Thread-safe in-process registry. Registration does not load assemblies or
    /// sandbox provider code; callers must only register extensions they trust.
    /// </summary>
    public static class WickedMusicProviderRegistry
    {
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, IWickedMusicSearchProvider> Providers =
            new Dictionary<string, IWickedMusicSearchProvider>(StringComparer.OrdinalIgnoreCase);

        public static bool Register(IWickedMusicSearchProvider provider)
        {
            if (provider == null) return false;
            string id;
            string displayName;
            try
            {
                id = provider.Id == null ? string.Empty : provider.Id.Trim();
                displayName = provider.DisplayName == null ? string.Empty : provider.DisplayName.Trim();
            }
            catch { return false; }
            if (string.IsNullOrWhiteSpace(id) || id.Length > 128 ||
                string.IsNullOrWhiteSpace(displayName) || displayName.Length > 128) return false;
            lock (Gate)
            {
                if (Providers.ContainsKey(id)) return false;
                Providers.Add(id, provider);
                return true;
            }
        }

        public static bool Unregister(string providerId)
        {
            if (string.IsNullOrWhiteSpace(providerId)) return false;
            lock (Gate) return Providers.Remove(providerId.Trim());
        }

        public static IList<IWickedMusicSearchProvider> GetSearchProviders()
        {
            lock (Gate) return Providers.Values.ToList();
        }
    }

    /// <summary>
    /// Discovers plugin DLLs without executing them. Loading is explicit so users can
    /// review and trust a plugin before its code is run.
    /// </summary>
    public static class PluginCatalog
    {
        public static string PluginDirectory
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Vesper", "Plugins");
            }
        }

        public static List<string> Discover()
        {
            try
            {
                if (!Directory.Exists(PluginDirectory)) Directory.CreateDirectory(PluginDirectory);
                return Directory.GetFiles(PluginDirectory, "*.dll", SearchOption.TopDirectoryOnly)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch { return new List<string>(); }
        }

        public static IWickedMusicPlugin Load(string assemblyPath)
        {
            if (string.IsNullOrWhiteSpace(assemblyPath) || !File.Exists(assemblyPath)) return null;
            string root = Path.GetFullPath(PluginDirectory) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(assemblyPath);
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
            Assembly assembly = Assembly.LoadFrom(full);
            foreach (Type type in assembly.GetTypes())
            {
                if (type.IsAbstract || type.IsInterface || !typeof(IWickedMusicPlugin).IsAssignableFrom(type)) continue;
                return Activator.CreateInstance(type) as IWickedMusicPlugin;
            }
            return null;
        }
    }
}
