using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Vesper
{
    public sealed class CreatorStudioWindow : Window
    {
        private WickedProfileData _profile;
        private readonly TextBox _name = new TextBox();
        private readonly TextBox _bio = new TextBox();
        private readonly TextBox _status = new TextBox();
        private readonly Image _banner = new Image();
        private readonly Image _avatar = new Image();
        private readonly WrapPanel _tagPreview = new WrapPanel();
        private readonly StackPanel _tagEditor = new StackPanel();
        private readonly List<DispatcherTimer> _tagTimers = new List<DispatcherTimer>();
        private readonly Dictionary<Image, DispatcherTimer> _gifTimers = new Dictionary<Image, DispatcherTimer>();
        private readonly ListBox _savedMedia = new ListBox();
        private readonly ListBox _playlistRefs = new ListBox();
        private readonly TextBox _playlistName = new TextBox();
        private readonly TextBox _skinName = new TextBox();
        private readonly TextBox _skinBg = new TextBox();
        private readonly TextBox _skinFg = new TextBox();
        private readonly TextBox _skinSecondary = new TextBox();
        private readonly TextBox _skinBorder = new TextBox();
        private readonly TextBox _skinAccent = new TextBox();
        private readonly TextBox _skinFont = new TextBox();
        private readonly ComboBox _skinVfx = new ComboBox();
        private readonly ComboBox _savedSkinPicker = new ComboBox();
        private readonly Slider _skinRadius = new Slider();
        private readonly Slider _skinOpacity = new Slider();
        private readonly Slider _skinFontSize = new Slider();
        private readonly Slider _skinGlow = new Slider();
        private readonly Border _skinPreview = new Border();
        private TextBlock _profileStatus;
        private string _avatarFrame = "Neon Ring";

        public CreatorStudioWindow()
        {
            _profile = CreatorStudioStore.LoadProfile();
            _avatarFrame = string.IsNullOrWhiteSpace(_profile.AvatarFrame) ? "Neon Ring" : _profile.AvatarFrame;
            Title = "Wicked Music — Creator & Profile Studio";
            Width = 1080;
            Height = 760;
            MinWidth = 850;
            MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = WpfTheme.DialogBgBrush;
            Foreground = WpfTheme.TextPrimaryBrush;
            FontFamily = WpfTheme.BodyFont;
            BuildInterface();
            LoadProfileIntoEditor();
            RefreshSavedMedia();
            RefreshPlaylistRefs();
            RefreshSkins();
            Closed += (s, e) => { foreach (var timer in _tagTimers) timer.Stop(); _tagTimers.Clear(); foreach (var timer in _gifTimers.Values) timer.Stop(); _gifTimers.Clear(); };
        }

        private void BuildInterface()
        {
            var root = new DockPanel { Margin = new Thickness(22) };
            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            header.Children.Add(new TextBlock { Text = "WICKED CREATOR STUDIO", FontSize = 24, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(255, 112, 82)) });
            header.Children.Add(new TextBlock { Text = "CREATIVE SYSTEMS // PROFILE • SKINS • MEDIA", FontSize = 9, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(73, 220, 255)), Margin = new Thickness(0, 3, 0, 0) });
            header.Children.Add(new TextBlock { Text = "Build a personal look, save your media, and design your own player skins — all stored locally.", FontSize = 12, Foreground = WpfTheme.TextMutedBrush, Margin = new Thickness(0, 4, 0, 0) });
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            var tabs = new TabControl();
            tabs.Items.Add(BuildProfileTab());
            tabs.Items.Add(BuildSkinsTab());
            tabs.Items.Add(BuildVaultTab());
            tabs.Items.Add(BuildPremiumTab());
            root.Children.Add(tabs);
            Content = new Border
            {
                Child = root,
                Padding = new Thickness(2),
                CornerRadius = new CornerRadius(18),
                BorderThickness = new Thickness(1),
                BorderBrush = new LinearGradientBrush(Color.FromRgb(69, 218, 255), Color.FromRgb(255, 92, 70), 35),
                Background = new LinearGradientBrush(Color.FromRgb(18, 23, 37), Color.FromRgb(35, 19, 32), 35)
            };
        }

        private TabItem BuildProfileTab()
        {
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var body = new StackPanel { Margin = new Thickness(8) };
            var bannerBox = new Border { Height = 164, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromRgb(24, 28, 43)), BorderBrush = WpfTheme.HairlineBrush, BorderThickness = new Thickness(1), ClipToBounds = true };
            _banner.Stretch = Stretch.UniformToFill;
            bannerBox.Child = _banner;
            body.Children.Add(bannerBox);

            var mediaButtons = new WrapPanel { Margin = new Thickness(0, 9, 0, 14) };
            mediaButtons.Children.Add(Action("Choose Banner / GIF", ChooseBanner));
            mediaButtons.Children.Add(Action("Choose Avatar / GIF", ChooseAvatar));
            mediaButtons.Children.Add(Action("Profile Background", ChooseProfileBackground));
            body.Children.Add(mediaButtons);

            var identity = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            identity.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
            identity.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var avatarFrame = new Border { Width = 112, Height = 112, CornerRadius = new CornerRadius(56), BorderThickness = new Thickness(4), BorderBrush = new SolidColorBrush(Color.FromRgb(0, 225, 255)), Background = WpfTheme.CardSurfaceBrush, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left };
            _avatar.Stretch = Stretch.UniformToFill;
            avatarFrame.Child = _avatar;
            Grid.SetColumn(avatarFrame, 0);
            identity.Children.Add(avatarFrame);
            var fields = new StackPanel();
            fields.Children.Add(FieldLabel("Display name"));
            StyleInput(_name);
            fields.Children.Add(_name);
            fields.Children.Add(FieldLabel("Status"));
            StyleInput(_status);
            fields.Children.Add(_status);
            fields.Children.Add(FieldLabel("Bio"));
            _bio.AcceptsReturn = true;
            _bio.TextWrapping = TextWrapping.Wrap;
            _bio.Height = 70;
            StyleInput(_bio);
            fields.Children.Add(_bio);
            Grid.SetColumn(fields, 1);
            identity.Children.Add(fields);
            body.Children.Add(identity);

            var frameRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            frameRow.Children.Add(FieldLabel("Avatar frame"));
            var framePicker = new ComboBox { Width = 160, Height = 30, Margin = new Thickness(8, 0, 12, 0), ItemsSource = new[] { "Neon Ring", "Chrome", "Gold", "Holographic", "Glitch", "Minimal", "No Frame" }, SelectedItem = _avatarFrame };
            framePicker.SelectionChanged += (s, e) => { if (framePicker.SelectedItem != null) { _avatarFrame = framePicker.SelectedItem.ToString(); ApplyAvatarFrame(avatarFrame); } };
            frameRow.Children.Add(framePicker);
            frameRow.Children.Add(Action("Save Profile", SaveProfile));
            frameRow.Children.Add(Action("Export Profile Backup", ExportProfileBackup));
            frameRow.Children.Add(Action("Import Profile Backup", ImportProfileBackup));
            body.Children.Add(frameRow);

            body.Children.Add(SectionTitle("Animated profile tags"));
            body.Children.Add(new TextBlock { Text = "Add status badges, creator labels, genre tags, and custom animated designs. Each tag has its own style, motion, effect, and speed.", TextWrapping = TextWrapping.Wrap, Foreground = WpfTheme.TextMutedBrush, FontSize = 11, Margin = new Thickness(0, 0, 0, 8) });
            _tagPreview.Margin = new Thickness(0, 4, 0, 12);
            body.Children.Add(_tagPreview);
            body.Children.Add(_tagEditor);
            var tagActions = new WrapPanel();
            tagActions.Children.Add(Action("＋ Add Tag", AddTag));
            tagActions.Children.Add(Action("Save Profile Tags", SaveProfile));
            body.Children.Add(tagActions);
            _profileStatus = new TextBlock { Text = "Profile assets are saved under the existing Vesper AppData folder.", Foreground = WpfTheme.TextMutedBrush, FontSize = 10, Margin = new Thickness(0, 12, 0, 0) };
            body.Children.Add(_profileStatus);
            scroll.Content = body;
            return new TabItem { Header = "PROFILE DESIGNER", Content = scroll };
        }

        private TabItem BuildSkinsTab()
        {
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var body = new StackPanel { Margin = new Thickness(10) };
            body.Children.Add(SectionTitle("Custom media skin creator"));
            body.Children.Add(new TextBlock { Text = "Create and save your own player-overlay palettes. Saved custom skins appear in the Classic Desktop Overlay skin selector.", Foreground = WpfTheme.TextMutedBrush, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
            var row = new WrapPanel();
            _savedSkinPicker.Width = 240;
            _savedSkinPicker.Height = 32;
            _savedSkinPicker.Margin = new Thickness(0, 0, 8, 8);
            _savedSkinPicker.SelectionChanged += (s, e) => LoadSelectedSkin();
            row.Children.Add(_savedSkinPicker);
            row.Children.Add(Action("Load Selected", LoadSelectedSkin));
            row.Children.Add(Action("Delete Selected", DeleteSelectedSkin));
            body.Children.Add(row);
            AddSkinField(body, "Skin name", _skinName, "My Wicked Skin");
            AddSkinField(body, "Background HEX", _skinBg, "#101522");
            AddSkinField(body, "Text HEX", _skinFg, "#F4F7FF");
            AddSkinField(body, "Secondary HEX", _skinSecondary, "#AAB6CC");
            AddSkinField(body, "Border HEX", _skinBorder, "#394B70");
            AddSkinField(body, "Accent HEX", _skinAccent, "#00E5FF");
            AddSkinField(body, "Font family", _skinFont, "Segoe UI");
            var options = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
            options.Children.Add(FieldLabel("VFX"));
            _skinVfx.Width = 180;
            _skinVfx.Height = 30;
            _skinVfx.Margin = new Thickness(8, 0, 14, 0);
            _skinVfx.ItemsSource = new[] { "None", "Spectrum", "Orbit Rings", "Neon Wave", "Pulse Grid", "Digital Rain", "Glitch Pulse" };
            _skinVfx.SelectedIndex = 1;
            options.Children.Add(_skinVfx);
            options.Children.Add(FieldLabel("Corners"));
            _skinRadius.Width = 100; _skinRadius.Minimum = 0; _skinRadius.Maximum = 24; _skinRadius.Value = 8;
            options.Children.Add(_skinRadius);
            options.Children.Add(FieldLabel("Opacity"));
            _skinOpacity.Width = 100; _skinOpacity.Minimum = 35; _skinOpacity.Maximum = 100; _skinOpacity.Value = 96;
            options.Children.Add(_skinOpacity);
            options.Children.Add(FieldLabel("Font size"));
            _skinFontSize.Width = 100; _skinFontSize.Minimum = 10; _skinFontSize.Maximum = 32; _skinFontSize.Value = 18;
            options.Children.Add(_skinFontSize);
            options.Children.Add(FieldLabel("Glow"));
            _skinGlow.Width = 100; _skinGlow.Minimum = 0; _skinGlow.Maximum = 100; _skinGlow.Value = 65;
            options.Children.Add(_skinGlow);
            body.Children.Add(options);
            _skinPreview.Height = 115;
            _skinPreview.Margin = new Thickness(0, 10, 0, 12);
            _skinPreview.Padding = new Thickness(18);
            _skinPreview.Child = new TextBlock { Text = "WICKED MUSIC  •  CUSTOM SKIN PREVIEW", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            body.Children.Add(_skinPreview);
            var skinActions = new WrapPanel();
            skinActions.Children.Add(Action("Preview Skin", PreviewSkin));
            skinActions.Children.Add(Action("Save Custom Skin", SaveSkin));
            body.Children.Add(skinActions);
            scroll.Content = body;
            return new TabItem { Header = "MEDIA SKINS", Content = scroll };
        }

        private TabItem BuildVaultTab()
        {
            var body = new Grid { Margin = new Thickness(10) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var media = new StackPanel();
            media.Children.Add(SectionTitle("Saved media vault"));
            media.Children.Add(new TextBlock { Text = "Keep copies of your chosen audio, sound effects, images, banners, and GIF assets in one local collection.", Foreground = WpfTheme.TextMutedBrush, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            var addMedia = Action("＋ Import Media", ImportSavedMedia);
            media.Children.Add(addMedia);
            _savedMedia.Height = 300;
            _savedMedia.Margin = new Thickness(0, 8, 0, 8);
            media.Children.Add(_savedMedia);
            var mediaActions = new WrapPanel();
            mediaActions.Children.Add(Action("Play / Open Selected", OpenSelectedMedia));
            mediaActions.Children.Add(Action("Copy Selected Path", CopySelectedMediaPath));
            mediaActions.Children.Add(Action("Remove Selected Reference", RemoveSavedMedia));
            media.Children.Add(mediaActions);
            Grid.SetColumn(media, 0);
            body.Children.Add(media);

            var playlists = new StackPanel();
            playlists.Children.Add(SectionTitle("Featured playlists"));
            playlists.Children.Add(new TextBlock { Text = "Save playlist names as profile highlights. Existing playlists and tracks remain in the Wicked Music library.", Foreground = WpfTheme.TextMutedBrush, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            StyleInput(_playlistName);
            _playlistName.Height = 32;
            playlists.Children.Add(_playlistName);
            playlists.Children.Add(Action("＋ Feature Playlist", AddFeaturedPlaylist));
            _playlistRefs.Height = 300;
            _playlistRefs.Margin = new Thickness(0, 8, 0, 8);
            playlists.Children.Add(_playlistRefs);
            playlists.Children.Add(Action("Remove Featured Playlist", RemoveFeaturedPlaylist));
            Grid.SetColumn(playlists, 2);
            body.Children.Add(playlists);
            return new TabItem { Header = "MEDIA VAULT", Content = body };
        }

        private TabItem BuildPremiumTab()
        {
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var body = new StackPanel { Margin = new Thickness(10) };
            body.Children.Add(SectionTitle("Wicked Plus — premium feature catalog"));
            body.Children.Add(new TextBlock { Text = "These are product-tier definitions and feature targets, not a live checkout. The local creator tools in this build do not require payment.", Foreground = WpfTheme.TextMutedBrush, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
            AddTier(body, "FREE", new[] { "Local music library and playlists", "Basic player skins and MiniHUD", "Profile picture, banner, bio, and basic tags", "Local soundboard and saved media", "Standard playback and podcast tools" });
            AddTier(body, "WICKED PLUS", new[] { "Expanded premium skin and VFX collections", "Advanced animated profile banners and frames", "More profile tag slots, layered animations, and custom presets", "Advanced playlist artwork and smart playlist controls", "Expanded soundboard banks, pad layouts, and per-pad effects", "High-resolution artwork and export presets", "Cloud backup and cross-device sync when a secure service exists" });
            AddTier(body, "WICKED CREATOR", new[] { "Full skin editor with shareable skin packs", "Profile layout templates and reusable design kits", "Animated visualizer and overlay scene presets", "Creator asset packs and profile showcases", "Advanced soundboard routing and creator export tools", "Community sharing and creator collections when moderation and hosting are available" });
            AddTier(body, "WICKED STUDIO", new[] { "Advanced audio effects and mastering tools", "Multi-layer visualizer and motion-design editor", "Batch media processing and export queue", "Advanced metadata, library automation, and backup history", "Plugin and theme authoring tools" });
            scroll.Content = body;
            return new TabItem { Header = "PREMIUM FEATURES", Content = scroll };
        }

        private void AddTier(Panel panel, string title, IEnumerable<string> features)
        {
            var card = new Border { Background = WpfTheme.CardSurfaceBrush, BorderBrush = WpfTheme.HairlineBrush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 10) };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = WpfTheme.LinkAccentBrush, Margin = new Thickness(0, 0, 0, 8) });
            foreach (string feature in features)
                stack.Children.Add(new TextBlock { Text = "• " + feature, FontSize = 11, Foreground = WpfTheme.TextPrimaryBrush, Margin = new Thickness(0, 3, 0, 3), TextWrapping = TextWrapping.Wrap });
            card.Child = stack;
            panel.Children.Add(card);
        }

        private void LoadProfileIntoEditor()
        {
            _name.Text = _profile.DisplayName ?? "";
            _bio.Text = _profile.Bio ?? "";
            _status.Text = _profile.Status ?? "";
            LoadImage(_banner, _profile.BannerPath);
            LoadImage(_avatar, _profile.AvatarPath);
            ApplyAvatarFrame(null);
            RenderTags();
        }

        private void ChooseBanner()
        {
            string path = ChooseImage("Choose profile banner or animated GIF");
            if (path == null) return;
            try { _profile.BannerPath = CreatorStudioStore.ImportAsset(path); LoadImage(_banner, _profile.BannerPath); SetStatus("Banner saved to your local Creator Studio assets."); }
            catch (Exception ex) { SetStatus("Banner import failed: " + ex.Message); }
        }

        private void ChooseAvatar()
        {
            string path = ChooseImage("Choose profile picture or animated GIF");
            if (path == null) return;
            try { _profile.AvatarPath = CreatorStudioStore.ImportAsset(path); LoadImage(_avatar, _profile.AvatarPath); SetStatus("Profile picture saved. Animated GIF source is retained."); }
            catch (Exception ex) { SetStatus("Avatar import failed: " + ex.Message); }
        }

        private void ChooseProfileBackground()
        {
            string path = ChooseImage("Choose profile background");
            if (path == null) return;
            try { _profile.ProfileBackgroundPath = CreatorStudioStore.ImportAsset(path); SetStatus("Profile background saved to local assets."); }
            catch (Exception ex) { SetStatus("Background import failed: " + ex.Message); }
        }

        private string ChooseImage(string title)
        {
            var dialog = new OpenFileDialog { Title = title, Filter = "Images and GIFs|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|All files|*.*" };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        private void LoadImage(Image target, string path)
        {
            DispatcherTimer previous;
            if (_gifTimers.TryGetValue(target, out previous)) { previous.Stop(); _gifTimers.Remove(target); }
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) { target.Source = null; return; }
                if (string.Equals(System.IO.Path.GetExtension(path), ".gif", StringComparison.OrdinalIgnoreCase))
                {
                    var decoder = BitmapDecoder.Create(new Uri(path, UriKind.Absolute),
                        BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad) as GifBitmapDecoder;
                    if (decoder != null && decoder.Frames.Count > 1)
                    {
                        int frameIndex = 0;
                        target.Source = decoder.Frames[0];
                        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                        timer.Tick += (s, e) =>
                        {
                            frameIndex = (frameIndex + 1) % decoder.Frames.Count;
                            target.Source = decoder.Frames[frameIndex];
                        };
                        _gifTimers[target] = timer;
                        timer.Start();
                        return;
                    }
                    if (decoder != null && decoder.Frames.Count == 1) { target.Source = decoder.Frames[0]; return; }
                }
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.EndInit();
                target.Source = image;
            }
            catch { target.Source = null; }
        }

        private void ApplyAvatarFrame(Border frame)
        {
            if (frame == null) return;
            frame.BorderBrush = _avatarFrame == "Gold" ? Brushes.Gold :
                _avatarFrame == "Chrome" ? Brushes.Silver :
                _avatarFrame == "Holographic" ? Brushes.MediumPurple :
                _avatarFrame == "Glitch" ? Brushes.DeepPink :
                _avatarFrame == "Minimal" ? WpfTheme.HairlineBrush :
                _avatarFrame == "No Frame" ? Brushes.Transparent : Brushes.Cyan;
            frame.BorderThickness = _avatarFrame == "No Frame" ? new Thickness(0) : new Thickness(4);
        }

        private void AddTag()
        {
            var tag = new WickedProfileTag();
            _profile.Tags.Add(tag);
            RenderTags();
        }

        private void RenderTags()
        {
            _tagEditor.Children.Clear();
            _tagPreview.Children.Clear();
            foreach (var timer in _tagTimers) timer.Stop();
            _tagTimers.Clear();
            foreach (var tag in _profile.Tags.ToList())
            {
                var editor = new Border { Background = WpfTheme.CardSurfaceBrush, BorderBrush = WpfTheme.HairlineBrush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 8) };
                var panel = new StackPanel();
                var line = new WrapPanel();
                var text = new TextBox { Text = tag.Text, Width = 140, Height = 30, Margin = new Thickness(0, 0, 8, 5) };
                text.TextChanged += (s, e) => { tag.Text = text.Text; };
                line.Children.Add(text);
                var style = Picker(new[] { "Neon", "Chrome", "Gold", "Holographic", "Minimal", "Pixel", "Glitch" }, tag.Style, 112);
                style.SelectionChanged += (s, e) => { if (style.SelectedItem != null) { tag.Style = style.SelectedItem.ToString(); RenderTagPreview(); } };
                line.Children.Add(style);
                var animation = Picker(new[] { "None", "Pulse", "Bounce", "Spin", "Flicker", "Wave" }, tag.Animation, 105);
                animation.SelectionChanged += (s, e) => { if (animation.SelectedItem != null) { tag.Animation = animation.SelectedItem.ToString(); RenderTagPreview(); } };
                line.Children.Add(animation);
                var effect = Picker(new[] { "None", "Glow", "Spark", "Scanline", "Rainbow", "Glitch" }, tag.Effect, 105);
                effect.SelectionChanged += (s, e) => { if (effect.SelectedItem != null) { tag.Effect = effect.SelectedItem.ToString(); RenderTagPreview(); } };
                line.Children.Add(effect);
                var speed = new Slider { Minimum = 10, Maximum = 100, Value = Math.Max(10, Math.Min(100, tag.Speed)), Width = 90, Margin = new Thickness(8, 4, 8, 4), ToolTip = "Animation speed" };
                speed.ValueChanged += (s, e) => tag.Speed = (int)speed.Value;
                line.Children.Add(speed);
                var remove = Action("Remove", () => { _profile.Tags.Remove(tag); RenderTags(); });
                line.Children.Add(remove);
                panel.Children.Add(line);
                var enabled = new CheckBox { Content = "Enabled", IsChecked = tag.Enabled, Foreground = WpfTheme.TextSecondaryBrush, Margin = new Thickness(0, 3, 0, 0) };
                enabled.Checked += (s, e) => { tag.Enabled = true; RenderTagPreview(); };
                enabled.Unchecked += (s, e) => { tag.Enabled = false; RenderTagPreview(); };
                panel.Children.Add(enabled);
                editor.Child = panel;
                _tagEditor.Children.Add(editor);
            }
            RenderTagPreview();
        }

        private void RenderTagPreview()
        {
            _tagPreview.Children.Clear();
            foreach (var timer in _tagTimers) timer.Stop();
            _tagTimers.Clear();
            foreach (var tag in _profile.Tags.Where(x => x.Enabled))
            {
                var label = new TextBlock { Text = tag.Text ?? "", FontSize = 11, FontWeight = FontWeights.Bold, Padding = new Thickness(12, 7, 12, 7), Foreground = TagForeground(tag.Style), VerticalAlignment = VerticalAlignment.Center };
                var border = new Border { Child = label, CornerRadius = new CornerRadius(tag.Style == "Pixel" ? 0 : 14), BorderThickness = new Thickness(1), BorderBrush = TagBorder(tag.Style), Background = TagBackground(tag.Style), Margin = new Thickness(0, 0, 8, 8), RenderTransformOrigin = new Point(0.5, 0.5) };
                _tagPreview.Children.Add(border);
                if (tag.Animation != "None" || tag.Effect != "None")
                {
                    var phase = 0.0;
                    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(30, 180 - tag.Speed)) };
                    timer.Tick += (s, e) =>
                    {
                        phase += 0.16 + tag.Speed / 500.0;
                        double pulse = 0.72 + 0.28 * Math.Sin(phase);
                        border.Opacity = tag.Animation == "Flicker" || tag.Effect == "Glitch" ? (pulse > 0.82 ? 1.0 : 0.58) : pulse;
                        if (tag.Animation == "Spin") border.RenderTransform = new RotateTransform(phase * 28);
                        else if (tag.Animation == "Bounce") border.RenderTransform = new TranslateTransform(0, Math.Sin(phase * 2) * 4);
                        else if (tag.Animation == "Wave") border.RenderTransform = new TranslateTransform(0, Math.Sin(phase) * 3);
                        else border.RenderTransform = Transform.Identity;
                        if (tag.Effect == "Rainbow") border.BorderBrush = new SolidColorBrush(ColorFromHue((phase * 40) % 360));
                    };
                    timer.Start();
                    _tagTimers.Add(timer);
                }
            }
        }

        private static Color ColorFromHue(double hue)
        {
            return ColorFromRgb((byte)(128 + 127 * Math.Sin(hue * Math.PI / 180)),
                (byte)(128 + 127 * Math.Sin((hue + 120) * Math.PI / 180)),
                (byte)(128 + 127 * Math.Sin((hue + 240) * Math.PI / 180)));
        }
        private static Color ColorFromRgb(byte r, byte g, byte b) { return Color.FromRgb(r, g, b); }
        private static Brush TagForeground(string style) { return style == "Gold" ? Brushes.Black : Brushes.White; }
        private static Brush TagBorder(string style)
        {
            switch (style) { case "Gold": return Brushes.Gold; case "Chrome": return Brushes.Silver; case "Holographic": return Brushes.MediumPurple; case "Pixel": return Brushes.Lime; case "Glitch": return Brushes.DeepPink; case "Minimal": return WpfTheme.HairlineBrush; default: return Brushes.Cyan; }
        }
        private static Brush TagBackground(string style)
        {
            switch (style) { case "Gold": return Brushes.Gold; case "Chrome": return new SolidColorBrush(Color.FromRgb(70, 78, 90)); case "Holographic": return new SolidColorBrush(Color.FromRgb(48, 27, 72)); case "Pixel": return Brushes.Black; case "Glitch": return new SolidColorBrush(Color.FromRgb(65, 8, 42)); case "Minimal": return WpfTheme.CardSurfaceBrush; default: return new SolidColorBrush(Color.FromRgb(8, 32, 48)); }
        }

        private void SaveProfile()
        {
            try
            {
                _profile.DisplayName = _name.Text.Trim();
                _profile.Bio = _bio.Text.Trim();
                _profile.Status = _status.Text.Trim();
                _profile.AvatarFrame = _avatarFrame;
                CreatorStudioStore.SaveProfile(_profile);
                SetStatus("Profile saved locally.");
            }
            catch (Exception ex) { SetStatus("Could not save profile: " + ex.Message); }
        }

        private void ExportProfileBackup()
        {
            SaveProfile();
            var dialog = new SaveFileDialog { Title = "Export Wicked profile backup", Filter = "Wicked profile backup|*.wickprofile.json|JSON file|*.json", FileName = "wicked-profile.wickprofile.json" };
            if (dialog.ShowDialog(this) != true) return;
            try { CreatorStudioStore.ExportProfile(dialog.FileName); SetStatus("Profile backup exported. Media files remain in your local Creator Studio Assets folder."); }
            catch (Exception ex) { SetStatus("Profile backup export failed: " + ex.Message); }
        }

        private void ImportProfileBackup()
        {
            var dialog = new OpenFileDialog { Title = "Import Wicked profile backup", Filter = "Wicked profile backup|*.wickprofile.json;*.json|All files|*.*" };
            if (dialog.ShowDialog(this) != true) return;
            if (MessageBox.Show(this, "Replace the current local profile with this backup? This does not delete your existing media assets.", "Import profile backup", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            try
            {
                _profile = CreatorStudioStore.ImportProfile(dialog.FileName);
                _avatarFrame = string.IsNullOrWhiteSpace(_profile.AvatarFrame) ? "Neon Ring" : _profile.AvatarFrame;
                LoadProfileIntoEditor();
                RefreshSavedMedia();
                RefreshPlaylistRefs();
                CreatorStudioStore.SaveProfile(_profile);
                SetStatus("Profile backup imported. Missing media paths may need to be reselected.");
            }
            catch (Exception ex) { SetStatus("Profile backup import failed: " + ex.Message); }
        }

        private void ImportSavedMedia()
        {
            var dialog = new OpenFileDialog { Title = "Import audio, video, image, or GIF", Filter = "Media files|*.mp3;*.wav;*.wma;*.m4a;*.flac;*.ogg;*.mp4;*.webm;*.png;*.jpg;*.jpeg;*.gif;*.bmp|All files|*.*", Multiselect = true };
            if (dialog.ShowDialog(this) != true) return;
            int count = 0;
            foreach (string path in dialog.FileNames)
            {
                try { _profile.SavedMediaPaths.Add(CreatorStudioStore.ImportAsset(path)); count++; }
                catch (Exception ex) { SetStatus("Import stopped: " + ex.Message); }
            }
            SaveProfile();
            RefreshSavedMedia();
            SetStatus("Saved " + count + " media asset(s) to the local vault.");
        }

        private void RefreshSavedMedia()
        {
            _savedMedia.ItemsSource = null;
            _savedMedia.ItemsSource = _profile.SavedMediaPaths.Where(File.Exists).Select(System.IO.Path.GetFileName).ToList();
        }

        private string GetSelectedMediaPath()
        {
            int index = _savedMedia.SelectedIndex;
            var existing = _profile.SavedMediaPaths.Where(File.Exists).ToList();
            return index >= 0 && index < existing.Count ? existing[index] : null;
        }

        private void OpenSelectedMedia()
        {
            string path = GetSelectedMediaPath();
            if (path == null) { SetStatus("Select an available saved media item first."); return; }
            try
            {
                Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
                SetStatus("Opened selected media with its Windows default application.");
            }
            catch (Exception ex) { SetStatus("Could not open selected media: " + ex.Message); }
        }

        private void CopySelectedMediaPath()
        {
            string path = GetSelectedMediaPath();
            if (path == null) { SetStatus("Select an available saved media item first."); return; }
            try { Clipboard.SetText(path); SetStatus("Saved media path copied."); }
            catch (Exception ex) { SetStatus("Could not copy media path: " + ex.Message); }
        }

        private void RemoveSavedMedia()
        {
            int index = _savedMedia.SelectedIndex;
            var existing = _profile.SavedMediaPaths.Where(File.Exists).ToList();
            if (index < 0 || index >= existing.Count) return;
            string path = existing[index];
            _profile.SavedMediaPaths.Remove(path);
            SaveProfile();
            RefreshSavedMedia();
        }

        private void AddFeaturedPlaylist()
        {
            string name = _playlistName.Text.Trim();
            if (name.Length == 0) return;
            if (!_profile.FeaturedPlaylists.Contains(name, StringComparer.OrdinalIgnoreCase))
                _profile.FeaturedPlaylists.Add(name);
            _playlistName.Clear();
            SaveProfile();
            RefreshPlaylistRefs();
        }

        private void RemoveFeaturedPlaylist()
        {
            string selected = _playlistRefs.SelectedItem as string;
            if (selected == null) return;
            _profile.FeaturedPlaylists.Remove(selected);
            SaveProfile();
            RefreshPlaylistRefs();
        }

        private void RefreshPlaylistRefs()
        {
            _playlistRefs.ItemsSource = null;
            _playlistRefs.ItemsSource = _profile.FeaturedPlaylists.ToList();
        }

        private void AddSkinField(Panel panel, string label, TextBox input, string placeholder)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(155) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(FieldLabel(label));
            input.Height = 30;
            input.Text = placeholder;
            StyleInput(input);
            Grid.SetColumn(input, 1);
            row.Children.Add(input);
            panel.Children.Add(row);
        }

        private void PreviewSkin()
        {
            try
            {
                var skin = ReadSkin();
                _skinPreview.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(skin.Background));
                _skinPreview.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(skin.Accent));
                _skinPreview.BorderThickness = new Thickness(2);
                _skinPreview.CornerRadius = new CornerRadius(skin.CornerRadius);
                var label = _skinPreview.Child as TextBlock;
                label.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(skin.Foreground));
                label.FontFamily = new FontFamily(skin.Font);
                label.FontSize = skin.FontSize > 0 ? skin.FontSize : 18;
                _skinPreview.Opacity = skin.Opacity / 100.0;
                int glow = Math.Max(0, Math.Min(100, skin.GlowIntensity));
                _skinPreview.Effect = glow == 0 ? null : new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = (Color)ColorConverter.ConvertFromString(skin.Accent),
                    BlurRadius = 4 + glow * 0.22,
                    ShadowDepth = 0,
                    Opacity = glow / 100.0
                };
            }
            catch (Exception ex) { SetStatus("Skin preview error: " + ex.Message); }
        }

        private WickedMediaSkin ReadSkin()
        {
            return new WickedMediaSkin
            {
                Name = _skinName.Text.Trim(),
                Background = _skinBg.Text.Trim(),
                Foreground = _skinFg.Text.Trim(),
                Secondary = _skinSecondary.Text.Trim(),
                Border = _skinBorder.Text.Trim(),
                Accent = _skinAccent.Text.Trim(),
                Font = string.IsNullOrWhiteSpace(_skinFont.Text) ? "Segoe UI" : _skinFont.Text.Trim(),
                Vfx = _skinVfx.SelectedItem == null ? "None" : _skinVfx.SelectedItem.ToString(),
                CornerRadius = (int)_skinRadius.Value,
                Opacity = (int)_skinOpacity.Value,
                FontSize = (int)_skinFontSize.Value,
                GlowIntensity = (int)_skinGlow.Value
            };
        }

        private void SaveSkin()
        {
            try
            {
                var skin = ReadSkin();
                CreatorStudioStore.SaveSkin(skin);
                RefreshSkins();
                _savedSkinPicker.SelectedItem = skin.Name;
                SetStatus("Custom media skin saved. Reopen the Classic Desktop Overlay to refresh its skin list.");
            }
            catch (Exception ex) { SetStatus("Could not save skin: " + ex.Message); }
        }

        private void RefreshSkins()
        {
            _savedSkinPicker.ItemsSource = CreatorStudioStore.LoadSkins().Select(x => x.Name).ToList();
        }

        private void LoadSelectedSkin()
        {
            string name = _savedSkinPicker.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(name)) return;
            var skin = CreatorStudioStore.FindSkin(name);
            if (skin == null) return;
            _skinName.Text = skin.Name;
            _skinBg.Text = skin.Background;
            _skinFg.Text = skin.Foreground;
            _skinSecondary.Text = skin.Secondary;
            _skinBorder.Text = skin.Border;
            _skinAccent.Text = skin.Accent;
            _skinFont.Text = skin.Font;
            _skinVfx.SelectedItem = skin.Vfx;
            _skinRadius.Value = skin.CornerRadius;
            _skinOpacity.Value = skin.Opacity <= 0 ? 96 : skin.Opacity;
            _skinFontSize.Value = skin.FontSize <= 0 ? 18 : Math.Max(10, Math.Min(32, skin.FontSize));
            _skinGlow.Value = Math.Max(0, Math.Min(100, skin.GlowIntensity));
            PreviewSkin();
        }

        private void DeleteSelectedSkin()
        {
            string name = _savedSkinPicker.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(name)) return;
            if (MessageBox.Show(this, "Delete custom skin '" + name + "'?", "Delete Skin", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            CreatorStudioStore.DeleteSkin(name);
            RefreshSkins();
        }

        private static ComboBox Picker(IEnumerable<string> options, string selected, double width)
        {
            var picker = new ComboBox { Width = width, Height = 30, Margin = new Thickness(0, 0, 7, 5), ItemsSource = options.ToList(), SelectedItem = selected };
            if (picker.SelectedItem == null) picker.SelectedIndex = 0;
            return picker;
        }

        private static Button Action(string label, Action callback)
        {
            var button = new Button { Content = label, Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 8, 8), Background = WpfTheme.CardSurfaceBrush, Foreground = WpfTheme.TextPrimaryBrush, BorderBrush = WpfTheme.HairlineBrush, BorderThickness = new Thickness(1), Cursor = System.Windows.Input.Cursors.Hand };
            button.Click += (s, e) => callback();
            return button;
        }

        private static TextBlock FieldLabel(string text)
        {
            return new TextBlock { Text = text, FontSize = 11, Foreground = WpfTheme.TextSecondaryBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 5) };
        }
        private static TextBlock SectionTitle(string text)
        {
            return new TextBlock { Text = text, FontSize = 17, FontWeight = FontWeights.Bold, Foreground = WpfTheme.TextPrimaryBrush, Margin = new Thickness(0, 8, 0, 8) };
        }
        private static void StyleInput(TextBox input)
        {
            input.Padding = new Thickness(9, 6, 9, 6);
            input.Background = WpfTheme.InputSurfaceBrush;
            input.Foreground = WpfTheme.TextPrimaryBrush;
            input.BorderBrush = WpfTheme.HairlineBrush;
            input.BorderThickness = new Thickness(1);
            input.FontSize = 12;
            input.Margin = new Thickness(0, 0, 0, 7);
        }
        private void SetStatus(string message)
        {
            if (_profileStatus != null) _profileStatus.Text = message;
            Title = "Wicked Music — " + message;
        }
    }
}
