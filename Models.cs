using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Vesper
{
    [DataContract]
    public class Track
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Title { get; set; }
        [DataMember] public string Artist { get; set; }
        [DataMember] public string Album { get; set; }
        [DataMember] public string Genre { get; set; }
        [DataMember] public string AlbumArtist { get; set; }
        [DataMember] public string Composer { get; set; }
        [DataMember] public int Year { get; set; }
        [DataMember] public int TrackNumber { get; set; }
        [DataMember] public int DiscNumber { get; set; }
        [DataMember] public int Bpm { get; set; }
        [DataMember] public string MusicBrainzRecordingId { get; set; }
        [DataMember] public int DurationSeconds { get; set; }
        [DataMember] public string FilePath { get; set; }
        [DataMember] public string PreviewUrl { get; set; }
        [DataMember] public string SourceUrl { get; set; }
        [DataMember] public string SourceProvider { get; set; }
        [DataMember] public string LicenseUrl { get; set; }
        [DataMember] public string AttributionUrl { get; set; }
        [DataMember] public string YouTubeId { get; set; }
        [DataMember] public string ArtworkUrl { get; set; }
        [DataMember] public bool IsOnline { get; set; }
        [DataMember] public bool IsLiveStream { get; set; }
        [DataMember] public bool IsDirectStream { get; set; }
        [DataMember] public bool IsLiked { get; set; }
        [DataMember] public int TimesPlayed { get; set; }
        [DataMember] public int UserRating { get; set; }
        [DataMember] public string LastPlayedUtc { get; set; }
        [DataMember] public string VideoFilePath { get; set; }
        public long PlayCount { get; set; }

        public string FormattedDuration
        {
            get
            {
                if (IsLiveStream) return "LIVE";
                int mins = Math.Max(0, DurationSeconds) / 60;
                int secs = Math.Max(0, DurationSeconds) % 60;
                return string.Format("{0}:{1:D2}", mins, secs);
            }
        }

        public string FormattedPlays
        {
            get
            {
                if (!IsOnline) return "LOCAL";
                if (IsLiveStream) return "RADIO";
                if (!string.IsNullOrEmpty(YouTubeId)) return "YT MUSIC";
                if (PlayCount >= 1000000) return string.Format("{0:F1}M", PlayCount / 1000000.0);
                if (PlayCount >= 1000) return string.Format("{0:F1}K", PlayCount / 1000.0);
                return PlayCount > 0 ? PlayCount.ToString("N0") : "ONLINE";
            }
        }
    }

    [DataContract]
    public class AppSettings
    {
        [DataMember] public double WindowOpacity { get; set; }
        [DataMember] public bool AutoFetchVocals { get; set; }
        [DataMember] public bool AutoPlayNext { get; set; }
        [DataMember] public bool MiniPlayerAlwaysOnTop { get; set; }
        [DataMember] public double PlaybackSpeed { get; set; }
        [DataMember] public int Volume { get; set; }
        [DataMember] public string ProfileName { get; set; }
        [DataMember] public string ProfileBio { get; set; }
        [DataMember] public string ThemeAccent { get; set; }
        [DataMember] public long TotalTracksPlayed { get; set; }
        [DataMember] public long TotalSecondsListened { get; set; }
        [DataMember] public bool DisableCinematicEffects { get; set; }
        [DataMember] public int StemMode { get; set; }
        [DataMember] public string ProfilePhotoPath { get; set; }
        [DataMember] public string AccountTag { get; set; }
        [DataMember] public List<string> SearchHistory { get; set; }
        [DataMember] public List<string> FollowedCreators { get; set; }
        [DataMember] public bool GameSafeMode { get; set; }
        [DataMember] public double MiniHudWidth { get; set; }
        [DataMember] public double MiniHudHeight { get; set; }
        [DataMember] public bool MiniHudResizable { get; set; }
        [DataMember] public string MiniHudSkin { get; set; }
        [DataMember] public double MiniHudOpacity { get; set; }
        [DataMember] public string MiniHudBackgroundPath { get; set; }
        [DataMember] public bool? MiniHudShowArtwork { get; set; }
        [DataMember] public string ClassicOverlaySkin { get; set; }
        [DataMember] public bool ClassicOverlayAlwaysOnTop { get; set; }
        [DataMember] public double ClassicOverlayOpacity { get; set; }
        [DataMember] public string ClassicOverlayBackgroundPath { get; set; }
        [DataMember] public string ClassicOverlayAccentColor { get; set; }
        [DataMember] public bool ClassicOverlayEffectsEnabled { get; set; }
        [DataMember] public string ClassicOverlayEffectMode { get; set; }
        [DataMember] public int LyricsOffsetMs { get; set; }
        [DataMember] public int MaxCacheMb { get; set; }
        [DataMember] public bool MinimizeToTray { get; set; }
        [DataMember] public bool? AutoUpdateEnabled { get; set; }
        [DataMember] public string LastDismissedUpdateVersion { get; set; }

        public AppSettings()
        {
            WindowOpacity = 1.0;
            AutoFetchVocals = true;
            AutoPlayNext = true;
            MiniPlayerAlwaysOnTop = true;
            PlaybackSpeed = 1.0;
            Volume = 80;
            ProfileName = string.IsNullOrWhiteSpace(Environment.UserName) ? "Listener" : Environment.UserName;
            ProfileBio = "Full-length audio listener";
            ThemeAccent = "Cupertino";
            AccountTag = "DEV";
            SearchHistory = new List<string>();
            FollowedCreators = new List<string>();
            MiniHudWidth = 344;
            MiniHudHeight = 132;
            MiniHudSkin = "Glass";
            MiniHudOpacity = 0.96;
            MiniHudShowArtwork = true;
            ClassicOverlaySkin = "Winamp 2";
            ClassicOverlayAlwaysOnTop = true;
            ClassicOverlayOpacity = 0.96;
            ClassicOverlayEffectsEnabled = true;
            ClassicOverlayEffectMode = "Spectrum";
            MaxCacheMb = 500;
            AutoUpdateEnabled = true;
        }
    }

    public static class SettingsStore
    {
        private static readonly string AppDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Vesper");
        private static readonly string SettingsFile = Path.Combine(AppDir, "settings_v2.json");
        private static bool _settingsSaveBlocked;

        private static void PreserveUnreadableSettings()
        {
            if (!File.Exists(SettingsFile)) return;
            string recovery = SettingsFile + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".bak";
            try { File.Move(SettingsFile, recovery); }
            catch { _settingsSaveBlocked = true; }
        }

        private static void WriteSettingsAtomically(AppSettings settings)
        {
            string temp = SettingsFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    new DataContractJsonSerializer(typeof(AppSettings)).WriteObject(fs, settings);
                    fs.Flush(true);
                }
                if (File.Exists(SettingsFile)) File.Replace(temp, SettingsFile, null);
                else File.Move(temp, SettingsFile);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsFile))
                {
                    using (var fs = File.OpenRead(SettingsFile))
                    {
                        var ser = new DataContractJsonSerializer(typeof(AppSettings));
                        var s = ser.ReadObject(fs) as AppSettings;
                        if (s != null)
                        {
                            if (s.WindowOpacity < 0.35 || s.WindowOpacity > 1.0) s.WindowOpacity = 1.0;
                            if (s.PlaybackSpeed < 0.5 || s.PlaybackSpeed > 2.0) s.PlaybackSpeed = 1.0;
                            if (s.Volume < 0 || s.Volume > 100) s.Volume = 80;
                            if (s.StemMode < 0 || s.StemMode > 2) s.StemMode = 0;
                            if (string.IsNullOrWhiteSpace(s.ProfileName)) s.ProfileName = string.IsNullOrWhiteSpace(Environment.UserName) ? "Listener" : Environment.UserName;
                            if (string.IsNullOrWhiteSpace(s.ProfileBio)) s.ProfileBio = "Full-length audio listener";
                            if (string.IsNullOrWhiteSpace(s.ThemeAccent)) s.ThemeAccent = "Cupertino";
                            if (s.AccountTag == null) s.AccountTag = "DEV";
                            if (s.SearchHistory == null) s.SearchHistory = new List<string>();
                            if (s.FollowedCreators == null) s.FollowedCreators = new List<string>();
                            if (s.MiniHudWidth < 310 || s.MiniHudWidth > 680) s.MiniHudWidth = 344;
                            if (s.MiniHudHeight < 124 || s.MiniHudHeight > 240) s.MiniHudHeight = 132;
                            if (string.IsNullOrWhiteSpace(s.MiniHudSkin)) s.MiniHudSkin = "Glass";
                            if (!new[] { "Glass", "Midnight", "Neon", "Frost", "Ember", "Minimal", "Winamp", "Xbox", "WMP 10", "iPod", "Alien", "Classic 95", "Carbon", "Ultra Bar" }.Contains(s.MiniHudSkin)) s.MiniHudSkin = "Glass";
                            if (s.LyricsOffsetMs < -10000 || s.LyricsOffsetMs > 10000) s.LyricsOffsetMs = 0;
                            if (s.MiniHudOpacity < 0.35 || s.MiniHudOpacity > 1.0) s.MiniHudOpacity = 0.96;
                            if (string.IsNullOrWhiteSpace(s.ClassicOverlaySkin) || !new[] { "Winamp 2", "Windows Media Player 10", "iPod Classic", "Windows 95", "Carbon", "Matrix Terminal", "Cyberpunk Neon", "Synthwave Sunset", "Vaporwave", "Arctic Ice", "Blood Moon", "Toxic Waste", "Ocean Deep", "Royal Purple", "Rose Gold", "Amber CRT", "Solarized Light", "Midnight Blue", "Sakura", "Dracula", "Nord Frost", "Forest Green", "Lava Flow", "Monochrome", "Retro Beige", "Electric Blue", "Ghost White", "Pumpkin Spice", "Emerald City", "Chrome Silver", "Deep Space", "Miami Vice", "Raspberry", "Golden Hour", "Terminal Amber" }.Contains(s.ClassicOverlaySkin)) s.ClassicOverlaySkin = "Winamp 2";
                            if (s.ClassicOverlayOpacity < 0.45 || s.ClassicOverlayOpacity > 1.0) s.ClassicOverlayOpacity = 0.96;
                            if (string.IsNullOrWhiteSpace(s.ClassicOverlayEffectMode) || !new[] { "Spectrum", "Orbit Rings", "Neon Wave", "Pulse Grid", "Digital Rain" }.Contains(s.ClassicOverlayEffectMode)) s.ClassicOverlayEffectMode = "Spectrum";
                            if (s.MaxCacheMb == 0) s.MaxCacheMb = 500;
                            if (!s.AutoUpdateEnabled.HasValue) s.AutoUpdateEnabled = true;
                            return s;
                        }
                    }
                }
            }
            catch { PreserveUnreadableSettings(); }
            return new AppSettings();
        }

        public static void Save(AppSettings settings)
        {
            if (_settingsSaveBlocked || settings == null) return;
            try
            {
                if (!Directory.Exists(AppDir)) Directory.CreateDirectory(AppDir);
                WriteSettingsAtomically(settings);
            }
            catch { }
        }

        public static void AddSearchHistory(AppSettings settings, string query)
        {
            if (settings == null || string.IsNullOrWhiteSpace(query)) return;
            if (settings.SearchHistory == null) settings.SearchHistory = new List<string>();
            string clean = query.Trim();
            settings.SearchHistory.RemoveAll(q => string.Equals(q, clean, StringComparison.OrdinalIgnoreCase));
            settings.SearchHistory.Insert(0, clean);
            if (settings.SearchHistory.Count > 12)
            {
                settings.SearchHistory.RemoveRange(12, settings.SearchHistory.Count - 12);
            }
            Save(settings);
        }

        public static void RemoveSearchHistory(AppSettings settings, string query)
        {
            if (settings == null || settings.SearchHistory == null || string.IsNullOrWhiteSpace(query)) return;
            settings.SearchHistory.RemoveAll(q => string.Equals(q, query.Trim(), StringComparison.OrdinalIgnoreCase));
            Save(settings);
        }

        public static void ClearSearchHistory(AppSettings settings)
        {
            if (settings == null || settings.SearchHistory == null) return;
            settings.SearchHistory.Clear();
            Save(settings);
        }

        public static string CopyProfileAvatarToAppData(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath)) return sourcePath;
            try
            {
                string avDir = Path.Combine(AppDir, "avatars");
                if (!Directory.Exists(avDir)) Directory.CreateDirectory(avDir);
                string ext = Path.GetExtension(sourcePath);
                if (string.IsNullOrEmpty(ext)) ext = ".png";
                string dest = Path.Combine(avDir, "profile_avatar" + ext.ToLowerInvariant());
                if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(sourcePath, dest, true);
                }
                return dest;
            }
            catch
            {
                return sourcePath;
            }
        }

        public static string CopyMiniHudBackgroundToAppData(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath)) return string.Empty;
            try
            {
                string ext = Path.GetExtension(sourcePath).ToLowerInvariant();
                if (!new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif" }.Contains(ext)) return string.Empty;
                if (!Directory.Exists(AppDir)) Directory.CreateDirectory(AppDir);
                string dest = Path.Combine(AppDir, "minihud_background" + ext);
                if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                    File.Copy(sourcePath, dest, true);
                return dest;
            }
            catch { return string.Empty; }
        }

        public static void ExportBackup(string destJsonPath, AppSettings settings, LibraryData library)
        {
            var bundle = new VesperBackupBundle
            {
                Settings = settings ?? new AppSettings(),
                Library = library ?? new LibraryData(),
                ExportedUtc = DateTime.UtcNow.ToString("o")
            };
            using (var fs = File.Create(destJsonPath))
            {
                var ser = new DataContractJsonSerializer(typeof(VesperBackupBundle));
                ser.WriteObject(fs, bundle);
            }
        }

        public static bool ImportBackup(string srcJsonPath, out AppSettings importedSettings, out LibraryData importedLibrary)
        {
            importedSettings = null;
            importedLibrary = null;
            try
            {
                if (!File.Exists(srcJsonPath)) return false;
                using (var fs = File.OpenRead(srcJsonPath))
                {
                    var ser = new DataContractJsonSerializer(typeof(VesperBackupBundle));
                    var bundle = ser.ReadObject(fs) as VesperBackupBundle;
                    if (bundle == null || bundle.Settings == null || bundle.Library == null) return false;
                    if (bundle.Library.Tracks == null) bundle.Library.Tracks = new List<Track>();
                    if (bundle.Library.Playlists == null) bundle.Library.Playlists = new List<Playlist>();
                    if (bundle.Library.RecentlyPlayed == null) bundle.Library.RecentlyPlayed = new List<Track>();
                    if (bundle.Settings.SearchHistory == null) bundle.Settings.SearchHistory = new List<string>();
                    if (bundle.Settings.FollowedCreators == null) bundle.Settings.FollowedCreators = new List<string>();
                    if (bundle.Settings.MaxCacheMb == 0) bundle.Settings.MaxCacheMb = 500;
                    importedSettings = bundle.Settings;
                    importedLibrary = bundle.Library;
                    Save(importedSettings);
                    LibraryStore.Save(importedLibrary);
                    return true;
                }
            }
            catch { return false; }
        }
    }

    [DataContract]
    public class VesperBackupBundle
    {
        [DataMember] public string ExportedUtc { get; set; }
        [DataMember] public AppSettings Settings { get; set; }
        [DataMember] public LibraryData Library { get; set; }
    }

    public class LyricWord
    {
        public double TimeSeconds { get; set; }
        public string Text { get; set; }
    }

    public class LyricLine
    {
        public double TimeSeconds { get; set; }
        public string Text { get; set; }
        public List<LyricWord> Words { get; set; }

        public LyricLine()
        {
            Words = new List<LyricWord>();
        }
    }

    public class LyricsResult
    {
        public bool HasSynced { get; set; }
        public List<LyricLine> Lines { get; set; }
        public string PlainText { get; set; }
        public string Provider { get; set; }

        public LyricsResult()
        {
            Lines = new List<LyricLine>();
        }
    }

    [DataContract]
    public class Playlist
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Name { get; set; }
        [DataMember] public string Description { get; set; }
        [DataMember] public List<string> TrackIds { get; set; }
        [DataMember] public bool IsSystem { get; set; }
        [DataMember] public bool IsFavorite { get; set; }
        [DataMember] public string SmartRule { get; set; }
        [DataMember] public string SmartRuleValue { get; set; }

        public bool IsSmart { get { return !string.IsNullOrWhiteSpace(SmartRule); } }

        public Playlist()
        {
            TrackIds = new List<string>();
        }
    }

    [DataContract]
    public class LibraryData
    {
        [DataMember] public List<Track> Tracks { get; set; }
        [DataMember] public List<Playlist> Playlists { get; set; }
        [DataMember] public List<Track> RecentlyPlayed { get; set; }

        public LibraryData()
        {
            Tracks = new List<Track>();
            Playlists = new List<Playlist>();
            RecentlyPlayed = new List<Track>();
        }
    }

    [DataContract]
    internal class PipedSearchResponse
    {
        [DataMember(Name = "items")] public List<PipedItem> Items { get; set; }
    }

    [DataContract]
    internal class PipedItem
    {
        [DataMember(Name = "url")] public string Url { get; set; }
        [DataMember(Name = "title")] public string Title { get; set; }
        [DataMember(Name = "type")] public string Type { get; set; }
        [DataMember(Name = "thumbnail")] public string Thumbnail { get; set; }
        [DataMember(Name = "extractor_key")] public string ExtractorKey { get; set; }
        [DataMember(Name = "uploaderName")] public string UploaderName { get; set; }
        [DataMember(Name = "duration")] public int Duration { get; set; }
        [DataMember(Name = "views")] public long Views { get; set; }
    }

    [DataContract]
    internal class YtDlpSearchResponse
    {
        [DataMember(Name = "entries")] public List<YtDlpEntry> Entries { get; set; }
    }

    [DataContract]
    internal class YtDlpEntry
    {
        [DataMember(Name = "id")] public string Id { get; set; }
        [DataMember(Name = "title")] public string Title { get; set; }
        [DataMember(Name = "uploader")] public string Uploader { get; set; }
        [DataMember(Name = "channel")] public string Channel { get; set; }
        [DataMember(Name = "duration")] public double Duration { get; set; }
        [DataMember(Name = "view_count")] public long ViewCount { get; set; }
        [DataMember(Name = "webpage_url")] public string WebpageUrl { get; set; }
        [DataMember(Name = "url")] public string Url { get; set; }
        [DataMember(Name = "thumbnail")] public string Thumbnail { get; set; }
        [DataMember(Name = "extractor_key")] public string ExtractorKey { get; set; }
    }

    [DataContract]
    internal class DeezerSearchResponse
    {
        [DataMember(Name = "data")] public List<DeezerTrack> Data { get; set; }
    }

    [DataContract]
    internal class DeezerTrack
    {
        [DataMember(Name = "id")] public long Id { get; set; }
        [DataMember(Name = "title")] public string Title { get; set; }
        [DataMember(Name = "duration")] public int Duration { get; set; }
        [DataMember(Name = "preview")] public string Preview { get; set; }
        [DataMember(Name = "rank")] public long Rank { get; set; }
        [DataMember(Name = "artist")] public DeezerArtist Artist { get; set; }
        [DataMember(Name = "album")] public DeezerAlbum Album { get; set; }
    }

    [DataContract]
    internal class DeezerArtist
    {
        [DataMember(Name = "name")] public string Name { get; set; }
    }

    [DataContract]
    internal class DeezerAlbum
    {
        [DataMember(Name = "title")] public string Title { get; set; }
        [DataMember(Name = "cover_xl")] public string CoverXl { get; set; }
        [DataMember(Name = "cover_big")] public string CoverBig { get; set; }
    }

    [DataContract]
    internal class ItunesSearchResponse
    {
        [DataMember(Name = "results")] public List<ItunesItem> Results { get; set; }
    }

    [DataContract]
    internal class ItunesItem
    {
        [DataMember(Name = "trackId")] public long TrackId { get; set; }
        [DataMember(Name = "trackName")] public string TrackName { get; set; }
        [DataMember(Name = "artistName")] public string ArtistName { get; set; }
        [DataMember(Name = "collectionName")] public string CollectionName { get; set; }
        [DataMember(Name = "artworkUrl100")] public string ArtworkUrl100 { get; set; }
        [DataMember(Name = "trackTimeMillis")] public int TrackTimeMillis { get; set; }
        [DataMember(Name = "previewUrl")] public string PreviewUrl { get; set; }
    }

    [DataContract]
    internal class InvidiousItem
    {
        [DataMember(Name = "videoId")] public string VideoId { get; set; }
        [DataMember(Name = "title")] public string Title { get; set; }
        [DataMember(Name = "author")] public string Author { get; set; }
        [DataMember(Name = "lengthSeconds")] public int LengthSeconds { get; set; }
        [DataMember(Name = "viewCount")] public long ViewCount { get; set; }
    }

    [DataContract]
    internal class AudiusSearchResponse
    {
        [DataMember(Name = "data")] public List<AudiusTrack> Data { get; set; }
    }

    [DataContract]
    internal class AudiusTrack
    {
        [DataMember(Name = "id")] public string Id { get; set; }
        [DataMember(Name = "title")] public string Title { get; set; }
        [DataMember(Name = "duration")] public int Duration { get; set; }
        [DataMember(Name = "play_count")] public long PlayCount { get; set; }
        [DataMember(Name = "genre")] public string Genre { get; set; }
        [DataMember(Name = "is_streamable")] public bool IsStreamable { get; set; }
        [DataMember(Name = "user")] public AudiusUser User { get; set; }
        [DataMember(Name = "artwork")] public AudiusArtwork Artwork { get; set; }
    }

    [DataContract]
    internal class AudiusUser
    {
        [DataMember(Name = "id")] public string Id { get; set; }
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "handle")] public string Handle { get; set; }
        [DataMember(Name = "bio")] public string Bio { get; set; }
        [DataMember(Name = "follower_count")] public long FollowerCount { get; set; }
        [DataMember(Name = "track_count")] public int TrackCount { get; set; }
        [DataMember(Name = "is_verified")] public bool IsVerified { get; set; }
        [DataMember(Name = "profile_picture")] public AudiusArtwork ProfilePicture { get; set; }
    }

    [DataContract]
    internal class AudiusUsersSearchResponse
    {
        [DataMember(Name = "data")] public List<AudiusUser> Data { get; set; }
    }

    public class CreatorProfile
    {
        public string Name { get; set; }
        public string Handle { get; set; }
        public string Platform { get; set; }
        public string Bio { get; set; }
        public string AvatarUrl { get; set; }
        public bool IsVerified { get; set; }
        public long FollowerCount { get; set; }
        public List<Track> Tracks { get; set; }

        public CreatorProfile()
        {
            Tracks = new List<Track>();
        }
    }

    [DataContract]
    internal class AudiusArtwork
    {
        [DataMember(Name = "150x150")] public string Size150 { get; set; }
        [DataMember(Name = "480x480")] public string Size480 { get; set; }
        [DataMember(Name = "1000x1000")] public string Size1000 { get; set; }
    }

    [DataContract]
    internal class LrcLibItem
    {
        [DataMember(Name = "trackName")] public string TrackName { get; set; }
        [DataMember(Name = "artistName")] public string ArtistName { get; set; }
        [DataMember(Name = "plainLyrics")] public string PlainLyrics { get; set; }
        [DataMember(Name = "syncedLyrics")] public string SyncedLyrics { get; set; }
    }

    [DataContract]
    internal class LyricsOvhResponse
    {
        [DataMember(Name = "lyrics")] public string Lyrics { get; set; }
    }

    // Search supports provider catalogs and user-pasted public media URLs.
    public static class OnlineSearchService
    {
        private static readonly Dictionary<string, ImageSource> ArtCache = new Dictionary<string, ImageSource>();
        private static readonly Queue<string> ArtCacheOrder = new Queue<string>();
        private static readonly Dictionary<string, ImageSource> HdArtCache = new Dictionary<string, ImageSource>();
        private static readonly Queue<string> HdArtCacheOrder = new Queue<string>();
        private static readonly Dictionary<string, Tuple<DateTime, List<Track>>> SearchQueryCache = new Dictionary<string, Tuple<DateTime, List<Track>>>();
        private static readonly Queue<string> SearchQueryCacheOrder = new Queue<string>();
        private static readonly SemaphoreSlim ArtFetchThrottle = new SemaphoreSlim(4, 4);
        private static readonly Dictionary<string, List<Action<ImageSource>>> PendingCallbacks = new Dictionary<string, List<Action<ImageSource>>>();
        private static readonly Dictionary<string, List<Action<ImageSource>>> PendingHdCallbacks = new Dictionary<string, List<Action<ImageSource>>>();
        private static readonly object ArtworkLookupGate = new object();
        private static readonly Dictionary<string, string> ArtworkLookupCache = new Dictionary<string, string>();
        private static readonly Dictionary<string, List<Action<string>>> PendingArtworkLookups = new Dictionary<string, List<Action<string>>>();
        private static readonly SemaphoreSlim ArtworkLookupThrottle = new SemaphoreSlim(2, 2);

        private static void SafeSignal(CountdownEvent ev)
        {
            if (ev == null) return;
            try { ev.Signal(); } catch { }
        }

        private static HttpWebRequest CreateFastRequest(string url, int timeoutMs = 7000)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "WickedMusic/2.1";
            req.Timeout = timeoutMs;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            return req;
        }

        static OnlineSearchService()
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
                ServicePointManager.DefaultConnectionLimit = 12;
                ServicePointManager.UseNagleAlgorithm = false;
            }
            catch { }
        }

        public static void FetchFeedAsync(string genre, Action<List<Track>, string> onComplete)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (genre == "All")
                    {
                        var ytHits = SearchYouTubeMusic("top music hits 2026");
                        if (ytHits.Count > 0)
                        {
                            onComplete(ytHits, null);
                            return;
                        }
                    }

                    string url = string.IsNullOrEmpty(genre) || genre == "All"
                        ? "https://api.audius.co/v1/tracks/trending?app_name=WickedMusic&limit=25"
                        : string.Format("https://api.audius.co/v1/tracks/trending?genre={0}&app_name=WickedMusic&limit=25", Uri.EscapeDataString(genre));
                    var tracks = FetchAudiusUrl(url);
                    onComplete(tracks, null);
                }
                catch (Exception ex)
                {
                    onComplete(new List<Track>(), ex.Message);
                }
            });
        }

        public static void SearchAsync(string query, Action<List<Track>, string> onComplete)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string q = (query ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(q))
                {
                    onComplete(new List<Track>(), null);
                    return;
                }

                Uri directUri;
                if (Uri.TryCreate(q, UriKind.Absolute, out directUri) &&
                    (directUri.Scheme == Uri.UriSchemeHttp || directUri.Scheme == Uri.UriSchemeHttps))
                {
                    try
                    {
                        Track directTrack = ResolveDirectMediaUrl(directUri);
                        onComplete(directTrack == null ? new List<Track>() : new List<Track> { directTrack },
                            directTrack == null ? "That link could not be resolved by the installed yt-dlp extractors." : null);
                    }
                    catch (Exception ex) { onComplete(new List<Track>(), ex.Message); }
                    return;
                }

                string cacheKey = q.ToLowerInvariant();
                lock (SearchQueryCache)
                {
                    Tuple<DateTime, List<Track>> hit;
                    if (SearchQueryCache.TryGetValue(cacheKey, out hit) && (DateTime.UtcNow - hit.Item1).TotalMinutes < 4.0)
                    {
                        onComplete(new List<Track>(hit.Item2), null);
                        return;
                    }
                }

                var rawPool = new List<Track>();
                var errs = new List<string>();
                object poolLock = new object();
                var extensionProviders = WickedMusicProviderRegistry.GetSearchProviders();
                var providerCancellation = new CancellationTokenSource();

                // Independent built-in and trusted extension providers run in parallel.
                // Each extension receives cancellation when the shared search window closes.
                var done = new CountdownEvent(11 + extensionProviders.Count);
                ThreadPool.QueueUserWorkItem(__ =>
                {
                    try
                    {
                        var hits = SearchDeezer(q);
                        lock (poolLock) { rawPool.AddRange(hits); }
                    }
                    catch (Exception ex) { lock (poolLock) { errs.Add(ex.Message); } }
                    finally { SafeSignal(done); }
                });

                ThreadPool.QueueUserWorkItem(__ =>
                {
                    try
                    {
                        var hits = SearchItunes(q);
                        lock (poolLock) { rawPool.AddRange(hits); }
                    }
                    catch (Exception ex) { lock (poolLock) { errs.Add(ex.Message); } }
                    finally { SafeSignal(done); }
                });

                ThreadPool.QueueUserWorkItem(__ =>
                {
                    try
                    {
                        var hits = SearchPiped(q, "music_songs", "YouTube Music");
                        lock (poolLock) { rawPool.AddRange(hits); }
                    }
                    catch (Exception ex) { lock (poolLock) { errs.Add(ex.Message); } }
                    finally { SafeSignal(done); }
                });

                ThreadPool.QueueUserWorkItem(__ =>
                {
                    try
                    {
                        var hits = SearchPiped(q, "all", "YouTube Audio");
                        lock (poolLock) { rawPool.AddRange(hits); }
                    }
                    catch (Exception ex) { lock (poolLock) { errs.Add(ex.Message); } }
                    finally { SafeSignal(done); }
                });

                ThreadPool.QueueUserWorkItem(__ =>
                {
                    try
                    {
                        var hits = SearchInvidious(q);
                        lock (poolLock) { rawPool.AddRange(hits); }
                    }
                    catch (Exception ex) { lock (poolLock) { errs.Add(ex.Message); } }
                    finally { SafeSignal(done); }
                });

                ThreadPool.QueueUserWorkItem(__ =>
                {
                    try
                    {
                        string url = string.Format("https://api.audius.co/v1/tracks/search?query={0}&app_name=WickedMusic&limit=50", Uri.EscapeDataString(q));
                        var hits = FetchAudiusUrl(url);
                        lock (poolLock) { rawPool.AddRange(hits); }
                    }
                    catch (Exception ex) { lock (poolLock) { errs.Add(ex.Message); } }
                    finally { SafeSignal(done); }
                });

                ThreadPool.QueueUserWorkItem(__ =>
                {
                    try
                    {
                        var dlpHits = SearchViaYtDlp(q);
                        lock (poolLock) { rawPool.AddRange(dlpHits); }
                    }
                    catch (Exception ex) { lock (poolLock) { errs.Add(ex.Message); } }
                    finally { SafeSignal(done); }
                });
                ThreadPool.QueueUserWorkItem(__ =>
                {
                    try
                    {
                        var hits = SearchViaYtDlp(q, "scsearch20:", "SoundCloud", "sc_");
                        lock (poolLock) { rawPool.AddRange(hits); }
                    }
                    catch (Exception ex) { lock (poolLock) { errs.Add(ex.Message); } }
                    finally { SafeSignal(done); }
                });


                ThreadPool.QueueUserWorkItem(__ =>
                {
                    try
                    {
                        var hits = SearchRadioBrowser(q);
                        lock (poolLock) { rawPool.AddRange(hits); }
                    }
                    catch (Exception ex) { lock (poolLock) { errs.Add("Radio Browser: " + ex.Message); } }
                    finally { SafeSignal(done); }
                });


                ThreadPool.QueueUserWorkItem(__ =>
                {
                    try
                    {
                        var hits = SearchInternetArchive(q);
                        lock (poolLock) { rawPool.AddRange(hits); }
                    }
                    catch (Exception ex) { lock (poolLock) { errs.Add("Internet Archive: " + ex.Message); } }
                    finally { SafeSignal(done); }
                });


                ThreadPool.QueueUserWorkItem(__ =>
                {
                    try
                    {
                        var hits = SearchJamendo(q);
                        lock (poolLock) { rawPool.AddRange(hits); }
                    }
                    catch (Exception ex) { lock (poolLock) { errs.Add("Jamendo: " + ex.Message); } }
                    finally { SafeSignal(done); }
                });

                foreach (var provider in extensionProviders)
                {
                    var selectedProvider = provider;
                    ThreadPool.QueueUserWorkItem(__ =>
                    {
                        try
                        {
                            string providerId = selectedProvider.Id;
                            var hits = selectedProvider.Search(q, providerCancellation.Token);
                            if (hits != null)
                            {
                                lock (poolLock)
                                {
                                    foreach (var hit in hits.Take(50))
                                    {
                                        if (hit == null) continue;
                                        hit.SourceProvider = providerId;
                                        rawPool.Add(hit);
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            lock (poolLock)
                            {
                                errs.Add("Extension provider: " + ex.Message);
                            }
                        }
                        finally { SafeSignal(done); }
                    });
                }

                done.Wait(13000);
                try { providerCancellation.Cancel(); } catch { }

                List<Track> ranked;
                lock (poolLock)
                {
                    ranked = FilterAndRankByQuery(rawPool, q);
                    if (ranked.Count > 250)
                    {
                        ranked = ranked.Take(250).ToList();
                    }
                }

                if (ranked.Count > 0)
                {
                    lock (SearchQueryCache)
                    {
                        if (!SearchQueryCache.ContainsKey(cacheKey))
                        {
                            SearchQueryCacheOrder.Enqueue(cacheKey);
                            while (SearchQueryCacheOrder.Count > 14)
                            {
                                string old = SearchQueryCacheOrder.Dequeue();
                                SearchQueryCache.Remove(old);
                            }
                        }
                        SearchQueryCache[cacheKey] = Tuple.Create(DateTime.UtcNow, ranked);
                    }
                }

                string errOut = null;
                if (ranked.Count == 0)
                {
                    lock (poolLock)
                    {
                        if (errs.Count > 0) errOut = errs[0];
                    }
                }
                onComplete(ranked, errOut);
            });
        }

        public static void SearchCreatorAsync(string creatorName, Action<CreatorProfile> onComplete)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string name = (creatorName ?? string.Empty).Trim();
                var profile = new CreatorProfile
                {
                    Name = string.IsNullOrEmpty(name) ? "Content Creator" : name,
                    Platform = "YouTube & Audius Creator",
                    Bio = "Streaming tracks, remixes, and releases matching this creator."
                };
                if (string.IsNullOrEmpty(name)) { onComplete(profile); return; }

                var ev = new CountdownEvent(2);
                ThreadPool.QueueUserWorkItem(__ =>
                {
                    try
                    {
                        string uUrl = string.Format("https://api.audius.co/v1/users/search?query={0}&app_name=WickedMusic&limit=4", Uri.EscapeDataString(name));
                        var req = CreateFastRequest(uUrl, 5500);
                        using (var resp = (HttpWebResponse)req.GetResponse())
                        using (var stream = resp.GetResponseStream())
                        {
                            var ser = new DataContractJsonSerializer(typeof(AudiusUsersSearchResponse));
                            var parsed = ser.ReadObject(stream) as AudiusUsersSearchResponse;
                            if (parsed != null && parsed.Data != null && parsed.Data.Count > 0)
                            {
                                AudiusUser best = parsed.Data.FirstOrDefault(u => string.Equals(u.Name, name, StringComparison.OrdinalIgnoreCase)) ?? parsed.Data[0];
                                if (!string.IsNullOrEmpty(best.Handle)) profile.Handle = "@" + best.Handle;
                                if (!string.IsNullOrWhiteSpace(best.Bio)) profile.Bio = best.Bio.Trim();
                                profile.FollowerCount = best.FollowerCount;
                                profile.IsVerified = best.IsVerified;
                                profile.Platform = best.IsVerified ? "Verified Audius & YouTube Creator" : "Audius & YouTube Creator";
                                if (best.ProfilePicture != null)
                                {
                                    profile.AvatarUrl = !string.IsNullOrEmpty(best.ProfilePicture.Size480)
                                        ? best.ProfilePicture.Size480
                                        : (!string.IsNullOrEmpty(best.ProfilePicture.Size1000) ? best.ProfilePicture.Size1000 : best.ProfilePicture.Size150);
                                }
                            }
                        }
                    }
                    catch { }
                    finally { SafeSignal(ev); }
                });

                ThreadPool.QueueUserWorkItem(__ =>
                {
                    try
                    {
                        SearchAsync(name, (list, err) =>
                        {
                            if (list != null)
                            {
                                profile.Tracks = list;
                                if (string.IsNullOrEmpty(profile.AvatarUrl))
                                {
                                    var withArt = list.FirstOrDefault(t => !string.IsNullOrEmpty(t.ArtworkUrl));
                                    if (withArt != null) profile.AvatarUrl = withArt.ArtworkUrl;
                                }
                            }
                            SafeSignal(ev);
                        });
                    }
                    catch { SafeSignal(ev); }
                });

                ev.Wait(8500);
                onComplete(profile);
            });
        }

        private static readonly Dictionary<string, string> ResolvedYtCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static string ResolveFullYouTubeId(string title, string artist)
        {
            string query = ((artist ?? "") + " " + (title ?? "")).Trim();
            if (string.IsNullOrWhiteSpace(query)) return null;
            lock (ResolvedYtCache)
            {
                string cached;
                if (ResolvedYtCache.TryGetValue(query, out cached)) return cached;
            }
            try
            {
                var hits = SearchPiped(query, "music_songs", "YouTube Music");
                if (hits.Count == 0) hits = SearchInvidious(query);
                if (hits.Count == 0) hits = SearchViaYtDlp(query);
                string vid = hits.Count > 0 ? hits[0].YouTubeId : null;
                if (!string.IsNullOrEmpty(vid))
                {
                    lock (ResolvedYtCache) { ResolvedYtCache[query] = vid; }
                }
                return vid;
            }
            catch { return null; }
        }


        private static List<Track> SearchRadioBrowser(string query)
        {
            var tracks = new List<Track>();
            string url = "https://de1.api.radio-browser.info/json/stations/search?name=" +
                Uri.EscapeDataString(query) + "&hidebroken=true&limit=20&order=clickcount&reverse=true";
            var req = CreateFastRequest(url, 6000);
            req.UserAgent = "WickedMusic/2.1 (internet radio directory)";
            using (var response = (HttpWebResponse)req.GetResponse())
            using (var stream = response.GetResponseStream())
            {
                var serializer = new DataContractJsonSerializer(typeof(List<RadioBrowserStation>));
                var stations = serializer.ReadObject(stream) as List<RadioBrowserStation>;
                if (stations == null) return tracks;
                foreach (var station in stations)
                {
                    if (station == null || string.IsNullOrWhiteSpace(station.Name)) continue;
                    Uri streamUri;
                    string streamUrl = station.UrlResolved ?? station.Url;
                    if (!Uri.TryCreate(streamUrl, UriKind.Absolute, out streamUri) ||
                        (streamUri.Scheme != Uri.UriSchemeHttp && streamUri.Scheme != Uri.UriSchemeHttps))
                        continue;
                    string country = station.Country ?? string.Empty;
                    string tags = station.Tags ?? string.Empty;
                    string codec = station.Codec ?? "Live";
                    tracks.Add(new Track
                    {
                        Id = "radio_" + (station.StationUuid ?? Guid.NewGuid().ToString("N")),
                        Title = station.Name.Trim(),
                        Artist = string.IsNullOrWhiteSpace(country) ? "Internet Radio" : country,
                        Album = "Live Radio • " + codec + (string.IsNullOrWhiteSpace(tags) ? string.Empty : " • " + tags),
                        Genre = tags,
                        DurationSeconds = 0,
                        SourceUrl = streamUri.AbsoluteUri,
                        SourceProvider = "Radio Browser",
                        ArtworkUrl = station.Favicon,
                        PlayCount = station.ClickCount,
                        IsOnline = true,
                        IsLiveStream = true
                    });
                }
            }
            return tracks;
        }

        [DataContract]
        private sealed class RadioBrowserStation
        {
            [DataMember(Name = "stationuuid")] public string StationUuid { get; set; }
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "url")] public string Url { get; set; }
            [DataMember(Name = "url_resolved")] public string UrlResolved { get; set; }
            [DataMember(Name = "favicon")] public string Favicon { get; set; }
            [DataMember(Name = "country")] public string Country { get; set; }
            [DataMember(Name = "tags")] public string Tags { get; set; }
            [DataMember(Name = "codec")] public string Codec { get; set; }
            [DataMember(Name = "clickcount")] public long ClickCount { get; set; }
        }


        private static List<Track> SearchInternetArchive(string query)
        {
            var tracks = new List<Track>();
            string phrase = "\"" + (query ?? string.Empty).Trim().Replace("\\", " ").Replace("\"", " ") + "\"";
            string archiveQuery = "mediatype:audio AND (title:" + phrase + " OR creator:" + phrase + ")";
            string searchUrl = "https://archive.org/advancedsearch.php?q=" + Uri.EscapeDataString(archiveQuery) +
                "&fl%5B%5D=identifier&fl%5B%5D=title&fl%5B%5D=creator&rows=8&page=1&output=json";
            var searchRequest = CreateFastRequest(searchUrl, 5500);
            using (var response = (HttpWebResponse)searchRequest.GetResponse())
            using (var stream = response.GetResponseStream())
            {
                var serializer = new DataContractJsonSerializer(typeof(ArchiveSearchResponse));
                var parsed = serializer.ReadObject(stream) as ArchiveSearchResponse;
                var docs = parsed == null || parsed.Response == null || parsed.Response.Docs == null
                    ? new List<ArchiveSearchItem>() : parsed.Response.Docs;
                foreach (var item in docs.Take(3))
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.Identifier) ||
                        item.Identifier.Contains("/") || item.Identifier.Contains("\\") ||
                        item.Identifier == "." || item.Identifier == "..") continue;
                    try
                    {
                        string metadataUrl = "https://archive.org/metadata/" + Uri.EscapeDataString(item.Identifier);
                        var metadataRequest = CreateFastRequest(metadataUrl, 1800);
                        using (var metadataResponse = (HttpWebResponse)metadataRequest.GetResponse())
                        using (var metadataStream = metadataResponse.GetResponseStream())
                        {
                            var metadataSerializer = new DataContractJsonSerializer(typeof(ArchiveMetadataResponse));
                            var metadata = metadataSerializer.ReadObject(metadataStream) as ArchiveMetadataResponse;
                            if (metadata == null || metadata.Metadata == null || !HasPermissiveAudioRights(
                                metadata.Metadata.LicenseUrl, metadata.Metadata.Rights)) continue;
                            var file = (metadata.Files ?? new List<ArchiveFile>())
                                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Name) &&
                                    !string.Equals(x.Private, "true", StringComparison.OrdinalIgnoreCase) &&
                                    IsSupportedArchiveAudio(x.Name, x.Format))
                                .OrderBy(x => ArchiveAudioPriority(x.Name, x.Format))
                                .FirstOrDefault();
                            if (file == null) continue;
                            string safeName = file.Name.Replace("\\", "/");
                            if (safeName.StartsWith("/", StringComparison.Ordinal) ||
                                safeName.Split('/').Any(part => part == ".." || part == ".")) continue;
                            string encodedName = string.Join("/", safeName.Split('/').Select(Uri.EscapeDataString));
                            string mediaUrl = "https://archive.org/download/" + Uri.EscapeDataString(item.Identifier) + "/" + encodedName;
                            string title = metadata.Metadata.Title ?? item.Title;
                            string creator = metadata.Metadata.Creator ?? item.Creator;
                            tracks.Add(new Track
                            {
                                Id = "ia_" + item.Identifier + "_" + file.Name.GetHashCode().ToString("x8"),
                                Title = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(file.Name) : title,
                                Artist = string.IsNullOrWhiteSpace(creator) ? "Internet Archive contributor" : creator,
                                Album = "Internet Archive • " + (metadata.Metadata.LicenseUrl ?? "Public-domain / CC rights"),
                                DurationSeconds = 0,
                                SourceUrl = mediaUrl,
                                SourceProvider = "Internet Archive",
                                ArtworkUrl = "https://archive.org/services/img/" + Uri.EscapeDataString(item.Identifier),
                                IsOnline = true
                            });
                        }
                    }
                    catch { }
                }
            }
            return tracks;
        }

        private static bool HasPermissiveAudioRights(string licenseUrl, string rights)
        {
            string license = (licenseUrl ?? string.Empty).ToLowerInvariant();
            string statement = (rights ?? string.Empty).ToLowerInvariant();
            return statement.Contains("public domain") || license.Contains("creativecommons.org/publicdomain/zero/") ||
                license.Contains("creativecommons.org/publicdomain/mark/") ||
                license.Contains("creativecommons.org/licenses/by/") ||
                license.Contains("creativecommons.org/licenses/by-sa/") ||
                license.Contains("creativecommons.org/licenses/by-nd/");
        }

        private static bool IsSupportedArchiveAudio(string name, string format)
        {
            string ext = Path.GetExtension(name ?? string.Empty).ToLowerInvariant();
            return new[] { ".mp3", ".flac", ".ogg", ".oga", ".opus", ".wav", ".m4a", ".aac" }.Contains(ext);
        }

        private static int ArchiveAudioPriority(string name, string format)
        {
            string ext = Path.GetExtension(name ?? string.Empty).ToLowerInvariant();
            if (ext == ".mp3") return 0;
            if (ext == ".m4a" || ext == ".aac") return 1;
            if (ext == ".ogg" || ext == ".oga" || ext == ".opus") return 2;
            if (ext == ".flac") return 3;
            return 4;
        }

        [DataContract]
        private sealed class ArchiveSearchResponse
        {
            [DataMember(Name = "response")] public ArchiveSearchEnvelope Response { get; set; }
        }
        [DataContract]
        private sealed class ArchiveSearchEnvelope
        {
            [DataMember(Name = "docs")] public List<ArchiveSearchItem> Docs { get; set; }
        }
        [DataContract]
        private sealed class ArchiveSearchItem
        {
            [DataMember(Name = "identifier")] public string Identifier { get; set; }
            [DataMember(Name = "title")] public string Title { get; set; }
            [DataMember(Name = "creator")] public string Creator { get; set; }
        }
        [DataContract]
        private sealed class ArchiveMetadataResponse
        {
            [DataMember(Name = "metadata")] public ArchiveMetadata Metadata { get; set; }
            [DataMember(Name = "files")] public List<ArchiveFile> Files { get; set; }
        }
        [DataContract]
        private sealed class ArchiveMetadata
        {
            [DataMember(Name = "title")] public string Title { get; set; }
            [DataMember(Name = "creator")] public string Creator { get; set; }
            [DataMember(Name = "licenseurl")] public string LicenseUrl { get; set; }
            [DataMember(Name = "rights")] public string Rights { get; set; }
        }
        [DataContract]
        private sealed class ArchiveFile
        {
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "format")] public string Format { get; set; }
            [DataMember(Name = "private")] public string Private { get; set; }
        }


        private static List<Track> SearchJamendo(string query)
        {
            var tracks = new List<Track>();
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string clientIdPath = Path.Combine(appData, "Vesper", "jamendo-client-id.txt");
            if (!File.Exists(clientIdPath)) return tracks;
            string clientId = File.ReadAllText(clientIdPath).Trim();
            if (clientId.Length < 4 || clientId.Length > 128) return tracks;

            string url = "https://api.jamendo.com/v3.0/tracks/?client_id=" + Uri.EscapeDataString(clientId) +
                "&format=json&limit=30&search=" + Uri.EscapeDataString(query) +
                "&include=licenses&audioformat=mp32&imagesize=300";
            var request = CreateFastRequest(url, 6500);
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            {
                var serializer = new DataContractJsonSerializer(typeof(JamendoSearchResponse));
                var parsed = serializer.ReadObject(stream) as JamendoSearchResponse;
                foreach (var item in parsed == null || parsed.Results == null
                    ? new List<JamendoTrackItem>() : parsed.Results)
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.Name) ||
                        string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Audio)) continue;
                    Uri audioUri;
                    if (!Uri.TryCreate(item.Audio, UriKind.Absolute, out audioUri) ||
                        audioUri.Scheme != Uri.UriSchemeHttps) continue;
                    if (!IsJamendoCreativeCommonsLicense(item.LicenseUrl)) continue;
                    tracks.Add(new Track
                    {
                        Id = "jam_" + item.Id,
                        Title = item.Name,
                        Artist = string.IsNullOrWhiteSpace(item.ArtistName) ? "Jamendo artist" : item.ArtistName,
                        Album = string.IsNullOrWhiteSpace(item.AlbumName) ? "Jamendo" : item.AlbumName,
                        DurationSeconds = Math.Max(0, item.Duration),
                        SourceUrl = audioUri.AbsoluteUri,
                        IsDirectStream = true,
                        SourceProvider = "Jamendo • Creative Commons",
                        LicenseUrl = item.LicenseUrl,
                        AttributionUrl = "https://www.jamendo.com/track/" + Uri.EscapeDataString(item.Id),
                        ArtworkUrl = item.AlbumImage ?? item.Image,
                        IsOnline = true
                    });
                }
            }
            return tracks;
        }

        private static bool IsJamendoCreativeCommonsLicense(string licenseUrl)
        {
            Uri uri;
            if (!Uri.TryCreate(licenseUrl, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                !(string.Equals(uri.Host, "creativecommons.org", StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(uri.Host, "www.creativecommons.org", StringComparison.OrdinalIgnoreCase)))
                return false;

            string path = (uri.AbsolutePath ?? string.Empty).TrimEnd('/').ToLowerInvariant();
            if (path == "/publicdomain/zero/1.0" || path == "/publicdomain/mark/1.0") return true;
            return Regex.IsMatch(path,
                @"^/licenses/(by|by-sa|by-nd|by-nc|by-nc-sa|by-nc-nd)/[0-9]+\.[0-9]+$",
                RegexOptions.CultureInvariant);
        }

        [DataContract]
        private sealed class JamendoSearchResponse
        {
            [DataMember(Name = "results")] public List<JamendoTrackItem> Results { get; set; }
        }
        [DataContract]
        private sealed class JamendoTrackItem
        {
            [DataMember(Name = "id")] public string Id { get; set; }
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "artist_name")] public string ArtistName { get; set; }
            [DataMember(Name = "album_name")] public string AlbumName { get; set; }
            [DataMember(Name = "duration")] public int Duration { get; set; }
            [DataMember(Name = "audio")] public string Audio { get; set; }
            [DataMember(Name = "audiodownload")] public string AudioDownload { get; set; }
            [DataMember(Name = "audiodownload_allowed")] public bool DownloadAllowed { get; set; }
            [DataMember(Name = "album_image")] public string AlbumImage { get; set; }
            [DataMember(Name = "image")] public string Image { get; set; }
            [DataMember(Name = "license_ccurl")] public string LicenseUrl { get; set; }
        }

        private static List<Track> SearchDeezer(string query)
        {
            var tracks = new List<Track>();
            string url = string.Format("https://api.deezer.com/search?q={0}&limit=50", Uri.EscapeDataString(query));
            var req = CreateFastRequest(url, 4500);
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var stream = resp.GetResponseStream())
            {
                var ser = new DataContractJsonSerializer(typeof(DeezerSearchResponse));
                var parsed = ser.ReadObject(stream) as DeezerSearchResponse;
                if (parsed != null && parsed.Data != null)
                {
                    foreach (var item in parsed.Data)
                    {
                        // Deezer is preview-only here. Do not surface catalog-only entries
                        // as playable tracks when the provider omits its preview URL.
                        Uri previewUri;
                        if (string.IsNullOrWhiteSpace(item.Title) || item.Duration <= 0 ||
                            !Uri.TryCreate(item.Preview, UriKind.Absolute, out previewUri) ||
                            (previewUri.Scheme != Uri.UriSchemeHttp && previewUri.Scheme != Uri.UriSchemeHttps))
                            continue;

                        string artist = item.Artist != null && !string.IsNullOrEmpty(item.Artist.Name) ? item.Artist.Name : "Artist";
                        string art = item.Album != null ? (item.Album.CoverXl ?? item.Album.CoverBig ?? "") : "";
                        tracks.Add(new Track
                        {
                            Id = "dz_" + item.Id,
                            Title = item.Title,
                            Artist = artist,
                            Album = item.Album != null && !string.IsNullOrEmpty(item.Album.Title) ? item.Album.Title : "Wicked Music",
                            DurationSeconds = Math.Min(30, item.Duration),
                            PreviewUrl = previewUri.AbsoluteUri,
                            SourceProvider = "Deezer",
                            PlayCount = item.Rank > 0 ? item.Rank * 100 : 10000,
                            ArtworkUrl = art,
                            IsOnline = true
                        });
                    }
                }
            }
            return tracks;
        }

        private static List<Track> SearchItunes(string query)
        {
            var tracks = new List<Track>();
            string url = string.Format("https://itunes.apple.com/search?term={0}&media=music&entity=song&limit=50", Uri.EscapeDataString(query));
            var req = CreateFastRequest(url, 4500);
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var stream = resp.GetResponseStream())
            {
                var ser = new DataContractJsonSerializer(typeof(ItunesSearchResponse));
                var parsed = ser.ReadObject(stream) as ItunesSearchResponse;
                if (parsed != null && parsed.Results != null)
                {
                    int rankIdx = 0;
                    foreach (var item in parsed.Results)
                    {
                        if (string.IsNullOrEmpty(item.TrackName) || item.TrackTimeMillis <= 0) continue;
                        string art = !string.IsNullOrEmpty(item.ArtworkUrl100) ? item.ArtworkUrl100.Replace("100x100bb", "600x600bb") : "";
                        tracks.Add(new Track
                        {
                            Id = "it_" + item.TrackId,
                            Title = item.TrackName,
                            Artist = item.ArtistName ?? "Artist",
                            Album = item.CollectionName ?? "Wicked Music",
                            DurationSeconds = !string.IsNullOrEmpty(item.PreviewUrl) ? Math.Min(30, Math.Max(1, item.TrackTimeMillis / 1000)) : Math.Max(1, item.TrackTimeMillis / 1000),
                            PreviewUrl = item.PreviewUrl,
                            SourceProvider = "Apple Music",
                            PlayCount = Math.Max(50000, (55 - rankIdx) * 150000L),
                            ArtworkUrl = art,
                            IsOnline = true
                        });
                        rankIdx++;
                    }
                }
            }
            return tracks;
        }

        private static List<Track> SearchInvidious(string query)
        {
            var tracks = new List<Track>();
            string url = string.Format("https://inv.nadeko.net/api/v1/search?q={0}&type=video", Uri.EscapeDataString(query));
            var req = CreateFastRequest(url, 4500);
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var stream = resp.GetResponseStream())
            {
                var ser = new DataContractJsonSerializer(typeof(List<InvidiousItem>));
                var parsed = ser.ReadObject(stream) as List<InvidiousItem>;
                if (parsed != null)
                {
                    foreach (var item in parsed)
                    {
                        if (string.IsNullOrEmpty(item.VideoId) || string.IsNullOrEmpty(item.Title)) continue;
                        if (item.LengthSeconds <= 0 || item.LengthSeconds > 14400) continue;
                        tracks.Add(new Track
                        {
                            Id = "yt_" + item.VideoId,
                            YouTubeId = item.VideoId,
                            Title = item.Title,
                            Artist = string.IsNullOrEmpty(item.Author) ? "Artist" : item.Author.Replace(" - Topic", "").Trim(),
                            Album = "YouTube Music",
                            DurationSeconds = item.LengthSeconds,
                            PlayCount = item.ViewCount,
                            ArtworkUrl = string.Format("https://i.ytimg.com/vi/{0}/hqdefault.jpg", item.VideoId),
                            IsOnline = true
                        });
                    }
                }
            }
            return tracks;
        }

        private static List<Track> SearchYouTubeMusic(string query)
        {
            return SearchPiped(query, "music_songs", "YouTube Music");
        }

        private static List<Track> SearchPiped(string query, string filter, string sourceLabel)
        {
            var tracks = new List<Track>();
            string url = string.Format("https://api.piped.private.coffee/search?q={0}&filter={1}", Uri.EscapeDataString(query), Uri.EscapeDataString(filter));

            var req = CreateFastRequest(url, 7000);

            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var stream = resp.GetResponseStream())
            {
                var ser = new DataContractJsonSerializer(typeof(PipedSearchResponse));
                var parsed = ser.ReadObject(stream) as PipedSearchResponse;
                if (parsed != null && parsed.Items != null)
                {
                    foreach (var item in parsed.Items)
                    {
                        if (string.IsNullOrEmpty(item.Url) || string.IsNullOrEmpty(item.Title)) continue;
                        if (!item.Url.Contains("/watch?v=")) continue;
                        if (item.Duration <= 0 || item.Duration > 14400) continue;

                        string vid = item.Url.Replace("/watch?v=", "").Trim();
                        int amp = vid.IndexOf('&');
                        if (amp > 0) vid = vid.Substring(0, amp);
                        if (string.IsNullOrEmpty(vid)) continue;

                        string artist = string.IsNullOrEmpty(item.UploaderName) ? sourceLabel : item.UploaderName.Replace(" - Topic", "").Trim();
                        string thumb = string.Format("https://i.ytimg.com/vi/{0}/hqdefault.jpg", vid);

                        tracks.Add(new Track
                        {
                            Id = "yt_" + vid,
                            YouTubeId = vid,
                            Title = item.Title,
                            Artist = artist,
                            Album = sourceLabel,
                            DurationSeconds = item.Duration,
                            PlayCount = item.Views,
                            ArtworkUrl = thumb,
                            IsOnline = true
                        });
                    }
                }
            }
            return tracks;
        }


        private static Track ResolveDirectMediaUrl(Uri uri)
        {
            string ytDlp = StreamCache.ResolveYtDlp();
            if (string.IsNullOrEmpty(ytDlp))
                throw new InvalidOperationException("Install yt-dlp to resolve supported music links.");
            string safeUrl = uri.AbsoluteUri.Replace("\"", "");
            var psi = new ProcessStartInfo
            {
                FileName = ytDlp,
                Arguments = string.Format("--no-config --quiet --no-warnings --no-playlist --skip-download --dump-single-json \"{0}\"", safeUrl),
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using (var proc = Process.Start(psi))
            {
                string json = proc.StandardOutput.ReadToEnd();
                if (!proc.WaitForExit(15000))
                {
                    try { proc.Kill(); } catch { }
                    throw new TimeoutException("The media link lookup timed out.");
                }
                if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(json)) return null;
                using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    var serializer = new DataContractJsonSerializer(typeof(YtDlpEntry));
                    var entry = serializer.ReadObject(ms) as YtDlpEntry;
                    if (entry == null || string.IsNullOrWhiteSpace(entry.Title)) return null;
                    return new Track
                    {
                        Id = "ext_" + Guid.NewGuid().ToString("N"),
                        Title = entry.Title,
                        Artist = !string.IsNullOrWhiteSpace(entry.Uploader) ? entry.Uploader : (!string.IsNullOrWhiteSpace(entry.Channel) ? entry.Channel : "External source"),
                        Album = !string.IsNullOrWhiteSpace(entry.ExtractorKey) ? entry.ExtractorKey : "External source",
                        SourceUrl = uri.AbsoluteUri,
                        SourceProvider = !string.IsNullOrWhiteSpace(entry.ExtractorKey) ? entry.ExtractorKey : "yt-dlp link",
                        DurationSeconds = Math.Max(0, (int)Math.Round(entry.Duration)),
                        PlayCount = entry.ViewCount,
                        ArtworkUrl = entry.Thumbnail,
                        IsOnline = true
                    };
                }
            }
        }

        public static List<Track> SearchViaYtDlp(string query)
        {
            return SearchViaYtDlp(query, "ytsearch45:", "YouTube Audio", "yt_");
        }

        private static List<Track> SearchViaYtDlp(string query, string searchPrefix, string sourceName, string idPrefix)
        {
            var tracks = new List<Track>();
            string ytDlp = StreamCache.ResolveYtDlp();
            if (string.IsNullOrEmpty(ytDlp)) return tracks;

            string safeQuery = (query ?? string.Empty).Replace("\"", " ").Trim();
            var psi = new ProcessStartInfo
            {
                FileName = ytDlp,
                Arguments = string.Format("--no-warnings --flat-playlist --dump-single-json \"{0}{1}\"", searchPrefix, safeQuery),
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8
            };

            using (var proc = Process.Start(psi))
            {
                string json = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(12000);
                if (string.IsNullOrWhiteSpace(json)) return tracks;

                using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    var ser = new DataContractJsonSerializer(typeof(YtDlpSearchResponse));
                    var parsed = ser.ReadObject(ms) as YtDlpSearchResponse;
                    if (parsed != null && parsed.Entries != null)
                    {
                        foreach (var e in parsed.Entries)
                        {
                            if (string.IsNullOrEmpty(e.Id) || string.IsNullOrEmpty(e.Title)) continue;
                            int dur = (int)Math.Round(e.Duration);
                            if (dur <= 0 || dur > 14400) continue;
                            string pageUrl = !string.IsNullOrWhiteSpace(e.WebpageUrl) ? e.WebpageUrl : e.Url;
                            Uri parsedUri;
                            if (!Uri.TryCreate(pageUrl, UriKind.Absolute, out parsedUri) ||
                                (parsedUri.Scheme != Uri.UriSchemeHttp && parsedUri.Scheme != Uri.UriSchemeHttps)) continue;

                            string artist = !string.IsNullOrEmpty(e.Uploader) ? e.Uploader : (!string.IsNullOrEmpty(e.Channel) ? e.Channel : sourceName);
                            bool youtube = string.Equals(sourceName, "YouTube Audio", StringComparison.OrdinalIgnoreCase);
                            tracks.Add(new Track
                            {
                                Id = idPrefix + e.Id,
                                YouTubeId = youtube ? e.Id : null,
                                SourceUrl = youtube ? null : parsedUri.AbsoluteUri,
                                SourceProvider = sourceName,
                                Title = e.Title,
                                Artist = artist.Replace(" - Topic", "").Trim(),
                                Album = sourceName,
                                DurationSeconds = dur,
                                PlayCount = e.ViewCount,
                                ArtworkUrl = !string.IsNullOrEmpty(e.Thumbnail) ? e.Thumbnail : (youtube ? string.Format("https://i.ytimg.com/vi/{0}/hqdefault.jpg", e.Id) : null),
                                IsOnline = true
                            });
                        }
                    }
                }
            }
            return tracks;
        }

        private static List<Track> FetchAudiusUrl(string url)
        {
            var req = CreateFastRequest(url, 7000);

            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var stream = resp.GetResponseStream())
            {
                var ser = new DataContractJsonSerializer(typeof(AudiusSearchResponse));
                var parsed = ser.ReadObject(stream) as AudiusSearchResponse;
                var tracks = new List<Track>();
                if (parsed != null && parsed.Data != null)
                {
                    foreach (var item in parsed.Data)
                    {
                        if (!item.IsStreamable || string.IsNullOrEmpty(item.Id) || string.IsNullOrEmpty(item.Title)) continue;
                        if (item.Duration <= 0 || item.Duration > 14400) continue;
                        string art = item.Artwork != null
                            ? (!string.IsNullOrEmpty(item.Artwork.Size480) ? item.Artwork.Size480
                                : (!string.IsNullOrEmpty(item.Artwork.Size1000) ? item.Artwork.Size1000 : item.Artwork.Size150))
                            : null;
                        tracks.Add(new Track
                        {
                            Id = "au_" + item.Id,
                            Title = item.Title,
                            Artist = (item.User != null && !string.IsNullOrEmpty(item.User.Name)) ? item.User.Name : "Independent",
                            Album = string.IsNullOrEmpty(item.Genre) ? "Audius" : item.Genre,
                            DurationSeconds = item.Duration,
                            PlayCount = item.PlayCount,
                            // Audius exposes a full-track stream endpoint, not a short preview.
                            // Keep it on the direct-stream path to avoid preview/cache semantics.
                            SourceUrl = string.Format("https://api.audius.co/v1/tracks/{0}/stream?app_name=WickedMusic", Uri.EscapeDataString(item.Id)),
                            SourceProvider = "Audius",
                            IsDirectStream = true,
                            ArtworkUrl = art,
                            IsOnline = true
                        });
                    }
                }
                return tracks;
            }
        }

        private static string NormalizeSearchText(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            var sb = new StringBuilder(input.Length);
            bool prevSpace = true;
            foreach (char raw in input.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(raw))
                {
                    sb.Append(raw);
                    prevSpace = false;
                }
                else if (!prevSpace)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }
            }
            return sb.ToString().Trim();
        }

        private static string[] TokenizeSearchQuery(string query)
        {
            string norm = NormalizeSearchText(query);
            if (string.IsNullOrEmpty(norm)) return new string[0];
            return norm.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }

        public static int ScoreTrackMatch(Track track, string query)
        {
            if (track == null || string.IsNullOrWhiteSpace(query)) return 0;
            string qNorm = NormalizeSearchText(query);
            string[] rawTokens = TokenizeSearchQuery(query);
            if (rawTokens.Length == 0) return 0;
            string[] tokens = rawTokens.Where(t => t.Length > 1 && t != "the" && t != "and" && t != "for" && t != "of" && t != "feat" && t != "ft").ToArray();
            if (tokens.Length == 0) tokens = rawTokens;

            string titleNorm = NormalizeSearchText(track.Title);
            string artistNorm = NormalizeSearchText(track.Artist);
            string extraNorm = (!track.IsOnline || (track.Id != null && track.Id.StartsWith("au_")))
                ? NormalizeSearchText(track.Album)
                : string.Empty;
            string combined = (titleNorm + " " + artistNorm + " " + extraNorm).Trim();

            int titleHits = 0;
            int artistHits = 0;
            int combinedHits = 0;
            foreach (string tok in tokens)
            {
                bool inTitle = titleNorm.Contains(tok);
                bool inArtist = artistNorm.Contains(tok);
                bool inExtra = !string.IsNullOrEmpty(extraNorm) && extraNorm.Contains(tok);
                if (inTitle) titleHits++;
                if (inArtist) artistHits++;
                if (inTitle || inArtist || inExtra) combinedHits++;
            }

            if (combinedHits == 0) return 0;

            // Keep every item where all query words match (across title, artist, or split),
            // or for 3+ word queries accept majority match with at least 1 strong title/artist hit
            int minCombinedRequired = tokens.Length <= 2 ? tokens.Length : (tokens.Length + 1) / 2;
            if (combinedHits < minCombinedRequired && !titleNorm.Contains(qNorm) && !artistNorm.Contains(qNorm))
            {
                return 0;
            }
            if (tokens.Length >= 3 && titleHits == 0 && artistHits < tokens.Length) return 0;

            int score = 0;
            if (titleNorm == qNorm || artistNorm == qNorm) score += 900;
            else if (titleHits == tokens.Length) score += 680;
            else if (combinedHits == tokens.Length) score += 620;
            else if (titleNorm.Contains(qNorm) || artistNorm.Contains(qNorm)) score += 540;
            else if (combined.Contains(qNorm)) score += 430;

            if (titleNorm.StartsWith(tokens[0])) score += 85;
            score += titleHits * 95 + artistHits * 80;

            // Prioritize official / music-catalog sources and crisp song lengths
            if (track.Album == "YouTube Music" || !track.IsOnline || (track.Id != null && track.Id.StartsWith("au_"))) score += 220;
            if (artistNorm.Contains("vevo") || artistNorm.Contains("official") || titleNorm.Contains("official")) score += 110;
            if (track.DurationSeconds >= 60 && track.DurationSeconds <= 600) score += 150;
            else if (track.DurationSeconds > 1200) score -= 220;

            // Penalize derivative/unofficial uploads unless the user explicitly searched for those terms
            string[] noiseTerms = { "type beat", "karaoke", "nightcore", "8d audio", "reaction", "tutorial", "cover", "slowed", "reverb", "sped up", "instrumental", "mashup" };
            foreach (string noise in noiseTerms)
            {
                if (titleNorm.Contains(noise) && !qNorm.Contains(noise))
                {
                    score -= 260;
                    break;
                }
            }

            // Strongly weight real popularity (views / play count) so hits rank above obscure uploads
            if (track.PlayCount > 0)
            {
                double logPlays = Math.Log10(track.PlayCount + 1);
                score += Math.Min(440, (int)(logPlays * 52.0));
            }
            return Math.Max(1, score);
        }

        public static List<Track> FilterAndRankByQuery(IEnumerable<Track> source, string query)
        {
            var dedup = new Dictionary<string, Tuple<Track, int>>();
            if (source == null) return new List<Track>();

            foreach (var t in source)
            {
                if (t == null || string.IsNullOrEmpty(t.Id)) continue;
                int score = ScoreTrackMatch(t, query);
                if (score <= 0) continue;

                Tuple<Track, int> existing;
                if (!dedup.TryGetValue(t.Id, out existing)
                    || score > existing.Item2
                    || (score == existing.Item2 && t.Album == "YouTube Music" && existing.Item1.Album != "YouTube Music"))
                {
                    dedup[t.Id] = Tuple.Create(t, score);
                }
            }

            return dedup.Values
                .OrderByDescending(p => p.Item2)
                .ThenByDescending(p => p.Item1.PlayCount)
                .Select(p => p.Item1)
                .ToList();
        }

        private static readonly HashSet<string> SuggestionStopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "the", "and", "for", "with", "from", "this", "that", "your", "you", "official",
            "audio", "video", "lyrics", "lyric", "music", "version", "edit", "feat", "ft",
            "hd", "4k", "full", "song", "track", "mix", "slowed", "reverb", "youtube", "audius"
        };

        public static List<Track> BuildSuggestedTracks(IEnumerable<Track> recentHistory, IEnumerable<Track> candidatePool, int limit = 6)
        {
            var recent3 = (recentHistory ?? Enumerable.Empty<Track>()).Where(t => t != null).Take(3).ToList();
            var pool = (candidatePool ?? Enumerable.Empty<Track>()).Where(t => t != null && !string.IsNullOrEmpty(t.Id)).ToList();
            if (recent3.Count == 0 || pool.Count == 0)
            {
                return pool.GroupBy(t => t.Id).Select(g => g.First()).Take(limit).ToList();
            }

            var recentIds = new HashSet<string>(recent3.Select(r => r.Id), StringComparer.OrdinalIgnoreCase);
            var artistTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var categoryTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var titleTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var r in recent3)
            {
                foreach (string tok in TokenizeSearchQuery(r.Artist))
                {
                    if (tok.Length >= 2) artistTokens.Add(tok);
                }
                string alb = NormalizeSearchText(r.Album);
                if (!string.IsNullOrEmpty(alb) && alb != "youtube music" && alb != "youtube audio" && alb != "vesper")
                {
                    foreach (string tok in alb.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (tok.Length >= 3) categoryTokens.Add(tok);
                    }
                }
                foreach (string tok in TokenizeSearchQuery(r.Title))
                {
                    if (tok.Length >= 3 && !SuggestionStopWords.Contains(tok))
                        titleTokens.Add(tok);
                }
                string catGuess = InferCategoryToken(r.Title + " " + r.Album);
                if (!string.IsNullOrEmpty(catGuess)) categoryTokens.Add(catGuess);
            }

            var scored = new Dictionary<string, Tuple<Track, int>>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in pool)
            {
                if (recentIds.Contains(item.Id)) continue;
                int s = 1;
                string tNorm = NormalizeSearchText(item.Title);
                string aNorm = NormalizeSearchText(item.Artist);
                string cNorm = NormalizeSearchText(item.Album) + " " + InferCategoryToken(item.Title + " " + item.Album);

                foreach (string at in artistTokens)
                {
                    if (aNorm.Contains(at)) s += 95;
                    else if (tNorm.Contains(at)) s += 35;
                }
                foreach (string ct in categoryTokens)
                {
                    if (cNorm.Contains(ct) || tNorm.Contains(ct)) s += 65;
                }
                foreach (string tt in titleTokens)
                {
                    if (tNorm.Contains(tt)) s += 55;
                    else if (aNorm.Contains(tt)) s += 25;
                }

                if (item.DurationSeconds >= 45 && item.DurationSeconds <= 720) s += 20;
                if (item.PlayCount > 0) s += Math.Min(18, (int)(Math.Log10(item.PlayCount + 1) * 3.0));

                Tuple<Track, int> cur;
                if (!scored.TryGetValue(item.Id, out cur) || s > cur.Item2)
                {
                    scored[item.Id] = Tuple.Create(item, s);
                }
            }

            return scored.Values
                .OrderByDescending(x => x.Item2)
                .ThenByDescending(x => x.Item1.PlayCount)
                .Take(limit)
                .Select(x => x.Item1)
                .ToList();
        }

        public static void FetchSuggestionsFromRecentAsync(IEnumerable<Track> recentHistory, Action<List<Track>> onReady)
        {
            var recent3 = (recentHistory ?? Enumerable.Empty<Track>()).Where(t => t != null).Take(3).ToList();
            if (recent3.Count == 0) { onReady(new List<Track>()); return; }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var queries = new List<string>();
                    foreach (var r in recent3)
                    {
                        string cleanA = (r.Artist ?? string.Empty).Replace(" - Topic", "").Trim();
                        string titlePart = string.Join(" ", TokenizeSearchQuery(r.Title).Where(w => w.Length >= 3 && !SuggestionStopWords.Contains(w)).Take(2));
                        string cat = InferCategoryToken(r.Title + " " + r.Album);
                        string q = !string.IsNullOrEmpty(cleanA) && !string.Equals(cleanA, "YouTube Music", StringComparison.OrdinalIgnoreCase) && !string.Equals(cleanA, "YouTube Audio", StringComparison.OrdinalIgnoreCase)
                            ? (cleanA + " " + (!string.IsNullOrEmpty(cat) ? cat : titlePart)).Trim()
                            : (titlePart + " " + cat).Trim();
                        if (!string.IsNullOrEmpty(q) && !queries.Contains(q)) queries.Add(q);
                    }
                    if (queries.Count == 0) { onReady(new List<Track>()); return; }

                    var pool = new List<Track>();
                    object lk = new object();
                    int n = Math.Min(2, queries.Count);
                    var ev = new CountdownEvent(n);
                    for (int i = 0; i < n; i++)
                    {
                        string qItem = queries[i];
                        ThreadPool.QueueUserWorkItem(__ =>
                        {
                            try
                            {
                                SearchAsync(qItem, (hits, err) =>
                                {
                                    if (hits != null) { lock (lk) pool.AddRange(hits); }
                                    SafeSignal(ev);
                                });
                            }
                            catch { SafeSignal(ev); }
                        });
                    }
                    ev.Wait(8500);
                    onReady(BuildSuggestedTracks(recent3, pool, 12));
                }
                catch { onReady(new List<Track>()); }
            });
        }

        private static string InferCategoryToken(string text)
        {
            string l = (text ?? string.Empty).ToLowerInvariant();
            if (l.Contains("phonk")) return "phonk";
            if (l.Contains("synth") || l.Contains("retrowave")) return "synthwave";
            if (l.Contains("lofi") || l.Contains("lo-fi")) return "lofi";
            if (l.Contains("house")) return "house";
            if (l.Contains("techno") || l.Contains("edm") || l.Contains("electronic")) return "electronic";
            if (l.Contains("hip-hop") || l.Contains("rap") || l.Contains("trap")) return "hip hop";
            if (l.Contains("rock") || l.Contains("metal")) return "rock";
            if (l.Contains("r&b") || l.Contains("soul")) return "rnb";
            if (l.Contains("ambient") || l.Contains("chill")) return "ambient";
            if (l.Contains("jazz")) return "jazz";
            if (l.Contains("pop")) return "pop";
            return string.Empty;
        }

        public static void TrimArtworkCache(int keepCount)
        {
            lock (ArtCache)
            {
                while (ArtCacheOrder.Count > keepCount)
                {
                    string oldest = ArtCacheOrder.Dequeue();
                    ArtCache.Remove(oldest);
                }
            }
            int keepHd = Math.Min(6, Math.Max(2, keepCount / 4));
            lock (HdArtCache)
            {
                while (HdArtCacheOrder.Count > keepHd)
                {
                    string oldest = HdArtCacheOrder.Dequeue();
                    HdArtCache.Remove(oldest);
                }
            }
            if (keepCount <= 8)
            {
                lock (SearchQueryCache)
                {
                    SearchQueryCache.Clear();
                    SearchQueryCacheOrder.Clear();
                }
            }
        }


        public static void ResolveArtworkForTrackAsync(Track track, Action<string> onComplete)
        {
            if (track == null || onComplete == null || string.IsNullOrWhiteSpace(track.Title)) return;
            if (!string.IsNullOrWhiteSpace(track.ArtworkUrl))
            {
                onComplete(track.ArtworkUrl);
                return;
            }

            string title = track.Title.Trim();
            string artist = (track.Artist ?? string.Empty).Trim();
            string key = (title + "|" + artist).ToLowerInvariant();
            bool startLookup = false;
            lock (ArtworkLookupGate)
            {
                string cached;
                if (ArtworkLookupCache.TryGetValue(key, out cached))
                {
                    if (!string.IsNullOrWhiteSpace(cached)) onComplete(cached);
                    return;
                }
                List<Action<string>> callbacks;
                if (!PendingArtworkLookups.TryGetValue(key, out callbacks))
                {
                    callbacks = new List<Action<string>>();
                    PendingArtworkLookups[key] = callbacks;
                    startLookup = true;
                }
                callbacks.Add(onComplete);
            }
            if (!startLookup) return;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string artwork = null;
                try
                {
                    if (!ArtworkLookupThrottle.Wait(5000))
                        throw new TimeoutException("Artwork lookup queue is busy.");
                    List<Track> candidates;
                    try { candidates = SearchDeezer(title + " " + artist); }
                    finally { ArtworkLookupThrottle.Release(); }
                    string normalizedTitle = NormalizeArtworkMatch(title);
                    string normalizedArtist = NormalizeArtworkMatch(artist);
                    int bestScore = 0;
                    foreach (var candidate in candidates)
                    {
                        if (candidate == null || string.IsNullOrWhiteSpace(candidate.ArtworkUrl)) continue;
                        string candidateTitle = NormalizeArtworkMatch(candidate.Title);
                        string candidateArtist = NormalizeArtworkMatch(candidate.Artist);
                        bool artistMatch = string.IsNullOrEmpty(normalizedArtist) ||
                            candidateArtist == normalizedArtist ||
                            candidateArtist.Contains(normalizedArtist) ||
                            normalizedArtist.Contains(candidateArtist);
                        if (!artistMatch) continue;
                        int score = 0;
                        if (candidateTitle == normalizedTitle) score = 4;
                        else if (candidateTitle.Contains(normalizedTitle) || normalizedTitle.Contains(candidateTitle)) score = 2;
                        if (!string.IsNullOrEmpty(normalizedArtist)) score += 3;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            artwork = candidate.ArtworkUrl;
                        }
                    }
                    if (bestScore < (string.IsNullOrEmpty(normalizedArtist) ? 4 : 5)) artwork = null;
                }
                catch { }

                List<Action<string>> callbacks;
                lock (ArtworkLookupGate)
                {
                    ArtworkLookupCache[key] = artwork ?? string.Empty;
                    if (!PendingArtworkLookups.TryGetValue(key, out callbacks)) callbacks = new List<Action<string>>();
                    PendingArtworkLookups.Remove(key);
                }
                foreach (var callback in callbacks)
                {
                    try { callback(artwork); } catch { }
                }
            });
        }

        private static string NormalizeArtworkMatch(string value)
        {
            return new string((value ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        }

        public static ImageSource GetCachedArtwork(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            lock (ArtCache)
            {
                ImageSource img;
                if (ArtCache.TryGetValue(url, out img)) return img;
            }
            return null;
        }

        public static ImageSource GetCachedHdArtwork(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            lock (HdArtCache)
            {
                ImageSource img;
                if (HdArtCache.TryGetValue(url, out img)) return img;
            }
            return null;
        }

        public static void LoadArtworkForTarget(string url, Action<ImageSource> onReady)
        {
            if (string.IsNullOrEmpty(url)) return;
            lock (ArtCache)
            {
                ImageSource img;
                if (ArtCache.TryGetValue(url, out img))
                {
                    onReady(img);
                    return;
                }
            }

            bool shouldStart = false;
            lock (PendingCallbacks)
            {
                List<Action<ImageSource>> list;
                if (!PendingCallbacks.TryGetValue(url, out list))
                {
                    list = new List<Action<ImageSource>>();
                    PendingCallbacks[url] = list;
                    shouldStart = true;
                }
                list.Add(onReady);
            }

            if (!shouldStart) return;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string fetchUrl = url.Contains("150x150") ? url.Replace("150x150", "480x480") : url;
                ImageSource loaded = FetchDecodedCleanBitmap(fetchUrl, 144);
                if (loaded == null && fetchUrl != url) loaded = FetchDecodedCleanBitmap(url, 144);

                if (loaded != null)
                {
                    lock (ArtCache)
                    {
                        if (!ArtCache.ContainsKey(url))
                        {
                            ArtCacheOrder.Enqueue(url);
                            while (ArtCacheOrder.Count > 32)
                            {
                                string oldest = ArtCacheOrder.Dequeue();
                                ArtCache.Remove(oldest);
                            }
                        }
                        ArtCache[url] = loaded;
                    }
                }

                List<Action<ImageSource>> callbacks = null;
                lock (PendingCallbacks)
                {
                    if (PendingCallbacks.TryGetValue(url, out callbacks)) PendingCallbacks.Remove(url);
                }
                if (loaded != null && callbacks != null)
                {
                    foreach (var cb in callbacks) cb(loaded);
                }
            });
        }

        public static void LoadHdArtworkForTarget(string url, Action<ImageSource> onReady)
        {
            if (string.IsNullOrEmpty(url)) return;
            lock (HdArtCache)
            {
                ImageSource hd;
                if (HdArtCache.TryGetValue(url, out hd))
                {
                    onReady(hd);
                    return;
                }
            }

            bool shouldStart = false;
            lock (PendingHdCallbacks)
            {
                List<Action<ImageSource>> list;
                if (!PendingHdCallbacks.TryGetValue(url, out list))
                {
                    list = new List<Action<ImageSource>>();
                    PendingHdCallbacks[url] = list;
                    shouldStart = true;
                }
                list.Add(onReady);
            }

            if (!shouldStart) return;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                ImageSource loaded = null;
                foreach (string candidate in EnumerateHdCandidates(url))
                {
                    loaded = FetchDecodedCleanBitmap(candidate, 480);
                    if (loaded != null) break;
                }

                if (loaded != null)
                {
                    lock (HdArtCache)
                    {
                        if (!HdArtCache.ContainsKey(url))
                        {
                            HdArtCacheOrder.Enqueue(url);
                            while (HdArtCacheOrder.Count > 6)
                            {
                                string oldest = HdArtCacheOrder.Dequeue();
                                HdArtCache.Remove(oldest);
                            }
                        }
                        HdArtCache[url] = loaded;
                    }
                }

                List<Action<ImageSource>> callbacks = null;
                lock (PendingHdCallbacks)
                {
                    if (PendingHdCallbacks.TryGetValue(url, out callbacks)) PendingHdCallbacks.Remove(url);
                }
                if (loaded != null && callbacks != null)
                {
                    foreach (var cb in callbacks) cb(loaded);
                }
            });
        }

        private static List<string> EnumerateHdCandidates(string url)
        {
            var list = new List<string>();
            if (url.Contains("i.ytimg.com/vi/"))
            {
                string maxRes = url.Replace("/mqdefault.jpg", "/maxresdefault.jpg").Replace("/hqdefault.jpg", "/maxresdefault.jpg");
                string sdRes = url.Replace("/mqdefault.jpg", "/sddefault.jpg").Replace("/hqdefault.jpg", "/sddefault.jpg");
                string hqRes = url.Replace("/mqdefault.jpg", "/hqdefault.jpg");
                if (!list.Contains(maxRes)) list.Add(maxRes);
                if (!list.Contains(sdRes)) list.Add(sdRes);
                if (!list.Contains(hqRes)) list.Add(hqRes);
            }
            else if (url.Contains("150x150") || url.Contains("480x480"))
            {
                string u1000 = url.Replace("150x150", "1000x1000").Replace("480x480", "1000x1000");
                string u480 = url.Replace("150x150", "480x480");
                if (!list.Contains(u1000)) list.Add(u1000);
                if (!list.Contains(u480)) list.Add(u480);
            }
            if (!list.Contains(url)) list.Add(url);
            return list;
        }

        private static ImageSource FetchDecodedCleanBitmap(string fetchUrl, int targetDecodeWidth)
        {
            ArtFetchThrottle.Wait();
            try
            {
                var req = CreateFastRequest(fetchUrl, 6000);
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var stream = resp.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    ms.Position = 0;

                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.DecodePixelWidth = targetDecodeWidth;
                    bmp.StreamSource = ms;
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    bmp.Freeze();

                    // Ignore YouTube gray 120x90 placeholder thumbnail
                    if (bmp.PixelWidth <= 125 && bmp.PixelHeight <= 95) return null;

                    return TrimDarkMarginsIfLetterboxed(bmp);
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                ArtFetchThrottle.Release();
            }
        }

        public static BitmapSource TrimDarkMarginsIfLetterboxed(BitmapSource src)
        {
            if (src == null || src.PixelWidth < 32 || src.PixelHeight < 32) return src;
            // Square covers already lack horizontal/vertical letterbox strips
            if (Math.Abs(src.PixelWidth - src.PixelHeight) <= 4) return src;

            try
            {
                var bgra = src.Format == PixelFormats.Bgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth;
                int h = bgra.PixelHeight;
                int stride = w * 4;
                byte[] px = new byte[stride * h];
                bgra.CopyPixels(px, stride, 0);

                int maxTrimY = (int)(h * 0.24);
                int top = 0;
                while (top < maxTrimY && IsRowNearBlack(px, w, stride, top)) top++;

                int bottom = h - 1;
                while (bottom > h - 1 - maxTrimY && bottom > top + 32 && IsRowNearBlack(px, w, stride, bottom)) bottom--;

                int maxTrimX = (int)(w * 0.22);
                int left = 0;
                while (left < maxTrimX && IsColNearBlack(px, top, bottom, stride, left)) left++;

                int right = w - 1;
                while (right > w - 1 - maxTrimX && right > left + 32 && IsColNearBlack(px, top, bottom, stride, right)) right--;

                int cw = right - left + 1;
                int ch = bottom - top + 1;
                if ((top >= 3 || (h - 1 - bottom) >= 3 || left >= 3 || (w - 1 - right) >= 3) && cw >= 32 && ch >= 32)
                {
                    var cropped = new CroppedBitmap(bgra, new System.Windows.Int32Rect(left, top, cw, ch));
                    cropped.Freeze();
                    return cropped;
                }
            }
            catch { }
            return src;
        }

        private static bool IsRowNearBlack(byte[] px, int w, int stride, int y)
        {
            int rowOff = y * stride;
            int step = Math.Max(1, w / 24);
            int dark = 0;
            int samples = 0;
            for (int x = 0; x < w; x += step)
            {
                int i = rowOff + x * 4;
                if (px[i] < 16 && px[i + 1] < 16 && px[i + 2] < 16) dark++;
                samples++;
            }
            return samples > 0 && dark >= (int)(samples * 0.90);
        }

        private static bool IsColNearBlack(byte[] px, int top, int bottom, int stride, int x)
        {
            int step = Math.Max(1, (bottom - top + 1) / 24);
            int dark = 0;
            int samples = 0;
            for (int y = top; y <= bottom; y += step)
            {
                int i = y * stride + x * 4;
                if (px[i] < 16 && px[i + 1] < 16 && px[i + 2] < 16) dark++;
                samples++;
            }
            return samples > 0 && dark >= (int)(samples * 0.90);
        }
    }

    public static class LyricsService
    {
        private static readonly Dictionary<string, LyricsResult> Cache = new Dictionary<string, LyricsResult>();
        private static readonly Queue<string> CacheOrder = new Queue<string>();
        private const int MaxCachedLyrics = 500;
        private static readonly Regex LrcTimestampRegex = new Regex(@"\[(\d+):(\d+(?:\.\d+)?)\]", RegexOptions.Compiled);
        private static readonly Regex LrcWordTimestampRegex = new Regex(@"<(\d+):(\d+(?:\.\d+)?)>", RegexOptions.Compiled);

        public static void FetchLyricsAsync(Track track, Action<LyricsResult> onLoaded)
        {
            if (track == null) { onLoaded(null); return; }
            string key = (track.Artist ?? "") + "::" + (track.Title ?? "") + "::" +
                (string.IsNullOrWhiteSpace(track.FilePath) ? "" : track.FilePath);
            lock (Cache)
            {
                LyricsResult cached;
                if (Cache.TryGetValue(key, out cached))
                {
                    onLoaded(cached);
                    return;
                }
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                LyricsResult result = FetchLocalSidecar(track);
                if (result == null)
                    result = FetchByArtistAndTitle(track.Artist, track.Title);
                // Cache successful results only. A temporary network failure must not
                // make a track appear to have no lyrics for the rest of this session.
                if (result != null)
                {
                    lock (Cache)
                    {
                        if (!Cache.ContainsKey(key))
                        {
                            Cache[key] = result;
                            CacheOrder.Enqueue(key);
                        }
                        while (CacheOrder.Count > MaxCachedLyrics)
                        {
                            string expired = CacheOrder.Dequeue();
                            Cache.Remove(expired);
                        }
                    }
                }
                onLoaded(result);
            });
        }

        public static void SearchCustomLyricsAsync(string query, Action<LyricsResult> onLoaded)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                LyricsResult result = null;
                try
                {
                    string url = string.Format("https://lrclib.net/api/search?q={0}", Uri.EscapeDataString(query.Trim()));
                    var list = FetchSearchList(url);
                    if (list != null)
                    {
                        foreach (var item in list)
                        {
                            result = ParseLrcItem(item);
                            if (result != null) break;
                        }
                    }
                }
                catch { }
                onLoaded(result);
            });
        }

        private static LyricsResult FetchLocalSidecar(Track track)
        {
            if (track == null || string.IsNullOrWhiteSpace(track.FilePath)) return null;
            try
            {
                string audioPath = Path.GetFullPath(track.FilePath);
                string[] candidates =
                {
                    Path.ChangeExtension(audioPath, ".lrc"),
                    audioPath + ".lrc"
                };

                foreach (string lrcPath in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!File.Exists(lrcPath)) continue;
                    string text = File.ReadAllText(lrcPath);
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    var parsed = ParseLrcItem(new LrcLibItem { SyncedLyrics = text });
                    if (parsed != null && parsed.HasSynced)
                    {
                        parsed.Provider = "Local LRC";
                        return parsed;
                    }
                }
            }
            catch { }
            return null;
        }

        private static LyricsResult FetchByArtistAndTitle(string rawArtist, string rawTitle)
        {
            string title = CleanSongTitle(rawTitle);
            string artist = CleanArtist(rawArtist);

            int dash = title.IndexOf(" - ");
            if (dash > 1)
            {
                artist = title.Substring(0, dash).Trim();
                title = title.Substring(dash + 3).Trim();
            }

            try
            {
                string getUrl = string.Format(
                    "https://lrclib.net/api/get?artist_name={0}&track_name={1}",
                    Uri.EscapeDataString(artist),
                    Uri.EscapeDataString(title));
                var exact = FetchSingle(getUrl);
                if (exact != null) return exact;

                string searchUrl = string.Format(
                    "https://lrclib.net/api/search?q={0}",
                    Uri.EscapeDataString((artist + " " + title).Trim()));
                var list = FetchSearchList(searchUrl);
                if (list != null)
                {
                    string tLow = title.ToLowerInvariant();
                    string aLow = artist.ToLowerInvariant();
                    foreach (var item in list)
                    {
                        if (string.IsNullOrEmpty(item.TrackName) || string.IsNullOrEmpty(item.ArtistName)) continue;
                        string itT = item.TrackName.ToLowerInvariant();
                        string itA = item.ArtistName.ToLowerInvariant();
                        bool titleMatches = itT.Contains(tLow) || tLow.Contains(itT);
                        bool artistMatches = itA.Contains(aLow) || aLow.Contains(itA);
                        if (titleMatches && artistMatches)
                        {
                            var parsed = ParseLrcItem(item);
                            if (parsed != null) return parsed;
                        }
                    }
                }
            }
            catch { }

            // Keyless plain-lyrics fallback, matching Wicked Player's provider strategy.
            // LRCLIB remains first because it can return synchronized LRC.
            return FetchPlainLyricsFallback(artist, title);
        }

        private static LyricsResult FetchPlainLyricsFallback(string artist, string title)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(artist) || string.IsNullOrWhiteSpace(title)) return null;
                string url = string.Format("https://api.lyrics.ovh/v1/{0}/{1}",
                    Uri.EscapeDataString(artist), Uri.EscapeDataString(title));
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "WickedMusic/2.1";
                req.Timeout = 6000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var stream = resp.GetResponseStream())
                {
                    var ser = new DataContractJsonSerializer(typeof(LyricsOvhResponse));
                    var payload = ser.ReadObject(stream) as LyricsOvhResponse;
                    if (payload == null || string.IsNullOrWhiteSpace(payload.Lyrics)) return null;
                    return new LyricsResult { PlainText = payload.Lyrics.Trim(), HasSynced = false, Provider = "lyrics.ovh" };
                }
            }
            catch { return null; }
        }

        private static string CleanSongTitle(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            string cleaned = Regex.Replace(s, @"\s*[\(\[](?:official|lyric|audio|video|hd|4k|explicit|clean|feat\.|ft\.).*?[\)\]]", "", RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"\s*(?:feat\.|ft\.)\s+.*$", "", RegexOptions.IgnoreCase);
            return cleaned.Trim();
        }

        private static string CleanArtist(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace(" - Topic", "").Replace("VEVO", "").Trim();
        }

        private static LyricsResult FetchSingle(string url)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "WickedMusic/2.1";
                req.Timeout = 6000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var stream = resp.GetResponseStream())
                {
                    var ser = new DataContractJsonSerializer(typeof(LrcLibItem));
                    return ParseLrcItem(ser.ReadObject(stream) as LrcLibItem);
                }
            }
            catch { return null; }
        }

        private static List<LrcLibItem> FetchSearchList(string url)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "WickedMusic/2.1";
                req.Timeout = 6000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var stream = resp.GetResponseStream())
                {
                    var ser = new DataContractJsonSerializer(typeof(List<LrcLibItem>));
                    return ser.ReadObject(stream) as List<LrcLibItem>;
                }
            }
            catch { return null; }
        }

        private static LyricsResult ParseLrcItem(LrcLibItem item)
        {
            if (item == null) return null;
            if (string.IsNullOrWhiteSpace(item.SyncedLyrics) && string.IsNullOrWhiteSpace(item.PlainLyrics)) return null;

            var res = new LyricsResult { PlainText = item.PlainLyrics, Provider = "LRCLIB" };
            if (!string.IsNullOrWhiteSpace(item.SyncedLyrics))
            {
                foreach (string rawLine in item.SyncedLyrics.Split('\n'))
                {
                    string line = rawLine.Trim().TrimEnd('\r');
                    MatchCollection timestamps = LrcTimestampRegex.Matches(line);
                    if (timestamps.Count == 0) continue;
                    // LRC can assign multiple timestamps to the same lyric line.
                    string text = line.Substring(timestamps[timestamps.Count - 1].Index +
                        timestamps[timestamps.Count - 1].Length).Trim();
                    if (string.IsNullOrEmpty(text)) continue;

                    var wordMatches = LrcWordTimestampRegex.Matches(text);
                    var parsedWords = new List<LyricWord>();
                    if (wordMatches.Count > 0)
                    {
                        for (int w = 0; w < wordMatches.Count; w++)
                        {
                            Match wordStamp = wordMatches[w];
                            double wordMinutes = double.Parse(wordStamp.Groups[1].Value, CultureInfo.InvariantCulture);
                            double wordSeconds = double.Parse(wordStamp.Groups[2].Value, CultureInfo.InvariantCulture);
                            int segmentStart = wordStamp.Index + wordStamp.Length;
                            int segmentEnd = w + 1 < wordMatches.Count ? wordMatches[w + 1].Index : text.Length;
                            string segment = text.Substring(segmentStart, Math.Max(0, segmentEnd - segmentStart));
                            foreach (Match token in Regex.Matches(segment, @"\S+|\s+"))
                            {
                                parsedWords.Add(new LyricWord
                                {
                                    TimeSeconds = wordMinutes * 60.0 + wordSeconds,
                                    Text = token.Value
                                });
                            }
                        }
                    }

                    string displayText = parsedWords.Count > 0
                        ? string.Concat(parsedWords.Select(word => word.Text)).Trim()
                        : text;
                    if (string.IsNullOrWhiteSpace(displayText)) continue;
                    foreach (Match stamp in timestamps)
                    {
                        double mins = double.Parse(stamp.Groups[1].Value, CultureInfo.InvariantCulture);
                        double secs = double.Parse(stamp.Groups[2].Value, CultureInfo.InvariantCulture);
                        res.Lines.Add(new LyricLine
                        {
                            TimeSeconds = mins * 60.0 + secs,
                            Text = displayText,
                            Words = parsedWords.Select(word => new LyricWord { TimeSeconds = word.TimeSeconds, Text = word.Text }).ToList()
                        });
                    }
                }
                res.Lines = res.Lines.OrderBy(line => line.TimeSeconds).ToList();
                res.HasSynced = res.Lines.Count > 0;
            }
            return res;
        }
    }

    public static class LibraryStore
    {
        private static readonly string AppDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Vesper");

        private static readonly string DataFile = Path.Combine(AppDir, "library.json");
        private static bool _librarySaveBlocked;

        private static void PreserveUnreadableLibrary()
        {
            if (!File.Exists(DataFile)) return;
            string recovery = DataFile + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".bak";
            try { File.Move(DataFile, recovery); }
            catch { _librarySaveBlocked = true; }
        }

        private static void WriteLibraryAtomically(LibraryData data)
        {
            string temp = DataFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    new DataContractJsonSerializer(typeof(LibraryData)).WriteObject(fs, data);
                    fs.Flush(true);
                }
                if (File.Exists(DataFile)) File.Replace(temp, DataFile, null);
                else File.Move(temp, DataFile);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static void RecordRecent(LibraryData data, Track track)
        {
            if (data == null || track == null) return;
            if (data.RecentlyPlayed == null) data.RecentlyPlayed = new List<Track>();
            data.RecentlyPlayed.RemoveAll(t => t.Id == track.Id);
            data.RecentlyPlayed.Insert(0, track);
            if (data.RecentlyPlayed.Count > 12)
            {
                data.RecentlyPlayed.RemoveRange(12, data.RecentlyPlayed.Count - 12);
            }
            Save(data);
        }

        public static LibraryData LoadOrCreateDefault()
        {
            try
            {
                if (File.Exists(DataFile))
                {
                    using (var fs = File.OpenRead(DataFile))
                    {
                        var ser = new DataContractJsonSerializer(typeof(LibraryData));
                        var loaded = ser.ReadObject(fs) as LibraryData;
                        if (loaded != null)
                        {
                            if (loaded.Tracks == null) loaded.Tracks = new List<Track>();
                            if (loaded.Playlists == null) loaded.Playlists = new List<Playlist>();
                            if (loaded.RecentlyPlayed == null) loaded.RecentlyPlayed = new List<Track>();
                            return loaded;
                        }
                    }
                }
            }
            catch { PreserveUnreadableLibrary(); }

            return CreateDefaultLibrary();
        }

        public static void Save(LibraryData data)
        {
            if (_librarySaveBlocked || data == null) return;
            try
            {
                if (!Directory.Exists(AppDir)) Directory.CreateDirectory(AppDir);
                WriteLibraryAtomically(data);
            }
            catch { }
        }

        private static LibraryData CreateDefaultLibrary()
        {
            var data = new LibraryData();
            data.Playlists.Add(new Playlist
            {
                Id = "liked",
                Name = "Liked Tracks",
                Description = "Saved full-length & local tracks",
                IsSystem = true
            });
            return data;
        }
    }
}