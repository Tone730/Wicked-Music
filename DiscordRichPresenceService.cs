using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

namespace Vesper
{
    /// <summary>Optional, dependency-free Discord IPC Rich Presence bridge.</summary>
    internal static class DiscordRichPresenceService
    {
        private static readonly object Gate = new object();
        private static string _lastState = string.Empty;
        private static int _generation;

        private static string ApplicationIdPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Vesper", "discord-app-id.txt");
            }
        }

        public static string GetConfiguredApplicationId()
        {
            return ReadApplicationId() ?? string.Empty;
        }

        public static bool Configure(string applicationId)
        {
            string value = (applicationId ?? string.Empty).Trim();
            if (value.Length < 5 || value.Length > 32 || !IsDigits(value)) return false;
            try
            {
                string directory = Path.GetDirectoryName(ApplicationIdPath);
                if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(ApplicationIdPath, value);
                lock (Gate) { _lastState = string.Empty; }
                return true;
            }
            catch { return false; }
        }

        public static void Disable()
        {
            Clear();
            try
            {
                if (File.Exists(ApplicationIdPath)) File.Delete(ApplicationIdPath);
            }
            catch { }
        }

        public static void Update(Track track, bool isPlaying)
        {
            string appId = ReadApplicationId();
            if (string.IsNullOrEmpty(appId)) return;
            string title = track == null ? string.Empty : (track.Title ?? "Unknown track");
            string artist = track == null ? string.Empty : (track.Artist ?? "Unknown artist");
            string artwork = GetPublicArtworkUrl(track == null ? null : track.ArtworkUrl);
            string album = track == null ? string.Empty : GetArtworkTooltip(track);
            string stateKey = appId + "|" + title + "|" + artist + "|" + album + "|" + artwork + "|" + isPlaying;
            int generation;
            lock (Gate)
            {
                if (stateKey == _lastState) return;
                _lastState = stateKey;
                generation = ++_generation;
            }
            ThreadPool.QueueUserWorkItem(_ => Publish(appId, track, isPlaying, generation));
        }

        public static void Clear()
        {
            string appId = ReadApplicationId();
            if (string.IsNullOrEmpty(appId)) return;
            int generation;
            lock (Gate) { _lastState = string.Empty; generation = ++_generation; }
            ThreadPool.QueueUserWorkItem(_ => Publish(appId, null, false, generation));
        }


        private static string GetArtworkTooltip(Track track)
        {
            if (track == null) return string.Empty;
            // Podcast tracks use the show name as Artist and a generic Album label.
            if (string.Equals(track.Album, "Podcast", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(track.Artist)) return track.Artist;
            return string.IsNullOrWhiteSpace(track.Album) ? (track.Title ?? "Album artwork") : track.Album;
        }

        private static string GetPublicArtworkUrl(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 300) return null;
            Uri uri;
            if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out uri)) return null;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return null;
            if (string.IsNullOrWhiteSpace(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo)) return null;
            return uri.AbsoluteUri;
        }

        private static string ReadApplicationId()
        {
            try
            {
                if (!File.Exists(ApplicationIdPath)) return null;
                string value = File.ReadAllText(ApplicationIdPath).Trim();
                return value.Length >= 5 && value.Length <= 32 && IsDigits(value) ? value : null;
            }
            catch { return null; }
        }

        private static bool IsDigits(string value)
        {
            for (int i = 0; i < value.Length; i++)
                if (value[i] < '0' || value[i] > '9') return false;
            return true;
        }

        private static void Publish(string appId, Track track, bool isPlaying, int generation)
        {
            string activity = "null";
            string artwork = GetPublicArtworkUrl(track == null ? null : track.ArtworkUrl);
            string album = track == null ? string.Empty : GetArtworkTooltip(track);
            if (track != null)
            {
                activity = "{\"type\":2,\"details\":\"" + Escape(track.Title ?? "Unknown track") +
                    "\",\"state\":\"" + Escape((track.Artist ?? "Unknown artist") + (isPlaying ? " • Playing" : " • Paused")) +
                    "\",";
                if (!string.IsNullOrWhiteSpace(artwork))
                    activity += "\"assets\":{\"large_image\":\"" + Escape(artwork) +
                        "\",\"large_text\":\"" + Escape(string.IsNullOrWhiteSpace(album) ? (track.Title ?? "Album artwork") : album) + "\"},";
                activity += "\"instance\":false}";
            }
            string payload = "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" +
                Process.GetCurrentProcess().Id + ",\"activity\":" + activity +
                "},\"nonce\":\"" + Guid.NewGuid().ToString("N") + "\"}";

            for (int i = 0; i < 10; i++)
            {
                lock (Gate) { if (generation != _generation) return; }
                try
                {
                    using (var pipe = new NamedPipeClientStream(".", "discord-ipc-" + i,
                        PipeDirection.InOut, PipeOptions.None))
                    {
                        pipe.Connect(180);
                        pipe.ReadMode = PipeTransmissionMode.Byte;
                        pipe.ReadTimeout = 900;
                        pipe.WriteTimeout = 900;
                        WriteFrame(pipe, 0, "{\"v\":1,\"client_id\":\"" + Escape(appId) + "\"}");
                        byte[] responseHeader = ReadExact(pipe, 8);
                        int responseLength = BitConverter.ToInt32(responseHeader, 4);
                        if (responseLength < 0 || responseLength > 1024 * 1024) return;
                        ReadExact(pipe, responseLength);
                        lock (Gate) { if (generation != _generation) return; }
                        WriteFrame(pipe, 1, payload);
                        pipe.Flush();
                        return;
                    }
                }
                catch (TimeoutException) { }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static void WriteFrame(Stream stream, int opcode, string json)
        {
            byte[] body = Encoding.UTF8.GetBytes(json);
            byte[] header = new byte[8];
            Buffer.BlockCopy(BitConverter.GetBytes(opcode), 0, header, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(body.Length), 0, header, 4, 4);
            stream.Write(header, 0, header.Length);
            stream.Write(body, 0, body.Length);
        }

        private static byte[] ReadExact(Stream stream, int length)
        {
            byte[] data = new byte[length];
            int offset = 0;
            while (offset < length)
            {
                int read = stream.Read(data, offset, length - offset);
                if (read <= 0) throw new IOException("Discord IPC closed the connection.");
                offset += read;
            }
            return data;
        }

        private static string Escape(string value)
        {
            if (value == null) return string.Empty;
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\r", " ").Replace("\n", " ");
        }
    }
}