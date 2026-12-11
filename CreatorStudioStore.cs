using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Vesper
{
    [DataContract]
    public sealed class WickedProfileTag
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Text { get; set; }
        [DataMember] public string Style { get; set; }
        [DataMember] public string Animation { get; set; }
        [DataMember] public string Effect { get; set; }
        [DataMember] public int Speed { get; set; }
        [DataMember] public bool Enabled { get; set; }
        public WickedProfileTag()
        {
            Id = Guid.NewGuid().ToString("N");
            Text = "WICKED";
            Style = "Neon";
            Animation = "Pulse";
            Effect = "Glow";
            Speed = 50;
            Enabled = true;
        }
    }

    [DataContract]
    public sealed class WickedProfileData
    {
        [DataMember] public string DisplayName { get; set; }
        [DataMember] public string Bio { get; set; }
        [DataMember] public string Status { get; set; }
        [DataMember] public string AvatarPath { get; set; }
        [DataMember] public string BannerPath { get; set; }
        [DataMember] public string ProfileBackgroundPath { get; set; }
        [DataMember] public string AvatarFrame { get; set; }
        [DataMember] public string ProfileTheme { get; set; }
        [DataMember] public List<WickedProfileTag> Tags { get; set; }
        [DataMember] public List<string> FeaturedPlaylists { get; set; }
        [DataMember] public List<string> SavedMediaPaths { get; set; }
        [DataMember] public string UpdatedUtc { get; set; }
        public WickedProfileData()
        {
            DisplayName = Environment.UserName;
            Bio = "Welcome to my Wicked Music profile.";
            Status = "Listening";
            AvatarFrame = "Neon Ring";
            ProfileTheme = "Cyberpunk";
            Tags = new List<WickedProfileTag>();
            FeaturedPlaylists = new List<string>();
            SavedMediaPaths = new List<string>();
        }
    }

    [DataContract]
    public sealed class WickedMediaSkin
    {
        [DataMember] public string Name { get; set; }
        [DataMember] public string Background { get; set; }
        [DataMember] public string Foreground { get; set; }
        [DataMember] public string Secondary { get; set; }
        [DataMember] public string Border { get; set; }
        [DataMember] public string Accent { get; set; }
        [DataMember] public string Font { get; set; }
        [DataMember] public string Vfx { get; set; }
        [DataMember] public int CornerRadius { get; set; }
        [DataMember] public int Opacity { get; set; }
        [DataMember] public int FontSize { get; set; }
        [DataMember] public int GlowIntensity { get; set; }
    }

    public static class CreatorStudioStore
    {
        public static readonly string Root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vesper", "CreatorStudio");
        private static readonly string ProfileFile = Path.Combine(Root, "profile.json");
        private static readonly string SkinsFile = Path.Combine(Root, "media-skins.json");
        private static bool _profileLoadBlocked;
        private static bool _skinsLoadBlocked;
        public static string AssetsDirectory { get { return Path.Combine(Root, "Assets"); } }

        public static WickedProfileData LoadProfile()
        {
            try
            {
                if (File.Exists(ProfileFile))
                using (var stream = File.OpenRead(ProfileFile))
                {
                    var value = new DataContractJsonSerializer(typeof(WickedProfileData)).ReadObject(stream) as WickedProfileData;
                    if (value == null) throw new InvalidDataException("The saved profile is empty or invalid.");
                    if (value.Tags == null) value.Tags = new List<WickedProfileTag>();
                    if (value.FeaturedPlaylists == null) value.FeaturedPlaylists = new List<string>();
                    if (value.SavedMediaPaths == null) value.SavedMediaPaths = new List<string>();
                    return value;
                }
            }
            catch
            {
                _profileLoadBlocked = !TryPreserveUnreadableFile(ProfileFile);
            }
            return new WickedProfileData();
        }

        public static void SaveProfile(WickedProfileData profile)
        {
            if (profile == null) throw new ArgumentNullException("profile");
            if (_profileLoadBlocked) throw new InvalidOperationException("The existing profile could not be preserved, so saving is blocked.");
            profile.UpdatedUtc = DateTime.UtcNow.ToString("o");
            WriteJsonAtomically(ProfileFile, typeof(WickedProfileData), profile);
        }

        public static void ExportProfile(string destinationPath)
        {
            if (string.IsNullOrWhiteSpace(destinationPath)) throw new ArgumentException("Choose a backup file path.");
            var profile = LoadProfile();
            using (var stream = File.Create(destinationPath))
                new DataContractJsonSerializer(typeof(WickedProfileData)).WriteObject(stream, profile);
        }

        public static WickedProfileData ImportProfile(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
                throw new FileNotFoundException("Choose an existing profile backup.");
            var info = new FileInfo(sourcePath);
            if (info.Length > 5L * 1024L * 1024L) throw new InvalidDataException("Profile backup exceeds 5 MB.");
            WickedProfileData profile;
            using (var stream = File.OpenRead(sourcePath))
                profile = new DataContractJsonSerializer(typeof(WickedProfileData)).ReadObject(stream) as WickedProfileData;
            if (profile == null) throw new InvalidDataException("The selected file is not a valid Wicked profile backup.");
            if (profile.Tags == null) profile.Tags = new List<WickedProfileTag>();
            if (profile.FeaturedPlaylists == null) profile.FeaturedPlaylists = new List<string>();
            if (profile.SavedMediaPaths == null) profile.SavedMediaPaths = new List<string>();
            return profile;
        }

        public static List<WickedMediaSkin> LoadSkins()
        {
            try
            {
                if (File.Exists(SkinsFile))
                using (var stream = File.OpenRead(SkinsFile))
                {
                    var values = new DataContractJsonSerializer(typeof(List<WickedMediaSkin>)).ReadObject(stream) as List<WickedMediaSkin>;
                    if (values == null) throw new InvalidDataException("The saved skin library is empty or invalid.");
                    return values.Where(IsValidSkin).ToList();
                }
            }
            catch
            {
                _skinsLoadBlocked = !TryPreserveUnreadableFile(SkinsFile);
            }
            return new List<WickedMediaSkin>();
        }

        public static WickedMediaSkin FindSkin(string name)
        {
            return LoadSkins().FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        public static void SaveSkin(WickedMediaSkin skin)
        {
            if (!IsValidSkin(skin)) throw new InvalidDataException("The custom skin is missing a name or valid color values.");
            var values = LoadSkins();
            if (_skinsLoadBlocked) throw new InvalidOperationException("The existing skin library could not be preserved, so saving is blocked.");
            values.RemoveAll(x => string.Equals(x.Name, skin.Name, StringComparison.OrdinalIgnoreCase));
            values.Add(skin);
            WriteJsonAtomically(SkinsFile, typeof(List<WickedMediaSkin>), values);
        }

        public static void DeleteSkin(string name)
        {
            var values = LoadSkins();
            if (_skinsLoadBlocked) throw new InvalidOperationException("The existing skin library could not be preserved, so deletion is blocked.");
            values.RemoveAll(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            WriteJsonAtomically(SkinsFile, typeof(List<WickedMediaSkin>), values);
        }

        public static string ImportAsset(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
                throw new FileNotFoundException("Choose an existing media file.");
            var info = new FileInfo(sourcePath);
            if (info.Length > 50L * 1024L * 1024L)
                throw new InvalidDataException("Creator Studio assets are limited to 50 MB per file.");
            string ext = Path.GetExtension(sourcePath);
            string safe = new string(Path.GetFileNameWithoutExtension(sourcePath).Where(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_').ToArray());
            if (string.IsNullOrWhiteSpace(safe)) safe = "asset";
            Directory.CreateDirectory(AssetsDirectory);
            string destination = Path.Combine(AssetsDirectory, safe + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ext);
            File.Copy(sourcePath, destination, false);
            return destination;
        }

        private static bool TryPreserveUnreadableFile(string path)
        {
            if (!File.Exists(path)) return true;
            string backupPath = path + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".bak";
            try
            {
                File.Move(path, backupPath);
                return true;
            }
            catch { return false; }
        }

        private static void WriteJsonAtomically(string path, Type dataType, object value)
        {
            Directory.CreateDirectory(Root);
            string temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    new DataContractJsonSerializer(dataType).WriteObject(stream, value);
                    stream.Flush(true);
                }
                if (File.Exists(path))
                    File.Replace(temporaryPath, path, null);
                else
                    File.Move(temporaryPath, path);
            }
            catch
            {
                try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch { }
                throw;
            }
        }

        private static bool IsValidSkin(WickedMediaSkin skin)
        {
            if (skin == null || string.IsNullOrWhiteSpace(skin.Name) || skin.Name.Length > 40) return false;
            return IsHex(skin.Background) && IsHex(skin.Foreground) && IsHex(skin.Secondary) &&
                IsHex(skin.Border) && IsHex(skin.Accent);
        }

        private static bool IsHex(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            try { var color = System.Windows.Media.ColorConverter.ConvertFromString(value); return color != null; }
            catch { return false; }
        }
    }
}
