using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Vesper
{
    [DataContract]
    public sealed class SoundboardClip
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Name { get; set; }
        [DataMember] public string FilePath { get; set; }
        [DataMember] public string Hotkey { get; set; }
    }

    [DataContract]
    internal sealed class SoundboardLibrary
    {
        [DataMember] public List<SoundboardClip> Clips { get; set; }
        public SoundboardLibrary() { Clips = new List<SoundboardClip>(); }
    }

    public sealed class SoundboardWindow : Window
    {
        private static readonly string SoundDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vesper", "Soundboard");
        private static readonly string IndexPath = Path.Combine(SoundDir, "sounds.json");
        private readonly List<SoundboardClip> _clips;
        private readonly MediaPlayer _player = new MediaPlayer();
        private readonly StackPanel _clipList;
        private TextBox _search;
        private SoundboardClip _assigningHotkeyClip;
        private Slider _volume;
        private TextBlock _status;

        public SoundboardWindow()
        {
            Title = "Wicked Music — Soundboard";
            Width = 620;
            Height = 560;
            MinWidth = 480;
            MinHeight = 360;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = WpfTheme.DialogBgBrush;
            Foreground = WpfTheme.TextPrimaryBrush;
            FontFamily = WpfTheme.BodyFont;
            ShowInTaskbar = false;
            _clips = LoadClips();
            PreviewKeyDown += HandlePreviewKeyDown;

            var root = new DockPanel { Margin = new Thickness(22) };
            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
            var title = new TextBlock
            {
                Text = "SOUNDBOARD",
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = WpfTheme.TextPrimaryBrush
            };
            var subtitle = new TextBlock
            {
                Text = "Local sound effects • Stored on this device • No account required",
                FontSize = 11,
                Foreground = WpfTheme.TextMutedBrush,
                Margin = new Thickness(0, 4, 0, 0)
            };
            header.Children.Add(title);
            header.Children.Add(subtitle);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            var add = MakeButton("＋  Add sounds", true);
            add.Click += (s, e) => ImportSounds();
            var stop = MakeButton("■  Stop", false);
            stop.Click += (s, e) => StopPlayback();
            actions.Children.Add(add);
            actions.Children.Add(stop);
            actions.Children.Add(new TextBlock { Text = "Volume", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 8, 0), Foreground = WpfTheme.TextSecondaryBrush });
            _volume = new Slider { Minimum = 0, Maximum = 100, Value = 85, Width = 105, VerticalAlignment = VerticalAlignment.Center };
            _volume.ValueChanged += (s, e) => _player.Volume = _volume.Value / 100.0;
            actions.Children.Add(_volume);
            header.Children.Add(actions);

            _search = new TextBox
            {
                Height = 34,
                Margin = new Thickness(0, 12, 0, 0),
                Padding = new Thickness(10, 7, 10, 7),
                FontSize = 12,
                Background = WpfTheme.CardSurfaceBrush,
                Foreground = WpfTheme.TextPrimaryBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                ToolTip = "Search your local sound effects"
            };
            _search.TextChanged += (s, e) => RenderClips();
            header.Children.Add(_search);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            _status = new TextBlock
            {
                Text = _clips.Count == 0 ? "Add WAV, MP3, or WMA files to create your soundboard." : _clips.Count + " local sound(s)",
                FontSize = 11,
                Foreground = WpfTheme.TextMutedBrush,
                Margin = new Thickness(2, 12, 0, 0)
            };
            DockPanel.SetDock(_status, Dock.Bottom);
            root.Children.Add(_status);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _clipList = new StackPanel { Margin = new Thickness(0, 4, 4, 4) };
            scroll.Content = _clipList;
            root.Children.Add(scroll);
            Content = root;

            _player.Volume = 0.85;
            _player.MediaEnded += (s, e) => Dispatcher.BeginInvoke((Action)(() =>
            {
                try { _player.Stop(); } catch { }
                _status.Text = "Ready";
            }));
            _player.MediaFailed += (s, e) => Dispatcher.BeginInvoke((Action)(() =>
            {
                _status.Text = "Could not play that file. Check that Windows supports its audio format.";
            }));
            Closing += (s, e) => StopPlayback();
            RenderClips();
        }

        private static Button MakeButton(string text, bool primary)
        {
            return new Button
            {
                Content = text,
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 8, 0),
                MinWidth = 76,
                Background = primary ? WpfTheme.AccentBrush : WpfTheme.CardSurfaceBrush,
                Foreground = primary ? WpfTheme.AccentForegroundBrush : WpfTheme.TextPrimaryBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand
            };
        }

        private List<SoundboardClip> LoadClips()
        {
            try
            {
                if (!Directory.Exists(SoundDir)) Directory.CreateDirectory(SoundDir);
                if (!File.Exists(IndexPath)) return new List<SoundboardClip>();
                using (var stream = File.OpenRead(IndexPath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(SoundboardLibrary));
                    var library = serializer.ReadObject(stream) as SoundboardLibrary;
                    return library == null || library.Clips == null
                        ? new List<SoundboardClip>()
                        : library.Clips.Where(c => c != null && !string.IsNullOrWhiteSpace(c.FilePath) && File.Exists(c.FilePath)).ToList();
                }
            }
            catch { return new List<SoundboardClip>(); }
        }

        private void SaveClips()
        {
            try
            {
                if (!Directory.Exists(SoundDir)) Directory.CreateDirectory(SoundDir);
                using (var stream = File.Create(IndexPath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(SoundboardLibrary));
                    serializer.WriteObject(stream, new SoundboardLibrary { Clips = _clips });
                }
            }
            catch { _status.Text = "Could not save the soundboard list."; }
        }

        private void ImportSounds()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Add local sound effects",
                Filter = "Supported audio (*.wav;*.mp3;*.wma)|*.wav;*.mp3;*.wma|All files (*.*)|*.*",
                Multiselect = true
            };
            if (dialog.ShowDialog(this) != true) return;

            int added = 0;
            foreach (string source in dialog.FileNames)
            {
                try
                {
                    string ext = Path.GetExtension(source).ToLowerInvariant();
                    if (!new[] { ".wav", ".mp3", ".wma" }.Contains(ext)) continue;
                    string destination = Path.Combine(SoundDir, Guid.NewGuid().ToString("N") + ext);
                    File.Copy(source, destination, false);
                    _clips.Add(new SoundboardClip
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Name = Path.GetFileNameWithoutExtension(source),
                        FilePath = destination
                    });
                    added++;
                }
                catch { }
            }
            SaveClips();
            RenderClips();
            _status.Text = added == 0 ? "No supported files were added." : "Added " + added + " sound(s).";
        }

        private void RenderClips()
        {
            _clipList.Children.Clear();
            string query = _search == null ? string.Empty : (_search.Text ?? string.Empty).Trim();
            var visibleClips = _clips.Where(c => string.IsNullOrWhiteSpace(query) || (c.Name ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            foreach (var clip in visibleClips)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 9) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var name = new TextBox
                {
                    Text = clip.Name,
                    FontSize = 12,
                    Padding = new Thickness(10, 8, 10, 8),
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Background = WpfTheme.CardSurfaceBrush,
                    Foreground = WpfTheme.TextPrimaryBrush,
                    BorderBrush = WpfTheme.HairlineBrush,
                    BorderThickness = new Thickness(1),
                    ToolTip = "Edit sound name"
                };
                name.LostFocus += (s, e) =>
                {
                    string value = (name.Text ?? string.Empty).Trim();
                    if (!string.IsNullOrWhiteSpace(value)) clip.Name = value;
                    SaveClips();
                };
                row.Children.Add(name);

                var hotkey = MakeButton(string.IsNullOrWhiteSpace(clip.Hotkey) ? "Set key" : "⌨ " + clip.Hotkey, false);
                hotkey.ToolTip = "Assign a keyboard shortcut for this sound";
                hotkey.Click += (s, e) =>
                {
                    _assigningHotkeyClip = clip;
                    _status.Text = "Press any key for \"" + clip.Name + "\" (Esc cancels).";
                    Focus();
                };
                Grid.SetColumn(hotkey, 1);
                row.Children.Add(hotkey);

                var play = MakeButton("▶  Play", true);
                play.Margin = new Thickness(8, 0, 0, 0);
                play.Click += (s, e) => PlayClip(clip);
                Grid.SetColumn(play, 2);
                row.Children.Add(play);

                var remove = MakeButton("Remove", false);
                remove.Margin = new Thickness(8, 0, 0, 0);
                remove.Click += (s, e) =>
                {
                    StopPlayback();
                    _clips.Remove(clip);
                    try { if (File.Exists(clip.FilePath)) File.Delete(clip.FilePath); } catch { }
                    SaveClips();
                    RenderClips();
                    _status.Text = "Sound removed.";
                };
                Grid.SetColumn(remove, 3);
                row.Children.Add(remove);
                _clipList.Children.Add(row);
            }

            if (visibleClips.Count == 0)
            {
                _clipList.Children.Add(new TextBlock
                {
                    Text = _clips.Count == 0 ? "Your soundboard is empty. Select Add sounds to import local effects." : "No sounds match that search.",
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 12,
                    Foreground = WpfTheme.TextMutedBrush,
                    Margin = new Thickness(4, 22, 4, 4)
                });
            }
        }

        private void HandlePreviewKeyDown(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (_assigningHotkeyClip != null)
            {
                e.Handled = true;
                if (key == Key.Escape)
                {
                    _assigningHotkeyClip = null;
                    _status.Text = "Shortcut assignment cancelled.";
                    return;
                }
                if (key == Key.None || key == Key.System) return;
                foreach (var existing in _clips)
                {
                    if (!ReferenceEquals(existing, _assigningHotkeyClip) &&
                        string.Equals(existing.Hotkey, key.ToString(), StringComparison.OrdinalIgnoreCase))
                        existing.Hotkey = null;
                }
                _assigningHotkeyClip.Hotkey = key.ToString();
                string assignedName = _assigningHotkeyClip.Name;
                _assigningHotkeyClip = null;
                SaveClips();
                RenderClips();
                _status.Text = "Shortcut " + key + " assigned to " + assignedName + ".";
                return;
            }

            if (Keyboard.FocusedElement is TextBox) return;
            var match = _clips.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.Hotkey) &&
                string.Equals(c.Hotkey, key.ToString(), StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                e.Handled = true;
                PlayClip(match);
            }
        }

        private void PlayClip(SoundboardClip clip)
        {
            if (clip == null || !File.Exists(clip.FilePath)) return;
            try
            {
                _player.Stop();
                _player.Close();
                _player.Open(new Uri(clip.FilePath, UriKind.Absolute));
                _player.Volume = _volume.Value / 100.0;
                _player.Play();
                _status.Text = "Playing: " + clip.Name;
            }
            catch { _status.Text = "Could not play " + clip.Name + "."; }
        }

        private void StopPlayback()
        {
            try { _player.Stop(); _player.Close(); } catch { }
            if (_status != null) _status.Text = "Ready";
        }
    }
}