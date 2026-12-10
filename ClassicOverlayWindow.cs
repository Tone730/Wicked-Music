using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Vesper
{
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
        private bool _syncing;
        private bool _seeking;
        private bool _windowShade;
        private double _expandedHeight = 154;

        private static readonly string[] SkinNames =
        {
            "Winamp 2", "Windows Media Player 10", "iPod Classic", "Windows 95", "Carbon"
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
            Width = 390;
            Height = _expandedHeight;
            MinWidth = 340;
            MaxWidth = 560;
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
            Loaded += (s, e) => { RefreshPlaybackState(); _timer.Start(); };
            Closed += (s, e) => _timer.Stop();
        }

        private void BuildInterface()
        {
            _frame = new Border { CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(2), Padding = new Thickness(8), SnapsToDevicePixels = true };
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
            _skinPicker = new ComboBox { Width = 145, Height = 21, FontSize = 10, Margin = new Thickness(0, 0, 5, 0), ItemsSource = SkinNames };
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
            Brush background;
            Brush foreground;
            Brush secondary;
            Brush border;
            Brush accent;
            FontFamily font;
            if (skin == "Windows Media Player 10")
            {
                background = new SolidColorBrush(Color.FromRgb(22, 39, 55));
                foreground = Brushes.White;
                secondary = new SolidColorBrush(Color.FromRgb(172, 205, 226));
                border = new SolidColorBrush(Color.FromRgb(73, 137, 176));
                accent = new SolidColorBrush(Color.FromRgb(57, 174, 226));
                font = new FontFamily("Segoe UI");
            }
            else if (skin == "iPod Classic")
            {
                background = new SolidColorBrush(Color.FromRgb(211, 216, 218));
                foreground = new SolidColorBrush(Color.FromRgb(24, 30, 34));
                secondary = new SolidColorBrush(Color.FromRgb(71, 81, 86));
                border = new SolidColorBrush(Color.FromRgb(111, 121, 126));
                accent = new SolidColorBrush(Color.FromRgb(55, 91, 118));
                font = new FontFamily("Arial");
            }
            else if (skin == "Windows 95")
            {
                background = new SolidColorBrush(Color.FromRgb(192, 192, 192));
                foreground = new SolidColorBrush(Color.FromRgb(0, 0, 0));
                secondary = new SolidColorBrush(Color.FromRgb(48, 48, 48));
                border = new SolidColorBrush(Color.FromRgb(255, 255, 255));
                accent = new SolidColorBrush(Color.FromRgb(0, 0, 128));
                font = new FontFamily("Tahoma");
            }
            else if (skin == "Carbon")
            {
                background = new SolidColorBrush(Color.FromRgb(28, 30, 33));
                foreground = new SolidColorBrush(Color.FromRgb(232, 234, 237));
                secondary = new SolidColorBrush(Color.FromRgb(158, 164, 170));
                border = new SolidColorBrush(Color.FromRgb(80, 85, 91));
                accent = new SolidColorBrush(Color.FromRgb(126, 190, 84));
                font = new FontFamily("Consolas");
            }
            else
            {
                background = new SolidColorBrush(Color.FromRgb(25, 28, 31));
                foreground = new SolidColorBrush(Color.FromRgb(218, 224, 226));
                secondary = new SolidColorBrush(Color.FromRgb(145, 158, 165));
                border = new SolidColorBrush(Color.FromRgb(94, 112, 121));
                accent = new SolidColorBrush(Color.FromRgb(127, 211, 79));
                font = new FontFamily("Consolas");
            }

            _frame.Background = background;
            _frame.BorderBrush = border;
            _title.Foreground = foreground;
            _artist.Foreground = secondary;
            _elapsed.Foreground = accent;
            _duration.Foreground = accent;
            _skinPicker.Background = background;
            _skinPicker.Foreground = foreground;
            _title.FontFamily = font;
            _artist.FontFamily = font;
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
            if (_skinPicker.SelectedItem == null || !string.Equals(_skinPicker.SelectedItem.ToString(), skin, StringComparison.Ordinal))
                _skinPicker.SelectedItem = skin;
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
