using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Rectangle = System.Windows.Shapes.Rectangle;
using Ellipse = System.Windows.Shapes.Ellipse;
using System.Windows.Threading;
using Microsoft.Win32;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Forms = System.Windows.Forms;

namespace Vesper
{
    // User-selectable skins, backgrounds, accent colors, and procedural overlay VFX.
    public sealed class ClassicOverlayWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly Func<Track> _getTrack;
        private readonly Func<double> _getPosition;
        private readonly Func<double> _getDuration;
        private readonly Func<bool> _getIsPlaying;
        private readonly Func<int> _getVolume;
        private readonly Action _playPause;
        private readonly Action _previous;
        private readonly Action _next;
        private readonly Action<double> _seek;
        private readonly Action<int> _setVolume;
        private readonly Action _restoreStudio;
        private readonly DispatcherTimer _timer;
        private TextBlock _title;
        private TextBlock _artist;
        private TextBlock _elapsed;
        private TextBlock _duration;
        private TextBlock _playButtonText;
        private Slider _position;
        private Slider _volume;
        private ComboBox _skinPicker;
        private Border _frame;
        private Grid _content;
        private Canvas _fxCanvas;
        private Image _backgroundImage;
        private readonly List<Rectangle> _spectrumBars = new List<Rectangle>();
        private DispatcherTimer _fxTimer;
        private double _fxPhase;
        private readonly AudioReactiveCapture _audioReactive = new AudioReactiveCapture();
        private ComboBox _fxModePicker;
        private readonly List<Ellipse> _fxRings = new List<Ellipse>();
        private static readonly string[] EffectModes = { "Spectrum", "Orbit Rings", "Neon Wave", "Pulse Grid", "Digital Rain" };
        private bool _syncing;
        private bool _seeking;
        private bool _windowShade;
        private double _expandedHeight = 154;

        private static readonly string[] SkinNames =
        {
            "Winamp 2", "Windows Media Player 10", "iPod Classic", "Windows 95", "Carbon",
            "Matrix Terminal", "Cyberpunk Neon", "Synthwave Sunset", "Vaporwave", "Arctic Ice",
            "Blood Moon", "Toxic Waste", "Ocean Deep", "Royal Purple", "Rose Gold",
            "Amber CRT", "Solarized Light", "Midnight Blue", "Sakura", "Dracula",
            "Nord Frost", "Forest Green", "Lava Flow", "Monochrome", "Retro Beige",
            "Electric Blue", "Ghost White", "Pumpkin Spice", "Emerald City", "Chrome Silver",
            "Deep Space", "Miami Vice", "Raspberry", "Golden Hour", "Terminal Amber",
            "Holographic Prism", "Cyber Sakura", "Acid Reactor", "Glacier", "Voidwalker",
            "Inferno", "Digital Ocean", "Royal Blood", "Cotton Candy", "Stealth Ops",
            "Neon Circuit", "Copperhead", "Moonlight", "Aurora Borealis", "Tactical Green"
        };

        public ClassicOverlayWindow(
            AppSettings settings,
            Func<Track> getTrack,
            Func<double> getPosition,
            Func<double> getDuration,
            Func<bool> getIsPlaying,
            Func<int> getVolume,
            Action playPause,
            Action previous,
            Action next,
            Action<double> seek,
            Action<int> setVolume,
            Action restoreStudio)
        {
            _settings = settings ?? new AppSettings();
            _getTrack = getTrack;
            _getPosition = getPosition;
            _getDuration = getDuration;
            _getIsPlaying = getIsPlaying;
            _getVolume = getVolume;
            _playPause = playPause;
            _previous = previous;
            _next = next;
            _seek = seek;
            _setVolume = setVolume;
            _restoreStudio = restoreStudio;

            Title = "Wicked Music Classic Overlay";
            Width = 620;
            Height = _expandedHeight;
            MinWidth = 340;
            MaxWidth = 760;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = true;
            Topmost = _settings.ClassicOverlayAlwaysOnTop;
            Opacity = Clamp(_settings.ClassicOverlayOpacity, 0.45, 1.0);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            BuildInterface();
            ApplySkin(_settings.ClassicOverlaySkin);

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += (s, e) => RefreshPlaybackState();
            _fxTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
            _fxTimer.Tick += (s, e) => RenderEffects();
            Loaded += (s, e) => { RefreshPlaybackState(); _timer.Start(); if (_settings.ClassicOverlayEffectsEnabled) { _audioReactive.Start(); _fxTimer.Start(); } LoadCustomBackground(); };
            Closed += (s, e) => { _timer.Stop(); _fxTimer.Stop(); _audioReactive.Dispose(); };
        }

        private void BuildInterface()
        {
            _frame = new Border { CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(2), Padding = new Thickness(8), SnapsToDevicePixels = true, ClipToBounds = true };
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(25) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var header = new Grid { Margin = new Thickness(0, 0, 0, 5), Cursor = Cursors.SizeAll };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var brand = new TextBlock { Text = "WICKED MUSIC  //  CLASSIC DECK", FontFamily = new FontFamily("Consolas"), FontSize = 10, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            header.Children.Add(brand);
            var headerActions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var backgroundButton = MakeButton("BG", 28, 19);
            backgroundButton.ToolTip = "Choose a custom background picture";
            backgroundButton.Click += (s, e) => ChooseBackground();
            headerActions.Children.Add(backgroundButton);
            var colorButton = MakeButton("CLR", 30, 19);
            colorButton.ToolTip = "Choose a custom accent color";
            colorButton.Click += (s, e) => ChooseAccentColor();
            headerActions.Children.Add(colorButton);
            _fxModePicker = new ComboBox { Width = 104, Height = 21, FontSize = 10, Margin = new Thickness(0, 0, 4, 0), ItemsSource = EffectModes, SelectedItem = string.IsNullOrWhiteSpace(_settings.ClassicOverlayEffectMode) ? "Spectrum" : _settings.ClassicOverlayEffectMode };
            _fxModePicker.SelectionChanged += (s, e) => { if (_fxModePicker.SelectedItem == null) return; _settings.ClassicOverlayEffectMode = _fxModePicker.SelectedItem.ToString(); SettingsStore.Save(_settings); RenderEffects(); };
            headerActions.Children.Add(_fxModePicker);
            var effectsButton = MakeButton(_settings.ClassicOverlayEffectsEnabled ? "FX ON" : "FX OFF", 44, 19);
            effectsButton.ToolTip = "Toggle animated effects; Spectrum reacts to the Windows default audio output (all apps)";
            effectsButton.Click += (s, e) =>
            {
                _settings.ClassicOverlayEffectsEnabled = !_settings.ClassicOverlayEffectsEnabled;
                SettingsStore.Save(_settings);
                effectsButton.Content = new TextBlock { Text = _settings.ClassicOverlayEffectsEnabled ? "FX ON" : "FX OFF", FontFamily = new FontFamily("Consolas"), FontWeight = FontWeights.Bold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                if (_settings.ClassicOverlayEffectsEnabled) { _audioReactive.Start(); _fxTimer.Start(); }
                else { _fxTimer.Stop(); _audioReactive.Stop(); foreach (var bar in _spectrumBars) bar.Height = 0; }
            };
            headerActions.Children.Add(effectsButton);
            _skinPicker = new ComboBox { Width = 145, Height = 21, FontSize = 10, Margin = new Thickness(0, 0, 5, 0), ItemsSource = SkinNames.Concat(CreatorStudioStore.LoadSkins().Select(x => "Custom: " + x.Name)).ToList() };
            _skinPicker.SelectionChanged += (s, e) =>
            {
                if (_skinPicker.SelectedItem == null) return;
                _settings.ClassicOverlaySkin = _skinPicker.SelectedItem.ToString();
                SettingsStore.Save(_settings);
                ApplySkin(_settings.ClassicOverlaySkin);
            };
            headerActions.Children.Add(_skinPicker);
            var pin = new CheckBox { Content = "PIN", FontFamily = new FontFamily("Consolas"), FontSize = 9, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), IsChecked = _settings.ClassicOverlayAlwaysOnTop };
            pin.Checked += (s, e) => SetPinned(true);
            pin.Unchecked += (s, e) => SetPinned(false);
            headerActions.Children.Add(pin);
            var shade = MakeButton("—", 25, 19);
            shade.ToolTip = "Windowshade";
            shade.Click += (s, e) => ToggleWindowShade();
            headerActions.Children.Add(shade);
            var restore = MakeButton("↗", 25, 19);
            restore.ToolTip = "Open Wicked Music studio";
            restore.Click += (s, e) => _restoreStudio();
            headerActions.Children.Add(restore);
            var close = MakeButton("×", 25, 19);
            close.ToolTip = "Close overlay";
            close.Click += (s, e) => Close();
            headerActions.Children.Add(close);
            Grid.SetColumn(headerActions, 1);
            header.Children.Add(headerActions);
            header.MouseLeftButtonDown += (s, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed) DragMove();
            };
            _backgroundImage = new Image { Stretch = Stretch.UniformToFill, Opacity = 0.38, IsHitTestVisible = false };
            root.Children.Add(_backgroundImage);
            _fxCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
            for (int i = 0; i < 32; i++) { var bar = new Rectangle { RadiusX = 2, RadiusY = 2, Opacity = 0.72, Height = 0 }; _spectrumBars.Add(bar); _fxCanvas.Children.Add(bar); }
            for (int i = 0; i < 5; i++) { var ring = new Ellipse { StrokeThickness = 2, Fill = Brushes.Transparent, Opacity = 0.0 }; _fxRings.Add(ring); _fxCanvas.Children.Add(ring); }
            root.Children.Add(_fxCanvas);
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            _content = new Grid();
            _content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var meta = new StackPanel { Margin = new Thickness(2, 0, 2, 2) };
            _title = new TextBlock { Text = "No track selected", FontFamily = new FontFamily("Consolas"), FontSize = 14, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
            _artist = new TextBlock { Text = "Wicked Music", FontFamily = new FontFamily("Consolas"), FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis };
            meta.Children.Add(_title);
            meta.Children.Add(_artist);
            _content.Children.Add(meta);

            var seekRow = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            seekRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(39) });
            seekRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            seekRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(39) });
            _elapsed = new TextBlock { Text = "0:00", FontFamily = new FontFamily("Consolas"), FontSize = 9, VerticalAlignment = VerticalAlignment.Center };
            _duration = new TextBlock { Text = "0:00", FontFamily = new FontFamily("Consolas"), FontSize = 9, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
            _position = new Slider { Minimum = 0, Maximum = 1, Value = 0, Height = 18, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 2, 0) };
            _position.PreviewMouseLeftButtonDown += (s, e) => _seeking = true;
            _position.PreviewMouseLeftButtonUp += (s, e) =>
            {
                _seeking = false;
                if (_seek != null) _seek(_position.Value);
                RefreshPlaybackState();
            };
            Grid.SetColumn(_elapsed, 0);
            Grid.SetColumn(_position, 1);
            Grid.SetColumn(_duration, 2);
            seekRow.Children.Add(_elapsed);
            seekRow.Children.Add(_position);
            seekRow.Children.Add(_duration);
            Grid.SetRow(seekRow, 1);
            _content.Children.Add(seekRow);

            var controls = new Grid { Margin = new Thickness(0, 1, 0, 0) };
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var previous = MakeButton("|◀", 38, 27);
            previous.Click += (s, e) => _previous();
            var play = MakeButton("▶", 46, 27);
            _playButtonText = play.Content as TextBlock;
            play.Click += (s, e) => _playPause();
            var next = MakeButton("▶|", 38, 27);
            next.Click += (s, e) => _next();
            var volumeLabel = new TextBlock { Text = "VOL", FontFamily = new FontFamily("Consolas"), FontSize = 9, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 3, 0) };
            _volume = new Slider { Minimum = 0, Maximum = 100, Width = 76, Height = 18, VerticalAlignment = VerticalAlignment.Center, Value = Clamp(_getVolume == null ? 80 : _getVolume(), 0, 100) };
            _volume.ValueChanged += (s, e) =>
            {
                if (_syncing || _setVolume == null) return;
                _setVolume((int)Math.Round(e.NewValue));
            };
            Grid.SetColumn(previous, 0);
            Grid.SetColumn(play, 1);
            Grid.SetColumn(next, 2);
            Grid.SetColumn(volumeLabel, 3);
            Grid.SetColumn(_volume, 4);
            controls.Children.Add(previous);
            controls.Children.Add(play);
            controls.Children.Add(next);
            controls.Children.Add(volumeLabel);
            controls.Children.Add(_volume);
            Grid.SetRow(controls, 2);
            _content.Children.Add(controls);

            Grid.SetRow(_content, 1);
            root.Children.Add(_content);
            _frame.Child = root;
            Content = _frame;
        }

        private Button MakeButton(string caption, double width, double height)
        {
            var text = new TextBlock { Text = caption, FontFamily = new FontFamily("Consolas"), FontWeight = FontWeights.Bold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return new Button
            {
                Content = text,
                Width = width,
                Height = height,
                Padding = new Thickness(2),
                Margin = new Thickness(2, 0, 2, 0),
                Cursor = Cursors.Hand,
                Focusable = false
            };
        }

        private void ApplySkin(string name)
        {
            string skin = string.IsNullOrWhiteSpace(name) ? "Winamp 2" : name;
            Color bg = Color.FromRgb(25, 28, 31);
            Color fg = Color.FromRgb(218, 224, 226);
            Color secondaryColor = Color.FromRgb(145, 158, 165);
            Color borderColor = Color.FromRgb(94, 112, 121);
            Color accentColor = Color.FromRgb(127, 211, 79);
            string fontName = "Consolas";

            switch (skin)
            {
                case "Windows Media Player 10":
                    bg = Color.FromRgb(22, 39, 55); fg = Colors.White; secondaryColor = Color.FromRgb(172, 205, 226); borderColor = Color.FromRgb(73, 137, 176); accentColor = Color.FromRgb(57, 174, 226); fontName = "Segoe UI"; break;
                case "iPod Classic":
                    bg = Color.FromRgb(211, 216, 218); fg = Color.FromRgb(24, 30, 34); secondaryColor = Color.FromRgb(71, 81, 86); borderColor = Color.FromRgb(111, 121, 126); accentColor = Color.FromRgb(55, 91, 118); fontName = "Arial"; break;
                case "Windows 95":
                    bg = Color.FromRgb(192, 192, 192); fg = Colors.Black; secondaryColor = Color.FromRgb(48, 48, 48); borderColor = Colors.White; accentColor = Color.FromRgb(0, 0, 128); fontName = "Tahoma"; break;
                case "Carbon":
                    bg = Color.FromRgb(28, 30, 33); fg = Color.FromRgb(232, 234, 237); secondaryColor = Color.FromRgb(158, 164, 170); borderColor = Color.FromRgb(80, 85, 91); accentColor = Color.FromRgb(126, 190, 84); break;
                case "Matrix Terminal":
                    bg = Color.FromRgb(3, 18, 8); fg = Color.FromRgb(172, 255, 178); secondaryColor = Color.FromRgb(79, 190, 100); borderColor = Color.FromRgb(22, 110, 48); accentColor = Color.FromRgb(57, 255, 20); break;
                case "Cyberpunk Neon":
                    bg = Color.FromRgb(20, 10, 34); fg = Color.FromRgb(255, 236, 250); secondaryColor = Color.FromRgb(191, 132, 211); borderColor = Color.FromRgb(255, 42, 166); accentColor = Color.FromRgb(0, 240, 255); break;
                case "Synthwave Sunset":
                    bg = Color.FromRgb(34, 14, 54); fg = Color.FromRgb(255, 220, 238); secondaryColor = Color.FromRgb(208, 139, 202); borderColor = Color.FromRgb(166, 74, 180); accentColor = Color.FromRgb(255, 117, 82); break;
                case "Vaporwave":
                    bg = Color.FromRgb(35, 28, 65); fg = Color.FromRgb(247, 224, 255); secondaryColor = Color.FromRgb(171, 166, 225); borderColor = Color.FromRgb(113, 94, 180); accentColor = Color.FromRgb(95, 242, 226); break;
                case "Arctic Ice":
                    bg = Color.FromRgb(222, 239, 247); fg = Color.FromRgb(28, 53, 69); secondaryColor = Color.FromRgb(82, 116, 137); borderColor = Color.FromRgb(139, 185, 207); accentColor = Color.FromRgb(0, 133, 181); fontName = "Segoe UI"; break;
                case "Blood Moon":
                    bg = Color.FromRgb(30, 9, 13); fg = Color.FromRgb(255, 224, 221); secondaryColor = Color.FromRgb(197, 129, 127); borderColor = Color.FromRgb(119, 30, 39); accentColor = Color.FromRgb(255, 56, 70); break;
                case "Toxic Waste":
                    bg = Color.FromRgb(23, 29, 8); fg = Color.FromRgb(239, 255, 191); secondaryColor = Color.FromRgb(166, 190, 103); borderColor = Color.FromRgb(91, 125, 25); accentColor = Color.FromRgb(190, 255, 0); break;
                case "Ocean Deep":
                    bg = Color.FromRgb(7, 28, 43); fg = Color.FromRgb(218, 246, 255); secondaryColor = Color.FromRgb(111, 174, 194); borderColor = Color.FromRgb(23, 92, 119); accentColor = Color.FromRgb(0, 203, 220); break;
                case "Royal Purple":
                    bg = Color.FromRgb(30, 15, 48); fg = Color.FromRgb(244, 230, 255); secondaryColor = Color.FromRgb(180, 151, 208); borderColor = Color.FromRgb(104, 62, 145); accentColor = Color.FromRgb(197, 125, 255); break;
                case "Rose Gold":
                    bg = Color.FromRgb(48, 30, 33); fg = Color.FromRgb(255, 236, 228); secondaryColor = Color.FromRgb(206, 166, 158); borderColor = Color.FromRgb(147, 94, 91); accentColor = Color.FromRgb(239, 174, 151); fontName = "Segoe UI"; break;
                case "Amber CRT":
                case "Terminal Amber":
                    bg = Color.FromRgb(25, 17, 5); fg = Color.FromRgb(255, 221, 143); secondaryColor = Color.FromRgb(185, 137, 65); borderColor = Color.FromRgb(111, 72, 20); accentColor = Color.FromRgb(255, 176, 0); break;
                case "Solarized Light":
                    bg = Color.FromRgb(253, 246, 227); fg = Color.FromRgb(88, 110, 117); secondaryColor = Color.FromRgb(101, 123, 131); borderColor = Color.FromRgb(200, 190, 160); accentColor = Color.FromRgb(38, 139, 210); fontName = "Segoe UI"; break;
                case "Midnight Blue":
                    bg = Color.FromRgb(9, 18, 42); fg = Color.FromRgb(224, 235, 255); secondaryColor = Color.FromRgb(132, 155, 195); borderColor = Color.FromRgb(44, 68, 117); accentColor = Color.FromRgb(73, 145, 255); break;
                case "Sakura":
                    bg = Color.FromRgb(48, 24, 39); fg = Color.FromRgb(255, 230, 241); secondaryColor = Color.FromRgb(214, 158, 185); borderColor = Color.FromRgb(135, 70, 104); accentColor = Color.FromRgb(255, 130, 183); fontName = "Segoe UI"; break;
                case "Dracula":
                    bg = Color.FromRgb(40, 42, 54); fg = Color.FromRgb(248, 248, 242); secondaryColor = Color.FromRgb(189, 147, 249); borderColor = Color.FromRgb(98, 87, 128); accentColor = Color.FromRgb(80, 250, 123); break;
                case "Nord Frost":
                    bg = Color.FromRgb(46, 52, 64); fg = Color.FromRgb(236, 239, 244); secondaryColor = Color.FromRgb(216, 222, 233); borderColor = Color.FromRgb(76, 86, 106); accentColor = Color.FromRgb(136, 192, 208); break;
                case "Forest Green":
                    bg = Color.FromRgb(15, 34, 25); fg = Color.FromRgb(226, 243, 226); secondaryColor = Color.FromRgb(145, 183, 151); borderColor = Color.FromRgb(57, 103, 73); accentColor = Color.FromRgb(121, 214, 137); break;
                case "Lava Flow":
                    bg = Color.FromRgb(35, 12, 8); fg = Color.FromRgb(255, 232, 211); secondaryColor = Color.FromRgb(205, 128, 91); borderColor = Color.FromRgb(135, 49, 25); accentColor = Color.FromRgb(255, 106, 0); break;
                case "Monochrome":
                    bg = Color.FromRgb(18, 18, 18); fg = Color.FromRgb(245, 245, 245); secondaryColor = Color.FromRgb(164, 164, 164); borderColor = Color.FromRgb(91, 91, 91); accentColor = Color.FromRgb(255, 255, 255); break;
                case "Retro Beige":
                    bg = Color.FromRgb(218, 205, 174); fg = Color.FromRgb(53, 47, 35); secondaryColor = Color.FromRgb(102, 91, 69); borderColor = Color.FromRgb(139, 122, 89); accentColor = Color.FromRgb(130, 77, 28); fontName = "Tahoma"; break;
                case "Electric Blue":
                    bg = Color.FromRgb(7, 20, 42); fg = Color.FromRgb(223, 243, 255); secondaryColor = Color.FromRgb(105, 164, 210); borderColor = Color.FromRgb(24, 90, 160); accentColor = Color.FromRgb(0, 170, 255); break;
                case "Ghost White":
                    bg = Color.FromRgb(239, 242, 247); fg = Color.FromRgb(39, 48, 61); secondaryColor = Color.FromRgb(105, 117, 133); borderColor = Color.FromRgb(179, 190, 204); accentColor = Color.FromRgb(94, 112, 145); fontName = "Segoe UI"; break;
                case "Pumpkin Spice":
                    bg = Color.FromRgb(42, 22, 10); fg = Color.FromRgb(255, 235, 207); secondaryColor = Color.FromRgb(204, 151, 103); borderColor = Color.FromRgb(126, 72, 29); accentColor = Color.FromRgb(255, 145, 43); break;
                case "Emerald City":
                    bg = Color.FromRgb(8, 34, 31); fg = Color.FromRgb(225, 255, 244); secondaryColor = Color.FromRgb(122, 190, 170); borderColor = Color.FromRgb(34, 111, 91); accentColor = Color.FromRgb(0, 230, 158); break;
                case "Chrome Silver":
                    bg = Color.FromRgb(55, 61, 68); fg = Color.FromRgb(246, 248, 250); secondaryColor = Color.FromRgb(185, 193, 201); borderColor = Color.FromRgb(123, 133, 144); accentColor = Color.FromRgb(210, 225, 239); fontName = "Segoe UI"; break;
                case "Deep Space":
                    bg = Color.FromRgb(9, 8, 23); fg = Color.FromRgb(232, 230, 255); secondaryColor = Color.FromRgb(146, 137, 196); borderColor = Color.FromRgb(63, 52, 113); accentColor = Color.FromRgb(164, 111, 255); break;
                case "Holographic Prism": bg = Color.FromRgb(24, 15, 48); fg = Color.FromRgb(255, 245, 255); secondaryColor = Color.FromRgb(185, 160, 230); borderColor = Color.FromRgb(116, 74, 180); accentColor = Color.FromRgb(0, 245, 220); break;
                case "Cyber Sakura": bg = Color.FromRgb(44, 18, 39); fg = Color.FromRgb(255, 235, 248); secondaryColor = Color.FromRgb(225, 154, 197); borderColor = Color.FromRgb(145, 66, 112); accentColor = Color.FromRgb(255, 91, 178); fontName = "Segoe UI"; break;
                case "Acid Reactor": bg = Color.FromRgb(15, 24, 8); fg = Color.FromRgb(235, 255, 210); secondaryColor = Color.FromRgb(156, 194, 105); borderColor = Color.FromRgb(76, 120, 32); accentColor = Color.FromRgb(190, 255, 0); break;
                case "Glacier": bg = Color.FromRgb(13, 35, 52); fg = Color.FromRgb(235, 250, 255); secondaryColor = Color.FromRgb(150, 197, 218); borderColor = Color.FromRgb(68, 130, 162); accentColor = Color.FromRgb(100, 225, 255); fontName = "Segoe UI"; break;
                case "Voidwalker": bg = Color.FromRgb(10, 7, 20); fg = Color.FromRgb(235, 230, 255); secondaryColor = Color.FromRgb(151, 137, 190); borderColor = Color.FromRgb(69, 49, 112); accentColor = Color.FromRgb(181, 91, 255); break;
                case "Inferno": bg = Color.FromRgb(34, 8, 5); fg = Color.FromRgb(255, 235, 215); secondaryColor = Color.FromRgb(216, 135, 95); borderColor = Color.FromRgb(145, 42, 22); accentColor = Color.FromRgb(255, 95, 0); break;
                case "Digital Ocean": bg = Color.FromRgb(4, 25, 39); fg = Color.FromRgb(220, 249, 255); secondaryColor = Color.FromRgb(106, 178, 195); borderColor = Color.FromRgb(17, 101, 128); accentColor = Color.FromRgb(0, 230, 255); break;
                case "Royal Blood": bg = Color.FromRgb(28, 7, 20); fg = Color.FromRgb(255, 230, 240); secondaryColor = Color.FromRgb(195, 122, 157); borderColor = Color.FromRgb(112, 29, 66); accentColor = Color.FromRgb(255, 30, 100); break;
                case "Cotton Candy": bg = Color.FromRgb(45, 34, 61); fg = Color.FromRgb(255, 245, 255); secondaryColor = Color.FromRgb(201, 177, 225); borderColor = Color.FromRgb(133, 111, 168); accentColor = Color.FromRgb(255, 145, 210); fontName = "Segoe UI"; break;
                case "Stealth Ops": bg = Color.FromRgb(19, 23, 25); fg = Color.FromRgb(221, 229, 224); secondaryColor = Color.FromRgb(137, 151, 143); borderColor = Color.FromRgb(67, 79, 72); accentColor = Color.FromRgb(142, 190, 120); break;
                case "Neon Circuit": bg = Color.FromRgb(7, 13, 27); fg = Color.FromRgb(229, 245, 255); secondaryColor = Color.FromRgb(119, 167, 203); borderColor = Color.FromRgb(27, 85, 139); accentColor = Color.FromRgb(0, 255, 170); break;
                case "Copperhead": bg = Color.FromRgb(35, 20, 12); fg = Color.FromRgb(255, 239, 220); secondaryColor = Color.FromRgb(195, 151, 116); borderColor = Color.FromRgb(125, 79, 47); accentColor = Color.FromRgb(224, 133, 66); break;
                case "Moonlight": bg = Color.FromRgb(20, 25, 43); fg = Color.FromRgb(239, 243, 255); secondaryColor = Color.FromRgb(166, 178, 209); borderColor = Color.FromRgb(81, 94, 132); accentColor = Color.FromRgb(190, 205, 255); fontName = "Segoe UI"; break;
                case "Aurora Borealis": bg = Color.FromRgb(7, 25, 31); fg = Color.FromRgb(225, 255, 247); secondaryColor = Color.FromRgb(117, 190, 173); borderColor = Color.FromRgb(29, 105, 91); accentColor = Color.FromRgb(73, 255, 190); break;
                case "Tactical Green": bg = Color.FromRgb(17, 27, 20); fg = Color.FromRgb(224, 240, 222); secondaryColor = Color.FromRgb(142, 168, 137); borderColor = Color.FromRgb(63, 93, 58); accentColor = Color.FromRgb(164, 220, 82); break;
                case "Miami Vice":
                    bg = Color.FromRgb(24, 30, 54); fg = Color.FromRgb(255, 230, 239); secondaryColor = Color.FromRgb(177, 172, 210); borderColor = Color.FromRgb(68, 89, 139); accentColor = Color.FromRgb(255, 89, 164); break;
                case "Raspberry":
                    bg = Color.FromRgb(43, 13, 30); fg = Color.FromRgb(255, 230, 243); secondaryColor = Color.FromRgb(201, 137, 169); borderColor = Color.FromRgb(121, 47, 83); accentColor = Color.FromRgb(255, 72, 151); break;
                case "Golden Hour":
                    bg = Color.FromRgb(39, 28, 12); fg = Color.FromRgb(255, 242, 209); secondaryColor = Color.FromRgb(203, 171, 111); borderColor = Color.FromRgb(130, 94, 38); accentColor = Color.FromRgb(255, 197, 74); break;
                default:
                    bg = Color.FromRgb(25, 28, 31); fg = Color.FromRgb(218, 224, 226); secondaryColor = Color.FromRgb(145, 158, 165); borderColor = Color.FromRgb(94, 112, 121); accentColor = Color.FromRgb(127, 211, 79); fontName = "Consolas"; break;
            }

            int customFontSize = 14;
            int customGlowIntensity = 0;
            if (skin.StartsWith("Custom: ", StringComparison.Ordinal))
            {
                var customSkin = CreatorStudioStore.FindSkin(skin.Substring(8));
                if (customSkin != null)
                {
                    customFontSize = customSkin.FontSize > 0 ? Math.Max(10, Math.Min(32, customSkin.FontSize)) : 14;
                    customGlowIntensity = Math.Max(0, Math.Min(100, customSkin.GlowIntensity));
                    Color parsed;
                    if (TryParseHexColor(customSkin.Background, out parsed)) bg = parsed;
                    if (TryParseHexColor(customSkin.Foreground, out parsed)) fg = parsed;
                    if (TryParseHexColor(customSkin.Secondary, out parsed)) secondaryColor = parsed;
                    if (TryParseHexColor(customSkin.Border, out parsed)) borderColor = parsed;
                    if (TryParseHexColor(customSkin.Accent, out parsed)) accentColor = parsed;
                    if (!string.IsNullOrWhiteSpace(customSkin.Font)) fontName = customSkin.Font;
                    Opacity = Clamp(customSkin.Opacity / 100.0, 0.35, 1.0);
                    if (_fxModePicker != null && !string.IsNullOrWhiteSpace(customSkin.Vfx))
                    {
                        string mode = customSkin.Vfx == "Neon Wave" ? "Neon Wave" :
                            customSkin.Vfx == "Orbit Rings" ? "Orbit Rings" :
                            customSkin.Vfx == "Digital Rain" ? "Digital Rain" :
                            customSkin.Vfx == "Pulse Grid" ? "Pulse Grid" : "Spectrum";
                        _fxModePicker.SelectedItem = mode;
                        _settings.ClassicOverlayEffectMode = mode;
                    }
                }
            }

            Color customAccent;
            if (TryParseHexColor(_settings.ClassicOverlayAccentColor, out customAccent)) accentColor = customAccent;

            Brush background = new SolidColorBrush(bg);
            Brush foreground = new SolidColorBrush(fg);
            Brush secondary = new SolidColorBrush(secondaryColor);
            Brush border = new SolidColorBrush(borderColor);
            Brush accent = new SolidColorBrush(accentColor);
            FontFamily font = new FontFamily(fontName);

            bool hasBackground = !string.IsNullOrWhiteSpace(_settings.ClassicOverlayBackgroundPath) && File.Exists(_settings.ClassicOverlayBackgroundPath);
            _frame.Background = new SolidColorBrush(Color.FromArgb((byte)(hasBackground ? 178 : 245), bg.R, bg.G, bg.B));
            _frame.BorderBrush = border;
            _title.Foreground = foreground;
            _artist.Foreground = secondary;
            _elapsed.Foreground = accent;
            _duration.Foreground = accent;
            _skinPicker.Background = background;
            _skinPicker.Foreground = foreground;
            _title.FontFamily = font;
            _artist.FontFamily = font;
            _title.FontSize = customFontSize;
            _artist.FontSize = Math.Max(8, customFontSize * 0.72);
            _frame.Effect = customGlowIntensity > 0
                ? (Effect)new DropShadowEffect { Color = accentColor, BlurRadius = 2 + customGlowIntensity * 0.16, ShadowDepth = 0, Opacity = customGlowIntensity / 100.0 }
                : null;
            _elapsed.FontFamily = font;
            _duration.FontFamily = font;
            foreach (var child in FindButtons(_frame))
            {
                child.Background = background;
                child.Foreground = foreground;
                child.BorderBrush = border;
            }
            _position.Foreground = accent;
            _volume.Foreground = accent;
            foreach (var bar in _spectrumBars) bar.Fill = accent;
            foreach (var ring in _fxRings) ring.Stroke = accent;
            if (_fxModePicker != null && _fxModePicker.SelectedItem == null) _fxModePicker.SelectedItem = string.IsNullOrWhiteSpace(_settings.ClassicOverlayEffectMode) ? "Spectrum" : _settings.ClassicOverlayEffectMode;
            if (_skinPicker.SelectedItem == null || !string.Equals(_skinPicker.SelectedItem.ToString(), skin, StringComparison.Ordinal))
                _skinPicker.SelectedItem = skin;
        }



        private void ChooseAccentColor()
        {
            using (var dialog = new Forms.ColorDialog())
            {
                dialog.FullOpen = true;
                Color current;
                if (TryParseHexColor(_settings.ClassicOverlayAccentColor, out current))
                    dialog.Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B);
                if (dialog.ShowDialog() != Forms.DialogResult.OK) return;
                _settings.ClassicOverlayAccentColor = string.Format("#{0:X2}{1:X2}{2:X2}", dialog.Color.R, dialog.Color.G, dialog.Color.B);
                SettingsStore.Save(_settings);
                ApplySkin(_settings.ClassicOverlaySkin);
            }
        }

        private static bool TryParseHexColor(string value, out Color color)
        {
            color = Colors.Transparent;
            if (string.IsNullOrWhiteSpace(value) || value.Length != 7 || value[0] != '#') return false;
            try
            {
                byte red = Convert.ToByte(value.Substring(1, 2), 16);
                byte green = Convert.ToByte(value.Substring(3, 2), 16);
                byte blue = Convert.ToByte(value.Substring(5, 2), 16);
                color = Color.FromRgb(red, green, blue);
                return true;
            }
            catch { return false; }
        }

        private void ChooseBackground()
        {
            var dialog = new OpenFileDialog { Title = "Choose Wicked Music overlay background", Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files|*.*" };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vesper", "OverlayBackgrounds");
                Directory.CreateDirectory(folder);
                string extension = Path.GetExtension(dialog.FileName);
                string destination = Path.Combine(folder, "classic-overlay" + extension.ToLowerInvariant());
                File.Copy(dialog.FileName, destination, true);
                _settings.ClassicOverlayBackgroundPath = destination;
                SettingsStore.Save(_settings);
                LoadCustomBackground();
                ApplySkin(_settings.ClassicOverlaySkin);
            }
            catch (Exception ex) { MessageBox.Show(this, "Could not set the background image: " + ex.Message, "Wicked Music", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void LoadCustomBackground()
        {
            try
            {
                string path = _settings.ClassicOverlayBackgroundPath;
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) { _backgroundImage.Source = null; return; }
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                _backgroundImage.Source = bitmap;
            }
            catch { _backgroundImage.Source = null; }
        }

        private void RenderEffects()
        {
            if (_fxCanvas == null || !_settings.ClassicOverlayEffectsEnabled || _windowShade) return;
            double width = _fxCanvas.ActualWidth;
            double height = _fxCanvas.ActualHeight;
            if (width < 20 || height < 20) return;
            _fxPhase += 0.11;
            string mode = _settings.ClassicOverlayEffectMode ?? "Spectrum";
            bool orbit = mode == "Orbit Rings";
            float[] liveBands = (mode == "Spectrum" || mode == "Neon Wave") ? _audioReactive.GetBands() : null;
            for (int i = 0; i < _spectrumBars.Count; i++)
            {
                double wave = (Math.Sin(_fxPhase + i * (mode == "Neon Wave" ? 0.22 : 0.48)) + 1.0) * 0.5;
                double harmonic = (Math.Sin(_fxPhase * 0.43 + i * 0.17) + 1.0) * 0.5;
                double liveLevel = liveBands == null || liveBands.Length == 0 ? 0 : liveBands[i % liveBands.Length];
                double barHeight = mode == "Pulse Grid" ? 7 + wave * 15 :
                    (mode == "Spectrum" || mode == "Neon Wave")
                        ? 3 + liveLevel * Math.Min(76, height * 0.72)
                        : 5 + (wave * 0.58 + harmonic * 0.42) * Math.Min(48, height * 0.30);
                if (mode == "Digital Rain") barHeight = 4 + ((i * 17 + (int)(_fxPhase * 9)) % 9) * 3;
                var bar = _spectrumBars[i];
                bar.Visibility = orbit ? Visibility.Hidden : Visibility.Visible;
                bar.Width = Math.Max(2, width / (mode == "Pulse Grid" ? 39.0 : 42.0));
                bar.Height = barHeight;
                bar.Opacity = mode == "Digital Rain" ? 0.22 + wave * 0.6 : 0.20 + wave * 0.58;
                Canvas.SetLeft(bar, 5 + i * (width - 10) / _spectrumBars.Count);
                Canvas.SetTop(bar, height - barHeight - 4);
            }
            for (int i = 0; i < _fxRings.Count; i++)
            {
                var ring = _fxRings[i];
                ring.Visibility = orbit ? Visibility.Visible : Visibility.Hidden;
                double size = 24 + i * 27 + ((Math.Sin(_fxPhase * 0.65 + i) + 1) * 0.5) * 22;
                ring.Width = size;
                ring.Height = size;
                ring.Opacity = orbit ? 0.18 + ((Math.Sin(_fxPhase + i) + 1) * 0.5) * 0.52 : 0;
                Canvas.SetLeft(ring, (width - size) / 2);
                Canvas.SetTop(ring, (height - size) / 2);
            }
        }

        private static System.Collections.Generic.IEnumerable<Button> FindButtons(DependencyObject parent)
        {
            if (parent == null) yield break;
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                Button button = child as Button;
                if (button != null) yield return button;
                foreach (Button nested in FindButtons(child)) yield return nested;
            }
        }

        private void SetPinned(bool pinned)
        {
            _settings.ClassicOverlayAlwaysOnTop = pinned;
            Topmost = pinned;
            SettingsStore.Save(_settings);
        }

        private void ToggleWindowShade()
        {
            _windowShade = !_windowShade;
            if (_windowShade)
            {
                _expandedHeight = Height;
                _content.Visibility = Visibility.Collapsed;
                Height = 42;
            }
            else
            {
                _content.Visibility = Visibility.Visible;
                Height = _expandedHeight;
            }
        }

        private void RefreshPlaybackState()
        {
            if (!IsVisible) return;
            Track track = _getTrack == null ? null : _getTrack();
            _title.Text = track == null ? "No track selected" : (track.Title ?? "Unknown title");
            _artist.Text = track == null ? "Wicked Music" : (track.Artist ?? "Unknown artist");
            double duration = Math.Max(0, _getDuration == null ? (track == null ? 0 : track.DurationSeconds) : _getDuration());
            double position = Math.Max(0, _getPosition == null ? 0 : _getPosition());
            _syncing = true;
            _position.Maximum = Math.Max(1, duration);
            if (!_seeking) _position.Value = Math.Min(position, duration > 0 ? duration : 1);
            _elapsed.Text = FormatTime(position);
            _duration.Text = FormatTime(duration);
            if (_playButtonText != null) _playButtonText.Text = (_getIsPlaying != null && _getIsPlaying()) ? "Ⅱ" : "▶";
            if (_volume != null && _getVolume != null) _volume.Value = Clamp(_getVolume(), 0, 100);
            _syncing = false;
        }

        private static string FormatTime(double seconds)
        {
            int total = Math.Max(0, (int)seconds);
            return string.Format("{0}:{1:D2}", total / 60, total % 60);
        }

        private static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(max, value));
        }
    }
}
