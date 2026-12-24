using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;

namespace Vesper
{
    [DataContract]
    public sealed class PodcastSubscription
    {
        [DataMember] public string FeedUrl { get; set; }
        [DataMember] public string Title { get; set; }
        [DataMember] public string WebsiteUrl { get; set; }
        [DataMember] public string Description { get; set; }
        [DataMember] public string ImageUrl { get; set; }
        [DataMember] public string LastRefreshedUtc { get; set; }
        [DataMember] public List<PodcastEpisode> Episodes { get; set; }

        public PodcastSubscription() { Episodes = new List<PodcastEpisode>(); }
    }

    [DataContract]
    public sealed class PodcastEpisode
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Title { get; set; }
        [DataMember] public string Description { get; set; }
        [DataMember] public string AudioUrl { get; set; }
        [DataMember] public string WebPageUrl { get; set; }
        [DataMember] public string PublishedUtc { get; set; }
        [DataMember] public long DurationSeconds { get; set; }
        [DataMember] public long FileSizeBytes { get; set; }
        [DataMember] public string LocalFilePath { get; set; }
        [DataMember] public bool IsDownloaded { get; set; }
        [DataMember] public bool IsPlayed { get; set; }
        [DataMember] public string ArtworkUrl { get; set; }
    }


    [DataContract]
    public sealed class PodcastDiscoveryResult
    {
        [DataMember] public string Title { get; set; }
        [DataMember] public string Artist { get; set; }
        [DataMember] public string FeedUrl { get; set; }
        [DataMember] public string ArtworkUrl { get; set; }
        [DataMember] public string Description { get; set; }
        [DataMember] public string Genre { get; set; }
        public override string ToString()
        {
            return (Title ?? "Podcast") + (string.IsNullOrWhiteSpace(Artist) ? string.Empty : " — " + Artist);
        }
    }

    [DataContract]
    internal sealed class PodcastDirectoryResponse
    {
        [DataMember(Name = "results")] public List<PodcastDirectoryItem> Results { get; set; }
    }

    [DataContract]
    internal sealed class PodcastDirectoryItem
    {
        [DataMember(Name = "trackName")] public string TrackName { get; set; }
        [DataMember(Name = "collectionName")] public string CollectionName { get; set; }
        [DataMember(Name = "artistName")] public string ArtistName { get; set; }
        [DataMember(Name = "feedUrl")] public string FeedUrl { get; set; }
        [DataMember(Name = "artworkUrl600")] public string ArtworkUrl600 { get; set; }
        [DataMember(Name = "artworkUrl100")] public string ArtworkUrl100 { get; set; }
        [DataMember(Name = "primaryGenreName")] public string PrimaryGenreName { get; set; }
        [DataMember(Name = "trackCount")] public int TrackCount { get; set; }
    }

    [DataContract]
    internal sealed class PodcastLibraryData
    {
        [DataMember] public List<PodcastSubscription> Subscriptions { get; set; }
        public PodcastLibraryData() { Subscriptions = new List<PodcastSubscription>(); }
    }

    // Local-first RSS 2.0 / Atom feed reader. XML external entities and DTDs are disabled.
    public static class PodcastFeedService
    {
        private static readonly string Root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vesper", "Podcasts");
        private static readonly string LibraryPath = Path.Combine(Root, "podcasts.json");
        private static readonly object LibrarySaveLock = new object();
        private const int MaxFeedBytes = 5 * 1024 * 1024;
        private const int MaxEpisodesPerFeed = 500;
        private const int MaxOpmlOutlines = 10000;
        private const int MaxOpmlSubscriptions = 5000;


        public static List<PodcastDiscoveryResult> SearchDirectory(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return new List<PodcastDiscoveryResult>();
            string url = "https://itunes.apple.com/search?term=" + Uri.EscapeDataString(query.Trim()) +
                "&media=podcast&entity=podcast&limit=30";
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.UserAgent = "WickedMusic/2.1 (podcast directory search)";
            request.Accept = "application/json";
            request.Timeout = 8000;
            request.ReadWriteTimeout = 8000;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            {
                var serializer = new DataContractJsonSerializer(typeof(PodcastDirectoryResponse));
                var parsed = serializer.ReadObject(stream) as PodcastDirectoryResponse;
                var results = new List<PodcastDiscoveryResult>();
                foreach (var item in (parsed == null || parsed.Results == null
                    ? new List<PodcastDirectoryItem>() : parsed.Results))
                {
                    string feed = SafeUrl(item.FeedUrl);
                    if (feed == null) continue;
                    results.Add(new PodcastDiscoveryResult
                    {
                        Title = Clean(item.TrackName ?? item.CollectionName, 300),
                        Artist = Clean(item.ArtistName, 200),
                        FeedUrl = feed,
                        ArtworkUrl = SafeUrl(item.ArtworkUrl600 ?? item.ArtworkUrl100),
                        Genre = Clean(item.PrimaryGenreName, 100),
                        Description = item.TrackCount > 0 ? item.TrackCount + " episodes listed" : "Podcast RSS feed"
                    });
                }
                return results;
            }
        }

        public static List<PodcastSubscription> Load()
        {
            try
            {
                if (!File.Exists(LibraryPath)) return new List<PodcastSubscription>();
                using (var stream = File.OpenRead(LibraryPath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(PodcastLibraryData));
                    var data = serializer.ReadObject(stream) as PodcastLibraryData;
                    return data == null || data.Subscriptions == null
                        ? new List<PodcastSubscription>() : data.Subscriptions;
                }
            }
            catch { return new List<PodcastSubscription>(); }
        }

        public static void Save(IEnumerable<PodcastSubscription> subscriptions)
        {
            lock (LibrarySaveLock)
            {
                Directory.CreateDirectory(Root);
                string temp = LibraryPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                var data = new PodcastLibraryData
                {
                    Subscriptions = (subscriptions ?? Enumerable.Empty<PodcastSubscription>())
                        .Where(x => x != null && IsHttpUrl(x.FeedUrl)).ToList()
                };

                try
                {
                    using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        new DataContractJsonSerializer(typeof(PodcastLibraryData)).WriteObject(stream, data);
                        stream.Flush(true);
                    }

                    if (File.Exists(LibraryPath)) File.Replace(temp, LibraryPath, null);
                    else File.Move(temp, LibraryPath);
                }
                finally
                {
                    try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                }
            }
        }

        public static PodcastSubscription Refresh(string feedUrl)
        {
            if (!IsHttpUrl(feedUrl)) throw new ArgumentException("Podcast feeds must use HTTP or HTTPS.");
            var request = (HttpWebRequest)WebRequest.Create(feedUrl);
            request.UserAgent = "WickedMusic/1.0 (Podcast RSS reader)";
            request.Timeout = 12000;
            request.ReadWriteTimeout = 12000;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            request.AllowAutoRedirect = true;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var input = response.GetResponseStream())
            using (var memory = new MemoryStream())
            {
                byte[] buffer = new byte[16384];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (memory.Length + read > MaxFeedBytes)
                        throw new InvalidDataException("Podcast feed exceeds the 5 MB safety limit.");
                    memory.Write(buffer, 0, read);
                }
                memory.Position = 0;
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    MaxCharactersInDocument = MaxFeedBytes,
                    IgnoreComments = true,
                    IgnoreWhitespace = true
                };
                XDocument doc;
                using (var reader = XmlReader.Create(memory, settings)) doc = XDocument.Load(reader);
                return ParseFeed(doc, feedUrl);
            }
        }

        public static PodcastSubscription ParseFeed(XDocument doc, string feedUrl)
        {
            if (doc == null || doc.Root == null) throw new InvalidDataException("The feed has no document root.");
            XNamespace atom = "http://www.w3.org/2005/Atom";
            var root = doc.Root;
            var channel = root.Name.LocalName.Equals("rss", StringComparison.OrdinalIgnoreCase)
                ? root.Element("channel") : null;
            var result = new PodcastSubscription { FeedUrl = feedUrl, Episodes = new List<PodcastEpisode>() };

            if (channel != null)
            {
                result.Title = Value(channel, "title");
                result.Description = Clean(Value(channel, "description"), 12000);
                result.WebsiteUrl = SafeUrl(Value(channel, "link"));
                var image = channel.Element("image");
                result.ImageUrl = FindEpisodeArtwork(channel) ??
                    (image == null ? null : SafeUrl(Value(image, "url")));
                foreach (var item in channel.Elements("item").Take(MaxEpisodesPerFeed))
                {
                    var enclosure = item.Elements("enclosure").FirstOrDefault();
                    if (enclosure == null) continue;
                    string audio = SafeUrl((string)enclosure.Attribute("url"));
                    if (audio == null) continue;
                    string guid = Value(item, "guid");
                    result.Episodes.Add(new PodcastEpisode
                    {
                        Id = !string.IsNullOrWhiteSpace(guid) ? guid : audio,
                        Title = Clean(Value(item, "title"), 300),
                        Description = Clean(Value(item, "description"), 12000),
                        AudioUrl = audio,
                        WebPageUrl = SafeUrl(Value(item, "link")),
                        PublishedUtc = Value(item, "pubDate"),
                        FileSizeBytes = ParseLong((string)enclosure.Attribute("length")),
                        DurationSeconds = ParseDuration(Value(item, "duration") ??
                            (item.Elements().FirstOrDefault(x =>
                                x.Name.LocalName.Equals("duration", StringComparison.OrdinalIgnoreCase))?.Value)),
                        ArtworkUrl = FindEpisodeArtwork(item)
                    });
                }
            }
            else if (root.Name == atom + "feed")
            {
                result.Title = Clean((string)root.Element(atom + "title"), 300);
                result.Description = Clean((string)root.Element(atom + "subtitle"), 12000);
                result.WebsiteUrl = SafeUrl((string)root.Elements(atom + "link")
                    .Where(x => (string)x.Attribute("rel") == "alternate" || x.Attribute("rel") == null)
                    .Select(x => (string)x.Attribute("href")).FirstOrDefault());
                var logo = (string)root.Element(atom + "logo") ?? (string)root.Element(atom + "icon");
                result.ImageUrl = SafeUrl(logo);
                foreach (var entry in root.Elements(atom + "entry").Take(MaxEpisodesPerFeed))
                {
                    string audio = null;
                    foreach (var link in entry.Elements(atom + "link"))
                    {
                        string rel = (string)link.Attribute("rel");
                        string type = (string)link.Attribute("type");
                        if ((rel == "enclosure" || (type != null && type.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))))
                        { audio = SafeUrl((string)link.Attribute("href")); if (audio != null) break; }
                    }
                    if (audio == null) continue;
                    result.Episodes.Add(new PodcastEpisode
                    {
                        Id = (string)entry.Element(atom + "id") ?? audio,
                        Title = Clean((string)entry.Element(atom + "title"), 300),
                        Description = Clean((string)entry.Element(atom + "summary") ?? (string)entry.Element(atom + "content"), 12000),
                        AudioUrl = audio,
                        WebPageUrl = SafeUrl((string)entry.Elements(atom + "link")
                            .Where(x => (string)x.Attribute("rel") == "alternate" || x.Attribute("rel") == null)
                            .Select(x => (string)x.Attribute("href")).FirstOrDefault()),
                        PublishedUtc = (string)entry.Element(atom + "published") ?? (string)entry.Element(atom + "updated"),
                        ArtworkUrl = FindEpisodeArtwork(entry)
                    });
                }
            }
            else throw new InvalidDataException("Unsupported feed format. Use RSS 2.0 or Atom.");

            if (string.IsNullOrWhiteSpace(result.Title)) result.Title = new Uri(feedUrl).Host;
            foreach (var episode in result.Episodes)
                if (string.IsNullOrWhiteSpace(episode.ArtworkUrl)) episode.ArtworkUrl = result.ImageUrl;
            result.LastRefreshedUtc = DateTime.UtcNow.ToString("o");
            return result;
        }



        private static string FindEpisodeArtwork(XElement element)
        {
            if (element == null) return null;
            foreach (var child in element.Elements())
            {
                string local = child.Name.LocalName;
                if (local.Equals("content", StringComparison.OrdinalIgnoreCase))
                {
                    string medium = (string)child.Attribute("medium");
                    string contentType = (string)child.Attribute("type");
                    if (!string.Equals(medium, "image", StringComparison.OrdinalIgnoreCase) &&
                        (contentType == null || !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)))
                        continue;
                }
                if (local.Equals("image", StringComparison.OrdinalIgnoreCase) ||
                    local.Equals("thumbnail", StringComparison.OrdinalIgnoreCase) ||
                    local.Equals("content", StringComparison.OrdinalIgnoreCase))
                {
                    string candidate = (string)child.Attribute("href") ??
                        (string)child.Attribute("url") ??
                        (string)child.Attribute("src");
                    candidate = SafeUrl(candidate);
                    if (candidate != null) return candidate;

                    var nestedUrl = child.Elements().FirstOrDefault(x => x.Name.LocalName.Equals("url", StringComparison.OrdinalIgnoreCase));
                    if (nestedUrl != null)
                    {
                        candidate = SafeUrl(nestedUrl.Value);
                        if (candidate != null) return candidate;
                    }
                }
            }
            return null;
        }

        public static List<PodcastSubscription> ImportOpml(string path)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaxFeedBytes
            };
            var imported = new List<PodcastSubscription>();
            int outlinesRead = 0;

            // Stream OPML instead of materializing its entire XML tree. Stop reading
            // as soon as the outline budget is exhausted, while retaining the document
            // character limit and safe HTTP(S)-only feed validation.
            using (var reader = XmlReader.Create(path, settings))
            {
                while (outlinesRead < MaxOpmlOutlines && reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element ||
                        !string.Equals(reader.LocalName, "outline", StringComparison.OrdinalIgnoreCase))
                        continue;

                    outlinesRead++;
                    string url = SafeUrl(reader.GetAttribute("xmlUrl"));
                    if (url == null) continue;

                    string title = Clean(reader.GetAttribute("title") ?? reader.GetAttribute("text"), 300);
                    imported.Add(new PodcastSubscription
                    {
                        FeedUrl = url,
                        Title = string.IsNullOrWhiteSpace(title) ? new Uri(url).Host : title
                    });
                }
            }

            return imported.GroupBy(x => x.FeedUrl, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.First()).Take(MaxOpmlSubscriptions).ToList();
        }

        public static void ExportOpml(string path, IEnumerable<PodcastSubscription> subscriptions)
        {
            var body = new XElement("body");
            foreach (var sub in subscriptions ?? Enumerable.Empty<PodcastSubscription>())
            {
                if (sub == null || !IsHttpUrl(sub.FeedUrl)) continue;
                body.Add(new XElement("outline",
                    new XAttribute("type", "rss"),
                    new XAttribute("text", Clean(sub.Title, 300)),
                    new XAttribute("title", Clean(sub.Title, 300)),
                    new XAttribute("xmlUrl", sub.FeedUrl)));
            }
            var doc = new XDocument(new XDeclaration("1.0", "utf-8", "yes"),
                new XElement("opml", new XAttribute("version", "2.0"),
                    new XElement("head", new XElement("title", "Wicked Music Podcast Subscriptions")), body));
            doc.Save(path);
        }

        public static string DownloadEpisode(PodcastEpisode episode)
        {
            if (episode == null || !IsHttpUrl(episode.AudioUrl))
                throw new ArgumentException("Episode audio URL is invalid.");
            Directory.CreateDirectory(Path.Combine(Root, "Downloads"));
            string extension = Path.GetExtension(new Uri(episode.AudioUrl).AbsolutePath).ToLowerInvariant();
            if (!new[] { ".mp3", ".m4a", ".m4b", ".aac", ".ogg", ".opus", ".wav", ".flac", ".mp4", ".m4v" }.Contains(extension))
                extension = ".mp3";
            // Keep already-associated downloads stable, but reject empty or interrupted files.
            if (!string.IsNullOrWhiteSpace(episode.LocalFilePath) && File.Exists(episode.LocalFilePath) &&
                new FileInfo(episode.LocalFilePath).Length > 0)
            {
                episode.IsDownloaded = true;
                return episode.LocalFilePath;
            }
            string safeId = new string((episode.Id ?? "episode").Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').Take(36).ToArray());
            if (safeId.Length == 0) safeId = "episode";
            string urlHash;
            using (var sha = SHA256.Create())
                urlHash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(episode.AudioUrl)))
                    .Replace("-", "").Substring(0, 16).ToLowerInvariant();
            string target = Path.Combine(Root, "Downloads", safeId + "_" + urlHash + extension);
            if (File.Exists(target) && new FileInfo(target).Length > 0)
            {
                episode.LocalFilePath = target;
                episode.IsDownloaded = true;
                return target;
            }

            string temporary = target + "." + Guid.NewGuid().ToString("N") + ".download";
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(episode.AudioUrl);
                request.UserAgent = "WickedMusic/1.0";
                request.Timeout = 15000;
                request.ReadWriteTimeout = 15000;
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    if (response.ContentLength > 0 && response.ContentLength > 1024L * 1024L * 1024L)
                        throw new InvalidDataException("Episode is larger than the 1 GB download limit.");
                    using (var input = response.GetResponseStream())
                    using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        byte[] buffer = new byte[65536];
                        long total = 0;
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            total += read;
                            if (total > 1024L * 1024L * 1024L)
                                throw new InvalidDataException("Episode exceeded the 1 GB download limit.");
                            output.Write(buffer, 0, read);
                        }
                        output.Flush(true);
                        if (total <= 0)
                            throw new InvalidDataException("The podcast server returned an empty episode.");
                        if (response.ContentLength >= 0 && total != response.ContentLength)
                            throw new InvalidDataException("The podcast server returned an incomplete episode download.");
                    }
                }

                // Publish only a complete download. A crash during transfer leaves
                // an isolated .download file, never a false completed episode.
                try
                {
                    if (File.Exists(target))
                    {
                        if (new FileInfo(target).Length > 0)
                        {
                            File.Delete(temporary);
                        }
                        else
                        {
                            File.Delete(target);
                            File.Move(temporary, target);
                        }
                    }
                    else
                    {
                        File.Move(temporary, target);
                    }
                }
                catch (IOException)
                {
                    // Another concurrent download may have won the atomic rename.
                    if (!File.Exists(target) || new FileInfo(target).Length <= 0) throw;
                    try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
                }
                episode.LocalFilePath = target;
                episode.IsDownloaded = true;
                return target;
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
            }
        }

        public static void DeleteEpisodeDownload(PodcastEpisode episode)
        {
            if (episode == null || string.IsNullOrWhiteSpace(episode.LocalFilePath))
                throw new ArgumentException("No downloaded episode file is selected.");
            string downloadsRoot = Path.GetFullPath(Path.Combine(Root, "Downloads")) + Path.DirectorySeparatorChar;
            string candidate = Path.GetFullPath(episode.LocalFilePath);
            if (!candidate.StartsWith(downloadsRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The selected file is outside the podcast downloads folder.");
            if (File.Exists(candidate)) File.Delete(candidate);
            episode.LocalFilePath = null;
            episode.IsDownloaded = false;
        }

        private static bool IsHttpUrl(string value)
        {
            Uri uri;
            return Uri.TryCreate(value, UriKind.Absolute, out uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }
        private static string SafeUrl(string value) { return IsHttpUrl(value) ? value : null; }
        private static string Value(XElement parent, string name) { return parent.Element(name) == null ? null : parent.Element(name).Value; }
        private static string Clean(string value, int max)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            string clean = System.Text.RegularExpressions.Regex.Replace(value, "<[^>]+>", " ");
            clean = System.Net.WebUtility.HtmlDecode(clean);
            clean = System.Text.RegularExpressions.Regex.Replace(clean, "\\s+", " ").Trim();
            return clean.Length > max ? clean.Substring(0, max) : clean;
        }
        private static long ParseLong(string value) { long n; return long.TryParse(value, out n) ? Math.Max(0, n) : 0; }
        private static long ParseDuration(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return 0;
            TimeSpan ts;
            if (TimeSpan.TryParse(value, out ts)) return Math.Max(0, (long)ts.TotalSeconds);
            long seconds;
            return long.TryParse(value, out seconds) ? Math.Max(0, seconds) : 0;
        }
    }
}
