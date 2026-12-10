using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Vesper
{
    public sealed class VideoSyncWindow : Window
    {
        private readonly MediaElement _video;
        private readonly TextBlock _status;
        private readonly DispatcherTimer _syncTimer;
        private readonly Func<double> _getAudioPosition;
        private readonly Func<bool> _getAudioPlaying;
        private string _loadedPath;
        private bool _videoPlaying;

        public VideoSyncWindow(Func<double> getAudioPosition, Func<bool> getAudioPlaying)
        {
            _getAudioPosition = getAudioPosition;
            _getAudioPlaying = getAudioPlaying;
            Title = "Wicked Music — Synced Video";
            Width = 960;
            Height = 600;
            MinWidth = 480;
            MinHeight = 320;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brushes.Black;

            var root = new Grid { Background = Brushes.Black };
            _video = new MediaElement
            {
                LoadedBehavior = MediaState.Manual,
                UnloadedBehavior = MediaState.Stop,
                Stretch = Stretch.Uniform,
                Volume = 0,
                ScrubbingEnabled = true
            };
            _video.MediaOpened += (s, e) =>
            {
                _status.Visibility = Visibility.Collapsed;
                Synchronize(true);
            };
            _video.MediaFailed += (s, e) =>
            {
                _status.Text = "This video format could not be opened by Windows.";
                _status.Visibility = Visibility.Visible;
            };
            _status = new TextBlock
            {
                Text = "Choose a synced video from a track's menu.",
                Foreground = Brushes.White,
                FontSize = 16,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(28)
            };
            root.Children.Add(_video);
            root.Children.Add(_status);
            Content = root;

            _syncTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _syncTimer.Tick += (s, e) => Synchronize(false);
            Loaded += (s, e) => _syncTimer.Start();
            Closed += (s, e) =>
            {
                _syncTimer.Stop();
                try { _video.Stop(); _video.Source = null; } catch { }
            };
        }

        public void SetTrack(Track track)
        {
            string path = track == null ? null : track.VideoFilePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                _loadedPath = null;
                try { _video.Stop(); _video.Source = null; } catch { }
                _status.Text = "No synced video is assigned to this track.";
                _status.Visibility = Visibility.Visible;
                return;
            }

            path = Path.GetFullPath(path);
            if (string.Equals(path, _loadedPath, StringComparison.OrdinalIgnoreCase))
            {
                Synchronize(true);
                return;
            }

            _loadedPath = path;
            _status.Text = "Loading video…";
            _status.Visibility = Visibility.Visible;
            try
            {
                _video.Stop();
                _videoPlaying = false;
                _video.Source = new Uri(path, UriKind.Absolute);
            }
            catch
            {
                _status.Text = "The selected video could not be loaded.";
                _status.Visibility = Visibility.Visible;
            }
        }

        private void Synchronize(bool forceSeek)
        {
            if (string.IsNullOrWhiteSpace(_loadedPath) || _video.Source == null) return;
            try
            {
                double target = Math.Max(0, _getAudioPosition == null ? 0 : _getAudioPosition());
                if (_video.NaturalDuration.HasTimeSpan)
                {
                    double duration = _video.NaturalDuration.TimeSpan.TotalSeconds;
                    if (duration > 0) target = Math.Min(target, Math.Max(0, duration - 0.15));
                }

                double current = _video.Position.TotalSeconds;
                if (forceSeek || Math.Abs(current - target) > 0.55)
                    _video.Position = TimeSpan.FromSeconds(target);

                if (_getAudioPlaying != null && _getAudioPlaying())
                {
                    if (!_videoPlaying) { _video.Play(); _videoPlaying = true; }
                }
                else
                {
                    if (_videoPlaying) { _video.Pause(); _videoPlaying = false; }
                }
            }
            catch { }
        }
    }
}
