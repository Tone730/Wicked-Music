using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Vesper
{
    public enum ViewMode { Discover, Search, Vocals, Queue, Profile, Playlists, PlaylistDetail, Podcasts, Settings, Creator }
    public enum RepeatMode { Off, All, One }
    public enum SortField { Default, Title, Genre, Plays, Duration }

    public class MainWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetProcessWorkingSetSize(IntPtr procHandle, IntPtr min, IntPtr max);

        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_PLAYPAUSE = 9001;
        private const int HOTKEY_NEXT = 9002;
        private const int HOTKEY_PREV = 9003;
        private const int HOTKEY_STOP = 9004;
        private const uint VK_MEDIA_NEXT_TRACK = 0xB0;
        private const uint VK_MEDIA_PREV_TRACK = 0xB1;
        private const uint VK_MEDIA_STOP = 0xB2;
        private const uint VK_MEDIA_PLAY_PAUSE = 0xB3;
        private static readonly double[] SpeedSteps = { 0.75, 1.0, 1.25, 1.5 };

        private sealed class TrackRowRef
        {
            public Border RowBorder;
            public Border ActiveAccentBar;
            public Track Track;
            public TextBlock IndexText;
            public TextBlock TitleText;
            public System.Windows.Shapes.Path HeartIcon;
        }

        private LibraryData _library;
        private List<PodcastSubscription> _podcastSubscriptions = PodcastFeedService.Load();
        private PodcastSubscription _selectedPodcast;
        private bool _isDownloadingPodcastBatch;
        private ListBox _podcastEpisodeList;
        private ComboBox _podcastSubscriptionPicker;
        private TextBox _podcastFeedUrlBox;
        private TextBox _podcastSearchBox;
        private TextBlock _podcastStatusText;
        private TextBox _podcastDiscoveryQueryBox;
        private ListBox _podcastDiscoveryList;
        private AppSettings _settings;
        private readonly AudioEngine _audio;
        private VideoSyncWindow _videoWindow;
        private ClassicOverlayWindow _classicOverlayWindow;
        private readonly DispatcherTimer _playbackTimer;
        private readonly DispatcherTimer _vizTimer;
        private readonly DispatcherTimer _searchDebounceTimer;
        private readonly DispatcherTimer _toastTimer;
        private readonly DispatcherTimer _settingsSaveTimer;
        private DispatcherTimer _updateCheckTimer;
        private bool _updateCheckInProgress;
        private bool _windowClosing;
        private readonly Random _rng = new Random();
        private ThumbButtonInfo _tbPrev;
        private ThumbButtonInfo _tbPlayPause;
        private ThumbButtonInfo _tbNext;
        private ImageSource _tbPlayImg;
        private ImageSource _tbPauseImg;
        private System.Windows.Forms.NotifyIcon _trayIcon;

        private ViewMode _viewMode = ViewMode.Discover;
        private Playlist _activePlaylist;
        private string _activeFeedGenre = "All";
        private SortField _sortField = SortField.Default;
        private bool _sortDesc;
        private int _displayLimit = 12;
        private List<Track> _feedTracks = new List<Track>();
        private List<Track> _playQueue = new List<Track>();
        private int _queueIndex = -1;
        private int _consecutiveStreamFailures;
        private Track _currentTrack;
        private bool _shuffle;
        private RepeatMode _repeat = RepeatMode.Off;
        private int _lastVolumeBeforeMute = 80;
        private bool _isDraggingSeek;
        private bool _isSyncingVolumeUi;
        private bool _hasUserStartedPlayback;
        private int _listeningTickCount;
        private Point? _rowDragOrigin;
        private int _jumpBackPage;
        private List<Track> _suggestedOnline = new List<Track>();
        private string _suggestedSeedKey;
        private bool _isLoadingSuggestions;
        private int _suggestSeq;

        // Online search & vocals state
        private List<Track> _onlineResults = new List<Track>();
        private bool _isSearchingOnline;
        private bool _isLoadingFeed = true;
        private string _onlineError;
        private int _searchSeq;
        private string _searchFilterTab = "all";
        private string _searchSortMode = "relevance";
        private int _feedSeq;
        private LyricsResult _currentLyrics;
        private bool _isLoadingLyrics;
        private int _lyricsSeq;
        private int _activeLyricIndex = -1;
        private readonly List<TextBlock> _lyricLineBlocks = new List<TextBlock>();
        private readonly List<List<System.Windows.Documents.Run>> _lyricWordRuns = new List<List<System.Windows.Documents.Run>>();
        private readonly List<TranslateTransform> _lyricTransforms = new List<TranslateTransform>();
        private readonly List<ScaleTransform> _lyricScales = new List<ScaleTransform>();
        private readonly List<TrackRowRef> _renderedRows = new List<TrackRowRef>();

        // Cached Styles & Templates
        private ResourceDictionary _themeResourceDict;
        private Style _contextMenuStyle;
        private Style _menuItemStyle;
        private Style _menuSeparatorStyle;
        private ControlTemplate _cachedSliderTemplate;
        private Style _cachedLeftPillStyle;
        private Style _cachedGhostStyle;
        private Style _cachedActionPillStyle;
        private Style _cachedActionAccentStyle;
        private Style _cachedSecondaryPillStyle;
        private Style _cachedCircleAccentStyle;
        private Style _cachedMiniCircleAccentStyle;
        private Style _cachedCaptionStyle;
        private Style _cachedCloseCaptionStyle;
        private Style _cachedHoverCardStyle;
        private bool _suppressSearchChange;

        // Content Creator View State
        private string _activeCreatorName;
        private CreatorProfile _activeCreatorProfile;
        private bool _isLoadingCreator;
        private int _creatorSeq;

        // Root Shell & Backdrop Sheen
        private Border _rootShell;
        private ScaleTransform _rootRevealScale;
        private Border _topAuraOverlay;
        private Grid _shellGrid;
        private Grid _topSplitGrid;
        private Border _sidebarRail;
        private Border _consoleDeck;
        private Grid _consoleMainGrid;
        private Border _toastBorder;
        private TextBlock _toastText;
        private Ellipse _toastDot;
        private TranslateTransform _toastTransform;
        private ScaleTransform _toastScale;
        private ScaleTransform _cinemaCoverScale;
        private bool _isMiniMode;
        private double _savedWidth = 1220;
        private double _savedHeight = 760;
        private double _savedLeft;
        private double _savedTop;
        private WindowState _savedWindowState = WindowState.Normal;
        private IntPtr _hwnd = IntPtr.Zero;
        private HwndSource _hwndSource;

        // Sidebar Nav + Accent Bars
        private readonly Dictionary<ViewMode, Tuple<Button, Border>> _navItems =
            new Dictionary<ViewMode, Tuple<Button, Border>>();
        private StackPanel _sidebarMixList;

        // Top Bar Search & Account Profile Badge
        private Border _searchBorder;
        private TextBox _searchBox;
        private TextBlock _searchPlaceholder;
        private Button _clearSearchBtn;
        private Button _profilePillBtn;
        private Border _profileAvatarCircle;
        private Image _profileAvatarImg;
        private TextBlock _profileAvatarInitial;
        private TextBlock _profileNameLabel;
        private Border _profileTagPill;
        private TextBlock _profileTagLabel;
        private Button _btnMiniToggle;
        private SoundboardWindow _soundboardWindow;
        private VoiceChangerWindow _voiceChangerWindow;

        // Console Capsule Controls
        private Border _playerArtHalo;
        private Image _playerArtImage;
        private ScaleTransform _playerArtScale;
        private TranslateTransform _playerMetaSlide;
        private TextBlock _playerTitle;
        private TextBlock _playerArtist;
        private TextBlock _playerSignalPath;
        private Button _playerLikeBtn;
        private System.Windows.Shapes.Path _playerLikeIcon;
        private Button _btnShuffle;
        private System.Windows.Shapes.Path _shuffleIcon;
        private Button _btnPlayPause;
        private System.Windows.Shapes.Path _playPauseIcon;
        private Button _btnRepeat;
        private System.Windows.Shapes.Path _repeatIcon;
        private Slider _seekSlider;
        private TextBlock _lblElapsed;
        private TextBlock _lblTotal;
        private readonly double[] _eqLevels = new double[8];
        private readonly ScaleTransform[] _eqScales = new ScaleTransform[5];
        private readonly ScaleTransform[] _cinemaEqScales = new ScaleTransform[8];
        private Button _btnMute;
        private System.Windows.Shapes.Path _muteIcon;
        private Slider _volSlider;
        private TextBlock _lblVolumePct;
        private Button _btnSpeedPill;
        private Button _btnQueueToggle;
        private System.Windows.Shapes.Path _queueIcon;

        // Spatial MiniHUD Overlay & Micro-Interactions
        private Grid _miniHudRoot;
        private Border _miniHudSkinFrame;
        private Image _miniCustomBackgroundImage;
        private Image _miniBgWashImg;
        private Border _miniArtGlow;
        private Border _miniArtFrame;
        private ScaleTransform _miniArtSpring;
        private TranslateTransform _miniMetaSlide;
        private Border _miniStemsHost;
        private ColumnDefinition _miniStemsCol;
        private FrameworkElement _miniEqCluster;
        private System.Windows.Shapes.Rectangle _miniLiveDot;
        private Button _btnMiniPin;
        private System.Windows.Shapes.Path _miniPinIcon;
        private Button _miniSpeedBtn;
        private Image _miniArtImage;
        private TextBlock _miniTitle;
        private TextBlock _miniArtist;
        private Button _miniLikeBtn;
        private System.Windows.Shapes.Path _miniLikeIcon;
        private readonly ScaleTransform[] _miniEqScales = new ScaleTransform[5];
        private Border _miniLyricBorder;
        private TextBlock _miniLyricText;
        private Slider _miniSeekSlider;
        private TextBlock _miniElapsed;
        private TextBlock _miniTotal;
        private Button _miniBtnShuffle;
        private System.Windows.Shapes.Path _miniShuffleIcon;
        private Button _miniPlayBtn;
        private System.Windows.Shapes.Path _miniPlayIcon;
        private Button _miniBtnRepeat;
        private System.Windows.Shapes.Path _miniRepeatIcon;
        private Button _miniMuteBtn;
        private System.Windows.Shapes.Path _miniMuteIcon;

        private sealed class StemGliderRef
        {
            public Border Glider;
            public TranslateTransform Transform;
            public Grid TrackGrid;
            public TextBlock[] Labels;
            public bool CompactMini;
        }
        private readonly List<StemGliderRef> _stemGliders = new List<StemGliderRef>();
        private TextBlock _cinemaStemCaption;
        private int _lastGliderIdx;

        // Main Stage
        private ScrollViewer _stageScroll;
        private StackPanel _stageStack;
        private TranslateTransform _stageSlide;
        private ScaleTransform _stageScale;

        private bool CanAnimate { get { return !_settings.DisableCinematicEffects; } }

        public MainWindow()
        {
            _settings = SettingsStore.Load();
            StreamCache.MaxCacheMb = _settings.MaxCacheMb;
            WpfTheme.ApplyTheme(_settings.ThemeAccent);
            _library = LibraryStore.LoadOrCreateDefault();
            SmartPlaylistService.EnsureDefaults(_library);
            LibraryStore.Save(_library);
            _audio = new AudioEngine(Dispatcher);
            _audio.Volume = _settings.Volume;
            _audio.SpeedRatio = _settings.PlaybackSpeed;
            _playQueue = new List<Track>(_library.Tracks);

            Title = "Wicked Music";
            Closed += (s, e) => { if (_classicOverlayWindow != null) _classicOverlayWindow.Close(); };
            Width = 1220;
            Height = 760;
            MinWidth = 960;
            MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            AllowDrop = true;
            UseLayoutRounding = true;
            FontFamily = WpfTheme.BodyFont;
            Icon = WpfArtGenerator.CreateWindowIcon();

            // HD crisp ClearType Ideal typography + low-memory linear scaling on small art
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            ApplyGlobalControlStyles();
            InitCachedStyles();
            InitTaskbarControls();

            Drop += OnFilesDropped;
            PreviewKeyDown += OnMainKeyDown;
            StateChanged += (s, e) =>
            {
                if (WindowState == WindowState.Minimized)
                {
                    if (_vizTimer != null) _vizTimer.Stop();
                    if (_playbackTimer != null) _playbackTimer.Interval = TimeSpan.FromMilliseconds(1000);
                    CompactMemory(14);
                    if (_settings.MinimizeToTray && !_isMiniMode)
                    {
                        SyncTrayIconVisibility();
                        Hide();
                    }
                }
                else
                {
                    ApplyEcoTimingSettings();
                    if (_audio.IsPlaying && !_settings.GameSafeMode && _vizTimer != null && !_vizTimer.IsEnabled)
                        _vizTimer.Start();
                }
            };
            SizeChanged += (s, e) =>
            {
                if (_isMiniMode && IsLoaded && WindowState == WindowState.Normal)
                {
                    SyncMiniHudAdaptiveLayout(ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height);
                    if (_settings.MiniHudResizable)
                    {
                        if (Width >= 310 && Width <= 680) _settings.MiniHudWidth = Math.Round(Width);
                        if (Height >= 124 && Height <= 240) _settings.MiniHudHeight = Math.Round(Height);
                        QueueSettingsSave();
                    }
                }
            };
            Closing += (s, e) =>
            {
                _windowClosing = true;
                _playbackTimer.Stop();
                _vizTimer.Stop();
                _searchDebounceTimer.Stop();
                _toastTimer.Stop();
                if (_settingsSaveTimer != null) _settingsSaveTimer.Stop();
                if (_updateCheckTimer != null) _updateCheckTimer.Stop();
                DisposeTrayIcon();
                DiscordRichPresenceService.Clear();
                UnregisterGlobalHotkeys();
                if (_hwndSource != null) _hwndSource.RemoveHook(WndProc);
                _settings.Volume = _audio.Volume;
                _audio.Dispose();
                LibraryStore.Save(_library);
                SettingsStore.Save(_settings);
            };

            WireAudioEvents();
            BuildRootUi();
            ApplyAppearanceSettings();
            RefreshProfileBadge();
            RefreshSidebarMixes();

            _playbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(_settings.GameSafeMode ? 1000 : 250) };
            _playbackTimer.Tick += OnPlaybackTick;

            _vizTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
            _vizTimer.Tick += OnVizTick;

            _searchDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
            _searchDebounceTimer.Tick += (s, e) =>
            {
                _searchDebounceTimer.Stop();
                TriggerOnlineSearch(_searchBox.Text);
            };

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2200) };
            _toastTimer.Tick += (s, e) =>
            {
                _toastTimer.Stop();
                HideToast();
            };

            _settingsSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(550) };
            _settingsSaveTimer.Tick += (s, e) =>
            {
                _settingsSaveTimer.Stop();
                SettingsStore.Save(_settings);
            };

            SyncTrayIconVisibility();

            if (_library.Tracks.Count > 0)
            {
                SetCurrentTrackDisplay(_library.Tracks[0], 0, false);
            }
            else
            {
                var def = WpfArtGenerator.GetCleanSlateCover(false);
                _playerArtImage.Source = def;
                _miniArtImage.Source = def;
                if (_miniBgWashImg != null) _miniBgWashImg.Source = def;
            }
            SyncSpeedControls();
            SyncPinControls();
            RenderStage(false);
            LoadFeed(_activeFeedGenre);

            _updateCheckTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
            _updateCheckTimer.Tick += async (sender, args) =>
            {
                _updateCheckTimer.Stop();
                await CheckForWickedUpdatesAsync(false, null);
                if (!_windowClosing) _updateCheckTimer.Start();
            };
            Loaded += async (sender, args) =>
            {
                if (_settings.AutoUpdateEnabled != false)
                    await CheckForWickedUpdatesAsync(false, null);
                if (!_windowClosing) _updateCheckTimer.Start();
            };
        }

        private async Task CheckForWickedUpdatesAsync(bool userInitiated, TextBlock statusText)
        {
            if (_updateCheckInProgress || (!userInitiated && _settings.AutoUpdateEnabled == false)) return;
            _updateCheckInProgress = true;
            try
            {
                if (statusText != null) statusText.Text = "Status: Checking the official GitHub release channel…";
                var update = await WickedUpdater.CheckAsync();
                if (_windowClosing) return;
                Version installed = typeof(MainWindow).Assembly.GetName().Version;
                if (update == null || update.Version <= installed)
                {
                    if (statusText != null) statusText.Text = "Status: You are up to date (" + installed + ")";
                    if (userInitiated) ShowToast("Wicked Music is up to date");
                    return;
                }

                if (!userInitiated && string.Equals(_settings.LastDismissedUpdateVersion, update.Version.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    if (statusText != null) statusText.Text = "Status: Update " + update.Version + " was previously dismissed";
                    return;
                }

                string message = "Wicked Music " + update.Version + " is available.\n\nInstalled: " + installed +
                    "\nNew version: " + update.Version + "\n\nDownload and verify the update now?";
                if (!string.IsNullOrWhiteSpace(update.ReleaseNotes))
                    message += "\n\nRelease notes:\n" + update.ReleaseNotes;
                if (statusText != null) statusText.Text = "Status: Update " + update.Version + " is available";
                string updateNotice = "Wicked Music " + update.Version + " is available";
                ShowToast(updateNotice);
                bool minimizedToTray = _trayIcon != null && _trayIcon.Visible && WindowState == WindowState.Minimized;
                if (minimizedToTray)
                {
                    _trayIcon.ShowBalloonTip(10000, "Wicked Music update", updateNotice + ". Choose Check for Updates from the tray menu when ready.",
                        System.Windows.Forms.ToolTipIcon.Info);
                    if (!userInitiated)
                    {
                        if (statusText != null) statusText.Text = "Status: Update available; waiting until Wicked Music is restored";
                        return;
                    }
                }
                var answer = MessageBox.Show(this, message, "Wicked Music Update Available", MessageBoxButton.YesNo, MessageBoxImage.Information);
                if (answer != MessageBoxResult.Yes)
                {
                    _settings.LastDismissedUpdateVersion = update.Version.ToString();
                    SettingsStore.Save(_settings);
                    return;
                }

                if (statusText != null) statusText.Text = "Status: Downloading and verifying update…";
                string executable = Process.GetCurrentProcess().MainModule.FileName;
                string installDirectory = System.IO.Path.GetDirectoryName(executable);
                await WickedUpdater.DownloadAndStageAsync(update, installDirectory, Process.GetCurrentProcess().Id);
                if (statusText != null) statusText.Text = "Status: Verified. Closing to install and restart…";
                ShowToast("Update verified. Restarting Wicked Music…");
                Close();
            }
            catch (Exception ex)
            {
                if (statusText != null) statusText.Text = "Status: Update check failed — " + ex.Message;
                if (userInitiated) MessageBox.Show(this, "Wicked Music could not check or install the update.\n\n" + ex.Message,
                    "Wicked Music Updater", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _updateCheckInProgress = false;
            }
        }

        private void CompactMemory(int keepArtCount)
        {
            try
            {
                OnlineSearchService.TrimArtworkCache(keepArtCount);
                GC.Collect(1, GCCollectionMode.Optimized, false);
                SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        }

        private void QueueSettingsSave()
        {
            if (_settingsSaveTimer == null) return;
            _settingsSaveTimer.Stop();
            _settingsSaveTimer.Start();
        }

        private static ImageSource CreateTaskbarGlyph(string pathData, bool filled)
        {
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
            var geo = VesperIcons.GetGeometry(pathData);
            var brush = Brushes.White;
            var pen = filled ? null : new Pen(brush, 2.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            group.Children.Add(new GeometryDrawing(filled ? brush : null, pen, geo));
            var di = new DrawingImage(group);
            di.Freeze();
            return di;
        }

        private void InitTaskbarControls()
        {
            try
            {
                _tbPlayImg = CreateTaskbarGlyph(VesperIcons.PlayFill, true);
                _tbPauseImg = CreateTaskbarGlyph(VesperIcons.PauseFill, true);
                var prevImg = CreateTaskbarGlyph(VesperIcons.Prev, false);
                var nextImg = CreateTaskbarGlyph(VesperIcons.Next, false);

                _tbPrev = new ThumbButtonInfo { Description = "Previous Track", ImageSource = prevImg };
                _tbPrev.Click += (s, e) => PlayPrevious();

                _tbPlayPause = new ThumbButtonInfo { Description = "Play", ImageSource = _tbPlayImg };
                _tbPlayPause.Click += (s, e) => TogglePlayPause();

                _tbNext = new ThumbButtonInfo { Description = "Next Track", ImageSource = nextImg };
                _tbNext.Click += (s, e) => PlayNext(true);

                var info = new TaskbarItemInfo();
                info.ThumbButtonInfos.Add(_tbPrev);
                info.ThumbButtonInfos.Add(_tbPlayPause);
                info.ThumbButtonInfos.Add(_tbNext);
                TaskbarItemInfo = info;
            }
            catch { }
        }

        private void RestoreFromTray()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private void SyncTrayIconVisibility()
        {
            try
            {
                if (_settings.MinimizeToTray)
                {
                    if (_trayIcon == null)
                    {
                        var ctx = new System.Windows.Forms.ContextMenuStrip();
                        ctx.Items.Add("Restore Wicked Music", null, (s, e) => Dispatcher.BeginInvoke((Action)RestoreFromTray));
                        ctx.Items.Add("Play / Pause", null, (s, e) => Dispatcher.BeginInvoke((Action)TogglePlayPause));
                        ctx.Items.Add("Next Track", null, (s, e) => Dispatcher.BeginInvoke((Action)(() => PlayNext(true))));
                        ctx.Items.Add("Check for Updates", null, (s, e) =>
                            Dispatcher.BeginInvoke((Action)(async () =>
                            {
                                RestoreFromTray();
                                await CheckForWickedUpdatesAsync(true, null);
                            })));
                        ctx.Items.Add("Open Update Page", null, (s, e) =>
                            Dispatcher.BeginInvoke((Action)(() =>
                            {
                                try { Process.Start(new ProcessStartInfo("https://github.com/Tone730/Wicked-Music/releases/latest") { UseShellExecute = true }); }
                                catch { ShowToast("Could not open the update page"); }
                            })));
                        ctx.Items.Add("Exit Wicked Music", null, (s, e) => Dispatcher.BeginInvoke((Action)Close));

                        System.Drawing.Icon trayIco = null;
                        try
                        {
                            string exe = Process.GetCurrentProcess().MainModule.FileName;
                            trayIco = System.Drawing.Icon.ExtractAssociatedIcon(exe);
                        }
                        catch { }

                        _trayIcon = new System.Windows.Forms.NotifyIcon
                        {
                            Icon = trayIco ?? System.Drawing.SystemIcons.Application,
                            Text = "Wicked Music",
                            ContextMenuStrip = ctx,
                            Visible = true
                        };
                        _trayIcon.MouseClick += (s, e) =>
                        {
                            if (e.Button == System.Windows.Forms.MouseButtons.Left)
                                Dispatcher.BeginInvoke((Action)RestoreFromTray);
                        };
                    }
                    else
                    {
                        _trayIcon.Visible = true;
                    }
                }
                else
                {
                    DisposeTrayIcon();
                }
            }
            catch { }
        }

        private void DisposeTrayIcon()
        {
            if (_trayIcon != null)
            {
                try
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                }
                catch { }
                _trayIcon = null;
            }
        }

        private static string ColorToHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", c.A, c.R, c.G, c.B);
        }

        private void InitCachedStyles()
        {
            string trackHex = ColorToHex(WpfTheme.TrackBgBrush.Color);
            string fillHex = ColorToHex(WpfTheme.SliderFillBrush.Color);
            string thumbHex = ColorToHex(WpfTheme.LinkAccentBrush.Color);
            string thumbCoreHex = ColorToHex(WpfTheme.IsLightTheme ? Color.FromRgb(0, 102, 204) : Color.FromRgb(255, 255, 255));

            string sliderTplXaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>" +
                "  <Grid Background='Transparent' Height='20' VerticalAlignment='Center'>" +
                "    <Border x:Name='BgTrack' Height='4' CornerRadius='2' Background='" + trackHex + "' VerticalAlignment='Center' />" +
                "    <Track x:Name='PART_Track' VerticalAlignment='Center'>" +
                "      <Track.DecreaseRepeatButton>" +
                "        <RepeatButton IsHitTestVisible='False' Focusable='False'>" +
                "          <RepeatButton.Template>" +
                "            <ControlTemplate TargetType='RepeatButton'>" +
                "              <Border Background='Transparent' Height='18'><Border x:Name='FillBar' Height='4' CornerRadius='2' Background='" + fillHex + "' VerticalAlignment='Center' /></Border>" +
                "            </ControlTemplate>" +
                "          </RepeatButton.Template>" +
                "        </RepeatButton>" +
                "      </Track.DecreaseRepeatButton>" +
                "      <Track.IncreaseRepeatButton>" +
                "        <RepeatButton IsHitTestVisible='False' Focusable='False'>" +
                "          <RepeatButton.Template>" +
                "            <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent' Height='18' /></ControlTemplate>" +
                "          </RepeatButton.Template>" +
                "        </RepeatButton>" +
                "      </Track.IncreaseRepeatButton>" +
                "      <Track.Thumb>" +
                "        <Thumb Cursor='Hand'>" +
                "          <Thumb.Template>" +
                "            <ControlTemplate TargetType='Thumb'>" +
                "              <Grid Width='18' Height='20' Background='Transparent'>" +
                "                <Ellipse x:Name='ThumbDot' Width='12' Height='12' Fill='" + thumbCoreHex + "' Stroke='" + thumbHex + "' StrokeThickness='1.8' HorizontalAlignment='Center' VerticalAlignment='Center' />" +
                "              </Grid>" +
                "              <ControlTemplate.Triggers>" +
                "                <Trigger Property='IsMouseOver' Value='True'>" +
                "                  <Setter TargetName='ThumbDot' Property='Width' Value='14' />" +
                "                  <Setter TargetName='ThumbDot' Property='Height' Value='14' />" +
                "                </Trigger>" +
                "              </ControlTemplate.Triggers>" +
                "            </ControlTemplate>" +
                "          </Thumb.Template>" +
                "        </Thumb>" +
                "      </Track.Thumb>" +
                "    </Track>" +
                "  </Grid>" +
                "  <ControlTemplate.Triggers>" +
                "    <Trigger Property='IsMouseOver' Value='True'>" +
                "      <Setter TargetName='BgTrack' Property='Height' Value='6' />" +
                "    </Trigger>" +
                "  </ControlTemplate.Triggers>" +
                "</ControlTemplate>";
            _cachedSliderTemplate = (ControlTemplate)XamlReader.Parse(sliderTplXaml);

            Color hoverNeutral = WpfTheme.SubtlePillHoverBrush.Color;
            Color pressNeutral = WpfTheme.ActivePillBrush.Color;
            Color accentHover = WpfTheme.AccentHoverBrush.Color;
            Color accentPress = WpfTheme.AccentPressedBrush.Color;
            Color linkSoftHover = Color.FromArgb(28, WpfTheme.LinkAccentBrush.Color.R, WpfTheme.LinkAccentBrush.Color.G, WpfTheme.LinkAccentBrush.Color.B);
            Color linkSoftPress = Color.FromArgb(48, WpfTheme.LinkAccentBrush.Color.R, WpfTheme.LinkAccentBrush.Color.G, WpfTheme.LinkAccentBrush.Color.B);

            _cachedLeftPillStyle = BuildButtonStyle(11, HorizontalAlignment.Left, hoverNeutral, pressNeutral, null, false);
            _cachedGhostStyle = BuildButtonStyle(8, HorizontalAlignment.Center, hoverNeutral, pressNeutral, null, false);
            _cachedActionPillStyle = BuildButtonStyle(17, HorizontalAlignment.Center, hoverNeutral, pressNeutral, null, false);
            _cachedActionAccentStyle = BuildButtonStyle(17, HorizontalAlignment.Center, accentHover, accentPress, WpfTheme.AccentBrush, true);
            _cachedSecondaryPillStyle = BuildButtonStyle(17, HorizontalAlignment.Center, linkSoftHover, linkSoftPress, Brushes.Transparent, false, WpfTheme.LinkAccentBrush, 1.0);
            _cachedCircleAccentStyle = BuildButtonStyle(20, HorizontalAlignment.Center, accentHover, accentPress, WpfTheme.AccentBrush, true);
            _cachedMiniCircleAccentStyle = BuildButtonStyle(16, HorizontalAlignment.Center, accentHover, accentPress, WpfTheme.AccentBrush, true);
            _cachedCaptionStyle = BuildButtonStyle(8, HorizontalAlignment.Center, hoverNeutral, pressNeutral, null, false);
            _cachedCloseCaptionStyle = BuildButtonStyle(8, HorizontalAlignment.Center, Color.FromArgb(215, 200, 38, 38), Color.FromArgb(245, 168, 22, 22), null, false);

            _cachedHoverCardStyle = new Style(typeof(Border));
            var cHover = new Trigger { Property = IsMouseOverProperty, Value = true };
            cHover.Setters.Add(new Setter(Border.BackgroundProperty, WpfTheme.CardHoverBrush));
            _cachedHoverCardStyle.Triggers.Add(cHover);
        }

        private Style BuildButtonStyle(
            double radius,
            HorizontalAlignment contentAlign,
            Color hoverBg,
            Color pressedBg,
            Brush forcedBg,
            bool isPrimaryAccent,
            Brush forcedBorderBrush = null,
            double forcedBorderWidth = 0.0)
        {
            var style = new Style(typeof(Button));
            if (forcedBg != null) style.Setters.Add(new Setter(BackgroundProperty, forcedBg));
            if (forcedBorderBrush != null)
            {
                style.Setters.Add(new Setter(BorderBrushProperty, forcedBorderBrush));
                style.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(forcedBorderWidth)));
            }

            string alignStr = contentAlign.ToString();
            string radiusStr = radius.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string hoverHex = ColorToHex(hoverBg);
            string pressHex = ColorToHex(pressedBg);
            string focusRingHex = ColorToHex(WpfTheme.AccentHoverBrush.Color);
            double hoverScale = isPrimaryAccent ? 1.03 : 1.018;
            string hoverScaleStr = hoverScale.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string animHoverDur = CanAnimate ? "0:0:0.13" : "0:0:0";
            string animPressDur = CanAnimate ? "0:0:0.08" : "0:0:0";
            string animReleaseDur = CanAnimate ? "0:0:0.15" : "0:0:0";

            // ui.md system-wide micro-interaction: transform: scale(0.95) on active/pressed + #0071e3 focus ring
            string tplXaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "  <Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='" + radiusStr + "' Padding='{TemplateBinding Padding}' RenderTransformOrigin='0.5,0.5'>" +
                "    <Border.RenderTransform><ScaleTransform ScaleX='1' ScaleY='1' /></Border.RenderTransform>" +
                "    <ContentPresenter HorizontalAlignment='" + alignStr + "' VerticalAlignment='Center' />" +
                "  </Border>" +
                "  <ControlTemplate.Triggers>" +
                "    <Trigger Property='IsMouseOver' Value='True'>" +
                "      <Setter TargetName='bd' Property='Background' Value='" + hoverHex + "' />" +
                "      <Trigger.EnterActions><BeginStoryboard><Storyboard>" +
                "        <DoubleAnimation Storyboard.TargetName='bd' Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleX)' To='" + hoverScaleStr + "' Duration='" + animHoverDur + "'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut' /></DoubleAnimation.EasingFunction></DoubleAnimation>" +
                "        <DoubleAnimation Storyboard.TargetName='bd' Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleY)' To='" + hoverScaleStr + "' Duration='" + animHoverDur + "'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut' /></DoubleAnimation.EasingFunction></DoubleAnimation>" +
                "      </Storyboard></BeginStoryboard></Trigger.EnterActions>" +
                "      <Trigger.ExitActions><BeginStoryboard><Storyboard>" +
                "        <DoubleAnimation Storyboard.TargetName='bd' Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleX)' To='1' Duration='" + animReleaseDur + "'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut' /></DoubleAnimation.EasingFunction></DoubleAnimation>" +
                "        <DoubleAnimation Storyboard.TargetName='bd' Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleY)' To='1' Duration='" + animReleaseDur + "'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut' /></DoubleAnimation.EasingFunction></DoubleAnimation>" +
                "      </Storyboard></BeginStoryboard></Trigger.ExitActions>" +
                "    </Trigger>" +
                "    <Trigger Property='IsPressed' Value='True'>" +
                "      <Setter TargetName='bd' Property='Background' Value='" + pressHex + "' />" +
                "      <Trigger.EnterActions><BeginStoryboard><Storyboard>" +
                "        <DoubleAnimation Storyboard.TargetName='bd' Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleX)' To='0.95' Duration='" + animPressDur + "'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut' /></DoubleAnimation.EasingFunction></DoubleAnimation>" +
                "        <DoubleAnimation Storyboard.TargetName='bd' Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleY)' To='0.95' Duration='" + animPressDur + "'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut' /></DoubleAnimation.EasingFunction></DoubleAnimation>" +
                "      </Storyboard></BeginStoryboard></Trigger.EnterActions>" +
                "      <Trigger.ExitActions><BeginStoryboard><Storyboard>" +
                "        <DoubleAnimation Storyboard.TargetName='bd' Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleX)' To='1' Duration='" + animReleaseDur + "'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut' /></DoubleAnimation.EasingFunction></DoubleAnimation>" +
                "        <DoubleAnimation Storyboard.TargetName='bd' Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleY)' To='1' Duration='" + animReleaseDur + "'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut' /></DoubleAnimation.EasingFunction></DoubleAnimation>" +
                "      </Storyboard></BeginStoryboard></Trigger.ExitActions>" +
                "    </Trigger>" +
                "    <Trigger Property='IsKeyboardFocused' Value='True'>" +
                "      <Setter TargetName='bd' Property='BorderBrush' Value='" + focusRingHex + "' />" +
                "      <Setter TargetName='bd' Property='BorderThickness' Value='2' />" +
                "    </Trigger>" +
                "  </ControlTemplate.Triggers>" +
                "</ControlTemplate>";

            var tpl = (ControlTemplate)XamlReader.Parse(tplXaml);
            style.Setters.Add(new Setter(TemplateProperty, tpl));
            return style;
        }

        private void ApplyGlobalControlStyles()
        {
            if (_themeResourceDict != null)
            {
                Resources.MergedDictionaries.Remove(_themeResourceDict);
                if (Application.Current != null) Application.Current.Resources.MergedDictionaries.Remove(_themeResourceDict);
                _themeResourceDict = null;
            }

            string fgHex = ColorToHex(WpfTheme.TextPrimaryBrush.Color);
            string menuBgHex = ColorToHex(WpfTheme.DialogBgBrush.Color);
            string menuBorderHex = ColorToHex(WpfTheme.IsLightTheme ? Color.FromRgb(218, 220, 228) : Color.FromArgb(44, 255, 255, 255));
            string menuHiHex = ColorToHex(WpfTheme.IsLightTheme ? Color.FromArgb(24, 0, 102, 204) : Color.FromArgb(38, 255, 255, 255));
            string sepHex = ColorToHex(WpfTheme.HairlineBrush.Color);
            string scrollThumbHex = ColorToHex(WpfTheme.TrackBgBrush.Color);
            string scrollHoverHex = ColorToHex(WpfTheme.SubtlePillHoverBrush.Color);
            string chkTrackHex = ColorToHex(WpfTheme.IsLightTheme ? Color.FromRgb(234, 214, 210) : Color.FromRgb(56, 46, 50));
            string chkKnobOffHex = ColorToHex(Color.FromRgb(236, 238, 244));
            string chkOnHex = ColorToHex(WpfTheme.AccentBrush.Color);
            string chkAnimDur = CanAnimate ? "0:0:0.22" : "0:0:0";
            string chkBackDur = CanAnimate ? "0:0:0.18" : "0:0:0";
            string tooltipBgHex = ColorToHex(WpfTheme.ToastBgBrush.Color);
            string tooltipFgHex = ColorToHex(WpfTheme.AccentForegroundBrush.Color);

            string globalResourcesXaml =
                "<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "  <Style TargetType='ScrollBar'>" +
                "    <Setter Property='Width' Value='6'/>" +
                "    <Setter Property='MinWidth' Value='6'/>" +
                "    <Setter Property='Background' Value='Transparent'/>" +
                "    <Setter Property='Template'>" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType='ScrollBar'>" +
                "          <Grid Background='Transparent'>" +
                "            <Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "              <Track.Thumb>" +
                "                <Thumb>" +
                "                  <Thumb.Template>" +
                "                    <ControlTemplate TargetType='Thumb'>" +
                "                      <Border x:Name='ThumbBd' CornerRadius='3' Background='" + scrollThumbHex + "' Margin='1,2'/>" +
                "                      <ControlTemplate.Triggers>" +
                "                        <Trigger Property='IsMouseOver' Value='True'>" +
                "                          <Setter TargetName='ThumbBd' Property='Background' Value='" + scrollHoverHex + "'/>" +
                "                        </Trigger>" +
                "                      </ControlTemplate.Triggers>" +
                "                    </ControlTemplate>" +
                "                  </Thumb.Template>" +
                "                </Thumb>" +
                "              </Track.Thumb>" +
                "            </Track>" +
                "          </Grid>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +
                "  <Style TargetType='CheckBox'>" +
                "    <Setter Property='Foreground' Value='" + fgHex + "'/>" +
                "    <Setter Property='Cursor' Value='Hand'/>" +
                "    <Setter Property='Template'>" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType='CheckBox'>" +
                "          <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>" +
                "            <Border x:Name='Box' Width='52' Height='24' CornerRadius='12' Background='" + chkTrackHex + "' BorderBrush='" + menuBorderHex + "' BorderThickness='1' Margin='0,0,12,0'>" +
                "              <Border x:Name='Knob' Width='26' Height='18' CornerRadius='9' HorizontalAlignment='Left' Margin='2,0,0,0' BorderBrush='#40FFFFFF' BorderThickness='1'>" +
                "                <Border.Background>" +
                "                  <LinearGradientBrush StartPoint='0,0' EndPoint='0,1'>" +
                "                    <GradientStop Color='#FFFFFFFF' Offset='0'/>" +
                "                    <GradientStop Color='" + chkKnobOffHex + "' Offset='1'/>" +
                "                  </LinearGradientBrush>" +
                "                </Border.Background>" +
                "                <Border.RenderTransform><TranslateTransform X='0'/></Border.RenderTransform>" +
                "              </Border>" +
                "            </Border>" +
                "            <ContentPresenter VerticalAlignment='Center'/>" +
                "          </StackPanel>" +
                "          <ControlTemplate.Triggers>" +
                "            <Trigger Property='IsChecked' Value='True'>" +
                "              <Setter TargetName='Box' Property='Background' Value='" + chkOnHex + "'/>" +
                "              <Trigger.EnterActions><BeginStoryboard><Storyboard>" +
                "                <DoubleAnimation Storyboard.TargetName='Knob' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='20' Duration='" + chkAnimDur + "'><DoubleAnimation.EasingFunction><BackEase Amplitude='0.45' EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation>" +
                "              </Storyboard></BeginStoryboard></Trigger.EnterActions>" +
                "              <Trigger.ExitActions><BeginStoryboard><Storyboard>" +
                "                <DoubleAnimation Storyboard.TargetName='Knob' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='0' Duration='" + chkBackDur + "'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation>" +
                "              </Storyboard></BeginStoryboard></Trigger.ExitActions>" +
                "            </Trigger>" +
                "          </ControlTemplate.Triggers>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +
                "  <Style TargetType='ToolTip'>" +
                "    <Setter Property='Background' Value='" + tooltipBgHex + "'/>" +
                "    <Setter Property='BorderThickness' Value='0'/>" +
                "    <Setter Property='Foreground' Value='" + tooltipFgHex + "'/>" +
                "    <Setter Property='Padding' Value='10,5'/>" +
                "    <Setter Property='FontSize' Value='11.5'/>" +
                "  </Style>" +
                "</ResourceDictionary>";

            string ctxXaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ContextMenu'>" +
                "  <Setter Property='OverridesDefaultStyle' Value='True'/>" +
                "  <Setter Property='SnapsToDevicePixels' Value='True'/>" +
                "  <Setter Property='HasDropShadow' Value='False'/>" +
                "  <Setter Property='Background' Value='" + menuBgHex + "'/>" +
                "  <Setter Property='BorderBrush' Value='" + menuBorderHex + "'/>" +
                "  <Setter Property='BorderThickness' Value='1'/>" +
                "  <Setter Property='Foreground' Value='" + fgHex + "'/>" +
                "  <Setter Property='Padding' Value='6'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='ContextMenu'>" +
                "        <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='14' Padding='{TemplateBinding Padding}'>" +
                "          <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>" +
                "        </Border>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";

            string itemXaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='MenuItem'>" +
                "  <Setter Property='OverridesDefaultStyle' Value='True'/>" +
                "  <Setter Property='Foreground' Value='" + fgHex + "'/>" +
                "  <Setter Property='Padding' Value='12,8'/>" +
                "  <Setter Property='FontSize' Value='12.5'/>" +
                "  <Setter Property='FontWeight' Value='SemiBold'/>" +
                "  <Setter Property='Cursor' Value='Hand'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='MenuItem'>" +
                "        <Border x:Name='Bd' Background='Transparent' CornerRadius='9' Padding='{TemplateBinding Padding}' Margin='0,1,0,1'>" +
                "          <Grid>" +
                "            <Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>" +
                "            <ContentPresenter ContentSource='Header' VerticalAlignment='Center' RecognizesAccessKey='True'/>" +
                "            <TextBlock x:Name='SubArrow' Grid.Column='1' Text='\u203A' FontSize='14' Margin='14,-1,0,0' Opacity='0.65' Visibility='Collapsed' VerticalAlignment='Center'/>" +
                "            <Popup x:Name='PART_Popup' Placement='Right' HorizontalOffset='4' IsOpen='{TemplateBinding IsSubmenuOpen}' AllowsTransparency='True' Focusable='False'>" +
                "              <Border Background='" + menuBgHex + "' BorderBrush='" + menuBorderHex + "' BorderThickness='1' CornerRadius='14' Padding='6'>" +
                "                <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>" +
                "              </Border>" +
                "            </Popup>" +
                "          </Grid>" +
                "        </Border>" +
                "        <ControlTemplate.Triggers>" +
                "          <Trigger Property='HasItems' Value='True'>" +
                "            <Setter TargetName='SubArrow' Property='Visibility' Value='Visible'/>" +
                "          </Trigger>" +
                "          <Trigger Property='IsEnabled' Value='False'>" +
                "            <Setter Property='Opacity' Value='0.55'/>" +
                "            <Setter Property='Cursor' Value='Arrow'/>" +
                "          </Trigger>" +
                "          <MultiTrigger>" +
                "            <MultiTrigger.Conditions>" +
                "              <Condition Property='IsHighlighted' Value='True'/>" +
                "              <Condition Property='IsEnabled' Value='True'/>" +
                "            </MultiTrigger.Conditions>" +
                "            <Setter TargetName='Bd' Property='Background' Value='" + menuHiHex + "'/>" +
                "          </MultiTrigger>" +
                "        </ControlTemplate.Triggers>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";

            string sepXaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Separator'>" +
                "  <Setter Property='OverridesDefaultStyle' Value='True'/>" +
                "  <Setter Property='Margin' Value='8,4,8,4'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='Separator'>" +
                "        <Border Height='1' Background='" + sepHex + "'/>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";

            _contextMenuStyle = (Style)XamlReader.Parse(ctxXaml);
            _menuItemStyle = (Style)XamlReader.Parse(itemXaml);
            _menuSeparatorStyle = (Style)XamlReader.Parse(sepXaml);

            _themeResourceDict = (ResourceDictionary)XamlReader.Parse(globalResourcesXaml);
            _themeResourceDict[typeof(ContextMenu)] = _contextMenuStyle;
            _themeResourceDict[typeof(MenuItem)] = _menuItemStyle;
            _themeResourceDict[typeof(Separator)] = _menuSeparatorStyle;

            Resources.MergedDictionaries.Add(_themeResourceDict);
            if (Application.Current != null)
            {
                Application.Current.Resources.MergedDictionaries.Add(_themeResourceDict);
            }
        }

        private void ApplyMenuStyles(ItemsControl parent)
        {
            if (parent == null) return;
            var ctx = parent as ContextMenu;
            if (ctx != null && _contextMenuStyle != null) ctx.Style = _contextMenuStyle;
            foreach (object obj in parent.Items)
            {
                var sep = obj as Separator;
                if (sep != null && _menuSeparatorStyle != null)
                {
                    sep.Style = _menuSeparatorStyle;
                    continue;
                }
                var mi = obj as MenuItem;
                if (mi != null)
                {
                    if (_menuItemStyle != null) mi.Style = _menuItemStyle;
                    if (mi.HasItems) ApplyMenuStyles(mi);
                }
            }
        }

        private void LoadFeed(string genre)
        {
            _activeFeedGenre = genre;
            _displayLimit = 12;
            int seq = ++_feedSeq;
            _isLoadingFeed = true;
            if (_viewMode == ViewMode.Discover) RenderStage(false);

            OnlineSearchService.FetchFeedAsync(genre, (tracks, err) =>
            {
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    if (seq != _feedSeq) return;
                    _isLoadingFeed = false;
                    _feedTracks = tracks ?? new List<Track>();
                    if (!_hasUserStartedPlayback && _feedTracks.Count > 0)
                    {
                        _playQueue = new List<Track>(_feedTracks);
                        SetCurrentTrackDisplay(_feedTracks[0], 0, false);
                        if (!_settings.GameSafeMode && !_audio.IsLoading && !_audio.IsPlaying)
                        {
                            _audio.PreloadTrackAsync(_feedTracks[0]);
                        }
                    }
                    else if (_currentTrack == null && _feedTracks.Count > 0)
                    {
                        _playQueue = new List<Track>(_feedTracks);
                        SetCurrentTrackDisplay(_feedTracks[0], 0, false);
                    }
                    else if (_playQueue.Count <= 1 && !_audio.IsPlaying && _feedTracks.Count > 1)
                    {
                        _playQueue = new List<Track>(_feedTracks);
                        int matchIdx = _currentTrack != null ? _playQueue.FindIndex(t => t != null && t.Id == _currentTrack.Id) : -1;
                        if (matchIdx >= 0) _queueIndex = matchIdx;
                    }
                    RefreshSuggestedTracks();
                    if (_viewMode == ViewMode.Discover) RenderStage(true);
                    CompactMemory(28);
                }));
            });
        }

        private void WireAudioEvents()
        {
            _audio.StreamBuffering += (s, pct) =>
            {
                _playerSignalPath.Text = pct > 0 ? string.Format("BUFFERING {0}%", pct) : "LOADING STREAM...";
            };
            _audio.StemStatusChanged += (s, msg) =>
            {
                _playerSignalPath.Text = msg;
                if (_miniLyricText != null) _miniLyricText.Text = msg;
            };
            _audio.StreamOpened += (s, e) =>
            {
                _consecutiveStreamFailures = 0;
                _playerSignalPath.Text = FormatSignalLabel();
                DiscordRichPresenceService.Update(_currentTrack, true);
                SyncPlayPauseVisuals(true);
                EnsureActiveTimers(true);
                UpdateActiveRowVisuals();
                PreloadUpcomingTrack();
            };
            _audio.StreamFailed += (s, msg) =>
            {
                _playerSignalPath.Text = "STREAM ERROR";
                if (_settings.AutoPlayNext && _playQueue != null && _playQueue.Count > 1 && _consecutiveStreamFailures < 2)
                {
                    _consecutiveStreamFailures++;
                    ShowToast("Stream unavailable \u2014 skipping to next track...");
                    PlayNext(false);
                    return;
                }
                _consecutiveStreamFailures = 0;
                DiscordRichPresenceService.Update(_currentTrack, false);
                SyncPlayPauseVisuals(false);
                _playbackTimer.Stop();
                UpdateActiveRowVisuals();
            };
            _audio.TrackEnded += (s, e) =>
            {
                MarkCurrentPodcastEpisodePlayed();
                if (_settings.AutoPlayNext) PlayNext(false);
                else
                {
                    DiscordRichPresenceService.Update(_currentTrack, false);
                    SyncPlayPauseVisuals(false);
                    _playbackTimer.Stop();
                    UpdateActiveRowVisuals();
                }
            };
        }

        private string FormatSignalLabel()
        {
            string baseSrc = "FULL AUDIO";
            if (_currentTrack != null)
            {
                if (_currentTrack.IsLiveStream) baseSrc = "LIVE RADIO";
                else if (!string.IsNullOrWhiteSpace(_currentTrack.PreviewUrl)
                    && string.IsNullOrWhiteSpace(_currentTrack.SourceUrl)
                    && string.IsNullOrWhiteSpace(_currentTrack.YouTubeId)) baseSrc = "30-SEC PREVIEW";
                else if (!string.IsNullOrWhiteSpace(_currentTrack.YouTubeId)) baseSrc = "YT MUSIC";
                else if (string.Equals(_currentTrack.SourceProvider, "Audius", StringComparison.OrdinalIgnoreCase)) baseSrc = "AUDIUS FULL TRACK";
                else if (string.Equals(_currentTrack.SourceProvider, "Jamendo", StringComparison.OrdinalIgnoreCase)) baseSrc = "JAMENDO FULL TRACK";
            }
            StemMode mode = (StemMode)_settings.StemMode;
            if (mode == StemMode.VocalsFocus) return baseSrc + "  •  VOCALS ISOLATED";
            if (mode == StemMode.Instrumental) return baseSrc + "  •  INSTRUMENTAL";
            return baseSrc + (baseSrc == "LIVE RADIO" ? "  •  LIVE STREAM" : "  •  FULL STREAM");
        }

        private void BuildRootUi()
        {
            _stemGliders.Clear();
            _rootRevealScale = new ScaleTransform(1.0, 1.0);
            _rootShell = new Border
            {
                Background = WpfTheme.BackdropGradientBrush,
                BorderBrush = WpfTheme.SubtleShellEdgeBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(22),
                Margin = new Thickness(4),
                ClipToBounds = true,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _rootRevealScale
            };

            AttachWindowDragAndMenu(_rootShell);

            var rootLayers = new Grid();

            _topAuraOverlay = new Border { IsHitTestVisible = false };
            ApplyStaticAmbientBrush(WpfTheme.ThemeGlowColor, WpfTheme.ThemeSecondaryGlowColor);
            rootLayers.Children.Add(_topAuraOverlay);

            _shellGrid = new Grid();
            _shellGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _shellGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _topSplitGrid = new Grid();
            _topSplitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(222) });
            _topSplitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _sidebarRail = BuildBorderlessSidebar();
            Grid.SetColumn(_sidebarRail, 0);
            _topSplitGrid.Children.Add(_sidebarRail);

            var mainWorkspace = new Grid();
            mainWorkspace.RowDefinitions.Add(new RowDefinition { Height = new GridLength(58) });
            mainWorkspace.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topBar = BuildTopBar();
            Grid.SetRow(topBar, 0);
            mainWorkspace.Children.Add(topBar);

            var stage = BuildMainStage();
            Grid.SetRow(stage, 1);
            mainWorkspace.Children.Add(stage);

            Grid.SetColumn(mainWorkspace, 1);
            _topSplitGrid.Children.Add(mainWorkspace);

            Grid.SetRow(_topSplitGrid, 0);
            _shellGrid.Children.Add(_topSplitGrid);

            _consoleDeck = BuildBorderlessCapsuleConsole();
            Grid.SetRow(_consoleDeck, 1);
            _shellGrid.Children.Add(_consoleDeck);

            rootLayers.Children.Add(_shellGrid);

            _toastTransform = new TranslateTransform(0, 16);
            _toastScale = new ScaleTransform(1.0, 1.0);
            var toastTg = new TransformGroup();
            toastTg.Children.Add(_toastScale);
            toastTg.Children.Add(_toastTransform);

            _toastDot = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = WpfTheme.LinkAccentBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 9, 0)
            };
            _toastText = new TextBlock
            {
                FontFamily = WpfTheme.BodyFont,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.AccentForegroundBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            var toastRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            toastRow.Children.Add(_toastDot);
            toastRow.Children.Add(_toastText);
            _toastBorder = new Border
            {
                Background = WpfTheme.ToastBgBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(20),
                Padding = new Thickness(16, 9, 18, 9),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 26, 106),
                Opacity = 0,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = toastTg,
                Child = toastRow
            };
            rootLayers.Children.Add(_toastBorder);

            _rootShell.Child = rootLayers;
            Content = _rootShell;
        }

        private void AttachWindowDragAndMenu(FrameworkElement el)
        {
            el.MouseLeftButtonDown += (s, e) =>
            {
                if (FindInteractiveAncestor(e.OriginalSource as DependencyObject) != null) return;
                if (e.ClickCount == 2 && !_isMiniMode)
                {
                    WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                }
                else
                {
                    try { DragMove(); } catch { }
                }
            };
            el.MouseRightButtonUp += (s, e) =>
            {
                if (e.Handled) return;
                if (_isMiniMode)
                {
                    DependencyObject src = e.OriginalSource as DependencyObject;
                    while (src != null)
                    {
                        if (src is ButtonBase || src is Slider || src is Thumb || src is TextBoxBase) return;
                        src = GetSafeParent(src);
                    }
                    ShowWorkspaceContextMenu(el);
                    e.Handled = true;
                    return;
                }
                if (FindInteractiveAncestor(e.OriginalSource as DependencyObject) != null) return;
                ShowWorkspaceContextMenu(el);
                e.Handled = true;
            };
        }

        private static DependencyObject GetSafeParent(DependencyObject obj)
        {
            if (obj == null) return null;
            if (obj is Visual || obj is System.Windows.Media.Media3D.Visual3D)
                return VisualTreeHelper.GetParent(obj);
            return LogicalTreeHelper.GetParent(obj);
        }

        private static DependencyObject FindInteractiveAncestor(DependencyObject obj)
        {
            while (obj != null)
            {
                if (obj is ButtonBase || obj is TextBoxBase || obj is Slider || obj is Thumb || obj is ScrollBar)
                    return obj;
                var fe = obj as FrameworkElement;
                if (fe != null && fe.Tag as string == "interactive")
                    return fe;
                obj = GetSafeParent(obj);
            }
            return null;
        }

        private MenuItem CreateContextSectionHeader(string title)
        {
            return new MenuItem
            {
                IsEnabled = false,
                Padding = new Thickness(12, 5, 12, 3),
                Header = new TextBlock
                {
                    Text = title.ToUpperInvariant(),
                    FontFamily = WpfTheme.MonoFont,
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = WpfTheme.TextMutedBrush
                }
            };
        }

        private MenuItem CreateContextItem(string iconPath, string label, Action onClick, bool isChecked = false, bool filled = false)
        {
            var g = new Grid { VerticalAlignment = VerticalAlignment.Center };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            if (!string.IsNullOrEmpty(iconPath))
            {
                Brush iconBrush = isChecked ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.TextSecondaryBrush;
                var ico = VesperIcons.Create(iconPath, 13, iconBrush, filled, 1.85);
                ico.HorizontalAlignment = HorizontalAlignment.Left;
                ico.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(ico);
            }
            else if (isChecked)
            {
                var chk = VesperIcons.Create(VesperIcons.CheckMark, 12.5, WpfTheme.LinkAccentBrush, false, 2.2);
                chk.HorizontalAlignment = HorizontalAlignment.Left;
                chk.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(chk);
            }

            var tb = new TextBlock
            {
                Text = label,
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 12.5,
                FontWeight = isChecked ? FontWeights.Bold : FontWeights.SemiBold,
                Foreground = isChecked ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.TextPrimaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(tb, 1);
            g.Children.Add(tb);

            var mi = new MenuItem { Header = g };
            if (onClick != null) mi.Click += (s, e) => onClick();
            return mi;
        }

        private void ShowWorkspaceContextMenu(FrameworkElement target)
        {
            var menu = new ContextMenu();

            // — NOW PLAYING section —
            if (_currentTrack != null)
            {
                menu.Items.Add(CreateContextSectionHeader("Now Playing"));
                menu.Items.Add(CreateContextItem(
                    _audio.IsPlaying ? VesperIcons.PauseFill : VesperIcons.PlayFill,
                    (_audio.IsPlaying ? "Pause  \u2014  " : "Resume  \u2014  ") + TruncateStr(_currentTrack.Title, 32),
                    () => TogglePlayPause(),
                    false,
                    true));
                menu.Items.Add(CreateContextItem(VesperIcons.Next, "Skip to Next Track", () => PlayNext(true)));
                menu.Items.Add(CreateContextItem(VesperIcons.Prev, "Jump to Previous", () => PlayPrevious()));

                if (!string.IsNullOrWhiteSpace(_currentTrack.Artist))
                {
                    string creatorName = _currentTrack.Artist;
                    string artHint = _currentTrack.ArtworkUrl;
                    menu.Items.Add(CreateContextItem(
                        VesperIcons.Sparkles,
                        "Creator: " + TruncateStr(creatorName, 26),
                        () => { if (_isMiniMode) ToggleMiniMode(); OpenCreatorProfile(creatorName, artHint); }));
                }

                var stemMenu = CreateContextItem(VesperIcons.Vocals, "Audio Separation", null);
                stemMenu.Items.Add(CreateStemMenuItem("Original Mix", StemMode.Original));
                stemMenu.Items.Add(CreateStemMenuItem("Vocals Focus (Voice Isolation)", StemMode.VocalsFocus));
                stemMenu.Items.Add(CreateStemMenuItem("Instrumental (Karaoke)", StemMode.Instrumental));
                menu.Items.Add(stemMenu);
                menu.Items.Add(new Separator());
            }

            // — WINDOW & NAVIGATION —
            if (_isMiniMode)
            {
                menu.Items.Add(CreateContextSectionHeader("MiniHUD"));
                var miniSkinMenu = CreateContextItem(VesperIcons.Settings, "MiniHUD Skin", null);
                foreach (string skinName in new[] { "Glass", "Midnight", "Neon", "Frost", "Ember", "Minimal", "Winamp", "Xbox", "WMP 10", "iPod", "Alien", "Classic 95", "Carbon", "Ultra Bar" })
                {
                    string selectedSkin = skinName;
                    miniSkinMenu.Items.Add(CreateContextItem(null, selectedSkin,
                        () => { _settings.MiniHudSkin = selectedSkin; SettingsStore.Save(_settings); ApplyMiniHudSkin(); ShowToast("MiniHUD skin: " + selectedSkin); },
                        string.Equals(_settings.MiniHudSkin, selectedSkin, StringComparison.OrdinalIgnoreCase)));
                }
                menu.Items.Add(miniSkinMenu);
                menu.Items.Add(CreateContextItem(VesperIcons.Expand, "Restore Studio Window", () => ToggleMiniMode()));

                var resizeMiniMenu = CreateContextItem(VesperIcons.MiniHud, "Resize MiniHUD", null);
                AddMiniSizePresetItem(resizeMiniMenu, "Compact  330\u00d7126", 330, 126);
                AddMiniSizePresetItem(resizeMiniMenu, "Standard  360\u00d7138", 360, 138);
                AddMiniSizePresetItem(resizeMiniMenu, "Wide  430\u00d7154", 430, 154);
                AddMiniSizePresetItem(resizeMiniMenu, "Cinema  520\u00d7168", 520, 168);
                resizeMiniMenu.Items.Add(new Separator());
                resizeMiniMenu.Items.Add(CreateContextItem(
                    null,
                    "Drag Resize Edges",
                    () =>
                    {
                        _settings.MiniHudResizable = !_settings.MiniHudResizable;
                        SettingsStore.Save(_settings);
                        if (_isMiniMode) ResizeMode = _settings.MiniHudResizable ? ResizeMode.CanResizeWithGrip : ResizeMode.NoResize;
                        ShowToast(_settings.MiniHudResizable ? "Drag resize enabled" : "Size locked");
                    },
                    _settings.MiniHudResizable));
                menu.Items.Add(resizeMiniMenu);

                menu.Items.Add(CreateContextItem(
                    VesperIcons.Pin,
                    "Pin Above All Windows",
                    () =>
                    {
                        _settings.MiniPlayerAlwaysOnTop = !_settings.MiniPlayerAlwaysOnTop;
                        SettingsStore.Save(_settings);
                        Topmost = _settings.MiniPlayerAlwaysOnTop;
                        SyncPinControls();
                        ShowToast(_settings.MiniPlayerAlwaysOnTop ? "Pinned above all windows" : "Unpinned");
                    },
                    _settings.MiniPlayerAlwaysOnTop));

                var navSub = CreateContextItem(VesperIcons.Home, "Jump to View", null);
                AddNavContextItem(navSub, "Discover", ViewMode.Discover);
                AddNavContextItem(navSub, "Search", ViewMode.Search);
                AddNavContextItem(navSub, "Cinema Vocals", ViewMode.Vocals);
                AddNavContextItem(navSub, "Up Next & Queue", ViewMode.Queue);
                AddNavContextItem(navSub, "Account Profile", ViewMode.Profile);
                AddNavContextItem(navSub, "Settings", ViewMode.Settings);
                menu.Items.Add(navSub);
                menu.Items.Add(CreateContextItem(VesperIcons.AudioWave, "Open Soundboard", () => OpenSoundboard()));
                menu.Items.Add(CreateContextItem(VesperIcons.AudioWave, "Open Voice Changer", () => OpenVoiceChanger()));
                menu.Items.Add(CreateContextItem(null, "Open Classic Desktop Overlay", () => OpenClassicOverlay()));
            }
            else
            {
                menu.Items.Add(CreateContextSectionHeader("Navigate"));
                AddNavContextItem(menu, "Discover", ViewMode.Discover);
                AddNavContextItem(menu, "Search", ViewMode.Search);
                AddNavContextItem(menu, "Cinema Vocals", ViewMode.Vocals);
                AddNavContextItem(menu, "Up Next & Queue", ViewMode.Queue);
                AddNavContextItem(menu, "Account Profile", ViewMode.Profile);
                AddNavContextItem(menu, "Settings", ViewMode.Settings);
                menu.Items.Add(CreateContextItem(VesperIcons.AudioWave, "Open Soundboard", () => OpenSoundboard()));
                menu.Items.Add(CreateContextItem(VesperIcons.AudioWave, "Open Voice Changer", () => OpenVoiceChanger()));
                menu.Items.Add(CreateContextItem(null, "Open Classic Desktop Overlay", () => OpenClassicOverlay()));
                menu.Items.Add(new Separator());
                menu.Items.Add(CreateContextItem(VesperIcons.MiniHud, "Switch to MiniHUD (Ctrl+M)", () => ToggleMiniMode()));
            }

            // — SYSTEM —
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateContextSectionHeader("Playback & System"));
            menu.Items.Add(CreateContextItem(
                VesperIcons.Queue,
                "Auto-Play Next Track",
                () =>
                {
                    _settings.AutoPlayNext = !_settings.AutoPlayNext;
                    SettingsStore.Save(_settings);
                    ShowToast(_settings.AutoPlayNext ? "Auto-play ON" : "Auto-play OFF");
                },
                _settings.AutoPlayNext));

            menu.Items.Add(CreateContextItem(
                VesperIcons.AudioWave,
                "Gaming Eco Mode",
                () =>
                {
                    _settings.GameSafeMode = !_settings.GameSafeMode;
                    SettingsStore.Save(_settings);
                    SyncGlobalHotkeys();
                    ApplyEcoTimingSettings();
                    ShowToast(_settings.GameSafeMode ? "Gaming Eco Mode ON \u2014 low-footprint overlay" : "Gaming Eco Mode OFF");
                },
                _settings.GameSafeMode));

            menu.Items.Add(CreateContextItem(
                VesperIcons.Disc,
                "Optimize & Trim RAM Now",
                () => { CompactMemory(16); ShowToast("Memory trimmed cleanly"); }));

            ApplyMenuStyles(menu);
            target.ContextMenu = menu;
            menu.IsOpen = true;
        }

        private static string TruncateStr(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= maxLen) return s ?? string.Empty;
            return s.Substring(0, maxLen - 1) + "\u2026";
        }

        private void AddMiniSizePresetItem(MenuItem parent, string label, double w, double h)
        {
            bool cur = Math.Abs(_settings.MiniHudWidth - w) < 6 && Math.Abs(_settings.MiniHudHeight - h) < 6;
            parent.Items.Add(CreateContextItem(null, label, () => ApplyMiniHudSize(w, h), cur));
        }

        private void ApplyMiniHudSize(double w, double h)
        {
            double clampedW = Math.Max(310, Math.Min(680, w));
            double clampedH = Math.Max(124, Math.Min(240, h));
            _settings.MiniHudWidth = clampedW;
            _settings.MiniHudHeight = clampedH;
            SettingsStore.Save(_settings);
            if (!_isMiniMode) ToggleMiniMode();
            else
            {
                Width = clampedW;
                Height = clampedH;
                SyncMiniHudAdaptiveLayout(clampedW, clampedH);
                if (CanAnimate)
                {
                    var ease = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut };
                    _rootRevealScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                    _rootRevealScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                }
            }
            ShowToast(string.Format("MiniHUD resized to {0}\u00d7{1}", (int)clampedW, (int)clampedH));
        }

        private MenuItem CreateStemMenuItem(string label, StemMode mode)
        {
            bool active = (StemMode)_settings.StemMode == mode;
            return CreateContextItem(null, label, () => SwitchStemMode(mode), active);
        }

        private void OpenClassicOverlay()
        {
            if (_classicOverlayWindow != null && _classicOverlayWindow.IsVisible)
            {
                _classicOverlayWindow.Activate();
                return;
            }

            _classicOverlayWindow = new ClassicOverlayWindow(
                _settings,
                () => _currentTrack,
                () => _audio.GetPositionSeconds(),
                () => _audio.GetDurationSeconds(),
                () => _audio.IsPlaying,
                () => _audio.Volume,
                () => TogglePlayPause(),
                () => PlayPrevious(),
                () => PlayNext(true),
                seconds => _audio.SeekToSeconds(seconds),
                volume =>
                {
                    int safeVolume = Math.Max(0, Math.Min(100, volume));
                    _audio.Volume = safeVolume;
                    _settings.Volume = safeVolume;
                    SettingsStore.Save(_settings);
                },
                () =>
                {
                    if (_isMiniMode) ToggleMiniMode();
                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                    Activate();
                });
            _classicOverlayWindow.Closed += (s, e) => _classicOverlayWindow = null;
            _classicOverlayWindow.Show();
            _classicOverlayWindow.Activate();
        }

        private void OpenSoundboard()
        {
            if (_soundboardWindow != null)
            {
                if (_soundboardWindow.IsVisible)
                {
                    _soundboardWindow.Activate();
                    return;
                }
            }

            _soundboardWindow = new SoundboardWindow { Owner = this };
            _soundboardWindow.Closed += (s, e) => _soundboardWindow = null;
            _soundboardWindow.Show();
            _soundboardWindow.Activate();
        }

        private void OpenVoiceChanger()
        {
            if (_voiceChangerWindow != null && _voiceChangerWindow.IsVisible)
            {
                _voiceChangerWindow.Activate();
                return;
            }

            _voiceChangerWindow = new VoiceChangerWindow { Owner = this };
            _voiceChangerWindow.Closed += (s, e) => _voiceChangerWindow = null;
            _voiceChangerWindow.Show();
            _voiceChangerWindow.Activate();
        }

        private void AddNavContextItem(ItemsControl menu, string label, ViewMode targetMode)
        {
            bool active = _viewMode == targetMode;
            menu.Items.Add(CreateContextItem(null, label, () =>
            {
                if (_isMiniMode) ToggleMiniMode();
                SwitchView(targetMode);
            }, active));
        }

        private void ApplyStaticAmbientBrush(Color primary, Color secondary)
        {
            if (_topAuraOverlay == null) return;
            var radial = new RadialGradientBrush
            {
                Center = new Point(0.32, 0.08),
                GradientOrigin = new Point(0.32, 0.08),
                RadiusX = 0.78,
                RadiusY = 0.56
            };
            byte a0 = WpfTheme.IsLightTheme ? (byte)22 : (byte)46;
            byte a1 = WpfTheme.IsLightTheme ? (byte)8 : (byte)16;
            radial.GradientStops.Add(new GradientStop(Color.FromArgb(a0, primary.R, primary.G, primary.B), 0.0));
            radial.GradientStops.Add(new GradientStop(Color.FromArgb(a1, secondary.R, secondary.G, secondary.B), 0.48));
            radial.GradientStops.Add(new GradientStop(Color.FromArgb(0, primary.R, primary.G, primary.B), 1.0));
            radial.Freeze();
            _topAuraOverlay.Background = radial;
            if (CanAnimate)
            {
                _topAuraOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0.45, 1.0, TimeSpan.FromMilliseconds(360))
                {
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                });
            }
        }

        // ui.md single signature product-imagery elevation (without software DropShadowEffect overhead)
        private static Grid WrapCoverWithAppleShadow(FrameworkElement artFrame, double cornerRadius)
        {
            var host = new Grid
            {
                Width = artFrame.Width,
                Height = artFrame.Height,
                Margin = artFrame.Margin,
                HorizontalAlignment = artFrame.HorizontalAlignment,
                VerticalAlignment = artFrame.VerticalAlignment,
                Cursor = artFrame.Cursor,
                ToolTip = artFrame.ToolTip,
                Tag = artFrame.Tag
            };
            artFrame.Margin = new Thickness(0);

            host.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(cornerRadius + 2),
                Background = WpfTheme.ShadowOuterBrush,
                Margin = new Thickness(5, 8, -5, -8),
                IsHitTestVisible = false
            });
            host.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(cornerRadius + 1),
                Background = WpfTheme.ShadowInnerBrush,
                Margin = new Thickness(2, 4, -2, -4),
                IsHitTestVisible = false
            });
            host.Children.Add(artFrame);
            return host;
        }

        private void AnimateElementEntrance(UIElement el, double offsetY, int durationMs, int delayMs)
        {
            if (el == null || !CanAnimate) return;
            var tr = new TranslateTransform(0, 0);
            el.RenderTransform = tr;
            var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
            var delay = TimeSpan.FromMilliseconds(delayMs);
            var dur = TimeSpan.FromMilliseconds(durationMs);

            var slide = new DoubleAnimation(offsetY, 0, dur)
            {
                BeginTime = delay,
                EasingFunction = ease,
                FillBehavior = FillBehavior.Stop
            };
            var fade = new DoubleAnimation(0.0, 1.0, dur)
            {
                BeginTime = delay,
                EasingFunction = ease,
                FillBehavior = FillBehavior.Stop
            };
            tr.BeginAnimation(TranslateTransform.YProperty, slide);
            el.BeginAnimation(OpacityProperty, fade);
        }

        private void SetImageWithFade(Image img, ImageSource src)
        {
            if (img == null || src == null) return;
            img.Source = src;
            if (CanAnimate)
            {
                img.BeginAnimation(OpacityProperty, new DoubleAnimation(0.28, 1.0, TimeSpan.FromMilliseconds(240))
                {
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                });
            }
        }


        private void LoadTrackArtwork(Image image, Track track)
        {
            if (image == null || track == null) return;
            image.Tag = track;
            image.Source = WpfArtGenerator.GetTrackArt(track);

            Action<string> loadArtwork = url =>
            {
                if (string.IsNullOrWhiteSpace(url)) return;
                OnlineSearchService.LoadArtworkForTarget(url, bmp =>
                {
                    Dispatcher.BeginInvoke((Action)(() =>
                    {
                        if (ReferenceEquals(image.Tag, track) && bmp != null)
                            SetImageWithFade(image, bmp);
                    }));
                });
            };

            if (!string.IsNullOrWhiteSpace(track.ArtworkUrl))
            {
                loadArtwork(track.ArtworkUrl);
                return;
            }

            OnlineSearchService.ResolveArtworkForTrackAsync(track, url =>
            {
                if (string.IsNullOrWhiteSpace(url)) return;
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    if (string.IsNullOrWhiteSpace(track.ArtworkUrl)) track.ArtworkUrl = url;
                    if (_library != null && _library.Tracks != null && _library.Tracks.Contains(track))
                        LibraryStore.Save(_library);
                    if (_currentTrack == track)
                        DiscordRichPresenceService.Update(track, _audio != null && _audio.IsPlaying);
                    loadArtwork(track.ArtworkUrl);
                }));
            });
        }

        private void PodcastEpisodeArtworkLoaded(object sender, RoutedEventArgs e)
        {
            var image = sender as Image;
            var episode = image == null ? null : image.DataContext as PodcastEpisode;
            if (image == null || episode == null) return;

            image.Source = WpfArtGenerator.GetTrackArt(new Track
            {
                Title = episode.Title ?? "Podcast",
                Artist = _selectedPodcast == null ? "Podcast" : _selectedPodcast.Title
            });
            string url = episode.ArtworkUrl;
            if (string.IsNullOrWhiteSpace(url) || image.Uid == url) return;
            image.Uid = url;

            var cached = OnlineSearchService.GetCachedArtwork(url);
            if (cached != null)
            {
                image.Source = cached;
                return;
            }
            OnlineSearchService.LoadArtworkForTarget(url, bmp =>
            {
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    if (image.Uid == url && bmp != null) SetImageWithFade(image, bmp);
                }));
            });
        }

        private Border CreateCoverSheenOverlay(double cornerRadius, double sizePx)
        {
            var sheenTr = new TranslateTransform(-sizePx, 0);
            var glint = new Border
            {
                Width = sizePx * 0.55,
                Height = sizePx * 1.4,
                CornerRadius = new CornerRadius(cornerRadius),
                IsHitTestVisible = false,
                Opacity = 0.0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new TransformGroup
                {
                    Children =
                    {
                        new RotateTransform(24),
                        sheenTr
                    }
                },
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.0),
                        new GradientStop(Color.FromArgb(72, 255, 255, 255), 0.5),
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0)
                    },
                    new Point(0, 0), new Point(1, 0))
            };
            if (CanAnimate)
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
                sheenTr.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(-sizePx, sizePx * 1.35, TimeSpan.FromMilliseconds(850))
                    {
                        BeginTime = TimeSpan.FromMilliseconds(140),
                        EasingFunction = ease,
                        FillBehavior = FillBehavior.Stop
                    });
                var op = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(140), FillBehavior = FillBehavior.Stop };
                op.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                op.KeyFrames.Add(new LinearDoubleKeyFrame(0.85, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320))));
                op.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(850))));
                glint.BeginAnimation(OpacityProperty, op);
            }
            return glint;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            _hwnd = new WindowInteropHelper(this).Handle;
            if (_hwnd != IntPtr.Zero)
            {
                _hwndSource = HwndSource.FromHwnd(_hwnd);
                if (_hwndSource != null) _hwndSource.AddHook(WndProc);
                SyncGlobalHotkeys();
            }
        }

        private void SyncGlobalHotkeys()
        {
            if (_hwnd == IntPtr.Zero) return;
            UnregisterGlobalHotkeys();
            if (_settings.GameSafeMode) return;
            RegisterHotKey(_hwnd, HOTKEY_PLAYPAUSE, 0, VK_MEDIA_PLAY_PAUSE);
            RegisterHotKey(_hwnd, HOTKEY_NEXT, 0, VK_MEDIA_NEXT_TRACK);
            RegisterHotKey(_hwnd, HOTKEY_PREV, 0, VK_MEDIA_PREV_TRACK);
            RegisterHotKey(_hwnd, HOTKEY_STOP, 0, VK_MEDIA_STOP);
        }

        private void UnregisterGlobalHotkeys()
        {
            if (_hwnd == IntPtr.Zero) return;
            UnregisterHotKey(_hwnd, HOTKEY_PLAYPAUSE);
            UnregisterHotKey(_hwnd, HOTKEY_NEXT);
            UnregisterHotKey(_hwnd, HOTKEY_PREV);
            UnregisterHotKey(_hwnd, HOTKEY_STOP);
        }

        private void ApplyEcoTimingSettings()
        {
            if (_playbackTimer != null)
            {
                _playbackTimer.Interval = TimeSpan.FromMilliseconds(_settings.GameSafeMode ? 1000 : 250);
            }
            if (_settings.GameSafeMode && _vizTimer != null)
            {
                _vizTimer.Stop();
            }
            else if (!_settings.GameSafeMode && _audio.IsPlaying && _vizTimer != null && !_vizTimer.IsEnabled && WindowState != WindowState.Minimized)
            {
                _vizTimer.Start();
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HOTKEY_PLAYPAUSE) { TogglePlayPause(); handled = true; }
                else if (id == HOTKEY_NEXT) { PlayNext(true); handled = true; }
                else if (id == HOTKEY_PREV) { PlayPrevious(); handled = true; }
                else if (id == HOTKEY_STOP)
                {
                    if (_audio.IsPlaying) TogglePlayPause();
                    _audio.SeekToSeconds(0);
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        private void ApplyAppearanceSettings()
        {
            _rootShell.Opacity = _settings.WindowOpacity;
        }

        private Border BuildBorderlessSidebar()
        {
            var bar = new Border
            {
                Background = WpfTheme.RailSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(WpfTheme.IsLightTheme ? 1 : 0),
                CornerRadius = new CornerRadius(18),
                Margin = new Thickness(10, 10, 4, 4),
                Padding = new Thickness(12, 16, 12, 14)
            };

            var dock = new DockPanel();

            var brandRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 2, 0, 22), Cursor = Cursors.SizeAll };
            var logoImg = new Image
            {
                Source = WpfArtGenerator.CreateBrandMark(),
                Width = 28,
                Height = 28,
                Margin = new Thickness(0, 0, 10, 0)
            };
            RenderOptions.SetBitmapScalingMode(logoImg, BitmapScalingMode.HighQuality);
            brandRow.Children.Add(logoImg);
            brandRow.Children.Add(new TextBlock
            {
                Text = "WICKED MUSIC",
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.TextPrimaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            DockPanel.SetDock(brandRow, Dock.Top);
            dock.Children.Add(brandRow);

            var navStack = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            AddNavItem(navStack, ViewMode.Discover, VesperIcons.Home, "Discover", () => SwitchView(ViewMode.Discover));
            AddNavItem(navStack, ViewMode.Vocals, VesperIcons.Vocals, "Cinema Vocals", () => SwitchView(ViewMode.Vocals));
            AddNavItem(navStack, ViewMode.Playlists, VesperIcons.Collections, "Collections", () => SwitchView(ViewMode.Playlists));
            AddNavItem(navStack, ViewMode.Podcasts, VesperIcons.AudioWave, "Podcasts", () => SwitchView(ViewMode.Podcasts));
            AddNavItem(navStack, ViewMode.Settings, VesperIcons.Settings, "Settings", () => SwitchView(ViewMode.Settings));
            DockPanel.SetDock(navStack, Dock.Top);
            dock.Children.Add(navStack);

            var actions = new StackPanel { Margin = new Thickness(0, 6, 0, 12) };
            actions.Children.Add(CreateSimpleSidebarButton(VesperIcons.Plus, "New Mix", () => OnCreatePlaylistClicked(null, null)));
            actions.Children.Add(CreateSimpleSidebarButton(VesperIcons.Folder, "Import Audio", () => OnImportAudioClicked(null, null)));
            DockPanel.SetDock(actions, Dock.Top);
            dock.Children.Add(actions);

            var mixHeader = new TextBlock
            {
                Text = "MIXES (DROP SONGS)",
                FontFamily = WpfTheme.MonoFont,
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = WpfTheme.TextMutedBrush,
                Margin = new Thickness(10, 4, 0, 6)
            };
            DockPanel.SetDock(mixHeader, Dock.Top);
            dock.Children.Add(mixHeader);

            _sidebarMixList = new StackPanel();
            var mixScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _sidebarMixList };
            dock.Children.Add(mixScroll);

            bar.Child = dock;
            UpdateNavVisuals();
            return bar;
        }

        private void AddNavItem(StackPanel parent, ViewMode mode, string iconPath, string text, Action onClick)
        {
            var grid = new Grid();
            var whiteBar = new Border
            {
                Width = 3,
                Height = 16,
                CornerRadius = new CornerRadius(1.5),
                Background = WpfTheme.LinkAccentBrush,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };

            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) };
            sp.Children.Add(VesperIcons.Create(iconPath, 15, WpfTheme.TextSecondaryBrush, false, 1.8));
            sp.Children.Add(new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });

            grid.Children.Add(whiteBar);
            grid.Children.Add(sp);

            var b = new Button
            {
                Content = grid,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(4, 9, 12, 9),
                Margin = new Thickness(0, 2, 0, 2),
                Cursor = Cursors.Hand,
                FontWeight = FontWeights.Normal,
                Foreground = WpfTheme.TextSecondaryBrush,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Style = _cachedLeftPillStyle
            };
            b.Click += (s, e) => onClick();
            _navItems[mode] = Tuple.Create(b, whiteBar);
            parent.Children.Add(b);
        }

        private Button CreateSimpleSidebarButton(string iconPath, string text, Action onClick)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) };
            sp.Children.Add(VesperIcons.Create(iconPath, 14, WpfTheme.TextMutedBrush, false, 1.8));
            sp.Children.Add(new TextBlock { Text = text, FontSize = 12.5, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });

            var b = new Button
            {
                Content = sp,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(4, 7, 12, 7),
                Margin = new Thickness(0, 1.5, 0, 1.5),
                Cursor = Cursors.Hand,
                Foreground = WpfTheme.TextSecondaryBrush,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Style = _cachedLeftPillStyle
            };
            b.Click += (s, e) => onClick();
            return b;
        }

        private void RefreshSidebarMixes()
        {
            _sidebarMixList.Children.Clear();
            var ordered = _library.Playlists
                .OrderByDescending(p => p.Id == "liked")
                .ThenByDescending(p => p.IsFavorite)
                .ToList();
            foreach (var pl in ordered)
            {
                var captured = pl;
                bool active = _viewMode == ViewMode.PlaylistDetail && _activePlaylist == pl;
                string prefix = (pl.IsFavorite && pl.Id != "liked") ? "\u2605 " : string.Empty;
                var iconKey = pl.Id == "liked" ? VesperIcons.Heart : (pl.IsFavorite ? VesperIcons.Star : VesperIcons.Disc);
                var b = CreateSimpleSidebarButton(iconKey, prefix + pl.Name, () =>
                {
                    _activePlaylist = captured;
                    SwitchView(ViewMode.PlaylistDetail);
                });
                if (active) b.Background = WpfTheme.ActivePillBrush;

                // Drag-and-drop track onto Sidebar Mix + custom right-click menu on Mixes
                b.AllowDrop = true;
                b.DragEnter += (s, e) =>
                {
                    if (e.Data.GetDataPresent("VesperTrack"))
                    {
                        b.Background = WpfTheme.DropTargetBrush;
                        e.Effects = DragDropEffects.Copy;
                        e.Handled = true;
                    }
                };
                b.DragLeave += (s, e) =>
                {
                    bool act = _viewMode == ViewMode.PlaylistDetail && _activePlaylist == captured;
                    b.Background = act ? WpfTheme.ActivePillBrush : Brushes.Transparent;
                };
                b.Drop += (s, e) =>
                {
                    bool act = _viewMode == ViewMode.PlaylistDetail && _activePlaylist == captured;
                    b.Background = act ? WpfTheme.ActivePillBrush : Brushes.Transparent;
                    var droppedTrack = e.Data.GetData("VesperTrack") as Track;
                    if (droppedTrack != null)
                    {
                        AddTrackToPlaylist(droppedTrack, captured);
                        e.Handled = true;
                    }
                };
                b.MouseRightButtonUp += (s, e) =>
                {
                    ShowPlaylistContextMenu(b, captured);
                    e.Handled = true;
                };

                _sidebarMixList.Children.Add(b);
            }
        }

        private void PlayPlaylistWithStem(Playlist pl, StemMode mode, bool shuffle)
        {
            var plTracks = GetPlaylistTracks(pl);
            if (plTracks.Count == 0)
            {
                ShowToast("Mix has no tracks yet");
                return;
            }
            if ((StemMode)_settings.StemMode != mode)
            {
                _settings.StemMode = (int)mode;
                SettingsStore.Save(_settings);
                SyncAllStemGliders(_settings.StemMode);
            }
            _shuffle = shuffle;
            UpdateTransportGlyphs();
            _playQueue = new List<Track>(plTracks);
            PlayTrackAt(shuffle ? _rng.Next(plTracks.Count) : 0);
            if (mode == StemMode.VocalsFocus) ShowToast("Playing " + pl.Name + " (Vocals Separated)");
            else if (mode == StemMode.Instrumental) ShowToast("Playing " + pl.Name + " (Instrumental)");
        }

        private void TogglePlaylistFavorite(Playlist pl)
        {
            if (pl == null) return;
            pl.IsFavorite = !pl.IsFavorite;
            LibraryStore.Save(_library);
            RefreshSidebarMixes();
            if (_viewMode == ViewMode.Playlists || (_viewMode == ViewMode.PlaylistDetail && _activePlaylist == pl))
                RenderStage(false);
            ShowToast(pl.IsFavorite ? ("Favorited mix: " + pl.Name) : ("Unfavorited mix: " + pl.Name));
        }

        private void AddTrackToPlaylist(Track track, Playlist targetPl)
        {
            if (track == null || targetPl == null) return;
            if (targetPl.IsSmart) { ShowToast("Smart mixes update automatically from your listening data"); return; }
            if (targetPl.Id == "liked")
            {
                if (!track.IsLiked) ToggleLike(track);
                else ShowToast("Already in Liked Tracks");
                return;
            }
            if (!_library.Tracks.Any(t => t.Id == track.Id)) _library.Tracks.Insert(0, track);
            if (!targetPl.TrackIds.Contains(track.Id)) targetPl.TrackIds.Add(track.Id);
            LibraryStore.Save(_library);
            if (_viewMode == ViewMode.PlaylistDetail && _activePlaylist == targetPl) RenderStage(false);
            ShowToast("Added to " + targetPl.Name);
        }

        private void ShowPlaylistContextMenu(FrameworkElement target, Playlist pl)
        {
            var menu = new ContextMenu();
            var playItem = new MenuItem { Header = "Play Full Mix" };
            playItem.Click += (s, e) => PlayPlaylistWithStem(pl, StemMode.Original, false);
            menu.Items.Add(playItem);

            var vocItem = new MenuItem { Header = "Play With Vocals Separated" };
            vocItem.Click += (s, e) => PlayPlaylistWithStem(pl, StemMode.VocalsFocus, false);
            menu.Items.Add(vocItem);

            var instItem = new MenuItem { Header = "Play Instrumental (Karaoke)" };
            instItem.Click += (s, e) => PlayPlaylistWithStem(pl, StemMode.Instrumental, false);
            menu.Items.Add(instItem);

            var shufItem = new MenuItem { Header = "Shuffle Mix" };
            shufItem.Click += (s, e) => PlayPlaylistWithStem(pl, (StemMode)_settings.StemMode, true);
            menu.Items.Add(shufItem);

            menu.Items.Add(new Separator());
            var favItem = new MenuItem { Header = pl.IsFavorite ? "\u2605 Remove Favorite Mix" : "\u2606 Favorite Mix" };
            favItem.Click += (s, e) => TogglePlaylistFavorite(pl);
            menu.Items.Add(favItem);

            if (!pl.IsSystem)
            {
                menu.Items.Add(new Separator());
                var renItem = new MenuItem { Header = "Rename Mix" };
                renItem.Click += (s, e) => RenamePlaylistInteractive(pl);
                menu.Items.Add(renItem);

                var delItem = new MenuItem { Header = "Delete Mix" };
                delItem.Click += (s, e) => DeletePlaylistInteractive(pl);
                menu.Items.Add(delItem);
            }

            ApplyMenuStyles(menu);
            target.ContextMenu = menu;
            menu.IsOpen = true;
        }

        private void RenamePlaylistInteractive(Playlist pl)
        {
            string nextName = PromptInput("Rename Mix", "New mix name:", pl.Name, "Save");
            if (string.IsNullOrWhiteSpace(nextName)) return;
            pl.Name = nextName.Trim();
            LibraryStore.Save(_library);
            RefreshSidebarMixes();
            if (_viewMode == ViewMode.PlaylistDetail && _activePlaylist == pl) RenderStage(false);
            ShowToast("Mix renamed");
        }

        private void DeletePlaylistInteractive(Playlist pl)
        {
            if (!ConfirmDialog("Delete Mix", string.Format("Remove mix \"{0}\" from Wicked Music? Tracks stay in your library.", pl.Name), "Delete")) return;
            string deleted = pl.Name;
            _library.Playlists.Remove(pl);
            if (_activePlaylist == pl) _activePlaylist = null;
            LibraryStore.Save(_library);
            RefreshSidebarMixes();
            if (_viewMode == ViewMode.PlaylistDetail) SwitchView(ViewMode.Playlists);
            else if (_viewMode == ViewMode.Playlists) RenderStage(false);
            ShowToast("Deleted " + deleted);
        }

        private Border BuildTopBar()
        {
            var bar = new Border
            {
                Background = Brushes.Transparent,
                Padding = new Thickness(18, 12, 16, 4)
            };

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _searchBorder = new Border
            {
                Width = 400,
                Height = 38,
                HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(19),
                Background = WpfTheme.InputSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 0, 12, 0)
            };
            var sg = new Grid();
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var sIcon = VesperIcons.Create(VesperIcons.Search, 14, WpfTheme.TextMutedBrush, false, 2.0);
            sIcon.Margin = new Thickness(0, 0, 10, 0);
            sg.Children.Add(sIcon);

            _searchPlaceholder = new TextBlock
            {
                Text = "Search songs, artists, albums...  (Ctrl+K)",
                Foreground = WpfTheme.TextMutedBrush,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            _searchBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = WpfTheme.TextPrimaryBrush,
                CaretBrush = WpfTheme.TextPrimaryBrush,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            };
            _searchBox.GotKeyboardFocus += (s, e) =>
            {
                _searchBorder.Background = WpfTheme.InputFocusSurfaceBrush;
                _searchBorder.BorderBrush = WpfTheme.LinkAccentBrush;
                _searchBorder.BorderThickness = new Thickness(1.5);
                if (CanAnimate)
                {
                    _searchBorder.BeginAnimation(WidthProperty, new DoubleAnimation(440, TimeSpan.FromMilliseconds(220))
                    {
                        EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
                        FillBehavior = FillBehavior.HoldEnd
                    });
                }
                else
                {
                    _searchBorder.BeginAnimation(WidthProperty, null);
                    _searchBorder.Width = 440;
                }
            };
            _searchBox.LostKeyboardFocus += (s, e) =>
            {
                _searchBorder.Background = WpfTheme.InputSurfaceBrush;
                _searchBorder.BorderBrush = WpfTheme.HairlineBrush;
                _searchBorder.BorderThickness = new Thickness(1);
                if (CanAnimate)
                {
                    _searchBorder.BeginAnimation(WidthProperty, new DoubleAnimation(400, TimeSpan.FromMilliseconds(200))
                    {
                        EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
                        FillBehavior = FillBehavior.HoldEnd
                    });
                }
                else
                {
                    _searchBorder.BeginAnimation(WidthProperty, null);
                    _searchBorder.Width = 400;
                }
            };
            _searchBox.TextChanged += (s, e) =>
            {
                bool hasText = !string.IsNullOrEmpty(_searchBox.Text);
                _searchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
                bool wasHidden = _clearSearchBtn.Visibility != Visibility.Visible;
                _clearSearchBtn.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
                if (hasText && wasHidden && CanAnimate)
                {
                    var cs = new ScaleTransform(1.0, 1.0);
                    _clearSearchBtn.RenderTransformOrigin = new Point(0.5, 0.5);
                    _clearSearchBtn.RenderTransform = cs;
                    var ease = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut };
                    cs.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.5, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                    cs.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.5, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                }
                if (_suppressSearchChange) return;
                _searchFilterTab = "all";
                if (_viewMode != ViewMode.Search && !string.IsNullOrWhiteSpace(_searchBox.Text))
                {
                    _viewMode = ViewMode.Search;
                    UpdateNavVisuals();
                }
                _searchDebounceTimer.Stop();
                if (!string.IsNullOrWhiteSpace(_searchBox.Text))
                {
                    _isSearchingOnline = true;
                    _onlineError = null;
                    _searchDebounceTimer.Start();
                }
                else
                {
                    _isSearchingOnline = false;
                    _onlineResults.Clear();
                    _onlineError = null;
                }
                RenderStage(false);
            };
            _searchBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(_searchBox.Text))
                {
                    _searchDebounceTimer.Stop();
                    SettingsStore.AddSearchHistory(_settings, _searchBox.Text.Trim());
                    TriggerOnlineSearch(_searchBox.Text, true);
                }
                else if (e.Key == Key.Escape)
                {
                    ExitSearchToDiscover();
                }
            };
            Grid.SetColumn(_searchPlaceholder, 1);
            Grid.SetColumn(_searchBox, 1);
            sg.Children.Add(_searchPlaceholder);
            sg.Children.Add(_searchBox);

            _clearSearchBtn = CreateVectorIconButton(VesperIcons.Close, 11, false, () => { _searchBox.Text = string.Empty; _searchBox.Focus(); });
            _clearSearchBtn.Width = 24;
            _clearSearchBtn.Height = 24;
            _clearSearchBtn.Visibility = Visibility.Collapsed;
            Grid.SetColumn(_clearSearchBtn, 2);
            sg.Children.Add(_clearSearchBtn);
            _searchBorder.Child = sg;
            g.Children.Add(_searchBorder);

            var rightControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var profStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _profileAvatarInitial = new TextBlock
            {
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = WpfTheme.AccentForegroundBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _profileAvatarImg = new Image { Stretch = Stretch.UniformToFill, Visibility = Visibility.Collapsed };
            RenderOptions.SetBitmapScalingMode(_profileAvatarImg, BitmapScalingMode.HighQuality);
            var avatarLayers = new Grid();
            avatarLayers.Children.Add(_profileAvatarInitial);
            avatarLayers.Children.Add(_profileAvatarImg);
            _profileAvatarCircle = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                ClipToBounds = true,
                Background = WpfTheme.AccentBrush,
                Margin = new Thickness(0, 0, 8, 0),
                Child = avatarLayers
            };
            _profileNameLabel = new TextBlock
            {
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.TextPrimaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 110,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _profileTagLabel = new TextBlock
            {
                FontFamily = WpfTheme.MonoFont,
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = WpfTheme.DevTagFgBrush
            };
            _profileTagPill = new Border
            {
                Background = WpfTheme.DevTagBgBrush,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(5, 1.5, 5, 1.5),
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = _profileTagLabel
            };
            profStack.Children.Add(_profileAvatarCircle);
            profStack.Children.Add(_profileNameLabel);
            profStack.Children.Add(_profileTagPill);

            _profilePillBtn = new Button
            {
                Content = profStack,
                Height = 32,
                Padding = new Thickness(6, 0, 11, 0),
                Margin = new Thickness(0, 0, 10, 0),
                Cursor = Cursors.Hand,
                Background = WpfTheme.InputSurfaceBrush,
                BorderThickness = new Thickness(0),
                ToolTip = "Account Profile, Tags, Photo & Studio Themes",
                Style = _cachedActionPillStyle
            };
            _profilePillBtn.Click += (s, e) => SwitchView(_viewMode == ViewMode.Profile ? ViewMode.Discover : ViewMode.Profile);
            rightControls.Children.Add(_profilePillBtn);

            _btnMiniToggle = CreateVectorCaptionButton(VesperIcons.MiniHud, 12, false, ToggleMiniMode);
            _btnMiniToggle.ToolTip = "MiniHUD Overlay (Ctrl+M)";
            rightControls.Children.Add(_btnMiniToggle);
            var retroOverlayButton = new Button
            {
                Content = "RETRO",
                Height = 26,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 0, 7, 0),
                Cursor = Cursors.Hand,
                Background = WpfTheme.InputSurfaceBrush,
                BorderThickness = new Thickness(0),
                Foreground = WpfTheme.TextSecondaryBrush,
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Style = _cachedActionPillStyle,
                ToolTip = "Open independent classic desktop playback overlay"
            };
            retroOverlayButton.Click += (s, e) => OpenClassicOverlay();
            rightControls.Children.Add(retroOverlayButton);
            rightControls.Children.Add(CreateVectorCaptionButton(VesperIcons.Minimize, 11, false, () => WindowState = WindowState.Minimized));
            rightControls.Children.Add(CreateVectorCaptionButton(VesperIcons.Maximize, 10, false, () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized));
            rightControls.Children.Add(CreateVectorCaptionButton(VesperIcons.Close, 11, true, () => Close()));
            Grid.SetColumn(rightControls, 1);
            g.Children.Add(rightControls);

            bar.Child = g;
            return bar;
        }

        private void RefreshProfileBadge()
        {
            string name = string.IsNullOrWhiteSpace(_settings.ProfileName) ? "Listener" : _settings.ProfileName.Trim();
            if (_profileNameLabel != null) _profileNameLabel.Text = name;
            if (_profileAvatarInitial != null) _profileAvatarInitial.Text = name.Substring(0, 1).ToUpperInvariant();
            if (_profileAvatarCircle != null) _profileAvatarCircle.Background = WpfTheme.AccentBrush;

            var customAvatar = WpfArtGenerator.LoadProfileAvatar(_settings.ProfilePhotoPath, 96);
            if (_profileAvatarImg != null && _profileAvatarInitial != null)
            {
                if (customAvatar != null)
                {
                    _profileAvatarImg.Source = customAvatar;
                    _profileAvatarImg.Visibility = Visibility.Visible;
                    _profileAvatarInitial.Visibility = Visibility.Collapsed;
                }
                else
                {
                    _profileAvatarImg.Source = null;
                    _profileAvatarImg.Visibility = Visibility.Collapsed;
                    _profileAvatarInitial.Visibility = Visibility.Visible;
                }
            }

            string tag = string.IsNullOrWhiteSpace(_settings.AccountTag) ? string.Empty : _settings.AccountTag.Trim().ToUpperInvariant();
            if (_profileTagPill != null && _profileTagLabel != null)
            {
                _profileTagLabel.Text = tag;
                _profileTagPill.Visibility = string.IsNullOrEmpty(tag) ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        private ScrollViewer BuildMainStage()
        {
            _stageSlide = new TranslateTransform();
            _stageScale = new ScaleTransform(1.0, 1.0);
            var tg = new TransformGroup();
            tg.Children.Add(_stageScale);
            tg.Children.Add(_stageSlide);

            _stageStack = new StackPanel
            {
                RenderTransformOrigin = new Point(0.5, 0.08),
                RenderTransform = tg,
                Margin = new Thickness(18, 6, 20, 16)
            };
            _stageScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _stageStack
            };
            return _stageScroll;
        }

        private Border BuildBorderlessCapsuleConsole()
        {
            var bar = new Border
            {
                Background = WpfTheme.ConsoleSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(WpfTheme.IsLightTheme ? 1 : 0),
                CornerRadius = new CornerRadius(18),
                Margin = new Thickness(10, 4, 10, 10),
                Padding = new Thickness(18, 10, 18, 10),
                ClipToBounds = true
            };

            var contentHost = new Grid();

            _consoleMainGrid = new Grid();
            _consoleMainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(305) });
            _consoleMainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _consoleMainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });

            // Left Zone (Tag='interactive' keeps left-click opening Vocals cleanly while right-click opens console track menu)
            var left = new Grid();
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _playerArtScale = new ScaleTransform(1.0, 1.0);
            _playerArtHalo = new Border
            {
                Tag = "interactive",
                Width = 50,
                Height = 50,
                CornerRadius = new CornerRadius(13),
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1.5),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _playerArtScale
            };
            var artFrame = new Border
            {
                Tag = "interactive",
                Width = 46,
                Height = 46,
                CornerRadius = new CornerRadius(11),
                ClipToBounds = true,
                Cursor = Cursors.Hand,
                ToolTip = "Open Cinema Vocals & Stem Mixer"
            };
            _playerArtImage = new Image { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(_playerArtImage, BitmapScalingMode.HighQuality);
            artFrame.Child = _playerArtImage;
            artFrame.MouseLeftButtonUp += (s, e) => SwitchView(_viewMode == ViewMode.Vocals ? ViewMode.Discover : ViewMode.Vocals);
            _playerArtHalo.Child = artFrame;
            Grid.SetColumn(_playerArtHalo, 0);
            left.Children.Add(_playerArtHalo);

            _playerMetaSlide = new TranslateTransform();
            var meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center, RenderTransform = _playerMetaSlide };
            _playerTitle = new TextBlock { Text = "Select a track", FontFamily = WpfTheme.DisplayFont, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = WpfTheme.TextPrimaryBrush, TextTrimming = TextTrimming.CharacterEllipsis };
            _playerArtist = new TextBlock { Text = "Wicked Music", FontSize = 11.5, Foreground = WpfTheme.TextSecondaryBrush, Margin = new Thickness(0, 1, 0, 0), Cursor = Cursors.Hand, ToolTip = "View Content Creator Account", TextTrimming = TextTrimming.CharacterEllipsis };
            _playerArtist.MouseEnter += (s, e) => _playerArtist.Foreground = WpfTheme.LinkAccentBrush;
            _playerArtist.MouseLeave += (s, e) => _playerArtist.Foreground = WpfTheme.TextSecondaryBrush;
            _playerArtist.MouseLeftButtonUp += (s, e) => { if (_currentTrack != null && !string.IsNullOrWhiteSpace(_currentTrack.Artist)) OpenCreatorProfile(_currentTrack.Artist, _currentTrack.ArtworkUrl); };
            _playerSignalPath = new TextBlock { Text = "READY", FontFamily = WpfTheme.MonoFont, FontSize = 9, Foreground = WpfTheme.TextMutedBrush, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            meta.Children.Add(_playerTitle);
            meta.Children.Add(_playerArtist);
            meta.Children.Add(_playerSignalPath);
            Grid.SetColumn(meta, 1);
            left.Children.Add(meta);

            _playerLikeIcon = AttachHeartTransform(VesperIcons.Create(VesperIcons.Heart, 15, WpfTheme.TextMutedBrush, false, 1.9));
            _playerLikeBtn = WrapVectorButton(_playerLikeIcon, 32, "Save to Liked Tracks", () => { if (_currentTrack != null) ToggleLike(_currentTrack); });
            _playerLikeBtn.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(_playerLikeBtn, 2);
            left.Children.Add(_playerLikeBtn);

            Grid.SetColumn(left, 0);
            _consoleMainGrid.Children.Add(left);

            var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(16, 0, 16, 0) };
            var transport = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 5) };

            _shuffleIcon = VesperIcons.Create(VesperIcons.Shuffle, 14, WpfTheme.TextMutedBrush, false, 1.9);
            _btnShuffle = WrapVectorButton(_shuffleIcon, 32, "Shuffle", () => { _shuffle = !_shuffle; UpdateTransportGlyphs(); });
            var btnPrev = WrapVectorButton(VesperIcons.Create(VesperIcons.Prev, 15, WpfTheme.TextSecondaryBrush, false, 2.0), 32, "Previous", PlayPrevious);

            _playPauseIcon = VesperIcons.Create(VesperIcons.PlayFill, 15, WpfTheme.AccentForegroundBrush, true);
            _btnPlayPause = new Button
            {
                Width = 40,
                Height = 40,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 10, 0),
                Cursor = Cursors.Hand,
                Content = _playPauseIcon,
                Style = _cachedCircleAccentStyle
            };
            _btnPlayPause.Click += (s, e) => TogglePlayPause();

            var btnNext = WrapVectorButton(VesperIcons.Create(VesperIcons.Next, 15, WpfTheme.TextSecondaryBrush, false, 2.0), 32, "Next", () => PlayNext(true));
            _repeatIcon = VesperIcons.Create(VesperIcons.Repeat, 14, WpfTheme.TextMutedBrush, false, 1.9);
            _btnRepeat = WrapVectorButton(_repeatIcon, 32, "Repeat Mode", () => { _repeat = (RepeatMode)(((int)_repeat + 1) % 3); UpdateTransportGlyphs(); });

            transport.Children.Add(_btnShuffle);
            transport.Children.Add(btnPrev);
            transport.Children.Add(_btnPlayPause);
            transport.Children.Add(btnNext);
            transport.Children.Add(_btnRepeat);
            center.Children.Add(transport);

            var scrubGrid = new Grid { MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Stretch };
            scrubGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            scrubGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            scrubGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });

            _lblElapsed = new TextBlock { Text = "0:00", FontFamily = WpfTheme.MonoFont, FontSize = 10.5, Foreground = WpfTheme.TextMutedBrush, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 8, 0) };
            Grid.SetColumn(_lblElapsed, 0);
            scrubGrid.Children.Add(_lblElapsed);

            _seekSlider = CreateExpandingSlider(0, 1, 0);
            WireSeekSlider(_seekSlider);
            Grid.SetColumn(_seekSlider, 1);
            scrubGrid.Children.Add(_seekSlider);

            _lblTotal = new TextBlock { Text = "0:00", FontFamily = WpfTheme.MonoFont, FontSize = 10.5, Foreground = WpfTheme.TextMutedBrush, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 0) };
            Grid.SetColumn(_lblTotal, 2);
            scrubGrid.Children.Add(_lblTotal);

            center.Children.Add(scrubGrid);
            Grid.SetColumn(center, 1);
            _consoleMainGrid.Children.Add(center);

            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            right.MouseWheel += (s, e) =>
            {
                double next = Math.Max(0.0, Math.Min(1.0, _volSlider.Value + (e.Delta > 0 ? 0.05 : -0.05)));
                _volSlider.Value = next;
                e.Handled = true;
            };
            right.Children.Add(BuildEqualizerCluster(_eqScales, 18, 3, new Thickness(0, 0, 8, 0)));

            _btnSpeedPill = CreateSpeedButton();
            _btnSpeedPill.Margin = new Thickness(0, 0, 4, 0);
            right.Children.Add(_btnSpeedPill);

            _queueIcon = VesperIcons.Create(VesperIcons.Queue, 15, WpfTheme.TextMutedBrush, false, 1.9);
            _btnQueueToggle = WrapVectorButton(_queueIcon, 32, "Up Next & Queue", () => SwitchView(_viewMode == ViewMode.Queue ? ViewMode.Discover : ViewMode.Queue));
            right.Children.Add(_btnQueueToggle);

            _muteIcon = VesperIcons.Create(VesperIcons.VolumeHigh, 15, WpfTheme.TextMutedBrush, false, 1.9);
            _btnMute = WrapVectorButton(_muteIcon, 32, "Mute (M)", ToggleMute);
            _btnMute.Margin = new Thickness(2, 0, 4, 0);
            right.Children.Add(_btnMute);

            _volSlider = CreateExpandingSlider(0, 1, _settings.Volume / 100.0);
            _volSlider.Width = 76;
            _volSlider.VerticalAlignment = VerticalAlignment.Center;
            _volSlider.ValueChanged += (s, e) => ApplyVolumeFromSlider(_volSlider.Value);
            _volSlider.PreviewMouseLeftButtonUp += (s, e) => SettingsStore.Save(_settings);
            _volSlider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((s, e) => SettingsStore.Save(_settings)));
            right.Children.Add(_volSlider);

            _lblVolumePct = new TextBlock
            {
                Text = _settings.Volume + "%",
                Width = 34,
                FontFamily = WpfTheme.MonoFont,
                FontSize = 10,
                Foreground = WpfTheme.TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(4, 0, 0, 0)
            };
            right.Children.Add(_lblVolumePct);

            Grid.SetColumn(right, 2);
            _consoleMainGrid.Children.Add(right);
            contentHost.Children.Add(_consoleMainGrid);

            _miniHudRoot = BuildMiniHudOverlay();
            _miniHudRoot.Visibility = Visibility.Collapsed;
            contentHost.Children.Add(_miniHudRoot);

            bar.Child = contentHost;
            return bar;
        }

        private Grid BuildMiniHudOverlay()
        {
            var hudHost = new Grid { ClipToBounds = true, ToolTip = "Right-click anywhere to resize MiniHUD" };
            _miniHudSkinFrame = new Border { CornerRadius = new CornerRadius(17), BorderThickness = new Thickness(1), IsHitTestVisible = false };
            hudHost.Children.Add(_miniHudSkinFrame);
            hudHost.MouseWheel += (s, e) =>
            {
                double step = e.Delta > 0 ? 0.06 : -0.06;
                double next = Math.Max(0.0, Math.Min(1.0, _volSlider.Value + step));
                _volSlider.Value = next;
                QueueSettingsSave();
                if (_miniLyricText != null) _miniLyricText.Text = string.Format("VOL {0}%", _audio.Volume);
                e.Handled = true;
            };

            // Atmospheric washed album art layer behind compact MiniHUD
            _miniBgWashImg = new Image
            {
                Stretch = Stretch.UniformToFill,
                Opacity = WpfTheme.IsLightTheme ? 0.12 : 0.24,
                Margin = new Thickness(-14),
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(_miniBgWashImg, BitmapScalingMode.HighQuality);
            hudHost.Children.Add(_miniBgWashImg);
            _miniCustomBackgroundImage = new Image
            {
                Stretch = Stretch.UniformToFill,
                Opacity = 0.24,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(_miniCustomBackgroundImage, BitmapScalingMode.HighQuality);
            hudHost.Children.Add(_miniCustomBackgroundImage);
            hudHost.Opacity = _settings.MiniHudOpacity;

            var hud = new Grid();
            hud.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            hud.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            hud.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ROW 1: Compact Hero Strip (Animated Glow Art + Title/Ticker + Live Actions)
            var topRow = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _miniArtSpring = new ScaleTransform(1.0, 1.0);
            _miniArtGlow = new Border
            {
                Tag = "interactive",
                Width = 48,
                Height = 48,
                CornerRadius = new CornerRadius(13),
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1.5),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _miniArtSpring
            };
            _miniArtFrame = new Border
            {
                Tag = "interactive",
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(11),
                ClipToBounds = true,
                Cursor = Cursors.Hand,
                ToolTip = "Expand into Cinema Vocals"
            };
            _miniArtImage = new Image { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(_miniArtImage, BitmapScalingMode.HighQuality);
            _miniArtFrame.Child = _miniArtImage;
            _miniArtFrame.MouseEnter += (s, e) =>
            {
                if (!CanAnimate) return;
                var ce = new CubicEase { EasingMode = EasingMode.EaseOut };
                _miniArtSpring.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.07, TimeSpan.FromMilliseconds(170)) { EasingFunction = ce, FillBehavior = FillBehavior.HoldEnd });
                _miniArtSpring.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.07, TimeSpan.FromMilliseconds(170)) { EasingFunction = ce, FillBehavior = FillBehavior.HoldEnd });
            };
            _miniArtFrame.MouseLeave += (s, e) =>
            {
                var ce = new CubicEase { EasingMode = EasingMode.EaseOut };
                _miniArtSpring.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ce, FillBehavior = FillBehavior.HoldEnd });
                _miniArtSpring.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ce, FillBehavior = FillBehavior.HoldEnd });
            };
            _miniArtFrame.MouseLeftButtonUp += (s, e) => { ToggleMiniMode(); SwitchView(ViewMode.Vocals); };
            _miniArtGlow.Child = _miniArtFrame;
            Grid.SetColumn(_miniArtGlow, 0);
            topRow.Children.Add(_miniArtGlow);

            _miniMetaSlide = new TranslateTransform(0, 0);
            var meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center, RenderTransform = _miniMetaSlide };
            var titleLine = new StackPanel { Orientation = Orientation.Horizontal };
            _miniLiveDot = new System.Windows.Shapes.Rectangle { Width = 3.5, Height = 11, RadiusX = 1.75, RadiusY = 1.75, Fill = WpfTheme.LinkAccentBrush, Opacity = 0.45, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) };
            titleLine.Children.Add(_miniLiveDot);
            _miniTitle = new TextBlock { Text = "Select a track", FontFamily = WpfTheme.DisplayFont, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = WpfTheme.TextPrimaryBrush, MaxWidth = 180, TextTrimming = TextTrimming.CharacterEllipsis };
            titleLine.Children.Add(_miniTitle);
            meta.Children.Add(titleLine);

            _miniArtist = new TextBlock { Tag = "interactive", Text = "Wicked Music", FontSize = 11, Foreground = WpfTheme.TextSecondaryBrush, TextTrimming = TextTrimming.CharacterEllipsis, Cursor = Cursors.Hand, ToolTip = "View creator profile" };
            _miniArtist.MouseEnter += (s, e) => { _miniArtist.Foreground = WpfTheme.LinkAccentBrush; _miniArtist.TextDecorations = TextDecorations.Underline; };
            _miniArtist.MouseLeave += (s, e) => { _miniArtist.Foreground = WpfTheme.TextSecondaryBrush; _miniArtist.TextDecorations = null; };
            _miniArtist.MouseLeftButtonUp += (s, e) =>
            {
                if (_currentTrack == null) return;
                if (_isMiniMode) ToggleMiniMode();
                OpenCreatorProfile(_currentTrack.Artist, _currentTrack.ArtworkUrl);
                e.Handled = true;
            };
            meta.Children.Add(_miniArtist);

            _miniLyricText = new TextBlock
            {
                Text = "Ready for full audio",
                FontSize = 10,
                FontStyle = FontStyles.Italic,
                Foreground = WpfTheme.LinkAccentBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _miniLyricBorder = new Border { Background = Brushes.Transparent, Child = _miniLyricText };
            meta.Children.Add(_miniLyricBorder);
            Grid.SetColumn(meta, 1);
            topRow.Children.Add(meta);

            var topRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            _miniSpeedBtn = CreateSpeedButton();
            _miniSpeedBtn.Height = 20;
            _miniSpeedBtn.FontSize = 9;
            _miniSpeedBtn.Padding = new Thickness(6, 0, 6, 0);
            _miniSpeedBtn.Margin = new Thickness(0, 0, 2, 0);
            topRight.Children.Add(_miniSpeedBtn);

            _miniLikeIcon = AttachHeartTransform(VesperIcons.Create(VesperIcons.Heart, 12.5, WpfTheme.TextMutedBrush, false, 1.9));
            _miniLikeBtn = WrapVectorButton(_miniLikeIcon, 24, "Like Track", () => { if (_currentTrack != null) ToggleLike(_currentTrack); });
            topRight.Children.Add(_miniLikeBtn);

            _miniPinIcon = VesperIcons.Create(VesperIcons.Pin, 10.5, WpfTheme.TextMutedBrush, false, 1.9);
            _btnMiniPin = new Button
            {
                Content = _miniPinIcon,
                Width = 22,
                Height = 22,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "Pin HUD Above Windows",
                Style = _cachedCaptionStyle
            };
            _btnMiniPin.Click += (s, e) =>
            {
                _settings.MiniPlayerAlwaysOnTop = !_settings.MiniPlayerAlwaysOnTop;
                SettingsStore.Save(_settings);
                SyncPinControls();
                if (_isMiniMode) Topmost = _settings.MiniPlayerAlwaysOnTop;
            };
            topRight.Children.Add(_btnMiniPin);

            var btnExpand = CreateVectorCaptionButton(VesperIcons.Expand, 10, false, ToggleMiniMode);
            btnExpand.Width = 22; btnExpand.Height = 22; btnExpand.Margin = new Thickness(1, 0, 1, 0); btnExpand.ToolTip = "Restore Studio";
            var btnClose = CreateVectorCaptionButton(VesperIcons.Close, 9.5, true, () => Close());
            btnClose.Width = 22; btnClose.Height = 22; btnClose.Margin = new Thickness(1, 0, 0, 0);
            topRight.Children.Add(btnExpand);
            topRight.Children.Add(btnClose);
            Grid.SetColumn(topRight, 2);
            topRow.Children.Add(topRight);

            Grid.SetRow(topRow, 0);
            hud.Children.Add(topRow);

            // ROW 2: Slim Scrub Bar + Inline 5-Bar Micro Visualizer
            var mScrub = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            mScrub.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            mScrub.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mScrub.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            mScrub.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _miniElapsed = new TextBlock { Text = "0:00", FontFamily = WpfTheme.MonoFont, FontSize = 9.5, Foreground = WpfTheme.TextMutedBrush, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 4, 0) };
            Grid.SetColumn(_miniElapsed, 0);
            mScrub.Children.Add(_miniElapsed);

            _miniSeekSlider = CreateExpandingSlider(0, 1, 0);
            _miniSeekSlider.Height = 16;
            WireSeekSlider(_miniSeekSlider);
            Grid.SetColumn(_miniSeekSlider, 1);
            mScrub.Children.Add(_miniSeekSlider);

            _miniTotal = new TextBlock { Text = "0:00", FontFamily = WpfTheme.MonoFont, FontSize = 9.5, Foreground = WpfTheme.TextMutedBrush, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 0, 0, 0) };
            Grid.SetColumn(_miniTotal, 2);
            mScrub.Children.Add(_miniTotal);

            _miniEqCluster = BuildEqualizerCluster(_miniEqScales, 13, 2.2, new Thickness(8, 0, 0, 0));
            Grid.SetColumn(_miniEqCluster, 3);
            mScrub.Children.Add(_miniEqCluster);

            Grid.SetRow(mScrub, 1);
            hud.Children.Add(mScrub);

            // ROW 3: Adaptive Mini Glass Glider Stem Bar + Tight Transport Cluster
            var bottomRow = new Grid();
            _miniStemsCol = new ColumnDefinition { Width = new GridLength(122) };
            bottomRow.ColumnDefinitions.Add(_miniStemsCol);
            bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _miniStemsHost = BuildGlassGliderStemBar(true);
            _miniStemsHost.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_miniStemsHost, 0);
            bottomRow.Children.Add(_miniStemsHost);

            var mTrans = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            _miniShuffleIcon = VesperIcons.Create(VesperIcons.Shuffle, 11.5, WpfTheme.TextMutedBrush, false, 1.9);
            _miniBtnShuffle = WrapVectorButton(_miniShuffleIcon, 25, "Shuffle", () => { _shuffle = !_shuffle; UpdateTransportGlyphs(); });
            var mPrev = WrapVectorButton(VesperIcons.Create(VesperIcons.Prev, 12, WpfTheme.TextSecondaryBrush, false, 2.0), 25, "Previous", PlayPrevious);

            _miniPlayIcon = VesperIcons.Create(VesperIcons.PlayFill, 12.5, WpfTheme.AccentForegroundBrush, true);
            _miniPlayBtn = new Button
            {
                Width = 32,
                Height = 32,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 5, 0),
                Cursor = Cursors.Hand,
                Content = _miniPlayIcon,
                Style = _cachedMiniCircleAccentStyle
            };
            _miniPlayBtn.Click += (s, e) => TogglePlayPause();

            var mNext = WrapVectorButton(VesperIcons.Create(VesperIcons.Next, 12, WpfTheme.TextSecondaryBrush, false, 2.0), 25, "Next", () => PlayNext(true));
            _miniRepeatIcon = VesperIcons.Create(VesperIcons.Repeat, 11.5, WpfTheme.TextMutedBrush, false, 1.9);
            _miniBtnRepeat = WrapVectorButton(_miniRepeatIcon, 25, "Repeat", () => { _repeat = (RepeatMode)(((int)_repeat + 1) % 3); UpdateTransportGlyphs(); });

            _miniMuteIcon = VesperIcons.Create(VesperIcons.VolumeHigh, 11.5, WpfTheme.TextMutedBrush, false, 1.9);
            _miniMuteBtn = WrapVectorButton(_miniMuteIcon, 25, "Mute (Scroll for Volume)", ToggleMute);

            mTrans.Children.Add(_miniBtnShuffle);
            mTrans.Children.Add(mPrev);
            mTrans.Children.Add(_miniPlayBtn);
            mTrans.Children.Add(mNext);
            mTrans.Children.Add(_miniBtnRepeat);
            mTrans.Children.Add(_miniMuteBtn);
            Grid.SetColumn(mTrans, 1);
            bottomRow.Children.Add(mTrans);

            Grid.SetRow(bottomRow, 2);
            hud.Children.Add(bottomRow);

            hudHost.Children.Add(hud);
            ApplyMiniHudSkin();
            return hudHost;
        }

        private void ApplyMiniHudSkin()
        {
            if (_miniHudSkinFrame == null) return;
            string skin = string.IsNullOrWhiteSpace(_settings.MiniHudSkin) ? "Glass" : _settings.MiniHudSkin;
            Color background;
            Color border;
            Color accent;
            Color primary;
            Color secondary;
            switch (skin)
            {
                case "Midnight":
                    background = Color.FromArgb(246, 9, 13, 25);
                    border = Color.FromArgb(210, 75, 89, 125);
                    accent = Color.FromRgb(132, 155, 255);
                    primary = Color.FromRgb(239, 242, 255);
                    secondary = Color.FromRgb(169, 180, 207);
                    break;
                case "Neon":
                    background = Color.FromArgb(246, 7, 17, 25);
                    border = Color.FromArgb(220, 0, 220, 255);
                    accent = Color.FromRgb(0, 235, 255);
                    primary = Color.FromRgb(228, 252, 255);
                    secondary = Color.FromRgb(135, 202, 218);
                    break;
                case "Frost":
                    background = Color.FromArgb(248, 224, 239, 248);
                    border = Color.FromArgb(220, 119, 167, 194);
                    accent = Color.FromRgb(31, 123, 166);
                    primary = Color.FromRgb(23, 45, 59);
                    secondary = Color.FromRgb(65, 91, 106);
                    break;
                case "Ember":
                    background = Color.FromArgb(246, 30, 16, 14);
                    border = Color.FromArgb(220, 180, 83, 48);
                    accent = Color.FromRgb(255, 137, 76);
                    primary = Color.FromRgb(255, 241, 231);
                    secondary = Color.FromRgb(213, 177, 158);
                    break;
                case "Minimal":
                    background = Color.FromArgb(235, 12, 11, 20);
                    border = Color.FromArgb(80, 255, 255, 255);
                    accent = Color.FromRgb(168, 85, 247);
                    primary = Color.FromRgb(244, 242, 255);
                    secondary = Color.FromRgb(154, 148, 174);
                    break;
                case "Winamp":
                    background = Color.FromArgb(250, 20, 23, 20);
                    border = Color.FromArgb(255, 5, 7, 5);
                    accent = Color.FromRgb(41, 224, 127);
                    primary = Color.FromRgb(205, 245, 220);
                    secondary = Color.FromRgb(133, 178, 147);
                    break;
                case "Xbox":
                    background = Color.FromArgb(248, 222, 227, 233);
                    border = Color.FromArgb(255, 130, 139, 151);
                    accent = Color.FromRgb(48, 151, 79);
                    primary = Color.FromRgb(24, 35, 29);
                    secondary = Color.FromRgb(77, 89, 82);
                    break;
                case "WMP 10":
                    background = Color.FromArgb(250, 13, 31, 63);
                    border = Color.FromArgb(255, 36, 92, 158);
                    accent = Color.FromRgb(255, 142, 44);
                    primary = Color.FromRgb(238, 246, 255);
                    secondary = Color.FromRgb(163, 192, 224);
                    break;
                case "iPod":
                    background = Color.FromArgb(250, 215, 219, 224);
                    border = Color.FromArgb(255, 130, 137, 146);
                    accent = Color.FromRgb(41, 105, 181);
                    primary = Color.FromRgb(26, 31, 39);
                    secondary = Color.FromRgb(74, 82, 94);
                    break;
                case "Alien":
                    background = Color.FromArgb(250, 5, 10, 6);
                    border = Color.FromArgb(220, 57, 255, 20);
                    accent = Color.FromRgb(57, 255, 20);
                    primary = Color.FromRgb(220, 255, 211);
                    secondary = Color.FromRgb(135, 190, 123);
                    break;
                case "Classic 95":
                    background = Color.FromArgb(255, 192, 192, 192);
                    border = Color.FromArgb(255, 255, 255, 255);
                    accent = Color.FromRgb(0, 0, 128);
                    primary = Color.FromRgb(0, 0, 0);
                    secondary = Color.FromRgb(48, 48, 48);
                    break;
                case "Carbon":
                    background = Color.FromArgb(250, 25, 25, 25);
                    border = Color.FromArgb(255, 5, 5, 5);
                    accent = Color.FromRgb(255, 102, 0);
                    primary = Color.FromRgb(232, 232, 232);
                    secondary = Color.FromRgb(160, 160, 160);
                    break;
                case "Ultra Bar":
                    background = Color.FromArgb(246, 10, 9, 18);
                    border = Color.FromArgb(80, 255, 255, 255);
                    accent = Color.FromRgb(168, 85, 247);
                    primary = Color.FromRgb(244, 242, 255);
                    secondary = Color.FromRgb(170, 160, 190);
                    break;
                default:
                    background = Color.FromArgb(232, WpfTheme.IsLightTheme ? (byte)244 : (byte)20,
                        WpfTheme.IsLightTheme ? (byte)247 : (byte)25,
                        WpfTheme.IsLightTheme ? (byte)251 : (byte)39);
                    border = Color.FromArgb(150, WpfTheme.IsLightTheme ? (byte)190 : (byte)255,
                        WpfTheme.IsLightTheme ? (byte)200 : (byte)255,
                        WpfTheme.IsLightTheme ? (byte)215 : (byte)255);
                    accent = WpfTheme.LinkAccentBrush.Color;
                    primary = WpfTheme.TextPrimaryBrush.Color;
                    secondary = WpfTheme.TextSecondaryBrush.Color;
                    break;
            }

            _miniHudSkinFrame.CornerRadius = skin == "Ultra Bar" ? new CornerRadius(999) : new CornerRadius(17);
            _miniHudSkinFrame.Background = new SolidColorBrush(background);
            if (_miniHudRoot != null) _miniHudRoot.Opacity = _settings.MiniHudOpacity;
            if (_miniArtGlow != null) _miniArtGlow.Visibility = _settings.MiniHudShowArtwork != false ? Visibility.Visible : Visibility.Collapsed;
            if (_miniCustomBackgroundImage != null)
            {
                _miniCustomBackgroundImage.Source = null;
                try
                {
                    if (!string.IsNullOrWhiteSpace(_settings.MiniHudBackgroundPath) && File.Exists(_settings.MiniHudBackgroundPath))
                    {
                        var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                        bitmap.BeginInit();
                        bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                        bitmap.UriSource = new Uri(_settings.MiniHudBackgroundPath, UriKind.Absolute);
                        bitmap.EndInit();
                        _miniCustomBackgroundImage.Source = bitmap;
                    }
                }
                catch { _miniCustomBackgroundImage.Source = null; }
            }
            _miniHudSkinFrame.BorderBrush = new SolidColorBrush(border);
            if (_miniTitle != null) _miniTitle.Foreground = new SolidColorBrush(primary);
            if (_miniArtist != null) _miniArtist.Foreground = new SolidColorBrush(secondary);
            if (_miniLyricText != null) _miniLyricText.Foreground = new SolidColorBrush(accent);
            if (_miniLiveDot != null) _miniLiveDot.Fill = new SolidColorBrush(accent);
        }

        private static System.Windows.Shapes.Path AttachHeartTransform(System.Windows.Shapes.Path icon)
        {
            var tg = new TransformGroup();
            tg.Children.Add(new ScaleTransform(1.0, 1.0));
            tg.Children.Add(new RotateTransform(0.0));
            icon.RenderTransformOrigin = new Point(0.5, 0.5);
            icon.RenderTransform = tg;
            return icon;
        }

        private void PlayHeartWiggle(System.Windows.Shapes.Path icon)
        {
            if (icon == null || !CanAnimate) return;
            var tg = icon.RenderTransform as TransformGroup;
            if (tg == null || tg.Children.Count < 2) return;
            var sc = tg.Children[0] as ScaleTransform;
            var rot = tg.Children[1] as RotateTransform;
            if (sc == null || rot == null) return;

            var rotAnim = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            rotAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            rotAnim.KeyFrames.Add(new LinearDoubleKeyFrame(-14, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(95))));
            rotAnim.KeyFrames.Add(new LinearDoubleKeyFrame(14, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(195))));
            rotAnim.KeyFrames.Add(new LinearDoubleKeyFrame(-9, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(295))));
            rotAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400))));
            rot.BeginAnimation(RotateTransform.AngleProperty, rotAnim);

            var ease = new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut };
            var scAnim = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            scAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.32, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140)), ease));
            scAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(380)), ease));
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, scAnim);
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, scAnim);
        }

        // UIverse chase2k25 frosted glass segmented glider with elastic BackEase overshoot
        private Border BuildGlassGliderStemBar(bool compactMini)
        {
            int curIdx = Math.Max(0, Math.Min(2, _settings.StemMode));
            _lastGliderIdx = curIdx;

            var outer = new Border
            {
                Tag = "interactive",
                Background = WpfTheme.IsLightTheme
                    ? new SolidColorBrush(Color.FromRgb(232, 234, 240))
                    : new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                BorderBrush = WpfTheme.IsLightTheme
                    ? WpfTheme.HairlineBrush
                    : new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(compactMini ? 11 : 14),
                Padding = new Thickness(3),
                Height = compactMini ? 24 : 36
            };

            var trackGrid = new Grid();
            for (int c = 0; c < 3; c++) trackGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var gliderTr = new TranslateTransform(0, 0);
            var glider = new Border
            {
                CornerRadius = new CornerRadius(compactMini ? 8 : 11),
                Background = GetGliderBrushForIndex(curIdx),
                RenderTransform = gliderTr,
                IsHitTestVisible = false
            };
            Grid.SetColumn(glider, 0);
            trackGrid.Children.Add(glider);

            string[] names = compactMini
                ? new[] { "ORIG", "VOC", "INST" }
                : new[] { "Original", "Vocals", "Karaoke" };
            StemMode[] modes = { StemMode.Original, StemMode.VocalsFocus, StemMode.Instrumental };
            var labels = new TextBlock[3];

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                StemMode target = modes[i];
                var tb = new TextBlock
                {
                    Text = names[i],
                    FontFamily = compactMini ? WpfTheme.MonoFont : WpfTheme.BodyFont,
                    FontSize = compactMini ? 9.5 : 12,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = GetGliderTextBrush(idx == curIdx, curIdx)
                };
                labels[i] = tb;

                var cell = new Border
                {
                    Tag = "interactive",
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand,
                    Child = tb,
                    ToolTip = i == 0 ? "Original Mix" : (i == 1 ? "Vocals Focus" : "Instrumental / Karaoke")
                };
                cell.MouseEnter += (s, e) => { if ((int)_settings.StemMode != idx) tb.Foreground = WpfTheme.TextPrimaryBrush; };
                cell.MouseLeave += (s, e) => tb.Foreground = GetGliderTextBrush(idx == _settings.StemMode, _settings.StemMode);
                cell.MouseLeftButtonUp += (s, e) => { SwitchStemMode(target); e.Handled = true; };
                Grid.SetColumn(cell, i);
                trackGrid.Children.Add(cell);
            }

            var refObj = new StemGliderRef
            {
                Glider = glider,
                Transform = gliderTr,
                TrackGrid = trackGrid,
                Labels = labels,
                CompactMini = compactMini
            };
            _stemGliders.Add(refObj);

            trackGrid.SizeChanged += (s, e) =>
            {
                double segW = trackGrid.ActualWidth / 3.0;
                if (segW > 0)
                {
                    refObj.Transform.BeginAnimation(TranslateTransform.XProperty, null);
                    refObj.Transform.X = Math.Max(0, Math.Min(2, _settings.StemMode)) * segW;
                }
            };

            outer.Child = trackGrid;
            return outer;
        }

        private static Brush GetGliderBrushForIndex(int idx)
        {
            if (idx == 1) return WpfTheme.GliderGoldBrush;
            if (idx == 2) return WpfTheme.GliderPlatinumBrush;
            return WpfTheme.GliderSilverBrush;
        }

        private static Brush GetGliderTextBrush(bool active, int activeIdx)
        {
            if (!active) return WpfTheme.TextSecondaryBrush;
            if (activeIdx == 2) return WpfTheme.AccentForegroundBrush;
            return WpfTheme.DarkInkBrush;
        }

        private void SyncAllStemGliders(int targetIdx)
        {
            for (int g = _stemGliders.Count - 1; g >= 0; g--)
            {
                var item = _stemGliders[g];
                if (!item.TrackGrid.IsLoaded && !item.CompactMini)
                {
                    _stemGliders.RemoveAt(g);
                    continue;
                }
                item.Glider.Background = GetGliderBrushForIndex(targetIdx);
                for (int i = 0; i < item.Labels.Length; i++)
                {
                    item.Labels[i].Foreground = GetGliderTextBrush(i == targetIdx, targetIdx);
                }
                double segW = item.TrackGrid.ActualWidth / 3.0;
                if (segW > 0)
                {
                    double destX = targetIdx * segW;
                    if (CanAnimate)
                    {
                        var elastic = new BackEase { Amplitude = 0.56, EasingMode = EasingMode.EaseOut };
                        item.Transform.BeginAnimation(TranslateTransform.XProperty,
                            new DoubleAnimation(destX, TimeSpan.FromMilliseconds(390))
                            {
                                EasingFunction = elastic,
                                FillBehavior = FillBehavior.HoldEnd
                            });
                    }
                    else
                    {
                        item.Transform.BeginAnimation(TranslateTransform.XProperty, null);
                        item.Transform.X = destX;
                    }
                }
            }
            if (_cinemaStemCaption != null)
            {
                _cinemaStemCaption.Text = targetIdx == (int)StemMode.VocalsFocus
                    ? "Active: Lead voice frequency focus"
                    : (targetIdx == (int)StemMode.Instrumental
                        ? "Active: Vocals suppressed, bass preserved"
                        : "Active: Unmodified stereo studio mix");
            }
        }

        // UIverse risabbir 2D-projected flip (+ <-> checkmark) Quick-Queue badge
        private Border CreateFlipQueueButton(Track track)
        {
            bool queued = _playQueue.Any(q => q != null && q.Id == track.Id);
            var flipScale = new ScaleTransform(1.0, 1.0);
            var badge = new Border
            {
                Tag = "interactive",
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(7),
                Background = queued ? (Brush)WpfTheme.FlipBackBrush : WpfTheme.FlipFrontBrush,
                Cursor = Cursors.Hand,
                ToolTip = queued ? "In Play Queue (Click to Remove)" : "Quick-Add to Up Next Queue",
                Margin = new Thickness(0, 0, 6, 0),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = flipScale
            };
            var icon = VesperIcons.Create(queued ? VesperIcons.CheckMark : VesperIcons.Plus, 11.5, WpfTheme.AccentForegroundBrush, false, 2.2);
            badge.Child = icon;

            badge.MouseEnter += (s, e) =>
            {
                if (!CanAnimate) return;
                flipScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.12, TimeSpan.FromMilliseconds(140)) { FillBehavior = FillBehavior.HoldEnd });
            };
            badge.MouseLeave += (s, e) =>
            {
                flipScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)) { FillBehavior = FillBehavior.HoldEnd });
            };
            badge.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                bool nowQueued = _playQueue.Any(q => q != null && q.Id == track.Id);
                Action applyState = () =>
                {
                    if (!nowQueued)
                    {
                        _playQueue.Insert(Math.Min(_playQueue.Count, Math.Max(0, _queueIndex + 1)), track);
                        PreloadUpcomingTrack();
                        badge.Background = WpfTheme.FlipBackBrush;
                        SetIconPathData(icon, VesperIcons.CheckMark, WpfTheme.AccentForegroundBrush, false);
                        badge.ToolTip = "In Play Queue (Click to Remove)";
                        ShowToast("Queued: " + track.Title);
                    }
                    else
                    {
                        int removeAt = _playQueue.FindIndex(q => q != null && q.Id == track.Id);
                        if (removeAt >= 0 && removeAt != _queueIndex)
                        {
                            _playQueue.RemoveAt(removeAt);
                            if (removeAt < _queueIndex) _queueIndex--;
                            badge.Background = WpfTheme.FlipFrontBrush;
                            SetIconPathData(icon, VesperIcons.Plus, WpfTheme.AccentForegroundBrush, false);
                            badge.ToolTip = "Quick-Add to Up Next Queue";
                            ShowToast("Removed from upcoming queue");
                        }
                        else
                        {
                            ShowToast("Currently playing");
                        }
                    }
                };

                if (!CanAnimate)
                {
                    applyState();
                    return;
                }
                var flipOut = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(110))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                };
                flipOut.Completed += (cs, ce) =>
                {
                    applyState();
                    var flipIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160))
                    {
                        EasingFunction = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut },
                        FillBehavior = FillBehavior.Stop
                    };
                    flipScale.BeginAnimation(ScaleTransform.ScaleXProperty, flipIn);
                };
                flipScale.BeginAnimation(ScaleTransform.ScaleXProperty, flipOut);
            };
            return badge;
        }

        private StackPanel BuildEqualizerCluster(ScaleTransform[] scales, double maxH, double barW, Thickness margin)
        {
            var panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Height = maxH,
                Margin = margin,
                ToolTip = "Live Audio Spectrum"
            };
            for (int i = 0; i < scales.Length; i++)
            {
                scales[i] = new ScaleTransform(1.0, 0.14);
                var bar = new Border
                {
                    Width = barW,
                    Height = maxH,
                    CornerRadius = new CornerRadius(barW * 0.5),
                    Background = WpfTheme.LinkAccentBrush,
                    Margin = new Thickness(i == 0 ? 0 : 2.5, 0, 0, 0),
                    RenderTransformOrigin = new Point(0.5, 1.0),
                    RenderTransform = scales[i]
                };
                panel.Children.Add(bar);
            }
            return panel;
        }

        private Button WrapVectorButton(System.Windows.Shapes.Path icon, double size, string tooltip, Action onClick)
        {
            var b = new Button
            {
                Content = icon,
                Width = size,
                Height = size,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                Style = _cachedGhostStyle
            };
            b.Click += (s, e) => onClick();
            return b;
        }

        private Button CreateSpeedButton()
        {
            var b = new Button
            {
                Content = FormatSpeedLabel(_settings.PlaybackSpeed),
                Height = 26,
                Padding = new Thickness(9, 2, 9, 2),
                FontFamily = WpfTheme.MonoFont,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.TextSecondaryBrush,
                Background = WpfTheme.SubtlePillBrush,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "Playback Speed",
                Style = _cachedActionPillStyle
            };
            b.Click += (s, e) => CyclePlaybackSpeed();
            return b;
        }

        private double GetEffectiveTrackDuration()
        {
            double dur = _audio.GetDurationSeconds();
            if (dur <= 0 && _currentTrack != null) dur = _currentTrack.DurationSeconds;
            return dur;
        }

        private void SeekAbsolute(double targetSeconds)
        {
            double dur = GetEffectiveTrackDuration();
            double clamped = Math.Max(0, targetSeconds);
            if (dur > 0.2) clamped = Math.Min(dur - 0.15, clamped);
            _audio.SeekToSeconds(clamped);
            if (dur > 0) SyncSeekProgress(clamped / dur, (int)clamped, (int)dur);
            else SyncSeekProgress(0, (int)clamped, 0);
            UpdateSyncedLyricHighlight(clamped);
        }

        private void StepSeekRelative(double deltaSeconds)
        {
            double dur = GetEffectiveTrackDuration();
            if (dur <= 0) return;
            SeekAbsolute(_audio.GetPositionSeconds() + deltaSeconds);
        }

        private void WireSeekSlider(Slider slider)
        {
            Action commitSeek = () =>
            {
                if (!_isDraggingSeek) return;
                _isDraggingSeek = false;
                if (slider.IsMouseCaptured) slider.ReleaseMouseCapture();
                double dur = GetEffectiveTrackDuration();
                if (dur > 0)
                {
                    double targetSec = Math.Max(0, Math.Min(dur - 0.15, slider.Value * dur));
                    SeekAbsolute(targetSec);
                }
            };
            slider.PreviewMouseLeftButtonDown += (s, e) =>
            {
                _isDraggingSeek = true;
                if (slider.ActualWidth > 1)
                {
                    double ratio = Math.Max(0.0, Math.Min(1.0, e.GetPosition(slider).X / slider.ActualWidth));
                    slider.Value = ratio;
                    double dur = GetEffectiveTrackDuration();
                    if (dur > 0) SeekAbsolute(ratio * dur);
                }
                if (Mouse.LeftButton == MouseButtonState.Pressed) slider.CaptureMouse();
                e.Handled = true;
            };
            slider.PreviewMouseMove += (s, e) =>
            {
                if (!_isDraggingSeek || e.LeftButton != MouseButtonState.Pressed || slider.ActualWidth <= 1) return;
                double ratio = Math.Max(0.0, Math.Min(1.0, e.GetPosition(slider).X / slider.ActualWidth));
                slider.Value = ratio;
                double dur = GetEffectiveTrackDuration();
                if (dur > 0) SyncSeekProgress(ratio, (int)(ratio * dur), (int)dur);
            };
            slider.PreviewMouseLeftButtonUp += (s, e) =>
            {
                commitSeek();
                e.Handled = true;
            };
            slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((s, e) => { _isDraggingSeek = true; }));
            slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((s, e) => commitSeek()));
            slider.LostMouseCapture += (s, e) => { if (_isDraggingSeek) commitSeek(); };
        }

        private void ExitSearchToDiscover()
        {
            _searchDebounceTimer.Stop();
            _searchBox.Text = string.Empty;
            _onlineResults.Clear();
            _isSearchingOnline = false;
            _onlineError = null;
            _displayLimit = 12;
            Keyboard.ClearFocus();
            SwitchView(ViewMode.Discover);
        }

        private void SwitchView(ViewMode mode)
        {
            _viewMode = mode;
            _displayLimit = 12;
            UpdateNavVisuals();
            RefreshSidebarMixes();
            RenderStage(true);
            CompactMemory(30);
        }

        private void UpdateNavVisuals()
        {
            foreach (var kv in _navItems)
            {
                bool active = kv.Key == _viewMode;
                bool becameActive = active && kv.Value.Item2.Visibility != Visibility.Visible;
                kv.Value.Item1.Background = active ? WpfTheme.ActivePillBrush : Brushes.Transparent;
                kv.Value.Item1.Foreground = active ? WpfTheme.TextPrimaryBrush : WpfTheme.TextSecondaryBrush;
                kv.Value.Item1.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                kv.Value.Item2.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                kv.Value.Item2.Background = WpfTheme.LinkAccentBrush;
                if (becameActive && CanAnimate)
                {
                    var barScale = new ScaleTransform(1.0, 1.0);
                    kv.Value.Item2.RenderTransformOrigin = new Point(0.5, 0.5);
                    kv.Value.Item2.RenderTransform = barScale;
                    barScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.2, 1.0, TimeSpan.FromMilliseconds(220))
                    {
                        EasingFunction = new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut },
                        FillBehavior = FillBehavior.Stop
                    });
                }
            }
            if (_queueIcon != null) _queueIcon.Stroke = _viewMode == ViewMode.Queue ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.TextMutedBrush;
            if (_profilePillBtn != null)
            {
                bool onProf = _viewMode == ViewMode.Profile;
                _profilePillBtn.Background = onProf ? WpfTheme.ActivePillBrush : WpfTheme.InputSurfaceBrush;
            }
        }

        private void RenderStage(bool animate)
        {
            _stageStack.Children.Clear();
            _lyricLineBlocks.Clear();
            _lyricWordRuns.Clear();
            _lyricTransforms.Clear();
            _lyricScales.Clear();
            _renderedRows.Clear();

            if (_viewMode == ViewMode.Discover)
            {
                var sourceList = SortTracks(_feedTracks.Count > 0 ? _feedTracks : _library.Tracks);
                var bentoEl = BuildBorderlessBentoShowcase(sourceList);
                var genreEl = BuildGenrePills();
                _stageStack.Children.Add(bentoEl);
                _stageStack.Children.Add(genreEl);

                FrameworkElement shelfHeaderEl = null;
                FrameworkElement shelfEl = null;
                FrameworkElement suggestHeaderEl = null;
                FrameworkElement suggestEl = null;
                FrameworkElement listEl = null;

                if (sourceList.Count > 0)
                {
                    if (_activeFeedGenre == "All")
                    {
                        var jumpPool = new List<Track>();
                        var seenJump = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        if (_library.RecentlyPlayed != null)
                        {
                            foreach (var rt in _library.RecentlyPlayed)
                            {
                                if (rt != null && !string.IsNullOrEmpty(rt.Id) && seenJump.Add(rt.Id)) jumpPool.Add(rt);
                            }
                        }
                        foreach (var ft in sourceList)
                        {
                            if (ft != null && !string.IsNullOrEmpty(ft.Id) && seenJump.Add(ft.Id)) jumpPool.Add(ft);
                        }

                        int totalPages = Math.Max(1, (jumpPool.Count + 3) / 4);
                        if (_jumpBackPage >= totalPages) _jumpBackPage = 0;
                        if (_jumpBackPage < 0) _jumpBackPage = totalPages - 1;

                        var featured = jumpPool.Skip(_jumpBackPage * 4).Take(4).ToList();
                        string shelfTitle = (_library.RecentlyPlayed != null && _library.RecentlyPlayed.Count > 0)
                            ? "Jump Back In"
                            : "Featured Releases";

                        var arrowBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                        arrowBar.Children.Add(new TextBlock
                        {
                            Text = string.Format("{0}/{1}", _jumpBackPage + 1, totalPages),
                            FontFamily = WpfTheme.MonoFont,
                            FontSize = 10.5,
                            Foreground = WpfTheme.TextMutedBrush,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(0, 0, 8, 0)
                        });
                        var btnJumpLeft = WrapVectorButton(VesperIcons.Create(VesperIcons.ArrowLeft, 13, WpfTheme.TextPrimaryBrush, false, 2.1), 28, "Previous Releases", () =>
                        {
                            _jumpBackPage = (_jumpBackPage - 1 + totalPages) % totalPages;
                            RenderStage(false);
                        });
                        btnJumpLeft.Background = WpfTheme.SubtlePillBrush;
                        btnJumpLeft.Margin = new Thickness(0, 0, 6, 0);
                        var btnJumpRight = WrapVectorButton(VesperIcons.Create(VesperIcons.ArrowRight, 13, WpfTheme.TextPrimaryBrush, false, 2.1), 28, "Next Releases", () =>
                        {
                            _jumpBackPage = (_jumpBackPage + 1) % totalPages;
                            RenderStage(false);
                        });
                        btnJumpRight.Background = WpfTheme.SubtlePillBrush;
                        arrowBar.Children.Add(btnJumpLeft);
                        arrowBar.Children.Add(btnJumpRight);

                        shelfHeaderEl = BuildSectionHeader(shelfTitle, arrowBar);
                        shelfEl = BuildFramelessCoverShelf(featured, jumpPool);
                        _stageStack.Children.Add(shelfHeaderEl);
                        _stageStack.Children.Add(shelfEl);

                        var suggested = GetCurrentSuggestedTracks(6);
                        if (suggested.Count > 0)
                        {
                            string basis = BuildRecentBasisLabel();
                            var suggestRight = new TextBlock
                            {
                                Text = basis,
                                FontFamily = WpfTheme.MonoFont,
                                FontSize = 10,
                                Foreground = WpfTheme.LinkAccentBrush,
                                VerticalAlignment = VerticalAlignment.Center,
                                TextTrimming = TextTrimming.CharacterEllipsis,
                                MaxWidth = 380
                            };
                            suggestHeaderEl = BuildSectionHeader("Suggested For You (6)", suggestRight);
                            suggestEl = BuildSuggestedGrid(suggested);
                            _stageStack.Children.Add(suggestHeaderEl);
                            _stageStack.Children.Add(suggestEl);
                        }
                    }

                    _stageStack.Children.Add(BuildSectionHeader(
                        _activeFeedGenre == "All" ? "Trending Full Streams" : _activeFeedGenre + " Streams",
                        BuildSortBar()));
                    listEl = BuildBorderlessTrackList(sourceList);
                    _stageStack.Children.Add(listEl);
                }
                else if (_isLoadingFeed)
                {
                    _stageStack.Children.Add(BuildSkeletonLoader(4));
                }
                else
                {
                    _stageStack.Children.Add(BuildEmptyHint("Search any song or artist above, or drop local MP3/WAV files."));
                }

                if (animate && CanAnimate)
                {
                    AnimateElementEntrance(bentoEl, 16, 260, 0);
                    AnimateElementEntrance(genreEl, 12, 240, 35);
                    if (shelfHeaderEl != null) AnimateElementEntrance(shelfHeaderEl, 14, 240, 55);
                    if (shelfEl != null) AnimateElementEntrance(shelfEl, 18, 280, 75);
                    if (suggestHeaderEl != null) AnimateElementEntrance(suggestHeaderEl, 14, 240, 90);
                    if (suggestEl != null) AnimateElementEntrance(suggestEl, 18, 280, 105);
                    if (listEl != null) AnimateElementEntrance(listEl, 18, 300, 120);
                }
            }
            else if (_viewMode == ViewMode.Search)
            {
                BuildSearchStage();
            }
            else if (_viewMode == ViewMode.Creator)
            {
                BuildCreatorStage();
            }
            else if (_viewMode == ViewMode.Vocals)
            {
                BuildCinemaVocalsStage();
            }
            else if (_viewMode == ViewMode.Queue)
            {
                BuildQueueStage();
            }
            else if (_viewMode == ViewMode.Profile)
            {
                BuildProfileStage();
            }
            else if (_viewMode == ViewMode.Playlists)
            {
                var hdrRow = new Grid { Margin = new Thickness(0, 4, 0, 14) };
                hdrRow.Children.Add(new TextBlock
                {
                    Text = "Collections & Separated Mixes",
                    FontFamily = WpfTheme.DisplayFont,
                    FontSize = 25,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = WpfTheme.TextPrimaryBrush,
                    VerticalAlignment = VerticalAlignment.Center
                });
                var plTopBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                var newMixBtn = CreateActionPill("+ New Mix", true, (s, e) => OnCreatePlaylistClicked(null, null));
                plTopBtns.Children.Add(newMixBtn);
                hdrRow.Children.Add(plTopBtns);
                _stageStack.Children.Add(hdrRow);

                var wrap = new WrapPanel();
                int ci = 0;
                var sortedPlaylists = _library.Playlists
                    .OrderByDescending(p => p.IsFavorite)
                    .ThenByDescending(p => p.Id == "liked")
                    .ToList();
                foreach (var pl in sortedPlaylists)
                {
                    var card = BuildPlaylistCard(pl);
                    wrap.Children.Add(card);
                    if (animate && CanAnimate) AnimateElementEntrance(card, 16, 250, Math.Min(ci * 40, 200));
                    ci++;
                }
                _stageStack.Children.Add(wrap);
            }
            else if (_viewMode == ViewMode.PlaylistDetail && _activePlaylist != null)
            {
                BuildPlaylistDetailStage();
            }
            else if (_viewMode == ViewMode.Podcasts)
            {
                BuildPodcastsStage();
            }
            else if (_viewMode == ViewMode.Settings)
            {
                BuildSettingsStage();
            }

            if (animate && CanAnimate)
            {
                var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
                _stageSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(270)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                _stageScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.986, 1.0, TimeSpan.FromMilliseconds(270)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                _stageScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.986, 1.0, TimeSpan.FromMilliseconds(270)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                _stageStack.BeginAnimation(OpacityProperty, new DoubleAnimation(0.18, 1.0, TimeSpan.FromMilliseconds(240)) { FillBehavior = FillBehavior.Stop });
            }
        }

        private string BuildRecentBasisLabel()
        {
            var r3 = (_library.RecentlyPlayed ?? new List<Track>()).Where(t => t != null).Take(3).ToList();
            if (r3.Count == 0) return "TOP PICKS FOR YOU";
            string names = string.Join(", ", r3.Select(r => string.IsNullOrWhiteSpace(r.Artist) ? r.Title : r.Artist).Distinct().Take(3));
            return "BASED ON: " + names.ToUpperInvariant();
        }

        private List<Track> GetCurrentSuggestedTracks(int limit)
        {
            var pool = new List<Track>();
            if (_suggestedOnline != null) pool.AddRange(_suggestedOnline);
            if (_feedTracks != null) pool.AddRange(_feedTracks);
            if (_onlineResults != null) pool.AddRange(_onlineResults);
            if (_library.Tracks != null) pool.AddRange(_library.Tracks);
            return OnlineSearchService.BuildSuggestedTracks(_library.RecentlyPlayed, pool, limit);
        }

        private void RefreshSuggestedTracks()
        {
            var r3 = (_library.RecentlyPlayed ?? new List<Track>()).Where(t => t != null).Take(3).ToList();
            if (r3.Count == 0 || _settings.GameSafeMode) return;
            string key = string.Join("|", r3.Select(t => t.Id));
            if (string.Equals(_suggestedSeedKey, key, StringComparison.Ordinal) || _isLoadingSuggestions) return;

            _suggestedSeedKey = key;
            _isLoadingSuggestions = true;
            int seq = ++_suggestSeq;
            OnlineSearchService.FetchSuggestionsFromRecentAsync(r3, list =>
            {
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    _isLoadingSuggestions = false;
                    if (seq != _suggestSeq) return;
                    if (list != null && list.Count > 0)
                    {
                        _suggestedOnline = list;
                        if (_viewMode == ViewMode.Discover) RenderStage(false);
                    }
                }));
            });
        }

        private void AttachRimLitCardMotion(Border card, Brush baseBg, Brush baseBorder, double liftY = -3.0)
        {
            if (card == null) return;
            var lift = new TranslateTransform(0, 0);
            card.RenderTransform = lift;
            card.MouseEnter += (s, e) =>
            {
                card.Background = WpfTheme.CardHoverBrush;
                card.BorderBrush = WpfTheme.IsLightTheme ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.GlowHaloBrush;
                if (CanAnimate)
                {
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(liftY, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                }
            };
            card.MouseLeave += (s, e) =>
            {
                card.Background = baseBg;
                card.BorderBrush = baseBorder;
                if (CanAnimate)
                {
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                }
            };
        }

        private Grid BuildSuggestedGrid(List<Track> tracks)
        {
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 12) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            int rows = (tracks.Count + 2) / 3;
            for (int r = 0; r < rows; r++)
            {
                if (r > 0) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            for (int i = 0; i < tracks.Count; i++)
            {
                var t = tracks[i];
                int idx = i;
                int col = (i % 3) * 2;
                int rowIdx = (i / 3) * 2;

                var card = new Border
                {
                    Tag = "interactive",
                    Background = WpfTheme.InputSurfaceBrush,
                    BorderBrush = WpfTheme.HairlineBrush,
                    BorderThickness = new Thickness(1.1),
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(10),
                    Cursor = Cursors.Hand
                };

                var cg = new Grid();
                cg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                cg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                cg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var artBox = new Border { Width = 58, Height = 58, CornerRadius = new CornerRadius(11), ClipToBounds = true, Margin = new Thickness(0, 0, 12, 0) };
                var artLayers = new Grid();
                var img = new Image { Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                LoadTrackArtwork(img, t);
                artLayers.Children.Add(img);
                var hoverPlayOverlay = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(135, 0, 0, 0)),
                    Opacity = 0,
                    IsHitTestVisible = false,
                    Child = VesperIcons.Create(VesperIcons.PlayFill, 14, Brushes.White, true)
                };
                artLayers.Children.Add(hoverPlayOverlay);
                artBox.Child = artLayers;
                cg.Children.Add(artBox);

                AttachRimLitCardMotion(card, WpfTheme.CardSurfaceBrush, WpfTheme.HairlineBrush, -2.5);
                card.MouseEnter += (s, e) =>
                {
                    if (CanAnimate) hoverPlayOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)) { FillBehavior = FillBehavior.HoldEnd });
                    else hoverPlayOverlay.Opacity = 1.0;
                };
                card.MouseLeave += (s, e) =>
                {
                    if (CanAnimate) hoverPlayOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(150)) { FillBehavior = FillBehavior.HoldEnd });
                    else hoverPlayOverlay.Opacity = 0.0;
                };

                var meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                meta.Children.Add(new TextBlock
                {
                    Text = t.Title,
                    FontFamily = WpfTheme.DisplayFont,
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = WpfTheme.TextPrimaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                var artistTb = new TextBlock
                {
                    Tag = "interactive",
                    Text = string.Format("{0}  \u2022  {1}", t.Artist, t.FormattedDuration),
                    FontSize = 11,
                    Foreground = WpfTheme.TextSecondaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Cursor = Cursors.Hand,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                var capTrack = t;
                artistTb.MouseEnter += (s, e) => artistTb.Foreground = WpfTheme.LinkAccentBrush;
                artistTb.MouseLeave += (s, e) => artistTb.Foreground = WpfTheme.TextSecondaryBrush;
                artistTb.MouseLeftButtonUp += (s, e) => { OpenCreatorProfile(capTrack.Artist, capTrack.ArtworkUrl); e.Handled = true; };
                meta.Children.Add(artistTb);
                Grid.SetColumn(meta, 1);
                cg.Children.Add(meta);

                var actCol = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
                actCol.Children.Add(CreateFlipQueueButton(t));
                Grid.SetColumn(actCol, 2);
                cg.Children.Add(actCol);

                card.Child = cg;
                WireTrackDragSource(card, t);
                card.MouseLeftButtonUp += (s, e) =>
                {
                    if (FindInteractiveAncestor(e.OriginalSource as DependencyObject) == card)
                    {
                        _playQueue = new List<Track>(tracks);
                        PlayTrackAt(idx);
                    }
                };
                card.MouseRightButtonUp += (s, e) => { ShowTrackContextMenu(card, capTrack, tracks, idx); e.Handled = true; };

                Grid.SetColumn(card, col);
                Grid.SetRow(card, rowIdx);
                grid.Children.Add(card);
            }
            return grid;
        }

        private Grid BuildSectionHeader(string title, FrameworkElement rightEl)
        {
            var g = new Grid { Margin = new Thickness(0, 14, 0, 10) };
            g.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 19,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.TextPrimaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (rightEl != null)
            {
                rightEl.HorizontalAlignment = HorizontalAlignment.Right;
                rightEl.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(rightEl);
            }
            return g;
        }

        private StackPanel BuildSortBar()
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal };
            var fields = new[]
            {
                Tuple.Create("Title", SortField.Title),
                Tuple.Create("Source", SortField.Genre),
                Tuple.Create("Plays", SortField.Plays),
                Tuple.Create("Time", SortField.Duration)
            };
            foreach (var f in fields)
            {
                SortField sf = f.Item2;
                bool active = _sortField == sf;
                string lbl = f.Item1 + (active ? (_sortDesc ? " \u25BC" : " \u25B2") : "");
                var pill = new Button
                {
                    Content = lbl,
                    Padding = new Thickness(11, 4, 11, 4),
                    Margin = new Thickness(6, 0, 0, 0),
                    FontFamily = WpfTheme.MonoFont,
                    FontSize = 10,
                    Foreground = active ? (Brush)WpfTheme.AccentForegroundBrush : WpfTheme.TextMutedBrush,
                    Background = active ? (Brush)WpfTheme.AccentBrush : WpfTheme.SubtlePillBrush,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    Style = active ? _cachedActionAccentStyle : _cachedActionPillStyle
                };
                pill.Click += (s, e) => ToggleSort(sf);
                bar.Children.Add(pill);
            }
            return bar;
        }

        private Grid BuildBorderlessBentoShowcase(List<Track> list)
        {
            var bento = new Grid { Height = 204, Margin = new Thickness(0, 4, 0, 14) };
            bento.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.65, GridUnitType.Star) });
            bento.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            bento.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            Track spotlight = _currentTrack ?? (list.Count > 0 ? list[0] : null);

            var leftCard = new Border
            {
                Background = WpfTheme.CardSurfaceBrush,
                BorderBrush = WpfTheme.GlowHaloBrush,
                BorderThickness = new Thickness(1.25),
                CornerRadius = new CornerRadius(18),
                ClipToBounds = true
            };
            var leftLayers = new Grid();
            if (spotlight != null)
            {
                var spotWash = new Image
                {
                    Source = WpfArtGenerator.GetHdTrackArt(spotlight),
                    Stretch = Stretch.UniformToFill,
                    Opacity = WpfTheme.IsLightTheme ? 0.08 : 0.18,
                    IsHitTestVisible = false
                };
                RenderOptions.SetBitmapScalingMode(spotWash, BitmapScalingMode.HighQuality);
                if (!string.IsNullOrEmpty(spotlight.ArtworkUrl) && OnlineSearchService.GetCachedHdArtwork(spotlight.ArtworkUrl) == null)
                {
                    OnlineSearchService.LoadHdArtworkForTarget(spotlight.ArtworkUrl, bmp => Dispatcher.BeginInvoke((Action)(() => spotWash.Source = bmp)));
                }
                leftLayers.Children.Add(spotWash);
                leftLayers.Children.Add(new Border
                {
                    IsHitTestVisible = false,
                    Background = new LinearGradientBrush(
                        Color.FromArgb(WpfTheme.IsLightTheme ? (byte)190 : (byte)165, WpfTheme.CardSurfaceBrush.Color.R, WpfTheme.CardSurfaceBrush.Color.G, WpfTheme.CardSurfaceBrush.Color.B),
                        Color.FromArgb(WpfTheme.IsLightTheme ? (byte)242 : (byte)235, WpfTheme.CardSurfaceBrush.Color.R, WpfTheme.CardSurfaceBrush.Color.G, WpfTheme.CardSurfaceBrush.Color.B),
                        new Point(0, 0), new Point(1, 0.4))
                });
            }
            var lg = new Grid { Margin = new Thickness(20) };
            lg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            lg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var spotScale = new ScaleTransform(1.0, 1.0);
            var artFrame = new Border
            {
                Width = 144,
                Height = 144,
                CornerRadius = new CornerRadius(14),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 20, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var artLayer = new Grid();
            var artImg = new Image
            {
                Source = WpfArtGenerator.GetHdTrackArt(spotlight),
                Stretch = Stretch.UniformToFill,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = spotScale
            };
            RenderOptions.SetBitmapScalingMode(artImg, BitmapScalingMode.HighQuality);
            if (spotlight != null && !string.IsNullOrEmpty(spotlight.ArtworkUrl) && OnlineSearchService.GetCachedHdArtwork(spotlight.ArtworkUrl) == null)
            {
                OnlineSearchService.LoadHdArtworkForTarget(spotlight.ArtworkUrl, bmp => Dispatcher.BeginInvoke((Action)(() => SetImageWithFade(artImg, bmp))));
            }
            artLayer.Children.Add(artImg);
            artLayer.Children.Add(CreateCoverSheenOverlay(14, 144));
            artFrame.Child = artLayer;
            var artHost = WrapCoverWithAppleShadow(artFrame, 14);
            leftCard.MouseEnter += (s, e) =>
            {
                leftCard.BorderBrush = WpfTheme.LinkAccentBrush;
                if (!CanAnimate) return;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                spotScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.045, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                spotScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.045, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
            };
            leftCard.MouseLeave += (s, e) =>
            {
                leftCard.BorderBrush = WpfTheme.GlowHaloBrush;
                if (!CanAnimate) return;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                spotScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                spotScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
            };
            Grid.SetColumn(artHost, 0);
            lg.Children.Add(artHost);

            var meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            meta.Children.Add(new TextBlock
            {
                Text = _audio.IsPlaying ? "NOW STREAMING" : "SPOTLIGHT  \u2022  FULL LENGTH",
                FontFamily = WpfTheme.MonoFont,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.LinkAccentBrush
            });

            meta.Children.Add(new TextBlock
            {
                Text = spotlight != null ? spotlight.Title : "Every Song. Full Length.",
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 24,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.TextPrimaryBrush,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 62,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 4, 0, 4)
            });
            var spotArtistTb = new TextBlock
            {
                Tag = spotlight != null ? "interactive" : null,
                Text = spotlight != null
                    ? string.Format("{0}  \u2022  {1}", spotlight.Artist, spotlight.FormattedDuration)
                    : "YouTube Music & Audius full-track streaming with vocal separation.",
                FontSize = 13.5,
                Foreground = WpfTheme.TextSecondaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 14),
                Cursor = spotlight != null ? Cursors.Hand : Cursors.Arrow,
                ToolTip = spotlight != null ? "Open creator profile" : null
            };
            if (spotlight != null)
            {
                var spotTrack = spotlight;
                spotArtistTb.MouseEnter += (s, e) => { spotArtistTb.Foreground = WpfTheme.LinkAccentBrush; spotArtistTb.TextDecorations = TextDecorations.Underline; };
                spotArtistTb.MouseLeave += (s, e) => { spotArtistTb.Foreground = WpfTheme.TextSecondaryBrush; spotArtistTb.TextDecorations = null; };
                spotArtistTb.MouseLeftButtonUp += (s, e) => { OpenCreatorProfile(spotTrack.Artist, spotTrack.ArtworkUrl); e.Handled = true; };
            }
            meta.Children.Add(spotArtistTb);

            var ctaRow = new StackPanel { Orientation = Orientation.Horizontal };
            ctaRow.Children.Add(CreateActionPill(_audio.IsPlaying ? "Resume Queue" : "Listen Now", true, (s, e) =>
            {
                if (_audio.IsPlaying) { TogglePlayPause(); return; }
                if (list.Count > 0)
                {
                    _playQueue = new List<Track>(list);
                    int startIdx = _currentTrack != null ? list.FindIndex(t => t != null && t.Id == _currentTrack.Id) : -1;
                    PlayTrackAt(startIdx >= 0 ? startIdx : 0);
                }
                else if (_currentTrack != null)
                {
                    TogglePlayPause();
                }
            }));
            var openVocalsBtn = CreateSecondaryPill("Open Vocals", (s, e) => SwitchView(ViewMode.Vocals));
            openVocalsBtn.Margin = new Thickness(10, 0, 0, 0);
            ctaRow.Children.Add(openVocalsBtn);
            meta.Children.Add(ctaRow);

            Grid.SetColumn(meta, 1);
            lg.Children.Add(meta);
            leftLayers.Children.Add(lg);
            leftCard.Child = leftLayers;
            Grid.SetColumn(leftCard, 0);
            bento.Children.Add(leftCard);

            var rightCol = new Grid();
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // ui.md Alternating Light <-> Dark museum canvas tile contrast
            var mixTileScale = new ScaleTransform(1.0, 1.0);
            var mixTile = new Border
            {
                Tag = "interactive",
                Background = WpfTheme.ContrastTileBrush,
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(18, 12, 18, 12),
                Cursor = Cursors.Hand
            };
            mixTile.MouseEnter += (s, e) =>
            {
                if (!CanAnimate) return;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                mixTileScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.08, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                mixTileScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.08, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
            };
            mixTile.MouseLeave += (s, e) =>
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                mixTileScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                mixTileScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
            };
            mixTile.MouseLeftButtonUp += (s, e) =>
            {
                if (list.Count > 0)
                {
                    _shuffle = true;
                    UpdateTransportGlyphs();
                    _playQueue = new List<Track>(list);
                    PlayTrackAt(_rng.Next(list.Count));
                }
            };
            var mg = new Grid();
            mg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var mixInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            mixInfo.Children.Add(new TextBlock { Text = "INSTANT SESSION", FontFamily = WpfTheme.MonoFont, FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = WpfTheme.AccentBrush });
            mixInfo.Children.Add(new TextBlock { Text = "Shuffle Full Tracks", FontFamily = WpfTheme.DisplayFont, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = WpfTheme.ContrastTileInkBrush, Margin = new Thickness(0, 2, 0, 1) });
            mixInfo.Children.Add(new TextBlock { Text = string.Format("{0} streams ready", Math.Max(list.Count, _library.Tracks.Count)), FontSize = 11.5, Foreground = WpfTheme.ContrastTileMutedBrush });
            mg.Children.Add(mixInfo);

            var mixBadge = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(20),
                Background = WpfTheme.AccentBrush,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = mixTileScale,
                Child = VesperIcons.Create(VesperIcons.Shuffle, 16, WpfTheme.AccentForegroundBrush, false, 2.1)
            };
            Grid.SetColumn(mixBadge, 1);
            mg.Children.Add(mixBadge);
            mixTile.Child = mg;
            Grid.SetRow(mixTile, 0);
            rightCol.Children.Add(mixTile);

            string peekLine = (_currentLyrics != null && _currentLyrics.HasSynced && _activeLyricIndex >= 0 && _activeLyricIndex < _currentLyrics.Lines.Count)
                ? "\"" + _currentLyrics.Lines[_activeLyricIndex].Text + "\""
                : "Isolate vocals or instrumentals live";
            var vocTile = new Border
            {
                Tag = "interactive",
                Background = WpfTheme.CardSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1.1),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(18, 12, 18, 12),
                Cursor = Cursors.Hand
            };
            AttachRimLitCardMotion(vocTile, WpfTheme.CardSurfaceBrush, WpfTheme.HairlineBrush, -2.0);
            vocTile.MouseLeftButtonUp += (s, e) => SwitchView(ViewMode.Vocals);
            var vg = new Grid();
            vg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            vg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var vocInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            vocInfo.Children.Add(new TextBlock { Text = "CINEMA VOCALS + STEMS", FontFamily = WpfTheme.MonoFont, FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = WpfTheme.LinkAccentBrush });
            vocInfo.Children.Add(new TextBlock { Text = "Synced Lyrics & Stems", FontFamily = WpfTheme.DisplayFont, FontSize = 15.5, FontWeight = FontWeights.SemiBold, Foreground = WpfTheme.TextPrimaryBrush, Margin = new Thickness(0, 2, 0, 1) });
            vocInfo.Children.Add(new TextBlock { Text = peekLine, FontSize = 11.5, FontStyle = FontStyles.Italic, Foreground = WpfTheme.TextSecondaryBrush, TextTrimming = TextTrimming.CharacterEllipsis });
            vg.Children.Add(vocInfo);

            var vocIconBadge = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(20),
                Background = WpfTheme.ActivePillBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Child = VesperIcons.Create(VesperIcons.AudioWave, 17, WpfTheme.LinkAccentBrush, false, 2.0)
            };
            Grid.SetColumn(vocIconBadge, 1);
            vg.Children.Add(vocIconBadge);
            vocTile.Child = vg;
            Grid.SetRow(vocTile, 2);
            rightCol.Children.Add(vocTile);

            Grid.SetColumn(rightCol, 2);
            bento.Children.Add(rightCol);
            return bento;
        }

        private WrapPanel BuildGenrePills()
        {
            var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            string[] genres = { "All", "Electronic", "Hip-Hop/Rap", "Ambient", "Rock", "R&B/Soul", "House" };
            foreach (string g in genres)
            {
                string genre = g;
                bool active = _activeFeedGenre == genre;
                var chip = CreateActionPill(genre == "All" ? "Top Hits" : genre, active, (s, e) => LoadFeed(genre));
                chip.Margin = new Thickness(0, 0, 8, 6);
                wrap.Children.Add(chip);
            }
            return wrap;
        }

        private void WireTrackDragSource(Border element, Track track)
        {
            element.PreviewMouseLeftButtonDown += (s, e) =>
            {
                _rowDragOrigin = e.GetPosition(this);
            };
            element.PreviewMouseLeftButtonUp += (s, e) =>
            {
                _rowDragOrigin = null;
            };
            element.PreviewMouseMove += (s, e) =>
            {
                if (_rowDragOrigin.HasValue && e.LeftButton == MouseButtonState.Pressed)
                {
                    Point cur = e.GetPosition(this);
                    if (Math.Abs(cur.X - _rowDragOrigin.Value.X) > 7 || Math.Abs(cur.Y - _rowDragOrigin.Value.Y) > 7)
                    {
                        _rowDragOrigin = null;
                        DragDrop.DoDragDrop(element, new DataObject("VesperTrack", track), DragDropEffects.Copy);
                    }
                }
            };
        }

        private Grid BuildFramelessCoverShelf(List<Track> cards, List<Track> queueSource)
        {
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 12) };
            for (int c = 0; c < cards.Count; c++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var t = cards[c];
                int idx = c;

                var card = new Border
                {
                    Tag = "interactive",
                    Background = WpfTheme.CardSurfaceBrush,
                    BorderBrush = WpfTheme.HairlineBrush,
                    BorderThickness = new Thickness(1.1),
                    CornerRadius = new CornerRadius(18),
                    Padding = new Thickness(10),
                    Margin = new Thickness(0, 0, c < cards.Count - 1 ? 10 : 0, 0),
                    Cursor = Cursors.Hand
                };
                AttachRimLitCardMotion(card, WpfTheme.CardSurfaceBrush, WpfTheme.HairlineBrush, -3.5);

                var st = new StackPanel();
                var artHost = new Grid { Height = 128, Margin = new Thickness(0, 0, 0, 10) };

                var imgScale = new ScaleTransform(1.0, 1.0);
                var artFrame = new Border { Height = 128, CornerRadius = new CornerRadius(12), ClipToBounds = true };
                var img = new Image
                {
                    Source = WpfArtGenerator.GetHdTrackArt(t),
                    Stretch = Stretch.UniformToFill,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = imgScale
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                if (!string.IsNullOrEmpty(t.ArtworkUrl) && OnlineSearchService.GetCachedHdArtwork(t.ArtworkUrl) == null)
                {
                    OnlineSearchService.LoadHdArtworkForTarget(t.ArtworkUrl, bmp => Dispatcher.BeginInvoke((Action)(() => SetImageWithFade(img, bmp))));
                }
                artFrame.Child = img;

                // Subtle Apple product floor shadow behind album art
                artHost.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(13),
                    Background = WpfTheme.ShadowOuterBrush,
                    Margin = new Thickness(4, 6, -4, -6),
                    IsHitTestVisible = false
                });
                artHost.Children.Add(artFrame);

                var durBadge = new Border
                {
                    Background = WpfTheme.BadgeDarkBgBrush,
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(6, 2, 6, 2),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(8),
                    Child = new TextBlock { Text = t.FormattedDuration, FontFamily = WpfTheme.MonoFont, FontSize = 9.5, Foreground = WpfTheme.AccentForegroundBrush }
                };
                artHost.Children.Add(durBadge);

                var playSlide = new TranslateTransform(0, 10);
                var hoverPlay = new Border
                {
                    Width = 36,
                    Height = 36,
                    CornerRadius = new CornerRadius(18),
                    Background = WpfTheme.AccentBrush,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(8),
                    Opacity = 0,
                    IsHitTestVisible = false,
                    RenderTransform = playSlide,
                    Child = VesperIcons.Create(VesperIcons.PlayFill, 13, WpfTheme.AccentForegroundBrush, true)
                };
                artHost.Children.Add(hoverPlay);
                st.Children.Add(artHost);

                st.Children.Add(new TextBlock
                {
                    Text = t.Title,
                    FontFamily = WpfTheme.DisplayFont,
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = WpfTheme.TextPrimaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                st.Children.Add(new TextBlock
                {
                    Text = t.Artist,
                    FontSize = 12,
                    Foreground = WpfTheme.TextSecondaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 2, 0, 0)
                });

                WireTrackDragSource(card, t);
                card.MouseEnter += (s, e) =>
                {
                    if (CanAnimate)
                    {
                        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                        imgScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                        imgScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                        hoverPlay.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                        playSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                    }
                    else
                    {
                        hoverPlay.Opacity = 1.0;
                        playSlide.Y = 0.0;
                    }
                };
                card.MouseLeave += (s, e) =>
                {
                    if (CanAnimate)
                    {
                        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                        imgScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                        imgScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                        hoverPlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(160)) { FillBehavior = FillBehavior.HoldEnd });
                        playSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10.0, TimeSpan.FromMilliseconds(180)) { FillBehavior = FillBehavior.HoldEnd });
                    }
                    else
                    {
                        hoverPlay.Opacity = 0.0;
                        playSlide.Y = 10.0;
                    }
                };
                card.MouseLeftButtonUp += (s, e) => { _playQueue = new List<Track>(queueSource); PlayTrackAt(idx); };
                card.MouseRightButtonUp += (s, e) => { ShowTrackContextMenu(card, t, queueSource, idx); e.Handled = true; };

                card.Child = st;
                Grid.SetColumn(card, c);
                grid.Children.Add(card);
            }
            return grid;
        }

        private StackPanel BuildBorderlessTrackList(List<Track> tracks)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
            int visibleCount = Math.Min(tracks.Count, _displayLimit);
            for (int i = 0; i < visibleCount; i++)
            {
                var track = tracks[i];
                int idx = i;
                bool isCurrent = _currentTrack != null && _currentTrack.Id == track.Id;

                var rowSlide = new TranslateTransform(0, 0);
                var row = new Border
                {
                    Tag = "interactive",
                    Height = 52,
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(10, 0, 12, 0),
                    Margin = new Thickness(0, 1, 0, 1),
                    Cursor = Cursors.Hand,
                    Background = isCurrent ? WpfTheme.RowActiveBrush : Brushes.Transparent,
                    RenderTransform = rowSlide
                };

                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(124) });

                var col0Grid = new Grid();
                var whiteBar = new Border
                {
                    Width = 3,
                    Height = 18,
                    CornerRadius = new CornerRadius(1.5),
                    Background = WpfTheme.LinkAccentBrush,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = isCurrent ? Visibility.Visible : Visibility.Collapsed
                };
                var idxTxt = new TextBlock
                {
                    Text = isCurrent && _audio.IsPlaying ? "\u25B6" : (i + 1).ToString("D2"),
                    FontFamily = WpfTheme.MonoFont,
                    FontSize = 11.5,
                    Tag = (i + 1).ToString("D2"),
                    Foreground = isCurrent ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.TextMutedBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                col0Grid.Children.Add(whiteBar);
                col0Grid.Children.Add(idxTxt);
                Grid.SetColumn(col0Grid, 0);
                g.Children.Add(col0Grid);

                var titleCell = new Grid { Margin = new Thickness(4, 0, 12, 0) };
                titleCell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                titleCell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var thumbFrame = new Border
                {
                    Width = 44,
                    Height = 44,
                    CornerRadius = new CornerRadius(9),
                    ClipToBounds = true,
                    Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                var thumbImg = new Image { Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(thumbImg, BitmapScalingMode.HighQuality);
                LoadTrackArtwork(thumbImg, track);
                thumbFrame.Child = thumbImg;
                Grid.SetColumn(thumbFrame, 0);
                titleCell.Children.Add(thumbFrame);

                var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var titleTxt = new TextBlock
                {
                    Text = track.Title,
                    FontFamily = WpfTheme.DisplayFont,
                    FontSize = 13.5,
                    FontWeight = isCurrent ? FontWeights.Bold : FontWeights.SemiBold,
                    Foreground = WpfTheme.TextPrimaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                titleStack.Children.Add(titleTxt);
                var artistTxt = new TextBlock
                {
                    Tag = "interactive",
                    Text = track.Artist,
                    FontSize = 11.5,
                    Foreground = WpfTheme.TextSecondaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Cursor = Cursors.Hand,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    ToolTip = "View creator profile"
                };
                var trackCreatorRef = track;
                artistTxt.MouseEnter += (s, e) => { artistTxt.Foreground = WpfTheme.LinkAccentBrush; artistTxt.TextDecorations = TextDecorations.Underline; };
                artistTxt.MouseLeave += (s, e) => { artistTxt.Foreground = WpfTheme.TextSecondaryBrush; artistTxt.TextDecorations = null; };
                artistTxt.MouseLeftButtonUp += (s, e) => { OpenCreatorProfile(trackCreatorRef.Artist, trackCreatorRef.ArtworkUrl); e.Handled = true; };
                titleStack.Children.Add(artistTxt);
                Grid.SetColumn(titleStack, 1);
                titleCell.Children.Add(titleStack);
                Grid.SetColumn(titleCell, 1);
                g.Children.Add(titleCell);

                var sourceTxt = new TextBlock
                {
                    Text = track.Album,
                    FontSize = 11.5,
                    Foreground = WpfTheme.TextMutedBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 16, 0),
                    MaxWidth = 118,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                if (!string.IsNullOrWhiteSpace(track.AttributionUrl))
                {
                    sourceTxt.Cursor = Cursors.Hand;
                    sourceTxt.ToolTip = string.Format("{0} — {1} — Provided by Jamendo. Click to view the track and its license.",
                        track.Artist, track.Title);
                    sourceTxt.MouseLeftButtonUp += (sender, args) =>
                    {
                        try { Process.Start(new ProcessStartInfo(track.AttributionUrl) { UseShellExecute = true }); }
                        catch { ShowToast("Could not open the Jamendo attribution page"); }
                        args.Handled = true;
                    };
                }
                Grid.SetColumn(sourceTxt, 2);
                g.Children.Add(sourceTxt);

                var rightCell = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                rightCell.Children.Add(CreateFlipQueueButton(track));

                var heartIcon = AttachHeartTransform(VesperIcons.Create(VesperIcons.Heart, 13.5, track.IsLiked ? (Brush)WpfTheme.HeartCrimsonBrush : WpfTheme.TextMutedBrush, track.IsLiked, 1.9));
                var heartBtn = WrapVectorButton(heartIcon, 28, "Toggle Like", () => ToggleLike(track));
                heartBtn.Margin = new Thickness(0, 0, 6, 0);
                rightCell.Children.Add(heartBtn);

                rightCell.Children.Add(new TextBlock
                {
                    Text = track.FormattedDuration,
                    FontFamily = WpfTheme.MonoFont,
                    FontSize = 11.5,
                    Foreground = WpfTheme.TextSecondaryBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Width = 40,
                    TextAlignment = TextAlignment.Right
                });
                Grid.SetColumn(rightCell, 3);
                g.Children.Add(rightCell);

                WireTrackDragSource(row, track);
                row.MouseEnter += (s, e) =>
                {
                    bool cur = _currentTrack != null && _currentTrack.Id == track.Id;
                    if (!cur) row.Background = WpfTheme.RowHoverBrush;
                    if (!(cur && _audio.IsPlaying))
                    {
                        idxTxt.Text = "\u25B6";
                        idxTxt.Foreground = WpfTheme.LinkAccentBrush;
                    }
                    if (CanAnimate)
                    {
                        rowSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(4.0, TimeSpan.FromMilliseconds(150))
                        {
                            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                            FillBehavior = FillBehavior.HoldEnd
                        });
                    }
                };
                row.MouseLeave += (s, e) =>
                {
                    bool cur = _currentTrack != null && _currentTrack.Id == track.Id;
                    row.Background = cur ? WpfTheme.RowActiveBrush : Brushes.Transparent;
                    idxTxt.Text = (cur && _audio.IsPlaying) ? "\u25B6" : (string)idxTxt.Tag;
                    idxTxt.Foreground = cur ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.TextMutedBrush;
                    if (CanAnimate)
                    {
                        rowSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(160))
                        {
                            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                            FillBehavior = FillBehavior.HoldEnd
                        });
                    }
                };
                row.MouseLeftButtonUp += (s, e) => { if (FindInteractiveAncestor(e.OriginalSource as DependencyObject) == row) { _playQueue = new List<Track>(tracks); PlayTrackAt(idx); } };
                row.MouseRightButtonUp += (s, e) => { ShowTrackContextMenu(row, track, tracks, idx); e.Handled = true; };

                _renderedRows.Add(new TrackRowRef
                {
                    RowBorder = row,
                    ActiveAccentBar = whiteBar,
                    Track = track,
                    IndexText = idxTxt,
                    TitleText = titleTxt,
                    HeartIcon = heartIcon
                });

                row.Child = g;
                stack.Children.Add(row);
            }

            if (tracks.Count > visibleCount)
            {
                var footer = new Border { Padding = new Thickness(10), Background = Brushes.Transparent };
                var moreBtn = CreateActionPill(string.Format("Load More ({0} remaining)", tracks.Count - visibleCount), false, (s, e) =>
                {
                    _displayLimit += 12;
                    RenderStage(false);
                });
                moreBtn.HorizontalAlignment = HorizontalAlignment.Center;
                footer.Child = moreBtn;
                stack.Children.Add(footer);
            }

            return stack;
        }

        private void UpdateActiveRowVisuals()
        {
            foreach (var r in _renderedRows)
            {
                bool isCurrent = _currentTrack != null && _currentTrack.Id == r.Track.Id;
                r.RowBorder.Background = isCurrent ? WpfTheme.RowActiveBrush : Brushes.Transparent;
                r.ActiveAccentBar.Visibility = isCurrent ? Visibility.Visible : Visibility.Collapsed;
                r.ActiveAccentBar.Background = WpfTheme.LinkAccentBrush;
                r.TitleText.FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal;
                r.IndexText.Text = (isCurrent && _audio.IsPlaying) ? "\u25B6" : (string)r.IndexText.Tag;
                r.IndexText.Foreground = isCurrent ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.TextMutedBrush;
                SetIconBrushAndFill(r.HeartIcon, r.Track.IsLiked ? (Brush)WpfTheme.HeartCrimsonBrush : WpfTheme.TextMutedBrush, r.Track.IsLiked);
            }
        }

        private void BuildCinemaVocalsStage()
        {
            var cinema = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            cinema.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(334) });
            cinema.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            cinema.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // LEFT CINEMA STUDIO CARD + VOCAL SEPARATION CONTROLS
            var leftCard = new Border
            {
                Background = WpfTheme.CardSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(WpfTheme.IsLightTheme ? 1 : 0),
                CornerRadius = new CornerRadius(18),
                ClipToBounds = true,
                VerticalAlignment = VerticalAlignment.Top
            };
            var cardLayers = new Grid();

            // Subtle atmospheric cover wash behind hero cover when enabled
            if (CanAnimate && _currentTrack != null)
            {
                var washImg = new Image
                {
                    Source = WpfArtGenerator.GetHdTrackArt(_currentTrack),
                    Stretch = Stretch.UniformToFill,
                    Opacity = WpfTheme.IsLightTheme ? 0.08 : 0.16,
                    IsHitTestVisible = false
                };
                RenderOptions.SetBitmapScalingMode(washImg, BitmapScalingMode.HighQuality);
                if (!string.IsNullOrEmpty(_currentTrack.ArtworkUrl) && OnlineSearchService.GetCachedHdArtwork(_currentTrack.ArtworkUrl) == null)
                {
                    OnlineSearchService.LoadHdArtworkForTarget(_currentTrack.ArtworkUrl, bmp => Dispatcher.BeginInvoke((Action)(() => washImg.Source = bmp)));
                }
                washImg.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, WpfTheme.IsLightTheme ? 0.08 : 0.16, TimeSpan.FromMilliseconds(460))
                {
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                });
                cardLayers.Children.Add(washImg);
            }

            var ls = new StackPanel { Margin = new Thickness(22), HorizontalAlignment = HorizontalAlignment.Stretch };
            _cinemaCoverScale = new ScaleTransform(1.0, 1.0);
            var coverFrame = new Border
            {
                Width = 216,
                Height = 216,
                CornerRadius = new CornerRadius(16),
                ClipToBounds = true,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 16),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _cinemaCoverScale
            };
            var coverLayers = new Grid();
            var coverImg = new Image { Source = WpfArtGenerator.GetHdTrackArt(_currentTrack), Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(coverImg, BitmapScalingMode.HighQuality);
            if (_currentTrack != null && !string.IsNullOrEmpty(_currentTrack.ArtworkUrl) && OnlineSearchService.GetCachedHdArtwork(_currentTrack.ArtworkUrl) == null)
            {
                OnlineSearchService.LoadHdArtworkForTarget(_currentTrack.ArtworkUrl, bmp => Dispatcher.BeginInvoke((Action)(() => SetImageWithFade(coverImg, bmp))));
            }
            coverLayers.Children.Add(coverImg);
            coverLayers.Children.Add(CreateCoverSheenOverlay(16, 216));
            coverFrame.Child = coverLayers;
            coverFrame.MouseEnter += (s, e) =>
            {
                if (!CanAnimate) return;
                var he = new CubicEase { EasingMode = EasingMode.EaseOut };
                _cinemaCoverScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.035, TimeSpan.FromMilliseconds(220)) { EasingFunction = he, FillBehavior = FillBehavior.HoldEnd });
                _cinemaCoverScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.035, TimeSpan.FromMilliseconds(220)) { EasingFunction = he, FillBehavior = FillBehavior.HoldEnd });
            };
            coverFrame.MouseLeave += (s, e) =>
            {
                if (!CanAnimate) return;
                var he = new CubicEase { EasingMode = EasingMode.EaseOut };
                _cinemaCoverScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = he, FillBehavior = FillBehavior.HoldEnd });
                _cinemaCoverScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = he, FillBehavior = FillBehavior.HoldEnd });
            };
            ls.Children.Add(WrapCoverWithAppleShadow(coverFrame, 16));
            if (CanAnimate)
            {
                var ce = new QuinticEase { EasingMode = EasingMode.EaseOut };
                _cinemaCoverScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.90, 1.0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ce, FillBehavior = FillBehavior.Stop });
                _cinemaCoverScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.90, 1.0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ce, FillBehavior = FillBehavior.Stop });
            }

            ls.Children.Add(new TextBlock
            {
                Text = _currentTrack != null ? _currentTrack.Title : "No track playing",
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 19.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.TextPrimaryBrush,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });
            var cinemaArtistTb = new TextBlock
            {
                Tag = _currentTrack != null ? "interactive" : null,
                Text = _currentTrack != null ? _currentTrack.Artist : "Select a song to start",
                FontSize = 13,
                Foreground = WpfTheme.TextSecondaryBrush,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 3, 0, 14),
                Cursor = _currentTrack != null ? Cursors.Hand : Cursors.Arrow,
                ToolTip = _currentTrack != null ? "Open creator profile" : null
            };
            if (_currentTrack != null)
            {
                var cTrack = _currentTrack;
                cinemaArtistTb.MouseEnter += (s, e) => { cinemaArtistTb.Foreground = WpfTheme.LinkAccentBrush; cinemaArtistTb.TextDecorations = TextDecorations.Underline; };
                cinemaArtistTb.MouseLeave += (s, e) => { cinemaArtistTb.Foreground = WpfTheme.TextSecondaryBrush; cinemaArtistTb.TextDecorations = null; };
                cinemaArtistTb.MouseLeftButtonUp += (s, e) => { OpenCreatorProfile(cTrack.Artist, cTrack.ArtworkUrl); e.Handled = true; };
            }
            ls.Children.Add(cinemaArtistTb);

            var cinemaEq = BuildEqualizerCluster(_cinemaEqScales, 24, 4, new Thickness(0, 0, 0, 16));
            cinemaEq.HorizontalAlignment = HorizontalAlignment.Center;
            ls.Children.Add(cinemaEq);

            // AUDIO STEM / VOCAL SEPARATION MODULE
            var stemBox = new Border
            {
                Background = WpfTheme.IsLightTheme ? WpfTheme.SubtlePillBrush : new SolidColorBrush(Color.FromArgb(145, 0, 0, 0)),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(12, 10, 12, 12),
                Margin = new Thickness(0, 0, 0, 14)
            };
            var stemStack = new StackPanel();
            stemStack.Children.Add(new TextBlock
            {
                Text = "SEPARATE SOUND BY VOCALS",
                FontFamily = WpfTheme.MonoFont,
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.TextMutedBrush,
                Margin = new Thickness(0, 0, 0, 8)
            });

            stemStack.Children.Add(BuildGlassGliderStemBar(false));

            string stemCaption = (StemMode)_settings.StemMode == StemMode.VocalsFocus
                ? "Active: Lead voice frequency focus"
                : ((StemMode)_settings.StemMode == StemMode.Instrumental
                    ? "Active: Vocals suppressed, bass preserved"
                    : "Active: Unmodified stereo studio mix");
            _cinemaStemCaption = new TextBlock
            {
                Text = stemCaption,
                FontSize = 11.5,
                Foreground = WpfTheme.TextSecondaryBrush,
                Margin = new Thickness(0, 8, 0, 0)
            };
            stemStack.Children.Add(_cinemaStemCaption);
            stemBox.Child = stemStack;
            ls.Children.Add(stemBox);

            // Manual Lyrics Search Box
            var lyrInputBoxFrame = new Border
            {
                Background = WpfTheme.InputSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var lyrInput = new TextBox
            {
                Height = 34,
                Padding = new Thickness(12, 7, 12, 6),
                Background = Brushes.Transparent,
                Foreground = WpfTheme.TextPrimaryBrush,
                CaretBrush = WpfTheme.TextPrimaryBrush,
                BorderThickness = new Thickness(0),
                Text = _currentTrack != null ? _currentTrack.Title : ""
            };
            lyrInputBoxFrame.Child = lyrInput;
            ls.Children.Add(lyrInputBoxFrame);

            var lyrFindBtn = CreateSecondaryPill("Search Custom Lyrics", (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(lyrInput.Text)) return;
                _isLoadingLyrics = true;
                RenderStage(false);
                LyricsService.SearchCustomLyricsAsync(lyrInput.Text, res =>
                {
                    Dispatcher.BeginInvoke((Action)(() =>
                    {
                        _isLoadingLyrics = false;
                        _currentLyrics = res;
                        if (_viewMode == ViewMode.Vocals) RenderStage(false);
                    }));
                });
            });
            lyrFindBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            ls.Children.Add(lyrFindBtn);

            cardLayers.Children.Add(ls);
            leftCard.Child = cardLayers;
            Grid.SetColumn(leftCard, 0);
            cinema.Children.Add(leftCard);

            // RIGHT KINETIC LYRICS THEATER
            var lyricsCard = new Border
            {
                Background = WpfTheme.CardSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(WpfTheme.IsLightTheme ? 1 : 0),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(30, 26, 30, 28)
            };
            var lStack = new StackPanel();
            lStack.Children.Add(new TextBlock
            {
                Text = (_currentLyrics != null && _currentLyrics.HasSynced)
                    ? "SYNCED VOCALS  \u2022  " + (_currentLyrics.Provider ?? "LYRICS") + "  \u2022  CLICK LINE TO SEEK"
                    : "SONG VOCALS" + (_currentLyrics != null && !string.IsNullOrWhiteSpace(_currentLyrics.Provider) ? "  \u2022  " + _currentLyrics.Provider : ""),
                FontFamily = WpfTheme.MonoFont,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.LinkAccentBrush,
                Margin = new Thickness(0, 0, 0, 14)
            });

            if (_isLoadingLyrics)
            {
                lStack.Children.Add(BuildSkeletonLoader(5));
            }
            else if (_currentLyrics != null && _currentLyrics.HasSynced)
            {
                for (int i = 0; i < _currentLyrics.Lines.Count; i++)
                {
                    var line = _currentLyrics.Lines[i];
                    var tr = new TranslateTransform(0, 0);
                    var sc = new ScaleTransform(1.0, 1.0);
                    var tg = new TransformGroup();
                    tg.Children.Add(sc);
                    tg.Children.Add(tr);
                    var tb = new TextBlock
                    {
                        FontFamily = WpfTheme.DisplayFont,
                        FontSize = 22,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = WpfTheme.TextMutedBrush,
                        Opacity = 0.28,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 8, 0, 8),
                        Cursor = Cursors.Hand,
                        RenderTransformOrigin = new Point(0.0, 0.5),
                        RenderTransform = tg
                    };
                    var wordRuns = new List<System.Windows.Documents.Run>();
                    if (line.Words != null && line.Words.Count > 0)
                    {
                        foreach (var word in line.Words)
                        {
                            var run = new System.Windows.Documents.Run(word.Text)
                            {
                                Foreground = WpfTheme.TextMutedBrush
                            };
                            tb.Inlines.Add(run);
                            wordRuns.Add(run);
                        }
                    }
                    else
                    {
                        tb.Text = line.Text;
                    }
                    double seekTarget = line.TimeSeconds + (_settings.LyricsOffsetMs / 1000.0);
                    tb.MouseLeftButtonUp += (s, e) => SeekAbsolute(Math.Max(0, seekTarget));
                    _lyricLineBlocks.Add(tb);
                    _lyricWordRuns.Add(wordRuns);
                    _lyricTransforms.Add(tr);
                    _lyricScales.Add(sc);
                    lStack.Children.Add(tb);
                }
            }
            else if (_currentLyrics != null && !string.IsNullOrWhiteSpace(_currentLyrics.PlainText))
            {
                lStack.Children.Add(new TextBlock
                {
                    Text = _currentLyrics.PlainText,
                    FontFamily = WpfTheme.DisplayFont,
                    FontSize = 18,
                    LineHeight = 30,
                    Foreground = WpfTheme.TextPrimaryBrush,
                    TextWrapping = TextWrapping.Wrap
                });
            }
            else
            {
                lStack.Children.Add(new TextBlock
                {
                    Text = "No lyrics found yet. Wicked Music checks local .lrc files, LRCLIB synced lyrics, then lyrics.ovh plain lyrics. You can also search LRCLIB manually.",
                    FontFamily = WpfTheme.DisplayFont,
                    FontSize = 16,
                    Foreground = WpfTheme.TextSecondaryBrush,
                    TextWrapping = TextWrapping.Wrap
                });
            }

            lyricsCard.Child = lStack;
            Grid.SetColumn(lyricsCard, 2);
            cinema.Children.Add(lyricsCard);

            _stageStack.Children.Add(cinema);
            UpdateSyncedLyricHighlight();
        }

        private void SwitchStemMode(StemMode mode)
        {
            if (_settings.StemMode == (int)mode && _audio.ActiveStemMode == mode) return;
            _settings.StemMode = (int)mode;
            SettingsStore.Save(_settings);

            SyncAllStemGliders((int)mode);

            string toastMsg = mode == StemMode.VocalsFocus
                ? "Vocal isolation active"
                : (mode == StemMode.Instrumental ? "Instrumental karaoke mode active" : "Original stereo mix restored");
            ShowToast(toastMsg);

            if (_currentTrack != null)
            {
                double pos = _audio.GetPositionSeconds();
                _playerSignalPath.Text = FormatSignalLabel();
                if (_miniLyricText != null) _miniLyricText.Text = FormatSignalLabel();
                _audio.LoadAndPlayAsync(_currentTrack, mode, pos);
                SyncPlayPauseVisuals(true);
                EnsureActiveTimers(true);
            }

            if (_cinemaCoverScale != null && CanAnimate)
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                _cinemaCoverScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.95, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                _cinemaCoverScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.95, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            }
        }

        private bool TryOpenSpotifyLink(string value)
        {
            Uri uri;
            if (!Uri.TryCreate((value ?? string.Empty).Trim(), UriKind.Absolute, out uri)
                || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                return false;

            string host = (uri.Host ?? string.Empty).TrimEnd('.').ToLowerInvariant();
            if (host != "open.spotify.com" && host != "spotify.com" && host != "www.spotify.com")
                return false;

            string[] segments = (uri.AbsolutePath ?? string.Empty)
                .Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            int typeIndex = 0;
            if (segments.Length > 0 && segments[0].StartsWith("intl-", StringComparison.OrdinalIgnoreCase))
                typeIndex = 1;

            if (segments.Length <= typeIndex + 1)
                return false;

            string itemType = segments[typeIndex].ToLowerInvariant();
            if (itemType != "track" && itemType != "album" && itemType != "playlist"
                && itemType != "artist" && itemType != "show" && itemType != "episode")
                return false;

            try
            {
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                ShowToast("Opening Spotify link in your browser");
            }
            catch
            {
                ShowToast("Could not open the Spotify link");
            }
            return true;
        }

        private void LaunchSearchQuery(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return;
            string clean = query.Trim();
            if (TryOpenSpotifyLink(clean)) return;
            _searchFilterTab = "all";
            _suppressSearchChange = true;
            _searchBox.Text = clean;
            _suppressSearchChange = false;
            _searchPlaceholder.Visibility = Visibility.Collapsed;
            _clearSearchBtn.Visibility = Visibility.Visible;
            if (_viewMode != ViewMode.Search) SwitchView(ViewMode.Search);
            _searchDebounceTimer.Stop();
            SettingsStore.AddSearchHistory(_settings, clean);
            TriggerOnlineSearch(clean, true);
        }

        private static string GetTrackSourceCategory(Track t)
        {
            if (t == null) return "audio";
            if (!t.IsOnline) return "local";
            if (!string.IsNullOrEmpty(t.Id) && t.Id.StartsWith("au_")) return "audius";
            if (string.Equals(t.Album, "YouTube Music", StringComparison.OrdinalIgnoreCase)) return "music";
            return "audio";
        }

        private List<Track> ApplySearchSort(List<Track> list)
        {
            if (list == null) return new List<Track>();
            switch (_searchSortMode)
            {
                case "popular": return list.OrderByDescending(t => t.PlayCount).ToList();
                case "short": return list.OrderBy(t => t.DurationSeconds > 0 ? t.DurationSeconds : int.MaxValue).ToList();
                case "long": return list.OrderByDescending(t => t.DurationSeconds).ToList();
                default: return list;
            }
        }

        private Border CreateSearchFilterPill(string key, string label, int count)
        {
            bool active = _searchFilterTab == key;
            var pill = new Border
            {
                Tag = "interactive",
                Background = active ? WpfTheme.AccentBrush : WpfTheme.SubtlePillBrush,
                BorderBrush = active ? WpfTheme.AccentBrush : WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(0, 0, 7, 6),
                Cursor = Cursors.Hand
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = active ? (Brush)WpfTheme.AccentForegroundBrush : WpfTheme.TextPrimaryBrush
            });
            if (count >= 0)
            {
                sp.Children.Add(new TextBlock
                {
                    Text = "  " + count,
                    FontFamily = WpfTheme.MonoFont,
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = active ? (Brush)WpfTheme.AccentForegroundBrush : WpfTheme.TextMutedBrush,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            pill.Child = sp;
            pill.MouseEnter += (s, e) => { if (!active) pill.Background = WpfTheme.SubtlePillHoverBrush; };
            pill.MouseLeave += (s, e) => { if (!active) pill.Background = WpfTheme.SubtlePillBrush; };
            pill.MouseLeftButtonUp += (s, e) => { _searchFilterTab = key; RenderStage(false); };
            return pill;
        }

        private Border CreateSearchSortPill(string key, string label)
        {
            bool active = _searchSortMode == key;
            var pill = new Border
            {
                Tag = "interactive",
                Background = active ? WpfTheme.DevTagBgBrush : Brushes.Transparent,
                BorderBrush = active ? WpfTheme.DevTagFgBrush : WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(5, 0, 0, 6),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = label,
                    FontFamily = WpfTheme.MonoFont,
                    FontSize = 10.5,
                    FontWeight = active ? FontWeights.Bold : FontWeights.SemiBold,
                    Foreground = active ? (Brush)WpfTheme.DevTagFgBrush : WpfTheme.TextSecondaryBrush
                }
            };
            pill.MouseLeftButtonUp += (s, e) => { _searchSortMode = key; RenderStage(false); };
            return pill;
        }

        private WrapPanel BuildQuickSearchSuggestions()
        {
            var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            string[] queries = { "Superhero Ryan Oakes", "The Weeknd Blinding Lights", "M83 Midnight City", "Synthwave", "Lo-Fi Beats", "Phonk", "Daft Punk", "Drake", "Hans Zimmer", "Chill Gaming" };
            foreach (string q in queries)
            {
                string query = q;
                var chip = CreateActionPill(query, false, (s, e) => LaunchSearchQuery(query));
                chip.Padding = new Thickness(14, 6, 14, 6);
                chip.FontSize = 12;
                chip.Margin = new Thickness(0, 0, 8, 8);
                wrap.Children.Add(chip);
            }
            return wrap;
        }

        private Grid BuildSearchMoodGrid()
        {
            var moods = new[]
            {
                Tuple.Create("Synthwave & Retro", "80s neon, outrun, analog", "Synthwave", Color.FromRgb(124, 92, 255)),
                Tuple.Create("Lo-Fi & Chill", "Study beats, warm vinyl", "Lo-Fi Beats", Color.FromRgb(46, 196, 182)),
                Tuple.Create("Phonk & Drift", "Heavy 808s, dark cowbell", "Phonk", Color.FromRgb(255, 82, 119)),
                Tuple.Create("Hip-Hop & Rap", "Trap, boom bap, flows", "Hip Hop Beats", Color.FromRgb(255, 159, 67)),
                Tuple.Create("Electronic & EDM", "House, future bass, club", "Electronic House", Color.FromRgb(0, 168, 255)),
                Tuple.Create("Indie & Alt", "Dream pop, guitars, chill", "Indie Alt", Color.FromRgb(88, 214, 141)),
                Tuple.Create("Ambient & Focus", "Deep space, cinematic calm", "Ambient Focus", Color.FromRgb(100, 149, 237)),
                Tuple.Create("Pop & Top Hits", "Chart toppers, vocal anthems", "Top Pop Hits", Color.FromRgb(236, 100, 165))
            };

            var grid = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            for (int c = 0; c < 4; c++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (c < 3) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            }
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            for (int i = 0; i < moods.Length; i++)
            {
                var m = moods[i];
                int col = (i % 4) * 2;
                int row = (i / 4) * 2;
                Color accent = m.Item4;

                var card = new Border
                {
                    Tag = "interactive",
                    Background = WpfTheme.CardSurfaceBrush,
                    BorderBrush = WpfTheme.HairlineBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(14, 12, 14, 12),
                    Cursor = Cursors.Hand,
                    Style = _cachedHoverCardStyle
                };
                var sp = new StackPanel();
                var topLine = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };
                topLine.Children.Add(new Ellipse
                {
                    Width = 8,
                    Height = 8,
                    Fill = new SolidColorBrush(accent),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0)
                });
                topLine.Children.Add(new TextBlock
                {
                    Text = m.Item1,
                    FontFamily = WpfTheme.DisplayFont,
                    FontSize = 13.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = WpfTheme.TextPrimaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                sp.Children.Add(topLine);
                sp.Children.Add(new TextBlock
                {
                    Text = m.Item2,
                    FontSize = 11.5,
                    Foreground = WpfTheme.TextSecondaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                card.Child = sp;
                string searchQ = m.Item3;
                card.MouseLeftButtonUp += (s, e) => LaunchSearchQuery(searchQ);
                Grid.SetColumn(card, col);
                Grid.SetRow(card, row);
                grid.Children.Add(card);
            }
            return grid;
        }

        private void BuildSearchStage()
        {
            string q = (_searchBox.Text ?? string.Empty).Trim();
            string qLower = q.ToLowerInvariant();

            if (string.IsNullOrEmpty(q))
            {
                var topRow = new Grid { Margin = new Thickness(0, 4, 0, 14) };
                topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var titleStack = new StackPanel();
                titleStack.Children.Add(new TextBlock
                {
                    Text = "Search & Explore",
                    FontFamily = WpfTheme.DisplayFont,
                    FontSize = 26,
                    FontWeight = FontWeights.Bold,
                    Foreground = WpfTheme.TextPrimaryBrush
                });
                titleStack.Children.Add(new TextBlock
                {
                    Text = "Search millions of full tracks, remixes, creators, and your offline library  \u2022  Ctrl+K to focus",
                    FontSize = 12.5,
                    Foreground = WpfTheme.TextSecondaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 3, 12, 0)
                });
                topRow.Children.Add(titleStack);
                var backBtn = CreateActionPill("\u2190 Back", false, (s, e) => ExitSearchToDiscover());
                backBtn.HorizontalAlignment = HorizontalAlignment.Right;
                backBtn.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(backBtn, 1);
                topRow.Children.Add(backBtn);
                _stageStack.Children.Add(topRow);

                if (_settings.SearchHistory != null && _settings.SearchHistory.Count > 0)
                {
                    var clrHistBtn = CreateSecondaryPill("Clear History", (s, e) =>
                    {
                        SettingsStore.ClearSearchHistory(_settings);
                        RenderStage(false);
                        ShowToast("Search history cleared");
                    });
                    clrHistBtn.Padding = new Thickness(12, 5, 12, 5);
                    clrHistBtn.FontSize = 11.5;
                    _stageStack.Children.Add(BuildSectionHeader("Recent Searches", clrHistBtn));

                    var histWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
                    foreach (string itemQ in _settings.SearchHistory.ToList())
                    {
                        string hq = itemQ;
                        var chip = new Border
                        {
                            Tag = "interactive",
                            Background = WpfTheme.SubtlePillBrush,
                            BorderBrush = WpfTheme.HairlineBrush,
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(15),
                            Padding = new Thickness(11, 6, 8, 6),
                            Margin = new Thickness(0, 0, 8, 8),
                            Cursor = Cursors.Hand
                        };
                        var rowSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                        var sIco = VesperIcons.Create(VesperIcons.Search, 11.5, WpfTheme.TextMutedBrush, false, 2.0);
                        sIco.Margin = new Thickness(0, 0, 7, 0);
                        rowSp.Children.Add(sIco);
                        var qTxt = new TextBlock
                        {
                            Text = hq,
                            FontFamily = WpfTheme.DisplayFont,
                            FontSize = 12.5,
                            FontWeight = FontWeights.Medium,
                            Foreground = WpfTheme.TextPrimaryBrush,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(0, 0, 8, 0)
                        };
                        var rmBtn = new Border
                        {
                            Width = 18,
                            Height = 18,
                            CornerRadius = new CornerRadius(9),
                            Background = Brushes.Transparent,
                            Cursor = Cursors.Hand,
                            ToolTip = "Remove from history",
                            Child = new TextBlock
                            {
                                Text = "\u2715",
                                FontSize = 9.5,
                                Foreground = WpfTheme.TextMutedBrush,
                                HorizontalAlignment = HorizontalAlignment.Center,
                                VerticalAlignment = VerticalAlignment.Center
                            }
                        };
                        rmBtn.MouseEnter += (s, e) => rmBtn.Background = WpfTheme.SubtlePillHoverBrush;
                        rmBtn.MouseLeave += (s, e) => rmBtn.Background = Brushes.Transparent;
                        rmBtn.MouseLeftButtonUp += (s, e) =>
                        {
                            SettingsStore.RemoveSearchHistory(_settings, hq);
                            RenderStage(false);
                            e.Handled = true;
                        };
                        rowSp.Children.Add(qTxt);
                        rowSp.Children.Add(rmBtn);
                        chip.Child = rowSp;
                        chip.MouseEnter += (s, e) => chip.Background = WpfTheme.SubtlePillHoverBrush;
                        chip.MouseLeave += (s, e) => chip.Background = WpfTheme.SubtlePillBrush;
                        chip.MouseLeftButtonUp += (s, e) => LaunchSearchQuery(hq);
                        histWrap.Children.Add(chip);
                    }
                    _stageStack.Children.Add(histWrap);
                }

                _stageStack.Children.Add(BuildSectionHeader("Browse by Mood & Genre", null));
                _stageStack.Children.Add(BuildSearchMoodGrid());

                _stageStack.Children.Add(BuildSectionHeader("Trending Queries", null));
                _stageStack.Children.Add(BuildQuickSearchSuggestions());

                if (_settings.FollowedCreators != null && _settings.FollowedCreators.Count > 0)
                {
                    _stageStack.Children.Add(BuildSectionHeader("Followed Creators", null));
                    var fcWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
                    foreach (string fc in _settings.FollowedCreators.Take(10))
                    {
                        string creatorName = fc;
                        var pill = CreateSecondaryPill(creatorName, (s, e) => OpenCreatorProfile(creatorName, null));
                        pill.Padding = new Thickness(12, 5, 12, 5);
                        pill.FontSize = 12;
                        pill.Margin = new Thickness(0, 0, 8, 8);
                        fcWrap.Children.Add(pill);
                    }
                    _stageStack.Children.Add(fcWrap);
                }
            }

            var localFiltered = SortTracks(string.IsNullOrEmpty(qLower)
                ? _library.Tracks
                : OnlineSearchService.FilterAndRankByQuery(_library.Tracks, q));

            if (_isSearchingOnline)
            {
                var loadHeader = new Grid { Margin = new Thickness(0, 4, 0, 12) };
                loadHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                loadHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                loadHeader.Children.Add(new TextBlock
                {
                    Text = string.Format("Searching music catalogs, Jamendo, live radio & Internet Archive for \"{0}\"...", q),
                    FontFamily = WpfTheme.DisplayFont,
                    FontSize = 16,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = WpfTheme.TextPrimaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                var cancelSearchBtn = CreateActionPill("\u2715 Exit Search", false, (s, e) => ExitSearchToDiscover());
                cancelSearchBtn.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(cancelSearchBtn, 1);
                loadHeader.Children.Add(cancelSearchBtn);
                _stageStack.Children.Add(loadHeader);
                _stageStack.Children.Add(BuildSkeletonLoader(6));
            }
            else if (!string.IsNullOrEmpty(q))
            {
                var onlineAll = _onlineResults ?? new List<Track>();
                int musicCount = onlineAll.Count(t => GetTrackSourceCategory(t) == "music");
                int audioCount = onlineAll.Count(t => GetTrackSourceCategory(t) == "audio");
                int audiusCount = onlineAll.Count(t => GetTrackSourceCategory(t) == "audius");
                int localCount = localFiltered.Count;
                int totalAll = onlineAll.Count + localCount;

                if ((_searchFilterTab == "music" && musicCount == 0)
                    || (_searchFilterTab == "audio" && audioCount == 0)
                    || (_searchFilterTab == "audius" && audiusCount == 0)
                    || (_searchFilterTab == "local" && localCount == 0))
                {
                    _searchFilterTab = "all";
                }

                // Header Row
                var headerRow = new Grid { Margin = new Thickness(0, 4, 0, 10) };
                headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var hText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
                hText.Children.Add(new TextBlock
                {
                    Text = _onlineError != null && onlineAll.Count == 0
                        ? "Search Error: " + _onlineError
                        : string.Format("Results for \"{0}\"", q),
                    FontFamily = WpfTheme.DisplayFont,
                    FontSize = 22,
                    FontWeight = FontWeights.Bold,
                    Foreground = WpfTheme.TextPrimaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                hText.Children.Add(new TextBlock
                {
                    Text = string.Format("{0} matching tracks (all sources unified)", totalAll),
                    FontSize = 11.5,
                    Foreground = WpfTheme.TextSecondaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 2, 0, 0)
                });
                headerRow.Children.Add(hText);

                var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(btns, 1);
                var exitBtn = CreateActionPill("\u2715 Exit", false, (s, e) => ExitSearchToDiscover());
                exitBtn.Padding = new Thickness(12, 7, 12, 7);
                exitBtn.Margin = new Thickness(0, 0, 8, 0);
                btns.Children.Add(exitBtn);

                var activePool = onlineAll.Concat(localFiltered)
                    .GroupBy(t => string.IsNullOrEmpty(t.Title) ? t.Id : (t.Title + "|" + t.Artist).ToLowerInvariant())
                    .Select(g => g.FirstOrDefault(x => x.IsDirectStream && !string.IsNullOrWhiteSpace(x.SourceUrl)) ?? g.FirstOrDefault(x => !string.IsNullOrEmpty(x.YouTubeId) || !string.IsNullOrEmpty(x.PreviewUrl) || !string.IsNullOrWhiteSpace(x.SourceUrl)) ?? g.First())
                    .ToList();
                var displayResults = ApplySearchSort(activePool);

                if (displayResults.Count > 0)
                {
                    var shufBtn = CreateActionPill("Shuffle All", false, (s, e) =>
                    {
                        _playQueue = new List<Track>(displayResults);
                        PlayTrackAt(_rng.Next(displayResults.Count));
                    });
                    shufBtn.Padding = new Thickness(14, 7, 14, 7);
                    shufBtn.Margin = new Thickness(0, 0, 8, 0);
                    btns.Children.Add(shufBtn);

                    var playAllBtn = CreateActionPill("Play All", true, (s, e) =>
                    {
                        _playQueue = new List<Track>(displayResults);
                        PlayTrackAt(0);
                    });
                    playAllBtn.Padding = new Thickness(16, 7, 16, 7);
                    btns.Children.Add(playAllBtn);
                }
                headerRow.Children.Add(btns);
                _stageStack.Children.Add(headerRow);

                // Sort Pills Bar (unified results — no separated source tabs)
                var filterBar = new Grid { Margin = new Thickness(0, 2, 0, 12) };
                var sortWrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
                sortWrap.Children.Add(CreateSearchSortPill("relevance", "Best Match"));
                sortWrap.Children.Add(CreateSearchSortPill("popular", "Most Played"));
                sortWrap.Children.Add(CreateSearchSortPill("short", "Shortest"));
                sortWrap.Children.Add(CreateSearchSortPill("long", "Longest"));
                filterBar.Children.Add(sortWrap);
                _stageStack.Children.Add(filterBar);

                // Top Result + Matching Creators Spotlight
                if (displayResults.Count > 0)
                {
                    var topTrack = displayResults[0];
                    var distinctCreators = displayResults
                        .Where(r => !string.IsNullOrWhiteSpace(r.Artist))
                        .GroupBy(r => r.Artist.Trim(), StringComparer.OrdinalIgnoreCase)
                        .Select(g => g.First())
                        .Take(4)
                        .ToList();

                    var spotGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
                    spotGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
                    spotGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
                    spotGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

                    // Left: Top Result Card
                    var topCard = new Border
                    {
                        Tag = "interactive",
                        Background = WpfTheme.CardSurfaceBrush,
                        BorderBrush = WpfTheme.HairlineBrush,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(16),
                        Padding = new Thickness(16),
                        Cursor = Cursors.Hand,
                        Style = _cachedHoverCardStyle
                    };
                    var tcGrid = new Grid();
                    tcGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    tcGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    var topArt = new Border { Width = 84, Height = 84, CornerRadius = new CornerRadius(12), ClipToBounds = true, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
                    var topImg = new Image { Stretch = Stretch.UniformToFill };
                    RenderOptions.SetBitmapScalingMode(topImg, BitmapScalingMode.HighQuality);
                    LoadTrackArtwork(topImg, topTrack);
                    topArt.Child = topImg;
                    tcGrid.Children.Add(topArt);

                    var topInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    var topBadgeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
                    topBadgeRow.Children.Add(new Border
                    {
                        Background = WpfTheme.DevTagBgBrush,
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(7, 2, 7, 2),
                        Margin = new Thickness(0, 0, 8, 0),
                        Child = new TextBlock { Text = "TOP RESULT", FontFamily = WpfTheme.MonoFont, FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = WpfTheme.DevTagFgBrush }
                    });
                    topBadgeRow.Children.Add(new TextBlock
                    {
                        Text = string.Format("{0}  \u2022  {1}", string.IsNullOrEmpty(topTrack.Album) ? "Stream" : topTrack.Album, topTrack.FormattedDuration),
                        FontSize = 11,
                        Foreground = WpfTheme.TextMutedBrush,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    topInfo.Children.Add(topBadgeRow);
                    topInfo.Children.Add(new TextBlock
                    {
                        Text = topTrack.Title,
                        FontFamily = WpfTheme.DisplayFont,
                        FontSize = 17,
                        FontWeight = FontWeights.Bold,
                        Foreground = WpfTheme.TextPrimaryBrush,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    var topArtistTb = new TextBlock
                    {
                        Tag = "interactive",
                        Text = topTrack.Artist,
                        FontSize = 12.5,
                        Foreground = WpfTheme.LinkAccentBrush,
                        FontWeight = FontWeights.SemiBold,
                        Cursor = Cursors.Hand,
                        Margin = new Thickness(0, 2, 0, 8)
                    };
                    topArtistTb.MouseLeftButtonUp += (s, e) => { OpenCreatorProfile(topTrack.Artist, topTrack.ArtworkUrl); e.Handled = true; };
                    topInfo.Children.Add(topArtistTb);

                    var topCta = new StackPanel { Orientation = Orientation.Horizontal };
                    var playTopBtn = CreateActionPill("Play Now", true, (s, e) => { _playQueue = new List<Track>(displayResults); PlayTrackAt(0); });
                    playTopBtn.Padding = new Thickness(14, 5, 14, 5);
                    playTopBtn.FontSize = 11.5;
                    playTopBtn.Margin = new Thickness(0, 0, 8, 0);
                    topCta.Children.Add(playTopBtn);
                    topCta.Children.Add(CreateFlipQueueButton(topTrack));
                    topInfo.Children.Add(topCta);

                    Grid.SetColumn(topInfo, 1);
                    tcGrid.Children.Add(topInfo);
                    topCard.Child = tcGrid;
                    topCard.MouseLeftButtonUp += (s, e) =>
                    {
                        if (FindInteractiveAncestor(e.OriginalSource as DependencyObject) == topCard)
                        {
                            _playQueue = new List<Track>(displayResults);
                            PlayTrackAt(0);
                        }
                    };
                    spotGrid.Children.Add(topCard);

                    // Right: Matching Creators Card
                    var creatorsCard = new Border
                    {
                        Background = WpfTheme.CardSurfaceBrush,
                        BorderBrush = WpfTheme.HairlineBrush,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(16),
                        Padding = new Thickness(14)
                    };
                    var crStack = new StackPanel();
                    crStack.Children.Add(new TextBlock
                    {
                        Text = "MATCHING CREATORS",
                        FontFamily = WpfTheme.MonoFont,
                        FontSize = 9.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = WpfTheme.TextMutedBrush,
                        Margin = new Thickness(0, 0, 0, 8)
                    });
                    foreach (var cr in distinctCreators)
                    {
                        string crName = cr.Artist;
                        string crArt = cr.ArtworkUrl;
                        var crRow = new Border
                        {
                            Tag = "interactive",
                            Background = WpfTheme.SubtlePillBrush,
                            CornerRadius = new CornerRadius(10),
                            Padding = new Thickness(10, 6, 10, 6),
                            Margin = new Thickness(0, 0, 0, 6),
                            Cursor = Cursors.Hand
                        };
                        var crG = new Grid();
                        crG.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        crG.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        crG.Children.Add(new TextBlock
                        {
                            Text = crName,
                            FontFamily = WpfTheme.DisplayFont,
                            FontSize = 12.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = WpfTheme.TextPrimaryBrush,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            VerticalAlignment = VerticalAlignment.Center
                        });
                        var viewLbl = new TextBlock
                        {
                            Text = "Profile \u203A",
                            FontSize = 11,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = WpfTheme.LinkAccentBrush,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        Grid.SetColumn(viewLbl, 1);
                        crG.Children.Add(viewLbl);
                        crRow.Child = crG;
                        crRow.MouseEnter += (s, e) => crRow.Background = WpfTheme.SubtlePillHoverBrush;
                        crRow.MouseLeave += (s, e) => crRow.Background = WpfTheme.SubtlePillBrush;
                        crRow.MouseLeftButtonUp += (s, e) => OpenCreatorProfile(crName, crArt);
                        crStack.Children.Add(crRow);
                    }
                    creatorsCard.Child = crStack;
                    Grid.SetColumn(creatorsCard, 2);
                    spotGrid.Children.Add(creatorsCard);

                    _stageStack.Children.Add(spotGrid);
                }

                // Related Query Pivots
                var relatedWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
                relatedWrap.Children.Add(new TextBlock
                {
                    Text = "Try also:",
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = WpfTheme.TextMutedBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 6)
                });
                foreach (string suffix in new[] { "remix", "slowed reverb", "instrumental", "live" })
                {
                    if (qLower.Contains(suffix)) continue;
                    string pivotQ = q + " " + suffix;
                    var pChip = new Border
                    {
                        Tag = "interactive",
                        Background = Brushes.Transparent,
                        BorderBrush = WpfTheme.HairlineBrush,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(12),
                        Padding = new Thickness(10, 3, 10, 3),
                        Margin = new Thickness(0, 0, 6, 6),
                        Cursor = Cursors.Hand,
                        Child = new TextBlock { Text = pivotQ, FontSize = 11.5, Foreground = WpfTheme.TextSecondaryBrush }
                    };
                    pChip.MouseEnter += (s, e) => pChip.Background = WpfTheme.SubtlePillBrush;
                    pChip.MouseLeave += (s, e) => pChip.Background = Brushes.Transparent;
                    pChip.MouseLeftButtonUp += (s, e) => LaunchSearchQuery(pivotQ);
                    relatedWrap.Children.Add(pChip);
                }
                _stageStack.Children.Add(relatedWrap);

                if (displayResults.Count > 0)
                {
                    _stageStack.Children.Add(BuildBorderlessTrackList(displayResults));
                }
                else
                {
                    var emptyBox = new StackPanel();
                    emptyBox.Children.Add(BuildEmptyHint(_onlineError != null
                        ? "Search encountered a network error (" + _onlineError + "). Click Retry or check your connection."
                        : "No matching sounds found in this filter. Try switching to 'All' or using a broader keyword."));
                    var retryBtn = CreateActionPill("Retry Search", true, (s, e) => TriggerOnlineSearch(q, false));
                    retryBtn.HorizontalAlignment = HorizontalAlignment.Left;
                    retryBtn.Margin = new Thickness(0, 10, 0, 0);
                    emptyBox.Children.Add(retryBtn);
                    _stageStack.Children.Add(emptyBox);
                }
                return;
            }

            if (localFiltered.Count > 0)
            {
                _stageStack.Children.Add(BuildSectionHeader("Saved & Local Library", null));
                _stageStack.Children.Add(BuildBorderlessTrackList(localFiltered));
            }
        }

        private void OpenCreatorProfile(string artistName, string artworkHint)
        {
            string clean = string.IsNullOrWhiteSpace(artistName) ? "Creator" : artistName.Trim();
            int featIdx = clean.IndexOf(" feat.", StringComparison.OrdinalIgnoreCase);
            if (featIdx > 1) clean = clean.Substring(0, featIdx).Trim();
            int ftIdx = clean.IndexOf(" ft.", StringComparison.OrdinalIgnoreCase);
            if (ftIdx > 1) clean = clean.Substring(0, ftIdx).Trim();

            _activeCreatorName = clean;
            _isLoadingCreator = true;
            int seq = ++_creatorSeq;

            var localMatches = (_feedTracks ?? new List<Track>())
                .Concat(_onlineResults ?? new List<Track>())
                .Concat(_library.Tracks ?? new List<Track>())
                .Where(t => !string.IsNullOrWhiteSpace(t.Artist) &&
                            t.Artist.IndexOf(clean, StringComparison.OrdinalIgnoreCase) >= 0)
                .GroupBy(t => t.Id)
                .Select(g => g.First())
                .ToList();

            _activeCreatorProfile = new CreatorProfile
            {
                Name = clean,
                Handle = "@" + clean.ToLowerInvariant().Replace(" ", ""),
                Platform = "Audius + YouTube Music",
                Bio = "Streaming verified creator catalog & releases...",
                AvatarUrl = !string.IsNullOrEmpty(artworkHint) ? artworkHint : (localMatches.Count > 0 ? localMatches[0].ArtworkUrl : string.Empty),
                FollowerCount = 0,
                Tracks = localMatches
            };

            SwitchView(ViewMode.Creator);

            OnlineSearchService.SearchCreatorAsync(clean, profile =>
            {
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    if (seq != _creatorSeq) return;
                    _isLoadingCreator = false;
                    if (profile != null)
                    {
                        var merged = new List<Track>(profile.Tracks ?? new List<Track>());
                        var seen = new HashSet<string>(merged.Select(t => (t.Title + "|" + t.Artist).ToLowerInvariant()));
                        foreach (var lt in localMatches)
                        {
                            string key = (lt.Title + "|" + lt.Artist).ToLowerInvariant();
                            if (!seen.Contains(key)) { seen.Add(key); merged.Add(lt); }
                        }
                        profile.Tracks = merged;
                        if (string.IsNullOrEmpty(profile.AvatarUrl) && !string.IsNullOrEmpty(artworkHint))
                            profile.AvatarUrl = artworkHint;
                        _activeCreatorProfile = profile;
                    }
                    RenderStage(true);
                    CompactMemory(24);
                }));
            });
        }

        private void BuildCreatorStage()
        {
            var profile = _activeCreatorProfile ?? new CreatorProfile
            {
                Name = string.IsNullOrEmpty(_activeCreatorName) ? "Creator" : _activeCreatorName,
                Handle = "@creator",
                Platform = "Vesper",
                Bio = "Creator catalog"
            };
            var tracks = SortTracks(profile.Tracks ?? new List<Track>());
            bool isFollowed = _settings.FollowedCreators != null &&
                              _settings.FollowedCreators.Any(c => string.Equals(c, profile.Name, StringComparison.OrdinalIgnoreCase));

            var hero = new Border
            {
                Background = WpfTheme.CardSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(WpfTheme.IsLightTheme ? 1 : 0),
                CornerRadius = new CornerRadius(18),
                ClipToBounds = true,
                Margin = new Thickness(0, 4, 0, 14)
            };
            var layers = new Grid();

            if (!string.IsNullOrEmpty(profile.AvatarUrl))
            {
                var wash = new Image
                {
                    Stretch = Stretch.UniformToFill,
                    Opacity = WpfTheme.IsLightTheme ? 0.08 : 0.16,
                    IsHitTestVisible = false
                };
                RenderOptions.SetBitmapScalingMode(wash, BitmapScalingMode.HighQuality);
                var cachedWash = OnlineSearchService.GetCachedHdArtwork(profile.AvatarUrl) ?? OnlineSearchService.GetCachedArtwork(profile.AvatarUrl);
                if (cachedWash != null) wash.Source = cachedWash;
                else OnlineSearchService.LoadHdArtworkForTarget(profile.AvatarUrl, bmp => Dispatcher.BeginInvoke((Action)(() => wash.Source = bmp)));
                layers.Children.Add(wash);
            }

            var content = new Grid { Margin = new Thickness(24) };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            string initial = string.IsNullOrEmpty(profile.Name) ? "C" : profile.Name.Substring(0, 1).ToUpperInvariant();
            var avatarHost = new Border
            {
                Width = 88,
                Height = 88,
                CornerRadius = new CornerRadius(44),
                BorderBrush = WpfTheme.GlowHaloBrush,
                BorderThickness = new Thickness(2),
                Background = WpfTheme.AccentBrush,
                Margin = new Thickness(0, 0, 20, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true
            };
            var avatarGrid = new Grid();
            avatarGrid.Children.Add(new TextBlock
            {
                Text = initial,
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 32,
                FontWeight = FontWeights.Bold,
                Foreground = WpfTheme.AccentForegroundBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            var avatarImg = new Image { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(avatarImg, BitmapScalingMode.HighQuality);
            if (!string.IsNullOrEmpty(profile.AvatarUrl))
            {
                var cached = OnlineSearchService.GetCachedHdArtwork(profile.AvatarUrl) ?? OnlineSearchService.GetCachedArtwork(profile.AvatarUrl);
                if (cached != null) avatarImg.Source = cached;
                else OnlineSearchService.LoadHdArtworkForTarget(profile.AvatarUrl, bmp => Dispatcher.BeginInvoke((Action)(() => SetImageWithFade(avatarImg, bmp))));
            }
            avatarGrid.Children.Add(avatarImg);
            avatarHost.Child = avatarGrid;
            content.Children.Add(avatarHost);

            var meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var badgeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            badgeRow.Children.Add(new Border
            {
                Background = WpfTheme.DevTagBgBrush,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 8, 0),
                Child = new TextBlock
                {
                    Text = profile.IsVerified ? "VERIFIED CREATOR" : "CREATOR ACCOUNT",
                    FontFamily = WpfTheme.MonoFont,
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = WpfTheme.DevTagFgBrush
                }
            });
            badgeRow.Children.Add(new TextBlock
            {
                Text = profile.Platform ?? "Audius + YouTube Music",
                FontFamily = WpfTheme.MonoFont,
                FontSize = 10,
                Foreground = WpfTheme.TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            meta.Children.Add(badgeRow);

            meta.Children.Add(new TextBlock
            {
                Text = profile.Name,
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 26,
                FontWeight = FontWeights.Bold,
                Foreground = WpfTheme.TextPrimaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            string followerStr = profile.FollowerCount > 0 ? string.Format("{0:N0} followers  \u2022  ", profile.FollowerCount) : string.Empty;
            meta.Children.Add(new TextBlock
            {
                Text = string.Format("{0}  \u2022  {1}{2} matching tracks", profile.Handle, followerStr, tracks.Count),
                FontFamily = WpfTheme.MonoFont,
                FontSize = 11.5,
                Foreground = WpfTheme.LinkAccentBrush,
                Margin = new Thickness(0, 2, 0, 6)
            });

            if (!string.IsNullOrWhiteSpace(profile.Bio))
            {
                meta.Children.Add(new TextBlock
                {
                    Text = profile.Bio.Trim(),
                    FontSize = 12.5,
                    Foreground = WpfTheme.TextSecondaryBrush,
                    TextWrapping = TextWrapping.Wrap,
                    MaxHeight = 40,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            Grid.SetColumn(meta, 1);
            content.Children.Add(meta);

            var actionCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            var row1 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 8) };
            if (tracks.Count > 0)
            {
                var playAllBtn = CreateActionPill("Play Catalog", true, (s, e) => { _playQueue = new List<Track>(tracks); PlayTrackAt(0); });
                playAllBtn.Margin = new Thickness(0, 0, 8, 0);
                row1.Children.Add(playAllBtn);
            }
            var followBtn = CreateActionPill(isFollowed ? "Following \u2713" : "Follow", !isFollowed, (s, e) =>
            {
                if (_settings.FollowedCreators == null) _settings.FollowedCreators = new List<string>();
                int idx = _settings.FollowedCreators.FindIndex(c => string.Equals(c, profile.Name, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0)
                {
                    _settings.FollowedCreators.RemoveAt(idx);
                    ShowToast("Unfollowed " + profile.Name);
                }
                else
                {
                    _settings.FollowedCreators.Add(profile.Name);
                    ShowToast("Following " + profile.Name);
                }
                SettingsStore.Save(_settings);
                RenderStage(false);
            });
            row1.Children.Add(followBtn);
            actionCol.Children.Add(row1);

            var row2 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var findBtn = CreateSecondaryPill("Search More", (s, e) =>
            {
                _suppressSearchChange = true;
                _searchBox.Text = profile.Name;
                _suppressSearchChange = false;
                SwitchView(ViewMode.Search);
                _searchDebounceTimer.Stop();
                SettingsStore.AddSearchHistory(_settings, profile.Name);
                TriggerOnlineSearch(profile.Name, true);
            });
            findBtn.Margin = new Thickness(0, 0, 8, 0);
            row2.Children.Add(findBtn);
            row2.Children.Add(CreateSecondaryPill("\u2190 Discover", (s, e) => SwitchView(ViewMode.Discover)));
            actionCol.Children.Add(row2);

            Grid.SetColumn(actionCol, 2);
            content.Children.Add(actionCol);

            layers.Children.Add(content);
            hero.Child = layers;
            _stageStack.Children.Add(hero);

            if (_isLoadingCreator && tracks.Count == 0)
            {
                _stageStack.Children.Add(BuildSectionHeader("Loading Creator Sounds...", null));
                _stageStack.Children.Add(BuildSkeletonLoader(4));
            }
            else if (tracks.Count > 0)
            {
                _stageStack.Children.Add(BuildSectionHeader("Creator Sounds & Releases", BuildSortBar()));
                var listEl = BuildBorderlessTrackList(tracks);
                _stageStack.Children.Add(listEl);
                if (CanAnimate) AnimateElementEntrance(listEl, 14, 240, 50);
            }
            else
            {
                _stageStack.Children.Add(BuildEmptyHint("No public full-length tracks found for this creator name yet."));
            }

            if (CanAnimate) AnimateElementEntrance(hero, 16, 260, 0);
        }

        private void BuildQueueStage()
        {
            var topRow = new Grid { Margin = new Thickness(0, 4, 0, 14) };
            topRow.Children.Add(new TextBlock
            {
                Text = string.Format("Up Next & Queue ({0})  \u2022  Drag rows to reorder", _playQueue.Count),
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                Foreground = WpfTheme.TextPrimaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            });

            if (_playQueue.Count > 1)
            {
                var clearBtn = CreateActionPill("Clear Upcoming", false, (s, e) =>
                {
                    if (_currentTrack != null) { _playQueue = new List<Track> { _currentTrack }; _queueIndex = 0; }
                    else { _playQueue.Clear(); _queueIndex = -1; }
                    RenderStage(false);
                    ShowToast("Cleared upcoming queue");
                });
                clearBtn.HorizontalAlignment = HorizontalAlignment.Right;
                topRow.Children.Add(clearBtn);
            }
            _stageStack.Children.Add(topRow);

            if (_playQueue.Count == 0)
            {
                _stageStack.Children.Add(BuildEmptyHint("Queue is empty. Play or drag songs to build your session."));
                return;
            }

            var stack = new StackPanel();
            int limit = Math.Min(_playQueue.Count, _displayLimit + 10);
            for (int i = 0; i < limit; i++)
            {
                var track = _playQueue[i];
                int idx = i;
                bool isCurrent = i == _queueIndex;
                var row = new Border
                {
                    Tag = "interactive",
                    AllowDrop = true,
                    Height = 52,
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(10, 0, 12, 0),
                    Margin = new Thickness(0, 1, 0, 1),
                    Cursor = Cursors.Hand,
                    Background = isCurrent ? WpfTheme.RowActiveBrush : Brushes.Transparent
                };

                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var idxTxt = new TextBlock
                {
                    Text = isCurrent ? "\u25B6" : (i + 1).ToString("D2"),
                    FontFamily = WpfTheme.MonoFont,
                    FontSize = 11.5,
                    Foreground = isCurrent ? (Brush)WpfTheme.AccentBrush : WpfTheme.TextMutedBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                Grid.SetColumn(idxTxt, 0);
                g.Children.Add(idxTxt);

                var titleCell = new Grid { Margin = new Thickness(4, 0, 12, 0) };
                titleCell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                titleCell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var thumbFrame = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(9), ClipToBounds = true, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
                var thumbImg = new Image { Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(thumbImg, BitmapScalingMode.HighQuality);
                LoadTrackArtwork(thumbImg, track);
                thumbFrame.Child = thumbImg;
                Grid.SetColumn(thumbFrame, 0);
                titleCell.Children.Add(thumbFrame);

                var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                titleStack.Children.Add(new TextBlock { Text = track.Title, FontFamily = WpfTheme.DisplayFont, FontSize = 13.5, FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal, Foreground = WpfTheme.TextPrimaryBrush, TextTrimming = TextTrimming.CharacterEllipsis });
                titleStack.Children.Add(new TextBlock { Text = isCurrent ? track.Artist + "  \u2022  PLAYING NOW" : track.Artist, FontSize = 11.5, Foreground = isCurrent ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.TextSecondaryBrush, TextTrimming = TextTrimming.CharacterEllipsis });
                Grid.SetColumn(titleStack, 1);
                titleCell.Children.Add(titleStack);
                Grid.SetColumn(titleCell, 1);
                g.Children.Add(titleCell);

                var ctrlPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                ctrlPanel.Children.Add(new TextBlock { Text = track.FormattedDuration, FontFamily = WpfTheme.MonoFont, FontSize = 11.5, Foreground = WpfTheme.TextSecondaryBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });

                if (idx > 0) ctrlPanel.Children.Add(WrapVectorButton(VesperIcons.Create(VesperIcons.ChevronUp, 12, WpfTheme.TextSecondaryBrush, false, 2.0), 26, "Move Up", () => MoveQueueItem(idx, idx - 1)));
                if (idx < _playQueue.Count - 1) ctrlPanel.Children.Add(WrapVectorButton(VesperIcons.Create(VesperIcons.ChevronDown, 12, WpfTheme.TextSecondaryBrush, false, 2.0), 26, "Move Down", () => MoveQueueItem(idx, idx + 1)));
                ctrlPanel.Children.Add(WrapVectorButton(VesperIcons.Create(VesperIcons.Close, 11, WpfTheme.TextMutedBrush, false, 2.0), 26, "Remove", () => RemoveQueueItemAt(idx)));

                Grid.SetColumn(ctrlPanel, 2);
                g.Children.Add(ctrlPanel);

                // Mouse drag-and-drop reorder within Queue
                row.PreviewMouseLeftButtonDown += (s, e) => { _rowDragOrigin = e.GetPosition(this); };
                row.PreviewMouseLeftButtonUp += (s, e) => { _rowDragOrigin = null; };
                row.PreviewMouseMove += (s, e) =>
                {
                    if (_rowDragOrigin.HasValue && e.LeftButton == MouseButtonState.Pressed)
                    {
                        Point cur = e.GetPosition(this);
                        if (Math.Abs(cur.X - _rowDragOrigin.Value.X) > 7 || Math.Abs(cur.Y - _rowDragOrigin.Value.Y) > 7)
                        {
                            _rowDragOrigin = null;
                            var data = new DataObject();
                            data.SetData("VesperQueueIndex", idx);
                            data.SetData("VesperTrack", track);
                            DragDrop.DoDragDrop(row, data, DragDropEffects.Move | DragDropEffects.Copy);
                        }
                    }
                };
                row.DragEnter += (s, e) =>
                {
                    if (e.Data.GetDataPresent("VesperQueueIndex"))
                    {
                        row.Background = WpfTheme.DropTargetBrush;
                        e.Effects = DragDropEffects.Move;
                        e.Handled = true;
                    }
                };
                row.DragLeave += (s, e) => { row.Background = isCurrent ? WpfTheme.RowActiveBrush : Brushes.Transparent; };
                row.Drop += (s, e) =>
                {
                    row.Background = isCurrent ? WpfTheme.RowActiveBrush : Brushes.Transparent;
                    if (e.Data.GetDataPresent("VesperQueueIndex"))
                    {
                        int fromIdx = (int)e.Data.GetData("VesperQueueIndex");
                        if (fromIdx != idx) MoveQueueItem(fromIdx, idx);
                        e.Handled = true;
                    }
                };

                row.MouseEnter += (s, e) => { if (!isCurrent) row.Background = WpfTheme.RowHoverBrush; };
                row.MouseLeave += (s, e) => { row.Background = isCurrent ? WpfTheme.RowActiveBrush : Brushes.Transparent; };
                row.MouseLeftButtonUp += (s, e) => { if (FindInteractiveAncestor(e.OriginalSource as DependencyObject) == row) PlayTrackAt(idx); };
                row.MouseRightButtonUp += (s, e) => { ShowTrackContextMenu(row, track, _playQueue, idx); e.Handled = true; };

                row.Child = g;
                stack.Children.Add(row);
            }
            _stageStack.Children.Add(stack);
        }

        private void BuildPlaylistDetailStage()
        {
            var plTracks = SortTracks(GetPlaylistTracks(_activePlaylist));
            var banner = new Border
            {
                Background = WpfTheme.CardSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(WpfTheme.IsLightTheme ? 1 : 0),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(20),
                Margin = new Thickness(0, 4, 0, 16)
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var coverFrame = new Border { Width = 112, Height = 112, CornerRadius = new CornerRadius(14), ClipToBounds = true, Margin = new Thickness(0, 0, 18, 0) };
            coverFrame.Child = new Image { Source = WpfArtGenerator.GetCleanSlateCover(_activePlaylist.Id == "liked"), Stretch = Stretch.UniformToFill };
            var coverHost = WrapCoverWithAppleShadow(coverFrame, 14);
            Grid.SetColumn(coverHost, 0);
            g.Children.Add(coverHost);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = _activePlaylist.Name, FontFamily = WpfTheme.DisplayFont, FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = WpfTheme.TextPrimaryBrush });
            info.Children.Add(new TextBlock { Text = string.Format("{0}  \u2022  {1} tracks", _activePlaylist.Description, plTracks.Count), FontSize = 13, Foreground = WpfTheme.TextSecondaryBrush, Margin = new Thickness(0, 4, 0, 12) });

            var btnRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            var btnPlayFull = CreateActionPill("Play Mix", true, (s, e) => PlayPlaylistWithStem(_activePlaylist, StemMode.Original, false));
            btnPlayFull.Margin = new Thickness(0, 0, 8, 6);
            btnRow.Children.Add(btnPlayFull);

            var btnPlayVoc = CreateActionPill("Play Vocals Separated", false, (s, e) => PlayPlaylistWithStem(_activePlaylist, StemMode.VocalsFocus, false));
            btnPlayVoc.Margin = new Thickness(0, 0, 8, 6);
            btnRow.Children.Add(btnPlayVoc);

            var btnPlayInst = CreateSecondaryPill("Play Instrumental", (s, e) => PlayPlaylistWithStem(_activePlaylist, StemMode.Instrumental, false));
            btnPlayInst.Margin = new Thickness(0, 0, 8, 6);
            btnRow.Children.Add(btnPlayInst);

            var btnFav = CreateSecondaryPill(_activePlaylist.IsFavorite ? "\u2605 Favorited Mix" : "\u2606 Favorite Mix", (s, e) => TogglePlaylistFavorite(_activePlaylist));
            btnFav.Margin = new Thickness(0, 0, 8, 6);
            btnRow.Children.Add(btnFav);

            if (_currentTrack != null && !_activePlaylist.IsSystem)
            {
                var btnAddCur = CreateSecondaryPill("+ Add Current Song", (s, e) => AddTrackToPlaylist(_currentTrack, _activePlaylist));
                btnAddCur.Margin = new Thickness(0, 0, 8, 6);
                btnRow.Children.Add(btnAddCur);
            }

            if (!_activePlaylist.IsSystem)
            {
                var btnRename = CreateSecondaryPill("Rename", (s, e) => RenamePlaylistInteractive(_activePlaylist));
                btnRename.Margin = new Thickness(0, 0, 8, 6);
                btnRow.Children.Add(btnRename);

                var btnDelete = CreateActionPill("Delete", false, (s, e) => DeletePlaylistInteractive(_activePlaylist));
                btnDelete.Margin = new Thickness(0, 0, 8, 6);
                btnRow.Children.Add(btnDelete);
            }
            info.Children.Add(btnRow);
            Grid.SetColumn(info, 1);
            g.Children.Add(info);

            banner.Child = g;
            _stageStack.Children.Add(banner);

            if (plTracks.Count > 0) _stageStack.Children.Add(BuildBorderlessTrackList(plTracks));
            else _stageStack.Children.Add(BuildEmptyHint("No tracks here yet. Drag any track row onto this mix in the sidebar or right-click a track to add it."));
        }

        private void BuildProfileStage()
        {
            string display = string.IsNullOrWhiteSpace(_settings.ProfileName) ? "Listener" : _settings.ProfileName.Trim();
            string initial = display.Substring(0, 1).ToUpperInvariant();

            var heroCard = new Border
            {
                Background = WpfTheme.CardSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(WpfTheme.IsLightTheme ? 1 : 0),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(24),
                Margin = new Thickness(0, 4, 0, 14)
            };

            var hg = new Grid();
            hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var bigAvatar = new Border
            {
                Width = 90,
                Height = 90,
                CornerRadius = new CornerRadius(45),
                Background = WpfTheme.AccentBrush,
                BorderBrush = WpfTheme.GlowHaloBrush,
                BorderThickness = new Thickness(2),
                Margin = new Thickness(0, 0, 22, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true
            };
            var bigAvatarLayers = new Grid();
            bigAvatarLayers.Children.Add(new TextBlock
            {
                Text = initial,
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 33,
                FontWeight = FontWeights.Bold,
                Foreground = WpfTheme.AccentForegroundBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            var loadedAvatar = WpfArtGenerator.LoadProfileAvatar(_settings.ProfilePhotoPath, 180);
            if (loadedAvatar != null)
            {
                var avImg = new Image { Source = loadedAvatar, Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(avImg, BitmapScalingMode.HighQuality);
                bigAvatarLayers.Children.Add(avImg);
            }
            bigAvatar.Child = bigAvatarLayers;
            hg.Children.Add(bigAvatar);

            string activeTag = string.IsNullOrWhiteSpace(_settings.AccountTag) ? "DEV" : _settings.AccountTag.Trim().ToUpperInvariant();
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var tagLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            tagLine.Children.Add(new Border
            {
                Background = WpfTheme.DevTagBgBrush,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 2.5, 8, 2.5),
                Margin = new Thickness(0, 0, 10, 0),
                Child = new TextBlock
                {
                    Text = activeTag,
                    FontFamily = WpfTheme.MonoFont,
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = WpfTheme.DevTagFgBrush
                }
            });
            tagLine.Children.Add(new TextBlock
            {
                Text = "STUDIO ACCOUNT  \u2022  " + WpfTheme.ActiveThemeName.ToUpperInvariant(),
                FontFamily = WpfTheme.MonoFont,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.LinkAccentBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            info.Children.Add(tagLine);
            info.Children.Add(new TextBlock { Text = display, FontFamily = WpfTheme.DisplayFont, FontSize = 26, FontWeight = FontWeights.Bold, Foreground = WpfTheme.TextPrimaryBrush, Margin = new Thickness(0, 2, 0, 3) });
            info.Children.Add(new TextBlock { Text = _settings.ProfileBio, FontSize = 13.5, Foreground = WpfTheme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap });

            var photoBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            var uploadBtn = CreateSecondaryPill("Upload Photo", (s, e) =>
            {
                var ofd = new OpenFileDialog
                {
                    Title = "Choose Profile Avatar Photo",
                    Filter = "Image Files (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp"
                };
                if (ofd.ShowDialog(this) == true && File.Exists(ofd.FileName))
                {
                    _settings.ProfilePhotoPath = SettingsStore.CopyProfileAvatarToAppData(ofd.FileName);
                    SettingsStore.Save(_settings);
                    RefreshProfileBadge();
                    RenderStage(false);
                    ShowToast("Profile photo saved to Wicked Music");
                }
            });
            uploadBtn.Padding = new Thickness(14, 6, 14, 6);
            uploadBtn.FontSize = 12;
            photoBtns.Children.Add(uploadBtn);
            var creatorStudioBtn = CreateActionPill("Open Creator Studio", true, (s, e) =>
            {
                var studio = new CreatorStudioWindow { Owner = this };
                studio.ShowDialog();
            });
            creatorStudioBtn.Margin = new Thickness(8, 0, 0, 0);
            photoBtns.Children.Add(creatorStudioBtn);
            if (!string.IsNullOrEmpty(_settings.ProfilePhotoPath))
            {
                var resetBtn = CreateSecondaryPill("Reset Photo", (s, e) =>
                {
                    _settings.ProfilePhotoPath = string.Empty;
                    SettingsStore.Save(_settings);
                    RefreshProfileBadge();
                    RenderStage(false);
                    ShowToast("Profile avatar reset");
                });
                resetBtn.Padding = new Thickness(14, 6, 14, 6);
                resetBtn.FontSize = 12;
                resetBtn.Margin = new Thickness(8, 0, 0, 0);
                photoBtns.Children.Add(resetBtn);
            }
            info.Children.Add(photoBtns);
            Grid.SetColumn(info, 1);
            hg.Children.Add(info);

            heroCard.Child = hg;
            _stageStack.Children.Add(heroCard);

            // Dedicated Profile Editor Card
            var editCard = CreateSettingsCard("Edit Profile & Studio Identity");
            var editCardStack = (StackPanel)editCard.Child;

            var formGrid = new Grid { Margin = new Thickness(0, 2, 0, 14) };
            formGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            formGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            formGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            var leftForm = new StackPanel();
            leftForm.Children.Add(new TextBlock { Text = "DISPLAY NAME", FontFamily = WpfTheme.MonoFont, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = WpfTheme.TextMutedBrush, Margin = new Thickness(2, 0, 0, 5) });
            var nameFrame = new Border { Background = WpfTheme.InputSurfaceBrush, BorderBrush = WpfTheme.HairlineBrush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 0, 12) };
            var nameBox = new TextBox
            {
                Text = display,
                FontSize = 13.5,
                Padding = new Thickness(12, 8, 12, 8),
                Background = Brushes.Transparent,
                Foreground = WpfTheme.TextPrimaryBrush,
                CaretBrush = WpfTheme.TextPrimaryBrush,
                BorderThickness = new Thickness(0)
            };
            nameFrame.Child = nameBox;
            leftForm.Children.Add(nameFrame);

            leftForm.Children.Add(new TextBlock { Text = "BIO / STATUS", FontFamily = WpfTheme.MonoFont, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = WpfTheme.TextMutedBrush, Margin = new Thickness(2, 0, 0, 5) });
            var bioFrame = new Border { Background = WpfTheme.InputSurfaceBrush, BorderBrush = WpfTheme.HairlineBrush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10) };
            var bioBox = new TextBox
            {
                Text = _settings.ProfileBio,
                FontSize = 13,
                Padding = new Thickness(12, 8, 12, 8),
                Background = Brushes.Transparent,
                Foreground = WpfTheme.TextPrimaryBrush,
                CaretBrush = WpfTheme.TextPrimaryBrush,
                BorderThickness = new Thickness(0)
            };
            bioFrame.Child = bioBox;
            leftForm.Children.Add(bioFrame);
            formGrid.Children.Add(leftForm);

            var rightForm = new StackPanel();
            rightForm.Children.Add(new TextBlock { Text = "ACCOUNT TAG", FontFamily = WpfTheme.MonoFont, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = WpfTheme.TextMutedBrush, Margin = new Thickness(2, 0, 0, 5) });
            var tagFrame = new Border { Background = WpfTheme.InputSurfaceBrush, BorderBrush = WpfTheme.HairlineBrush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 0, 10) };
            var tagBox = new TextBox
            {
                Text = activeTag,
                MaxLength = 12,
                Padding = new Thickness(12, 8, 12, 8),
                Background = Brushes.Transparent,
                Foreground = WpfTheme.DevTagFgBrush,
                CaretBrush = WpfTheme.TextPrimaryBrush,
                FontFamily = WpfTheme.MonoFont,
                FontWeight = FontWeights.Bold,
                FontSize = 12.5,
                BorderThickness = new Thickness(0)
            };
            tagFrame.Child = tagBox;
            rightForm.Children.Add(tagFrame);

            rightForm.Children.Add(new TextBlock { Text = "QUICK TAG PRESETS", FontFamily = WpfTheme.MonoFont, FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = WpfTheme.TextMutedBrush, Margin = new Thickness(2, 0, 0, 6) });
            var tagPresets = new WrapPanel();
            foreach (string presetTag in new[] { "DEV", "STUDIO", "CREATOR", "PRO", "VIP", "LISTENER" })
            {
                string pt = presetTag;
                bool selTag = string.Equals(activeTag, pt, StringComparison.OrdinalIgnoreCase);
                var tPill = new Border
                {
                    Tag = "interactive",
                    Background = selTag ? WpfTheme.DevTagBgBrush : WpfTheme.SubtlePillBrush,
                    BorderBrush = selTag ? WpfTheme.DevTagFgBrush : WpfTheme.HairlineBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 4, 10, 4),
                    Margin = new Thickness(0, 0, 6, 6),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock
                    {
                        Text = pt,
                        FontFamily = WpfTheme.MonoFont,
                        FontSize = 10.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = selTag ? WpfTheme.DevTagFgBrush : WpfTheme.TextSecondaryBrush
                    }
                };
                tPill.MouseLeftButtonUp += (s, e) =>
                {
                    _settings.AccountTag = pt;
                    SettingsStore.Save(_settings);
                    RefreshProfileBadge();
                    RenderStage(false);
                    ShowToast("Tag set to " + pt);
                };
                tagPresets.Children.Add(tPill);
            }
            rightForm.Children.Add(tagPresets);
            Grid.SetColumn(rightForm, 2);
            formGrid.Children.Add(rightForm);
            editCardStack.Children.Add(formGrid);

            var saveRow = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            saveRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            saveRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            saveRow.Children.Add(new TextBlock
            {
                Text = "Saved locally and included in JSON profile backups.",
                FontSize = 11.5,
                Foreground = WpfTheme.TextMutedBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            var saveContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            saveContent.Children.Add(VesperIcons.Create(VesperIcons.CheckMark, 13, WpfTheme.AccentForegroundBrush, false, 2.2));
            saveContent.Children.Add(new TextBlock
            {
                Text = "Save Profile",
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.AccentForegroundBrush,
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            var saveProfBtn = new Button
            {
                Content = saveContent,
                Padding = new Thickness(18, 9, 20, 9),
                Cursor = Cursors.Hand,
                Foreground = WpfTheme.AccentForegroundBrush,
                Background = WpfTheme.AccentBrush,
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Right,
                Style = BuildButtonStyle(10, HorizontalAlignment.Center, WpfTheme.AccentHoverBrush.Color, WpfTheme.AccentPressedBrush.Color, WpfTheme.AccentBrush, true)
            };
            saveProfBtn.Click += (s, e) =>
            {
                _settings.ProfileName = string.IsNullOrWhiteSpace(nameBox.Text) ? "Listener" : nameBox.Text.Trim();
                _settings.ProfileBio = string.IsNullOrWhiteSpace(bioBox.Text) ? "Full-length audio listener" : bioBox.Text.Trim();
                _settings.AccountTag = string.IsNullOrWhiteSpace(tagBox.Text) ? "DEV" : tagBox.Text.Trim().ToUpperInvariant();
                SettingsStore.Save(_settings);
                RefreshProfileBadge();
                RenderStage(false);
                ShowToast("Profile saved");
            };
            Grid.SetColumn(saveProfBtn, 1);
            saveRow.Children.Add(saveProfBtn);
            editCardStack.Children.Add(saveRow);
            _stageStack.Children.Add(editCard);

            int likedCount = _library.Tracks.Count(t => t.IsLiked);
            double cacheMb = StreamCache.GetCacheSizeBytes() / (1024.0 * 1024.0);
            int followedCount = _settings.FollowedCreators != null ? _settings.FollowedCreators.Count : 0;
            var statsGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            for (int c = 0; c < 4; c++) statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var stat0 = CreateStatCard(0, VesperIcons.Disc, "TRACKS PLAYED", _settings.TotalTracksPlayed.ToString("N0"), "Full streams & local");
            var stat1 = CreateStatCard(1, VesperIcons.Vocals, "TIME LISTENED", FormatListeningTime(_settings.TotalSecondsListened), "Active playback");
            var stat2 = CreateStatCard(2, VesperIcons.Star, "SAVED & FOLLOWED", string.Format("{0} likes  \u2022  {1} creators", likedCount, followedCount), string.Format("{0} custom mixes", _library.Playlists.Count));
            var stat3 = CreateStatCard(3, VesperIcons.Folder, "OFFLINE CACHE", string.Format("{0:F1} MB", cacheMb), "Tracks + vocal stems");
            statsGrid.Children.Add(stat0);
            statsGrid.Children.Add(stat1);
            statsGrid.Children.Add(stat2);
            statsGrid.Children.Add(stat3);
            _stageStack.Children.Add(statsGrid);

            var themeCard = CreateSettingsCard("Studio Recolor & Dark Canvas Presets");
            var themeStack = (StackPanel)themeCard.Child;
            themeStack.Children.Add(new TextBlock
            {
                Text = "Pick from Pitch Black OLED, Midnight, Carbon, Velvet Noir, or light studio themes:",
                FontSize = 12.5,
                Foreground = WpfTheme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 12)
            });

            themeStack.Children.Add(BuildThemeSwatchRow());
            _stageStack.Children.Add(themeCard);

            // Followed Creators Manager Card
            var creatorsCard = CreateSettingsCard(string.Format("Followed Creators ({0})", followedCount));
            var creatorsStack = (StackPanel)creatorsCard.Child;
            if (_settings.FollowedCreators != null && _settings.FollowedCreators.Count > 0)
            {
                var cWrap = new WrapPanel();
                foreach (string cName in _settings.FollowedCreators.ToList())
                {
                    string creatorCap = cName;
                    var pill = new Border
                    {
                        Tag = "interactive",
                        Background = WpfTheme.SubtlePillBrush,
                        BorderBrush = WpfTheme.HairlineBrush,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(15),
                        Padding = new Thickness(12, 6, 8, 6),
                        Margin = new Thickness(0, 0, 8, 8),
                        Cursor = Cursors.Hand
                    };
                    var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    sp.Children.Add(new TextBlock
                    {
                        Text = creatorCap,
                        FontFamily = WpfTheme.DisplayFont,
                        FontSize = 12.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = WpfTheme.TextPrimaryBrush,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 8, 0)
                    });
                    var unfollowBtn = new Border
                    {
                        Width = 18,
                        Height = 18,
                        CornerRadius = new CornerRadius(9),
                        Background = Brushes.Transparent,
                        Cursor = Cursors.Hand,
                        ToolTip = "Unfollow creator",
                        Child = new TextBlock
                        {
                            Text = "\u2715",
                            FontSize = 9.5,
                            Foreground = WpfTheme.TextMutedBrush,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    unfollowBtn.MouseEnter += (s, e) => unfollowBtn.Background = WpfTheme.SubtlePillHoverBrush;
                    unfollowBtn.MouseLeave += (s, e) => unfollowBtn.Background = Brushes.Transparent;
                    unfollowBtn.MouseLeftButtonUp += (s, e) =>
                    {
                        _settings.FollowedCreators.RemoveAll(x => string.Equals(x, creatorCap, StringComparison.OrdinalIgnoreCase));
                        SettingsStore.Save(_settings);
                        RenderStage(false);
                        ShowToast("Unfollowed " + creatorCap);
                        e.Handled = true;
                    };
                    sp.Children.Add(unfollowBtn);
                    pill.Child = sp;
                    pill.MouseEnter += (s, e) => pill.Background = WpfTheme.SubtlePillHoverBrush;
                    pill.MouseLeave += (s, e) => pill.Background = WpfTheme.SubtlePillBrush;
                    pill.MouseLeftButtonUp += (s, e) => OpenCreatorProfile(creatorCap, null);
                    cWrap.Children.Add(pill);
                }
                creatorsStack.Children.Add(cWrap);
            }
            else
            {
                creatorsStack.Children.Add(new TextBlock
                {
                    Text = "No creators followed yet. Click any artist name across Discover, Search, Cinema Vocals, or MiniHUD to follow them.",
                    FontSize = 12.5,
                    Foreground = WpfTheme.TextSecondaryBrush,
                    TextWrapping = TextWrapping.Wrap
                });
            }
            _stageStack.Children.Add(creatorsCard);

            // Backup & Restore Card
            var backupCard = CreateSettingsCard("Profile, Mixes & Settings Backup");
            var backupStack = (StackPanel)backupCard.Child;
            backupStack.Children.Add(new TextBlock
            {
                Text = "Export your profile, tag, followed creators, mixes, and theme settings to JSON, or restore from another device.",
                FontSize = 12,
                Foreground = WpfTheme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            });
            var bkBtns = new StackPanel { Orientation = Orientation.Horizontal };
            var exportBtn = CreateActionPill("Export Backup JSON", true, (s, e) =>
            {
                var dlg = new SaveFileDialog
                {
                    Title = "Export Wicked Music Backup",
                    FileName = string.Format("vesper_backup_{0:yyyyMMdd}.json", DateTime.Now),
                    Filter = "Vesper Backup (*.json)|*.json"
                };
                if (dlg.ShowDialog(this) == true)
                {
                    SettingsStore.ExportBackup(dlg.FileName, _settings, _library);
                    ShowToast("Backup exported cleanly");
                }
            });
            var importBtn = CreateSecondaryPill("Import Backup JSON", (s, e) =>
            {
                var dlg = new OpenFileDialog
                {
                    Title = "Import Vesper Backup",
                    Filter = "Vesper Backup (*.json)|*.json"
                };
                if (dlg.ShowDialog(this) != true) return;
                AppSettings newSet;
                LibraryData newLib;
                if (SettingsStore.ImportBackup(dlg.FileName, out newSet, out newLib))
                {
                    _settings = newSet;
                    _library = newLib;
                    StreamCache.MaxCacheMb = _settings.MaxCacheMb;
                    _audio.Volume = _settings.Volume;
                    _audio.SpeedRatio = _settings.PlaybackSpeed;
                    ApplyThemeSelection(_settings.ThemeAccent);
                    SyncGlobalHotkeys();
                    SyncTrayIconVisibility();
                    ShowToast("Backup restored cleanly");
                }
                else
                {
                    ShowToast("Invalid backup file");
                }
            });
            importBtn.Margin = new Thickness(8, 0, 0, 0);
            bkBtns.Children.Add(exportBtn);
            bkBtns.Children.Add(importBtn);
            backupStack.Children.Add(bkBtns);
            _stageStack.Children.Add(backupCard);

            if (CanAnimate)
            {
                AnimateElementEntrance(heroCard, 16, 260, 0);
                AnimateElementEntrance(stat0, 14, 240, 40);
                AnimateElementEntrance(stat1, 14, 240, 75);
                AnimateElementEntrance(stat2, 14, 240, 110);
                AnimateElementEntrance(stat3, 14, 240, 145);
                AnimateElementEntrance(themeCard, 16, 260, 175);
                AnimateElementEntrance(creatorsCard, 16, 260, 200);
                AnimateElementEntrance(backupCard, 16, 260, 225);
            }

            if (_library.RecentlyPlayed != null && _library.RecentlyPlayed.Count > 0)
            {
                _stageStack.Children.Add(BuildSectionHeader("Recent Sessions", null));
                _stageStack.Children.Add(BuildFramelessCoverShelf(_library.RecentlyPlayed.Take(4).ToList(), _library.RecentlyPlayed));
            }
        }

        private WrapPanel BuildThemeSwatchRow()
        {
            var swatchRow = new WrapPanel();
            foreach (var item in WpfTheme.ThemeOptions)
            {
                string tName = item.Item1;
                bool active = string.Equals(WpfTheme.ActiveThemeName, tName, StringComparison.OrdinalIgnoreCase);
                var pill = new Border
                {
                    Tag = "interactive",
                    Background = active ? WpfTheme.ActivePillBrush : WpfTheme.SubtlePillBrush,
                    BorderBrush = active ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.HairlineBrush,
                    BorderThickness = new Thickness(active ? 1.5 : 1),
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(13, 8, 15, 8),
                    Margin = new Thickness(0, 0, 9, 8),
                    Cursor = Cursors.Hand
                };
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new Border
                {
                    Width = 16,
                    Height = 16,
                    CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush(item.Item2),
                    BorderBrush = WpfTheme.HairlineBrush,
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 9, 0)
                });
                sp.Children.Add(new TextBlock
                {
                    Text = tName,
                    FontFamily = WpfTheme.DisplayFont,
                    FontSize = 12.5,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = WpfTheme.TextPrimaryBrush,
                    VerticalAlignment = VerticalAlignment.Center
                });
                pill.Child = sp;
                pill.MouseLeftButtonUp += (s, e) => ApplyThemeSelection(tName);
                swatchRow.Children.Add(pill);
            }
            return swatchRow;
        }

        private Border CreateStatCard(int col, string iconPath, string label, string value, string sub)
        {
            var card = new Border
            {
                Background = WpfTheme.CardSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(WpfTheme.IsLightTheme ? 1 : 0),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(16),
                Margin = new Thickness(0, 0, col < 3 ? 10 : 0, 0),
                Style = _cachedHoverCardStyle
            };
            var st = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            top.Children.Add(VesperIcons.Create(iconPath, 13, WpfTheme.LinkAccentBrush, false, 1.9));
            top.Children.Add(new TextBlock { Text = label, FontFamily = WpfTheme.MonoFont, FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = WpfTheme.TextMutedBrush, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            st.Children.Add(top);
            st.Children.Add(new TextBlock { Text = value, FontFamily = WpfTheme.DisplayFont, FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = WpfTheme.TextPrimaryBrush });
            st.Children.Add(new TextBlock { Text = sub, FontSize = 11.5, Foreground = WpfTheme.TextSecondaryBrush, Margin = new Thickness(0, 2, 0, 0) });
            card.Child = st;
            Grid.SetColumn(card, col);
            return card;
        }

        private static string FormatListeningTime(long totalSeconds)
        {
            if (totalSeconds < 60) return totalSeconds + "s";
            long mins = totalSeconds / 60;
            if (mins < 60) return mins + "m";
            return string.Format("{0}h {1}m", mins / 60, mins % 60);
        }

        private void ApplyThemeSelection(string themeName)
        {
            string savedQuery = _searchBox != null ? _searchBox.Text : string.Empty;
            double savedSeekRatio = (_seekSlider != null) ? _seekSlider.Value : 0;
            string savedElapsed = (_lblElapsed != null) ? _lblElapsed.Text : "0:00";
            string savedTotal = (_lblTotal != null) ? _lblTotal.Text : "0:00";
            string savedSignal = (_playerSignalPath != null) ? _playerSignalPath.Text : "READY";

            _settings.ThemeAccent = themeName;
            SettingsStore.Save(_settings);
            WpfTheme.ApplyTheme(themeName);
            ApplyGlobalControlStyles();
            InitCachedStyles();
            BuildRootUi();
            ApplyAppearanceSettings();

            if (_searchBox != null && !string.IsNullOrEmpty(savedQuery))
            {
                _suppressSearchChange = true;
                _searchBox.Text = savedQuery;
                _suppressSearchChange = false;
            }
            if (_currentTrack != null)
            {
                var art = WpfArtGenerator.GetHdTrackArt(_currentTrack);
                _playerArtImage.Source = art;
                _miniArtImage.Source = art;
                if (_miniBgWashImg != null) _miniBgWashImg.Source = art;
                var pal = WpfArtGenerator.ExtractAmbientPalette(art);
                ApplyStaticAmbientBrush(pal.Item1, pal.Item2);
                _playerTitle.Text = _currentTrack.Title;
                _playerArtist.Text = _currentTrack.Artist;
                _playerSignalPath.Text = savedSignal;
                _miniTitle.Text = _currentTrack.Title;
                _miniArtist.Text = _currentTrack.Artist;
                _seekSlider.Value = savedSeekRatio;
                _miniSeekSlider.Value = savedSeekRatio;
                _lblElapsed.Text = savedElapsed;
                _lblTotal.Text = savedTotal;
                _miniElapsed.Text = savedElapsed;
                _miniTotal.Text = savedTotal;
                SyncLikeVisuals(_currentTrack);
            }
            SyncPlayPauseVisuals(_audio.IsPlaying);
            RefreshProfileBadge();
            RefreshSidebarMixes();
            UpdateNavVisuals();
            UpdateTransportGlyphs();
            SyncSpeedControls();
            SyncPinControls();
            RenderStage(true);
            ShowToast("Theme: " + WpfTheme.ActiveThemeName);
        }


        private void BuildPodcastsStage()
        {
            var heading = new TextBlock
            {
                Text = "Podcasts",
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 28,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.TextPrimaryBrush,
                Margin = new Thickness(0, 4, 0, 6)
            };
            _stageStack.Children.Add(heading);
            _stageStack.Children.Add(new TextBlock
            {
                Text = "Stream podcast episodes instantly, subscribe to RSS or Atom feeds, and save audio for offline listening.",
                Foreground = WpfTheme.TextMutedBrush,
                FontSize = 12.5,
                Margin = new Thickness(0, 0, 0, 16)
            });

            var addRow = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _podcastFeedUrlBox = new TextBox
            {
                Height = 38,
                Padding = new Thickness(12, 8, 12, 8),
                FontSize = 12,
                Foreground = WpfTheme.TextPrimaryBrush,
                Background = WpfTheme.InputSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "Paste an RSS 2.0 or Atom podcast feed URL"
            };
            _podcastFeedUrlBox.Text = "https://";
            addRow.Children.Add(_podcastFeedUrlBox);
            var subscribe = CreateActionPill("＋ Subscribe", true, (sender, args) => SubscribePodcast());
            subscribe.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(subscribe, 1);
            addRow.Children.Add(subscribe);
            _stageStack.Children.Add(addRow);

            var opmlRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            opmlRow.Children.Add(CreateActionPill("Import OPML", false, (sender, args) => ImportPodcastOpml()));
            var exportOpml = CreateActionPill("Export OPML", false, (sender, args) => ExportPodcastOpml());
            exportOpml.Margin = new Thickness(8, 0, 0, 0);
            opmlRow.Children.Add(exportOpml);
            _stageStack.Children.Add(opmlRow);


            var discoveryHeading = new TextBlock
            {
                Text = "Discover podcasts",
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.TextPrimaryBrush,
                Margin = new Thickness(0, 2, 0, 8)
            };
            _stageStack.Children.Add(discoveryHeading);

            var discoveryRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            discoveryRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            discoveryRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _podcastDiscoveryQueryBox = new TextBox
            {
                Height = 36,
                Padding = new Thickness(10, 7, 10, 7),
                FontSize = 11.5,
                Foreground = WpfTheme.TextPrimaryBrush,
                Background = WpfTheme.InputSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "Search podcast titles, creators, and topics"
            };
            _podcastDiscoveryQueryBox.KeyDown += (sender, args) =>
            {
                if (args.Key == Key.Enter) { SearchPodcastDirectory(); args.Handled = true; }
            };
            discoveryRow.Children.Add(_podcastDiscoveryQueryBox);
            var discoverButton = CreateActionPill("Search Directory", true, (sender, args) => SearchPodcastDirectory());
            discoverButton.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(discoverButton, 1);
            discoveryRow.Children.Add(discoverButton);
            _stageStack.Children.Add(discoveryRow);

            _podcastDiscoveryList = new ListBox
            {
                MinHeight = 64,
                MaxHeight = 150,
                Background = WpfTheme.CardSurfaceBrush,
                Foreground = WpfTheme.TextPrimaryBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4),
            };
            _podcastDiscoveryList.ItemTemplate = CreatePodcastDiscoveryTemplate();
            _stageStack.Children.Add(_podcastDiscoveryList);
            var discoveryActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 14) };
            discoveryActions.Children.Add(CreateActionPill("＋ Subscribe to Selected", false, (sender, args) => SubscribeDiscoveredPodcast()));
            _stageStack.Children.Add(discoveryActions);

            var selectorRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            selectorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            selectorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _podcastSubscriptionPicker = new ComboBox
            {
                Height = 36,
                MinWidth = 240,
                ItemsSource = _podcastSubscriptions,
                DisplayMemberPath = "Title",
                Background = WpfTheme.InputSurfaceBrush,
                Foreground = WpfTheme.TextPrimaryBrush,
                BorderBrush = WpfTheme.HairlineBrush
            };
            _podcastSubscriptionPicker.SelectionChanged += (sender, args) =>
            {
                _selectedPodcast = _podcastSubscriptionPicker.SelectedItem as PodcastSubscription;
                RefreshPodcastEpisodes();
            };
            selectorRow.Children.Add(_podcastSubscriptionPicker);
            var refresh = CreateActionPill("Refresh Feed", false, (sender, args) => RefreshSelectedPodcast());
            refresh.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(refresh, 1);
            selectorRow.Children.Add(refresh);
            var refreshAll = CreateActionPill("Refresh All Shows", false, (sender, args) => RefreshAllPodcasts());
            refreshAll.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(refreshAll, 2);
            selectorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            selectorRow.Children.Add(refreshAll);
            _stageStack.Children.Add(selectorRow);

            _podcastStatusText = new TextBlock
            {
                Text = _podcastSubscriptions.Count == 0 ? "No subscriptions yet. Paste a feed URL above to get started." : "Choose a show to view its episodes.",
                Foreground = WpfTheme.TextMutedBrush,
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 8)
            };
            _stageStack.Children.Add(_podcastStatusText);

            _podcastSearchBox = new TextBox
            {
                Height = 34,
                Padding = new Thickness(10, 7, 10, 7),
                FontSize = 11.5,
                Foreground = WpfTheme.TextPrimaryBrush,
                Background = WpfTheme.InputSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 8),
                ToolTip = "Search this show's episode titles and descriptions"
            };
            _podcastSearchBox.TextChanged += (sender, args) => RefreshPodcastEpisodes();
            _stageStack.Children.Add(_podcastSearchBox);

            _podcastEpisodeList = new ListBox
            {
                MinHeight = 260,
                MaxHeight = 440,
                Background = WpfTheme.CardSurfaceBrush,
                Foreground = WpfTheme.TextPrimaryBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6)
            };
            _podcastEpisodeList.ItemTemplate = CreatePodcastEpisodeTemplate();
            _stageStack.Children.Add(_podcastEpisodeList);

            var actionRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            actionRow.Children.Add(CreateActionPill("▶ Play Episode", true, (sender, args) => PlaySelectedPodcastEpisode()));
            var playDownloaded = CreateActionPill("▶ Play Downloaded", false, (sender, args) => PlayDownloadedPodcastEpisodes());
            playDownloaded.Margin = new Thickness(8, 0, 0, 0);
            actionRow.Children.Add(playDownloaded);
            var playUnlistened = CreateActionPill("▶ Play Unlistened", false, (sender, args) => PlayUnlistenedPodcastEpisodes());
            playUnlistened.Margin = new Thickness(8, 0, 0, 0);
            actionRow.Children.Add(playUnlistened);
            var playAllShows = CreateActionPill("▶ Play All Shows", false, (sender, args) => PlayAllAvailablePodcastEpisodes());
            playAllShows.Margin = new Thickness(8, 0, 0, 0);
            actionRow.Children.Add(playAllShows);
            var download = CreateActionPill("↓ Download", false, (sender, args) => DownloadSelectedPodcastEpisode());
            download.Margin = new Thickness(8, 0, 0, 0);
            actionRow.Children.Add(download);
            var downloadAll = CreateActionPill("↓ Download Show", false, (sender, args) => DownloadAllSelectedPodcastEpisodes());
            downloadAll.Margin = new Thickness(8, 0, 0, 0);
            actionRow.Children.Add(downloadAll);
            var markPlayed = CreateActionPill("Toggle Listened", false, (sender, args) => ToggleSelectedPodcastPlayed());
            markPlayed.Margin = new Thickness(8, 0, 0, 0);
            actionRow.Children.Add(markPlayed);
            var deleteDownload = CreateActionPill("Delete Download", false, (sender, args) => DeleteSelectedPodcastDownload());
            deleteDownload.Margin = new Thickness(8, 0, 0, 0);
            actionRow.Children.Add(deleteDownload);
            var remove = CreateActionPill("Remove Show", false, (sender, args) => RemoveSelectedPodcast());
            remove.Margin = new Thickness(8, 0, 0, 0);
            actionRow.Children.Add(remove);
            _stageStack.Children.Add(actionRow);

            if (_podcastSubscriptions.Count > 0)
            {
                if (_selectedPodcast == null) _selectedPodcast = _podcastSubscriptions[0];
                _podcastSubscriptionPicker.SelectedItem = _selectedPodcast;
                RefreshPodcastEpisodes();
            }
        }


        private DataTemplate CreatePodcastDiscoveryTemplate()
        {
            var template = new DataTemplate(typeof(PodcastDiscoveryResult));
            var root = new FrameworkElementFactory(typeof(StackPanel));
            root.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            root.SetValue(StackPanel.MarginProperty, new Thickness(5, 4, 5, 4));
            root.SetValue(StackPanel.VerticalAlignmentProperty, VerticalAlignment.Center);

            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.WidthProperty, 44.0);
            frame.SetValue(Border.HeightProperty, 44.0);
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            frame.SetValue(Border.ClipToBoundsProperty, true);
            frame.SetValue(Border.MarginProperty, new Thickness(0, 0, 9, 0));
            var image = new FrameworkElementFactory(typeof(Image));
            image.SetValue(Image.StretchProperty, Stretch.UniformToFill);
            image.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(PodcastDiscoveryArtworkLoaded));
            frame.AppendChild(image);
            root.AppendChild(frame);

            var details = new FrameworkElementFactory(typeof(StackPanel));
            details.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            var title = new FrameworkElementFactory(typeof(TextBlock));
            title.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Title"));
            title.SetValue(TextBlock.FontSizeProperty, 12.0);
            title.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            title.SetValue(TextBlock.ForegroundProperty, WpfTheme.TextPrimaryBrush);
            title.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            details.AppendChild(title);
            var artist = new FrameworkElementFactory(typeof(TextBlock));
            artist.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Artist"));
            artist.SetValue(TextBlock.FontSizeProperty, 10.5);
            artist.SetValue(TextBlock.ForegroundProperty, WpfTheme.TextMutedBrush);
            artist.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            details.AppendChild(artist);
            var genre = new FrameworkElementFactory(typeof(TextBlock));
            genre.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Genre"));
            genre.SetValue(TextBlock.FontSizeProperty, 9.5);
            genre.SetValue(TextBlock.ForegroundProperty, WpfTheme.LinkAccentBrush);
            details.AppendChild(genre);
            root.AppendChild(details);
            template.VisualTree = root;
            return template;
        }

        private void PodcastDiscoveryArtworkLoaded(object sender, RoutedEventArgs e)
        {
            var image = sender as Image;
            var item = image == null ? null : image.DataContext as PodcastDiscoveryResult;
            if (image == null || item == null) return;
            image.Source = WpfArtGenerator.GetTrackArt(new Track { Title = item.Title, Artist = item.Artist });
            string url = item.ArtworkUrl;
            if (string.IsNullOrWhiteSpace(url)) return;
            image.Uid = url;
            var cached = OnlineSearchService.GetCachedArtwork(url);
            if (cached != null) { image.Source = cached; return; }
            OnlineSearchService.LoadArtworkForTarget(url, bitmap =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (image.Uid == url && bitmap != null) SetImageWithFade(image, bitmap);
                }));
            });
        }

        private DataTemplate CreatePodcastEpisodeTemplate()
        {
            var template = new DataTemplate(typeof(PodcastEpisode));
            var root = new FrameworkElementFactory(typeof(StackPanel));
            root.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            root.SetValue(StackPanel.MarginProperty, new Thickness(8, 7, 8, 7));
            root.SetValue(StackPanel.VerticalAlignmentProperty, VerticalAlignment.Center);

            var cover = new FrameworkElementFactory(typeof(Border));
            cover.SetValue(Border.WidthProperty, 64.0);
            cover.SetValue(Border.HeightProperty, 64.0);
            cover.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            cover.SetValue(Border.ClipToBoundsProperty, true);
            cover.SetValue(Border.MarginProperty, new Thickness(0, 0, 12, 0));
            var image = new FrameworkElementFactory(typeof(Image));
            image.SetValue(Image.StretchProperty, Stretch.UniformToFill);
            image.SetValue(FrameworkElement.WidthProperty, 64.0);
            image.SetValue(FrameworkElement.HeightProperty, 64.0);
            image.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(PodcastEpisodeArtworkLoaded));
            cover.AppendChild(image);
            root.AppendChild(cover);

            var details = new FrameworkElementFactory(typeof(StackPanel));
            details.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            details.SetValue(FrameworkElement.MinWidthProperty, 0.0);
            var title = new FrameworkElementFactory(typeof(TextBlock));
            title.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Title"));
            title.SetValue(TextBlock.FontSizeProperty, 13.0);
            title.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            title.SetValue(TextBlock.ForegroundProperty, WpfTheme.TextPrimaryBrush);
            title.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            details.AppendChild(title);

            var detail = new FrameworkElementFactory(typeof(TextBlock));
            detail.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Description"));
            detail.SetValue(TextBlock.FontSizeProperty, 10.5);
            detail.SetValue(TextBlock.ForegroundProperty, WpfTheme.TextMutedBrush);
            detail.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            detail.SetValue(TextBlock.MaxWidthProperty, 720.0);
            details.AppendChild(detail);

            var state = new FrameworkElementFactory(typeof(TextBlock));
            state.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("IsDownloaded") { StringFormat = "Downloaded: {0}" });
            state.SetValue(TextBlock.FontSizeProperty, 9.5);
            state.SetValue(TextBlock.ForegroundProperty, WpfTheme.LinkAccentBrush);
            details.AppendChild(state);

            var played = new FrameworkElementFactory(typeof(TextBlock));
            played.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("IsPlayed") { StringFormat = "Listened: {0}" });
            played.SetValue(TextBlock.FontSizeProperty, 9.5);
            played.SetValue(TextBlock.ForegroundProperty, WpfTheme.TextMutedBrush);
            details.AppendChild(played);

            root.AppendChild(details);
            template.VisualTree = root;
            return template;
        }



        private void SearchPodcastDirectory()
        {
            string query = _podcastDiscoveryQueryBox == null ? string.Empty : _podcastDiscoveryQueryBox.Text.Trim();
            if (query.Length < 2) { SetPodcastStatus("Enter at least two characters to search podcast discovery."); return; }
            if (_podcastDiscoveryList != null) _podcastDiscoveryList.ItemsSource = null;
            SetPodcastStatus("Searching the podcast directory...");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var results = PodcastFeedService.SearchDirectory(query);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_podcastDiscoveryList != null) _podcastDiscoveryList.ItemsSource = results;
                        SetPodcastStatus(results.Count == 0
                            ? "No podcast feeds found. You can still paste a publisher RSS/Atom URL above."
                            : "Found " + results.Count + " podcast feeds. Select one and subscribe.");
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(() => SetPodcastStatus("Podcast directory unavailable: " + ex.Message)));
                }
            });
        }

        private void SubscribeDiscoveredPodcast()
        {
            var selected = _podcastDiscoveryList == null ? null : _podcastDiscoveryList.SelectedItem as PodcastDiscoveryResult;
            if (selected == null || string.IsNullOrWhiteSpace(selected.FeedUrl))
            {
                SetPodcastStatus("Select a podcast from the discovery results first.");
                return;
            }
            if (_podcastSubscriptions.Any(x => string.Equals(x.FeedUrl, selected.FeedUrl, StringComparison.OrdinalIgnoreCase)))
            {
                SetPodcastStatus("That podcast is already in your subscriptions.");
                return;
            }
            SetPodcastStatus("Loading " + selected.Title + "...");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var subscription = PodcastFeedService.Refresh(selected.FeedUrl);
                    if (string.IsNullOrWhiteSpace(subscription.ImageUrl)) subscription.ImageUrl = selected.ArtworkUrl;
                    foreach (var episode in subscription.Episodes)
                        if (string.IsNullOrWhiteSpace(episode.ArtworkUrl)) episode.ArtworkUrl = subscription.ImageUrl;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _podcastSubscriptions.Insert(0, subscription);
                        _selectedPodcast = subscription;
                        PodcastFeedService.Save(_podcastSubscriptions);
                        if (_podcastSubscriptionPicker != null)
                        {
                            _podcastSubscriptionPicker.ItemsSource = null;
                            _podcastSubscriptionPicker.ItemsSource = _podcastSubscriptions;
                            _podcastSubscriptionPicker.SelectedItem = subscription;
                        }
                        RefreshPodcastEpisodes();
                        SetPodcastStatus("Subscribed to " + subscription.Title + " • " + subscription.Episodes.Count + " episodes loaded.");
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(() => SetPodcastStatus("Could not subscribe: " + ex.Message)));
                }
            });
        }

        private void ImportPodcastOpml()
        {
            var dialog = new OpenFileDialog { Filter = "OPML files (*.opml;*.xml)|*.opml;*.xml|All files (*.*)|*.*", Title = "Import Podcast Subscriptions" };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var imported = PodcastFeedService.ImportOpml(dialog.FileName);
                int added = 0;
                foreach (var item in imported)
                {
                    if (_podcastSubscriptions.Any(x => string.Equals(x.FeedUrl, item.FeedUrl, StringComparison.OrdinalIgnoreCase))) continue;
                    _podcastSubscriptions.Add(item);
                    added++;
                }
                PodcastFeedService.Save(_podcastSubscriptions);
                RenderStage(false);
                ShowToast("Imported " + added + " podcast subscriptions");
            }
            catch (Exception ex) { ShowToast("OPML import failed: " + ex.Message); }
        }

        private void ExportPodcastOpml()
        {
            var dialog = new SaveFileDialog { Filter = "OPML files (*.opml)|*.opml", DefaultExt = ".opml", FileName = "WickedMusic-Podcasts.opml", Title = "Export Podcast Subscriptions" };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                PodcastFeedService.ExportOpml(dialog.FileName, _podcastSubscriptions);
                ShowToast("Podcast subscriptions exported");
            }
            catch (Exception ex) { ShowToast("OPML export failed: " + ex.Message); }
        }

        private void SubscribePodcast()
        {
            string url = _podcastFeedUrlBox == null ? null : _podcastFeedUrlBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(url) || url == "https://") { ShowToast("Paste a podcast RSS or Atom feed URL"); return; }
            SetPodcastStatus("Loading podcast feed...");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var subscription = PodcastFeedService.Refresh(url);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var existing = _podcastSubscriptions.FirstOrDefault(x => string.Equals(x.FeedUrl, subscription.FeedUrl, StringComparison.OrdinalIgnoreCase));
                        if (existing != null) _podcastSubscriptions.Remove(existing);
                        _podcastSubscriptions.Insert(0, subscription);
                        _selectedPodcast = subscription;
                        PodcastFeedService.Save(_podcastSubscriptions);
                        RenderStage(false);
                        ShowToast("Subscribed to " + subscription.Title);
                    }));
                }
                catch (Exception ex) { Dispatcher.BeginInvoke(new Action(() => SetPodcastStatus("Could not load feed: " + ex.Message))); }
            });
        }

        private static void PreservePodcastEpisodeState(PodcastSubscription refreshed, PodcastSubscription current)
        {
            if (refreshed == null || current == null) return;
            var currentEpisodes = current.Episodes ?? new List<PodcastEpisode>();
            foreach (var episode in refreshed.Episodes ?? new List<PodcastEpisode>())
            {
                if (episode == null) continue;
                var prior = currentEpisodes.FirstOrDefault(x => x != null &&
                    ((!string.IsNullOrWhiteSpace(x.Id) && !string.IsNullOrWhiteSpace(episode.Id) &&
                      string.Equals(x.Id, episode.Id, StringComparison.Ordinal)) ||
                     (!string.IsNullOrWhiteSpace(x.AudioUrl) && !string.IsNullOrWhiteSpace(episode.AudioUrl) &&
                      string.Equals(x.AudioUrl, episode.AudioUrl, StringComparison.OrdinalIgnoreCase))));
                if (prior == null) continue;
                episode.IsPlayed = prior.IsPlayed;
                if (!string.IsNullOrWhiteSpace(prior.LocalFilePath) && File.Exists(prior.LocalFilePath))
                {
                    episode.LocalFilePath = prior.LocalFilePath;
                    episode.IsDownloaded = true;
                }
            }
        }

        private void RefreshSelectedPodcast()
        {
            if (_selectedPodcast == null) { ShowToast("Choose a podcast first"); return; }
            var selected = _selectedPodcast;
            SetPodcastStatus("Refreshing " + selected.Title + "...");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var fresh = PodcastFeedService.Refresh(selected.FeedUrl);
                    var oldEpisodes = selected.Episodes ?? new List<PodcastEpisode>();
                    foreach (var episode in fresh.Episodes)
                    {
                        var prior = oldEpisodes.FirstOrDefault(x => x.Id == episode.Id || x.AudioUrl == episode.AudioUrl);
                        if (prior != null)
                        {
                            episode.IsPlayed = prior.IsPlayed;
                            if (prior.IsDownloaded && !string.IsNullOrWhiteSpace(prior.LocalFilePath) && File.Exists(prior.LocalFilePath))
                            {
                                episode.LocalFilePath = prior.LocalFilePath;
                                episode.IsDownloaded = true;
                            }
                        }
                    }
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        // Do not resurrect a subscription removed while its feed was refreshing.
                        int index = _podcastSubscriptions.FindIndex(x => x != null &&
                            string.Equals(x.FeedUrl, selected.FeedUrl, StringComparison.OrdinalIgnoreCase));
                        if (index < 0)
                        {
                            SetPodcastStatus("Refresh finished, but that subscription was removed.");
                            return;
                        }

                        var current = _podcastSubscriptions[index];
                        PreservePodcastEpisodeState(fresh, current);
                        _podcastSubscriptions[index] = fresh;
                        if (_selectedPodcast != null &&
                            string.Equals(_selectedPodcast.FeedUrl, selected.FeedUrl, StringComparison.OrdinalIgnoreCase))
                            _selectedPodcast = fresh;
                        PodcastFeedService.Save(_podcastSubscriptions);
                        RenderStage(false);
                        ShowToast("Updated " + fresh.Episodes.Count + " episodes");
                    }));
                }
                catch (Exception ex) { Dispatcher.BeginInvoke(new Action(() => SetPodcastStatus("Refresh failed: " + ex.Message))); }
            });
        }

        private void RefreshAllPodcasts()
        {
            var snapshot = _podcastSubscriptions.ToList();
            if (snapshot.Count == 0) { ShowToast("No podcast subscriptions to refresh"); return; }
            string selectedUrl = _selectedPodcast == null ? null : _selectedPodcast.FeedUrl;
            SetPodcastStatus("Refreshing " + snapshot.Count + " podcast feeds...");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var refreshed = new List<PodcastSubscription>();
                var failures = new List<string>();
                var failedFeedUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var oldSubscription in snapshot)
                {
                    try
                    {
                        var fresh = PodcastFeedService.Refresh(oldSubscription.FeedUrl);
                        var oldEpisodes = oldSubscription.Episodes ?? new List<PodcastEpisode>();
                        foreach (var episode in fresh.Episodes)
                        {
                            var prior = oldEpisodes.FirstOrDefault(x =>
                                string.Equals(x.Id, episode.Id, StringComparison.Ordinal) ||
                                string.Equals(x.AudioUrl, episode.AudioUrl, StringComparison.OrdinalIgnoreCase));
                            if (prior != null)
                            {
                                episode.IsPlayed = prior.IsPlayed;
                                if (prior.IsDownloaded &&
                                    !string.IsNullOrWhiteSpace(prior.LocalFilePath) && File.Exists(prior.LocalFilePath))
                                {
                                    episode.LocalFilePath = prior.LocalFilePath;
                                    episode.IsDownloaded = true;
                                }
                            }
                        }
                        refreshed.Add(fresh);
                    }
                    catch (Exception ex)
                    {
                        failedFeedUrls.Add(oldSubscription.FeedUrl);
                        failures.Add(oldSubscription.Title + ": " + ex.Message);
                        refreshed.Add(oldSubscription);
                    }
                }

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    // Reconcile into the current collection: retain subscriptions added
                    // during refresh, and never restore subscriptions removed by the user.
                    var currentSubscriptions = _podcastSubscriptions.ToList();
                    var mergedSubscriptions = new List<PodcastSubscription>();
                    foreach (var current in currentSubscriptions)
                    {
                        if (current == null) continue;
                        bool refreshFailed = failedFeedUrls.Contains(current.FeedUrl);
                        var fresh = refreshed.FirstOrDefault(x => x != null &&
                            string.Equals(x.FeedUrl, current.FeedUrl, StringComparison.OrdinalIgnoreCase));
                        if (refreshFailed || fresh == null)
                        {
                            mergedSubscriptions.Add(current);
                            continue;
                        }

                        PreservePodcastEpisodeState(fresh, current);
                        mergedSubscriptions.Add(fresh);
                    }

                    _podcastSubscriptions.Clear();
                    foreach (var item in mergedSubscriptions) _podcastSubscriptions.Add(item);
                    string currentSelectedUrl = _selectedPodcast == null ? null : _selectedPodcast.FeedUrl;
                    _selectedPodcast = mergedSubscriptions.FirstOrDefault(x =>
                        string.Equals(x.FeedUrl, currentSelectedUrl, StringComparison.OrdinalIgnoreCase)) ??
                        mergedSubscriptions.FirstOrDefault();
                    PodcastFeedService.Save(_podcastSubscriptions);
                    RenderStage(false);
                    int succeeded = refreshed.Count - failures.Count;
                    ShowToast("Refreshed " + succeeded + " of " + refreshed.Count +
                        " shows" + (failures.Count > 0 ? " • " + failures.Count + " failed" : ""));
                    if (failures.Count > 0)
                        SetPodcastStatus("Some feeds could not refresh: " + string.Join(" | ", failures.Take(3)));
                }));
            });
        }

        private void RefreshPodcastEpisodes()
        {
            if (_podcastEpisodeList == null) return;
            var episodes = _selectedPodcast == null
                ? new List<PodcastEpisode>()
                : (_selectedPodcast.Episodes ?? new List<PodcastEpisode>());
            bool podcastArtworkBackfilled = false;
            foreach (var episode in episodes)
                if (episode != null && string.IsNullOrWhiteSpace(episode.ArtworkUrl) && _selectedPodcast != null &&
                    !string.IsNullOrWhiteSpace(_selectedPodcast.ImageUrl))
                {
                    episode.ArtworkUrl = _selectedPodcast.ImageUrl;
                    podcastArtworkBackfilled = true;
                }
            if (podcastArtworkBackfilled) PodcastFeedService.Save(_podcastSubscriptions);
            string query = _podcastSearchBox == null ? "" : _podcastSearchBox.Text.Trim();
            var visible = string.IsNullOrWhiteSpace(query) ? episodes : episodes.Where(x =>
                x != null &&
                ((x.Title ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                 (x.Description ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            _podcastEpisodeList.ItemsSource = visible;
            if (_podcastStatusText != null)
                _podcastStatusText.Text = _selectedPodcast == null
                    ? "No subscriptions yet. Paste a feed URL above to get started."
                    : (string.IsNullOrWhiteSpace(query)
                        ? episodes.Count + " episodes • " + _selectedPodcast.Title
                        : visible.Count + " of " + episodes.Count + " episodes match • " + _selectedPodcast.Title);
        }

        private void SetPodcastStatus(string message)
        {
            if (_podcastStatusText != null) _podcastStatusText.Text = message;
            else ShowToast(message);
        }

        private void RemoveSelectedPodcast()
        {
            if (_selectedPodcast == null) return;
            string title = _selectedPodcast.Title;
            _podcastSubscriptions.Remove(_selectedPodcast);
            _selectedPodcast = null;
            PodcastFeedService.Save(_podcastSubscriptions);
            RenderStage(false);
            ShowToast("Removed " + title + " from subscriptions");
        }

        private void DownloadSelectedPodcastEpisode()
        {
            var episode = _podcastEpisodeList == null ? null : _podcastEpisodeList.SelectedItem as PodcastEpisode;
            if (episode == null) { ShowToast("Select an episode first"); return; }
            SetPodcastStatus("Downloading " + episode.Title + "...");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string path = PodcastFeedService.DownloadEpisode(episode);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        // Persist against the live subscription collection, even if
                        // the user switched shows while the download was running.
                        PodcastFeedService.Save(_podcastSubscriptions);
                        RefreshPodcastEpisodes();
                        ShowToast("Saved episode for offline listening");
                    }));
                }
                catch (Exception ex) { Dispatcher.BeginInvoke(new Action(() => SetPodcastStatus("Download failed: " + ex.Message))); }
            });
        }

        private void DownloadAllSelectedPodcastEpisodes()
        {
            if (_isDownloadingPodcastBatch) { ShowToast("A podcast batch download is already running"); return; }
            var subscription = _selectedPodcast;
            if (subscription == null) { ShowToast("Choose a podcast first"); return; }
            var episodes = (subscription.Episodes ?? new List<PodcastEpisode>())
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.AudioUrl) &&
                    (!x.IsDownloaded || string.IsNullOrWhiteSpace(x.LocalFilePath) || !File.Exists(x.LocalFilePath)))
                .ToList();
            if (episodes.Count == 0) { ShowToast("All available episodes are already downloaded"); return; }

            _isDownloadingPodcastBatch = true;
            SetPodcastStatus("Downloading " + episodes.Count + " episodes from " + subscription.Title + "...");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int completed = 0;
                int failed = 0;
                foreach (var episode in episodes)
                {
                    try { PodcastFeedService.DownloadEpisode(episode); completed++; }
                    catch { failed++; }
                    int done = completed + failed;
                    Dispatcher.BeginInvoke(new Action(() =>
                        SetPodcastStatus("Downloading " + subscription.Title + ": " + done + " / " + episodes.Count +
                            " processed (" + completed + " saved, " + failed + " failed)...")));
                }

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        // Save on the UI thread so subscription collection changes
                        // cannot race the serializer's enumeration.
                        PodcastFeedService.Save(_podcastSubscriptions);
                    }
                    catch (Exception ex)
                    {
                        _isDownloadingPodcastBatch = false;
                        RefreshPodcastEpisodes();
                        SetPodcastStatus("Downloads finished, but podcast library could not be saved: " + ex.Message);
                        return;
                    }

                    _isDownloadingPodcastBatch = false;
                    RefreshPodcastEpisodes();
                    SetPodcastStatus("Finished " + subscription.Title + ": " + completed + " saved, " + failed + " failed.");
                    ShowToast("Podcast batch download finished");
                }));
            });
        }

        private void ToggleSelectedPodcastPlayed()
        {
            var episode = _podcastEpisodeList == null ? null : _podcastEpisodeList.SelectedItem as PodcastEpisode;
            if (episode == null) { ShowToast("Select an episode first"); return; }
            episode.IsPlayed = !episode.IsPlayed;
            PodcastFeedService.Save(_podcastSubscriptions);
            RefreshPodcastEpisodes();
            ShowToast(episode.IsPlayed ? "Episode marked as listened" : "Episode marked as unlistened");
        }

        private void DeleteSelectedPodcastDownload()
        {
            var episode = _podcastEpisodeList == null ? null : _podcastEpisodeList.SelectedItem as PodcastEpisode;
            if (episode == null || !episode.IsDownloaded)
            {
                ShowToast("Select a downloaded episode first");
                return;
            }
            var answer = MessageBox.Show(this,
                "Delete the offline copy of this episode? The podcast subscription and online episode listing will remain.",
                "Delete Podcast Download", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
            try
            {
                PodcastFeedService.DeleteEpisodeDownload(episode);
                PodcastFeedService.Save(_podcastSubscriptions);
                RefreshPodcastEpisodes();
                ShowToast("Offline episode copy deleted");
            }
            catch (Exception ex) { ShowToast("Could not delete download: " + ex.Message); }
        }

        private Track CreatePodcastTrack(PodcastEpisode episode, PodcastSubscription subscription)
        {
            bool hasLocalFile = episode != null && !string.IsNullOrWhiteSpace(episode.LocalFilePath) &&
                File.Exists(episode.LocalFilePath);
            return new Track
            {
                Id = "podcast_" + Guid.NewGuid().ToString("N"),
                Title = episode == null || string.IsNullOrWhiteSpace(episode.Title) ? "Podcast Episode" : episode.Title,
                Artist = subscription == null || string.IsNullOrWhiteSpace(subscription.Title) ? "Podcast" : subscription.Title,
                Album = "Podcast",
                ArtworkUrl = episode != null && !string.IsNullOrWhiteSpace(episode.ArtworkUrl)
                    ? episode.ArtworkUrl : (subscription == null ? null : subscription.ImageUrl),
                FilePath = hasLocalFile ? episode.LocalFilePath : null,
                SourceUrl = episode == null ? null : episode.AudioUrl,
                SourceProvider = "Podcast",
                IsOnline = !hasLocalFile,
                IsDirectStream = !hasLocalFile,
                DurationSeconds = episode == null ? 0 :
                    (int)Math.Min(int.MaxValue, Math.Max(0, episode.DurationSeconds))
            };
        }

        private Track GetOrAddPodcastTrack(PodcastEpisode episode, PodcastSubscription subscription)
        {
            if (episode == null) return null;
            bool hasLocalFile = !string.IsNullOrWhiteSpace(episode.LocalFilePath) && File.Exists(episode.LocalFilePath);
            string fullPath = hasLocalFile ? System.IO.Path.GetFullPath(episode.LocalFilePath) : null;
            var existing = _library.Tracks.FirstOrDefault(x =>
            {
                if (x == null) return false;
                if (hasLocalFile && !string.IsNullOrWhiteSpace(x.FilePath))
                {
                    try
                    {
                        if (string.Equals(System.IO.Path.GetFullPath(x.FilePath), fullPath, StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                    catch { }
                }
                return !string.IsNullOrWhiteSpace(episode.AudioUrl) &&
                    string.Equals(x.SourceUrl, episode.AudioUrl, StringComparison.OrdinalIgnoreCase);
            });
            if (existing != null)
            {
                if (string.IsNullOrWhiteSpace(existing.ArtworkUrl))
                    existing.ArtworkUrl = !string.IsNullOrWhiteSpace(episode.ArtworkUrl)
                        ? episode.ArtworkUrl : (subscription == null ? null : subscription.ImageUrl);
                existing.SourceProvider = "Podcast";
                existing.SourceUrl = episode.AudioUrl;
                existing.FilePath = hasLocalFile ? episode.LocalFilePath : null;
                existing.IsOnline = !hasLocalFile;
                existing.IsDirectStream = !hasLocalFile;
                return existing;
            }
            var track = CreatePodcastTrack(episode, subscription);
            _library.Tracks.Insert(0, track);
            return track;
        }

        private void MarkCurrentPodcastEpisodePlayed()
        {
            if (_currentTrack == null ||
                !string.Equals(_currentTrack.SourceProvider, "Podcast", StringComparison.OrdinalIgnoreCase))
                return;
            bool changed = false;
            foreach (var subscription in _podcastSubscriptions)
            {
                foreach (var episode in subscription.Episodes ?? new List<PodcastEpisode>())
                {
                    if (episode == null || episode.IsPlayed) continue;
                    bool matchesUrl = !string.IsNullOrWhiteSpace(_currentTrack.SourceUrl) &&
                        string.Equals(episode.AudioUrl, _currentTrack.SourceUrl, StringComparison.OrdinalIgnoreCase);
                    bool matchesPath = false;
                    if (!string.IsNullOrWhiteSpace(_currentTrack.FilePath) &&
                        !string.IsNullOrWhiteSpace(episode.LocalFilePath))
                    {
                        try
                        {
                            matchesPath = string.Equals(System.IO.Path.GetFullPath(episode.LocalFilePath),
                                System.IO.Path.GetFullPath(_currentTrack.FilePath), StringComparison.OrdinalIgnoreCase);
                        }
                        catch { }
                    }
                    if (matchesUrl || matchesPath)
                    {
                        episode.IsPlayed = true;
                        changed = true;
                    }
                }
            }
            if (changed)
            {
                PodcastFeedService.Save(_podcastSubscriptions);
                RefreshPodcastEpisodes();
            }
        }

        private void PlaySelectedPodcastEpisode()
        {
            var episode = _podcastEpisodeList == null ? null : _podcastEpisodeList.SelectedItem as PodcastEpisode;
            if (episode == null) { ShowToast("Select an episode first"); return; }
            if (string.IsNullOrWhiteSpace(episode.AudioUrl) &&
                (string.IsNullOrWhiteSpace(episode.LocalFilePath) || !File.Exists(episode.LocalFilePath)))
            {
                ShowToast("This episode has no playable audio URL or downloaded file.");
                return;
            }
            var track = GetOrAddPodcastTrack(episode, _selectedPodcast);
            _playQueue = new List<Track> { track };
            _queueIndex = 0;
            PlayTrackAt(0);
            ShowToast(track.IsDirectStream ? "Streaming podcast episode" : "Playing downloaded podcast episode");
        }

        private void PlayDownloadedPodcastEpisodes()
        {
            if (_selectedPodcast == null)
            {
                ShowToast("Choose a podcast show first");
                return;
            }
            var episodes = (_selectedPodcast.Episodes ?? new List<PodcastEpisode>())
                .Where(x => x != null && x.IsDownloaded &&
                    !string.IsNullOrWhiteSpace(x.LocalFilePath) && File.Exists(x.LocalFilePath))
                .ToList();
            if (episodes.Count == 0)
            {
                ShowToast("This show has no downloaded episodes yet");
                return;
            }
            var queue = episodes.Select(x => GetOrAddPodcastTrack(x, _selectedPodcast)).ToList();
            _playQueue = queue;
            _queueIndex = 0;
            PlayTrackAt(0);
            ShowToast("Playing " + queue.Count + " downloaded episodes in feed order");
        }

        private void PlayUnlistenedPodcastEpisodes()
        {
            if (_selectedPodcast == null)
            {
                ShowToast("Choose a podcast show first");
                return;
            }
            var episodes = (_selectedPodcast.Episodes ?? new List<PodcastEpisode>())
                .Where(x => x != null && !x.IsPlayed &&
                    (!string.IsNullOrWhiteSpace(x.AudioUrl) ||
                     (!string.IsNullOrWhiteSpace(x.LocalFilePath) && File.Exists(x.LocalFilePath))))
                .ToList();
            if (episodes.Count == 0)
            {
                ShowToast("No playable unlistened episodes are available for this show");
                return;
            }
            var queue = episodes.Select(x => GetOrAddPodcastTrack(x, _selectedPodcast)).ToList();
            _playQueue = queue;
            _queueIndex = 0;
            PlayTrackAt(0);
            ShowToast("Playing " + queue.Count + " unlistened episodes (streaming when needed)");
        }

        private void PlayAllAvailablePodcastEpisodes()
        {
            var queue = new List<Track>();
            foreach (var subscription in _podcastSubscriptions.ToList())
            {
                foreach (var episode in (subscription.Episodes ?? new List<PodcastEpisode>())
                    .Where(x => x != null &&
                        (!string.IsNullOrWhiteSpace(x.AudioUrl) ||
                         (!string.IsNullOrWhiteSpace(x.LocalFilePath) && File.Exists(x.LocalFilePath)))))
                {
                    Track track = GetOrAddPodcastTrack(episode, subscription);
                    if (track != null) queue.Add(track);
                }
            }

            if (queue.Count == 0)
            {
                ShowToast("No playable podcast episodes were found across your shows");
                return;
            }

            _playQueue = queue;
            _queueIndex = 0;
            PlayTrackAt(0);
            ShowToast("Playing " + queue.Count + " episodes across all shows (streaming when needed)");
        }

        private void BuildSettingsStage()
        {
            _stageStack.Children.Add(new TextBlock
            {
                Text = "Studio Settings",
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 25,
                FontWeight = FontWeights.Bold,
                Foreground = WpfTheme.TextPrimaryBrush,
                Margin = new Thickness(0, 4, 0, 4)
            });
            _stageStack.Children.Add(new TextBlock
            {
                Text = "Customize opacity, animations, vocal stem separation, shortcuts, and memory usage.",
                FontSize = 12.5,
                Foreground = WpfTheme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 16)
            });

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // LEFT COLUMN
            var leftCol = new StackPanel();

            var dispCard = CreateSettingsCard("Display, Transparency & Motion");
            var dispStack = (StackPanel)dispCard.Child;
            var opLabel = new TextBlock { Text = string.Format("Window Transparency: {0}%", (int)(_settings.WindowOpacity * 100)), FontSize = 12.5, Foreground = WpfTheme.TextSecondaryBrush, Margin = new Thickness(0, 0, 0, 8) };
            dispStack.Children.Add(opLabel);
            var opSlider = CreateExpandingSlider(0.40, 1.0, _settings.WindowOpacity);
            opSlider.Margin = new Thickness(0, 0, 0, 10);
            dispStack.Children.Add(opSlider);

            var opPresets = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            foreach (double pct in new[] { 0.65, 0.80, 0.90, 1.0 })
            {
                double val = pct;
                var chip = CreateActionPill(string.Format("{0}%", (int)(val * 100)), Math.Abs(_settings.WindowOpacity - val) < 0.03, (s, e) =>
                {
                    opSlider.Value = val;
                    _settings.WindowOpacity = val;
                    ApplyAppearanceSettings();
                    SettingsStore.Save(_settings);
                    RenderStage(false);
                });
                chip.Padding = new Thickness(11, 4, 11, 4);
                chip.Margin = new Thickness(0, 0, 6, 4);
                opPresets.Children.Add(chip);
            }
            opSlider.ValueChanged += (s, e) =>
            {
                _settings.WindowOpacity = opSlider.Value;
                opLabel.Text = string.Format("Window Transparency: {0}%", (int)(_settings.WindowOpacity * 100));
                ApplyAppearanceSettings();
                SettingsStore.Save(_settings);
            };
            dispStack.Children.Add(opPresets);

            dispStack.Children.Add(new TextBlock { Text = "Studio Theme Canvas", FontSize = 12.5, Foreground = WpfTheme.TextSecondaryBrush, Margin = new Thickness(0, 2, 0, 8) });
            var setThemes = BuildThemeSwatchRow();
            setThemes.Margin = new Thickness(0, 0, 0, 10);
            dispStack.Children.Add(setThemes);

            var chkCine = new CheckBox
            {
                Content = "Enable cinematic transitions & scale effects",
                IsChecked = !_settings.DisableCinematicEffects,
                Margin = new Thickness(0, 0, 0, 12)
            };
            chkCine.Checked += (s, e) => { _settings.DisableCinematicEffects = false; SettingsStore.Save(_settings); InitCachedStyles(); ShowToast("Cinematic effects enabled"); };
            chkCine.Unchecked += (s, e) => { _settings.DisableCinematicEffects = true; SettingsStore.Save(_settings); InitCachedStyles(); ShowToast("Minimal motion enabled"); };
            dispStack.Children.Add(chkCine);

            var chkMiniTop = new CheckBox
            {
                Content = "Keep MiniHUD floating overlay pinned above windows",
                IsChecked = _settings.MiniPlayerAlwaysOnTop,
                Margin = new Thickness(0, 0, 0, 12)
            };
            chkMiniTop.Checked += (s, e) => { _settings.MiniPlayerAlwaysOnTop = true; if (_isMiniMode) Topmost = true; SyncPinControls(); SettingsStore.Save(_settings); };
            chkMiniTop.Unchecked += (s, e) => { _settings.MiniPlayerAlwaysOnTop = false; Topmost = false; SyncPinControls(); SettingsStore.Save(_settings); };
            dispStack.Children.Add(chkMiniTop);

            dispStack.Children.Add(new TextBlock { Text = "Independent MiniHUD Skin", FontSize = 12.5, Foreground = WpfTheme.TextSecondaryBrush, Margin = new Thickness(0, 0, 0, 7) });
            var miniSkinWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            foreach (string skinName in new[] { "Glass", "Midnight", "Neon", "Frost", "Ember", "Minimal", "Winamp", "Xbox", "WMP 10", "iPod", "Alien", "Classic 95", "Carbon", "Ultra Bar" })
            {
                string selectedSkin = skinName;
                var skinButton = CreateActionPill(selectedSkin, string.Equals(_settings.MiniHudSkin, selectedSkin, StringComparison.OrdinalIgnoreCase), (s, e) =>
                {
                    _settings.MiniHudSkin = selectedSkin;
                    SettingsStore.Save(_settings);
                    ApplyMiniHudSkin();
                    RenderStage(false);
                    ShowToast("MiniHUD skin: " + selectedSkin);
                });
                skinButton.Padding = new Thickness(10, 4, 10, 4);
                skinButton.Margin = new Thickness(0, 0, 6, 4);
                miniSkinWrap.Children.Add(skinButton);
            }
            dispStack.Children.Add(miniSkinWrap);

            var miniOpacityLabel = new TextBlock
            {
                Text = string.Format("MiniHUD Opacity: {0}%", (int)Math.Round(_settings.MiniHudOpacity * 100)),
                FontSize = 11.5,
                Foreground = WpfTheme.TextMutedBrush,
                Margin = new Thickness(0, 2, 0, 5)
            };
            dispStack.Children.Add(miniOpacityLabel);
            var miniOpacitySlider = new Slider
            {
                Minimum = 0.35, Maximum = 1.0, Value = _settings.MiniHudOpacity,
                TickFrequency = 0.05, IsSnapToTickEnabled = false,
                Margin = new Thickness(0, 0, 0, 10)
            };
            miniOpacitySlider.ValueChanged += (s, e) =>
            {
                _settings.MiniHudOpacity = Math.Max(0.35, Math.Min(1.0, e.NewValue));
                miniOpacityLabel.Text = string.Format("MiniHUD Opacity: {0}%", (int)Math.Round(_settings.MiniHudOpacity * 100));
                if (_miniHudRoot != null) _miniHudRoot.Opacity = _settings.MiniHudOpacity;
                SettingsStore.Save(_settings);
            };
            dispStack.Children.Add(miniOpacitySlider);

            var chkMiniArtwork = new CheckBox
            {
                Content = "Show album artwork in MiniHUD",
                IsChecked = _settings.MiniHudShowArtwork != false,
                Margin = new Thickness(0, 0, 0, 10)
            };
            chkMiniArtwork.Checked += (s, e) =>
            {
                _settings.MiniHudShowArtwork = true;
                SettingsStore.Save(_settings);
                ApplyMiniHudSkin();
            };
            chkMiniArtwork.Unchecked += (s, e) =>
            {
                _settings.MiniHudShowArtwork = false;
                SettingsStore.Save(_settings);
                ApplyMiniHudSkin();
            };
            dispStack.Children.Add(chkMiniArtwork);

            var miniBackgroundWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            var chooseMiniBackground = CreateActionPill("Choose MiniHUD Background", false, (s, e) =>
            {
                var picker = new OpenFileDialog
                {
                    Title = "Choose a MiniHUD background image",
                    Filter = "Image files|*.png;*.jpg;*.jpeg;*.bmp;*.gif",
                    CheckFileExists = true
                };
                if (picker.ShowDialog() == true)
                {
                    string savedPath = SettingsStore.CopyMiniHudBackgroundToAppData(picker.FileName);
                    if (!string.IsNullOrWhiteSpace(savedPath))
                    {
                        _settings.MiniHudBackgroundPath = savedPath;
                        SettingsStore.Save(_settings);
                        ApplyMiniHudSkin();
                        ShowToast("MiniHUD background updated");
                    }
                    else ShowToast("Could not use that image");
                }
            });
            chooseMiniBackground.Padding = new Thickness(10, 4, 10, 4);
            chooseMiniBackground.Margin = new Thickness(0, 0, 6, 4);
            miniBackgroundWrap.Children.Add(chooseMiniBackground);
            var clearMiniBackground = CreateActionPill("Clear Background", string.IsNullOrWhiteSpace(_settings.MiniHudBackgroundPath), (s, e) =>
            {
                _settings.MiniHudBackgroundPath = null;
                SettingsStore.Save(_settings);
                ApplyMiniHudSkin();
                ShowToast("MiniHUD background cleared");
            });
            clearMiniBackground.Padding = new Thickness(10, 4, 10, 4);
            clearMiniBackground.Margin = new Thickness(0, 0, 6, 4);
            miniBackgroundWrap.Children.Add(clearMiniBackground);
            dispStack.Children.Add(miniBackgroundWrap);

            var chkTray = new CheckBox
            {
                Content = "Minimize full window to Windows System Tray",
                IsChecked = _settings.MinimizeToTray
            };
            chkTray.Checked += (s, e) => { _settings.MinimizeToTray = true; SettingsStore.Save(_settings); SyncTrayIconVisibility(); ShowToast("System tray icon enabled"); };
            chkTray.Unchecked += (s, e) => { _settings.MinimizeToTray = false; SettingsStore.Save(_settings); SyncTrayIconVisibility(); ShowToast("System tray icon disabled"); };
            dispStack.Children.Add(chkTray);
            leftCol.Children.Add(dispCard);

            var memCard = CreateSettingsCard("Performance, RAM & Auto Disk Cache Cap");
            var memStack = (StackPanel)memCard.Child;
            double wsMb = Math.Round(Process.GetCurrentProcess().WorkingSet64 / (1024.0 * 1024.0), 1);
            double cacheMb = StreamCache.GetCacheSizeBytes() / (1024.0 * 1024.0);
            var ramLabel = new TextBlock
            {
                Text = string.Format("Live Working Set RAM: {0:F1} MB   \u2022   Disk Cache: {1:F2} MB", wsMb, cacheMb),
                FontFamily = WpfTheme.MonoFont,
                FontSize = 11.5,
                Foreground = WpfTheme.TextSecondaryBrush,
                Margin = new Thickness(0, 2, 0, 10)
            };
            memStack.Children.Add(ramLabel);

            memStack.Children.Add(new TextBlock { Text = "Maximum Full-Track Cache Cap (auto-prunes oldest)", FontSize = 11.5, Foreground = WpfTheme.TextMutedBrush, Margin = new Thickness(0, 0, 0, 6) });
            var capWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            var capOptions = new[]
            {
                Tuple.Create(250, "250 MB"),
                Tuple.Create(500, "500 MB"),
                Tuple.Create(1000, "1 GB"),
                Tuple.Create(2000, "2 GB"),
                Tuple.Create(-1, "Unlimited")
            };
            foreach (var cap in capOptions)
            {
                int capVal = cap.Item1;
                var capBtn = CreateActionPill(cap.Item2, _settings.MaxCacheMb == capVal, (s, e) =>
                {
                    _settings.MaxCacheMb = capVal;
                    StreamCache.MaxCacheMb = capVal;
                    SettingsStore.Save(_settings);
                    StreamCache.TrimCacheToMaxSize();
                    RenderStage(false);
                    ShowToast("Disk cache cap: " + cap.Item2);
                });
                capBtn.Padding = new Thickness(10, 4, 10, 4);
                capBtn.FontSize = 11;
                capBtn.Margin = new Thickness(0, 0, 6, 4);
                capWrap.Children.Add(capBtn);
            }
            memStack.Children.Add(capWrap);

            bool hasFfmpeg;
            bool hasYtDlp;
            StreamCache.CheckToolsAvailable(out hasFfmpeg, out hasYtDlp);
            bool hasFfprobe = !string.IsNullOrEmpty(StreamCache.ResolveFfprobe());
            memStack.Children.Add(new TextBlock
            {
                Text = string.Format("Tools: FFmpeg {0}  \u2022  FFprobe {1}  \u2022  Innertube + yt-dlp {2}",
                    hasFfmpeg ? "OK" : "MISSING",
                    hasFfprobe ? "OK" : "MISSING",
                    hasYtDlp ? "OK" : "INNERTUBE ONLY"),
                FontFamily = WpfTheme.MonoFont,
                FontSize = 10,
                Foreground = WpfTheme.LinkAccentBrush,
                Margin = new Thickness(0, 0, 0, 12)
            });

            var memBtns = new StackPanel { Orientation = Orientation.Horizontal };
            var trimBtn = CreateActionPill("Trim RAM Now", true, (s, e) =>
            {
                CompactMemory(16);
                double nextWs = Math.Round(Process.GetCurrentProcess().WorkingSet64 / (1024.0 * 1024.0), 1);
                ramLabel.Text = string.Format("Live Working Set RAM: {0:F1} MB   \u2022   Disk Cache: {1:F2} MB", nextWs, StreamCache.GetCacheSizeBytes() / (1024.0 * 1024.0));
                ShowToast(string.Format("RAM trimmed to {0:F1} MB", nextWs));
            });
            var clrBtn = CreateActionPill("Clear Audio & Stem Cache", false, (s, e) =>
            {
                bool cleared = StreamCache.ClearCache();
                CompactMemory(8);
                double nextWs = Math.Round(Process.GetCurrentProcess().WorkingSet64 / (1024.0 * 1024.0), 1);
                ramLabel.Text = string.Format("Live Working Set RAM: {0:F1} MB   \u2022   Disk Cache: {1:F2} MB", nextWs, StreamCache.GetCacheSizeBytes() / (1024.0 * 1024.0));
                ShowToast(cleared ? "Audio & stem cache cleared" : "Cache is busy or some files are in use; try again shortly");
            });
            clrBtn.Margin = new Thickness(8, 0, 0, 0);
            memBtns.Children.Add(trimBtn);
            memBtns.Children.Add(clrBtn);
            memStack.Children.Add(memBtns);
            leftCol.Children.Add(memCard);

            Grid.SetColumn(leftCol, 0);
            grid.Children.Add(leftCol);

            // RIGHT COLUMN
            var rightCol = new StackPanel();

            var audioCard = CreateSettingsCard("Audio Engine & Vocal Separation");
            var audioStack = (StackPanel)audioCard.Child;
            audioStack.Children.Add(new TextBlock { Text = "Default Audio Separation Mode", FontSize = 12, Foreground = WpfTheme.TextMutedBrush, Margin = new Thickness(0, 0, 0, 8) });
            var stemGlass = BuildGlassGliderStemBar(false);
            stemGlass.Margin = new Thickness(0, 0, 0, 14);
            audioStack.Children.Add(stemGlass);

            audioStack.Children.Add(new TextBlock { Text = "Default Playback Speed", FontSize = 12, Foreground = WpfTheme.TextMutedBrush, Margin = new Thickness(0, 0, 0, 8) });
            var spdWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            foreach (double spd in SpeedSteps)
            {
                double val = spd;
                var sb = CreateActionPill(FormatSpeedLabel(val), Math.Abs(_settings.PlaybackSpeed - val) < 0.01, (s, e) =>
                {
                    _settings.PlaybackSpeed = val;
                    _audio.SpeedRatio = val;
                    SettingsStore.Save(_settings);
                    SyncSpeedControls();
                    RenderStage(false);
                });
                sb.Padding = new Thickness(12, 5, 12, 5);
                sb.Margin = new Thickness(0, 0, 8, 4);
                spdWrap.Children.Add(sb);
            }
            audioStack.Children.Add(spdWrap);

            var chkAutoNext = new CheckBox { Content = "Auto-play next track when song ends", IsChecked = _settings.AutoPlayNext, Margin = new Thickness(0, 0, 0, 12) };
            chkAutoNext.Checked += (s, e) => { _settings.AutoPlayNext = true; SettingsStore.Save(_settings); };
            chkAutoNext.Unchecked += (s, e) => { _settings.AutoPlayNext = false; SettingsStore.Save(_settings); };
            audioStack.Children.Add(chkAutoNext);

            var chkVocals = new CheckBox { Content = "Auto-fetch synced lyrics on playback", IsChecked = _settings.AutoFetchVocals };
            chkVocals.Checked += (s, e) => { _settings.AutoFetchVocals = true; SettingsStore.Save(_settings); };
            chkVocals.Unchecked += (s, e) => { _settings.AutoFetchVocals = false; SettingsStore.Save(_settings); };
            
            audioStack.Children.Add(chkVocals);

            var lyricsOffsetLabel = new TextBlock
            {
                Text = string.Format("Synced Lyrics Timing: {0:+0.00;-0.00;0.00}s", _settings.LyricsOffsetMs / 1000.0),
                FontSize = 11.5,
                Foreground = WpfTheme.TextMutedBrush,
                Margin = new Thickness(0, 12, 0, 7)
            };
            audioStack.Children.Add(lyricsOffsetLabel);
            var lyricsOffsetWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            Action<int> changeLyricsOffset = delta =>
            {
                _settings.LyricsOffsetMs = Math.Max(-10000, Math.Min(10000, _settings.LyricsOffsetMs + delta));
                SettingsStore.Save(_settings);
                lyricsOffsetLabel.Text = string.Format("Synced Lyrics Timing: {0:+0.00;-0.00;0.00}s", _settings.LyricsOffsetMs / 1000.0);
                _activeLyricIndex = -1;
                UpdateSyncedLyricHighlight();
                ShowToast("Lyrics timing adjusted");
            };
            foreach (var offsetStep in new[] { Tuple.Create(-500, "-0.5s"), Tuple.Create(-100, "-0.1s"), Tuple.Create(100, "+0.1s"), Tuple.Create(500, "+0.5s") })
            {
                int delta = offsetStep.Item1;
                var offsetButton = CreateActionPill(offsetStep.Item2, false, (s, e) => changeLyricsOffset(delta));
                offsetButton.Padding = new Thickness(9, 4, 9, 4);
                offsetButton.Margin = new Thickness(0, 0, 6, 4);
                offsetButton.FontSize = 10.5;
                lyricsOffsetWrap.Children.Add(offsetButton);
            }
            var resetLyricsOffset = CreateActionPill("Reset", _settings.LyricsOffsetMs == 0, (s, e) =>
            {
                _settings.LyricsOffsetMs = 0;
                SettingsStore.Save(_settings);
                lyricsOffsetLabel.Text = "Synced Lyrics Timing: 0.00s";
                _activeLyricIndex = -1;
                UpdateSyncedLyricHighlight();
                ShowToast("Lyrics timing reset");
            });
            resetLyricsOffset.Padding = new Thickness(9, 4, 9, 4);
            resetLyricsOffset.Margin = new Thickness(0, 0, 6, 4);
            lyricsOffsetWrap.Children.Add(resetLyricsOffset);
            audioStack.Children.Add(lyricsOffsetWrap);
            rightCol.Children.Add(audioCard);

            var discordCard = CreateSettingsCard("Discord Rich Presence & Community");
            var discordStack = (StackPanel)discordCard.Child;
            discordStack.Children.Add(new TextBlock
            {
                Text = "Show the track you are listening to on your Discord profile, including its album or podcast cover when the artwork URL is publicly reachable over HTTPS. Discord desktop must be running, and you need an Application ID from the Discord Developer Portal.",
                FontSize = 11.5,
                Foreground = WpfTheme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });
            var discordIdBox = new TextBox
            {
                Text = DiscordRichPresenceService.GetConfiguredApplicationId(),
                ToolTip = "Discord Application ID (digits only)",
                FontFamily = WpfTheme.MonoFont,
                FontSize = 12,
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 8),
                Background = WpfTheme.SubtlePillBrush,
                Foreground = WpfTheme.TextPrimaryBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1)
            };
            discordStack.Children.Add(discordIdBox);
            var discordStatus = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(discordIdBox.Text) ? "Status: Not configured" : "Status: Application ID saved",
                FontSize = 10.5,
                Foreground = WpfTheme.TextMutedBrush,
                Margin = new Thickness(0, 0, 0, 10)
            };
            discordStack.Children.Add(discordStatus);
            var discordButtons = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var saveDiscord = CreateActionPill("Save & Enable Presence", true, (s, e) =>
            {
                if (!DiscordRichPresenceService.Configure(discordIdBox.Text))
                {
                    discordStatus.Text = "Status: Enter a valid numeric Discord Application ID";
                    ShowToast("Discord Application ID is invalid");
                    return;
                }
                DiscordRichPresenceService.Update(_currentTrack, _audio.IsPlaying);
                discordStatus.Text = "Status: Rich Presence enabled";
                ShowToast("Discord Rich Presence enabled");
            });
            saveDiscord.Padding = new Thickness(10, 5, 10, 5);
            saveDiscord.Margin = new Thickness(0, 0, 7, 6);
            discordButtons.Children.Add(saveDiscord);
            var disableDiscord = CreateActionPill("Disable Presence", false, (s, e) =>
            {
                DiscordRichPresenceService.Disable();
                discordIdBox.Text = string.Empty;
                discordStatus.Text = "Status: Disabled";
                ShowToast("Discord Rich Presence disabled");
            });
            disableDiscord.Padding = new Thickness(10, 5, 10, 5);
            disableDiscord.Margin = new Thickness(0, 0, 7, 6);
            discordButtons.Children.Add(disableDiscord);
            var joinDiscord = CreateActionPill("Join Wickz Leakz Discord", false, (s, e) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "https://discord.gg/wickzleakz",
                        UseShellExecute = true
                    });
                }
                catch { ShowToast("Could not open the Discord invite"); }
            });
            joinDiscord.Padding = new Thickness(10, 5, 10, 5);
            joinDiscord.Margin = new Thickness(0, 0, 7, 6);
            discordButtons.Children.Add(joinDiscord);
            discordStack.Children.Add(discordButtons);
            discordStack.Children.Add(new TextBlock
            {
                Text = "Create an application at discord.com/developers/applications and paste its Application ID above. No bot token is needed.",
                FontSize = 10.5,
                Foreground = WpfTheme.TextMutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0)
            });
            rightCol.Children.Add(discordCard);

            // Plugin manager v1: discover installed extensions without executing
            // arbitrary assemblies. Loading remains disabled until a reviewed,
            // user-consented lifecycle and permission model is implemented.
            var pluginsCard = CreateSettingsCard("Plugin Library & Extensions");
            var pluginsStack = (StackPanel)pluginsCard.Child;
            pluginsStack.Children.Add(new TextBlock
            {
                Text = "Manage the local extension folder. Wicked Music can safely list plugin DLLs here, but discovery never executes them. Treat third-party DLLs as full-trust Windows code.",
                FontSize = 11.5,
                Foreground = WpfTheme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });
            var pluginFolderLabel = new TextBlock
            {
                Text = PluginCatalog.PluginDirectory,
                FontFamily = WpfTheme.MonoFont,
                FontSize = 10,
                Foreground = WpfTheme.TextMutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            pluginsStack.Children.Add(pluginFolderLabel);
            var pluginStatus = new TextBlock
            {
                FontSize = 10.5,
                Foreground = WpfTheme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 6)
            };
            pluginsStack.Children.Add(pluginStatus);
            var pluginList = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            pluginsStack.Children.Add(pluginList);
            Action refreshPluginList = null;
            refreshPluginList = () =>
            {
                pluginList.Children.Clear();
                List<string> discovered = PluginCatalog.Discover();
                pluginStatus.Text = discovered.Count == 0
                    ? "No plugin DLLs found. The folder is ready for reviewed extensions."
                    : string.Format("{0} plugin DLL{1} discovered — not loaded.",
                        discovered.Count, discovered.Count == 1 ? "" : "s");
                foreach (string pluginPath in discovered)
                {
                    var pluginRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 2, 0, 2) };
                    var removePlugin = CreateActionPill("Remove", false, (s, e) =>
                    {
                        string fileName = System.IO.Path.GetFileName(pluginPath);
                        var answer = MessageBox.Show(this,
                            "Remove " + fileName + " from the plugin folder? This deletes only that DLL. It has not been loaded by Wicked Music.",
                            "Remove plugin file", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                        if (answer != MessageBoxResult.Yes) return;
                        try
                        {
                            if (File.Exists(pluginPath)) File.Delete(pluginPath);
                            refreshPluginList();
                            ShowToast("Plugin file removed");
                        }
                        catch (Exception ex)
                        {
                            ShowToast("Could not remove plugin file: " + ex.Message);
                        }
                    });
                    removePlugin.Padding = new Thickness(9, 4, 9, 4);
                    removePlugin.Margin = new Thickness(7, 0, 0, 0);
                    DockPanel.SetDock(removePlugin, Dock.Right);
                    pluginRow.Children.Add(removePlugin);
                    pluginRow.Children.Add(new TextBlock
                    {
                        Text = "•  " + System.IO.Path.GetFileName(pluginPath),
                        FontFamily = WpfTheme.MonoFont,
                        FontSize = 10.5,
                        Foreground = WpfTheme.TextPrimaryBrush,
                        TextWrapping = TextWrapping.Wrap,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    pluginList.Children.Add(pluginRow);
                }
            };
            refreshPluginList();
            var pluginButtons = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var refreshPlugins = CreateActionPill("Refresh Library", true, (s, e) =>
            {
                refreshPluginList();
                ShowToast("Plugin library refreshed");
            });
            refreshPlugins.Padding = new Thickness(10, 5, 10, 5);
            refreshPlugins.Margin = new Thickness(0, 0, 7, 6);
            pluginButtons.Children.Add(refreshPlugins);
            var openPluginFolder = CreateActionPill("Open Plugin Folder", false, (s, e) =>
            {
                try
                {
                    Directory.CreateDirectory(PluginCatalog.PluginDirectory);
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = PluginCatalog.PluginDirectory,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    ShowToast("Could not open plugin folder: " + ex.Message);
                }
            });
            openPluginFolder.Padding = new Thickness(10, 5, 10, 5);
            openPluginFolder.Margin = new Thickness(0, 0, 7, 6);
            pluginButtons.Children.Add(openPluginFolder);
            var addPluginDll = CreateActionPill("Add Plugin DLL", false, (s, e) =>
            {
                var picker = new OpenFileDialog
                {
                    Title = "Add a Wicked Music plugin DLL",
                    Filter = "Plugin assemblies (*.dll)|*.dll",
                    CheckFileExists = true,
                    Multiselect = false
                };
                if (picker.ShowDialog() != true) return;
                try
                {
                    Directory.CreateDirectory(PluginCatalog.PluginDirectory);
                    string destination = System.IO.Path.Combine(PluginCatalog.PluginDirectory, System.IO.Path.GetFileName(picker.FileName));
                    if (File.Exists(destination))
                    {
                        ShowToast("A plugin with that filename already exists");
                        return;
                    }
                    File.Copy(picker.FileName, destination, false);
                    refreshPluginList();
                    ShowToast("Plugin DLL added — not activated");
                }
                catch (Exception ex)
                {
                    ShowToast("Could not add plugin DLL: " + ex.Message);
                }
            });
            addPluginDll.Padding = new Thickness(10, 5, 10, 5);
            addPluginDll.Margin = new Thickness(0, 0, 7, 6);
            pluginButtons.Children.Add(addPluginDll);
            pluginsStack.Children.Add(pluginButtons);
            pluginsStack.Children.Add(new TextBlock
            {
                Text = "Safe mode: DLLs are listed only. Installing a file does not activate it, and untrusted extensions should never be loaded.",
                FontSize = 10.5,
                Foreground = WpfTheme.TextMutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });
            rightCol.Children.Add(pluginsCard);

            var creditsCard = CreateSettingsCard("Credits & Support");
            var creditsStack = (StackPanel)creditsCard.Child;
            creditsStack.Children.Add(new TextBlock
            {
                Text = "this app was created by John Wick",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.TextPrimaryBrush,
                Margin = new Thickness(0, 0, 0, 6)
            });
            creditsStack.Children.Add(new TextBlock
            {
                Text = "Need help, want to report a problem, or have a question? Reach out through the Wickz Leakz Discord support community.",
                FontSize = 11.5,
                Foreground = WpfTheme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });
            var supportDiscord = CreateActionPill("Discord Support — Join Wickz Leakz", true, (s, e) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "https://discord.gg/wickzleakz",
                        UseShellExecute = true
                    });
                }
                catch { ShowToast("Could not open the Discord support invite"); }
            });
            supportDiscord.Padding = new Thickness(10, 5, 10, 6);
            creditsStack.Children.Add(supportDiscord);
            rightCol.Children.Add(creditsCard);

            var ecoCard = CreateSettingsCard("Gaming Overlay & Anti-Cheat Safe Mode");
            var ecoStack = (StackPanel)ecoCard.Child;
            var chkGameSafe = new CheckBox
            {
                Content = "Gaming Eco Mode (Zero hotkeys, anti-cheat safe & low Wi-Fi/CPU)",
                IsChecked = _settings.GameSafeMode,
                Margin = new Thickness(0, 0, 0, 10)
            };
            var ecoStatusTxt = new TextBlock
            {
                Text = _settings.GameSafeMode
                    ? "ACTIVE: Hotkey listener OFF \u2022 Visualizer paused \u2022 Background track preloads paused \u2022 Safe for Rust / Fortnite / EAC."
                    : "STANDARD: Media hotkeys active \u2022 Zero DLL injection, zero WH_KEYBOARD_LL hooks & zero memory scans in all modes.",
                FontFamily = WpfTheme.MonoFont,
                FontSize = 10.5,
                Foreground = WpfTheme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap
            };
            chkGameSafe.Checked += (s, e) =>
            {
                _settings.GameSafeMode = true;
                SettingsStore.Save(_settings);
                SyncGlobalHotkeys();
                ApplyEcoTimingSettings();
                ecoStatusTxt.Text = "ACTIVE: Hotkey listener OFF \u2022 Visualizer paused \u2022 Background track preloads paused \u2022 Safe for Rust / Fortnite / EAC.";
                ShowToast("Gaming Eco Mode enabled");
            };
            chkGameSafe.Unchecked += (s, e) =>
            {
                _settings.GameSafeMode = false;
                SettingsStore.Save(_settings);
                SyncGlobalHotkeys();
                ApplyEcoTimingSettings();
                ecoStatusTxt.Text = "STANDARD: Media hotkeys active \u2022 Zero DLL injection, zero WH_KEYBOARD_LL hooks & zero memory scans in all modes.";
                ShowToast("Standard studio mode restored");
            };
            ecoStack.Children.Add(chkGameSafe);
            ecoStack.Children.Add(ecoStatusTxt);
            rightCol.Children.Add(ecoCard);

            var guideCard = CreateSettingsCard("Shortcuts & Mouse Interactions");
            var guideStack = (StackPanel)guideCard.Child;
            var shortcuts = new[]
            {
                Tuple.Create("Ctrl + K", "Jump to search bar"),
                Tuple.Create("Ctrl + M", "Toggle floating MiniHUD overlay"),
                Tuple.Create("Drag Track \u2192 Mix", "Drop songs straight into sidebar mixes"),
                Tuple.Create("Drag Queue Row", "Reorder upcoming songs by mouse"),
                Tuple.Create("Right-Click", "Custom menu on tracks, mixes, or stage"),
                Tuple.Create("Drag Empty Area", "Move studio or MiniHUD window freely")
            };
            foreach (var sc in shortcuts)
            {
                var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var cap = new Border
                {
                    Background = WpfTheme.SubtlePillBrush,
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(8, 3, 8, 3),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new TextBlock { Text = sc.Item1, FontFamily = WpfTheme.MonoFont, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = WpfTheme.LinkAccentBrush }
                };
                row.Children.Add(cap);
                var desc = new TextBlock { Text = sc.Item2, FontSize = 12, Foreground = WpfTheme.TextSecondaryBrush, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(desc, 1);
                row.Children.Add(desc);
                guideStack.Children.Add(row);
            }
            rightCol.Children.Add(guideCard);

            var updateCard = CreateSettingsCard("Wicked Music Updates");
            var updateStack = (StackPanel)updateCard.Child;
            Version installedVersion = typeof(MainWindow).Assembly.GetName().Version;
            updateStack.Children.Add(new TextBlock
            {
                Text = "Installed version: " + installedVersion,
                FontFamily = WpfTheme.MonoFont,
                FontSize = 11,
                Foreground = WpfTheme.TextSecondaryBrush,
                Margin = new Thickness(0, 0, 0, 8)
            });
            updateStack.Children.Add(new TextBlock
            {
                Text = "Checks the official GitHub release channel every six hours. New packages are downloaded and SHA-256 checked, then you choose when to close and install. Your Vesper library and settings folder are not part of the update package.",
                FontSize = 11.5,
                Foreground = WpfTheme.TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });
            var autoUpdateCheck = new CheckBox
            {
                Content = "Automatically check for and download updates",
                IsChecked = _settings.AutoUpdateEnabled != false,
                Margin = new Thickness(0, 0, 0, 10)
            };
            autoUpdateCheck.Checked += (sender, args) =>
            {
                _settings.AutoUpdateEnabled = true;
                SettingsStore.Save(_settings);
                ShowToast("Automatic update checks enabled");
            };
            autoUpdateCheck.Unchecked += (sender, args) =>
            {
                _settings.AutoUpdateEnabled = false;
                SettingsStore.Save(_settings);
                ShowToast("Automatic update checks disabled");
            };
            updateStack.Children.Add(autoUpdateCheck);
            var updateStatus = new TextBlock
            {
                Text = "Status: Ready to check GitHub releases",
                FontSize = 10.5,
                Foreground = WpfTheme.TextMutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            updateStack.Children.Add(updateStatus);
            var checkUpdates = CreateActionPill("Check / Update Now", true, async (sender, args) =>
            {
                await CheckForWickedUpdatesAsync(true, updateStatus);
            });
            checkUpdates.Padding = new Thickness(11, 5, 11, 5);
            updateStack.Children.Add(checkUpdates);
            var releasePage = CreateActionPill("Open Update Page", false, (sender, args) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo("https://github.com/Tone730/Wicked-Music/releases/latest") { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not open the Wicked Music release page.\\n\\n" + ex.Message,
                        "Wicked Music Updates", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            });
            releasePage.Padding = new Thickness(11, 5, 11, 5);
            releasePage.Margin = new Thickness(0, 8, 0, 0);
            updateStack.Children.Add(releasePage);
            rightCol.Children.Add(updateCard);

            Grid.SetColumn(rightCol, 2);
            grid.Children.Add(rightCol);
            _stageStack.Children.Add(grid);
            if (CanAnimate)
            {
                AnimateElementEntrance(leftCol, 16, 260, 0);
                AnimateElementEntrance(rightCol, 16, 280, 65);
            }
        }

        private Border CreateSettingsCard(string title)
        {
            var card = new Border
            {
                Background = WpfTheme.CardSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(WpfTheme.IsLightTheme ? 1 : 0),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(20),
                Margin = new Thickness(0, 0, 0, 12)
            };
            var st = new StackPanel();
            st.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = WpfTheme.DisplayFont,
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = WpfTheme.TextPrimaryBrush,
                Margin = new Thickness(0, 0, 0, 12)
            });
            card.Child = st;
            return card;
        }

        private Border BuildPlaylistCard(Playlist pl)
        {
            int count = GetPlaylistTracks(pl).Count;
            var card = new Border
            {
                Tag = "interactive",
                Width = 186,
                Background = WpfTheme.CardSurfaceBrush,
                BorderBrush = pl.IsFavorite ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(pl.IsFavorite ? 1.3 : (WpfTheme.IsLightTheme ? 1 : 0.7)),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 12, 12),
                Cursor = Cursors.Hand,
                Style = _cachedHoverCardStyle
            };
            card.MouseLeftButtonUp += (s, e) =>
            {
                if (FindInteractiveAncestor(e.OriginalSource as DependencyObject) == card)
                {
                    _activePlaylist = pl;
                    SwitchView(ViewMode.PlaylistDetail);
                }
            };
            card.MouseRightButtonUp += (s, e) => { ShowPlaylistContextMenu(card, pl); e.Handled = true; };

            var st = new StackPanel();
            var plArtScale = new ScaleTransform(1.0, 1.0);
            var artHost = new Grid { Width = 160, Height = 148, Margin = new Thickness(0, 0, 0, 10) };
            var artBox = new Border { Width = 160, Height = 148, CornerRadius = new CornerRadius(12), ClipToBounds = true };
            var plImg = new Image
            {
                Source = WpfArtGenerator.GetCleanSlateCover(pl.Id == "liked"),
                Stretch = Stretch.UniformToFill,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = plArtScale
            };
            RenderOptions.SetBitmapScalingMode(plImg, BitmapScalingMode.HighQuality);
            artBox.Child = plImg;
            artHost.Children.Add(WrapCoverWithAppleShadow(artBox, 12));

            var starBtn = WrapVectorButton(
                VesperIcons.Create(VesperIcons.Star, 13, pl.IsFavorite ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.AccentForegroundBrush, pl.IsFavorite, 1.9),
                26,
                pl.IsFavorite ? "Remove Favorite Playlist" : "Favorite Playlist",
                () => TogglePlaylistFavorite(pl));
            starBtn.Background = WpfTheme.BadgeDarkBgBrush;
            starBtn.HorizontalAlignment = HorizontalAlignment.Right;
            starBtn.VerticalAlignment = VerticalAlignment.Top;
            starBtn.Margin = new Thickness(6);
            artHost.Children.Add(starBtn);

            card.MouseEnter += (s, e) =>
            {
                if (!CanAnimate) return;
                var ce = new CubicEase { EasingMode = EasingMode.EaseOut };
                plArtScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(220)) { EasingFunction = ce, FillBehavior = FillBehavior.HoldEnd });
                plArtScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(220)) { EasingFunction = ce, FillBehavior = FillBehavior.HoldEnd });
            };
            card.MouseLeave += (s, e) =>
            {
                if (!CanAnimate) return;
                var ce = new CubicEase { EasingMode = EasingMode.EaseOut };
                plArtScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ce, FillBehavior = FillBehavior.HoldEnd });
                plArtScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ce, FillBehavior = FillBehavior.HoldEnd });
            };

            st.Children.Add(artHost);
            st.Children.Add(new TextBlock { Text = pl.Name, FontFamily = WpfTheme.DisplayFont, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = WpfTheme.TextPrimaryBrush, TextTrimming = TextTrimming.CharacterEllipsis });
            st.Children.Add(new TextBlock { Text = string.Format("{0} tracks  \u2022  {1}", count, pl.Description), FontSize = 11.5, Foreground = WpfTheme.TextSecondaryBrush, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 8) });

            var actionRow = new StackPanel { Orientation = Orientation.Horizontal };
            var playPill = CreateActionPill("Play", true, (s, e) => PlayPlaylistWithStem(pl, StemMode.Original, false));
            playPill.Padding = new Thickness(12, 4, 12, 4);
            playPill.FontSize = 11;
            var vocPill = CreateSecondaryPill("Vocals", (s, e) => PlayPlaylistWithStem(pl, StemMode.VocalsFocus, false));
            vocPill.Padding = new Thickness(10, 4, 10, 4);
            vocPill.FontSize = 11;
            vocPill.Margin = new Thickness(6, 0, 0, 0);
            actionRow.Children.Add(playPill);
            actionRow.Children.Add(vocPill);
            st.Children.Add(actionRow);

            card.Child = st;
            return card;
        }

        private Border BuildSkeletonLoader(int rows)
        {
            var box = new Border
            {
                Background = WpfTheme.CardSurfaceBrush,
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(14, 10, 14, 10)
            };
            var st = new StackPanel();
            for (int i = 0; i < rows; i++)
            {
                var row = new Grid { Height = 40, Margin = new Thickness(0, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                row.Children.Add(new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(9), Background = WpfTheme.SubtlePillBrush, Margin = new Thickness(0, 0, 12, 0) });
                var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                lines.Children.Add(new Border { Width = 210 - (i % 3) * 35, Height = 10, CornerRadius = new CornerRadius(5), Background = WpfTheme.SubtlePillBrush, HorizontalAlignment = HorizontalAlignment.Left });
                lines.Children.Add(new Border { Width = 115, Height = 8, CornerRadius = new CornerRadius(4), Background = WpfTheme.TrackBgBrush, Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left });
                Grid.SetColumn(lines, 1);
                row.Children.Add(lines);
                if (CanAnimate)
                {
                    row.BeginAnimation(OpacityProperty, new DoubleAnimation(0.42, 0.95, TimeSpan.FromMilliseconds(540))
                    {
                        BeginTime = TimeSpan.FromMilliseconds(i * 90),
                        AutoReverse = true,
                        RepeatBehavior = new RepeatBehavior(2),
                        FillBehavior = FillBehavior.Stop
                    });
                }
                st.Children.Add(row);
            }
            box.Child = st;
            return box;
        }

        private Border BuildEmptyHint(string msg)
        {
            return new Border
            {
                Background = WpfTheme.CardSurfaceBrush,
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(20),
                Child = new TextBlock { Text = msg, Foreground = WpfTheme.TextSecondaryBrush, FontSize = 13, TextWrapping = TextWrapping.Wrap }
            };
        }

        private void TriggerOnlineSearch(string query, bool saveToHistory = true)
        {
            if (string.IsNullOrWhiteSpace(query)) return;
            string trimmed = query.Trim();
            _displayLimit = 60;
            int seq = ++_searchSeq;
            _isSearchingOnline = true;
            _onlineError = null;
            RenderStage(false);

            OnlineSearchService.SearchAsync(trimmed, (results, err) =>
            {
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    if (seq != _searchSeq) return;
                    _isSearchingOnline = false;
                    _onlineResults = results ?? new List<Track>();
                    _onlineError = err;
                    if (saveToHistory && err == null && trimmed.Length >= 2)
                    {
                        SettingsStore.AddSearchHistory(_settings, trimmed);
                    }
                    RenderStage(true);
                    CompactMemory(28);
                }));
            });
        }

        private void PlayTrackAt(int queueIndex)
        {
            if (_playQueue == null || queueIndex < 0 || queueIndex >= _playQueue.Count) return;

            var track = _playQueue[queueIndex];
            if (_audio.IsLoading && _currentTrack != null && track != null && _audio.LoadingTrackId == track.Id)
            {
                _playerSignalPath.Text = "BUFFERING STREAM...";
                return;
            }
            _hasUserStartedPlayback = true;
            SetCurrentTrackDisplay(track, queueIndex, true);
            StemMode playbackStemMode = (track.IsLiveStream || track.IsDirectStream)
                ? StemMode.Original : (StemMode)_settings.StemMode;
            _audio.LoadAndPlayAsync(track, playbackStemMode, 0);
            if (_videoWindow != null && _videoWindow.IsVisible) _videoWindow.SetTrack(track);
            track.TimesPlayed = Math.Max(0, track.TimesPlayed) + 1;
            track.LastPlayedUtc = DateTime.UtcNow.ToString("o");
            LibraryStore.RecordRecent(_library, track);
            _settings.TotalTracksPlayed++;
            SettingsStore.Save(_settings);

            SyncPlayPauseVisuals(true);
            EnsureActiveTimers(true);
            UpdateActiveRowVisuals();
            RefreshSuggestedTracks();
        }

        private void PreloadUpcomingTrack()
        {
            if (_settings.GameSafeMode || _playQueue == null || _playQueue.Count <= 1 || _queueIndex < 0 || _repeat == RepeatMode.One) return;
            var batch = new List<Track>();
            int count = Math.Min(3, _playQueue.Count - 1);
            for (int offset = 1; offset <= count; offset++)
            {
                int idx = (_queueIndex + offset) % _playQueue.Count;
                var candidate = _playQueue[idx];
                if (candidate != null && (_currentTrack == null || candidate.Id != _currentTrack.Id))
                {
                    batch.Add(candidate);
                }
            }
            if (batch.Count > 0) _audio.PreloadTracksAsync(batch);
        }

        private void CyclePlaybackSpeed()
        {
            int idx = 1;
            double bestDiff = double.MaxValue;
            for (int i = 0; i < SpeedSteps.Length; i++)
            {
                double diff = Math.Abs(SpeedSteps[i] - _settings.PlaybackSpeed);
                if (diff < bestDiff) { bestDiff = diff; idx = i; }
            }
            double next = SpeedSteps[(idx + 1) % SpeedSteps.Length];
            _settings.PlaybackSpeed = next;
            _audio.SpeedRatio = next;
            SettingsStore.Save(_settings);
            SyncSpeedControls();
            ShowToast("Speed " + FormatSpeedLabel(next));
        }

        private void SyncSpeedControls()
        {
            bool boosted = Math.Abs(_settings.PlaybackSpeed - 1.0) > 0.01;
            string lbl = FormatSpeedLabel(_settings.PlaybackSpeed);
            foreach (var btn in new[] { _btnSpeedPill, _miniSpeedBtn })
            {
                if (btn == null) continue;
                btn.Content = lbl;
                btn.Foreground = boosted ? (Brush)WpfTheme.AccentForegroundBrush : WpfTheme.TextSecondaryBrush;
                btn.Background = boosted ? (Brush)WpfTheme.AccentBrush : WpfTheme.SubtlePillBrush;
                btn.Style = boosted ? _cachedActionAccentStyle : _cachedActionPillStyle;
            }
        }

        private void SyncPinControls()
        {
            if (_miniPinIcon != null)
            {
                _miniPinIcon.Stroke = _settings.MiniPlayerAlwaysOnTop ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.TextMutedBrush;
            }
            if (_btnMiniPin != null)
            {
                _btnMiniPin.ToolTip = _settings.MiniPlayerAlwaysOnTop ? "Pinned Above Windows (Click to Unpin)" : "Pin HUD Above Windows";
            }
        }

        private static string FormatSpeedLabel(double spd)
        {
            if (Math.Abs(spd - 1.25) < 0.01) return "1.25x";
            if (Math.Abs(spd - 0.75) < 0.01) return "0.75x";
            return string.Format("{0:0.0}x", spd);
        }

        private void SyncMiniHudAdaptiveLayout(double w, double h)
        {
            if (_miniHudRoot == null) return;
            bool compact = w < 350;
            bool wide = w >= 450;
            bool tall = h >= 156;

            if (_miniArtGlow != null && _miniArtFrame != null)
            {
                double artSize = wide ? (tall ? 58 : 52) : (compact ? 40 : 46);
                _miniArtGlow.Width = artSize + 4;
                _miniArtGlow.Height = artSize + 4;
                _miniArtFrame.Width = artSize;
                _miniArtFrame.Height = artSize;
            }
            if (_miniTitle != null)
            {
                _miniTitle.FontSize = wide ? 14.5 : (compact ? 12.2 : 13.0);
                _miniTitle.MaxWidth = Math.Max(110, w - (wide ? 238 : (compact ? 175 : 205)));
            }
            if (_miniArtist != null)
            {
                _miniArtist.FontSize = wide ? 12 : 11;
                _miniArtist.MaxWidth = Math.Max(110, w - (wide ? 238 : (compact ? 175 : 205)));
            }
            if (_miniLyricText != null)
            {
                _miniLyricText.FontSize = wide ? 10.5 : 9.8;
                _miniLyricText.MaxWidth = Math.Max(110, w - (wide ? 238 : (compact ? 175 : 205)));
            }
            if (_miniSpeedBtn != null) _miniSpeedBtn.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            if (_miniEqCluster != null) _miniEqCluster.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            if (_miniStemsCol != null) _miniStemsCol.Width = new GridLength(wide ? 156 : (compact ? 108 : 124));
            if (_miniPlayBtn != null)
            {
                double pSize = wide ? 36 : 32;
                _miniPlayBtn.Width = pSize;
                _miniPlayBtn.Height = pSize;
            }
            if (_consoleDeck != null && _isMiniMode)
            {
                _consoleDeck.Padding = wide ? new Thickness(16, 11, 16, 11) : new Thickness(12, 8, 12, 8);
                _consoleDeck.BorderBrush = WpfTheme.GlowHaloBrush;
                _consoleDeck.BorderThickness = new Thickness(1.2);
            }
        }

        private void ToggleMiniMode()
        {
            if (_toastTimer != null) _toastTimer.Stop();
            if (_toastBorder != null) { _toastBorder.Visibility = Visibility.Collapsed; _toastBorder.Opacity = 0; }
            if (!_isMiniMode)
            {
                _isMiniMode = true;
                _savedWindowState = WindowState;
                if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
                _savedWidth = Width;
                _savedHeight = Height;
                _savedLeft = Left;
                _savedTop = Top;

                _topSplitGrid.Visibility = Visibility.Collapsed;
                _shellGrid.RowDefinitions[0].Height = new GridLength(0);
                _shellGrid.RowDefinitions[1].Height = new GridLength(1, GridUnitType.Star);
                _consoleDeck.Margin = new Thickness(0);
                _consoleDeck.Padding = new Thickness(12, 8, 12, 8);
                _consoleDeck.CornerRadius = new CornerRadius(20);
                _consoleMainGrid.Visibility = Visibility.Collapsed;
                _miniHudRoot.Visibility = Visibility.Visible;

                ResizeMode = _settings.MiniHudResizable ? ResizeMode.CanResizeWithGrip : ResizeMode.NoResize;
                MinWidth = 310;
                MinHeight = 124;
                MaxWidth = 680;
                MaxHeight = 240;
                double targetW = Math.Max(310, Math.Min(680, _settings.MiniHudWidth > 0 ? _settings.MiniHudWidth : 360));
                double targetH = Math.Max(124, Math.Min(240, _settings.MiniHudHeight > 0 ? _settings.MiniHudHeight : 138));
                Width = targetW;
                Height = targetH;
                Topmost = _settings.MiniPlayerAlwaysOnTop;
                SyncPinControls();
                SyncMiniHudAdaptiveLayout(targetW, targetH);
                SyncAllStemGliders(_settings.StemMode);
                CompactMemory(8);
            }
            else
            {
                _isMiniMode = false;
                Topmost = false;
                _miniHudRoot.Visibility = Visibility.Collapsed;
                _consoleMainGrid.Visibility = Visibility.Visible;
                _consoleDeck.Margin = new Thickness(10, 4, 10, 10);
                _consoleDeck.Padding = new Thickness(18, 10, 18, 10);
                _consoleDeck.CornerRadius = new CornerRadius(18);
                _consoleDeck.BorderBrush = WpfTheme.HairlineBrush;
                _consoleDeck.BorderThickness = new Thickness(WpfTheme.IsLightTheme ? 1 : 0);
                _topSplitGrid.Visibility = Visibility.Visible;
                _shellGrid.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
                _shellGrid.RowDefinitions[1].Height = GridLength.Auto;

                MaxWidth = double.PositiveInfinity;
                MaxHeight = double.PositiveInfinity;
                MinWidth = 960;
                MinHeight = 640;
                ResizeMode = ResizeMode.CanResizeWithGrip;
                Width = _savedWidth;
                Height = _savedHeight;
                Left = _savedLeft;
                Top = _savedTop;
                WindowState = _savedWindowState;
            }
            if (CanAnimate)
            {
                var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
                _rootRevealScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                _rootRevealScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                _rootShell.BeginAnimation(OpacityProperty, new DoubleAnimation(0.55, _settings.WindowOpacity, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            }
        }

        private void SetCurrentTrackDisplay(Track track, int queueIndex, bool animate)
        {
            _currentTrack = track;
            _queueIndex = queueIndex;
            _activeLyricIndex = -1;
            DiscordRichPresenceService.Update(track, false);

            var art = WpfArtGenerator.GetHdTrackArt(track);
            _playerArtImage.Source = art;
            _miniArtImage.Source = art;
            if (_miniBgWashImg != null) _miniBgWashImg.Source = art;
            var pal = WpfArtGenerator.ExtractAmbientPalette(art);
            ApplyStaticAmbientBrush(pal.Item1, pal.Item2);

            if (animate && CanAnimate)
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                var artSpring = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                artSpring.KeyFrames.Add(new EasingDoubleKeyFrame(0.84, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                artSpring.KeyFrames.Add(new EasingDoubleKeyFrame(1.04, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180)), ease));
                artSpring.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320)), ease));
                _playerArtScale.BeginAnimation(ScaleTransform.ScaleXProperty, artSpring);
                _playerArtScale.BeginAnimation(ScaleTransform.ScaleYProperty, artSpring);

                var metaEase = new QuinticEase { EasingMode = EasingMode.EaseOut };
                _playerMetaSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = metaEase, FillBehavior = FillBehavior.Stop });

                if (_miniArtSpring != null)
                {
                    _miniArtSpring.BeginAnimation(ScaleTransform.ScaleXProperty, artSpring);
                    _miniArtSpring.BeginAnimation(ScaleTransform.ScaleYProperty, artSpring);
                }
                if (_miniMetaSlide != null)
                {
                    _miniMetaSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = metaEase, FillBehavior = FillBehavior.Stop });
                }
            }

            if (!string.IsNullOrEmpty(track.ArtworkUrl) && OnlineSearchService.GetCachedHdArtwork(track.ArtworkUrl) == null)
            {
                OnlineSearchService.LoadHdArtworkForTarget(track.ArtworkUrl, bmp =>
                {
                    var dynamicPal = WpfArtGenerator.ExtractAmbientPalette(bmp);
                    Dispatcher.BeginInvoke((Action)(() =>
                    {
                        if (_currentTrack == track)
                        {
                            SetImageWithFade(_playerArtImage, bmp);
                            SetImageWithFade(_miniArtImage, bmp);
                            if (_miniBgWashImg != null) _miniBgWashImg.Source = bmp;
                            ApplyStaticAmbientBrush(dynamicPal.Item1, dynamicPal.Item2);
                        }
                    }));
                });
            }
            else if (string.IsNullOrWhiteSpace(track.ArtworkUrl))
            {
                OnlineSearchService.ResolveArtworkForTrackAsync(track, url =>
                {
                    if (string.IsNullOrWhiteSpace(url)) return;
                    Dispatcher.BeginInvoke((Action)(() =>
                    {
                        if (_currentTrack != track) return;
                        track.ArtworkUrl = url;
                        if (_library != null && _library.Tracks != null && _library.Tracks.Contains(track))
                            LibraryStore.Save(_library);
                        DiscordRichPresenceService.Update(track, _audio != null && _audio.IsPlaying);
                        OnlineSearchService.LoadHdArtworkForTarget(url, bmp =>
                        {
                            var dynamicPal = WpfArtGenerator.ExtractAmbientPalette(bmp);
                            Dispatcher.BeginInvoke((Action)(() =>
                            {
                                if (_currentTrack == track)
                                {
                                    SetImageWithFade(_playerArtImage, bmp);
                                    SetImageWithFade(_miniArtImage, bmp);
                                    if (_miniBgWashImg != null) _miniBgWashImg.Source = bmp;
                                    ApplyStaticAmbientBrush(dynamicPal.Item1, dynamicPal.Item2);
                                }
                            }));
                        });
                    }));
                });
            }

            _playerSignalPath.Text = track.IsOnline ? "LOADING STREAM..." : "LOCAL AUDIO";
            _playerTitle.Text = track.Title;
            _playerArtist.Text = track.Artist;
            _miniTitle.Text = track.Title;
            _miniArtist.Text = track.Artist;
            _miniLyricText.Text = string.Format("{0}  \u2022  {1}", track.Artist, track.Album);
            SyncLikeVisuals(track);
            SyncSeekProgress(0, 0, track.DurationSeconds);

            if (_settings.AutoFetchVocals)
            {
                int lSeq = ++_lyricsSeq;
                _currentLyrics = null;
                _isLoadingLyrics = true;
                LyricsService.FetchLyricsAsync(track, res =>
                {
                    Dispatcher.BeginInvoke((Action)(() =>
                    {
                        if (lSeq != _lyricsSeq) return;
                        _isLoadingLyrics = false;
                        _currentLyrics = res;
                        if (_viewMode == ViewMode.Vocals) RenderStage(false);
                        UpdateSyncedLyricHighlight();
                    }));
                });
            }
        }

        private static void SetIconPathData(System.Windows.Shapes.Path p, string pathData, Brush brush, bool filled)
        {
            if (p == null) return;
            p.Data = VesperIcons.GetGeometry(pathData);
            SetIconBrushAndFill(p, brush, filled);
        }

        private static void SetIconBrushAndFill(System.Windows.Shapes.Path p, Brush brush, bool filled)
        {
            if (p == null) return;
            p.Fill = filled ? brush : Brushes.Transparent;
            p.Stroke = filled ? null : brush;
            p.StrokeThickness = filled ? 0 : 1.9;
        }

        private void SyncPlayPauseVisuals(bool playing)
        {
            string iconPath = playing ? VesperIcons.PauseFill : VesperIcons.PlayFill;
            SetIconPathData(_playPauseIcon, iconPath, WpfTheme.AccentForegroundBrush, true);
            SetIconPathData(_miniPlayIcon, iconPath, WpfTheme.AccentForegroundBrush, true);
            if (_playPauseIcon != null) _playPauseIcon.Margin = playing ? new Thickness(0) : new Thickness(2.0, 0, 0, 0);
            if (_miniPlayIcon != null) _miniPlayIcon.Margin = playing ? new Thickness(0) : new Thickness(1.5, 0, 0, 0);
            if (_miniLiveDot != null)
            {
                _miniLiveDot.Fill = playing ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.TextMutedBrush;
                if (playing && CanAnimate)
                {
                    var pulse = new DoubleAnimation(0.42, 1.0, TimeSpan.FromMilliseconds(720))
                    {
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever
                    };
                    _miniLiveDot.BeginAnimation(OpacityProperty, pulse);
                }
                else
                {
                    _miniLiveDot.BeginAnimation(OpacityProperty, null);
                    _miniLiveDot.Opacity = playing ? 1.0 : 0.35;
                }
            }
            if (_playerArtHalo != null)
            {
                _playerArtHalo.BorderBrush = playing ? (Brush)WpfTheme.GlowHaloBrush : Brushes.Transparent;
            }
            if (_miniArtGlow != null)
            {
                _miniArtGlow.BorderBrush = playing ? (Brush)WpfTheme.GlowHaloBrush : WpfTheme.HairlineBrush;
            }
            if (_tbPlayPause != null)
            {
                _tbPlayPause.Description = playing ? "Pause" : "Play";
                _tbPlayPause.ImageSource = playing ? _tbPauseImg : _tbPlayImg;
            }
            if (TaskbarItemInfo != null)
            {
                TaskbarItemInfo.ProgressState = _currentTrack == null
                    ? TaskbarItemProgressState.None
                    : (playing ? TaskbarItemProgressState.Normal : TaskbarItemProgressState.Paused);
            }
        }

        private void SyncLikeVisuals(Track track)
        {
            if (track == null) return;
            Brush fg = track.IsLiked ? (Brush)WpfTheme.HeartCrimsonBrush : WpfTheme.TextMutedBrush;
            SetIconBrushAndFill(_playerLikeIcon, fg, track.IsLiked);
            SetIconBrushAndFill(_miniLikeIcon, fg, track.IsLiked);
        }

        private void SyncSeekProgress(double ratio, int posSec, int durSec)
        {
                double clamped = Math.Max(0, Math.Min(1, ratio));
                if (_seekSlider != null) _seekSlider.Value = clamped;
                if (_miniSeekSlider != null) _miniSeekSlider.Value = clamped;
                string el = FormatTime(posSec);
                string tot = FormatTime(durSec);
                if (_lblElapsed != null) _lblElapsed.Text = el;
                if (_lblTotal != null) _lblTotal.Text = tot;
                if (_miniElapsed != null) _miniElapsed.Text = el;
                if (_miniTotal != null) _miniTotal.Text = tot;
                if (TaskbarItemInfo != null && _currentTrack != null)
                {
                    TaskbarItemInfo.ProgressValue = clamped;
                }
        }

        private void EnsureActiveTimers(bool active)
        {
            if (active)
            {
                if (!_playbackTimer.IsEnabled) _playbackTimer.Start();
                if (!_settings.GameSafeMode && WindowState != WindowState.Minimized && !_vizTimer.IsEnabled) _vizTimer.Start();
            }
        }

        private void TogglePlayPause()
        {
            if (_currentTrack == null && _playQueue.Count > 0) { PlayTrackAt(0); return; }
            if (_audio.IsLoading && _currentTrack != null && _audio.LoadingTrackId == _currentTrack.Id)
            {
                _playerSignalPath.Text = "BUFFERING STREAM...";
                ShowToast("Loading stream \u2014 almost ready...");
                return;
            }
            if (!_audio.IsPlaying && _audio.GetDurationSeconds() <= 0 && _currentTrack != null) { PlayTrackAt(Math.Max(0, _queueIndex)); return; }

            _audio.TogglePlayPause();
            bool playing = _audio.IsPlaying;
            SyncPlayPauseVisuals(playing);
            // Keep Discord Rich Presence synchronized for manual pause/resume,
            // not only when a stream first opens or a track changes.
            DiscordRichPresenceService.Update(_currentTrack, playing);
            if (CanAnimate)
            {
                var ease = new BackEase { Amplitude = 0.55, EasingMode = EasingMode.EaseOut };
                var pulse = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                pulse.KeyFrames.Add(new EasingDoubleKeyFrame(0.90, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.08, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120)), ease));
                pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(240)), ease));
                foreach (var b in new[] { _btnPlayPause, _miniPlayBtn })
                {
                    if (b == null) continue;
                    var sc = new ScaleTransform(1.0, 1.0);
                    b.RenderTransformOrigin = new Point(0.5, 0.5);
                    b.RenderTransform = sc;
                    sc.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
                    sc.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
                }
            }
            EnsureActiveTimers(playing);
            if (!playing) _playbackTimer.Stop();
            UpdateActiveRowVisuals();
        }

        private void PlayNext(bool manual)
        {
            if (_playQueue == null || _playQueue.Count == 0)
            {
                // Queue empty — refill from feed and auto-continue
                if (!manual && _settings.AutoPlayNext && _feedTracks != null && _feedTracks.Count > 0)
                {
                    _playQueue = new List<Track>(_feedTracks);
                    PlayTrackAt(0);
                }
                else
                {
                    SyncPlayPauseVisuals(false);
                    _playbackTimer.Stop();
                    UpdateActiveRowVisuals();
                }
                return;
            }
            if (!manual && _repeat == RepeatMode.One) { PlayTrackAt(_queueIndex); return; }

            int nextIdx;
            if (_shuffle && _playQueue.Count > 1)
            {
                // Avoid repeating the same track in shuffle
                int candidate = _rng.Next(_playQueue.Count);
                if (_playQueue.Count > 1 && candidate == _queueIndex) candidate = (candidate + 1) % _playQueue.Count;
                nextIdx = candidate;
            }
            else
            {
                nextIdx = _queueIndex + 1;
                if (nextIdx >= _playQueue.Count)
                {
                    if (_repeat == RepeatMode.All || manual)
                    {
                        nextIdx = 0;
                    }
                    else if (!manual && _settings.AutoPlayNext && _feedTracks != null && _feedTracks.Count > 0)
                    {
                        // End of queue — seamlessly continue with fresh feed
                        _playQueue = new List<Track>(_feedTracks);
                        int startIdx = (_currentTrack != null && _feedTracks.Count > 1 && _feedTracks[0].Id == _currentTrack.Id) ? 1 : 0;
                        PlayTrackAt(startIdx);
                        ShowToast("Continuing with Discover feed...");
                        return;
                    }
                    else
                    {
                        SyncPlayPauseVisuals(false);
                        _playbackTimer.Stop();
                        UpdateActiveRowVisuals();
                        return;
                    }
                }
            }
            PlayTrackAt(nextIdx);
        }

        private void PlayPrevious()
        {
            if (_playQueue == null || _playQueue.Count == 0) return;
            if (_audio.GetPositionSeconds() > 3.0) { SeekAbsolute(0); return; }
            PlayTrackAt((_queueIndex - 1 + _playQueue.Count) % _playQueue.Count);
        }

        private void ToggleLike(Track track)
        {
            track.IsLiked = !track.IsLiked;
            if (track.IsLiked && !_library.Tracks.Any(t => t.Id == track.Id)) _library.Tracks.Insert(0, track);

            var liked = _library.Playlists.FirstOrDefault(p => p.Id == "liked");
            if (liked != null)
            {
                if (track.IsLiked && !liked.TrackIds.Contains(track.Id)) liked.TrackIds.Add(track.Id);
                else if (!track.IsLiked) liked.TrackIds.Remove(track.Id);
            }
            if (_currentTrack != null && _currentTrack.Id == track.Id) SyncLikeVisuals(track);
            LibraryStore.Save(_library);
            UpdateActiveRowVisuals();
            if (track.IsLiked)
            {
                if (_currentTrack != null && _currentTrack.Id == track.Id)
                {
                    PlayHeartWiggle(_playerLikeIcon);
                    PlayHeartWiggle(_miniLikeIcon);
                }
                foreach (var rr in _renderedRows)
                {
                    if (rr.Track != null && rr.Track.Id == track.Id) PlayHeartWiggle(rr.HeartIcon);
                }
            }
            ShowToast(track.IsLiked ? "Saved to Liked Tracks" : "Removed from Liked Tracks");
        }

        private void ApplyVolumeFromSlider(double ratio)
        {
            if (_isSyncingVolumeUi) return;
            _isSyncingVolumeUi = true;
            try
            {
                double clamped = Math.Max(0.0, Math.Min(1.0, ratio));
                int volPct = (int)Math.Round(clamped * 100.0);
                _audio.Volume = volPct;
                _settings.Volume = volPct;
                if (_lblVolumePct != null) _lblVolumePct.Text = volPct + "%";
                if (_volSlider != null && Math.Abs(_volSlider.Value - clamped) > 0.005) _volSlider.Value = clamped;
                string iconPath = volPct == 0 ? VesperIcons.VolumeMute : VesperIcons.VolumeHigh;
                SetIconPathData(_muteIcon, iconPath, WpfTheme.TextMutedBrush, false);
                SetIconPathData(_miniMuteIcon, iconPath, WpfTheme.TextMutedBrush, false);
            }
            finally
            {
                _isSyncingVolumeUi = false;
            }
        }

        private void ToggleMute()
        {
            if (_audio.Volume > 0)
            {
                _lastVolumeBeforeMute = _audio.Volume;
                _volSlider.Value = 0;
            }
            else
            {
                int restore = _lastVolumeBeforeMute > 0 ? _lastVolumeBeforeMute : 80;
                _volSlider.Value = restore / 100.0;
            }
            ApplyVolumeFromSlider(_volSlider.Value);
            SettingsStore.Save(_settings);
            ShowToast(_audio.Volume == 0 ? "Audio muted" : string.Format("Volume {0}%", _audio.Volume));
        }

        private void UpdateTransportGlyphs()
        {
            Brush shufBrush = _shuffle ? (Brush)WpfTheme.LinkAccentBrush : WpfTheme.TextMutedBrush;
            Brush repBrush = _repeat == RepeatMode.Off ? (Brush)WpfTheme.TextMutedBrush : WpfTheme.LinkAccentBrush;
            SetIconBrushAndFill(_shuffleIcon, shufBrush, false);
            SetIconBrushAndFill(_miniShuffleIcon, shufBrush, false);
            SetIconBrushAndFill(_repeatIcon, repBrush, false);
            SetIconBrushAndFill(_miniRepeatIcon, repBrush, false);
        }

        private void OnPlaybackTick(object sender, EventArgs e)
        {
            if (_currentTrack == null || !_audio.IsPlaying) return;
            _listeningTickCount++;
            if (_listeningTickCount >= 4)
            {
                _listeningTickCount = 0;
                _settings.TotalSecondsListened++;
            }
            if (_isDraggingSeek) return;

            double pos = _audio.GetPositionSeconds();
            double dur = _audio.GetDurationSeconds();
            if (dur <= 0) dur = _currentTrack.DurationSeconds;
            if (dur > 0) SyncSeekProgress(pos / dur, (int)pos, (int)dur);
            if (_viewMode == ViewMode.Vocals || _isMiniMode) UpdateSyncedLyricHighlight(pos);
        }

        private void UpdateSyncedLyricHighlight(double? overridePos = null)
        {
            if (_currentLyrics == null || !_currentLyrics.HasSynced || _currentLyrics.Lines.Count == 0) return;
            double pos = overridePos ?? _audio.GetPositionSeconds();

            double lyricTime = pos - (_settings.LyricsOffsetMs / 1000.0);
            int active = -1;
            for (int i = 0; i < _currentLyrics.Lines.Count; i++)
            {
                if (_currentLyrics.Lines[i].TimeSeconds <= lyricTime + 0.25) active = i;
                else break;
            }
            if (active == _activeLyricIndex)
            {
                UpdateActiveLyricWord(active, lyricTime);
                return;
            }
            _activeLyricIndex = active;
            UpdateActiveLyricWord(active, lyricTime);

            if (_miniLyricText != null)
            {
                _miniLyricText.Text = active >= 0 ? _currentLyrics.Lines[active].Text : (_currentTrack != null ? _currentTrack.Artist : "Synced Vocals");
                if (_isMiniMode && CanAnimate)
                {
                    _miniLyricText.BeginAnimation(OpacityProperty, new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(220)) { FillBehavior = FillBehavior.Stop });
                }
            }

            if (_lyricLineBlocks.Count == 0) return;
            var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
            for (int i = 0; i < _lyricLineBlocks.Count; i++)
            {
                var tb = _lyricLineBlocks[i];
                var tr = _lyricTransforms[i];
                var sc = i < _lyricScales.Count ? _lyricScales[i] : null;
                if (i == active)
                {
                    tb.Foreground = WpfTheme.IsLightTheme ? (Brush)WpfTheme.AccentBrush : WpfTheme.TextPrimaryBrush;
                    if (CanAnimate)
                    {
                        tb.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                        tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(14.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                        if (sc != null)
                        {
                            sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.045, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                            sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.045, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
                        }
                    }
                    else
                    {
                        tb.BeginAnimation(OpacityProperty, null);
                        tb.Opacity = 1.0;
                        tr.BeginAnimation(TranslateTransform.XProperty, null);
                        tr.X = 14.0;
                        if (sc != null) { sc.BeginAnimation(ScaleTransform.ScaleXProperty, null); sc.BeginAnimation(ScaleTransform.ScaleYProperty, null); sc.ScaleX = 1.045; sc.ScaleY = 1.045; }
                    }
                    tb.BringIntoView();
                }
                else
                {
                    int dist = Math.Abs(i - active);
                    double targetOp = dist == 1 ? 0.58 : (i < active ? 0.36 : 0.24);
                    tb.Foreground = i < active ? WpfTheme.TextSecondaryBrush : WpfTheme.TextMutedBrush;
                    if (i < _lyricWordRuns.Count)
                    {
                        foreach (var run in _lyricWordRuns[i]) run.Foreground = WpfTheme.TextMutedBrush;
                    }
                    tb.BeginAnimation(OpacityProperty, null);
                    tb.Opacity = targetOp;
                    tr.BeginAnimation(TranslateTransform.XProperty, null);
                    tr.X = 0.0;
                    if (sc != null)
                    {
                        sc.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                        sc.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                        sc.ScaleX = 1.0;
                        sc.ScaleY = 1.0;
                    }
                }
            }
        }

        private void UpdateActiveLyricWord(int activeLine, double lyricTime)
        {
            if (activeLine < 0 || activeLine >= _currentLyrics.Lines.Count ||
                activeLine >= _lyricWordRuns.Count) return;

            var line = _currentLyrics.Lines[activeLine];
            var runs = _lyricWordRuns[activeLine];
            if (line.Words == null || line.Words.Count == 0 || runs.Count != line.Words.Count) return;

            int activeWord = -1;
            for (int i = 0; i < line.Words.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(line.Words[i].Text) && line.Words[i].TimeSeconds <= lyricTime) activeWord = i;
                else if (line.Words[i].TimeSeconds > lyricTime) break;
            }

            for (int i = 0; i < runs.Count; i++)
            {
                bool isWord = !string.IsNullOrWhiteSpace(line.Words[i].Text);
                runs[i].Foreground = isWord && i == activeWord
                    ? (WpfTheme.IsLightTheme ? (Brush)WpfTheme.AccentBrush : WpfTheme.TextPrimaryBrush)
                    : (Brush)WpfTheme.TextMutedBrush;
            }
        }

        private void OnVizTick(object sender, EventArgs e)
        {
            bool active = _audio.IsPlaying;
            bool settled = true;
            double pos = active ? _audio.GetPositionSeconds() : 0.0;
            double tickPhase = Environment.TickCount * 0.0065 + pos * 2.4;
            double[] freqs = { 1.1, 1.7, 2.3, 1.9, 2.7, 1.4, 2.1, 1.6 };
            double[] weights = { 0.65, 0.88, 1.0, 0.86, 0.62, 0.92, 0.74, 0.54 };
            for (int i = 0; i < 8; i++)
            {
                double wave = 0.5 + 0.32 * Math.Sin(tickPhase * freqs[i] + i * 0.95) + 0.18 * Math.Cos(tickPhase * (freqs[i] * 0.6) - i);
                double target = active ? Math.Max(0.18, Math.Min(1.0, wave * weights[i] + _rng.NextDouble() * 0.12)) : 0.14;
                double delta = target - _eqLevels[i];
                _eqLevels[i] += delta * (delta > 0 ? 0.45 : 0.24);
                if (Math.Abs(delta) > 0.015) settled = false;
                if (i < 5 && _eqScales[i] != null) _eqScales[i].ScaleY = _eqLevels[i];
                if (i < 5 && _miniEqScales[i] != null) _miniEqScales[i].ScaleY = _eqLevels[i];
                if (_cinemaEqScales[i] != null) _cinemaEqScales[i].ScaleY = _eqLevels[i];
            }
            if (_isMiniMode && _miniLiveDot != null)
            {
                _miniLiveDot.Opacity = active ? (0.45 + _eqLevels[2] * 0.55) : 0.35;
            }
            if (!active && settled) _vizTimer.Stop();
        }

        private void ChooseSyncedVideo(Track track)
        {
            if (track == null) return;
            var dialog = new OpenFileDialog
            {
                Title = "Choose a music video for " + (track.Title ?? "this track"),
                Filter = "Video files|*.mp4;*.m4v;*.wmv;*.avi;*.mov;*.mpeg;*.mpg|All files|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true) return;
            track.VideoFilePath = dialog.FileName;
            LibraryStore.Save(_library);
            ShowToast("Synced video assigned");
            if (_currentTrack != null && _currentTrack.Id == track.Id) OpenSyncedVideo(track);
        }

        private void OpenSyncedVideo(Track track)
        {
            if (track == null || string.IsNullOrWhiteSpace(track.VideoFilePath) || !File.Exists(track.VideoFilePath))
            {
                ShowToast("Assign an existing local video file first");
                return;
            }
            if (_videoWindow == null)
            {
                _videoWindow = new VideoSyncWindow(() => _audio.GetPositionSeconds(), () => _audio.IsPlaying);
                _videoWindow.Closed += (s, e) => _videoWindow = null;
                _videoWindow.Owner = this;
                _videoWindow.Show();
            }
            else if (!_videoWindow.IsVisible)
            {
                _videoWindow.Owner = this;
                _videoWindow.Show();
            }
            _videoWindow.SetTrack(track);
            _videoWindow.Activate();
        }

        private string FormatLastPlayed(string value)
        {
            DateTime played;
            if (!DateTime.TryParse(value, null, System.Globalization.DateTimeStyles.RoundtripKind, out played))
                return "unknown";
            TimeSpan age = DateTime.UtcNow - played.ToUniversalTime();
            if (age.TotalMinutes < 1) return "just now";
            if (age.TotalHours < 1) return Math.Max(1, (int)age.TotalMinutes) + " min ago";
            if (age.TotalDays < 1) return Math.Max(1, (int)age.TotalHours) + " hr ago";
            if (age.TotalDays < 30) return Math.Max(1, (int)age.TotalDays) + " days ago";
            return played.ToLocalTime().ToString("MMM d, yyyy");
        }

        private void ShowTrackContextMenu(FrameworkElement target, Track track, List<Track> list, int idx)
        {
            var menu = new ContextMenu();
            var playItem = new MenuItem { Header = "Play Now" };
            playItem.Click += (s, e) => { _playQueue = new List<Track>(list); PlayTrackAt(idx); };
            menu.Items.Add(playItem);

            var nextItem = new MenuItem { Header = "Play Next in Queue" };
            nextItem.Click += (s, e) =>
            {
                _playQueue.Insert(Math.Min(_playQueue.Count, Math.Max(0, _queueIndex + 1)), track);
                PreloadUpcomingTrack();
                ShowToast("Queued next");
            };
            menu.Items.Add(nextItem);

            var stemMenu = new MenuItem { Header = "Play With Vocal Separation" };
            var mOrig = new MenuItem { Header = "Original Mix" };
            mOrig.Click += (s, e) => { _settings.StemMode = (int)StemMode.Original; _playQueue = new List<Track>(list); PlayTrackAt(idx); };
            var mVoc = new MenuItem { Header = "Vocals Focus" };
            mVoc.Click += (s, e) => { _settings.StemMode = (int)StemMode.VocalsFocus; _playQueue = new List<Track>(list); PlayTrackAt(idx); };
            var mInst = new MenuItem { Header = "Instrumental (Karaoke)" };
            mInst.Click += (s, e) => { _settings.StemMode = (int)StemMode.Instrumental; _playQueue = new List<Track>(list); PlayTrackAt(idx); };
            stemMenu.Items.Add(mOrig);
            stemMenu.Items.Add(mVoc);
            stemMenu.Items.Add(mInst);
            menu.Items.Add(stemMenu);

            var vocalsItem = new MenuItem { Header = "Open Cinema Vocals" };
            vocalsItem.Click += (s, e) => { _playQueue = new List<Track>(list); PlayTrackAt(idx); SwitchView(ViewMode.Vocals); };
            menu.Items.Add(vocalsItem);

            if (!string.IsNullOrWhiteSpace(track.Artist))
            {
                string creatorArtist = track.Artist;
                string creatorArt = track.ArtworkUrl;
                var creatorItem = new MenuItem { Header = "View Creator: " + creatorArtist };
                creatorItem.Click += (s, e) => OpenCreatorProfile(creatorArtist, creatorArt);
                menu.Items.Add(creatorItem);
            }

            var addMenu = new MenuItem { Header = "Add to Mix" };
            foreach (var pl in _library.Playlists.Where(p => !p.IsSystem))
            {
                var targetPl = pl;
                var sub = new MenuItem { Header = pl.Name };
                sub.Click += (s, e) => AddTrackToPlaylist(track, targetPl);
                addMenu.Items.Add(sub);
            }
            menu.Items.Add(addMenu);

            var likeItem = new MenuItem { Header = track.IsLiked ? "Remove from Liked Tracks" : "Save to Liked Tracks" };
            likeItem.Click += (s, e) => ToggleLike(track);
            menu.Items.Add(likeItem);

            var analysisItem = new MenuItem
            {
                Header = "Analyze Audio & View Waveform",
                IsEnabled = !string.IsNullOrWhiteSpace(track.FilePath) && File.Exists(track.FilePath)
            };
            analysisItem.Click += (s, e) =>
            {
                string localPath = track.FilePath;
                ShowToast("Analyzing local audio...");
                Task.Run(() =>
                {
                    try
                    {
                        var analysis = AudioAnalysisService.Analyze(localPath, 80);
                        const string levels = " ▁▂▃▄▅▆▇█";
                        string waveform = string.Concat(analysis.WaveformPeaks.Select(value =>
                            levels[Math.Max(0, Math.Min(levels.Length - 1, (int)Math.Round(value * (levels.Length - 1))))]));
                        string report = string.Format(
                            "FILE: {0}\nDURATION: {1:mm\\:ss}\nSIZE: {2:F2} MB\nDECODED: {3:N0} Hz · {4} channel(s)\nEST. FILE BITRATE: {5:F0} kbps\nPEAK: {6:F1} dBFS\nRMS: {7:F1} dBFS\nCREST FACTOR: {8:F1} dB\n\nWAVEFORM PREVIEW\n{9}\n\nPeak/RMS values are signal measurements, not a subjective quality grade.",
                            analysis.FileName, analysis.Duration, analysis.FileSizeBytes / (1024.0 * 1024.0),
                            analysis.SampleRate, analysis.Channels, analysis.EstimatedBitrateKbps,
                            analysis.PeakDbfs, analysis.RmsDbfs, analysis.CrestFactorDb, waveform);
                        Dispatcher.BeginInvoke((Action)(() =>
                            MessageBox.Show(this, report, "Wicked Music Audio Analysis", MessageBoxButton.OK, MessageBoxImage.Information)));
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.BeginInvoke((Action)(() => ShowToast("Audio analysis failed: " + ex.Message)));
                    }
                });
            };
            menu.Items.Add(analysisItem);

            var editTagsItem = new MenuItem { Header = "Edit Library Tags..." };
            editTagsItem.Click += (s, e) => EditLibraryTags(track);
            menu.Items.Add(editTagsItem);
            var musicBrainzItem = new MenuItem { Header = "Find MusicBrainz Match..." };
            musicBrainzItem.Click += (s, e) => LookupMusicBrainz(track);
            menu.Items.Add(musicBrainzItem);

            var videoItem = new MenuItem { Header = "Assign Synced Music Video..." };
            videoItem.Click += (s, e) => ChooseSyncedVideo(track);
            menu.Items.Add(videoItem);

            if (!string.IsNullOrWhiteSpace(track.VideoFilePath))
            {
                var openVideoItem = new MenuItem { Header = "Open Synced Music Video" };
                openVideoItem.Click += (s, e) => OpenSyncedVideo(track);
                menu.Items.Add(openVideoItem);

                var clearVideoItem = new MenuItem { Header = "Remove Synced Music Video" };
                clearVideoItem.Click += (s, e) =>
                {
                    track.VideoFilePath = null;
                    LibraryStore.Save(_library);
                    if (_videoWindow != null && _videoWindow.IsVisible && _currentTrack == track)
                        _videoWindow.SetTrack(track);
                    ShowToast("Synced video removed");
                };
                menu.Items.Add(clearVideoItem);
            }

            var ratingMenu = new MenuItem { Header = "Rate Track" };
            for (int rating = 0; rating <= 5; rating++)
            {
                int selectedRating = rating;
                var ratingItem = new MenuItem
                {
                    Header = rating == 0 ? "Clear rating" : new string('\u2605', rating) + " (" + rating + "/5)",
                    IsCheckable = true,
                    IsChecked = track.UserRating == rating
                };
                ratingItem.Click += (s, e) =>
                {
                    track.UserRating = selectedRating;
                    LibraryStore.Save(_library);
                    ShowToast(selectedRating == 0 ? "Rating cleared" : "Rated " + selectedRating + "/5");
                    if (_viewMode == ViewMode.Discover || _viewMode == ViewMode.Search || _viewMode == ViewMode.PlaylistDetail) RenderStage(false);
                };
                ratingMenu.Items.Add(ratingItem);
            }
            menu.Items.Add(ratingMenu);

            var statsItem = new MenuItem
            {
                Header = "Listening stats: " + Math.Max(0, track.TimesPlayed) + " plays" +
                    (string.IsNullOrWhiteSpace(track.LastPlayedUtc) ? "" : " · Last played " + FormatLastPlayed(track.LastPlayedUtc)),
                IsEnabled = false
            };
            menu.Items.Add(statsItem);

            if (_viewMode == ViewMode.PlaylistDetail && _activePlaylist != null && !_activePlaylist.IsSystem)
            {
                var removeFromMix = new MenuItem { Header = "Remove from this Mix" };
                removeFromMix.Click += (s, e) =>
                {
                    _activePlaylist.TrackIds.Remove(track.Id);
                    LibraryStore.Save(_library);
                    RenderStage(false);
                    ShowToast("Removed from " + _activePlaylist.Name);
                };
                menu.Items.Add(removeFromMix);
            }

            if (_viewMode == ViewMode.Queue)
            {
                var removeFromQueue = new MenuItem { Header = "Remove from Queue" };
                removeFromQueue.Click += (s, e) => RemoveQueueItemAt(idx);
                menu.Items.Add(removeFromQueue);
            }

            menu.Items.Add(new Separator());
            var saveFileItem = new MenuItem { Header = "Save Audio File As..." };
            saveFileItem.Click += (s, e) => SaveTrackToUserLocation(track);
            menu.Items.Add(saveFileItem);

            ApplyMenuStyles(menu);
            target.ContextMenu = menu;
            menu.IsOpen = true;
        }

        private void EditLibraryTags(Track track)
        {
            if (track == null) return;
            string title = PromptInput("Edit Library Tags", "Title:", track.Title ?? string.Empty, "Save");
            if (title == null) return;
            string artist = PromptInput("Edit Library Tags", "Artist:", track.Artist ?? string.Empty, "Save");
            if (artist == null) return;
            string album = PromptInput("Edit Library Tags", "Album:", track.Album ?? string.Empty, "Save");
            if (album == null) return;
            string genre = PromptInput("Edit Library Tags", "Genre:", track.Genre ?? string.Empty, "Save");
            if (genre == null) return;
            string albumArtist = PromptInput("Edit Library Tags", "Album artist:", track.AlbumArtist ?? string.Empty, "Save");
            if (albumArtist == null) return;
            string composer = PromptInput("Edit Library Tags", "Composer:", track.Composer ?? string.Empty, "Save");
            if (composer == null) return;
            string year = PromptInput("Edit Library Tags", "Year:", track.Year > 0 ? track.Year.ToString() : string.Empty, "Save");
            if (year == null) return;
            string trackNumber = PromptInput("Edit Library Tags", "Track number:", track.TrackNumber > 0 ? track.TrackNumber.ToString() : string.Empty, "Save");
            if (trackNumber == null) return;
            string discNumber = PromptInput("Edit Library Tags", "Disc number:", track.DiscNumber > 0 ? track.DiscNumber.ToString() : string.Empty, "Save");
            if (discNumber == null) return;
            string bpm = PromptInput("Edit Library Tags", "BPM:", track.Bpm > 0 ? track.Bpm.ToString() : string.Empty, "Save");
            if (bpm == null) return;
            int parsedNumber;
            track.Title = title.Trim();
            track.Artist = artist.Trim();
            track.Album = album.Trim();
            track.Genre = genre.Trim();
            track.AlbumArtist = albumArtist.Trim();
            track.Composer = composer.Trim();
            track.Year = string.IsNullOrWhiteSpace(year) ? 0 : (int.TryParse(year, out parsedNumber) ? Math.Max(0, Math.Min(9999, parsedNumber)) : track.Year);
            track.TrackNumber = string.IsNullOrWhiteSpace(trackNumber) ? 0 : (int.TryParse(trackNumber, out parsedNumber) ? Math.Max(0, parsedNumber) : track.TrackNumber);
            track.DiscNumber = string.IsNullOrWhiteSpace(discNumber) ? 0 : (int.TryParse(discNumber, out parsedNumber) ? Math.Max(0, parsedNumber) : track.DiscNumber);
            track.Bpm = string.IsNullOrWhiteSpace(bpm) ? 0 : (int.TryParse(bpm, out parsedNumber) ? Math.Max(0, Math.Min(1000, parsedNumber)) : track.Bpm);
            SmartPlaylistService.EnsureDefaults(_library);
            LibraryStore.Save(_library);
            RefreshSidebarMixes();
            if (_viewMode == ViewMode.PlaylistDetail || _viewMode == ViewMode.Playlists) RenderStage(false);
            ShowToast("Library tags saved");
        }

        private void LookupMusicBrainz(Track track)
        {
            if (track == null) return;
            ShowToast("Searching MusicBrainz...");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var matches = MusicBrainzService.SearchRecordings(track.Title, track.Artist);
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    if (matches.Count == 0) { ShowToast("No MusicBrainz matches found"); return; }
                    string listing = string.Join(Environment.NewLine, matches.Select((m, i) =>
                        (i + 1) + ". " + m.Title + " - " + m.Artist +
                        (string.IsNullOrWhiteSpace(m.Release) ? string.Empty : " (" + m.Release + ")") +
                        (string.IsNullOrWhiteSpace(m.Date) ? string.Empty : " [" + m.Date + "]")));
                    MessageBox.Show(this, listing, "MusicBrainz Matches", MessageBoxButton.OK, MessageBoxImage.Information);
                    string choice = PromptInput("Apply MusicBrainz Match", "Enter the match number to apply (blank cancels):", "1", "Apply");
                    int index;
                    if (string.IsNullOrWhiteSpace(choice) || !int.TryParse(choice, out index) || index < 1 || index > matches.Count) return;
                    var selected = matches[index - 1];
                    track.Title = selected.Title;
                    if (!string.IsNullOrWhiteSpace(selected.Artist)) track.Artist = selected.Artist;
                    if (!string.IsNullOrWhiteSpace(selected.Release)) track.Album = selected.Release;
                    track.MusicBrainzRecordingId = selected.Id;
                    LibraryStore.Save(_library);
                    ShowToast("MusicBrainz metadata applied to library");
                    if (_viewMode == ViewMode.Discover || _viewMode == ViewMode.Search || _viewMode == ViewMode.PlaylistDetail) RenderStage(false);
                }));
            });
        }

        private void SaveTrackToUserLocation(Track track)
        {
            if (track == null) return;
            string safeBase = string.Format("{0} - {1}", track.Artist, track.Title);
            foreach (char ch in System.IO.Path.GetInvalidFileNameChars()) safeBase = safeBase.Replace(ch, '_');
            string defaultExt = !string.IsNullOrEmpty(track.FilePath) && File.Exists(track.FilePath)
                ? System.IO.Path.GetExtension(track.FilePath)
                : ".m4a";
            if (string.IsNullOrEmpty(defaultExt)) defaultExt = ".m4a";

            var dlg = new SaveFileDialog
            {
                Title = "Save Audio File As",
                FileName = safeBase + defaultExt,
                Filter = "Audio File (*" + defaultExt + ")|*" + defaultExt + "|All Audio Files (*.m4a;*.mp3;*.wav)|*.m4a;*.mp3;*.wav|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;

            string destPath = dlg.FileName;
            string existing = !string.IsNullOrEmpty(track.FilePath) && File.Exists(track.FilePath)
                ? track.FilePath
                : StreamCache.GetCachedFilePathIfPresent(track);

            if (!string.IsNullOrEmpty(existing) && File.Exists(existing))
            {
                try
                {
                    File.Copy(existing, destPath, true);
                    ShowToast("Audio file saved");
                }
                catch (Exception ex)
                {
                    ShowToast("Save error: " + ex.Message);
                }
                return;
            }

            ShowToast("Downloading audio to save...");
            Task.Run(() =>
            {
                try
                {
                    string cached = StreamCache.DownloadTrackToCache(track);
                    if (!string.IsNullOrEmpty(cached) && File.Exists(cached))
                    {
                        File.Copy(cached, destPath, true);
                        Dispatcher.BeginInvoke((Action)(() => ShowToast("Audio file saved")));
                    }
                    else
                    {
                        Dispatcher.BeginInvoke((Action)(() => ShowToast("Could not fetch audio stream")));
                    }
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke((Action)(() => ShowToast("Save failed: " + ex.Message)));
                }
            });
        }

        private void OnCreatePlaylistClicked(object sender, RoutedEventArgs e)
        {
            string name = PromptInput("Create Mix", "Mix name:", "Vesper Mix #" + _library.Playlists.Count);
            if (string.IsNullOrWhiteSpace(name)) return;

            var pl = new Playlist
            {
                Id = "pl_" + DateTime.UtcNow.Ticks,
                Name = name.Trim(),
                Description = "Custom collection",
                TrackIds = _library.Tracks.Take(3).Select(t => t.Id).ToList()
            };
            _library.Playlists.Add(pl);
            LibraryStore.Save(_library);
            _activePlaylist = pl;
            SwitchView(ViewMode.PlaylistDetail);
            ShowToast("Created " + pl.Name);
        }

        private void OnImportAudioClicked(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Import Local Audio",
                Filter = "Audio Files (*.mp3;*.wav;*.wma;*.m4a;*.flac;*.ogg;*.aac)|*.mp3;*.wav;*.wma;*.m4a;*.flac;*.ogg;*.aac|All Files (*.*)|*.*",
                Multiselect = true
            };
            if (dlg.ShowDialog(this) != true) return;
            ImportFiles(dlg.FileNames);
        }

        private void OnFilesDropped(object sender, DragEventArgs e)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && files.Length > 0) ImportFiles(files);
        }

        private void ImportFiles(string[] files)
        {
            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp3", ".wav", ".wma", ".m4a", ".flac", ".ogg", ".aac" };
            var addedTracks = new List<Track>();
            foreach (string file in files)
            {
                if (!File.Exists(file) || !allowed.Contains(System.IO.Path.GetExtension(file))) continue;
                var track = new Track
                {
                    Id = "local_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                    Title = System.IO.Path.GetFileNameWithoutExtension(file),
                    Artist = "Local File",
                    Album = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(file) ?? "My Music"),
                    DurationSeconds = 180,
                    FilePath = file
                };
                _library.Tracks.Insert(0, track);
                addedTracks.Add(track);
            }
            if (addedTracks.Count > 0)
            {
                LibraryStore.Save(_library);
                _playQueue = new List<Track>(_library.Tracks);
                PlayTrackAt(0);
                ShowToast(string.Format("Imported {0} local track(s)", addedTracks.Count));

                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    bool updatedAny = false;
                    foreach (var tr in addedTracks)
                    {
                        var meta = StreamCache.ReadLocalAudioMetadata(tr.FilePath);
                        if (meta == null) continue;
                        Dispatcher.BeginInvoke((Action)(() =>
                        {
                            tr.Title = meta.Title;
                            tr.Artist = meta.Artist;
                            tr.Album = meta.Album;
                            if (meta.DurationSeconds > 0) tr.DurationSeconds = meta.DurationSeconds;
                            if (_currentTrack == tr)
                            {
                                _playerTitle.Text = tr.Title;
                                _playerArtist.Text = tr.Artist;
                                _miniTitle.Text = tr.Title;
                                _miniArtist.Text = tr.Artist;
                                if (_lblTotal != null && _audio.GetDurationSeconds() <= 0) _lblTotal.Text = tr.FormattedDuration;
                                if (_miniTotal != null && _audio.GetDurationSeconds() <= 0) _miniTotal.Text = tr.FormattedDuration;
                            }
                        }));
                        updatedAny = true;
                    }
                    if (updatedAny)
                    {
                        Dispatcher.BeginInvoke((Action)(() =>
                        {
                            LibraryStore.Save(_library);
                            if (_viewMode == ViewMode.Discover || _viewMode == ViewMode.Search) RenderStage(false);
                        }));
                    }
                });
            }
        }

        private void OnMainKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && _viewMode == ViewMode.Search)
            {
                e.Handled = true;
                ExitSearchToDiscover();
                return;
            }
            if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                _searchBox.Focus();
                return;
            }
            if (e.Key == Key.M && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                ToggleMiniMode();
                return;
            }
            var focusedTb = Keyboard.FocusedElement as TextBox;
            if (focusedTb != null) return;

            if (e.Key == Key.Space) { e.Handled = true; TogglePlayPause(); }
            else if (e.Key == Key.Right) { e.Handled = true; StepSeekRelative(5.0); }
            else if (e.Key == Key.Left) { e.Handled = true; StepSeekRelative(-5.0); }
            else if (e.Key == Key.Up) { e.Handled = true; _volSlider.Value = Math.Min(1.0, _volSlider.Value + 0.08); SettingsStore.Save(_settings); }
            else if (e.Key == Key.Down) { e.Handled = true; _volSlider.Value = Math.Max(0.0, _volSlider.Value - 0.08); SettingsStore.Save(_settings); }
            else if (e.Key == Key.M) { e.Handled = true; ToggleMute(); }
        }

        private string PromptInput(string title, string prompt, string defaultVal, string confirmText = "Create")
        {
            var w = CreateFramelessModalWindow(360, 176);
            var st = new StackPanel { Margin = new Thickness(20) };

            var hdr = new TextBlock { Text = title, FontFamily = WpfTheme.DisplayFont, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = WpfTheme.TextPrimaryBrush, Margin = new Thickness(0, 0, 0, 4) };
            st.Children.Add(hdr);
            st.Children.Add(new TextBlock { Text = prompt, FontSize = 12, Foreground = WpfTheme.TextSecondaryBrush, Margin = new Thickness(0, 0, 0, 10) });

            var tbFrame = new Border
            {
                Background = WpfTheme.InputSurfaceBrush,
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11)
            };
            var tb = new TextBox
            {
                Text = defaultVal,
                Padding = new Thickness(12, 8, 12, 8),
                Background = Brushes.Transparent,
                Foreground = WpfTheme.TextPrimaryBrush,
                CaretBrush = WpfTheme.TextPrimaryBrush,
                BorderThickness = new Thickness(0)
            };
            tbFrame.Child = tb;
            st.Children.Add(tbFrame);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var cancel = CreateActionPill("Cancel", false, (s, e) => { w.DialogResult = false; w.Close(); });
            cancel.IsCancel = true;
            cancel.Margin = new Thickness(0, 0, 8, 0);
            var ok = CreateActionPill(confirmText, true, (s, e) => { w.DialogResult = true; w.Close(); });
            ok.IsDefault = true;
            btns.Children.Add(cancel);
            btns.Children.Add(ok);
            st.Children.Add(btns);

            ((Border)w.Content).Child = st;
            w.Loaded += (s, e) => { tb.SelectAll(); tb.Focus(); };
            return w.ShowDialog() == true ? tb.Text : null;
        }

        private bool ConfirmDialog(string title, string message, string confirmLabel)
        {
            var w = CreateFramelessModalWindow(370, 162);
            var st = new StackPanel { Margin = new Thickness(20) };
            st.Children.Add(new TextBlock { Text = title, FontFamily = WpfTheme.DisplayFont, FontSize = 15.5, FontWeight = FontWeights.SemiBold, Foreground = WpfTheme.TextPrimaryBrush, Margin = new Thickness(0, 0, 0, 6) });
            st.Children.Add(new TextBlock { Text = message, FontSize = 12.5, Foreground = WpfTheme.TextSecondaryBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) });

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = CreateActionPill("Cancel", false, (s, e) => { w.DialogResult = false; w.Close(); });
            cancel.IsCancel = true;
            cancel.Margin = new Thickness(0, 0, 8, 0);
            var ok = CreateActionPill(confirmLabel, true, (s, e) => { w.DialogResult = true; w.Close(); });
            ok.IsDefault = true;
            btns.Children.Add(cancel);
            btns.Children.Add(ok);
            st.Children.Add(btns);

            ((Border)w.Content).Child = st;
            return w.ShowDialog() == true;
        }

        private Window CreateFramelessModalWindow(double width, double height)
        {
            var sc = new ScaleTransform(1.0, 1.0);
            var shell = new Border
            {
                Background = WpfTheme.DialogBgBrush,
                CornerRadius = new CornerRadius(18),
                BorderBrush = WpfTheme.HairlineBrush,
                BorderThickness = new Thickness(1),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = sc
            };
            var w = new Window
            {
                Width = width,
                Height = height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                FontFamily = WpfTheme.BodyFont,
                Content = shell
            };
            w.Loaded += (s, e) =>
            {
                if (!CanAnimate) return;
                var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.93, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.93, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                shell.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            };
            shell.MouseLeftButtonDown += (s, e) =>
            {
                if (FindInteractiveAncestor(e.OriginalSource as DependencyObject) == null)
                {
                    try { w.DragMove(); } catch { }
                }
            };
            return w;
        }

        private List<Track> SortTracks(List<Track> source)
        {
            if (source == null || source.Count == 0 || _sortField == SortField.Default) return source;
            IEnumerable<Track> ordered = source;
            switch (_sortField)
            {
                case SortField.Title:
                    ordered = _sortDesc ? source.OrderByDescending(t => t.Title) : source.OrderBy(t => t.Title);
                    break;
                case SortField.Genre:
                    ordered = _sortDesc ? source.OrderByDescending(t => t.Album) : source.OrderBy(t => t.Album);
                    break;
                case SortField.Plays:
                    ordered = _sortDesc ? source.OrderByDescending(t => t.PlayCount) : source.OrderBy(t => t.PlayCount);
                    break;
                case SortField.Duration:
                    ordered = _sortDesc ? source.OrderByDescending(t => t.DurationSeconds) : source.OrderBy(t => t.DurationSeconds);
                    break;
            }
            return ordered.ToList();
        }

        private void ToggleSort(SortField field)
        {
            if (_sortField == field)
            {
                if (_sortDesc) _sortField = SortField.Default;
                else _sortDesc = true;
            }
            else
            {
                _sortField = field;
                _sortDesc = (field == SortField.Plays);
            }
            RenderStage(false);
        }

        private List<Track> GetPlaylistTracks(Playlist pl)
        {
            if (pl == null) return new List<Track>();
            if (pl.IsSmart) return SmartPlaylistService.Evaluate(pl, _library.Tracks);
            if (pl.Id == "liked") return _library.Tracks.Where(t => t.IsLiked).ToList();
            var map = _library.Tracks.ToDictionary(t => t.Id, t => t);
            var list = new List<Track>();
            foreach (var id in pl.TrackIds)
            {
                Track t;
                if (map.TryGetValue(id, out t)) list.Add(t);
            }
            return list;
        }

        private static Button FindAncestorButton(DependencyObject obj)
        {
            while (obj != null)
            {
                var btn = obj as Button;
                if (btn != null) return btn;
                obj = GetSafeParent(obj);
            }
            return null;
        }

        private void MoveQueueItem(int fromIdx, int toIdx)
        {
            if (fromIdx < 0 || fromIdx >= _playQueue.Count || toIdx < 0 || toIdx >= _playQueue.Count) return;
            var item = _playQueue[fromIdx];
            _playQueue.RemoveAt(fromIdx);
            _playQueue.Insert(toIdx, item);
            if (_currentTrack != null) _queueIndex = _playQueue.FindIndex(t => ReferenceEquals(t, _currentTrack) || t.Id == _currentTrack.Id);
            PreloadUpcomingTrack();
            RenderStage(false);
        }

        private void RemoveQueueItemAt(int idx)
        {
            if (idx < 0 || idx >= _playQueue.Count) return;
            _playQueue.RemoveAt(idx);
            if (_currentTrack != null) _queueIndex = _playQueue.FindIndex(t => ReferenceEquals(t, _currentTrack) || t.Id == _currentTrack.Id);
            if (_queueIndex < 0 && _playQueue.Count > 0) _queueIndex = 0;
            PreloadUpcomingTrack();
            RenderStage(false);
        }

        private void ShowToast(string message)
        {
            if (_toastBorder == null || _toastText == null) return;
            _toastBorder.BeginAnimation(OpacityProperty, null);

            if (_isMiniMode)
            {
                _toastBorder.HorizontalAlignment = HorizontalAlignment.Center;
                _toastBorder.VerticalAlignment = VerticalAlignment.Bottom;
                _toastBorder.Margin = new Thickness(8, 0, 8, 8);
                _toastBorder.Padding = new Thickness(11, 5, 13, 5);
                _toastBorder.CornerRadius = new CornerRadius(14);
                _toastBorder.MaxWidth = 324;
                _toastText.FontSize = 11;
                if (_toastDot != null) { _toastDot.Width = 5; _toastDot.Height = 5; _toastDot.Margin = new Thickness(0, 0, 6, 0); }
            }
            else
            {
                _toastBorder.HorizontalAlignment = HorizontalAlignment.Right;
                _toastBorder.VerticalAlignment = VerticalAlignment.Bottom;
                _toastBorder.Margin = new Thickness(0, 0, 26, 106);
                _toastBorder.Padding = new Thickness(16, 9, 18, 9);
                _toastBorder.CornerRadius = new CornerRadius(20);
                _toastBorder.MaxWidth = 420;
                _toastText.FontSize = 12.5;
                if (_toastDot != null) { _toastDot.Width = 7; _toastDot.Height = 7; _toastDot.Margin = new Thickness(0, 0, 9, 0); }
            }

            _toastText.TextTrimming = TextTrimming.CharacterEllipsis;
            _toastText.Text = message;
            _toastBorder.Visibility = Visibility.Visible;
            if (CanAnimate)
            {
                var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
                _toastTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                _toastScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.95, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                _toastScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.95, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                _toastBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1.0, TimeSpan.FromMilliseconds(180)) { FillBehavior = FillBehavior.Stop });
            }
            _toastBorder.Opacity = 1.0;
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private void HideToast()
        {
            if (_toastBorder == null) return;
            if (CanAnimate && _toastBorder.Visibility == Visibility.Visible)
            {
                var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(180)) { FillBehavior = FillBehavior.Stop };
                fade.Completed += (s, e) =>
                {
                    if (!_toastTimer.IsEnabled && _toastBorder != null)
                    {
                        _toastBorder.Opacity = 0;
                        _toastBorder.Visibility = Visibility.Collapsed;
                    }
                };
                _toastBorder.BeginAnimation(OpacityProperty, fade);
            }
            else
            {
                _toastBorder.Opacity = 0;
                _toastBorder.Visibility = Visibility.Collapsed;
            }
        }

        private Button CreateActionPill(string text, bool accent, RoutedEventHandler onClick)
        {
            var b = new Button
            {
                Content = text,
                Padding = new Thickness(18, 8, 18, 8),
                Cursor = Cursors.Hand,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = accent ? (Brush)WpfTheme.AccentForegroundBrush : WpfTheme.TextPrimaryBrush,
                Background = accent ? (Brush)WpfTheme.AccentBrush : WpfTheme.SubtlePillBrush,
                BorderThickness = new Thickness(0),
                Style = accent ? _cachedActionAccentStyle : _cachedActionPillStyle
            };
            b.Click += onClick;
            return b;
        }

        private Button CreateSecondaryPill(string text, RoutedEventHandler onClick)
        {
            var b = new Button
            {
                Content = text,
                Padding = new Thickness(18, 8, 18, 8),
                Cursor = Cursors.Hand,
                FontSize = 12.5,
                FontWeight = FontWeights.Normal,
                Foreground = WpfTheme.LinkAccentBrush,
                Background = Brushes.Transparent,
                Style = _cachedSecondaryPillStyle
            };
            b.Click += onClick;
            return b;
        }

        private Button CreateVectorCaptionButton(string pathData, double iconSize, bool isClose, Action onClick)
        {
            var b = new Button
            {
                Content = VesperIcons.Create(pathData, iconSize, WpfTheme.TextMutedBrush, false, 1.9),
                Width = 30,
                Height = 28,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 2, 0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Style = isClose ? _cachedCloseCaptionStyle : _cachedCaptionStyle
            };
            b.Click += (s, e) => onClick();
            return b;
        }

        private Button CreateVectorIconButton(string pathData, double iconSize, bool filled, Action onClick)
        {
            return WrapVectorButton(VesperIcons.Create(pathData, iconSize, WpfTheme.TextMutedBrush, filled, 1.9), 30, null, onClick);
        }

        private Slider CreateExpandingSlider(double min, double max, double val)
        {
            return new Slider
            {
                Minimum = min,
                Maximum = max,
                Value = val,
                Height = 18,
                IsMoveToPointEnabled = true,
                Cursor = Cursors.Hand,
                Template = _cachedSliderTemplate
            };
        }

        private static string FormatTime(int totalSeconds)
        {
            int mins = Math.Max(0, totalSeconds) / 60;
            int secs = Math.Max(0, totalSeconds) % 60;
            return string.Format("{0}:{1:D2}", mins, secs);
        }

        [STAThread]
        public static void Main()
        {
            try
            {
                var app = new Application();
                app.Run(new MainWindow());
            }
            catch (Exception ex)
            {
                string logPath = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Vesper", "startup_error.txt");
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(logPath));
                File.WriteAllText(logPath, ex.ToString());
                MessageBox.Show("Vesper failed to start:\n\n" + ex.Message, "Vesper Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}