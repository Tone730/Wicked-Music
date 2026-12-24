using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows.Media;
using System.Windows.Threading;

namespace Vesper
{
    public enum StemMode
    {
        Original = 0,
        VocalsFocus = 1,
        Instrumental = 2
    }

    // Online provider cache downloads are isolated from the primary local playback path.
    public class AudioEngine : IDisposable
    {
        private MediaPlayer _player;
        private readonly Dispatcher _dispatcher;
        private bool _isPlaying;
        private int _volume = 80;
        private double _speedRatio = 1.0;
        private double _pendingSeekSeconds;
        private double _seekHoldTargetSeconds;
        private DateTime _seekHoldUntilUtc = DateTime.MinValue;
        private StemMode _activeStemMode = StemMode.Original;
        private volatile bool _isLoading;
        private volatile string _loadingTrackId;
        private int _loadGeneration;
        private string _preloadingTrackId;
        private static readonly object PreloadGate = new object();

        public bool IsPlaying { get { return _isPlaying; } }
        public bool IsLoading { get { return _isLoading; } }
        public string LoadingTrackId { get { return _loadingTrackId; } }
        public StemMode ActiveStemMode { get { return _activeStemMode; } }

        public event EventHandler<int> StreamBuffering;
        public event EventHandler<string> StemStatusChanged;
        public event EventHandler StreamOpened;
        public event EventHandler<string> StreamFailed;
        public event EventHandler TrackEnded;

        public int Volume
        {
            get { return _volume; }
            set
            {
                _volume = Math.Max(0, Math.Min(100, value));
                double norm = _volume / 100.0;
                if (_player != null)
                    _player.Volume = norm <= 0.001 ? 0.0 : Math.Min(1.0, Math.Pow(norm, 1.35));
            }
        }

        public double SpeedRatio
        {
            get { return _speedRatio; }
            set
            {
                // Ignore non-finite input before clamping; NaN otherwise bypasses
                // the bounds and can leave MediaPlayer with an invalid speed ratio.
                if (double.IsNaN(value) || double.IsInfinity(value)) value = 1.0;
                _speedRatio = Math.Max(0.5, Math.Min(2.0, value));
                try
                {
                    if (_player != null) _player.SpeedRatio = _speedRatio;
                }
                catch { }
            }
        }

        public AudioEngine(Dispatcher uiDispatcher)
        {
            _dispatcher = uiDispatcher;
            CreatePlayer();
        }

        private void CreatePlayer()
        {
            var player = new MediaPlayer();
            _player = player;
            player.Volume = _volume / 100.0;

            // Each load owns a distinct MediaPlayer. Events queued by a closed,
            // previous player must never mutate the state of the current load.
            player.MediaOpened += (s, e) =>
            {
                if (!ReferenceEquals(s, _player)) return;
                _isLoading = false;
                _loadingTrackId = null;
                try
                {
                    if (_pendingSeekSeconds > 0.2)
                    {
                        _seekHoldTargetSeconds = _pendingSeekSeconds;
                        _seekHoldUntilUtc = DateTime.UtcNow.AddMilliseconds(1500);
                        player.Position = TimeSpan.FromSeconds(_pendingSeekSeconds);
                    }
                    _pendingSeekSeconds = 0;
                    player.SpeedRatio = _speedRatio;
                }
                catch { }
                if (StreamOpened != null) StreamOpened(this, EventArgs.Empty);
            };
            player.MediaFailed += (s, e) =>
            {
                if (!ReferenceEquals(s, _player)) return;
                _isPlaying = false;
                _isLoading = false;
                _loadingTrackId = null;
                _pendingSeekSeconds = 0;
                string msg = (e.ErrorException != null) ? e.ErrorException.Message : "Playback failed";
                if (StreamFailed != null) StreamFailed(this, msg);
            };
            player.MediaEnded += (s, e) =>
            {
                if (!ReferenceEquals(s, _player)) return;
                _isPlaying = false;
                _pendingSeekSeconds = 0;
                _seekHoldUntilUtc = DateTime.MinValue;
                if (TrackEnded != null) TrackEnded(this, EventArgs.Empty);
            };
        }

        public void PreloadTracksAsync(IEnumerable<Track> upcomingTracks)
        {
            if (upcomingTracks == null) return;
            var list = new List<Track>();
            foreach (var t in upcomingTracks)
            {
                if (t != null && !t.IsLiveStream && !t.IsDirectStream && StreamCache.GetCachedFilePathIfPresent(t) == null) list.Add(t);
            }
            if (list.Count == 0) return;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                if (!Monitor.TryEnter(PreloadGate)) return;
                try
                {
                    foreach (var nextTrack in list)
                    {
                        if (_isLoading) break; // Never compete with an active track load
                        if (StreamCache.GetCachedFilePathIfPresent(nextTrack) != null) continue;
                        try
                        {
                            if (!string.IsNullOrEmpty(nextTrack.SourceUrl)) StreamCache.DownloadExternalAudio(nextTrack);
                            else if (!string.IsNullOrEmpty(nextTrack.YouTubeId)) StreamCache.DownloadYouTubeAudio(nextTrack.YouTubeId);
                            else if (!string.IsNullOrEmpty(nextTrack.PreviewUrl)) StreamCache.DownloadTrackToCache(nextTrack);
                            else
                            {
                                string vid = OnlineSearchService.ResolveFullYouTubeId(nextTrack.Title, nextTrack.Artist);
                                if (!string.IsNullOrEmpty(vid))
                                {
                                    nextTrack.YouTubeId = vid;
                                    StreamCache.DownloadYouTubeAudio(vid);
                                }
                            }
                        }
                        catch { }
                    }
                }
                finally { Monitor.Exit(PreloadGate); }
            });
        }

        public void PreloadTrackAsync(Track nextTrack)
        {
            if (nextTrack == null || nextTrack.IsLiveStream || nextTrack.IsDirectStream ||
                string.Equals(_preloadingTrackId, nextTrack.Id, StringComparison.Ordinal)) return;
            if (StreamCache.GetCachedFilePathIfPresent(nextTrack) != null) return;

            _preloadingTrackId = nextTrack.Id;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool enteredGate = false;
                try
                {
                    // Share the same gate as bulk preloading so both paths cannot
                    // launch competing provider downloads at the same time.
                    if (!Monitor.TryEnter(PreloadGate)) return;
                    enteredGate = true;

                    if (!string.IsNullOrEmpty(nextTrack.SourceUrl)) StreamCache.DownloadExternalAudio(nextTrack);
                    else if (!string.IsNullOrEmpty(nextTrack.YouTubeId)) StreamCache.DownloadYouTubeAudio(nextTrack.YouTubeId);
                    else if (!string.IsNullOrEmpty(nextTrack.PreviewUrl)) StreamCache.DownloadTrackToCache(nextTrack);
                    else
                    {
                        string vid = OnlineSearchService.ResolveFullYouTubeId(nextTrack.Title, nextTrack.Artist);
                        if (!string.IsNullOrEmpty(vid))
                        {
                            nextTrack.YouTubeId = vid;
                            StreamCache.DownloadYouTubeAudio(vid);
                        }
                    }
                }
                catch { }
                finally
                {
                    if (enteredGate) Monitor.Exit(PreloadGate);
                    if (string.Equals(_preloadingTrackId, nextTrack.Id, StringComparison.Ordinal))
                        _preloadingTrackId = null;
                }
            });
        }

        public void LoadAndPlayAsync(Track track, StemMode stemMode = StemMode.Original, double resumeSeconds = 0)
        {
            StopAndClose();
            CreatePlayer();
            int gen = Interlocked.Increment(ref _loadGeneration);
            _activeStemMode = stemMode;
            _pendingSeekSeconds = (double.IsNaN(resumeSeconds) || double.IsInfinity(resumeSeconds))
                ? 0 : Math.Max(0, resumeSeconds);
            if (track == null) return;
            _isLoading = true;
            _loadingTrackId = track.Id;

            if (track.IsLiveStream || track.IsDirectStream)
            {
                if (stemMode != StemMode.Original)
                {
                    _isLoading = false;
                    _loadingTrackId = null;
                    if (StreamFailed != null) StreamFailed(this,
                        track.IsLiveStream ? "Live radio cannot use offline stem separation." :
                        "This provider streams directly and does not support offline stem separation.");
                    return;
                }
                _dispatcher.BeginInvoke((Action)(() => OpenAndPlayStreamUrl(track.SourceUrl, gen)));
                return;
            }

            bool isLocal = !string.IsNullOrEmpty(track.FilePath) && File.Exists(track.FilePath);
            if (isLocal && stemMode == StemMode.Original)
            {
                OpenAndPlayLocalFile(track.FilePath);
                return;
            }
            if (stemMode == StemMode.Original)
            {
                string instantCached = StreamCache.GetCachedFilePathIfPresent(track);
                if (!string.IsNullOrEmpty(instantCached))
                {
                    OpenAndPlayLocalFile(instantCached);
                    return;
                }
            }

            if (stemMode == StemMode.Original && StreamBuffering != null) StreamBuffering(this, 0);
            else if (stemMode != StemMode.Original && StemStatusChanged != null)
            {
                StemStatusChanged(this, stemMode == StemMode.VocalsFocus ? "SEPARATING VOCALS..." : "ISOLATING INSTRUMENTAL...");
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string baseFile = null;
                    if (isLocal)
                    {
                        baseFile = track.FilePath;
                    }
                    else if (!string.IsNullOrEmpty(track.SourceUrl))
                    {
                        baseFile = StreamCache.DownloadExternalAudio(track, pct =>
                        {
                            if (gen == _loadGeneration && StreamBuffering != null)
                            {
                                _dispatcher.BeginInvoke((Action)(() => { if (gen == _loadGeneration) StreamBuffering(this, pct); }));
                            }
                        });
                    }
                    else if (!string.IsNullOrEmpty(track.YouTubeId))
                    {
                        baseFile = StreamCache.DownloadYouTubeAudio(track.YouTubeId);
                    }
                    else if (!string.IsNullOrEmpty(track.PreviewUrl))
                    {
                        baseFile = StreamCache.DownloadTrackToCache(track, pct =>
                        {
                            if (gen == _loadGeneration && StreamBuffering != null)
                            {
                                _dispatcher.BeginInvoke((Action)(() =>
                                {
                                    if (gen == _loadGeneration && StreamBuffering != null)
                                        StreamBuffering(this, pct);
                                }));
                            }
                        });
                    }
                    else
                    {
                        string resolvedVid = OnlineSearchService.ResolveFullYouTubeId(track.Title, track.Artist);
                        if (string.IsNullOrEmpty(resolvedVid))
                            throw new InvalidOperationException("No full audio stream found for this track");
                        track.YouTubeId = resolvedVid;
                        baseFile = StreamCache.DownloadYouTubeAudio(resolvedVid);
                    }

                    if (gen != _loadGeneration) return;

                    string playPath = baseFile;
                    if (stemMode != StemMode.Original)
                    {
                        if (StemStatusChanged != null)
                        {
                            _dispatcher.BeginInvoke((Action)(() =>
                            {
                                if (gen == _loadGeneration && StemStatusChanged != null)
                                    StemStatusChanged(this, stemMode == StemMode.VocalsFocus ? "EXTRACTING VOCALS..." : "STRIPPING LEAD VOCALS...");
                            }));
                        }
                        playPath = StreamCache.PrepareStemAudio(baseFile, track.Id, stemMode);
                    }

                    if (gen != _loadGeneration) return;
                    _dispatcher.BeginInvoke((Action)(() =>
                    {
                        if (gen == _loadGeneration) OpenAndPlayLocalFile(playPath);
                    }));
                }
                catch (Exception ex)
                {
                    if (gen != _loadGeneration) return;
                    _dispatcher.BeginInvoke((Action)(() =>
                    {
                        _isLoading = false;
                        _loadingTrackId = null;
                        if (StreamFailed != null) StreamFailed(this, ex.Message);
                    }));
                }
            });
        }


        private void OpenAndPlayStreamUrl(string streamUrl, int generation)
        {
            if (generation != _loadGeneration) return;
            Uri uri;
            if (!Uri.TryCreate(streamUrl, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                _isLoading = false;
                _loadingTrackId = null;
                if (StreamFailed != null) StreamFailed(this, "The online stream URL is invalid.");
                return;
            }
            try
            {
                _pendingSeekSeconds = 0;
                _player.Open(uri);
                double norm = _volume / 100.0;
                _player.Volume = norm <= 0.001 ? 0.0 : Math.Min(1.0, Math.Pow(norm, 1.35));
                _player.SpeedRatio = 1.0;
                _player.Play();
                _isPlaying = true;
            }
            catch (Exception ex)
            {
                _isPlaying = false;
                _isLoading = false;
                _loadingTrackId = null;
                if (StreamFailed != null) StreamFailed(this, ex.Message);
            }
        }

        private void OpenAndPlayLocalFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                _isPlaying = false;
                _isLoading = false;
                _loadingTrackId = null;
                _pendingSeekSeconds = 0;
                _seekHoldUntilUtc = DateTime.MinValue;
                if (StreamFailed != null) StreamFailed(this, "Audio file unavailable");
                return;
            }

            try
            {
                var uri = new Uri(Path.GetFullPath(filePath), UriKind.Absolute);
                _player.Open(uri);
                double norm = _volume / 100.0;
                _player.Volume = norm <= 0.001 ? 0.0 : Math.Min(1.0, Math.Pow(norm, 1.35));
                _player.SpeedRatio = _speedRatio;
                _player.Play();
                _isPlaying = true;
            }
            catch (Exception ex)
            {
                _isPlaying = false;
                _isLoading = false;
                _loadingTrackId = null;
                _pendingSeekSeconds = 0;
                _seekHoldUntilUtc = DateTime.MinValue;
                if (StreamFailed != null) StreamFailed(this, ex.Message);
            }
        }

        public void TogglePlayPause()
        {
            // StopAndClose deliberately detaches the player. A late UI toggle
            // during shutdown or between tracks must not dereference that null player.
            MediaPlayer player = _player;
            if (player == null) return;

            try
            {
                if (_isPlaying)
                {
                    player.Pause();
                    _isPlaying = false;
                }
                else
                {
                    player.Play();
                    _isPlaying = true;
                }
            }
            catch
            {
                // Keep the public playback state conservative if WPF rejects the command.
                _isPlaying = false;
            }
        }

        public void SeekToSeconds(double seconds)
        {
            // A detached player has nothing to seek. Reject NaN/infinity before
            // storing a pending seek that could otherwise poison the next load.
            if (_player == null || double.IsNaN(seconds) || double.IsInfinity(seconds)) return;
            try
            {
                double clamped = Math.Max(0, seconds);
                double dur = GetDurationSeconds();
                if (dur > 0.2)
                {
                    clamped = Math.Min(clamped, dur - 0.15);
                    _pendingSeekSeconds = 0;
                    _seekHoldTargetSeconds = clamped;
                    _seekHoldUntilUtc = DateTime.UtcNow.AddMilliseconds(1500);
                    _player.Position = TimeSpan.FromSeconds(clamped);
                }
                else
                {
                    _pendingSeekSeconds = clamped;
                    _seekHoldTargetSeconds = clamped;
                    _seekHoldUntilUtc = DateTime.UtcNow.AddMilliseconds(1500);
                }
            }
            catch { }
        }

        public double GetPositionSeconds()
        {
            if (_player == null) return 0;
            try
            {
                double raw = _player.Position.TotalSeconds;
                if (DateTime.UtcNow < _seekHoldUntilUtc)
                {
                    if (Math.Abs(raw - _seekHoldTargetSeconds) < 1.2)
                    {
                        _seekHoldUntilUtc = DateTime.MinValue;
                        return raw;
                    }
                    return _seekHoldTargetSeconds;
                }
                return raw;
            }
            catch { return 0; }
        }

        public double GetDurationSeconds()
        {
            if (_player == null) return 0;
            try
            {
                if (_player.NaturalDuration.HasTimeSpan)
                {
                    return _player.NaturalDuration.TimeSpan.TotalSeconds;
                }
            }
            catch { }
            return 0;
        }

        public void StopAndClose()
        {
            // Invalidate any background load before closing the player so a completed
            // download cannot unexpectedly start playback after Stop or Dispose.
            Interlocked.Increment(ref _loadGeneration);
            _seekHoldUntilUtc = DateTime.MinValue;
            _isPlaying = false;
            _isLoading = false;
            _loadingTrackId = null;
            // Detach the old player before stopping it. MediaPlayer can raise
            // MediaEnded/MediaFailed synchronously while Stop/Close is running;
            // those events must not advance or fail the newly selected queue item.
            MediaPlayer closingPlayer = _player;
            _player = null;
            if (closingPlayer != null)
            {
                try { closingPlayer.Stop(); } catch { }
                try { closingPlayer.Close(); } catch { }
            }
        }

        public void Dispose()
        {
            StopAndClose();
        }
    }

    public static class StreamCache
    {
        private static readonly string CacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Vesper",
            "Cache");

        private static readonly string StemsDir = Path.Combine(CacheDir, "stems");
        private static readonly HashSet<string> ActiveDownloads = new HashSet<string>();

        static StreamCache()
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
            }
            catch { }
        }

        public static long GetCacheSizeBytes()
        {
            try
            {
                long total = 0;
                if (Directory.Exists(CacheDir))
                {
                    foreach (var f in Directory.GetFiles(CacheDir)) total += new FileInfo(f).Length;
                }
                if (Directory.Exists(StemsDir))
                {
                    foreach (var f in Directory.GetFiles(StemsDir)) total += new FileInfo(f).Length;
                }
                return total;
            }
            catch { return 0; }
        }

        public static bool ClearCache()
        {
            // Keep the cache intact while a provider download is active. Holding this
            // lock prevents a new download from registering between the check and cleanup.
            lock (ActiveDownloads)
            {
                if (ActiveDownloads.Count > 0) return false;

                bool complete = true;
                try
                {
                    if (Directory.Exists(CacheDir))
                    {
                        foreach (var f in Directory.GetFiles(CacheDir))
                        {
                            try { File.Delete(f); }
                            catch { complete = false; }
                        }
                    }
                    if (Directory.Exists(StemsDir))
                    {
                        foreach (var f in Directory.GetFiles(StemsDir))
                        {
                            try { File.Delete(f); }
                            catch { complete = false; }
                        }
                    }
                }
                catch { complete = false; }
                return complete;
            }
        }

        private static string GetSafeCacheTrackId(string trackId)
        {
            string safeId = string.IsNullOrWhiteSpace(trackId) ? "track" : trackId.Trim();
            foreach (char ch in Path.GetInvalidFileNameChars()) safeId = safeId.Replace(ch, '_');
            safeId = safeId.Replace('/', '_').Replace('\\', '_');
            if (safeId == "." || safeId == "..") safeId = "track";
            if (safeId.Length > 120) safeId = safeId.Substring(0, 120);
            if (System.Text.RegularExpressions.Regex.IsMatch(safeId, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                safeId = "_" + safeId;
            return safeId;
        }

        private static string GetExternalAudioCacheKey(Track track, Uri sourceUri)
        {
            string safeId = GetSafeCacheTrackId(track == null ? null : track.Id);
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(sourceUri.AbsoluteUri));
                string suffix = BitConverter.ToString(hash, 0, 12).Replace("-", "").ToLowerInvariant();
                return safeId + "_" + suffix;
            }
        }

        public static string GetCachedFilePathIfPresent(Track track)
        {
            if (track == null) return null;
            if (!string.IsNullOrEmpty(track.FilePath) && File.Exists(track.FilePath)) return track.FilePath;
            if (!string.IsNullOrEmpty(track.YouTubeId) &&
                System.Text.RegularExpressions.Regex.IsMatch(track.YouTubeId, @"^[A-Za-z0-9_-]{11}$"))
            {
                string p = Path.Combine(CacheDir, "yt_" + track.YouTubeId + ".m4a");
                if (File.Exists(p)) return p;
            }
            if (!string.IsNullOrEmpty(track.PreviewUrl) && !string.IsNullOrWhiteSpace(track.Id))
            {
                try
                {
                    string safeId = GetSafeCacheTrackId(track.Id);
                    string p = Directory.GetFiles(CacheDir, safeId + ".*")
                        .Where(x => !x.EndsWith(".part", StringComparison.OrdinalIgnoreCase) &&
                                    !x.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) &&
                                    x.IndexOf(".download.", StringComparison.OrdinalIgnoreCase) < 0)
                        .Where(x => new FileInfo(x).Length > 4096)
                        .OrderByDescending(x => new FileInfo(x).LastWriteTimeUtc)
                        .FirstOrDefault();
                    if (!string.IsNullOrEmpty(p)) return p;
                }
                catch { }
            }
            if (!string.IsNullOrEmpty(track.SourceUrl) && !string.IsNullOrEmpty(track.Id))
            {
                try
                {
                    Uri sourceUri;
                    if (Uri.TryCreate(track.SourceUrl, UriKind.Absolute, out sourceUri) &&
                        (sourceUri.Scheme == Uri.UriSchemeHttp || sourceUri.Scheme == Uri.UriSchemeHttps))
                    {
                        string cacheKey = GetExternalAudioCacheKey(track, sourceUri);
                        string p = Directory.GetFiles(CacheDir, "src_" + cacheKey + ".*").FirstOrDefault(x =>
                            !x.EndsWith(".part", StringComparison.OrdinalIgnoreCase) &&
                            !x.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) &&
                            x.IndexOf(".download.", StringComparison.OrdinalIgnoreCase) < 0);
                        if (!string.IsNullOrEmpty(p) && new FileInfo(p).Length > 4096) return p;
                    }
                }
                catch { }
            }
            return null;
        }

        public static string PrepareStemAudio(string sourcePath, string trackKey, StemMode mode)
        {
            if (mode == StemMode.Original || string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
                return sourcePath;

            if (!Directory.Exists(StemsDir)) Directory.CreateDirectory(StemsDir);

            string safeKey = GetSafeCacheTrackId(trackKey);
            string suffix = mode == StemMode.VocalsFocus ? "_vocals.m4a" : "_inst.m4a";
            string targetPath = Path.Combine(StemsDir, safeKey + suffix);
            if (File.Exists(targetPath) && new FileInfo(targetPath).Length > 4096) return targetPath;

            string lockKey = safeKey + "_" + (int)mode;
            lock (ActiveDownloads)
            {
                while (ActiveDownloads.Contains(lockKey))
                {
                    Monitor.Wait(ActiveDownloads, 250);
                }
                if (File.Exists(targetPath) && new FileInfo(targetPath).Length > 4096) return targetPath;
                ActiveDownloads.Add(lockKey);
            }

            string tmpPath = targetPath + ".tmp.m4a";
            try
            {
                string ffmpegPath = ResolveFfmpeg();
                if (File.Exists(tmpPath)) File.Delete(tmpPath);

                // Stereo center extraction for vocals vs sub-bass-preserved karaoke center-cancel for instrumental
                string filterGraph = mode == StemMode.VocalsFocus
                    ? "stereotools=mlev=1.0:slev=0.04,highpass=f=200,lowpass=f=4800,equalizer=f=1800:t=q:w=1.1:g=4.5,dynaudnorm=f=150:g=15"
                    : "asplit=2[low][hi];[low]lowpass=f=145,volume=0.85[bass];[hi]highpass=f=145,stereotools=mlev=0.03:slev=1.0[sides];[bass][sides]amix=inputs=2:normalize=0,dynaudnorm=f=150:g=15";

                var psi = new ProcessStartInfo
                {
                    FileName = ffmpegPath,
                    Arguments = string.Format("-y -v error -i \"{0}\" -vn -af \"{1}\" -c:a aac -b:a 160k -movflags +faststart \"{2}\"", sourcePath, filterGraph, tmpPath),
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardError = true
                };

                using (var proc = Process.Start(psi))
                {
                    if (proc == null) throw new InvalidOperationException("Could not start FFmpeg.");

                    // Consume FFmpeg diagnostics while it runs; reading stderr only
                    // after WaitForExit can deadlock when the redirected pipe fills.
                    var errorOutput = new System.Text.StringBuilder();
                    proc.ErrorDataReceived += (sender, args) =>
                    {
                        if (!string.IsNullOrEmpty(args.Data))
                        {
                            lock (errorOutput) errorOutput.AppendLine(args.Data);
                        }
                    };
                    proc.BeginErrorReadLine();

                    if (!proc.WaitForExit(35000))
                    {
                        try { proc.Kill(); } catch { }
                        try { proc.WaitForExit(5000); } catch { }
                        throw new TimeoutException("Vocal separation timed out");
                    }
                    proc.WaitForExit();

                    if (proc.ExitCode != 0 || !File.Exists(tmpPath) || new FileInfo(tmpPath).Length < 2048)
                    {
                        string err;
                        lock (errorOutput) err = errorOutput.ToString();
                        throw new InvalidOperationException(string.IsNullOrEmpty(err) ? "Stem processing failed" : err.Trim());
                    }
                }

                // Replace the prior stem only after the new render has passed validation.
                if (File.Exists(targetPath)) File.Replace(tmpPath, targetPath, null);
                else File.Move(tmpPath, targetPath);
                TrimOldStems(10);
                return targetPath;
            }
            finally
            {
                if (File.Exists(tmpPath)) { try { File.Delete(tmpPath); } catch { } }
                lock (ActiveDownloads)
                {
                    ActiveDownloads.Remove(lockKey);
                    Monitor.PulseAll(ActiveDownloads);
                }
            }
        }

        private static void TrimOldStems(int keepNewest)
        {
            try
            {
                if (!Directory.Exists(StemsDir)) return;

                // Keep the active-stem registry locked while choosing and deleting
                // old renders, so another render cannot race cleanup.
                lock (ActiveDownloads)
                {
                    var activeStemFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string key in ActiveDownloads)
                    {
                        if (key.EndsWith("_" + (int)StemMode.VocalsFocus, StringComparison.Ordinal))
                            activeStemFiles.Add(key.Substring(0, key.Length - 2) + "_vocals.m4a");
                        else if (key.EndsWith("_" + (int)StemMode.Instrumental, StringComparison.Ordinal))
                            activeStemFiles.Add(key.Substring(0, key.Length - 2) + "_inst.m4a");
                    }

                    var files = new DirectoryInfo(StemsDir).GetFiles("*.m4a")
                        .OrderByDescending(f => f.LastWriteTimeUtc)
                        .ToList();
                    int retained = 0;
                    foreach (var file in files)
                    {
                        if (activeStemFiles.Contains(file.Name))
                        {
                            retained++;
                            continue;
                        }
                        if (retained < keepNewest)
                        {
                            retained++;
                            continue;
                        }
                        try { file.Delete(); } catch { }
                    }
                }
            }
            catch { }
        }

        public static int MaxCacheMb = 500;

        public static string ResolveFfmpeg()
        {
            return ResolveTool("ffmpeg.exe");
        }

        public static string ResolveFfprobe()
        {
            return ResolveTool("ffprobe.exe");
        }

        private static string ResolveTool(string exeName)
        {
            try
            {
                string wingetLink = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Microsoft", "WinGet", "Links", exeName);
                if (File.Exists(wingetLink)) return wingetLink;

                string localExe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? "", exeName);
                if (File.Exists(localExe)) return localExe;

                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                foreach (string dir in pathEnv.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string candidate = Path.Combine(dir.Trim(), exeName);
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch { }
            return null;
        }

        public static void CheckToolsAvailable(out bool hasFfmpeg, out bool hasYtDlp)
        {
            hasFfmpeg = !string.IsNullOrEmpty(ResolveFfmpeg());
            hasYtDlp = !string.IsNullOrEmpty(ResolveYtDlp());
        }

        public static LocalAudioMetadata ReadLocalAudioMetadata(string filePath)
        {
            var meta = new LocalAudioMetadata
            {
                Title = Path.GetFileNameWithoutExtension(filePath ?? "Unknown"),
                Artist = "Local File",
                Album = Path.GetFileName(Path.GetDirectoryName(filePath) ?? "My Music"),
                DurationSeconds = 180
            };
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return meta;

            try
            {
                string ffprobe = ResolveFfprobe();
                if (string.IsNullOrEmpty(ffprobe)) return meta;

                var psi = new ProcessStartInfo
                {
                    FileName = ffprobe,
                    Arguments = string.Format("-v quiet -print_format json -show_format \"{0}\"", filePath),
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8
                };
                using (var proc = Process.Start(psi))
                {
                    if (proc == null) return meta;

                    // Read ffprobe output asynchronously so the timeout remains effective
                    // even if the redirected stdout pipe fills.
                    var output = new System.Text.StringBuilder();
                    proc.OutputDataReceived += (sender, args) =>
                    {
                        if (!string.IsNullOrEmpty(args.Data))
                        {
                            lock (output) output.AppendLine(args.Data);
                        }
                    };
                    proc.BeginOutputReadLine();

                    if (!proc.WaitForExit(2500))
                    {
                        try { proc.Kill(); } catch { }
                        try { proc.WaitForExit(2000); } catch { }
                        return meta;
                    }
                    proc.WaitForExit();

                    string json;
                    lock (output) json = output.ToString();
                    if (string.IsNullOrWhiteSpace(json)) return meta;

                    var dm = System.Text.RegularExpressions.Regex.Match(json, "\"duration\"\\s*:\\s*\"([0-9\\.]+)\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    double dur;
                    if (dm.Success && double.TryParse(dm.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dur) && dur > 0.5)
                        meta.DurationSeconds = Math.Max(1, (int)Math.Round(dur));

                    string tagTitle = MatchJsonTag(json, "title");
                    string tagArtist = MatchJsonTag(json, "artist");
                    string tagAlbum = MatchJsonTag(json, "album");
                    if (!string.IsNullOrWhiteSpace(tagTitle)) meta.Title = tagTitle;
                    if (!string.IsNullOrWhiteSpace(tagArtist)) meta.Artist = tagArtist;
                    if (!string.IsNullOrWhiteSpace(tagAlbum)) meta.Album = tagAlbum;
                }
            }
            catch { }
            return meta;
        }

        private static string MatchJsonTag(string json, string tagName)
        {
            var m = System.Text.RegularExpressions.Regex.Match(
                json,
                "\"" + tagName + "\"\\s*:\\s*\"([^\"]+)\"",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            return m.Groups[1].Value.Replace("\\\"", "\"").Replace("\\/", "/").Trim();
        }

        public static void TrimCacheToMaxSize()
        {
            if (MaxCacheMb < 0) return; // Unlimited
            try
            {
                if (!Directory.Exists(CacheDir)) return;
                long limitBytes = (long)Math.Max(64, MaxCacheMb) * 1024L * 1024L;
                // Keep the active-download registry locked through selection and deletion.
                // Otherwise trimming can race a completed rename or remove a file
                // another playback/preload operation is still producing.
                lock (ActiveDownloads)
                {
                    var files = new DirectoryInfo(CacheDir).GetFiles()
                        .Where(f => !f.Name.EndsWith(".part", StringComparison.OrdinalIgnoreCase) &&
                                    !f.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) &&
                                    f.Name.IndexOf(".download.", StringComparison.OrdinalIgnoreCase) < 0)
                        .OrderByDescending(f => f.LastWriteTimeUtc)
                        .ToList();

                    long running = 0;
                    foreach (var f in files)
                    {
                        running += f.Length;
                        bool activeTarget = ActiveDownloads.Any(key =>
                            (key.Length == 11 && f.Name.StartsWith("yt_" + key + ".", StringComparison.OrdinalIgnoreCase)) ||
                            (key.StartsWith("external_", StringComparison.OrdinalIgnoreCase) &&
                             f.Name.StartsWith("src_" + key.Substring("external_".Length) + ".", StringComparison.OrdinalIgnoreCase)) ||
                            (key.StartsWith("preview_", StringComparison.OrdinalIgnoreCase) &&
                             f.Name.StartsWith(key.Substring("preview_".Length) + ".", StringComparison.OrdinalIgnoreCase)));
                        if (running > limitBytes && !activeTarget)
                        {
                            try
                            {
                                f.Delete();
                                if (!File.Exists(f.FullName))
                                    running = Math.Max(0, running - f.Length);
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }
        }

        public static string DownloadYouTubeAudio(string videoId)
        {
            // YouTube IDs are exactly 11 URL-safe characters. Validate before using
            // the value in cache paths or command-line arguments.
            if (string.IsNullOrWhiteSpace(videoId) ||
                !System.Text.RegularExpressions.Regex.IsMatch(videoId, @"^[A-Za-z0-9_-]{11}$"))
                throw new InvalidOperationException("The YouTube video ID is invalid.");

            if (!Directory.Exists(CacheDir)) Directory.CreateDirectory(CacheDir);
            string targetPath = Path.Combine(CacheDir, "yt_" + videoId + ".m4a");
            if (File.Exists(targetPath) && new FileInfo(targetPath).Length > 4096)
            {
                try { File.SetLastWriteTimeUtc(targetPath, DateTime.UtcNow); } catch { }
                return targetPath;
            }

            lock (ActiveDownloads)
            {
                while (ActiveDownloads.Contains(videoId))
                {
                    Monitor.Wait(ActiveDownloads, 250);
                }
                if (File.Exists(targetPath) && new FileInfo(targetPath).Length > 4096) return targetPath;
                ActiveDownloads.Add(videoId);
            }

            try
            {
                // Fast yt-dlp URL extraction + 4-worker parallel 1MB ranged C# download (skips dead Innertube wait)
                if (TryYtDlpParallelDownload(videoId, targetPath))
                {
                    TrimCacheToMaxSize();
                    return targetPath;
                }

                string ytDlpPath = ResolveYtDlp();
                if (string.IsNullOrEmpty(ytDlpPath))
                {
                    throw new InvalidOperationException("yt-dlp not found on system (install yt-dlp or check PATH)");
                }

                // Download to a unique yt-dlp template; never let a failed process write over the valid cache entry.
                string tempBase = targetPath + ".download." + Guid.NewGuid().ToString("N");
                string outputTemplate = tempBase + ".%(ext)s";
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = ytDlpPath,
                        Arguments = string.Format("--no-config --quiet --no-playlist --no-warnings --concurrent-fragments 8 -f \"140/bestaudio[ext=m4a]/bestaudio\" -o \"{0}\" \"https://www.youtube.com/watch?v={1}\"", outputTemplate, videoId),
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = false,
                        RedirectStandardError = true
                    };

                    using (var proc = Process.Start(psi))
                    {
                        if (proc == null) throw new InvalidOperationException("Could not start yt-dlp.");

                        // Drain stderr while yt-dlp runs; waiting before reading can deadlock
                        // when provider diagnostics fill the redirected pipe.
                        var errorOutput = new System.Text.StringBuilder();
                        proc.ErrorDataReceived += (sender, args) =>
                        {
                            if (!string.IsNullOrEmpty(args.Data))
                            {
                                lock (errorOutput) errorOutput.AppendLine(args.Data);
                            }
                        };
                        proc.BeginErrorReadLine();

                        if (!proc.WaitForExit(30000))
                        {
                            try { proc.Kill(); } catch { }
                            try { proc.WaitForExit(5000); } catch { }
                            throw new TimeoutException("Audio stream request timed out");
                        }
                        // Flush asynchronous output events before inspecting the exit code.
                        proc.WaitForExit();

                        if (proc.ExitCode != 0)
                        {
                            string err;
                            lock (errorOutput) err = errorOutput.ToString();
                            throw new InvalidOperationException(string.IsNullOrEmpty(err) ? "Audio stream fetch failed" : err.Trim());
                        }
                    }

                    string downloadedPath = Directory.GetFiles(CacheDir, Path.GetFileName(tempBase) + ".*")
                        .FirstOrDefault(p => !p.EndsWith(".part", StringComparison.OrdinalIgnoreCase));
                    if (string.IsNullOrEmpty(downloadedPath) || !File.Exists(downloadedPath) ||
                        new FileInfo(downloadedPath).Length <= 4096)
                        throw new InvalidDataException("The downloaded audio file is missing, incomplete, or too small.");

                    if (File.Exists(targetPath)) File.Replace(downloadedPath, targetPath, null);
                    else File.Move(downloadedPath, targetPath);

                    TrimCacheToMaxSize();
                    return targetPath;
                }
                finally
                {
                    foreach (string leftover in Directory.GetFiles(CacheDir, Path.GetFileName(tempBase) + ".*"))
                    {
                        try { File.Delete(leftover); } catch { }
                    }
                }
            }
            finally
            {
                lock (ActiveDownloads)
                {
                    ActiveDownloads.Remove(videoId);
                    Monitor.PulseAll(ActiveDownloads);
                }
            }
        }

        [System.Runtime.Serialization.DataContract]
        private class InnertubePlayerResponse
        {
            [System.Runtime.Serialization.DataMember(Name = "playabilityStatus")] public InnertubeStatus PlayabilityStatus { get; set; }
            [System.Runtime.Serialization.DataMember(Name = "streamingData")] public InnertubeStreamingData StreamingData { get; set; }
        }

        [System.Runtime.Serialization.DataContract]
        private class InnertubeStatus
        {
            [System.Runtime.Serialization.DataMember(Name = "status")] public string Status { get; set; }
        }

        [System.Runtime.Serialization.DataContract]
        private class InnertubeStreamingData
        {
            [System.Runtime.Serialization.DataMember(Name = "adaptiveFormats")] public List<InnertubeFormat> AdaptiveFormats { get; set; }
        }

        [System.Runtime.Serialization.DataContract]
        private class InnertubeFormat
        {
            [System.Runtime.Serialization.DataMember(Name = "url")] public string Url { get; set; }
            [System.Runtime.Serialization.DataMember(Name = "mimeType")] public string MimeType { get; set; }
            [System.Runtime.Serialization.DataMember(Name = "bitrate")] public long Bitrate { get; set; }
            [System.Runtime.Serialization.DataMember(Name = "contentLength")] public string ContentLength { get; set; }
        }

        private static bool TryYtDlpParallelDownload(string videoId, string targetPath)
        {
            string tmpPath = targetPath + ".fast.tmp";
            try
            {
                string ytDlpPath = ResolveYtDlp();
                if (string.IsNullOrEmpty(ytDlpPath)) return false;

                var psi = new ProcessStartInfo
                {
                    FileName = ytDlpPath,
                    Arguments = string.Format("--no-config --no-warnings --no-playlist --socket-timeout 5 -f \"140/bestaudio[ext=m4a]\" -g \"https://www.youtube.com/watch?v={0}\"", videoId),
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                string directUrl = null;
                using (var proc = Process.Start(psi))
                {
                    if (proc == null) return false;

                    // Drain both redirected pipes asynchronously. ReadToEnd on stdout
                    // can otherwise block forever, making the timeout ineffective.
                    var standardOutput = new System.Text.StringBuilder();
                    var standardError = new System.Text.StringBuilder();
                    proc.OutputDataReceived += (sender, args) =>
                    {
                        if (!string.IsNullOrEmpty(args.Data))
                        {
                            lock (standardOutput) standardOutput.AppendLine(args.Data);
                        }
                    };
                    proc.ErrorDataReceived += (sender, args) =>
                    {
                        if (!string.IsNullOrEmpty(args.Data))
                        {
                            lock (standardError) standardError.AppendLine(args.Data);
                        }
                    };
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();

                    if (!proc.WaitForExit(12000))
                    {
                        try { proc.Kill(); } catch { }
                        try { proc.WaitForExit(5000); } catch { }
                        return false;
                    }
                    proc.WaitForExit();

                    string outTxt;
                    lock (standardOutput) outTxt = standardOutput.ToString();
                    if (proc.ExitCode != 0) return false;
                    if (!string.IsNullOrWhiteSpace(outTxt))
                    {
                        directUrl = outTxt.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                    }
                }
                if (string.IsNullOrEmpty(directUrl) || !directUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return false;

                long clen = 0;
                var mClen = System.Text.RegularExpressions.Regex.Match(directUrl, @"[?&]clen=(\d+)");
                if (mClen.Success) long.TryParse(mClen.Groups[1].Value, out clen);
                if (clen <= 4096 || clen > 50 * 1024 * 1024) return false;

                return DownloadParallelRanged(directUrl, null, clen, tmpPath, targetPath);
            }
            catch
            {
                if (File.Exists(tmpPath)) { try { File.Delete(tmpPath); } catch { } }
                return false;
            }
        }

        private static bool DownloadParallelRanged(string bestUrl, string userAgent, long bestLen, string tmpPath, string targetPath)
        {
            const int segSize = 1048576;
            int segCount = (int)((bestLen + segSize - 1) / segSize);
            byte[][] chunks = new byte[segCount][];
            bool failed = false;
            int nextSeg = -1;
            int workers = Math.Min(4, segCount);

            var done = new CountdownEvent(workers);
            for (int w = 0; w < workers; w++)
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        while (!failed)
                        {
                            int idx = Interlocked.Increment(ref nextSeg);
                            if (idx >= segCount) break;
                            long start = (long)idx * segSize;
                            long end = Math.Min(bestLen - 1, start + segSize - 1);
                            string segUrl = bestUrl + (bestUrl.Contains("?") ? "&" : "?") + string.Format("range={0}-{1}", start, end);
                            var dlReq = (HttpWebRequest)WebRequest.Create(segUrl);
                            if (!string.IsNullOrEmpty(userAgent)) dlReq.UserAgent = userAgent;
                            dlReq.Timeout = 7000;
                            using (var dlResp = (HttpWebResponse)dlReq.GetResponse())
                            using (var dlStream = dlResp.GetResponseStream())
                            using (var ms = new MemoryStream((int)(end - start + 1)))
                            {
                                dlStream.CopyTo(ms);
                                if (ms.Length <= 0) { failed = true; break; }
                                chunks[idx] = ms.ToArray();
                            }
                        }
                    }
                    catch { failed = true; }
                    finally { try { done.Signal(); } catch { } }
                });
            }
            // Never assemble or publish data while any segment worker is still running.
            if (!done.Wait(20000)) return false;
            if (failed) return false;

            long written = 0;
            try
            {
                if (File.Exists(tmpPath)) File.Delete(tmpPath);
                using (var fs = File.Create(tmpPath))
                {
                    for (int i = 0; i < segCount; i++)
                    {
                        long expectedLength = Math.Min(segSize, bestLen - ((long)i * segSize));
                        if (chunks[i] == null || chunks[i].LongLength != expectedLength)
                            throw new InvalidDataException("An audio download segment was incomplete.");

                        fs.Write(chunks[i], 0, chunks[i].Length);
                        written += chunks[i].Length;
                    }
                    fs.Flush();
                }

                if (written != bestLen)
                    throw new InvalidDataException("The downloaded audio size did not match the expected size.");

                // Preserve the previous cache entry until the complete ranged download is ready.
                if (File.Exists(targetPath)) File.Replace(tmpPath, targetPath, null);
                else File.Move(tmpPath, targetPath);
                return true;
            }
            catch
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                return false;
            }
        }

        private static bool TryFastInnertubeDownload(string videoId, string targetPath)
        {
            string tmpPath = targetPath + ".fast.tmp";
            try
            {
                const string vrUa = "com.google.android.apps.youtube.vr.oculus/1.60.19 (Linux; U; Android 12L; eureka-user Build/SQ3A.220605.009.A1) gzip";
                string payload = string.Format(
                    "{{\"videoId\":\"{0}\",\"context\":{{\"client\":{{\"clientName\":\"ANDROID_VR\",\"clientVersion\":\"1.60.19\",\"androidSdkVersion\":32,\"hl\":\"en\",\"gl\":\"US\"}}}}}}",
                    videoId);

                var req = (HttpWebRequest)WebRequest.Create("https://www.youtube.com/youtubei/v1/player?prettyPrint=false");
                req.Method = "POST";
                req.ContentType = "application/json";
                req.UserAgent = vrUa;
                req.Timeout = 4500;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                byte[] bodyBytes = System.Text.Encoding.UTF8.GetBytes(payload);
                using (var reqStream = req.GetRequestStream()) reqStream.Write(bodyBytes, 0, bodyBytes.Length);

                InnertubePlayerResponse parsed;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var stream = resp.GetResponseStream())
                {
                    var ser = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(InnertubePlayerResponse));
                    parsed = ser.ReadObject(stream) as InnertubePlayerResponse;
                }
                if (parsed == null || parsed.PlayabilityStatus == null ||
                    !string.Equals(parsed.PlayabilityStatus.Status, "OK", StringComparison.OrdinalIgnoreCase) ||
                    parsed.StreamingData == null || parsed.StreamingData.AdaptiveFormats == null)
                {
                    return false;
                }

                string bestUrl = null;
                long bestBitrate = -1;
                long bestLen = 0;

                foreach (var fmt in parsed.StreamingData.AdaptiveFormats)
                {
                    if (fmt == null || string.IsNullOrEmpty(fmt.Url) || string.IsNullOrEmpty(fmt.MimeType)) continue;
                    if (!fmt.MimeType.StartsWith("audio/mp4", StringComparison.OrdinalIgnoreCase)) continue;
                    long cl;
                    if (!long.TryParse(fmt.ContentLength ?? "", out cl) || cl <= 4096) continue;
                    if (fmt.Bitrate > bestBitrate)
                    {
                        bestBitrate = fmt.Bitrate;
                        bestLen = cl;
                        bestUrl = fmt.Url;
                    }
                }
                if (string.IsNullOrEmpty(bestUrl) || bestLen <= 4096 || bestLen > 45 * 1024 * 1024)
                    return false;

                return DownloadParallelRanged(bestUrl, vrUa, bestLen, tmpPath, targetPath);
            }
            catch
            {
                if (File.Exists(tmpPath)) { try { File.Delete(tmpPath); } catch { } }
                return false;
            }
        }

        public static string ResolveYtDlp()
        {
            return ResolveTool("yt-dlp.exe");
        }

        public static string DownloadExternalAudio(Track track, Action<int> onProgress = null)
        {
            if (track == null || string.IsNullOrWhiteSpace(track.SourceUrl)) throw new InvalidOperationException("External source URL is missing.");
            Uri uri;
            if (!Uri.TryCreate(track.SourceUrl, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidOperationException("Only HTTP and HTTPS audio sources are supported.");

            string ytDlp = ResolveYtDlp();
            if (string.IsNullOrEmpty(ytDlp)) throw new InvalidOperationException("Install yt-dlp to play SoundCloud and Bandcamp results.");
            if (!Directory.Exists(CacheDir)) Directory.CreateDirectory(CacheDir);
            string safeId = GetExternalAudioCacheKey(track, uri);
            string prefix = Path.Combine(CacheDir, "src_" + safeId);
            string downloadKey = "external_" + safeId;

            lock (ActiveDownloads)
            {
                while (ActiveDownloads.Contains(downloadKey))
                    Monitor.Wait(ActiveDownloads, 250);

                string cached = Directory.GetFiles(CacheDir, "src_" + safeId + ".*")
                    .FirstOrDefault(p => !p.EndsWith(".part", StringComparison.OrdinalIgnoreCase) &&
                                         !p.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) &&
                                         p.IndexOf(".download.", StringComparison.OrdinalIgnoreCase) < 0 &&
                                         new FileInfo(p).Length > 4096);
                if (!string.IsNullOrEmpty(cached))
                {
                    try { File.SetLastWriteTimeUtc(cached, DateTime.UtcNow); } catch { }
                    return cached;
                }
                ActiveDownloads.Add(downloadKey);
            }

            string tempBase = prefix + "." + Guid.NewGuid().ToString("N") + ".download";
            string outputTemplate = tempBase + ".%(ext)s";
            try
            {
                string safeUrl = uri.AbsoluteUri.Replace("\"", "");
                var psi = new ProcessStartInfo
                {
                    FileName = ytDlp,
                    Arguments = string.Format("--no-config --quiet --no-progress --no-warnings --no-playlist --no-part --socket-timeout 12 -f \"bestaudio[ext=m4a]/bestaudio[ext=mp3]\" -o \"{0}\" \"{1}\"", outputTemplate, safeUrl),
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using (var proc = Process.Start(psi))
                {
                    if (proc == null) throw new InvalidOperationException("Could not start yt-dlp.");

                    // Drain redirected pipes while the process runs; waiting before reading can deadlock
                    // if yt-dlp or a provider writes enough diagnostic output to fill either pipe.
                    var errorOutput = new System.Text.StringBuilder();
                    proc.ErrorDataReceived += (sender, args) =>
                    {
                        if (!string.IsNullOrEmpty(args.Data))
                        {
                            lock (errorOutput) errorOutput.AppendLine(args.Data);
                        }
                    };
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();

                    if (!proc.WaitForExit(45000))
                    {
                        try { proc.Kill(); } catch { }
                        try { proc.WaitForExit(5000); } catch { }
                        throw new TimeoutException("External audio download timed out.");
                    }
                    // Ensure asynchronous output events have completed before reading diagnostics.
                    proc.WaitForExit();

                    string error;
                    lock (errorOutput) error = errorOutput.ToString();
                    if (proc.ExitCode != 0)
                        throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ? "The source could not provide a downloadable audio stream." : error.Trim());
                }

                string downloaded = Directory.GetFiles(CacheDir, Path.GetFileName(tempBase) + ".*")
                    .FirstOrDefault(p => !p.EndsWith(".part", StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrEmpty(downloaded) || !File.Exists(downloaded) ||
                    new FileInfo(downloaded).Length <= 4096)
                    throw new InvalidDataException("The source returned no complete playable audio file.");

                string extension = Path.GetExtension(downloaded);
                if (string.IsNullOrWhiteSpace(extension) || extension.Length > 10)
                    throw new InvalidDataException("The source returned an unsupported audio filename.");
                string targetPath = prefix + extension;

                // Publish only a validated download; keep the previous cache entry until replacement succeeds.
                if (File.Exists(targetPath)) File.Replace(downloaded, targetPath, null);
                else File.Move(downloaded, targetPath);

                foreach (string stale in Directory.GetFiles(CacheDir, "src_" + safeId + ".*"))
                {
                    if (string.Equals(stale, targetPath, StringComparison.OrdinalIgnoreCase)) continue;
                    try { File.Delete(stale); } catch { }
                }

                try { File.SetLastWriteTimeUtc(targetPath, DateTime.UtcNow); } catch { }
                TrimCacheToMaxSize();
                return targetPath;
            }
            finally
            {
                foreach (string leftover in Directory.GetFiles(CacheDir, Path.GetFileName(tempBase) + ".*"))
                {
                    try { File.Delete(leftover); } catch { }
                }
                lock (ActiveDownloads)
                {
                    ActiveDownloads.Remove(downloadKey);
                    Monitor.PulseAll(ActiveDownloads);
                }
            }
        }

        public static string DownloadTrackToCache(Track track, Action<int> onProgress = null)
        {
            if (track == null || string.IsNullOrWhiteSpace(track.Id) || string.IsNullOrWhiteSpace(track.PreviewUrl))
                throw new InvalidOperationException("Preview track information is incomplete.");
            if (!Directory.Exists(CacheDir)) Directory.CreateDirectory(CacheDir);

            string ext = ".mp3";
            try
            {
                string urlExt = Path.GetExtension(new Uri(track.PreviewUrl).AbsolutePath);
                if (!string.IsNullOrEmpty(urlExt) && urlExt.Length <= 5) ext = urlExt;
            }
            catch { }

            // Track IDs can come from imported library data. Keep them inside CacheDir.
            string safeId = GetSafeCacheTrackId(track.Id);
            string targetPath = Path.Combine(CacheDir, safeId + ext);
            string downloadKey = "preview_" + safeId;
            lock (ActiveDownloads)
            {
                while (ActiveDownloads.Contains(downloadKey))
                    Monitor.Wait(ActiveDownloads, 250);

                if (File.Exists(targetPath) && new FileInfo(targetPath).Length > 4096)
                {
                    try { File.SetLastWriteTimeUtc(targetPath, DateTime.UtcNow); } catch { }
                    return targetPath;
                }
                ActiveDownloads.Add(downloadKey);
            }

            // Use a unique temporary file so concurrent/interrupted downloads cannot truncate a staged cache entry.
            string tmpPath = targetPath + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(track.PreviewUrl);
                req.UserAgent = "WickedMusic/2.1";
                req.Timeout = 15000;

                long received = 0;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var stream = resp.GetResponseStream())
                using (var fs = new FileStream(tmpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    long total = resp.ContentLength;
                    byte[] buf = new byte[32768];
                    int read;
                    int lastPct = -1;
                    while ((read = stream.Read(buf, 0, buf.Length)) > 0)
                    {
                        fs.Write(buf, 0, read);
                        received += read;
                        if (total > 0 && onProgress != null)
                        {
                            int pct = (int)((received * 100L) / total);
                            if (pct != lastPct) { lastPct = pct; onProgress(pct); }
                        }
                    }
                    fs.Flush(true);
                    if ((total > 0 && received != total) || received <= 4096)
                        throw new InvalidDataException("The preview download was incomplete or too small to be a valid audio file.");
                }

                // Keep any previous cached copy unless the new download completed validation.
                if (File.Exists(targetPath)) File.Replace(tmpPath, targetPath, null);
                else File.Move(tmpPath, targetPath);
                TrimCacheToMaxSize();
                return targetPath;
            }
            finally
            {
                if (File.Exists(tmpPath)) { try { File.Delete(tmpPath); } catch { } }
                lock (ActiveDownloads)
                {
                    ActiveDownloads.Remove(downloadKey);
                    Monitor.PulseAll(ActiveDownloads);
                }
            }
        }
    }

    public class LocalAudioMetadata
    {
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public int DurationSeconds { get; set; }
    }
}