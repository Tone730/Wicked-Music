using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using NAudio.Wave;

namespace Vesper
{
    [DataContract]
    public sealed class SoundboardClip
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Name { get; set; }
        [DataMember] public string FilePath { get; set; }
        [DataMember] public string Hotkey { get; set; }
        [DataMember] public int HotkeyModifiers { get; set; }
        [DataMember] public string BoardName { get; set; }
        [DataMember] public int? VolumePercent { get; set; }
        [DataMember] public string Route { get; set; }
        [DataMember] public int FadeInMs { get; set; }
        [DataMember] public int FadeOutMs { get; set; }
        [DataMember] public bool Loop { get; set; }
        [DataMember] public bool Muted { get; set; }
        [DataMember] public bool Solo { get; set; }
        [DataMember] public string MidiType { get; set; }
        [DataMember] public int MidiChannel { get; set; }
        [DataMember] public int MidiNumber { get; set; }
    }

    [DataContract]
    internal sealed class SoundboardLibrary
    {
        [DataMember] public List<SoundboardClip> Clips { get; set; }
        [DataMember] public List<string> Boards { get; set; }
        public SoundboardLibrary() { Clips = new List<SoundboardClip>(); Boards = new List<string>(); }
    }

    [DataContract]
    internal sealed class SoundboardExportManifest
    {
        [DataMember] public string BoardName { get; set; }
        [DataMember] public List<SoundboardExportClip> Clips { get; set; }
    }

    [DataContract]
    internal sealed class SoundboardExportClip
    {
        [DataMember] public string Name { get; set; }
        [DataMember] public string FileName { get; set; }
        [DataMember] public int? VolumePercent { get; set; }
        [DataMember] public string Route { get; set; }
        [DataMember] public int FadeInMs { get; set; }
        [DataMember] public int FadeOutMs { get; set; }
        [DataMember] public bool Loop { get; set; }
        [DataMember] public bool Muted { get; set; }
        [DataMember] public bool Solo { get; set; }
        [DataMember] public string MidiType { get; set; }
        [DataMember] public int MidiChannel { get; set; }
        [DataMember] public int MidiNumber { get; set; }
    }

    // Original local SFX, named boards, and independent clip playback are implemented here.
    public sealed class SoundboardWindow : Window
    {
        private static readonly string SoundDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vesper", "Soundboard");
        private static readonly string IndexPath = Path.Combine(SoundDir, "sounds.json");
        private static readonly string VoiceSettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vesper", "voice-lab.json");
        private readonly List<SoundboardClip> _clips;
        private readonly List<WaveOutEvent> _players = new List<WaveOutEvent>();
        private readonly Dictionary<WaveOutEvent, SoundboardClip> _playerClips = new Dictionary<WaveOutEvent, SoundboardClip>();
        private readonly Dictionary<WaveOutEvent, MediaFoundationReader> _playerReaders = new Dictionary<WaveOutEvent, MediaFoundationReader>();
        private readonly Dictionary<WaveOutEvent, double> _playerBusGains = new Dictionary<WaveOutEvent, double>();
        private readonly Dictionary<WaveOutEvent, double> _playerVelocityGains = new Dictionary<WaveOutEvent, double>();
        private readonly Dictionary<WaveOutEvent, DateTime> _playbackStartedUtc = new Dictionary<WaveOutEvent, DateTime>();
        private DispatcherTimer _fadeTimer;
        private readonly StackPanel _clipList;
        private readonly List<string> _boards = new List<string>();
        private bool _libraryLoadFailed;
        private string _libraryRecoveryPath;
        private ComboBox _boardPicker;
        private TextBox _newBoardName;
        private string _currentBoard = "Default";
        private TextBox _search;
        private SoundboardClip _assigningHotkeyClip;
        private HwndSource _hotkeySource;
        private readonly Dictionary<int, SoundboardClip> _globalHotkeys = new Dictionary<int, SoundboardClip>();
        private const int WmHotkey = 0x0312;
        private const uint ModAlt = 1, ModControl = 2, ModShift = 4, ModWin = 8, ModNoRepeat = 0x4000;
        [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        private Slider _volume;
        private TextBlock _status;
        private ComboBox _midiDevicePicker;
        private IntPtr _midiHandle = IntPtr.Zero;
        private int _midiDeviceIndex = -1;
        private sealed class MidiInputDevice
        {
            public int DeviceId { get; set; }
            public string Name { get; set; }
            public override string ToString() { return Name + " (" + DeviceId + ")"; }
        }
        private SoundboardClip _learningMidiClip;
        private MidiInCallback _midiCallback;
        private const uint MidiInData = 0x3C3;
        private delegate void MidiInCallback(IntPtr handle, uint message, IntPtr instance, IntPtr param1, IntPtr param2);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MidiInCaps
        {
            public ushort ManufacturerId;
            public ushort ProductId;
            public uint DriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string ProductName;
            public uint Support;
        }
        [DllImport("winmm.dll")] private static extern uint midiInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Auto)] private static extern uint midiInGetDevCaps(IntPtr deviceId, out MidiInCaps caps, uint size);
        [DllImport("winmm.dll")] private static extern uint midiInOpen(out IntPtr handle, uint deviceId, MidiInCallback callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")] private static extern uint midiInStart(IntPtr handle);
        [DllImport("winmm.dll")] private static extern uint midiInStop(IntPtr handle);
        [DllImport("winmm.dll")] private static extern uint midiInReset(IntPtr handle);
        [DllImport("winmm.dll")] private static extern uint midiInClose(IntPtr handle);

        [DataContract]
        private sealed class VoiceRouteSettings
        {
            [DataMember] public bool Monitor { get; set; }
            [DataMember] public string OutputDevice { get; set; }
            [DataMember] public string StreamDevice { get; set; }
            [DataMember] public bool StreamEnabled { get; set; }
            [DataMember] public bool StreamMuted { get; set; }
            [DataMember] public int MonitorLevelPercent { get; set; }
            [DataMember] public int StreamLevelPercent { get; set; }
        }

        private sealed class SoundRoute
        {
            public int DeviceNumber;
            public double Gain;
            public string Name;
        }

        public SoundboardWindow()
        {
            Title = "Wicked Music — Soundboard";
            Width = 900;
            Height = 590;
            MinWidth = 760;
            MinHeight = 360;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = WpfTheme.DialogBgBrush;
            Foreground = WpfTheme.TextPrimaryBrush;
            FontFamily = WpfTheme.BodyFont;
            ShowInTaskbar = false;
            _clips = LoadClips();
            if (_boards.Count == 0) _boards.Add("Default");
            _currentBoard = _boards[0];
            EnsureStarterSounds();
            _currentBoard = "Default";
            SaveClips();
            PreviewKeyDown += HandlePreviewKeyDown;
            SourceInitialized += (s, e) => AttachGlobalHotkeys();
            _fadeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            _fadeTimer.Tick += (s, e) => UpdatePlaybackFades();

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

            var actions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            var add = MakeButton("＋  Add sounds", true);
            add.Click += (s, e) => ImportSounds();
            var stop = MakeButton("■  Stop", false);
            stop.Click += (s, e) => StopPlayback();
            actions.Children.Add(add);
            actions.Children.Add(stop);
            _boardPicker = new ComboBox { Width = 125, Height = 32, Margin = new Thickness(8, 0, 6, 0), ItemsSource = _boards, SelectedItem = _currentBoard };
            _boardPicker.SelectionChanged += (s, e) => { if (_boardPicker.SelectedItem == null) return; CancelMidiLearn("the soundboard changed"); _currentBoard = _boardPicker.SelectedItem.ToString(); RenderClips(); };
            actions.Children.Add(_boardPicker);
            _newBoardName = new TextBox { Width = 105, Height = 32, Padding = new Thickness(7, 6, 7, 6), Margin = new Thickness(0, 0, 5, 0), Background = WpfTheme.CardSurfaceBrush, Foreground = WpfTheme.TextPrimaryBrush, BorderBrush = WpfTheme.HairlineBrush, ToolTip = "Name for a new soundboard" };
            actions.Children.Add(_newBoardName);
            var createBoard = MakeButton("＋ Board", false);
            createBoard.Click += (s, e) => CreateBoard();
            actions.Children.Add(createBoard);
            var duplicateBoard = MakeButton("Duplicate", false);
            duplicateBoard.ToolTip = "Create a copy of this board; clips share the existing audio files";
            duplicateBoard.Click += (s, e) => DuplicateCurrentBoard();
            actions.Children.Add(duplicateBoard);

            var renameBoard = MakeButton("Rename", false);
            renameBoard.ToolTip = "Rename the selected soundboard without moving or deleting its audio";
            renameBoard.Click += (s, e) => RenameCurrentBoard();
            actions.Children.Add(renameBoard);
            var deleteBoard = MakeButton("Delete board", false);
            deleteBoard.ToolTip = "Delete this board and move its sounds to Default; audio files are preserved";
            deleteBoard.Click += (s, e) => DeleteCurrentBoard();
            actions.Children.Add(deleteBoard);
            var exportBoard = MakeButton("Export board", false);
            exportBoard.ToolTip = "Export this board and its audio as a portable ZIP";
            exportBoard.Click += (s, e) => ExportCurrentBoard();
            actions.Children.Add(exportBoard);
            var importBoard = MakeButton("Import board", false);
            importBoard.ToolTip = "Import a portable Wicked Music soundboard ZIP";
            importBoard.Click += (s, e) => ImportBoard();
            actions.Children.Add(importBoard);
            actions.Children.Add(new TextBlock { Text = "MIDI", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 5, 0), Foreground = WpfTheme.TextSecondaryBrush });
            _midiDevicePicker = new ComboBox { Width = 145, Height = 30, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Select a Windows MIDI input device" };
            _midiDevicePicker.SelectionChanged += MidiDeviceSelectionChanged;
            actions.Children.Add(_midiDevicePicker);
            var refreshMidi = MakeButton("Refresh MIDI", false);
            refreshMidi.Click += (s, e) => RefreshMidiDevices();
            actions.Children.Add(refreshMidi);
            actions.Children.Add(new TextBlock { Text = "Volume", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0), Foreground = WpfTheme.TextSecondaryBrush });
            _volume = new Slider { Minimum = 0, Maximum = 100, Value = 85, Width = 82, VerticalAlignment = VerticalAlignment.Center };
            _volume.ValueChanged += (s, e) =>
            {
                foreach (var pair in _playerClips.ToArray())
                    UpdatePlayerVolume(pair.Key, pair.Value);
            };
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
                Text = _libraryRecoveryPath != null
                    ? "The previous soundboard library was unreadable and was preserved as " + Path.GetFileName(_libraryRecoveryPath) + "."
                    : _libraryLoadFailed
                        ? "The soundboard library could not be read or preserved. Saving is disabled to protect it."
                        : _clips.Count == 0 ? "Add WAV, MP3, or WMA files to create your soundboard." : _clips.Count + " local sound(s)",
                FontSize = 11,
                Foreground = WpfTheme.TextMutedBrush,
                Margin = new Thickness(2, 12, 0, 0)
            };
            DockPanel.SetDock(_status, Dock.Bottom);
            root.Children.Add(_status);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AllowDrop = true };
            scroll.DragOver += (s, e) =>
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                e.Effects = files != null && files.Any(IsSupportedSoundFile) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            scroll.Drop += (s, e) =>
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) ImportSoundFiles(files);
                e.Handled = true;
            };
            _clipList = new StackPanel { Margin = new Thickness(0, 4, 4, 4) };
            scroll.Content = _clipList;
            root.Children.Add(scroll);
            Content = root;

            Closing += (s, e) => { DetachGlobalHotkeys(); CloseMidiDevice(); StopPlayback(); };
            RefreshMidiDevices();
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
                    if (library == null) return new List<SoundboardClip>();
                    if (library.Boards != null) _boards.AddRange(library.Boards.Where(b => !string.IsNullOrWhiteSpace(b)).Distinct(StringComparer.OrdinalIgnoreCase));
                    var loaded = library.Clips == null
                        ? new List<SoundboardClip>()
                        : library.Clips.Where(c => c != null && !string.IsNullOrWhiteSpace(c.FilePath) && File.Exists(c.FilePath)).ToList();
                    foreach (var clip in loaded)
                    {
                        if (string.IsNullOrWhiteSpace(clip.BoardName)) clip.BoardName = "Default";
                        if (!_boards.Contains(clip.BoardName, StringComparer.OrdinalIgnoreCase)) _boards.Add(clip.BoardName);
                    }
                    return loaded;
                }
            }
            catch
            {
                // Never silently replace an unreadable library with an empty one.
                _libraryLoadFailed = true;
                try
                {
                    if (File.Exists(IndexPath))
                    {
                        string recoveryPath = IndexPath + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N");
                        File.Move(IndexPath, recoveryPath);
                        _libraryRecoveryPath = recoveryPath;
                        _libraryLoadFailed = false;
                    }
                }
                catch
                {
                    // Keep writes blocked if the original could not be preserved.
                }
                return new List<SoundboardClip>();
            }
        }

        private bool SaveClips()
        {
            if (_libraryLoadFailed)
            {
                if (_status != null) _status.Text = "Saving blocked: the original soundboard library could not be preserved.";
                return false;
            }

            string temporaryPath = IndexPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                if (!Directory.Exists(SoundDir)) Directory.CreateDirectory(SoundDir);
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var serializer = new DataContractJsonSerializer(typeof(SoundboardLibrary));
                    serializer.WriteObject(stream, new SoundboardLibrary { Clips = _clips, Boards = _boards });
                    stream.Flush(true);
                }

                // Keep the previous library intact unless the complete replacement is ready.
                if (File.Exists(IndexPath))
                    File.Replace(temporaryPath, IndexPath, null);
                else
                    File.Move(temporaryPath, IndexPath);
                return true;
            }
            catch
            {
                try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch { }
                if (_status != null) _status.Text = "Could not save the soundboard list.";
                return false;
            }
        }

        private static bool IsSupportedSoundFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".wav" || ext == ".mp3" || ext == ".wma";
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
            ImportSoundFiles(dialog.FileNames);
        }

        private void ImportSoundFiles(IEnumerable<string> sources)
        {
            int added = 0;
            int skipped = 0;
            foreach (string source in sources ?? Enumerable.Empty<string>())
            {
                try
                {
                    if (!IsSupportedSoundFile(source)) { skipped++; continue; }
                    string ext = Path.GetExtension(source).ToLowerInvariant();
                    string destination = Path.Combine(SoundDir, Guid.NewGuid().ToString("N") + ext);
                    File.Copy(source, destination, false);
                    _clips.Add(new SoundboardClip
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Name = Path.GetFileNameWithoutExtension(source),
                        FilePath = destination,
                        BoardName = _currentBoard,
                        Route = "Both"
                    });
                    added++;
                }
                catch { skipped++; }
            }

            if (added > 0)
            {
                SaveClips();
                RenderClips();
            }
            _status.Text = added == 0
                ? "No supported audio files were added."
                : "Added " + added + " sound(s)." + (skipped > 0 ? " Skipped " + skipped + " unsupported or unreadable file(s)." : string.Empty);
        }

        private void RenderClips()
        {
            _clipList.Children.Clear();
            string query = _search == null ? string.Empty : (_search.Text ?? string.Empty).Trim();
            var visibleClips = _clips.Where(c => string.Equals(c.BoardName ?? "Default", _currentBoard, StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(query) || (c.Name ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            foreach (var clip in visibleClips)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 9) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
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

                var padVolume = new Slider { Minimum = 0, Maximum = 100, Value = GetClipVolume(clip), Width = 76, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Independent volume for this sound" };
                padVolume.ValueChanged += (s, e) =>
                {
                    clip.VolumePercent = (int)Math.Round(padVolume.Value);
                    foreach (var pair in _playerClips.Where(p => ReferenceEquals(p.Value, clip)).ToArray())
                        UpdatePlayerVolume(pair.Key, clip);
                    SaveClips();
                };
                Grid.SetColumn(padVolume, 2);
                row.Children.Add(padVolume);

                var route = new ComboBox { Width = 94, Height = 30, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ItemsSource = new[] { "Both", "Headphones", "Stream" }, SelectedItem = string.IsNullOrWhiteSpace(clip.Route) ? "Both" : clip.Route, ToolTip = "Choose which audio bus plays this sound" };
                route.SelectionChanged += (s, e) => { clip.Route = route.SelectedItem as string ?? "Both"; SaveClips(); };
                Grid.SetColumn(route, 1);
                row.Children.Add(route);

                var hotkey = MakeButton(string.IsNullOrWhiteSpace(clip.Hotkey) ? "Set global key" : "⌨ " + FormatHotkey(clip.HotkeyModifiers, clip.Hotkey), false);
                hotkey.ToolTip = "Assign a global shortcut. Use Ctrl, Alt, or Shift with a key.";
                hotkey.Click += (s, e) =>
                {
                    _assigningHotkeyClip = clip;
                    _status.Text = "Press Ctrl, Alt, or Shift + a key for a global shortcut (Esc cancels).";
                    Focus();
                };
                Grid.SetColumn(hotkey, 3);
                row.Children.Add(hotkey);

                var play = MakeButton("▶  Play", true);
                play.Margin = new Thickness(8, 0, 0, 0);
                play.Click += (s, e) => PlayClip(clip);
                Grid.SetColumn(play, 4);
                row.Children.Add(play);


                var fadeInPanel = new StackPanel { Width = 68, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                fadeInPanel.Children.Add(new TextBlock { Text = "FADE IN", FontSize = 8, Foreground = WpfTheme.TextMutedBrush });
                var fadeIn = new Slider { Minimum = 0, Maximum = 2000, Value = Math.Max(0, Math.Min(2000, clip.FadeInMs)), Width = 64, ToolTip = "Fade-in duration (0–2000 ms)" };
                fadeIn.ValueChanged += (s, e) => { clip.FadeInMs = (int)Math.Round(fadeIn.Value); SaveClips(); };
                fadeInPanel.Children.Add(fadeIn);
                Grid.SetColumn(fadeInPanel, 6);
                row.Children.Add(fadeInPanel);

                var fadeOutPanel = new StackPanel { Width = 68, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                fadeOutPanel.Children.Add(new TextBlock { Text = "FADE OUT", FontSize = 8, Foreground = WpfTheme.TextMutedBrush });
                var fadeOut = new Slider { Minimum = 0, Maximum = 2000, Value = Math.Max(0, Math.Min(2000, clip.FadeOutMs)), Width = 64, ToolTip = "Fade-out duration (0–2000 ms)" };
                fadeOut.ValueChanged += (s, e) => { clip.FadeOutMs = (int)Math.Round(fadeOut.Value); SaveClips(); };
                fadeOutPanel.Children.Add(fadeOut);
                Grid.SetColumn(fadeOutPanel, 7);
                row.Children.Add(fadeOutPanel);

                var loop = new CheckBox { Content = "Loop", IsChecked = clip.Loop, Foreground = WpfTheme.TextSecondaryBrush, FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 0), ToolTip = "Repeat this sound until Stop is pressed" };
                loop.Checked += (s, e) => { clip.Loop = true; SaveClips(); };
                loop.Unchecked += (s, e) => { clip.Loop = false; SaveClips(); };
                Grid.SetColumn(loop, 8);
                row.Children.Add(loop);

                var mute = new CheckBox { Content = "Mute", IsChecked = clip.Muted, Foreground = WpfTheme.TextSecondaryBrush, FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 0), ToolTip = "Mute this pad without changing its saved volume" };
                mute.Checked += (sender, args) => { clip.Muted = true; foreach (var pair in _playerClips.Where(p => ReferenceEquals(p.Value, clip)).ToArray()) UpdatePlayerVolume(pair.Key, clip); SaveClips(); };
                mute.Unchecked += (sender, args) => { clip.Muted = false; foreach (var pair in _playerClips.Where(p => ReferenceEquals(p.Value, clip)).ToArray()) UpdatePlayerVolume(pair.Key, clip); SaveClips(); };
                Grid.SetColumn(mute, 10);
                row.Children.Add(mute);

                var solo = new CheckBox { Content = "Solo", IsChecked = clip.Solo, Foreground = WpfTheme.TextSecondaryBrush, FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), ToolTip = "Solo this pad; other pads are temporarily silenced" };
                solo.Checked += (sender, args) => { clip.Solo = true; foreach (var pair in _playerClips.ToArray()) UpdatePlayerVolume(pair.Key, pair.Value); SaveClips(); };
                solo.Unchecked += (sender, args) => { clip.Solo = false; foreach (var pair in _playerClips.ToArray()) UpdatePlayerVolume(pair.Key, pair.Value); SaveClips(); };
                Grid.SetColumn(solo, 12);
                row.Children.Add(solo);

                var stopPad = MakeButton("■ Stop pad", false);
                stopPad.ToolTip = "Stop only this sound, leaving other pads playing";
                stopPad.Click += (sender, args) => StopClipPlayback(clip);
                Grid.SetColumn(stopPad, 11);
                row.Children.Add(stopPad);

                var midiLearn = MakeButton(string.IsNullOrWhiteSpace(clip.MidiType) ? "MIDI Learn" : "MIDI " + clip.MidiType + " " + clip.MidiNumber, false);
                midiLearn.ToolTip = "Click to learn a MIDI Note On or Control Change. Right-click to clear the mapping.";
                var midiMenu = new ContextMenu();
                var clearMidi = new MenuItem { Header = "Clear MIDI mapping" };
                clearMidi.Click += (s, e) =>
                {
                    clip.MidiType = null;
                    clip.MidiChannel = 0;
                    clip.MidiNumber = 0;
                    _learningMidiClip = ReferenceEquals(_learningMidiClip, clip) ? null : _learningMidiClip;
                    SaveClips();
                    RenderClips();
                    _status.Text = "MIDI mapping cleared for " + clip.Name + ".";
                };
                midiMenu.Items.Add(clearMidi);
                midiLearn.ContextMenu = midiMenu;
                midiLearn.Click += (s, e) =>
                {
                    if (_midiHandle == IntPtr.Zero) { _status.Text = "Select an available MIDI input device first."; return; }
                    _learningMidiClip = clip;
                    _status.Text = "MIDI learn armed for " + clip.Name + " — send a note or controller movement.";
                };
                Grid.SetColumn(midiLearn, 9);
                row.Children.Add(midiLearn);

                var remove = MakeButton("Remove", false);
                remove.Margin = new Thickness(8, 0, 0, 0);
                remove.Click += (s, e) =>
                {
                    bool cancelledMidiLearn = ReferenceEquals(_learningMidiClip, clip);
                    StopClipPlayback(clip);
                    if (cancelledMidiLearn) CancelMidiLearn("the pad was removed");
                    _clips.Remove(clip);
                    // Duplicated boards intentionally share audio files; delete a file only
                    // after its final board/clip reference has been removed.
                    bool stillReferenced = _clips.Any(other =>
                        string.Equals(other.FilePath, clip.FilePath, StringComparison.OrdinalIgnoreCase));
                    if (!stillReferenced)
                    {
                        try { if (File.Exists(clip.FilePath)) File.Delete(clip.FilePath); } catch { }
                    }
                    SaveClips();
                    RenderClips();
                    _status.Text = cancelledMidiLearn ? "Sound removed. MIDI Learn cancelled." : "Sound removed.";
                };
                Grid.SetColumn(remove, 5);
                row.Children.Add(remove);
                _clipList.Children.Add(row);
            }

            if (visibleClips.Count == 0)
            {
                _clipList.Children.Add(new TextBlock
                {
                    Text = _clips.Count(c => string.Equals(c.BoardName ?? "Default", _currentBoard, StringComparison.OrdinalIgnoreCase)) == 0 ? "This board is empty. Add local sounds or choose another board." : "No sounds match that search.",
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
                if (key == Key.None || key == Key.System || key == Key.LeftCtrl || key == Key.RightCtrl ||
                    key == Key.LeftAlt || key == Key.RightAlt || key == Key.LeftShift || key == Key.RightShift ||
                    key == Key.LWin || key == Key.RWin) return;
                ModifierKeys modifiers = Keyboard.Modifiers;
                if ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift | ModifierKeys.Windows)) == ModifierKeys.None)
                { _status.Text = "Hold Ctrl, Alt, or Shift while pressing the shortcut key."; return; }
                int flags = 0;
                if ((modifiers & ModifierKeys.Alt) != 0) flags |= (int)ModAlt;
                if ((modifiers & ModifierKeys.Control) != 0) flags |= (int)ModControl;
                if ((modifiers & ModifierKeys.Shift) != 0) flags |= (int)ModShift;
                if ((modifiers & ModifierKeys.Windows) != 0) flags |= (int)ModWin;
                foreach (var existing in _clips)
                    if (!ReferenceEquals(existing, _assigningHotkeyClip) && existing.Hotkey == key.ToString() && existing.HotkeyModifiers == flags)
                    { existing.Hotkey = null; existing.HotkeyModifiers = 0; }
                _assigningHotkeyClip.Hotkey = key.ToString();
                _assigningHotkeyClip.HotkeyModifiers = flags;
                string assignedName = _assigningHotkeyClip.Name;
                string chord = FormatHotkey(flags, key.ToString());
                _assigningHotkeyClip = null;
                SaveClips(); RenderClips();
                int activeCount = RefreshGlobalHotkeys();
                _status.Text = activeCount + " global shortcut(s) registered. Windows may reserve some combinations.";
                return;
            }

            if (Keyboard.FocusedElement is TextBox) return;
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            var match = _clips.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.Hotkey) && c.HotkeyModifiers == 0 &&
                string.Equals(c.Hotkey, key.ToString(), StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                e.Handled = true;
                PlayClip(match);
            }
        }

        private static string FormatHotkey(int modifiers, string key)
        {
            var parts = new List<string>();
            if ((modifiers & (int)ModControl) != 0) parts.Add("Ctrl");
            if ((modifiers & (int)ModAlt) != 0) parts.Add("Alt");
            if ((modifiers & (int)ModShift) != 0) parts.Add("Shift");
            if ((modifiers & (int)ModWin) != 0) parts.Add("Win");
            parts.Add(key ?? string.Empty);
            return string.Join("+", parts);
        }

        private void AttachGlobalHotkeys()
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            _hotkeySource = HwndSource.FromHwnd(handle);
            if (_hotkeySource != null) _hotkeySource.AddHook(HandleGlobalHotkeyMessage);
            RefreshGlobalHotkeys();
        }

        private void DetachGlobalHotkeys()
        {
            if (_hotkeySource == null) return;
            foreach (int id in _globalHotkeys.Keys.ToArray()) UnregisterHotKey(_hotkeySource.Handle, id);
            _globalHotkeys.Clear();
            _hotkeySource.RemoveHook(HandleGlobalHotkeyMessage);
            _hotkeySource = null;
        }

        private int RefreshGlobalHotkeys()
        {
            if (_hotkeySource == null) return 0;
            foreach (int id in _globalHotkeys.Keys.ToArray()) UnregisterHotKey(_hotkeySource.Handle, id);
            _globalHotkeys.Clear();
            int nextId = 0x5100;
            foreach (var clip in _clips.Where(x => x != null && !string.IsNullOrWhiteSpace(x.Hotkey) && x.HotkeyModifiers != 0))
            {
                Key parsed;
                if (!Enum.TryParse(clip.Hotkey, true, out parsed)) continue;
                uint vk = (uint)KeyInterop.VirtualKeyFromKey(parsed);
                int id = nextId++;
                if (vk != 0 && RegisterHotKey(_hotkeySource.Handle, id, (uint)clip.HotkeyModifiers | ModNoRepeat, vk)) _globalHotkeys[id] = clip;
            }
            return _globalHotkeys.Count;
        }

        private IntPtr HandleGlobalHotkeyMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmHotkey)
            {
                SoundboardClip clip;
                if (_globalHotkeys.TryGetValue(wParam.ToInt32(), out clip)) { handled = true; PlayClip(clip); }
            }
            return IntPtr.Zero;
        }

        private void RefreshMidiDevices()
        {
            if (_midiDevicePicker == null) return;
            CloseMidiDevice();
            _midiDevicePicker.SelectionChanged -= MidiDeviceSelectionChanged;
            _midiDevicePicker.Items.Clear();
            uint count = midiInGetNumDevs();
            for (uint i = 0; i < count; i++)
            {
                MidiInCaps caps;
                if (midiInGetDevCaps(new IntPtr(i), out caps, (uint)Marshal.SizeOf(typeof(MidiInCaps))) == 0)
                    _midiDevicePicker.Items.Add(new MidiInputDevice { DeviceId = (int)i, Name = caps.ProductName });
            }
            _midiDevicePicker.SelectionChanged += MidiDeviceSelectionChanged;
            if (_midiDevicePicker.Items.Count > 0)
            {
                _midiDevicePicker.SelectedIndex = 0;
                OpenSelectedMidiDevice();
            }
            else _status.Text = "No MIDI input devices detected. Connect a controller and choose Refresh MIDI.";
        }

        private void MidiDeviceSelectionChanged(object sender, SelectionChangedEventArgs e) { OpenSelectedMidiDevice(); }

        private void OpenSelectedMidiDevice()
        {
            if (_midiDevicePicker == null || _midiDevicePicker.SelectedIndex < 0) { CloseMidiDevice(); return; }
            var selectedDevice = _midiDevicePicker.SelectedItem as MidiInputDevice;
            if (selectedDevice == null) { CloseMidiDevice(); return; }
            int deviceId = selectedDevice.DeviceId;
            if (_midiHandle != IntPtr.Zero && _midiDeviceIndex == deviceId) return;
            CloseMidiDevice();
            _midiCallback = HandleMidiInput;
            IntPtr handle;
            uint result = midiInOpen(out handle, (uint)deviceId, _midiCallback, IntPtr.Zero, 0x00030000);
            if (result != 0) { _status.Text = "Could not open MIDI input (Windows error " + result + ")."; return; }
            _midiHandle = handle;
            _midiDeviceIndex = deviceId;
            result = midiInStart(_midiHandle);
            if (result != 0) { CloseMidiDevice(); _status.Text = "Could not start MIDI input (Windows error " + result + ")."; return; }
            _status.Text = "MIDI input active: " + _midiDevicePicker.SelectedItem + ". Use MIDI Learn on a pad.";
        }

        private void CancelMidiLearn(string reason)
        {
            if (_learningMidiClip == null) return;
            string clipName = _learningMidiClip.Name;
            _learningMidiClip = null;
            if (_status != null)
                _status.Text = "MIDI Learn cancelled for " + clipName + " because " + reason + ".";
        }

        private void CloseMidiDevice()
        {
            CancelMidiLearn("the MIDI input device was closed");
            if (_midiHandle != IntPtr.Zero)
            {
                try { midiInStop(_midiHandle); midiInReset(_midiHandle); midiInClose(_midiHandle); } catch { }
                _midiHandle = IntPtr.Zero;
            }
            _midiDeviceIndex = -1;
            _midiCallback = null;
        }

        private void HandleMidiInput(IntPtr handle, uint message, IntPtr instance, IntPtr param1, IntPtr param2)
        {
            if (message != MidiInData) return;
            int packed = param1.ToInt32();
            int status = packed & 0xFF;
            int data1 = (packed >> 8) & 0x7F;
            int data2 = (packed >> 16) & 0x7F;
            int command = status & 0xF0;
            int channel = status & 0x0F;
            string type = command == 0x90 && data2 > 0 ? "Note" : command == 0xB0 ? "CC" : null;
            if (type == null) return;
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            try
            {
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    // Ignore messages queued by a MIDI device that has since been closed or replaced.
                    if (_midiHandle == IntPtr.Zero || _midiHandle != handle) return;
                    if (_learningMidiClip != null)
                {
                    _learningMidiClip.MidiType = type;
                    _learningMidiClip.MidiChannel = channel;
                    _learningMidiClip.MidiNumber = data1;
                    string learned = _learningMidiClip.Name;
                    _learningMidiClip = null;
                    SaveClips();
                    RenderClips();
                    _status.Text = "Mapped MIDI " + type + " " + data1 + " (channel " + (channel + 1) + ") to " + learned + ".";
                    return;
                }
                var mappedClips = _clips.Where(x => x != null && string.Equals(x.MidiType, type, StringComparison.OrdinalIgnoreCase)
                    && x.MidiChannel == channel && x.MidiNumber == data1
                    && string.Equals(x.BoardName ?? "Default", _currentBoard, StringComparison.OrdinalIgnoreCase)).ToList();
                int triggerVelocity = type == "Note" ? (int)Math.Round(data2 * 100.0 / 127.0) : 100;
                    foreach (var mappedClip in mappedClips) PlayClip(mappedClip, triggerVelocity);
                }));
            }
            catch (InvalidOperationException)
            {
                // The window dispatcher can shut down while Windows is delivering a final MIDI message.
            }
        }

        private static int GetClipVolume(SoundboardClip clip)
        {
            return clip == null || !clip.VolumePercent.HasValue ? 100 : Math.Max(0, Math.Min(100, clip.VolumePercent.Value));
        }

        private VoiceRouteSettings LoadVoiceRouteSettings()
        {
            try
            {
                if (File.Exists(VoiceSettingsPath))
                {
                    using (var stream = File.OpenRead(VoiceSettingsPath))
                    {
                        var serializer = new DataContractJsonSerializer(typeof(VoiceRouteSettings));
                        return serializer.ReadObject(stream) as VoiceRouteSettings;
                    }
                }
            }
            catch { }
            return new VoiceRouteSettings { Monitor = true, MonitorLevelPercent = 100, StreamLevelPercent = 100 };
        }

        private static int FindOutputDevice(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return -1;
            try
            {
                for (int i = 0; i < WaveOut.DeviceCount; i++)
                    if (string.Equals(WaveOut.GetCapabilities(i).ProductName, name, StringComparison.OrdinalIgnoreCase))
                        return i;
            }
            catch { }
            return -2;
        }

        private List<SoundRoute> GetSoundRoutes(SoundboardClip clip, VoiceRouteSettings settings)
        {
            var routes = new List<SoundRoute>();
            string choice = string.IsNullOrWhiteSpace(clip.Route) ? "Both" : clip.Route;
            bool wantsHeadphones = choice == "Both" || choice == "Headphones";
            bool wantsStream = choice == "Both" || choice == "Stream";
            if (wantsHeadphones && settings.Monitor)
            {
                int device = FindOutputDevice(settings.OutputDevice);
                if (device >= -1)
                    routes.Add(new SoundRoute
                    {
                        DeviceNumber = device,
                        Gain = Math.Max(0, Math.Min(100, settings.MonitorLevelPercent == 0 ? 100 : settings.MonitorLevelPercent)) / 100.0,
                        Name = "Headphones"
                    });
            }
            if (wantsStream && settings.StreamEnabled && !settings.StreamMuted && !string.IsNullOrWhiteSpace(settings.StreamDevice))
            {
                int device = FindOutputDevice(settings.StreamDevice);
                var existing = routes.FirstOrDefault(r => r.DeviceNumber == device);
                if (device >= -1 && existing == null)
                    routes.Add(new SoundRoute
                    {
                        DeviceNumber = device,
                        Gain = Math.Max(0, Math.Min(100, settings.StreamLevelPercent == 0 ? 100 : settings.StreamLevelPercent)) / 100.0,
                        Name = "Stream"
                    });
            }
            return routes;
        }

        private void RemovePlayback(WaveOutEvent player)
        {
            if (player == null) return;
            try { player.Stop(); } catch { }
            try { player.Dispose(); } catch { }
            MediaFoundationReader reader;
            if (_playerReaders.TryGetValue(player, out reader))
            {
                try { reader.Dispose(); } catch { }
                _playerReaders.Remove(player);
            }
            _playerClips.Remove(player);
            _playerBusGains.Remove(player);
            _playerVelocityGains.Remove(player);
            _playbackStartedUtc.Remove(player);
            _players.Remove(player);
            if (_players.Count == 0 && _fadeTimer != null) _fadeTimer.Stop();
        }

        private void PlayClip(SoundboardClip clip, int velocityPercent = 100)
        {
            if (clip == null || !File.Exists(clip.FilePath)) return;
            double velocityGain = Math.Max(0.0, Math.Min(100, velocityPercent)) / 100.0;
            if (velocityGain <= 0.0) return;
            var created = new List<WaveOutEvent>();
            try
            {
                var settings = LoadVoiceRouteSettings();
                var routes = GetSoundRoutes(clip, settings);
                if (routes.Count == 0)
                {
                    _status.Text = "No active output for this pad. Enable its Headphones or Stream route in Voice Lab.";
                    return;
                }

                while (_players.Count + routes.Count > 24 && _players.Count > 0)
                    RemovePlayback(_players[0]);

                foreach (var route in routes)
                {
                    MediaFoundationReader reader = null;
                    WaveOutEvent player = null;
                    try
                    {
                        reader = new MediaFoundationReader(clip.FilePath);
                        player = new WaveOutEvent { DeviceNumber = route.DeviceNumber, DesiredLatency = 90, NumberOfBuffers = 3 };
                        player.Init(reader);
                        var activePlayer = player;
                        _players.Add(activePlayer);
                        _playerClips[activePlayer] = clip;
                        _playerReaders[activePlayer] = reader;
                        _playerBusGains[activePlayer] = route.Gain;
                        _playerVelocityGains[activePlayer] = velocityGain;
                        _playbackStartedUtc[activePlayer] = DateTime.UtcNow;
                        activePlayer.PlaybackStopped += (s, e) => Dispatcher.BeginInvoke((Action)(() =>
                        {
                            // StopPlayback/RemovePlayback can trigger this event while disposing.
                            // Ignore the queued callback once this player has already been removed.
                            if (!_players.Contains(activePlayer)) return;
                            if (clip.Loop && e.Exception == null)
                            {
                                MediaFoundationReader loopReader;
                                if (_playerReaders.TryGetValue(activePlayer, out loopReader))
                                {
                                    try
                                    {
                                        loopReader.Position = 0;
                                        _playbackStartedUtc[activePlayer] = DateTime.UtcNow;
                                        activePlayer.Play();
                                        if (_fadeTimer != null && !_fadeTimer.IsEnabled) _fadeTimer.Start();
                                        return;
                                    }
                                    catch { }
                                }
                            }
                            RemovePlayback(activePlayer);
                            if (_status != null) _status.Text = _players.Count == 0 ? "Ready" : _players.Count + " sound output(s) playing";
                        }));
                        created.Add(activePlayer);
                        reader = null;
                        player = null;
                        UpdatePlayerVolume(activePlayer, clip);
                        activePlayer.Play();
                    }
                    finally
                    {
                        if (player != null)
                        {
                            try { player.Dispose(); } catch { }
                        }
                        if (reader != null)
                        {
                            try { reader.Dispose(); } catch { }
                        }
                    }
                }
                if (_fadeTimer != null && !_fadeTimer.IsEnabled) _fadeTimer.Start();
                _status.Text = "Playing: " + clip.Name + " • " + string.Join(" + ", routes.Select(r => r.Name));
            }
            catch (Exception ex)
            {
                foreach (var player in created.ToArray()) RemovePlayback(player);
                _status.Text = "Could not route " + clip.Name + ": " + ex.Message;
            }
        }


        private void UpdatePlayerVolume(WaveOutEvent player, SoundboardClip clip)
        {
            if (player == null || clip == null) return;
            double busGain = _playerBusGains.ContainsKey(player) ? _playerBusGains[player] : 1.0;
            double velocityGain = _playerVelocityGains.ContainsKey(player) ? _playerVelocityGains[player] : 1.0;
            bool anySolo = _clips.Any(c => c.Solo);
            bool soloMuted = anySolo && !clip.Solo;
            double gain = clip.Muted || soloMuted ? 0.0 : _volume.Value / 100.0 * GetClipVolume(clip) / 100.0 * busGain * velocityGain;
            double fade = 1.0;
            DateTime started;
            if (clip.FadeInMs > 0 && _playbackStartedUtc.TryGetValue(player, out started))
                fade = Math.Min(fade, Math.Max(0.0, Math.Min(1.0,
                    (DateTime.UtcNow - started).TotalMilliseconds / clip.FadeInMs)));
            MediaFoundationReader reader;
            if (clip.FadeOutMs > 0 && _playerReaders.TryGetValue(player, out reader))
            {
                try
                {
                    if (reader.TotalTime > TimeSpan.Zero)
                    {
                        double remaining = (reader.TotalTime - reader.CurrentTime).TotalMilliseconds;
                        if (remaining <= clip.FadeOutMs)
                            fade = Math.Min(fade, Math.Max(0.0, Math.Min(1.0, remaining / clip.FadeOutMs)));
                    }
                }
                catch { }
            }
            try { player.Volume = (float)Math.Max(0.0, Math.Min(1.0, gain * fade)); } catch { }
        }

        private void UpdatePlaybackFades()
        {
            foreach (var pair in _playerClips.ToArray())
                UpdatePlayerVolume(pair.Key, pair.Value);
            if (_players.Count == 0 && _fadeTimer != null) _fadeTimer.Stop();
        }

        private void StopClipPlayback(SoundboardClip clip)
        {
            if (clip == null) return;
            var matching = _playerClips.Where(pair => ReferenceEquals(pair.Value, clip)).Select(pair => pair.Key).ToArray();
            foreach (var player in matching) RemovePlayback(player);
            if (_status != null) _status.Text = matching.Length == 0
                ? "This pad is not playing."
                : "Stopped " + clip.Name + " (" + matching.Length + " output(s)).";
        }

        private void StopPlayback()
        {
            foreach (var player in _players.ToArray())
                RemovePlayback(player);
            if (_status != null) _status.Text = "Ready";
        }


        private void ExportCurrentBoard()
        {
            var clips = _clips.Where(c => string.Equals(c.BoardName ?? "Default", _currentBoard, StringComparison.OrdinalIgnoreCase) && File.Exists(c.FilePath)).ToList();
            if (clips.Count == 0)
            {
                _status.Text = "This board has no available audio files to export.";
                return;
            }

            var dialog = new SaveFileDialog
            {
                Title = "Export Wicked Music soundboard",
                Filter = "Wicked Music soundboard (*.wickedboard)|*.wickedboard|ZIP archive (*.zip)|*.zip",
                AddExtension = true,
                DefaultExt = ".wickedboard",
                FileName = MakeSafeFileName(_currentBoard) + ".wickedboard"
            };
            if (dialog.ShowDialog(this) != true) return;

            string temporaryPath = dialog.FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var manifest = new SoundboardExportManifest
                {
                    BoardName = _currentBoard,
                    Clips = new List<SoundboardExportClip>()
                };
                using (var file = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    using (var archive = new ZipArchive(file, ZipArchiveMode.Create, true))
                    {
                        int index = 0;
                        foreach (var clip in clips)
                        {
                            string ext = Path.GetExtension(clip.FilePath).ToLowerInvariant();
                            if (ext != ".wav" && ext != ".mp3" && ext != ".wma") continue;
                            string entryName = "audio/" + index.ToString("D4") + ext;
                            var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
                            using (var input = File.OpenRead(clip.FilePath))
                            using (var output = entry.Open()) input.CopyTo(output);
                            manifest.Clips.Add(new SoundboardExportClip
                            {
                                Name = clip.Name,
                                FileName = entryName,
                                VolumePercent = clip.VolumePercent,
                                Route = clip.Route,
                                FadeInMs = clip.FadeInMs,
                                FadeOutMs = clip.FadeOutMs,
                                Loop = clip.Loop,
                                Muted = clip.Muted,
                                Solo = clip.Solo,
                                MidiType = clip.MidiType,
                                MidiChannel = clip.MidiChannel,
                                MidiNumber = clip.MidiNumber
                            });
                            index++;
                        }
                        var manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
                        using (var output = manifestEntry.Open())
                        {
                            var serializer = new DataContractJsonSerializer(typeof(SoundboardExportManifest));
                            serializer.WriteObject(output, manifest);
                        }
                    }
                    file.Flush(true);
                }

                // Replace the destination only after the complete archive has been closed and flushed.
                if (File.Exists(dialog.FileName))
                    File.Replace(temporaryPath, dialog.FileName, null);
                else
                    File.Move(temporaryPath, dialog.FileName);

                _status.Text = "Exported " + manifest.Clips.Count + " sound(s) to " + Path.GetFileName(dialog.FileName) + ".";
            }
            catch (Exception ex)
            {
                try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch { }
                _status.Text = "Could not export board: " + ex.Message;
            }
        }

        private void ImportBoard()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Import Wicked Music soundboard",
                Filter = "Wicked Music soundboard (*.wickedboard;*.zip)|*.wickedboard;*.zip|All files (*.*)|*.*",
                Multiselect = false
            };
            if (dialog.ShowDialog(this) != true) return;

            var createdFiles = new List<string>();
            int originalClipCount = _clips.Count;
            int originalBoardCount = _boards.Count;
            string originalBoardName = _currentBoard;
            try
            {
                SoundboardExportManifest manifest;
                using (var file = File.OpenRead(dialog.FileName))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Read, false))
                {
                    var manifestEntry = archive.GetEntry("manifest.json");
                    if (manifestEntry == null || manifestEntry.Length > 1024 * 1024)
                        throw new InvalidDataException("The soundboard manifest is missing or too large.");
                    using (var input = manifestEntry.Open())
                    {
                        var serializer = new DataContractJsonSerializer(typeof(SoundboardExportManifest));
                        manifest = serializer.ReadObject(input) as SoundboardExportManifest;
                    }
                    if (manifest == null || manifest.Clips == null || manifest.Clips.Count == 0 || manifest.Clips.Count > 500)
                        throw new InvalidDataException("The soundboard manifest contains no clips or exceeds the 500-clip limit.");

                    string boardName = (manifest.BoardName ?? "Imported Board").Trim();
                    if (string.IsNullOrWhiteSpace(boardName)) boardName = "Imported Board";
                    if (boardName.Length > 32) boardName = boardName.Substring(0, 32);
                    string uniqueBoardName = boardName;
                    int suffix = 2;
                    while (_boards.Contains(uniqueBoardName, StringComparer.OrdinalIgnoreCase))
                    {
                        string ending = " (" + suffix++ + ")";
                        uniqueBoardName = boardName.Substring(0, Math.Min(boardName.Length, 32 - ending.Length)) + ending;
                    }

                    long totalBytes = 0;
                    long copiedTotalBytes = 0;
                    var pending = new List<SoundboardClip>();
                    foreach (var item in manifest.Clips)
                    {
                        if (item == null || string.IsNullOrWhiteSpace(item.FileName))
                            throw new InvalidDataException("A sound entry is missing its audio filename.");
                        string entryName = item.FileName.Replace('\\', '/');
                        string ext = Path.GetExtension(entryName).ToLowerInvariant();
                        string relativeName = entryName.StartsWith("audio/", StringComparison.Ordinal) ? entryName.Substring(6) : string.Empty;
                        if (string.IsNullOrWhiteSpace(relativeName) || relativeName.Contains("/") || relativeName.Contains("\\") ||
                            relativeName.IndexOf("..", StringComparison.Ordinal) >= 0 || relativeName.Contains(":") ||
                            (ext != ".wav" && ext != ".mp3" && ext != ".wma"))
                            throw new InvalidDataException("The archive contains an unsupported or unsafe audio path.");
                        var entry = archive.GetEntry(entryName);
                        if (entry == null || entry.Length <= 0 || entry.Length > 100L * 1024L * 1024L)
                            throw new InvalidDataException("An audio file is missing, empty, or larger than 100 MB.");
                        totalBytes += entry.Length;
                        if (totalBytes > 500L * 1024L * 1024L)
                            throw new InvalidDataException("The soundboard archive exceeds the 500 MB import limit.");

                        string destination = Path.Combine(SoundDir, Guid.NewGuid().ToString("N") + ext);
                        long copiedBytes = 0;
                        byte[] buffer = new byte[81920];
                        using (var input = entry.Open())
                        using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            // Track only after CreateNew succeeds, then clean up any partial extraction on failure.
                            createdFiles.Add(destination);
                            int read;
                            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                copiedBytes += read;
                                copiedTotalBytes += read;
                                if (copiedBytes > 100L * 1024L * 1024L ||
                                    copiedTotalBytes > 500L * 1024L * 1024L)
                                    throw new InvalidDataException("The decompressed soundboard audio exceeds the import size limit.");
                                output.Write(buffer, 0, read);
                            }
                        }
                        if (copiedBytes != entry.Length)
                            throw new InvalidDataException("An audio entry's extracted size does not match its archive metadata.");
                        string cleanName = string.IsNullOrWhiteSpace(item.Name) ? Path.GetFileNameWithoutExtension(entryName) : item.Name.Trim();
                        if (cleanName.Length > 80) cleanName = cleanName.Substring(0, 80);
                        string route = item.Route == "Headphones" || item.Route == "Stream" ? item.Route : "Both";
                        pending.Add(new SoundboardClip
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            Name = cleanName,
                            FilePath = destination,
                            BoardName = uniqueBoardName,
                            VolumePercent = item.VolumePercent.HasValue ? (int?)Math.Max(0, Math.Min(100, item.VolumePercent.Value)) : null,
                            Route = route,
                            FadeInMs = Math.Max(0, Math.Min(2000, item.FadeInMs)),
                            FadeOutMs = Math.Max(0, Math.Min(2000, item.FadeOutMs)),
                            Loop = item.Loop,
                            Muted = item.Muted,
                            Solo = item.Solo,
                            // Only accept MIDI message types and channel ranges understood by this player.
                            MidiType = string.Equals(item.MidiType, "Note", StringComparison.OrdinalIgnoreCase) ? "Note"
                                : string.Equals(item.MidiType, "CC", StringComparison.OrdinalIgnoreCase) ? "CC" : null,
                            MidiChannel = Math.Max(0, Math.Min(15, item.MidiChannel)),
                            MidiNumber = Math.Max(0, Math.Min(127, item.MidiNumber)),
                            Hotkey = null
                        });
                    }

                    _boards.Add(uniqueBoardName);
                    _clips.AddRange(pending);
                    _currentBoard = uniqueBoardName;
                    _boardPicker.ItemsSource = null;
                    _boardPicker.ItemsSource = _boards;
                    _boardPicker.SelectedItem = uniqueBoardName;
                    if (!SaveClips())
                        throw new IOException("The imported board could not be saved. The existing soundboard library was left unchanged.");
                    RenderClips();
                    createdFiles.Clear();
                    _status.Text = "Imported " + pending.Count + " sound(s) into board \"" + uniqueBoardName + "\". Keyboard shortcuts were left unassigned to avoid conflicts.";
                }
            }
            catch (Exception ex)
            {
                if (_clips.Count > originalClipCount)
                    _clips.RemoveRange(originalClipCount, _clips.Count - originalClipCount);
                if (_boards.Count > originalBoardCount)
                    _boards.RemoveRange(originalBoardCount, _boards.Count - originalBoardCount);
                _currentBoard = originalBoardName;
                if (_boardPicker != null)
                {
                    _boardPicker.ItemsSource = null;
                    _boardPicker.ItemsSource = _boards;
                    _boardPicker.SelectedItem = _currentBoard;
                }
                foreach (string path in createdFiles)
                    try { if (File.Exists(path)) File.Delete(path); } catch { }
                _status.Text = "Could not import board: " + ex.Message;
            }
        }

        private static string MakeSafeFileName(string value)
        {
            string safe = value ?? "Soundboard";
            foreach (char invalid in Path.GetInvalidFileNameChars()) safe = safe.Replace(invalid, '_');
            return string.IsNullOrWhiteSpace(safe) ? "Soundboard" : safe;
        }


        private void DuplicateCurrentBoard()
        {
            string original = _currentBoard ?? "Default";
            string baseName = original + " Copy";
            string name = baseName;
            int suffix = 2;
            while (_boards.Contains(name, StringComparer.OrdinalIgnoreCase))
                name = baseName + " " + suffix++;

            var originals = _clips.Where(clip =>
                string.Equals(clip.BoardName ?? "Default", original, StringComparison.OrdinalIgnoreCase)).ToList();
            _boards.Add(name);
            foreach (var clip in originals)
            {
                _clips.Add(new SoundboardClip
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = clip.Name,
                    FilePath = clip.FilePath,
                    Hotkey = null,
                    BoardName = name,
                    VolumePercent = clip.VolumePercent,
                    Route = clip.Route,
                    FadeInMs = clip.FadeInMs,
                    FadeOutMs = clip.FadeOutMs,
                    Loop = clip.Loop,
                    Muted = clip.Muted,
                    Solo = clip.Solo,
                    MidiType = clip.MidiType,
                    MidiChannel = clip.MidiChannel,
                    MidiNumber = clip.MidiNumber
                });
            }
            _currentBoard = name;
            if (_boardPicker != null)
            {
                _boardPicker.ItemsSource = null;
                _boardPicker.ItemsSource = _boards;
                _boardPicker.SelectedItem = name;
            }
            SaveClips();
            RenderClips();
            _status.Text = "Duplicated " + originals.Count + " sound(s) into \"" + name +
                "\". Audio is shared safely; shortcuts were left unassigned.";
        }

        private void CreateBoard()
        {
            string name = (_newBoardName == null ? string.Empty : _newBoardName.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name)) { _status.Text = "Enter a board name first."; return; }
            if (name.Length > 32) name = name.Substring(0, 32);
            if (_boards.Contains(name, StringComparer.OrdinalIgnoreCase)) { _status.Text = "A board with that name already exists."; return; }
            _boards.Add(name);
            _currentBoard = name;
            _boardPicker.ItemsSource = null;
            _boardPicker.ItemsSource = _boards;
            _boardPicker.SelectedItem = name;
            _newBoardName.Clear();
            SaveClips();
            RenderClips();
            _status.Text = "Created board: " + name;
        }

        private void RenameCurrentBoard()
        {
            if (string.Equals(_currentBoard, "Default", StringComparison.OrdinalIgnoreCase))
            {
                _status.Text = "The Default board is protected and cannot be renamed.";
                return;
            }
            string name = (_newBoardName == null ? string.Empty : _newBoardName.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name)) { _status.Text = "Enter the new board name first."; return; }
            if (name.Length > 32) name = name.Substring(0, 32);
            if (_boards.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                _status.Text = "A board with that name already exists.";
                return;
            }

            string oldName = _currentBoard;
            for (int i = 0; i < _clips.Count; i++)
                if (string.Equals(_clips[i].BoardName ?? "Default", oldName, StringComparison.OrdinalIgnoreCase))
                    _clips[i].BoardName = name;
            int boardIndex = _boards.FindIndex(b => string.Equals(b, oldName, StringComparison.OrdinalIgnoreCase));
            if (boardIndex >= 0) _boards[boardIndex] = name;
            _currentBoard = name;
            _boardPicker.ItemsSource = null;
            _boardPicker.ItemsSource = _boards;
            _boardPicker.SelectedItem = name;
            _newBoardName.Clear();
            SaveClips();
            RenderClips();
            _status.Text = "Renamed board to " + name + ". Audio files were left untouched.";
        }

        private void DeleteCurrentBoard()
        {
            if (string.Equals(_currentBoard, "Default", StringComparison.OrdinalIgnoreCase))
            {
                _status.Text = "The Default board is protected and cannot be deleted.";
                return;
            }
            var answer = MessageBox.Show(
                "Delete the board '" + _currentBoard + "'? Its sounds will be moved to Default. No audio files will be deleted.",
                "Delete soundboard", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes) return;

            string removedName = _currentBoard;
            foreach (var clip in _clips)
                if (string.Equals(clip.BoardName ?? "Default", removedName, StringComparison.OrdinalIgnoreCase))
                    clip.BoardName = "Default";
            _boards.RemoveAll(b => string.Equals(b, removedName, StringComparison.OrdinalIgnoreCase));
            if (!_boards.Contains("Default", StringComparer.OrdinalIgnoreCase)) _boards.Insert(0, "Default");
            _currentBoard = "Default";
            _boardPicker.ItemsSource = null;
            _boardPicker.ItemsSource = _boards;
            _boardPicker.SelectedItem = "Default";
            SaveClips();
            RenderClips();
            _status.Text = "Deleted board. Its sounds were moved to Default; audio files were preserved.";
        }

        private void EnsureStarterSounds()
        {
            var starters = new[]
            {
                new { Id = "wicked_click", Name = "Wicked UI Click", Start = 1150.0, End = 820.0, Ms = 65, Wave = 0, Noise = 0.0 },
                new { Id = "wicked_confirm", Name = "Wicked Confirm", Start = 660.0, End = 990.0, Ms = 240, Wave = 0, Noise = 0.0 },
                new { Id = "wicked_error", Name = "Retro Error Buzz", Start = 145.0, End = 95.0, Ms = 330, Wave = 1, Noise = 0.04 },
                new { Id = "wicked_coin", Name = "Arcade Coin", Start = 520.0, End = 1480.0, Ms = 210, Wave = 0, Noise = 0.0 },
                new { Id = "wicked_laser", Name = "Sci-Fi Laser", Start = 1250.0, End = 85.0, Ms = 390, Wave = 2, Noise = 0.12 },
                new { Id = "wicked_power", Name = "Power Up", Start = 180.0, End = 1700.0, Ms = 620, Wave = 0, Noise = 0.0 },
                new { Id = "wicked_glitch", Name = "Digital Glitch", Start = 780.0, End = 180.0, Ms = 260, Wave = 4, Noise = 0.55 },
                new { Id = "wicked_alarm", Name = "Warning Pulse", Start = 520.0, End = 520.0, Ms = 520, Wave = 1, Noise = 0.0 }
            };
            foreach (var item in starters)
            {
                if (_clips.Any(c => c.Id == item.Id)) continue;
                string path = Path.Combine(SoundDir, item.Id + ".wav");
                try
                {
                    if (!File.Exists(path)) WriteSyntheticWave(path, item.Start, item.End, item.Ms, item.Wave, item.Noise);
                    _clips.Add(new SoundboardClip { Id = item.Id, Name = item.Name, FilePath = path, BoardName = "Default" });
                }
                catch { }
            }
            if (!_boards.Contains("Default", StringComparer.OrdinalIgnoreCase)) _boards.Insert(0, "Default");
        }

        private static void WriteSyntheticWave(string path, double startHz, double endHz, int durationMs, int waveform, double noiseMix)
        {
            const int sampleRate = 22050;
            int samples = Math.Max(1, sampleRate * durationMs / 1000);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + samples * 2);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(sampleRate);
                writer.Write(sampleRate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                writer.Write(samples * 2);
                double phase = 0;
                for (int i = 0; i < samples; i++)
                {
                    double progress = i / (double)samples;
                    double freq = startHz + (endHz - startHz) * progress;
                    phase += 2.0 * Math.PI * freq / sampleRate;
                    double sine = Math.Sin(phase);
                    double signal = waveform == 1 ? (sine >= 0 ? 1.0 : -1.0)
                        : waveform == 2 ? (2.0 * (phase / (2.0 * Math.PI) - Math.Floor(phase / (2.0 * Math.PI) + 0.5)))
                        : waveform == 4 ? Math.Sin(i * 12.9898) * 0.7
                        : sine;
                    double noise = Math.Sin(i * 78.233) * Math.Sin(i * 0.1237);
                    signal = signal * (1.0 - noiseMix) + noise * noiseMix;
                    double attack = Math.Min(1.0, i / (sampleRate * 0.008));
                    double decay = Math.Pow(Math.Max(0.0, 1.0 - progress), 1.65);
                    double envelope = attack * decay;
                    short sample = (short)(Math.Max(-1.0, Math.Min(1.0, signal * envelope * 0.78)) * short.MaxValue);
                    writer.Write(sample);
                }
            }
        }
    }
}