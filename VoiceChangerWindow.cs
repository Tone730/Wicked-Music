using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using NAudio.Wave;

namespace Vesper
{
    // Live microphone monitor with lightweight real-time effects.
    // This is an audio monitor/effects chain, not a virtual microphone driver:
    // apps that need a selectable "Wicked Mic" endpoint still require a virtual cable.
    public sealed class VoiceChangerWindow : Window
    {
        private readonly ComboBox _inputPicker;
        private readonly ComboBox _outputPicker;
        private readonly ComboBox _effectPicker;
        private ComboBox _streamOutputPicker;
        private CheckBox _streamEnabled;
        private CheckBox _streamMuteToggle;
        private CheckBox _pushToTalkToggle;
        private ProgressBar _headphoneBusLevel;
        private ProgressBar _streamBusLevel;
        private Slider _monitorLevel;
        private Slider _streamLevel;
        private readonly Slider _gain;
        private readonly Slider _mix;
        private readonly CheckBox _monitor;
        private readonly TextBlock _status;
        private readonly ProgressBar _inputLevel;
        private readonly ProgressBar _outputLevel;
        private int _lastMeterUpdate;
        private WaveInEvent _capture;
        private WaveOutEvent _output;
        private WaveOutEvent _streamOutput;
        private BufferedWaveProvider _buffer;
        private BufferedWaveProvider _streamBuffer;
        private Pcm16Mixer _headphoneMixer;
        private Pcm16Mixer _streamMixer;
        private readonly WaveFormat _format = new WaveFormat(44100, 16, 1);
        private double _phase;
        private float _filterState;
        private readonly float[] _echoBuffer = new float[11025];
        private int _echoIndex;
        private bool _closing;
        private volatile string _selectedEffect = "Clean";
        private volatile int _gainMilli = 1000;
        private volatile int _mixPercent = 100;
        private volatile int _monitorLevelPercent = 100;
        private volatile int _streamLevelPercent = 100;
        private volatile bool _streamRoutingEnabled;
        private volatile bool _monitorEnabled = true;
        private volatile bool _streamMuted;
        private volatile bool _pushToTalkEnabled;
        private volatile bool _pushToTalkHeld;
        private volatile bool _micMuted;
        private volatile bool _bleepActive;
        private volatile bool _fxEnabled = true;
        private volatile bool _noiseGateEnabled;
        private volatile bool _compressorEnabled;
        private volatile bool _limiterEnabled;
        private volatile int _gateThresholdMilli = 18;
        private volatile int _compressorThresholdPercent = 58;
        private volatile int _compressorRatio = 3;
        private double _limiterGain = 1.0;
        private double _dynamicsEnvelope;
        private double _bleepPhase;
        private readonly object _recordLock = new object();
        private WaveFileWriter _recordWriter;
        private byte[] _processedScratch = new byte[0];
        private byte[] _headphoneScratch = new byte[0];
        private byte[] _streamScratch = new byte[0];
        private string _recordPath;
        private Button _recordButton;
        private ComboBox _profilePicker;
        private TextBox _profileName;
        private CheckBox _fxToggle;
        private CheckBox _noiseGateToggle;
        private CheckBox _compressorToggle;
        private CheckBox _limiterToggle;
        private Slider _gateThresholdSlider;
        private Slider _compressorThresholdSlider;
        private Slider _compressorRatioSlider;
        private readonly List<VoiceLabProfile> _profiles = new List<VoiceLabProfile>();
        private readonly List<RoutedInputChannel> _routedChannels = new List<RoutedInputChannel>();
        private ComboBox _processPicker;
        private TextBox _processSearch;
        private readonly List<RunningAudioProcess> _availableProcesses = new List<RunningAudioProcess>();
        private Slider _processLevel;
        private ProgressBar _processMeter;
        private CheckBox _processMute;
        private CheckBox _processSolo;
        private CheckBox _processHeadphones;
        private CheckBox _processStream;
        private ProcessLoopbackCaptureClient _processCapture;
        private BufferedWaveProvider _processHeadphoneBuffer;
        private BufferedWaveProvider _processStreamBuffer;
        private byte[] _processHeadphoneScratch = new byte[0];
        private byte[] _processStreamScratch = new byte[0];
        private volatile int _processGainMilli = 1000;
        private volatile bool _processIsMuted;
        private volatile bool _processIsSolo;
        private volatile bool _processToHeadphones = true;
        private volatile bool _processToStream = true;
        private double _processCurrentGain = 1.0;
        private int _processLastMeterUpdate;
        private readonly System.Windows.Threading.DispatcherTimer _processMeterDecayTimer;

        // Mixes independent PCM16 mono inputs into one bus. Each source keeps its own
        // FIFO so simultaneous microphone and auxiliary callbacks are summed, not queued
        // one after another into a single BufferedWaveProvider.
        private sealed class Pcm16Mixer : IWaveProvider
        {
            private readonly List<BufferedWaveProvider> _inputs = new List<BufferedWaveProvider>();
            private readonly object _sync = new object();
            private BufferedWaveProvider[] _inputSnapshot = new BufferedWaveProvider[0];
            private byte[] _scratch = new byte[0];
            private int[] _accumulator = new int[0];
            private int _peakPercent;
            public int PeakPercent { get { return _peakPercent; } }
            public WaveFormat WaveFormat { get; private set; }

            public Pcm16Mixer(WaveFormat format) { WaveFormat = format; }

            public void AddInput(BufferedWaveProvider input)
            {
                if (input == null) throw new ArgumentNullException(nameof(input));
                if (!input.WaveFormat.Equals(WaveFormat)) throw new ArgumentException("Mixer inputs must use the same audio format.");
                lock (_sync)
                {
                    _inputs.Add(input);
                    _inputSnapshot = _inputs.ToArray();
                }
            }

            public int Read(byte[] buffer, int offset, int count)
            {
                if (buffer == null) throw new ArgumentNullException(nameof(buffer));
                if (offset < 0 || count < 0 || offset + count > buffer.Length) throw new ArgumentOutOfRangeException();
                if ((count & 1) != 0) count--;
                BufferedWaveProvider[] inputs = _inputSnapshot;
                if (_scratch.Length < count) _scratch = new byte[count];
                int sampleCount = count / 2;
                if (_accumulator.Length < sampleCount) _accumulator = new int[sampleCount];
                Array.Clear(_accumulator, 0, sampleCount);
                foreach (var input in inputs)
                {
                    int read = input.Read(_scratch, 0, count);
                    for (int i = 0; i + 1 < read; i += 2)
                    {
                        short sample = (short)(_scratch[i] | (_scratch[i + 1] << 8));
                        _accumulator[i / 2] += sample;
                    }
                }
                int peak = 0;
                for (int i = 0; i < sampleCount; i++)
                {
                    int accumulated = _accumulator[i];
                    int magnitude = Math.Abs(accumulated);
                    if (magnitude > peak) peak = magnitude;
                    short sample = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, accumulated));
                    buffer[offset + i * 2] = (byte)(sample & 0xff);
                    buffer[offset + i * 2 + 1] = (byte)((sample >> 8) & 0xff);
                }
                _peakPercent = Math.Min(100, (int)(peak * 100.0 / 32768.0));
                return count;
            }
        }

        private sealed class RoutedInputChannel
        {
            public string Name;
            public ComboBox DevicePicker;
            public Slider Level;
            public ProgressBar Meter;
            public int LastMeterUpdate;
            public CheckBox Mute;
            public CheckBox Solo;
            public CheckBox Headphones;
            public CheckBox Stream;
            public WaveInEvent Capture;
            public byte[] OutputScratch = new byte[0];
            public BufferedWaveProvider HeadphoneBuffer;
            public BufferedWaveProvider StreamBuffer;
            public volatile int GainMilli = 1000;
            // Audio-thread-owned gain state; ramps changes to avoid abrupt waveform steps.
            public double CurrentGain = 1.0;
            public volatile bool IsMuted;
            public volatile bool IsSolo;
            public volatile bool ToHeadphones = true;
            public volatile bool ToStream = true;
        }
        private bool _loadingSettings;
        private static readonly string SettingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vesper", "voice-lab.json");
        private static readonly string ProfilesPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vesper", "voice-presets.json");

        [DataContract]
        private sealed class VoiceLabSettings
        {
            [DataMember] public string Effect { get; set; }
            [DataMember] public int GainMilli { get; set; }
            [DataMember] public int MixPercent { get; set; }
            [DataMember] public bool Monitor { get; set; }
            [DataMember] public string InputDevice { get; set; }
            [DataMember] public string OutputDevice { get; set; }
            [DataMember] public string StreamDevice { get; set; }
            [DataMember] public int MonitorLevelPercent { get; set; }
            [DataMember] public int StreamLevelPercent { get; set; }
            [DataMember] public bool StreamEnabled { get; set; }
            [DataMember] public bool StreamMuted { get; set; }
            [DataMember] public bool PushToTalkEnabled { get; set; }
            [DataMember] public bool NoiseGateEnabled { get; set; }
            [DataMember] public bool CompressorEnabled { get; set; }
            [DataMember] public bool LimiterEnabled { get; set; }
            [DataMember] public int GateThresholdMilli { get; set; }
            [DataMember] public int CompressorThresholdPercent { get; set; }
            [DataMember] public int CompressorRatio { get; set; }
            [DataMember] public List<RoutedChannelProfile> RoutedChannels { get; set; }
        }

        [DataContract]
        private sealed class VoiceLabProfile
        {
            [DataMember] public string Name { get; set; }
            [DataMember] public string Effect { get; set; }
            [DataMember] public int GainMilli { get; set; }
            [DataMember] public int MixPercent { get; set; }
            [DataMember] public bool Monitor { get; set; }
            [DataMember] public bool FxEnabled { get; set; }
            [DataMember] public string InputDevice { get; set; }
            [DataMember] public string OutputDevice { get; set; }
            [DataMember] public int MonitorLevelPercent { get; set; }
            [DataMember] public int StreamLevelPercent { get; set; }
            [DataMember] public bool StreamEnabled { get; set; }
            [DataMember] public string StreamDevice { get; set; }
            [DataMember] public bool StreamMuted { get; set; }
            [DataMember] public bool PushToTalkEnabled { get; set; }
            [DataMember] public bool NoiseGateEnabled { get; set; }
            [DataMember] public bool CompressorEnabled { get; set; }
            [DataMember] public bool LimiterEnabled { get; set; }
            [DataMember] public int GateThresholdMilli { get; set; }
            [DataMember] public int CompressorThresholdPercent { get; set; }
            [DataMember] public int CompressorRatio { get; set; }
            [DataMember] public List<RoutedChannelProfile> RoutedChannels { get; set; }
        }

        [DataContract]
        private sealed class RoutedChannelProfile
        {
            [DataMember] public string Name { get; set; }
            [DataMember] public string DeviceName { get; set; }
            [DataMember] public int GainMilli { get; set; }
            [DataMember] public bool Muted { get; set; }
            [DataMember] public bool Solo { get; set; }
            [DataMember] public bool ToHeadphones { get; set; }
            [DataMember] public bool ToStream { get; set; }
        }

        private sealed class AudioDevice
        {
            public int Index;
            public string Name;
            public override string ToString() { return Name; }
        }

        private sealed class RunningAudioProcess
        {
            public int Id;
            public long StartTimeUtcTicks;
            public string Name;
            public override string ToString() { return Name + "  (PID " + Id + ")"; }
        }

        public VoiceChangerWindow()
        {
            _processMeterDecayTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _processMeterDecayTimer.Tick += (sender, args) =>
            {
                if (_processMeter != null && Environment.TickCount - _processLastMeterUpdate > 200)
                    _processMeter.Value = 0;
            };
            _processMeterDecayTimer.Start();

            Title = "Wicked Voice Changer";
            Width = 600;
            Height = 760;
            MinWidth = 500;
            MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new LinearGradientBrush(Color.FromRgb(10, 13, 25), Color.FromRgb(35, 13, 28), 35);
            Foreground = Brushes.White;
            FontFamily = new FontFamily("Segoe UI");

            var root = new StackPanel { Margin = new Thickness(24) };
            root.Children.Add(new TextBlock { Text = "WICKED VOICE LAB", FontSize = 25, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(255, 105, 78)) });
            root.Children.Add(new TextBlock { Text = "LIVE AUDIO // EFFECTS ENGINE", FontSize = 9, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(70, 220, 255)), Margin = new Thickness(0, 2, 0, 5) });
            root.Children.Add(new TextBlock { Text = "Live microphone capture • real-time effects • local processing", Margin = new Thickness(0, 5, 0, 20), Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap });

            root.Children.Add(Label("MICROPHONE INPUT"));
            _inputPicker = new ComboBox { Height = 34, Margin = new Thickness(0, 6, 0, 16), Background = Brushes.White, Foreground = Brushes.Black };
            LoadInputs();
            root.Children.Add(_inputPicker);

            root.Children.Add(Label("PLAYBACK OUTPUT"));
            _outputPicker = new ComboBox { Height = 34, Margin = new Thickness(0, 6, 0, 16), Background = Brushes.White, Foreground = Brushes.Black };
            LoadOutputs();
            root.Children.Add(_outputPicker);
            root.Children.Add(Label("STREAM / VIRTUAL-CABLE OUTPUT"));
            _streamOutputPicker = new ComboBox { Height = 34, Margin = new Thickness(0, 6, 0, 8), Background = Brushes.White, Foreground = Brushes.Black };
            LoadStreamOutputs();
            root.Children.Add(_streamOutputPicker);
            _streamEnabled = new CheckBox { Content = "Send processed microphone to stream output", IsChecked = false, Margin = new Thickness(0, 0, 0, 10), Foreground = Brushes.White };
            _streamEnabled.Checked += (s, e) => { _streamRoutingEnabled = true; SaveSettings(); };
            _streamEnabled.Unchecked += (s, e) => { _streamRoutingEnabled = false; SaveSettings(); };
            root.Children.Add(_streamEnabled);
            _streamMuteToggle = new CheckBox { Content = "Mute stream bus", IsChecked = false, Margin = new Thickness(0, 0, 0, 10), Foreground = Brushes.White };
            _streamMuteToggle.Checked += (s, e) => { _streamMuted = true; SaveSettings(); };
            _streamMuteToggle.Unchecked += (s, e) => { _streamMuted = false; SaveSettings(); };
            root.Children.Add(_streamMuteToggle);
            _pushToTalkToggle = new CheckBox { Content = "Push-to-talk mode (hold F12 / Steam Input button to speak)", IsChecked = false, Margin = new Thickness(0, 0, 0, 10), Foreground = Brushes.White };
            _pushToTalkToggle.Checked += (s, e) => { _pushToTalkEnabled = true; _statusText("Push-to-talk enabled. Hold F12 to transmit."); SaveSettings(); };
            _pushToTalkToggle.Unchecked += (s, e) => { _pushToTalkEnabled = false; _pushToTalkHeld = false; SaveSettings(); };
            root.Children.Add(_pushToTalkToggle);
            var refreshDevices = new Button { Content = "↻ Refresh audio devices", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, -8, 0, 14), HorizontalAlignment = HorizontalAlignment.Left };
            refreshDevices.Click += (s, e) => RefreshDevices();
            root.Children.Add(refreshDevices);

            root.Children.Add(Label("VOICE EFFECT"));
            _effectPicker = new ComboBox { Height = 34, Margin = new Thickness(0, 6, 0, 16), Background = Brushes.White, Foreground = Brushes.Black };
            _effectPicker.Items.Add("Clean");
            _effectPicker.Items.Add("Robot");
            _effectPicker.Items.Add("Radio");
            _effectPicker.Items.Add("Monster");
            _effectPicker.Items.Add("Alien");
            _effectPicker.Items.Add("Echo");
            _effectPicker.Items.Add("Telephone");
            _effectPicker.Items.Add("Underwater");
            _effectPicker.Items.Add("Megaphone");
            _effectPicker.Items.Add("Demon");
            _effectPicker.Items.Add("Space");
            _effectPicker.Items.Add("Vintage");
            _effectPicker.Items.Add("Cyborg");
            _effectPicker.Items.Add("Deep Radio");
            _effectPicker.SelectedIndex = 0;
            _effectPicker.SelectionChanged += (s, e) =>
            {
                _selectedEffect = _effectPicker.SelectedItem as string ?? "Clean";
                SaveSettings();
            };
            root.Children.Add(_effectPicker);

            root.Children.Add(Label("AUDIO PROFILES"));
            var profileRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 14) };
            _profilePicker = new ComboBox { Height = 32, Width = 150, Margin = new Thickness(0, 0, 7, 0), Background = Brushes.White, Foreground = Brushes.Black };
            var applyProfile = new Button { Content = "Load", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0) };
            applyProfile.Click += (s, e) => ApplySelectedProfile();
            _profileName = new TextBox { Width = 112, Height = 32, Padding = new Thickness(6, 5, 6, 5), Margin = new Thickness(0, 0, 6, 0), Background = Brushes.White, Foreground = Brushes.Black, ToolTip = "Name for the current audio profile" };
            var saveProfile = new Button { Content = "Save", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0) };
            saveProfile.Click += (s, e) => SaveCurrentProfile();
            var deleteProfile = new Button { Content = "Delete", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0) };
            deleteProfile.Click += (s, e) => DeleteSelectedProfile();
            var exportProfiles = new Button { Content = "Export", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0) };
            exportProfiles.Click += (s, e) => ExportProfiles();
            var importProfiles = new Button { Content = "Import", Padding = new Thickness(12, 6, 12, 6) };
            importProfiles.Click += (s, e) => ImportProfiles();
            profileRow.Children.Add(_profilePicker);
            profileRow.Children.Add(applyProfile);
            profileRow.Children.Add(_profileName);
            profileRow.Children.Add(saveProfile);
            profileRow.Children.Add(deleteProfile);
            profileRow.Children.Add(exportProfiles);
            profileRow.Children.Add(importProfiles);
            root.Children.Add(profileRow);

            root.Children.Add(Label("LIVE INPUT LEVEL"));
            _inputLevel = new ProgressBar { Minimum = 0, Maximum = 100, Height = 12, Margin = new Thickness(0, 6, 0, 12), Value = 0 };
            root.Children.Add(_inputLevel);
            root.Children.Add(Label("PROCESSED OUTPUT LEVEL"));
            _outputLevel = new ProgressBar { Minimum = 0, Maximum = 100, Height = 12, Margin = new Thickness(0, 6, 0, 12), Value = 0 };
            root.Children.Add(_outputLevel);
            root.Children.Add(Label("HEADPHONE BUS METER"));
            _headphoneBusLevel = new ProgressBar { Minimum = 0, Maximum = 100, Height = 10, Margin = new Thickness(0, 5, 0, 10), Value = 0 };
            root.Children.Add(_headphoneBusLevel);
            root.Children.Add(Label("STREAM BUS METER"));
            _streamBusLevel = new ProgressBar { Minimum = 0, Maximum = 100, Height = 10, Margin = new Thickness(0, 5, 0, 12), Value = 0 };
            root.Children.Add(_streamBusLevel);

            root.Children.Add(Label("INDEPENDENT INPUT CHANNELS"));
            root.Children.Add(new TextBlock { Text = "Capture a running Windows app directly without a virtual cable. Select an application, then start the Voice Lab microphone session; its audio will enter the same headphone/stream mixer. The meter responds only while the app is rendering audio and returns to zero when it goes quiet.", FontSize = 11, Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            _processSearch = new TextBox { Height = 28, Text = "", ToolTip = "Filter running applications by name", Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(7, 4, 7, 4) };
            _processSearch.TextChanged += (sender, args) => ApplyProcessFilter();
            root.Children.Add(_processSearch);
            var processRow = new DockPanel { Margin = new Thickness(0, 2, 0, 8) };
            _processPicker = new ComboBox { Height = 30, MinWidth = 260, Background = Brushes.White, Foreground = Brushes.Black };
            _processPicker.Items.Add("Disabled — choose an application");
            _processPicker.SelectedIndex = 0;
            DockPanel.SetDock(_processPicker, Dock.Left);
            processRow.Children.Add(_processPicker);
            var refreshProcesses = new Button { Content = "Refresh", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(10, 3, 10, 3) };
            refreshProcesses.Click += (sender, args) => LoadRunningProcesses();
            processRow.Children.Add(refreshProcesses);
            root.Children.Add(processRow);
            root.Children.Add(new TextBlock { Text = "Windows captures the selected app together with its child processes. Capturing only the parent process is not supported by the Windows process-loopback API.", FontSize = 11, Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            _processLevel = new Slider { Minimum = 0, Maximum = 200, Value = 100, TickFrequency = 10, Margin = new Thickness(0, 0, 0, 3) };
            _processLevel.ValueChanged += (sender, args) => _processGainMilli = (int)Math.Round(args.NewValue * 10.0);
            root.Children.Add(_processLevel);
            _processMeter = new ProgressBar { Minimum = 0, Maximum = 100, Height = 8, Margin = new Thickness(0, 0, 0, 5), Value = 0 };
            root.Children.Add(_processMeter);
            var processToggles = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            _processMute = new CheckBox { Content = "Mute app", Foreground = Brushes.White, Margin = new Thickness(0, 0, 12, 0) };
            _processSolo = new CheckBox { Content = "Solo app", Foreground = Brushes.White, Margin = new Thickness(0, 0, 12, 0) };
            _processHeadphones = new CheckBox { Content = "Headphones", IsChecked = true, Foreground = Brushes.White, Margin = new Thickness(0, 0, 12, 0) };
            _processStream = new CheckBox { Content = "Stream", IsChecked = true, Foreground = Brushes.White };
            _processMute.Checked += (sender, args) => _processIsMuted = true;
            _processMute.Unchecked += (sender, args) => _processIsMuted = false;
            _processSolo.Checked += (sender, args) => _processIsSolo = true;
            _processSolo.Unchecked += (sender, args) => _processIsSolo = false;
            _processHeadphones.Checked += (sender, args) => _processToHeadphones = true;
            _processHeadphones.Unchecked += (sender, args) => _processToHeadphones = false;
            _processStream.Checked += (sender, args) => _processToStream = true;
            _processStream.Unchecked += (sender, args) => _processToStream = false;
            processToggles.Children.Add(_processMute);
            processToggles.Children.Add(_processSolo);
            processToggles.Children.Add(_processHeadphones);
            processToggles.Children.Add(_processStream);
            root.Children.Add(processToggles);
            LoadRunningProcesses();

            root.Children.Add(new TextBlock { Text = "The separate endpoint-based strips below still require distinct Windows recording endpoints.", FontSize = 11, Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            foreach (string channelName in new[] { "CHAT", "GAME", "MUSIC", "SYSTEM / LINE-IN" })
            {
                var channelPanel = new StackPanel { Margin = new Thickness(0, 5, 0, 10) };
                channelPanel.Children.Add(new TextBlock { Text = channelName, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(70, 220, 255)) });
                var channel = new RoutedInputChannel { Name = channelName };
                channel.DevicePicker = new ComboBox { Height = 30, Margin = new Thickness(0, 4, 0, 4), Background = Brushes.White, Foreground = Brushes.Black };
                channel.DevicePicker.Items.Add(new AudioDevice { Index = -1, Name = "Disabled — choose a recording endpoint" });
                for (int deviceIndex = 0; deviceIndex < WaveIn.DeviceCount; deviceIndex++)
                {
                    var caps = WaveIn.GetCapabilities(deviceIndex);
                    channel.DevicePicker.Items.Add(new AudioDevice { Index = deviceIndex, Name = caps.ProductName });
                }
                channel.DevicePicker.SelectedIndex = 0;
                channelPanel.Children.Add(channel.DevicePicker);
                channel.Level = new Slider { Minimum = 0, Maximum = 200, Value = 100, TickFrequency = 10, Margin = new Thickness(0, 0, 0, 3) };
                channel.Level.ValueChanged += (sender, args) => channel.GainMilli = (int)Math.Round(args.NewValue * 10.0);
                channelPanel.Children.Add(channel.Level);
                channel.Meter = new ProgressBar { Minimum = 0, Maximum = 100, Height = 8, Margin = new Thickness(0, 0, 0, 5), Value = 0 };
                channelPanel.Children.Add(channel.Meter);
                var channelToggles = new WrapPanel();
                channel.Mute = new CheckBox { Content = "Mute", Foreground = Brushes.White, Margin = new Thickness(0, 0, 12, 0) };
                channel.Solo = new CheckBox { Content = "Solo", Foreground = Brushes.White, Margin = new Thickness(0, 0, 12, 0) };
                channel.Headphones = new CheckBox { Content = "Headphones", IsChecked = true, Foreground = Brushes.White, Margin = new Thickness(0, 0, 12, 0) };
                channel.Stream = new CheckBox { Content = "Stream", IsChecked = true, Foreground = Brushes.White };
                channel.Mute.Checked += (sender, args) => channel.IsMuted = true;
                channel.Mute.Unchecked += (sender, args) => channel.IsMuted = false;
                channel.Solo.Checked += (sender, args) => channel.IsSolo = true;
                channel.Solo.Unchecked += (sender, args) => channel.IsSolo = false;
                channel.Headphones.Checked += (sender, args) => channel.ToHeadphones = true;
                channel.Headphones.Unchecked += (sender, args) => channel.ToHeadphones = false;
                channel.Stream.Checked += (sender, args) => channel.ToStream = true;
                channel.Stream.Unchecked += (sender, args) => channel.ToStream = false;
                channel.DevicePicker.SelectionChanged += (sender, args) => SaveSettings();
                channel.Level.LostMouseCapture += (sender, args) => SaveSettings();
                channel.Level.LostKeyboardFocus += (sender, args) => SaveSettings();
                channel.Mute.Checked += (sender, args) => SaveSettings();
                channel.Mute.Unchecked += (sender, args) => SaveSettings();
                channel.Solo.Checked += (sender, args) => SaveSettings();
                channel.Solo.Unchecked += (sender, args) => SaveSettings();
                channel.Headphones.Checked += (sender, args) => SaveSettings();
                channel.Headphones.Unchecked += (sender, args) => SaveSettings();
                channel.Stream.Checked += (sender, args) => SaveSettings();
                channel.Stream.Unchecked += (sender, args) => SaveSettings();
                channelToggles.Children.Add(channel.Mute);
                channelToggles.Children.Add(channel.Solo);
                channelToggles.Children.Add(channel.Headphones);
                channelToggles.Children.Add(channel.Stream);
                channelPanel.Children.Add(channelToggles);
                _routedChannels.Add(channel);
                root.Children.Add(channelPanel);
            }

            root.Children.Add(Label("MICROPHONE GAIN"));
            _gain = new Slider { Minimum = 0, Maximum = 2, Value = 1, TickFrequency = 0.1, IsSnapToTickEnabled = false, Margin = new Thickness(0, 6, 0, 2) };
            _gain.ValueChanged += (s, e) => _gainMilli = (int)Math.Round(_gain.Value * 1000.0);
            _gain.LostMouseCapture += (s, e) => SaveSettings();
            _gain.LostKeyboardFocus += (s, e) => SaveSettings();
            root.Children.Add(_gain);
            root.Children.Add(new TextBlock { Text = "0%                         100%                         200%", FontSize = 10, Foreground = Brushes.LightGray });
            root.Children.Add(Label("EFFECT MIX"));
            _mix = new Slider { Minimum = 0, Maximum = 100, Value = 100, TickFrequency = 5, Margin = new Thickness(0, 6, 0, 2) };
            _mix.ValueChanged += (s, e) => _mixPercent = (int)Math.Round(_mix.Value);
            _mix.LostMouseCapture += (s, e) => SaveSettings();
            _mix.LostKeyboardFocus += (s, e) => SaveSettings();
            root.Children.Add(_mix);
            root.Children.Add(new TextBlock { Text = "0% dry                         50%                         100% effect", FontSize = 10, Foreground = Brushes.LightGray });
            root.Children.Add(Label("HEADPHONE MIX LEVEL"));
            _monitorLevel = new Slider { Minimum = 0, Maximum = 100, Value = 100, TickFrequency = 5, Margin = new Thickness(0, 5, 0, 2) };
            _monitorLevel.ValueChanged += (s, e) => _monitorLevelPercent = (int)Math.Round(_monitorLevel.Value);
            _monitorLevel.LostMouseCapture += (s, e) => SaveSettings();
            _monitorLevel.LostKeyboardFocus += (s, e) => SaveSettings();
            root.Children.Add(_monitorLevel);
            root.Children.Add(Label("STREAM MIX LEVEL"));
            _streamLevel = new Slider { Minimum = 0, Maximum = 100, Value = 100, TickFrequency = 5, Margin = new Thickness(0, 5, 0, 2) };
            _streamLevel.ValueChanged += (s, e) => _streamLevelPercent = (int)Math.Round(_streamLevel.Value);
            _streamLevel.LostMouseCapture += (s, e) => SaveSettings();
            _streamLevel.LostKeyboardFocus += (s, e) => SaveSettings();
            root.Children.Add(_streamLevel);

            _monitor = new CheckBox { Content = "Monitor processed microphone through the selected Windows playback device", IsChecked = true, Margin = new Thickness(0, 18, 0, 14), Foreground = Brushes.White };
            _monitor.Checked += (s, e) => { _monitorEnabled = true; SaveSettings(); };
            _monitor.Unchecked += (s, e) => { _monitorEnabled = false; SaveSettings(); };
            _inputPicker.SelectionChanged += (s, e) => SaveSettings();
            _outputPicker.SelectionChanged += (s, e) => SaveSettings();
            _streamOutputPicker.SelectionChanged += (s, e) => SaveSettings();
            root.Children.Add(_monitor);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            var start = new Button { Content = "Start microphone", Padding = new Thickness(16, 9, 16, 9), Margin = new Thickness(0, 0, 8, 0) };
            start.Click += (s, e) => Start();
            var stop = new Button { Content = "Stop", Padding = new Thickness(16, 9, 16, 9) };
            stop.Click += (s, e) => Stop();
            buttons.Children.Add(start);
            buttons.Children.Add(stop);
            root.Children.Add(buttons);

            var liveControls = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var cough = new Button { Content = "MIC MUTE", Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(0, 0, 8, 0) };
            cough.Click += (s, e) =>
            {
                _micMuted = !_micMuted;
                cough.Content = _micMuted ? "MIC MUTED" : "MIC MUTE";
                _statusText(_micMuted ? "Microphone muted." : "Microphone unmuted.");
            };
            var bleep = new Button { Content = "HOLD TO BLEEP", Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(0, 0, 8, 0) };
            bleep.PreviewMouseLeftButtonDown += (s, e) => { _bleepActive = true; };
            bleep.PreviewMouseLeftButtonUp += (s, e) => { _bleepActive = false; };
            bleep.LostMouseCapture += (s, e) => { _bleepActive = false; };
            bleep.PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Space || e.Key == System.Windows.Input.Key.Enter) _bleepActive = true; };
            bleep.PreviewKeyUp += (s, e) => { if (e.Key == System.Windows.Input.Key.Space || e.Key == System.Windows.Input.Key.Enter) _bleepActive = false; };
            var fxToggle = new CheckBox { Content = "Voice FX enabled", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White, Margin = new Thickness(8, 0, 0, 0) };
            fxToggle.Checked += (s, e) => { _fxEnabled = true; };
            fxToggle.Unchecked += (s, e) => { _fxEnabled = false; };
            _fxToggle = fxToggle;
            var record = new Button { Content = "Record processed WAV", Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(0, 8, 8, 0) };
            record.Click += (s, e) => ToggleTestRecording();
            _recordButton = record;
            liveControls.Children.Add(cough);
            liveControls.Children.Add(bleep);
            liveControls.Children.Add(fxToggle);
            _noiseGateToggle = new CheckBox { Content = "Noise gate", IsChecked = false, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Reduces low-level background noise between speech" };
            _noiseGateToggle.Checked += (s, e) => { _noiseGateEnabled = true; SaveSettings(); };
            _noiseGateToggle.Unchecked += (s, e) => { _noiseGateEnabled = false; SaveSettings(); };
            liveControls.Children.Add(_noiseGateToggle);
            _compressorToggle = new CheckBox { Content = "Compressor", IsChecked = false, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Reduces loud peaks for a more even microphone level" };
            _compressorToggle.Checked += (s, e) => { _compressorEnabled = true; SaveSettings(); };
            _compressorToggle.Unchecked += (s, e) => { _compressorEnabled = false; SaveSettings(); };
            liveControls.Children.Add(_compressorToggle);
            _limiterToggle = new CheckBox { Content = "Peak limiter (-1 dB)", IsChecked = false, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Fast peak control with smooth release to reduce digital clipping." };
            _limiterToggle.Checked += (s, e) => { _limiterEnabled = true; SaveSettings(); };
            _limiterToggle.Unchecked += (s, e) => { _limiterEnabled = false; SaveSettings(); };
            liveControls.Children.Add(_limiterToggle);
            root.Children.Add(liveControls);

            root.Children.Add(Label("NOISE GATE THRESHOLD"));
            _gateThresholdSlider = new Slider { Minimum = 5, Maximum = 100, Value = 18, TickFrequency = 5, Margin = new Thickness(0, 4, 0, 2) };
            _gateThresholdSlider.ValueChanged += (s, e) => _gateThresholdMilli = (int)Math.Round(e.NewValue);
            _gateThresholdSlider.LostMouseCapture += (s, e) => SaveSettings();
            _gateThresholdSlider.LostKeyboardFocus += (s, e) => SaveSettings();
            root.Children.Add(_gateThresholdSlider);
            root.Children.Add(new TextBlock { Text = "0.5% quiet-signal threshold                         10%", FontSize = 10, Foreground = Brushes.LightGray });

            root.Children.Add(Label("COMPRESSOR THRESHOLD"));
            _compressorThresholdSlider = new Slider { Minimum = 20, Maximum = 90, Value = 58, TickFrequency = 5, Margin = new Thickness(0, 4, 0, 2) };
            _compressorThresholdSlider.ValueChanged += (s, e) => _compressorThresholdPercent = (int)Math.Round(e.NewValue);
            _compressorThresholdSlider.LostMouseCapture += (s, e) => SaveSettings();
            _compressorThresholdSlider.LostKeyboardFocus += (s, e) => SaveSettings();
            root.Children.Add(_compressorThresholdSlider);

            root.Children.Add(Label("COMPRESSOR RATIO"));
            _compressorRatioSlider = new Slider { Minimum = 2, Maximum = 10, Value = 3, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 4, 0, 2) };
            _compressorRatioSlider.ValueChanged += (s, e) => _compressorRatio = (int)Math.Round(e.NewValue);
            _compressorRatioSlider.LostMouseCapture += (s, e) => SaveSettings();
            _compressorRatioSlider.LostKeyboardFocus += (s, e) => SaveSettings();
            root.Children.Add(_compressorRatioSlider);
            root.Children.Add(record);

            _status = new TextBlock { Text = "Stopped", Margin = new Thickness(0, 16, 0, 0), Foreground = Brushes.LightGreen, TextWrapping = TextWrapping.Wrap };
            root.Children.Add(_status);
            root.Children.Add(new TextBlock
            {
                Text = "Use headphones to prevent speaker feedback. To route into Discord or a game, select a virtual-cable playback endpoint here (if installed), then choose that cable's matching recording endpoint in the target app. Wicked Music does not install a virtual audio driver.",
                Margin = new Thickness(0, 12, 0, 0), Foreground = Brushes.LightGray, FontSize = 11, TextWrapping = TextWrapping.Wrap
            });
            var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Content = new Border { Child = scroll, Padding = new Thickness(2), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), BorderBrush = new LinearGradientBrush(Color.FromRgb(70, 220, 255), Color.FromRgb(255, 80, 65), 35), Background = new LinearGradientBrush(Color.FromRgb(24, 29, 45), Color.FromRgb(30, 18, 32), 35) };
            LoadSettings();
            LoadProfiles();
            PreviewKeyDown += HandleDeckShortcut;
            PreviewKeyUp += HandleDeckShortcutKeyUp;
            Deactivated += (s, e) => { _pushToTalkHeld = false; };
            Closed += (s, e) => { _pushToTalkHeld = false; _processMeterDecayTimer.Stop(); SaveSettings(); SaveProfiles(); _closing = true; Stop(); };
        }

        private List<RoutedChannelProfile> GetRoutedChannelSettings()
        {
            return _routedChannels.Select(channel => new RoutedChannelProfile
            {
                Name = channel.Name,
                DeviceName = (channel.DevicePicker.SelectedItem as AudioDevice)?.Name,
                GainMilli = channel.GainMilli,
                Muted = channel.IsMuted,
                Solo = channel.IsSolo,
                ToHeadphones = channel.ToHeadphones,
                ToStream = channel.ToStream
            }).ToList();
        }

        private bool ApplyRoutedChannelSettings(List<RoutedChannelProfile> saved)
        {
            if (saved == null) return false;
            bool missingDevice = false;
            foreach (var channel in _routedChannels)
            {
                var item = saved.FirstOrDefault(x => x != null && string.Equals(x.Name, channel.Name, StringComparison.OrdinalIgnoreCase));
                if (item == null) continue;
                var device = channel.DevicePicker.Items.OfType<AudioDevice>().FirstOrDefault(d =>
                    string.Equals(d.Name, item.DeviceName, StringComparison.OrdinalIgnoreCase));
                if (device != null) channel.DevicePicker.SelectedItem = device;
                else if (!string.IsNullOrWhiteSpace(item.DeviceName)) missingDevice = true;
                channel.Level.Value = Math.Max(channel.Level.Minimum, Math.Min(channel.Level.Maximum, item.GainMilli / 10.0));
                channel.GainMilli = (int)Math.Round(channel.Level.Value * 10.0);
                channel.Mute.IsChecked = item.Muted;
                channel.IsMuted = item.Muted;
                channel.Solo.IsChecked = item.Solo;
                channel.IsSolo = item.Solo;
                channel.Headphones.IsChecked = item.ToHeadphones;
                channel.ToHeadphones = item.ToHeadphones;
                channel.Stream.IsChecked = item.ToStream;
                channel.ToStream = item.ToStream;
            }
            return missingDevice;
        }

        private void LoadSettings()
        {
            _loadingSettings = true;
            try
            {
                if (File.Exists(SettingsPath))
                {
                    using (var stream = File.OpenRead(SettingsPath))
                    {
                        var serializer = new DataContractJsonSerializer(typeof(VoiceLabSettings));
                        var settings = serializer.ReadObject(stream) as VoiceLabSettings;
                        if (settings != null)
                        {
                            if (!string.IsNullOrWhiteSpace(settings.Effect) && _effectPicker.Items.Contains(settings.Effect))
                                _effectPicker.SelectedItem = settings.Effect;
                            _gain.Value = Math.Max(_gain.Minimum, Math.Min(_gain.Maximum, settings.GainMilli / 1000.0));
                            _mix.Value = Math.Max(_mix.Minimum, Math.Min(_mix.Maximum, settings.MixPercent));
                            _monitor.IsChecked = settings.Monitor;
                            _monitorEnabled = settings.Monitor;
                            var input = _inputPicker.Items.OfType<AudioDevice>().FirstOrDefault(d =>
                                string.Equals(d.Name, settings.InputDevice, StringComparison.OrdinalIgnoreCase));
                            var output = _outputPicker.Items.OfType<AudioDevice>().FirstOrDefault(d =>
                                string.Equals(d.Name, settings.OutputDevice, StringComparison.OrdinalIgnoreCase));
                            if (input != null) _inputPicker.SelectedItem = input;
                            if (output != null) _outputPicker.SelectedItem = output;
                            var streamDeviceMatch = _streamOutputPicker.Items.OfType<AudioDevice>().FirstOrDefault(d => string.Equals(d.Name, settings.StreamDevice, StringComparison.OrdinalIgnoreCase));
                            if (streamDeviceMatch != null) _streamOutputPicker.SelectedItem = streamDeviceMatch;
                            _monitorLevel.Value = Math.Max(0, Math.Min(100, settings.MonitorLevelPercent == 0 ? 100 : settings.MonitorLevelPercent));
                            _streamLevel.Value = Math.Max(0, Math.Min(100, settings.StreamLevelPercent == 0 ? 100 : settings.StreamLevelPercent));
                            _streamEnabled.IsChecked = settings.StreamEnabled;
                            _streamMuteToggle.IsChecked = settings.StreamMuted;
                            _streamMuted = settings.StreamMuted;
                            _pushToTalkToggle.IsChecked = settings.PushToTalkEnabled;
                            _pushToTalkEnabled = settings.PushToTalkEnabled;
                            _noiseGateEnabled = settings.NoiseGateEnabled;
                            _compressorEnabled = settings.CompressorEnabled;
                            _limiterEnabled = settings.LimiterEnabled;
                            _gateThresholdMilli = settings.GateThresholdMilli > 0 ? Math.Max(5, Math.Min(100, settings.GateThresholdMilli)) : 18;
                            _compressorThresholdPercent = settings.CompressorThresholdPercent > 0 ? Math.Max(20, Math.Min(90, settings.CompressorThresholdPercent)) : 58;
                            _compressorRatio = settings.CompressorRatio > 0 ? Math.Max(2, Math.Min(10, settings.CompressorRatio)) : 3;
                            _gateThresholdSlider.Value = _gateThresholdMilli;
                            _compressorThresholdSlider.Value = _compressorThresholdPercent;
                            _compressorRatioSlider.Value = _compressorRatio;
                            _noiseGateToggle.IsChecked = _noiseGateEnabled;
                            _compressorToggle.IsChecked = _compressorEnabled;
                            _limiterToggle.IsChecked = _limiterEnabled;
                            if (settings.RoutedChannels != null && ApplyRoutedChannelSettings(settings.RoutedChannels))
                                _statusText("Some saved auxiliary input devices are unavailable; their current selections were retained.");
                        }
                    }
                }
            }
            catch { _statusText("Voice Lab settings could not be loaded; defaults are active."); }
            finally
            {
                _selectedEffect = _effectPicker.SelectedItem as string ?? "Clean";
                _gainMilli = (int)Math.Round(_gain.Value * 1000.0);
                _mixPercent = (int)Math.Round(_mix.Value);
                _monitorLevelPercent = (int)Math.Round(_monitorLevel.Value);
                _streamLevelPercent = (int)Math.Round(_streamLevel.Value);
                _streamRoutingEnabled = _streamEnabled.IsChecked == true;
                _streamMuted = _streamMuteToggle.IsChecked == true;
                _pushToTalkEnabled = _pushToTalkToggle.IsChecked == true;
                _monitorEnabled = _monitor.IsChecked == true;
                _loadingSettings = false;
            }
        }

        private void LoadProfiles()
        {
            try
            {
                if (File.Exists(ProfilesPath))
                {
                    using (var stream = File.OpenRead(ProfilesPath))
                    {
                        var serializer = new DataContractJsonSerializer(typeof(List<VoiceLabProfile>));
                        var loaded = serializer.ReadObject(stream) as List<VoiceLabProfile>;
                        if (loaded != null) _profiles.AddRange(loaded.Where(p => p != null && !string.IsNullOrWhiteSpace(p.Name)));
                    }
                }
            }
            catch { _statusText("Saved audio profiles could not be loaded; existing preferences are unchanged."); }
            RefreshProfilePicker();
        }

        private void SaveProfiles()
        {
            try
            {
                string directory = Path.GetDirectoryName(ProfilesPath);
                if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
                using (var stream = File.Create(ProfilesPath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(List<VoiceLabProfile>));
                    serializer.WriteObject(stream, _profiles);
                }
            }
            catch { _statusText("Could not save audio profiles."); }
        }

        private void RefreshProfilePicker(string selectName = null)
        {
            if (_profilePicker == null) return;
            _profilePicker.ItemsSource = null;
            _profilePicker.ItemsSource = _profiles.Select(p => p.Name).ToList();
            if (!string.IsNullOrWhiteSpace(selectName)) _profilePicker.SelectedItem = _profiles.FirstOrDefault(p => string.Equals(p.Name, selectName, StringComparison.OrdinalIgnoreCase))?.Name;
            if (_profilePicker.SelectedItem == null && _profilePicker.Items.Count > 0) _profilePicker.SelectedIndex = 0;
        }

        private void SaveCurrentProfile()
        {
            string name = (_profileName.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name)) { _statusText("Enter a name for this audio profile."); return; }
            if (name.Length > 32) name = name.Substring(0, 32);
            var profile = _profiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (profile == null) { profile = new VoiceLabProfile(); _profiles.Add(profile); }
            profile.Name = name;
            profile.Effect = _effectPicker.SelectedItem as string ?? "Clean";
            profile.GainMilli = _gainMilli;
            profile.MixPercent = _mixPercent;
            profile.Monitor = _monitor.IsChecked == true;
            profile.FxEnabled = _fxEnabled;
            profile.InputDevice = (_inputPicker.SelectedItem as AudioDevice)?.Name;
            profile.OutputDevice = (_outputPicker.SelectedItem as AudioDevice)?.Name;
            profile.MonitorLevelPercent = _monitorLevelPercent;
            profile.StreamLevelPercent = _streamLevelPercent;
            profile.StreamEnabled = _streamRoutingEnabled;
            profile.StreamDevice = (_streamOutputPicker.SelectedItem as AudioDevice)?.Name;
            profile.StreamMuted = _streamMuted;
            profile.PushToTalkEnabled = _pushToTalkEnabled;
            profile.NoiseGateEnabled = _noiseGateEnabled;
            profile.CompressorEnabled = _compressorEnabled;
            profile.LimiterEnabled = _limiterEnabled;
            profile.GateThresholdMilli = _gateThresholdMilli;
            profile.CompressorThresholdPercent = _compressorThresholdPercent;
            profile.CompressorRatio = _compressorRatio;
            profile.RoutedChannels = GetRoutedChannelSettings();
            SaveProfiles();
            RefreshProfilePicker(name);
            _statusText("Saved audio profile: " + name);
        }

        private void ApplySelectedProfile()
        {
            if (_capture != null) { _statusText("Stop the microphone before changing audio profiles."); return; }
            string name = _profilePicker.SelectedItem as string;
            var profile = _profiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (profile == null) { _statusText("Choose a saved audio profile first."); return; }
            _loadingSettings = true;
            try
            {
                if (_effectPicker.Items.Contains(profile.Effect)) _effectPicker.SelectedItem = profile.Effect;
                _gain.Value = Math.Max(_gain.Minimum, Math.Min(_gain.Maximum, profile.GainMilli / 1000.0));
                _mix.Value = Math.Max(_mix.Minimum, Math.Min(_mix.Maximum, profile.MixPercent));
                var inputDevice = _inputPicker.Items.OfType<AudioDevice>().FirstOrDefault(d => string.Equals(d.Name, profile.InputDevice, StringComparison.OrdinalIgnoreCase));
                if (inputDevice != null) _inputPicker.SelectedItem = inputDevice;
                var headphoneDevice = _outputPicker.Items.OfType<AudioDevice>().FirstOrDefault(d => string.Equals(d.Name, profile.OutputDevice, StringComparison.OrdinalIgnoreCase));
                if (headphoneDevice != null) _outputPicker.SelectedItem = headphoneDevice;
                _monitor.IsChecked = profile.Monitor;
                _monitorEnabled = profile.Monitor;
                _fxEnabled = profile.FxEnabled;
                if (_fxToggle != null) _fxToggle.IsChecked = _fxEnabled;
                _monitorLevel.Value = Math.Max(0, Math.Min(100, profile.MonitorLevelPercent == 0 ? 100 : profile.MonitorLevelPercent));
                _streamLevel.Value = Math.Max(0, Math.Min(100, profile.StreamLevelPercent == 0 ? 100 : profile.StreamLevelPercent));
                _streamRoutingEnabled = profile.StreamEnabled;
                _streamEnabled.IsChecked = _streamRoutingEnabled;
                _streamMuted = profile.StreamMuted;
                _streamMuteToggle.IsChecked = _streamMuted;
                _pushToTalkEnabled = profile.PushToTalkEnabled;
                _pushToTalkToggle.IsChecked = _pushToTalkEnabled;
                _pushToTalkHeld = false;
                _noiseGateEnabled = profile.NoiseGateEnabled;
                _compressorEnabled = profile.CompressorEnabled;
                _limiterEnabled = profile.LimiterEnabled;
                _gateThresholdMilli = profile.GateThresholdMilli > 0 ? Math.Max(5, Math.Min(100, profile.GateThresholdMilli)) : 18;
                _compressorThresholdPercent = profile.CompressorThresholdPercent > 0 ? Math.Max(20, Math.Min(90, profile.CompressorThresholdPercent)) : 58;
                _compressorRatio = profile.CompressorRatio > 0 ? Math.Max(2, Math.Min(10, profile.CompressorRatio)) : 3;
                _gateThresholdSlider.Value = _gateThresholdMilli;
                _compressorThresholdSlider.Value = _compressorThresholdPercent;
                _compressorRatioSlider.Value = _compressorRatio;
                _noiseGateToggle.IsChecked = _noiseGateEnabled;
                _compressorToggle.IsChecked = _compressorEnabled;
                _limiterToggle.IsChecked = _limiterEnabled;
                bool missingRoutedDevice = ApplyRoutedChannelSettings(profile.RoutedChannels);
                var streamDevice = _streamOutputPicker.Items.OfType<AudioDevice>().FirstOrDefault(d => string.Equals(d.Name, profile.StreamDevice, StringComparison.OrdinalIgnoreCase));
                if (streamDevice != null) _streamOutputPicker.SelectedItem = streamDevice;
                _selectedEffect = _effectPicker.SelectedItem as string ?? "Clean";
                _gainMilli = (int)Math.Round(_gain.Value * 1000.0);
                _mixPercent = (int)Math.Round(_mix.Value);
                _statusText("Loaded audio profile: " + profile.Name +
                    (inputDevice == null && !string.IsNullOrWhiteSpace(profile.InputDevice) ? " (saved microphone unavailable; current device retained)" : string.Empty) +
                    (headphoneDevice == null && !string.IsNullOrWhiteSpace(profile.OutputDevice) ? " (saved headphone output unavailable; current device retained)" : string.Empty) +
                    (streamDevice == null && !string.IsNullOrWhiteSpace(profile.StreamDevice) ? " (saved stream output unavailable; current device retained)" : string.Empty) +
                    (missingRoutedDevice ? " (one or more saved auxiliary inputs unavailable; current selections retained)" : string.Empty));
            }
            finally { _loadingSettings = false; }
            SaveSettings();
        }

        private void ExportProfiles()
        {
            if (_profiles.Count == 0) { _statusText("There are no audio profiles to export."); return; }
            var dialog = new SaveFileDialog
            {
                Title = "Export Wicked Voice Lab profiles",
                Filter = "Wicked audio profiles (*.wicked-audio.json)|*.wicked-audio.json|JSON files (*.json)|*.json",
                FileName = "Wicked-Voice-Profiles.wicked-audio.json",
                AddExtension = true,
                DefaultExt = ".wicked-audio.json"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                using (var stream = File.Create(dialog.FileName))
                {
                    var serializer = new DataContractJsonSerializer(typeof(List<VoiceLabProfile>));
                    serializer.WriteObject(stream, _profiles);
                }
                _statusText("Exported " + _profiles.Count + " audio profile(s).");
            }
            catch (Exception ex) { _statusText("Profile export failed: " + ex.Message); }
        }

        private void ImportProfiles()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Import Wicked Voice Lab profiles",
                Filter = "Wicked audio profiles (*.wicked-audio.json;*.json)|*.wicked-audio.json;*.json|All files (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                List<VoiceLabProfile> imported;
                using (var stream = File.OpenRead(dialog.FileName))
                {
                    var serializer = new DataContractJsonSerializer(typeof(List<VoiceLabProfile>));
                    imported = serializer.ReadObject(stream) as List<VoiceLabProfile>;
                }
                if (imported == null || imported.Count == 0)
                {
                    _statusText("The selected file contains no audio profiles.");
                    return;
                }

                int added = 0;
                int updated = 0;
                foreach (var profile in imported.Where(p => p != null && !string.IsNullOrWhiteSpace(p.Name)))
                {
                    profile.Name = profile.Name.Trim();
                    if (profile.Name.Length > 32) profile.Name = profile.Name.Substring(0, 32);
                    profile.GainMilli = Math.Max(0, Math.Min(2000, profile.GainMilli));
                    profile.MixPercent = Math.Max(0, Math.Min(100, profile.MixPercent));
                    profile.MonitorLevelPercent = Math.Max(0, Math.Min(100, profile.MonitorLevelPercent));
                    profile.StreamLevelPercent = Math.Max(0, Math.Min(100, profile.StreamLevelPercent));
                    profile.GateThresholdMilli = profile.GateThresholdMilli > 0 ? Math.Max(5, Math.Min(100, profile.GateThresholdMilli)) : 18;
                    profile.CompressorThresholdPercent = profile.CompressorThresholdPercent > 0 ? Math.Max(20, Math.Min(90, profile.CompressorThresholdPercent)) : 58;
                    profile.CompressorRatio = profile.CompressorRatio > 0 ? Math.Max(2, Math.Min(10, profile.CompressorRatio)) : 3;
                    var existing = _profiles.FirstOrDefault(p => string.Equals(p.Name, profile.Name, StringComparison.OrdinalIgnoreCase));
                    if (existing == null) { _profiles.Add(profile); added++; }
                    else
                    {
                        int index = _profiles.IndexOf(existing);
                        _profiles[index] = profile;
                        updated++;
                    }
                }
                if (added + updated == 0)
                {
                    _statusText("No valid named audio profiles were found in that file.");
                    return;
                }
                SaveProfiles();
                RefreshProfilePicker();
                _statusText("Imported " + added + " new and updated " + updated + " existing audio profile(s).");
            }
            catch (Exception ex) { _statusText("Profile import failed; existing profiles were left unchanged: " + ex.Message); }
        }

        private void DeleteSelectedProfile()
        {
            string name = _profilePicker.SelectedItem as string;
            var profile = _profiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (profile == null) { _statusText("Choose a saved audio profile to delete."); return; }
            _profiles.Remove(profile);
            SaveProfiles();
            RefreshProfilePicker();
            _statusText("Deleted audio profile: " + name);
        }

        // Steam Input can map Deck back buttons to F8/F9/F10. These shortcuts also work on desktop.
        private void HandleDeckShortcut(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (System.Windows.Input.Keyboard.FocusedElement is TextBox) return;
            if (e.Key == System.Windows.Input.Key.F8)
            {
                _micMuted = !_micMuted;
                _statusText(_micMuted ? "Microphone muted (F8)." : "Microphone unmuted (F8).");
                e.Handled = true;
            }
            else if (e.Key == System.Windows.Input.Key.F9)
            {
                _fxEnabled = !_fxEnabled;
                _statusText(_fxEnabled ? "Voice effects enabled (F9)." : "Voice effects bypassed (F9).");
                e.Handled = true;
            }
            else if (e.Key == System.Windows.Input.Key.F10)
            {
                _monitor.IsChecked = _monitor.IsChecked != true;
                SaveSettings();
                _statusText(_monitor.IsChecked == true ? "Microphone monitoring enabled (F10)." : "Microphone monitoring disabled (F10).");
                e.Handled = true;
            }
            else if (e.Key == System.Windows.Input.Key.F11)
            {
                _streamMuted = !_streamMuted;
                _streamMuteToggle.IsChecked = _streamMuted;
                SaveSettings();
                _statusText(_streamMuted ? "Stream bus muted (F11)." : "Stream bus unmuted (F11).");
                e.Handled = true;
            }
            else if (e.Key == System.Windows.Input.Key.F12 && _pushToTalkEnabled)
            {
                _pushToTalkHeld = true;
                e.Handled = true;
            }
        }

        private void HandleDeckShortcutKeyUp(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.F12)
            {
                _pushToTalkHeld = false;
                e.Handled = true;
            }
        }

        private void SaveSettings()
        {
            if (_loadingSettings || _effectPicker == null || _gain == null || _mix == null) return;
            try
            {
                string directory = Path.GetDirectoryName(SettingsPath);
                if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
                var input = _inputPicker.SelectedItem as AudioDevice;
                var output = _outputPicker.SelectedItem as AudioDevice;
                var settings = new VoiceLabSettings
                {
                    Effect = _effectPicker.SelectedItem as string ?? "Clean",
                    GainMilli = (int)Math.Round(_gain.Value * 1000.0),
                    MixPercent = (int)Math.Round(_mix.Value),
                    Monitor = _monitor.IsChecked == true,
                    InputDevice = input == null ? null : input.Name,
                    OutputDevice = output == null ? null : output.Name,
                    StreamDevice = (_streamOutputPicker.SelectedItem as AudioDevice)?.Name,
                    MonitorLevelPercent = _monitorLevelPercent,
                    StreamLevelPercent = _streamLevelPercent,
                    StreamEnabled = _streamEnabled.IsChecked == true,
                    StreamMuted = _streamMuted,
                    PushToTalkEnabled = _pushToTalkEnabled,
                    NoiseGateEnabled = _noiseGateEnabled,
                    CompressorEnabled = _compressorEnabled,
                    LimiterEnabled = _limiterEnabled,
                    GateThresholdMilli = _gateThresholdMilli,
                    CompressorThresholdPercent = _compressorThresholdPercent,
                    CompressorRatio = _compressorRatio,
                    RoutedChannels = GetRoutedChannelSettings()
                };
                using (var stream = File.Create(SettingsPath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(VoiceLabSettings));
                    serializer.WriteObject(stream, settings);
                }
            }
            catch { _statusText("Could not save Voice Lab preferences."); }
        }

        private static TextBlock Label(string value)
        {
            return new TextBlock { Text = value, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.LightGray };
        }

        private void RefreshDevices()
        {
            if (_capture != null)
            {
                _statusText("Stop the microphone before refreshing audio devices.");
                return;
            }

            string inputName = (_inputPicker.SelectedItem as AudioDevice)?.Name;
            string outputName = (_outputPicker.SelectedItem as AudioDevice)?.Name;
            string streamName = (_streamOutputPicker.SelectedItem as AudioDevice)?.Name;
            _inputPicker.Items.Clear();
            _outputPicker.Items.Clear();
            _streamOutputPicker.Items.Clear();
            LoadInputs();
            LoadOutputs();
            LoadStreamOutputs();

            var input = _inputPicker.Items.OfType<AudioDevice>().FirstOrDefault(d =>
                string.Equals(d.Name, inputName, StringComparison.OrdinalIgnoreCase));
            var output = _outputPicker.Items.OfType<AudioDevice>().FirstOrDefault(d =>
                string.Equals(d.Name, outputName, StringComparison.OrdinalIgnoreCase));
            if (input != null) _inputPicker.SelectedItem = input;
            if (output != null) _outputPicker.SelectedItem = output;
            var stream = _streamOutputPicker.Items.OfType<AudioDevice>().FirstOrDefault(d => string.Equals(d.Name, streamName, StringComparison.OrdinalIgnoreCase));
            if (stream != null) _streamOutputPicker.SelectedItem = stream;
            SaveSettings();
            _statusText("Audio devices refreshed. " + _inputPicker.Items.Count + " microphone(s), " +
                _outputPicker.Items.Count + " playback device(s) detected.");
        }

        private void LoadInputs()
        {
            try
            {
                for (int i = 0; i < WaveIn.DeviceCount; i++)
                {
                    var caps = WaveIn.GetCapabilities(i);
                    _inputPicker.Items.Add(new AudioDevice { Index = i, Name = caps.ProductName });
                }
                if (_inputPicker.Items.Count > 0) _inputPicker.SelectedIndex = 0;
                else _statusText("No microphone devices were detected by Windows.");
            }
            catch (Exception ex) { _statusText("Could not enumerate microphones: " + ex.Message); }
        }

        private void LoadStreamOutputs()
        {
            try
            {
                for (int i = 0; i < WaveOut.DeviceCount; i++)
                {
                    var caps = WaveOut.GetCapabilities(i);
                    _streamOutputPicker.Items.Add(new AudioDevice { Index = i, Name = caps.ProductName });
                }
                if (_streamOutputPicker.Items.Count > 0) _streamOutputPicker.SelectedIndex = 0;
            }
            catch (Exception ex) { _statusText("Could not enumerate stream outputs: " + ex.Message); }
        }

        private void LoadOutputs()
        {
            try
            {
                for (int i = 0; i < WaveOut.DeviceCount; i++)
                {
                    var caps = WaveOut.GetCapabilities(i);
                    _outputPicker.Items.Add(new AudioDevice { Index = i, Name = caps.ProductName });
                }
                if (_outputPicker.Items.Count > 0) _outputPicker.SelectedIndex = 0;
            }
            catch (Exception ex) { _statusText("Could not enumerate playback devices: " + ex.Message); }
        }

        private void _statusText(string value)
        {
            if (_status != null) _status.Text = value;
        }

        private void Start()
        {
            if (_capture != null) return;
            if (_inputPicker.SelectedItem == null)
            {
                _statusText("Select an available microphone first.");
                return;
            }

            try
            {
                var selected = (AudioDevice)_inputPicker.SelectedItem;
                var capture = new WaveInEvent
                {
                    DeviceNumber = selected.Index,
                    WaveFormat = _format,
                    BufferMilliseconds = 20,
                    NumberOfBuffers = 3
                };
                // Register each device as soon as it is created so Stop() can
                // dispose it if a later device fails during initialization.
                _capture = capture;
                if (_monitor.IsChecked == true && _streamEnabled.IsChecked == true && _outputPicker.SelectedItem is AudioDevice headphoneDevice && _streamOutputPicker.SelectedItem is AudioDevice streamDeviceSelected && headphoneDevice.Index == streamDeviceSelected.Index)
                    throw new InvalidOperationException("Choose different devices for headphones and stream output so the two mixes do not play twice through the same endpoint.");

                var buffer = new BufferedWaveProvider(_format)
                {
                    BufferDuration = TimeSpan.FromMilliseconds(500),
                    DiscardOnBufferOverflow = true,
                    ReadFully = true
                };
                var streamBuffer = new BufferedWaveProvider(_format)
                {
                    BufferDuration = TimeSpan.FromMilliseconds(500),
                    DiscardOnBufferOverflow = true,
                    ReadFully = true
                };
                var headphoneMixer = new Pcm16Mixer(_format);
                var streamMixer = new Pcm16Mixer(_format);
                headphoneMixer.AddInput(buffer);
                streamMixer.AddInput(streamBuffer);
                foreach (var channel in _routedChannels)
                {
                    channel.HeadphoneBuffer = new BufferedWaveProvider(_format) { BufferDuration = TimeSpan.FromMilliseconds(500), DiscardOnBufferOverflow = true, ReadFully = true };
                    channel.StreamBuffer = new BufferedWaveProvider(_format) { BufferDuration = TimeSpan.FromMilliseconds(500), DiscardOnBufferOverflow = true, ReadFully = true };
                    headphoneMixer.AddInput(channel.HeadphoneBuffer);
                    streamMixer.AddInput(channel.StreamBuffer);
                }
                var selectedProcess = _processPicker == null ? null : _processPicker.SelectedItem as RunningAudioProcess;
                if (selectedProcess != null)
                {
                    _processHeadphoneBuffer = new BufferedWaveProvider(_format) { BufferDuration = TimeSpan.FromMilliseconds(500), DiscardOnBufferOverflow = true, ReadFully = true };
                    _processStreamBuffer = new BufferedWaveProvider(_format) { BufferDuration = TimeSpan.FromMilliseconds(500), DiscardOnBufferOverflow = true, ReadFully = true };
                    headphoneMixer.AddInput(_processHeadphoneBuffer);
                    streamMixer.AddInput(_processStreamBuffer);
                }
                WaveOutEvent output = null;
                WaveOutEvent streamOutput = null;
                if (_outputPicker.SelectedItem != null)
                {
                    var outputDevice = (AudioDevice)_outputPicker.SelectedItem;
                    output = new WaveOutEvent { DeviceNumber = outputDevice.Index, DesiredLatency = 80, NumberOfBuffers = 3 };
                    _output = output;
                    output.Init(headphoneMixer);
                    output.Play();
                }
                else if (_monitor.IsChecked == true) throw new InvalidOperationException("Select a headphone playback device first.");
                if (_streamEnabled.IsChecked == true)
                {
                    if (_streamOutputPicker.SelectedItem == null) throw new InvalidOperationException("Select a stream output device (for example, a virtual audio cable).");
                    var streamDevice = (AudioDevice)_streamOutputPicker.SelectedItem;
                    streamOutput = new WaveOutEvent { DeviceNumber = streamDevice.Index, DesiredLatency = 80, NumberOfBuffers = 3 };
                    _streamOutput = streamOutput;
                    streamOutput.Init(streamMixer);
                    streamOutput.Play();
                }
                capture.DataAvailable += OnDataAvailable;
                capture.RecordingStopped += OnRecordingStopped;
                _buffer = buffer;
                _streamBuffer = streamBuffer;
                _headphoneMixer = headphoneMixer;
                _streamMixer = streamMixer;
                _output = output;
                _streamOutput = streamOutput;
                _capture = capture;
                capture.StartRecording();
                StartRoutedChannels(selected.Index);
                if (selectedProcess != null) StartProcessLoopback(selectedProcess);
                _inputPicker.IsEnabled = false;
                _outputPicker.IsEnabled = false;
                _streamOutputPicker.IsEnabled = false;
                _streamEnabled.IsEnabled = false;
                foreach (var channel in _routedChannels) channel.DevicePicker.IsEnabled = false;
                if (_processPicker != null) _processPicker.IsEnabled = false;
                if (_processSearch != null) _processSearch.IsEnabled = false;
                _statusText("Microphone active: " + selected.Name + (_monitor.IsChecked == true ? " • headphones: " + _outputPicker.SelectedItem : " • headphones off") + (_streamEnabled.IsChecked == true ? " • stream: " + _streamOutputPicker.SelectedItem : " • stream off"));
            }
            catch (Exception ex)
            {
                Stop();
                _statusText("Microphone could not start: " + ex.Message + " Check Windows microphone privacy permissions and device availability.");
            }
        }

        private void LoadRunningProcesses()
        {
            if (_processPicker == null || _capture != null) return;
            _availableProcesses.Clear();
            foreach (Process process in Process.GetProcesses())
            {
                try
                {
                    if (process.Id == Process.GetCurrentProcess().Id) continue;
                    string name = process.ProcessName;
                    long startTimeUtcTicks = process.StartTime.ToUniversalTime().Ticks;
                    _availableProcesses.Add(new RunningAudioProcess { Id = process.Id, StartTimeUtcTicks = startTimeUtcTicks, Name = name });
                }
                catch { }
                finally { process.Dispose(); }
            }
            _availableProcesses.Sort((left, right) =>
            {
                int byName = StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
                return byName != 0 ? byName : left.Id.CompareTo(right.Id);
            });
            ApplyProcessFilter();
        }

        private void ApplyProcessFilter()
        {
            if (_processPicker == null) return;
            int selectedPid = (_processPicker.SelectedItem as RunningAudioProcess)?.Id ?? 0;
            string filter = _processSearch?.Text?.Trim() ?? string.Empty;
            _processPicker.Items.Clear();
            _processPicker.Items.Add("Disabled — choose an application");
            int selectedIndex = 0;
            foreach (RunningAudioProcess process in _availableProcesses)
            {
                if (filter.Length > 0 && process.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                _processPicker.Items.Add(process);
                if (process.Id == selectedPid) selectedIndex = _processPicker.Items.Count - 1;
            }
            _processPicker.SelectedIndex = selectedIndex;
        }

        private static string SafeProcessName(Process process)
        {
            try { return process.ProcessName; } catch { return string.Empty; }
        }

        private bool AnyRoutedChannelSolo()
        {
            return _processIsSolo || _routedChannels.Any(channel => channel.IsSolo);
        }

        private async void StartProcessLoopback(RunningAudioProcess target)
        {
            var client = new ProcessLoopbackCaptureClient();
            client.AudioPacket += packet =>
            {
                // A previous async start can finish after Stop() and a newer capture
                // session. Never let packets from that stale helper enter the new mix.
                if (ReferenceEquals(_processCapture, client)) OnProcessAudioPacket(packet);
            };
            client.StatusChanged += message =>
            {
                if (!_closing) Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!_closing && ReferenceEquals(_processCapture, client))
                        _statusText("App capture: " + message);
                }));
            };
            _processCapture = client;
            string helperPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VoiceCaptureHost", "WickedMusic.VoiceCaptureHost.exe");
            try
            {
                await client.StartAsync(helperPath, target.Id, target.StartTimeUtcTicks, true, System.Threading.CancellationToken.None);
                // StartAsync is asynchronous. The user may have stopped capture or
                // selected a new session while helper activation was still pending.
                if (_closing || _capture == null || !ReferenceEquals(_processCapture, client))
                {
                    if (ReferenceEquals(_processCapture, client)) _processCapture = null;
                    client.Dispose();
                    return;
                }
                _statusText("Capturing application audio: " + target.Name + " (PID " + target.Id + ").");
            }
            catch (Exception ex)
            {
                bool ownsCurrentSession = ReferenceEquals(_processCapture, client);
                if (ownsCurrentSession) _processCapture = null;
                client.Dispose();
                if (ownsCurrentSession && !_closing)
                    _statusText("Application capture unavailable: " + ex.Message);
            }
        }

        private void OnProcessAudioPacket(byte[] packet)
        {
            var headphoneTarget = _processHeadphoneBuffer;
            var streamTarget = _processStreamBuffer;
            if (packet == null || packet.Length < 2 || (headphoneTarget == null && streamTarget == null)) return;
            bool soloActive = AnyRoutedChannelSolo();
            bool audible = !_processIsMuted && (!soloActive || _processIsSolo);
            bool toHeadphones = audible && _processToHeadphones && _monitorEnabled && headphoneTarget != null;
            bool toStream = audible && _processToStream && _streamRoutingEnabled && !_streamMuted && streamTarget != null;
            if (_processHeadphoneScratch.Length < packet.Length) _processHeadphoneScratch = new byte[packet.Length];
            if (_processStreamScratch.Length < packet.Length) _processStreamScratch = new byte[packet.Length];
            byte[] headphoneBytes = _processHeadphoneScratch;
            byte[] streamBytes = _processStreamScratch;
            double targetGain = _processGainMilli / 1000.0;
            double currentGain = _processCurrentGain;
            const double gainRampStep = 2.0 / 441.0;
            double peak = 0.0;
            for (int i = 0; i + 1 < packet.Length; i += 2)
            {
                if (currentGain < targetGain) currentGain = Math.Min(targetGain, currentGain + gainRampStep);
                else if (currentGain > targetGain) currentGain = Math.Max(targetGain, currentGain - gainRampStep);
                short raw = (short)(packet[i] | (packet[i + 1] << 8));
                double scaled = raw / 32768.0 * currentGain;
                peak = Math.Max(peak, Math.Abs(scaled));
                short value = (short)(Math.Max(-1.0, Math.Min(1.0, scaled)) * 32767.0);
                headphoneBytes[i] = streamBytes[i] = (byte)(value & 0xff);
                headphoneBytes[i + 1] = streamBytes[i + 1] = (byte)((value >> 8) & 0xff);
            }
            _processCurrentGain = currentGain;
            try
            {
                if (toHeadphones) headphoneTarget.AddSamples(headphoneBytes, 0, packet.Length);
                if (toStream) streamTarget.AddSamples(streamBytes, 0, packet.Length);
            }
            catch { }
            int now = Environment.TickCount;
            if (!_closing && now - _processLastMeterUpdate >= 80)
            {
                _processLastMeterUpdate = now;
                double meter = audible ? Math.Min(100.0, peak * 100.0) : 0.0;
                Dispatcher.BeginInvoke(new Action(() => { if (!_closing && _processMeter != null) _processMeter.Value = meter; }));
            }
        }

        private void StartRoutedChannels(int microphoneDeviceIndex)
        {
            var usedDevices = new HashSet<int> { microphoneDeviceIndex };
            foreach (var channel in _routedChannels)
            {
                var selected = channel.DevicePicker.SelectedItem as AudioDevice;
                if (selected == null || selected.Index < 0) continue;
                if (!usedDevices.Add(selected.Index))
                {
                    _statusText(channel.Name + " skipped: each live input channel needs a different recording endpoint.");
                    continue;
                }
                try
                {
                    var input = new WaveInEvent { DeviceNumber = selected.Index, WaveFormat = _format, BufferMilliseconds = 20, NumberOfBuffers = 3 };
                    input.DataAvailable += (sender, args) => OnRoutedChannelDataAvailable(channel, args);
                    input.RecordingStopped += (sender, args) =>
                    {
                        if (args.Exception != null && !_closing)
                            Dispatcher.BeginInvoke(new Action(() => _statusText(channel.Name + " input stopped: " + args.Exception.Message)));
                    };
                    channel.Capture = input;
                    input.StartRecording();
                }
                catch (Exception ex)
                {
                    if (channel.Capture != null) { try { channel.Capture.Dispose(); } catch { } channel.Capture = null; }
                    _statusText(channel.Name + " could not start: " + ex.Message);
                }
            }
        }

        private void OnRoutedChannelDataAvailable(RoutedInputChannel channel, WaveInEventArgs e)
        {
            var headphoneTarget = channel.HeadphoneBuffer;
            var streamTarget = channel.StreamBuffer;
            if (e.BytesRecorded <= 0 || (headphoneTarget == null && streamTarget == null)) return;
            bool soloActive = AnyRoutedChannelSolo();
            bool audible = !channel.IsMuted && (!soloActive || channel.IsSolo);
            int gainMilli = channel.GainMilli;
            double peak = 0.0;
            bool toHeadphones = audible && channel.ToHeadphones && _monitorEnabled;
            bool toStream = audible && channel.ToStream && _streamRoutingEnabled && !_streamMuted;
            if (channel.OutputScratch.Length < e.BytesRecorded) channel.OutputScratch = new byte[e.BytesRecorded];
            var output = channel.OutputScratch;
            double targetGain = gainMilli / 1000.0;
            double currentGain = channel.CurrentGain;
            // At 44.1 kHz this reaches a full-scale 0-to-200% change in about 10 ms.
            // The ramp is applied per sample, avoiding clicks when a fader is moved.
            const double gainRampStep = 2.0 / 441.0;
            for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
            {
                if (currentGain < targetGain) currentGain = Math.Min(targetGain, currentGain + gainRampStep);
                else if (currentGain > targetGain) currentGain = Math.Max(targetGain, currentGain - gainRampStep);
                short raw = BitConverter.ToInt16(e.Buffer, i);
                double scaled = raw / 32768.0 * currentGain;
                peak = Math.Max(peak, Math.Abs(scaled));
                short value = (short)(Math.Max(-1.0, Math.Min(1.0, scaled)) * 32767.0);
                output[i] = (byte)(value & 0xff);
                output[i + 1] = (byte)((value >> 8) & 0xff);
            }
            channel.CurrentGain = currentGain;
            int now = Environment.TickCount;
            if (!_closing && now - channel.LastMeterUpdate >= 80)
            {
                channel.LastMeterUpdate = now;
                double meter = Math.Min(100.0, peak * 100.0);
                Dispatcher.BeginInvoke(new Action(() => { if (!_closing && channel.Meter != null) channel.Meter.Value = meter; }));
            }
            try
            {
                if (toHeadphones && headphoneTarget != null) headphoneTarget.AddSamples(output, 0, e.BytesRecorded);
                if (toStream && streamTarget != null) streamTarget.AddSamples(output, 0, e.BytesRecorded);
            }
            catch { }
        }

        private void StopRoutedChannels()
        {
            foreach (var channel in _routedChannels)
            {
                var input = channel.Capture;
                channel.Capture = null;
                if (input == null) continue;
                try { input.StopRecording(); } catch { }
                try { input.Dispose(); } catch { }
            }
        }

        private void OnDataAvailable(object sender, WaveInEventArgs e)
        {
            var target = _buffer;
            var streamTarget = _streamBuffer;
            if (target == null || streamTarget == null || e.BytesRecorded <= 0) return;
            if (_processedScratch.Length < e.BytesRecorded) _processedScratch = new byte[e.BytesRecorded];
            if (_headphoneScratch.Length < e.BytesRecorded) _headphoneScratch = new byte[e.BytesRecorded];
            if (_streamScratch.Length < e.BytesRecorded) _streamScratch = new byte[e.BytesRecorded];
            var processed = _processedScratch;
            var headphoneBytes = _headphoneScratch;
            var streamBytes = _streamScratch;
            double headphoneGain = _monitorLevelPercent / 100.0;
            double streamGain = _streamLevelPercent / 100.0;
            // Read cached UI settings without synchronously blocking the audio-capture thread.
            string effect = _selectedEffect;
            double gain = _gainMilli / 1000.0;
            double mix = _fxEnabled ? _mixPercent / 100.0 : 0.0;
            bool muted = _micMuted;
            bool pttBlocked = _pushToTalkEnabled && !_pushToTalkHeld;
            bool bleeping = _bleepActive;
            bool noiseGate = _noiseGateEnabled;
            bool compressor = _compressorEnabled;
            double peakLevel = 0.0;
            double outputPeakLevel = 0.0;
            double headphonePeakLevel = 0.0;
            double streamPeakLevel = 0.0;

            for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
            {
                short raw = BitConverter.ToInt16(e.Buffer, i);
                double inputLevel = Math.Abs(raw / 32768.0);
                if (inputLevel > peakLevel) peakLevel = inputLevel;
                double dry = raw / 32768.0 * gain;
                double sample = dry;
                if (effect == "Robot")
                {
                    sample *= 0.35 + 0.65 * Math.Sin(_phase);
                    _phase += 2.0 * Math.PI * 42.0 / _format.SampleRate;
                    if (_phase >= 2.0 * Math.PI) _phase -= 2.0 * Math.PI;
                }
                else if (effect == "Radio")
                {
                    _filterState += (float)(0.22 * (sample - _filterState));
                    sample = Math.Round(_filterState * 24.0) / 24.0;
                }
                else if (effect == "Monster")
                {
                    _filterState += (float)(0.12 * (sample - _filterState));
                    sample = Math.Tanh(_filterState * 3.2) * 0.95;
                }
                else if (effect == "Alien")
                {
                    sample *= Math.Sin(_phase);
                    _phase += 2.0 * Math.PI * 95.0 / _format.SampleRate;
                    if (_phase >= 2.0 * Math.PI) _phase -= 2.0 * Math.PI;
                }
                else if (effect == "Echo")
                {
                    float delayed = _echoBuffer[_echoIndex];
                    _echoBuffer[_echoIndex] = (float)Math.Max(-1.0, Math.Min(1.0, sample + delayed * 0.28));
                    _echoIndex++;
                    if (_echoIndex >= _echoBuffer.Length) _echoIndex = 0;
                    sample = Math.Max(-1.0, Math.Min(1.0, sample + delayed * 0.48));
                }
                else if (effect == "Telephone" || effect == "Megaphone" || effect == "Deep Radio")
                {
                    _filterState += (float)((effect == "Deep Radio" ? 0.075 : 0.32) * (sample - _filterState));
                    double high = sample - _filterState;
                    sample = effect == "Telephone" ? (_filterState * 0.65 + high * 1.8) :
                        effect == "Megaphone" ? Math.Tanh((high * 1.6 + _filterState * 0.25) * 2.2) :
                        Math.Tanh((_filterState * 1.8 + high * 0.22) * 1.7);
                    if (effect == "Deep Radio") sample = Math.Round(sample * 18.0) / 18.0;
                }
                else if (effect == "Underwater")
                {
                    _filterState += (float)(0.045 * (sample - _filterState));
                    sample = _filterState * 1.35;
                }
                else if (effect == "Demon")
                {
                    _filterState += (float)(0.16 * (sample - _filterState));
                    sample = Math.Tanh((_filterState * 1.9 + sample * 0.45) * 2.7);
                    sample *= 0.82 + 0.18 * Math.Sin(_phase);
                    _phase += 2.0 * Math.PI * 5.2 / _format.SampleRate;
                    if (_phase >= 2.0 * Math.PI) _phase -= 2.0 * Math.PI;
                }
                else if (effect == "Space")
                {
                    float delayed = _echoBuffer[_echoIndex];
                    _echoBuffer[_echoIndex] = (float)Math.Max(-1.0, Math.Min(1.0, sample + delayed * 0.18));
                    _echoIndex++;
                    if (_echoIndex >= _echoBuffer.Length) _echoIndex = 0;
                    sample = sample * 0.72 + delayed * 0.58;
                    sample *= 0.72 + 0.28 * Math.Sin(_phase);
                    _phase += 2.0 * Math.PI * 0.7 / _format.SampleRate;
                    if (_phase >= 2.0 * Math.PI) _phase -= 2.0 * Math.PI;
                }
                else if (effect == "Vintage")
                {
                    _filterState += (float)(0.18 * (sample - _filterState));
                    sample = Math.Round((_filterState * 0.9 + (sample - _filterState) * 0.35) * 48.0) / 48.0;
                }
                else if (effect == "Cyborg")
                {
                    sample *= 0.55 + 0.45 * Math.Sin(_phase);
                    _phase += 2.0 * Math.PI * 63.0 / _format.SampleRate;
                    if (_phase >= 2.0 * Math.PI) _phase -= 2.0 * Math.PI;
                    sample = Math.Tanh(sample * 2.4);
                }
                sample = dry * (1.0 - mix) + sample * mix;
                double absoluteSample = Math.Abs(sample);
                double envelopeCoefficient = absoluteSample > _dynamicsEnvelope ? 0.22 : 0.0025;
                _dynamicsEnvelope += envelopeCoefficient * (absoluteSample - _dynamicsEnvelope);
                if (noiseGate && _dynamicsEnvelope < _gateThresholdMilli / 1000.0) sample *= 0.12;
                if (compressor)
                {
                    double magnitude = Math.Abs(sample);
                    double threshold = _compressorThresholdPercent / 100.0;
                    double ratio = Math.Max(2, _compressorRatio);
                    if (magnitude > threshold) sample = Math.Sign(sample) * (threshold + (magnitude - threshold) / ratio);
                }
                if (muted || pttBlocked) sample = 0.0;
                else if (bleeping)
                {
                    sample = Math.Sin(_bleepPhase) * 0.22;
                    _bleepPhase += 2.0 * Math.PI * 1000.0 / _format.SampleRate;
                    if (_bleepPhase >= 2.0 * Math.PI) _bleepPhase -= 2.0 * Math.PI;
                }
                if (_limiterEnabled)
                {
                    const double ceiling = 0.891250938; // -1 dBFS
                    double magnitude = Math.Abs(sample);
                    double targetGain = magnitude > ceiling ? ceiling / magnitude : 1.0;
                    if (targetGain < _limiterGain) _limiterGain = targetGain;
                    else _limiterGain += (targetGain - _limiterGain) * 0.000453; // approximately 50 ms release at 44.1 kHz
                    sample *= _limiterGain;
                }
                else _limiterGain = 1.0;
                sample = Math.Max(-1.0, Math.Min(1.0, sample));
                double outputMagnitude = Math.Abs(sample);
                if (outputMagnitude > outputPeakLevel) outputPeakLevel = outputMagnitude;
                short value = (short)(sample * 32767.0);
                processed[i] = (byte)(value & 0xff);
                processed[i + 1] = (byte)((value >> 8) & 0xff);
                short headphoneValue = (short)(Math.Max(-1.0, Math.Min(1.0, sample * headphoneGain)) * 32767.0);
                double headphoneMagnitude = Math.Abs(sample * headphoneGain);
                double streamMagnitude = Math.Abs(sample * streamGain);
                if (headphoneMagnitude > headphonePeakLevel) headphonePeakLevel = headphoneMagnitude;
                if (streamMagnitude > streamPeakLevel) streamPeakLevel = streamMagnitude;
                short streamValue = (short)(Math.Max(-1.0, Math.Min(1.0, sample * streamGain)) * 32767.0);
                headphoneBytes[i] = (byte)(headphoneValue & 0xff);
                headphoneBytes[i + 1] = (byte)((headphoneValue >> 8) & 0xff);
                streamBytes[i] = (byte)(streamValue & 0xff);
                streamBytes[i + 1] = (byte)((streamValue >> 8) & 0xff);
            }
            if (!_monitorEnabled) headphonePeakLevel = 0.0;
            if (!_streamRoutingEnabled || _streamMuted) streamPeakLevel = 0.0;
            try
            {
                if (_monitorEnabled) target.AddSamples(headphoneBytes, 0, headphoneBytes.Length);
                if (_streamRoutingEnabled && !_streamMuted) streamTarget.AddSamples(streamBytes, 0, streamBytes.Length);
            }
            catch { }
            try
            {
                lock (_recordLock)
                {
                    if (_recordWriter != null) _recordWriter.Write(processed, 0, processed.Length);
                }
            }
            catch { }
            int now = Environment.TickCount;
            if (!_closing && now - _lastMeterUpdate >= 80)
            {
                _lastMeterUpdate = now;
                double meterValue = peakLevel * 100.0;
                double outputMeterValue = outputPeakLevel * 100.0;
                double headphoneMeterValue = _headphoneMixer == null ? 0.0 : _headphoneMixer.PeakPercent;
                double streamMeterValue = _streamMixer == null ? 0.0 : _streamMixer.PeakPercent;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!_closing)
                    {
                        _inputLevel.Value = meterValue;
                        _outputLevel.Value = outputMeterValue;
                        _headphoneBusLevel.Value = headphoneMeterValue;
                        _streamBusLevel.Value = streamMeterValue;
                    }
                }));
            }
        }

        private void ToggleTestRecording()
        {
            lock (_recordLock)
            {
                if (_recordWriter != null)
                {
                    _recordWriter.Dispose();
                    _recordWriter = null;
                    _recordPath = null;
                    _recordButton.Content = "Record processed WAV";
                    _statusText("Test recording saved.");
                    return;
                }
            }

            if (_capture == null)
            {
                _statusText("Start the microphone before recording a processed-voice test.");
                return;
            }

            var dialog = new SaveFileDialog
            {
                Title = "Save Wicked Voice Lab test recording",
                Filter = "WAV audio (*.wav)|*.wav",
                DefaultExt = ".wav",
                AddExtension = true,
                FileName = "Wicked-Voice-Test.wav"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                lock (_recordLock)
                {
                    if (_recordWriter != null) return;
                    _recordPath = dialog.FileName;
                    _recordWriter = new WaveFileWriter(_recordPath, _format);
                }
                _recordButton.Content = "Stop test recording";
                _statusText("Recording processed microphone audio to " + Path.GetFileName(dialog.FileName));
            }
            catch (Exception ex)
            {
                _statusText("Could not start test recording: " + ex.Message);
            }
        }

        private void StopTestRecording()
        {
            lock (_recordLock)
            {
                if (_recordWriter != null)
                {
                    try { _recordWriter.Dispose(); } catch { }
                    _recordWriter = null;
                }
                _recordPath = null;
            }
            if (_recordButton != null) _recordButton.Content = "Record processed WAV";
        }

        private void OnRecordingStopped(object sender, StoppedEventArgs e)
        {
            if (_closing) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_capture != null)
                {
                    Stop();
                    _statusText(e.Exception == null ? "Microphone stopped." : "Microphone stopped: " + e.Exception.Message);
                }
            }));
        }

        private void Stop()
        {
            var capture = _capture;
            _capture = null;
            if (capture != null)
            {
                capture.DataAvailable -= OnDataAvailable;
                capture.RecordingStopped -= OnRecordingStopped;
                try { capture.StopRecording(); } catch { }
                try { capture.Dispose(); } catch { }
            }
            var streamOutput = _streamOutput;
            _streamOutput = null;
            if (streamOutput != null)
            {
                try { streamOutput.Stop(); } catch { }
                try { streamOutput.Dispose(); } catch { }
            }
            var output = _output;
            _output = null;
            if (output != null)
            {
                try { output.Stop(); } catch { }
                try { output.Dispose(); } catch { }
            }
            StopRoutedChannels();
            var processCapture = _processCapture;
            _processCapture = null;
            if (processCapture != null) processCapture.Dispose();
            _processHeadphoneBuffer = null;
            _processStreamBuffer = null;
            _processHeadphoneScratch = new byte[0];
            _processStreamScratch = new byte[0];
            _buffer = null;
            _streamBuffer = null;
            _headphoneMixer = null;
            _streamMixer = null;
            foreach (var channel in _routedChannels) { channel.HeadphoneBuffer = null; channel.StreamBuffer = null; }
            StopTestRecording();
            if (_inputPicker != null) _inputPicker.IsEnabled = true;
            if (_outputPicker != null) _outputPicker.IsEnabled = true;
            if (_streamOutputPicker != null) _streamOutputPicker.IsEnabled = true;
            if (_streamEnabled != null) _streamEnabled.IsEnabled = true;
            foreach (var channel in _routedChannels) { channel.DevicePicker.IsEnabled = true; if (channel.Meter != null) channel.Meter.Value = 0; }
            if (_processPicker != null) _processPicker.IsEnabled = true;
            if (_processSearch != null) _processSearch.IsEnabled = true;
            if (_processMeter != null) _processMeter.Value = 0;
            if (!_closing) _statusText("Stopped");
        }
    }
}
