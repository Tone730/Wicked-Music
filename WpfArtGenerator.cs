using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Vesper
{
    public static class WpfTheme
    {
        public static readonly FontFamily DisplayFont = new FontFamily("Segoe UI Variable Display, SF Pro Display, Inter, Segoe UI");
        public static readonly FontFamily BodyFont = new FontFamily("Segoe UI Variable Text, SF Pro Text, Inter, Segoe UI");
        public static readonly FontFamily MonoFont = new FontFamily("Cascadia Mono, Consolas, Segoe UI");

        public static string ActiveThemeName { get; private set; }
        public static bool IsLightTheme { get; private set; }

        public static Brush BackdropGradientBrush { get; private set; }
        public static Brush HeroGradientBrush { get; private set; }
        public static SolidColorBrush AccentBrush { get; private set; }
        public static SolidColorBrush AccentHoverBrush { get; private set; }
        public static SolidColorBrush AccentPressedBrush { get; private set; }
        public static SolidColorBrush AccentSoftBrush { get; private set; }
        public static SolidColorBrush AccentForegroundBrush { get; private set; }
        public static SolidColorBrush LinkAccentBrush { get; private set; }
        public static SolidColorBrush DarkInkBrush { get; private set; }
        public static Color ThemeGlowColor { get; private set; }
        public static Color ThemeSecondaryGlowColor { get; private set; }

        // Theme-adaptive surface & text brushes (aligned to ui.md Apple tokens)
        public static SolidColorBrush SubtleShellEdgeBrush { get; private set; }
        public static SolidColorBrush HairlineBrush { get; private set; }
        public static SolidColorBrush ModalDimBgBrush { get; private set; }
        public static SolidColorBrush DialogBgBrush { get; private set; }

        public static SolidColorBrush RailSurfaceBrush { get; private set; }
        public static SolidColorBrush ConsoleSurfaceBrush { get; private set; }
        public static SolidColorBrush CardSurfaceBrush { get; private set; }
        public static SolidColorBrush CardHoverBrush { get; private set; }
        public static SolidColorBrush ContrastTileBrush { get; private set; }
        public static SolidColorBrush ContrastTileInkBrush { get; private set; }
        public static SolidColorBrush ContrastTileMutedBrush { get; private set; }
        public static SolidColorBrush InputSurfaceBrush { get; private set; }
        public static SolidColorBrush InputFocusSurfaceBrush { get; private set; }

        public static SolidColorBrush RowHoverBrush { get; private set; }
        public static SolidColorBrush RowActiveBrush { get; private set; }
        public static SolidColorBrush DropTargetBrush { get; private set; }
        public static SolidColorBrush SubtlePillBrush { get; private set; }
        public static SolidColorBrush SubtlePillHoverBrush { get; private set; }
        public static SolidColorBrush ActivePillBrush { get; private set; }
        public static SolidColorBrush TrackBgBrush { get; private set; }
        public static SolidColorBrush SliderFillBrush { get; private set; }
        public static SolidColorBrush BadgeDarkBgBrush { get; private set; }
        public static SolidColorBrush ToastBgBrush { get; private set; }

        public static SolidColorBrush TextPrimaryBrush { get; private set; }
        public static SolidColorBrush TextSecondaryBrush { get; private set; }
        public static SolidColorBrush TextMutedBrush { get; private set; }
        public static SolidColorBrush GhostCloseHoverBrush { get; private set; }

        public static SolidColorBrush ShadowOuterBrush { get; private set; }
        public static SolidColorBrush ShadowInnerBrush { get; private set; }

        // Frosted Glider, Wiggle Heart & 3D-Flip Brushes (ui.md + UIverse concepts)
        public static SolidColorBrush HeartCrimsonBrush { get; private set; }
        public static LinearGradientBrush GliderSilverBrush { get; private set; }
        public static LinearGradientBrush GliderGoldBrush { get; private set; }
        public static LinearGradientBrush GliderPlatinumBrush { get; private set; }
        public static LinearGradientBrush FlipFrontBrush { get; private set; }
        public static LinearGradientBrush FlipBackBrush { get; private set; }
        public static SolidColorBrush DevTagBgBrush { get; private set; }
        public static SolidColorBrush DevTagFgBrush { get; private set; }
        public static SolidColorBrush GlowHaloBrush { get; private set; }

        public static readonly Tuple<string, Color>[] ThemeOptions = new[]
        {
            Tuple.Create("Cupertino", Color.FromRgb(0, 102, 204)),
            Tuple.Create("Pitch Black", Color.FromRgb(8, 8, 12)),
            Tuple.Create("Midnight", Color.FromRgb(16, 26, 56)),
            Tuple.Create("Carbon", Color.FromRgb(28, 30, 36)),
            Tuple.Create("Velvet Noir", Color.FromRgb(42, 26, 72)),
            Tuple.Create("Emerald Dark", Color.FromRgb(16, 185, 129)),
            Tuple.Create("Crimson Noir", Color.FromRgb(225, 29, 72)),
            Tuple.Create("Amber Obsidian", Color.FromRgb(245, 158, 11)),
            Tuple.Create("Cyber Neon", Color.FromRgb(6, 182, 212)),
            Tuple.Create("Glacier", Color.FromRgb(41, 151, 255)),
            Tuple.Create("Titanium", Color.FromRgb(142, 142, 147)),
            Tuple.Create("Gallery Light", Color.FromRgb(245, 245, 247))
        };

        static WpfTheme()
        {
            DarkInkBrush = Freeze(new SolidColorBrush(Color.FromRgb(29, 29, 31))); // #1d1d1f
            ApplyTheme("Cupertino");
        }

        public static void ApplyTheme(string themeName)
        {
            string key = string.IsNullOrWhiteSpace(themeName) ? "Cupertino" : themeName.Trim();
            IsLightTheme = false;

            // Default: ui.md Cupertino Dark Studio
            // outer surface-black (#000000), rail/console surface-tile-3 (#252527),
            // card surface-tile-1 (#272729), hover surface-tile-2 (#2a2a2c),
            // single Action Blue primary (#0066cc), Focus Blue (#0071e3), Sky Link Blue (#2997ff)
            Color outerBg = Color.FromRgb(0, 0, 0);
            Color railBg = Color.FromRgb(24, 24, 26);
            Color consoleBg = Color.FromRgb(37, 37, 39);
            Color cardBg = Color.FromRgb(39, 39, 41);
            Color cardHover = Color.FromRgb(42, 42, 44);
            Color inputBg = Color.FromRgb(29, 29, 31);
            Color inputFocus = Color.FromRgb(42, 42, 44);
            Color dialogBg = Color.FromRgb(30, 30, 32);

            Color actionBlue = Color.FromRgb(0, 102, 204);   // #0066cc ui.md primary
            Color focusBlue = Color.FromRgb(0, 113, 227);    // #0071e3 ui.md primary-focus
            Color pressedBlue = Color.FromRgb(0, 88, 178);
            Color linkBlue = Color.FromRgb(41, 151, 255);    // #2997ff ui.md primary-on-dark

            Color glow = Color.FromRgb(0, 102, 204);
            Color secGlow = Color.FromRgb(41, 151, 255);

            if (string.Equals(key, "Gallery Light", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "Light", StringComparison.OrdinalIgnoreCase))
            {
                ActiveThemeName = "Gallery Light";
                IsLightTheme = true;

                // ui.md Daytime Museum Gallery: Parchment #f5f5f7 + White #ffffff + Near-Black Ink #1d1d1f
                outerBg = Color.FromRgb(245, 245, 247);      // #f5f5f7 canvas-parchment
                railBg = Color.FromRgb(255, 255, 255);       // #ffffff canvas
                consoleBg = Color.FromRgb(250, 250, 252);    // #fafafc surface-pearl
                cardBg = Color.FromRgb(255, 255, 255);       // #ffffff canvas
                cardHover = Color.FromRgb(240, 240, 244);
                inputBg = Color.FromRgb(255, 255, 255);
                inputFocus = Color.FromRgb(255, 255, 255);
                dialogBg = Color.FromRgb(255, 255, 255);
                linkBlue = actionBlue;                        // #0066cc on light surfaces
                glow = Color.FromRgb(0, 102, 204);
                secGlow = Color.FromRgb(185, 216, 248);
            }
            else if (string.Equals(key, "Pitch Black", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(key, "OLED", StringComparison.OrdinalIgnoreCase))
            {
                ActiveThemeName = "Pitch Black";
                outerBg = Color.FromRgb(0, 0, 0);
                railBg = Color.FromRgb(8, 8, 10);
                consoleBg = Color.FromRgb(12, 12, 15);
                cardBg = Color.FromRgb(17, 17, 21);
                cardHover = Color.FromRgb(26, 26, 34);
                inputBg = Color.FromRgb(14, 14, 18);
                inputFocus = Color.FromRgb(24, 24, 32);
                dialogBg = Color.FromRgb(14, 14, 18);
                glow = Color.FromRgb(0, 113, 227);
                secGlow = Color.FromRgb(41, 151, 255);
            }
            else if (string.Equals(key, "Midnight", StringComparison.OrdinalIgnoreCase))
            {
                ActiveThemeName = "Midnight";
                outerBg = Color.FromRgb(3, 5, 11);
                railBg = Color.FromRgb(9, 13, 24);
                consoleBg = Color.FromRgb(13, 18, 32);
                cardBg = Color.FromRgb(17, 23, 40);
                cardHover = Color.FromRgb(25, 34, 58);
                inputBg = Color.FromRgb(13, 18, 32);
                inputFocus = Color.FromRgb(22, 30, 52);
                dialogBg = Color.FromRgb(12, 17, 30);
                linkBlue = Color.FromRgb(56, 189, 248);
                glow = Color.FromRgb(37, 99, 235);
                secGlow = Color.FromRgb(56, 189, 248);
            }
            else if (string.Equals(key, "Carbon", StringComparison.OrdinalIgnoreCase))
            {
                ActiveThemeName = "Carbon";
                outerBg = Color.FromRgb(7, 8, 10);
                railBg = Color.FromRgb(15, 17, 21);
                consoleBg = Color.FromRgb(20, 22, 27);
                cardBg = Color.FromRgb(25, 28, 34);
                cardHover = Color.FromRgb(35, 39, 48);
                inputBg = Color.FromRgb(18, 20, 25);
                inputFocus = Color.FromRgb(30, 34, 42);
                dialogBg = Color.FromRgb(18, 20, 25);
                glow = Color.FromRgb(100, 116, 139);
                secGlow = Color.FromRgb(148, 163, 184);
            }
            else if (string.Equals(key, "Velvet Noir", StringComparison.OrdinalIgnoreCase))
            {
                ActiveThemeName = "Velvet Noir";
                outerBg = Color.FromRgb(6, 4, 11);
                railBg = Color.FromRgb(14, 11, 24);
                consoleBg = Color.FromRgb(19, 15, 32);
                cardBg = Color.FromRgb(25, 19, 41);
                cardHover = Color.FromRgb(35, 27, 56);
                inputBg = Color.FromRgb(17, 13, 28);
                inputFocus = Color.FromRgb(30, 23, 48);
                dialogBg = Color.FromRgb(18, 14, 30);
                actionBlue = Color.FromRgb(91, 93, 240);
                focusBlue = Color.FromRgb(112, 114, 255);
                pressedBlue = Color.FromRgb(74, 76, 210);
                linkBlue = Color.FromRgb(138, 142, 255);
                glow = Color.FromRgb(109, 93, 246);
                secGlow = Color.FromRgb(167, 139, 250);
            }
            else if (string.Equals(key, "Emerald Dark", StringComparison.OrdinalIgnoreCase))
            {
                ActiveThemeName = "Emerald Dark";
                outerBg = Color.FromRgb(3, 8, 7);
                railBg = Color.FromRgb(9, 18, 15);
                consoleBg = Color.FromRgb(13, 24, 20);
                cardBg = Color.FromRgb(17, 30, 25);
                cardHover = Color.FromRgb(25, 42, 35);
                inputBg = Color.FromRgb(12, 21, 17);
                inputFocus = Color.FromRgb(20, 36, 30);
                dialogBg = Color.FromRgb(11, 20, 17);
                actionBlue = Color.FromRgb(16, 185, 129);
                focusBlue = Color.FromRgb(52, 211, 153);
                pressedBlue = Color.FromRgb(5, 150, 105);
                linkBlue = Color.FromRgb(52, 211, 153);
                glow = Color.FromRgb(16, 185, 129);
                secGlow = Color.FromRgb(52, 211, 153);
            }
            else if (string.Equals(key, "Crimson Noir", StringComparison.OrdinalIgnoreCase))
            {
                ActiveThemeName = "Crimson Noir";
                outerBg = Color.FromRgb(8, 4, 6);
                railBg = Color.FromRgb(16, 10, 13);
                consoleBg = Color.FromRgb(22, 13, 17);
                cardBg = Color.FromRgb(28, 17, 22);
                cardHover = Color.FromRgb(40, 24, 30);
                inputBg = Color.FromRgb(20, 12, 15);
                inputFocus = Color.FromRgb(34, 20, 26);
                dialogBg = Color.FromRgb(18, 11, 14);
                actionBlue = Color.FromRgb(225, 29, 72);
                focusBlue = Color.FromRgb(244, 63, 94);
                pressedBlue = Color.FromRgb(190, 18, 60);
                linkBlue = Color.FromRgb(251, 113, 133);
                glow = Color.FromRgb(225, 29, 72);
                secGlow = Color.FromRgb(251, 113, 133);
            }
            else if (string.Equals(key, "Amber Obsidian", StringComparison.OrdinalIgnoreCase))
            {
                ActiveThemeName = "Amber Obsidian";
                outerBg = Color.FromRgb(7, 6, 4);
                railBg = Color.FromRgb(15, 13, 10);
                consoleBg = Color.FromRgb(21, 18, 13);
                cardBg = Color.FromRgb(27, 23, 17);
                cardHover = Color.FromRgb(39, 33, 24);
                inputBg = Color.FromRgb(19, 16, 12);
                inputFocus = Color.FromRgb(33, 28, 20);
                dialogBg = Color.FromRgb(17, 15, 11);
                actionBlue = Color.FromRgb(217, 119, 6);
                focusBlue = Color.FromRgb(245, 158, 11);
                pressedBlue = Color.FromRgb(180, 83, 9);
                linkBlue = Color.FromRgb(251, 191, 36);
                glow = Color.FromRgb(245, 158, 11);
                secGlow = Color.FromRgb(251, 191, 36);
            }
            else if (string.Equals(key, "Cyber Neon", StringComparison.OrdinalIgnoreCase))
            {
                ActiveThemeName = "Cyber Neon";
                outerBg = Color.FromRgb(3, 7, 10);
                railBg = Color.FromRgb(8, 16, 22);
                consoleBg = Color.FromRgb(12, 22, 30);
                cardBg = Color.FromRgb(15, 28, 38);
                cardHover = Color.FromRgb(22, 40, 54);
                inputBg = Color.FromRgb(10, 19, 26);
                inputFocus = Color.FromRgb(18, 34, 46);
                dialogBg = Color.FromRgb(10, 19, 26);
                actionBlue = Color.FromRgb(6, 182, 212);
                focusBlue = Color.FromRgb(34, 211, 238);
                pressedBlue = Color.FromRgb(8, 145, 178);
                linkBlue = Color.FromRgb(34, 211, 238);
                glow = Color.FromRgb(6, 182, 212);
                secGlow = Color.FromRgb(34, 211, 238);
            }
            else if (string.Equals(key, "Glacier", StringComparison.OrdinalIgnoreCase))
            {
                ActiveThemeName = "Glacier";
                outerBg = Color.FromRgb(8, 12, 18);
                railBg = Color.FromRgb(16, 22, 32);
                consoleBg = Color.FromRgb(22, 30, 44);
                cardBg = Color.FromRgb(27, 36, 50);
                cardHover = Color.FromRgb(33, 44, 60);
                inputBg = Color.FromRgb(20, 28, 40);
                inputFocus = Color.FromRgb(30, 41, 58);
                dialogBg = Color.FromRgb(20, 28, 40);
                glow = Color.FromRgb(41, 151, 255);
                secGlow = Color.FromRgb(136, 204, 255);
            }
            else if (string.Equals(key, "Titanium", StringComparison.OrdinalIgnoreCase))
            {
                ActiveThemeName = "Titanium";
                outerBg = Color.FromRgb(16, 16, 18);
                railBg = Color.FromRgb(28, 28, 30);
                consoleBg = Color.FromRgb(36, 36, 38);
                cardBg = Color.FromRgb(44, 44, 46);
                cardHover = Color.FromRgb(54, 54, 58);
                inputBg = Color.FromRgb(28, 28, 30);
                inputFocus = Color.FromRgb(48, 48, 52);
                dialogBg = Color.FromRgb(32, 32, 35);
                glow = Color.FromRgb(120, 136, 160);
                secGlow = Color.FromRgb(210, 210, 215);
            }
            else
            {
                ActiveThemeName = "Cupertino";
            }

            ThemeGlowColor = glow;
            ThemeSecondaryGlowColor = secGlow;

            // ui.md: matte solid architectural surfaces (no heavy decorative gradients on panels)
            BackdropGradientBrush = Freeze(new SolidColorBrush(outerBg));
            HeroGradientBrush = Freeze(new SolidColorBrush(cardBg));

            AccentBrush = Freeze(new SolidColorBrush(actionBlue));
            AccentHoverBrush = Freeze(new SolidColorBrush(focusBlue));
            AccentPressedBrush = Freeze(new SolidColorBrush(pressedBlue));
            AccentForegroundBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 255, 255)));
            LinkAccentBrush = Freeze(new SolidColorBrush(linkBlue));
            AccentSoftBrush = Freeze(new SolidColorBrush(Color.FromArgb(IsLightTheme ? (byte)26 : (byte)36, linkBlue.R, linkBlue.G, linkBlue.B)));

            RailSurfaceBrush = Freeze(new SolidColorBrush(railBg));
            ConsoleSurfaceBrush = Freeze(new SolidColorBrush(consoleBg));
            CardSurfaceBrush = Freeze(new SolidColorBrush(cardBg));
            CardHoverBrush = Freeze(new SolidColorBrush(cardHover));
            InputSurfaceBrush = Freeze(new SolidColorBrush(inputBg));
            InputFocusSurfaceBrush = Freeze(new SolidColorBrush(inputFocus));
            DialogBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(250, dialogBg.R, dialogBg.G, dialogBg.B)));

            if (IsLightTheme)
            {
                // Alternating Dark contrast tile (#272729) inside Light Gallery Bento
                ContrastTileBrush = Freeze(new SolidColorBrush(Color.FromRgb(39, 39, 41)));
                ContrastTileInkBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 255, 255)));
                ContrastTileMutedBrush = Freeze(new SolidColorBrush(Color.FromRgb(204, 204, 204)));

                SubtleShellEdgeBrush = Freeze(new SolidColorBrush(Color.FromRgb(224, 224, 224))); // #e0e0e0 hairline
                HairlineBrush = Freeze(new SolidColorBrush(Color.FromRgb(224, 224, 224)));
                ModalDimBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(120, 29, 29, 31)));

                RowHoverBrush = Freeze(new SolidColorBrush(Color.FromArgb(14, 0, 0, 0)));
                RowActiveBrush = Freeze(new SolidColorBrush(Color.FromArgb(22, 0, 102, 204)));
                DropTargetBrush = Freeze(new SolidColorBrush(Color.FromArgb(36, 0, 102, 204)));
                SubtlePillBrush = Freeze(new SolidColorBrush(Color.FromRgb(236, 236, 240)));
                SubtlePillHoverBrush = Freeze(new SolidColorBrush(Color.FromRgb(224, 224, 230)));
                ActivePillBrush = Freeze(new SolidColorBrush(Color.FromArgb(26, 0, 102, 204)));
                TrackBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(28, 0, 0, 0)));
                SliderFillBrush = Freeze(new SolidColorBrush(actionBlue));
                BadgeDarkBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(205, 29, 29, 31)));
                ToastBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(29, 29, 31)));

                TextPrimaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(29, 29, 31)));      // #1d1d1f ink
                TextSecondaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(51, 51, 51)));    // #333333 ink-muted-80
                TextMutedBrush = Freeze(new SolidColorBrush(Color.FromRgb(122, 122, 122)));     // #7a7a7a ink-muted-48
            }
            else
            {
                // Keep EVERY tile strictly dark across ALL dark themes (no glaring light slabs in dark mode)
                Color darkElevated = Color.FromRgb(
                    (byte)Math.Min(255, cardBg.R + 7),
                    (byte)Math.Min(255, cardBg.G + 9),
                    (byte)Math.Min(255, cardBg.B + 14));
                ContrastTileBrush = Freeze(new SolidColorBrush(darkElevated));
                ContrastTileInkBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 255, 255)));
                ContrastTileMutedBrush = Freeze(new SolidColorBrush(Color.FromRgb(196, 200, 210)));

                SubtleShellEdgeBrush = Freeze(new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)));
                HairlineBrush = Freeze(new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)));
                ModalDimBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(165, 0, 0, 0)));

                RowHoverBrush = Freeze(new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)));
                RowActiveBrush = Freeze(new SolidColorBrush(Color.FromArgb(30, linkBlue.R, linkBlue.G, linkBlue.B)));
                DropTargetBrush = Freeze(new SolidColorBrush(Color.FromArgb(44, linkBlue.R, linkBlue.G, linkBlue.B)));
                SubtlePillBrush = Freeze(new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)));
                SubtlePillHoverBrush = Freeze(new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)));
                ActivePillBrush = Freeze(new SolidColorBrush(Color.FromArgb(34, linkBlue.R, linkBlue.G, linkBlue.B)));
                TrackBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)));
                SliderFillBrush = Freeze(new SolidColorBrush(linkBlue));
                BadgeDarkBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(215, 0, 0, 0)));
                ToastBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(248, dialogBg.R, dialogBg.G, dialogBg.B)));

                TextPrimaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(248, 250, 252)));
                TextSecondaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(194, 198, 208)));
                TextMutedBrush = Freeze(new SolidColorBrush(Color.FromRgb(132, 138, 152)));
            }

            GhostCloseHoverBrush = Freeze(new SolidColorBrush(Color.FromRgb(210, 44, 44)));
            ShadowOuterBrush = Freeze(new SolidColorBrush(Color.FromArgb(IsLightTheme ? (byte)32 : (byte)64, 0, 0, 0)));
            ShadowInnerBrush = Freeze(new SolidColorBrush(Color.FromArgb(IsLightTheme ? (byte)22 : (byte)42, 0, 0, 0)));

            HeartCrimsonBrush = Freeze(new SolidColorBrush(Color.FromRgb(245, 33, 33))); // #f52121
            GliderSilverBrush = Freeze(new LinearGradientBrush(Color.FromArgb(145, 192, 196, 206), Color.FromArgb(230, 232, 236, 244), new Point(0, 0), new Point(1, 1)));
            GliderGoldBrush = Freeze(new LinearGradientBrush(Color.FromArgb(155, 255, 215, 0), Color.FromArgb(240, 255, 196, 0), new Point(0, 0), new Point(1, 1)));
            GliderPlatinumBrush = Freeze(new LinearGradientBrush(Color.FromArgb(160, 41, 151, 255), Color.FromArgb(245, 0, 102, 204), new Point(0, 0), new Point(1, 1)));
            FlipFrontBrush = Freeze(new LinearGradientBrush(Color.FromRgb(255, 99, 71), Color.FromRgb(247, 108, 108), new Point(0, 0), new Point(1, 1)));
            FlipBackBrush = Freeze(new LinearGradientBrush(Color.FromRgb(54, 181, 74), Color.FromRgb(0, 193, 212), new Point(0, 0), new Point(1, 1)));
            DevTagBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(IsLightTheme ? (byte)28 : (byte)42, linkBlue.R, linkBlue.G, linkBlue.B)));
            DevTagFgBrush = Freeze(new SolidColorBrush(linkBlue));
            GlowHaloBrush = Freeze(new SolidColorBrush(Color.FromArgb(IsLightTheme ? (byte)40 : (byte)90, linkBlue.R, linkBlue.G, linkBlue.B)));
        }

        private static T Freeze<T>(T freezable) where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }
    }

    public static class VesperIcons
    {
        public const string Home = "M3 10.5L12 3L21 10.5V20A1 1 0 0 1 20 21H15V14H9V21H4A1 1 0 0 1 3 20Z";
        public const string Vocals = "M12 2A3 3 0 0 0 9 5V11A3 3 0 0 0 15 11V5A3 3 0 0 0 12 2ZM5 10V11A7 7 0 0 0 19 11V10M12 18V22M8 22H16";
        public const string Collections = "M4 6H20M4 12H20M4 18H13M17 15V21M14 18H20";
        public const string Settings = "M4 21V14M4 10V3M12 21V12M12 8V3M20 21V16M20 12V3M1 14H7M9 8H15M17 16H23";
        public const string Search = "M11 19A8 8 0 1 0 11 3A8 8 0 0 0 11 19ZM21 21L16.65 16.65";
        public const string PlayFill = "M7 4.2L20 12L7 19.8Z";
        public const string PauseFill = "M6.5 4.5H10V19.5H6.5ZM14 4.5H17.5V19.5H14Z";
        public const string Next = "M5 4.5L15 12L5 19.5V4.5ZM19 5V19";
        public const string Prev = "M19 19.5L9 12L19 4.5V19.5ZM5 19V5";
        public const string Shuffle = "M16 3H21V8M4 20L21 3M21 16V21H16M15 15L21 21M4 4L9 9";
        public const string Repeat = "M17 1L21 5L17 9M3 11V9A4 4 0 0 1 7 5H21M7 23L3 19L7 15M21 13V15A4 4 0 0 1 17 19H3";
        public const string Queue = "M4 6H18M4 12H14M4 18H14M18 14L22 17L18 20V14Z";
        public const string Heart = "M12 21.35L10.55 20.03C5.4 15.36 2 12.28 2 8.5A5.5 5.5 0 0 1 12 5.09A5.5 5.5 0 0 1 22 8.5C22 12.28 18.6 15.36 13.45 20.04Z";
        public const string VolumeHigh = "M11 5L6 9H2V15H6L11 19V5ZM15.54 8.46A5 5 0 0 1 15.54 15.54M19.07 4.93A10 10 0 0 1 19.07 19.07";
        public const string VolumeMute = "M11 5L6 9H2V15H6L11 19V5ZM22 9L16 15M16 9L22 15";
        public const string Plus = "M12 5V19M5 12H19";
        public const string Folder = "M3 6A2 2 0 0 1 5 4H9L11 6H19A2 2 0 0 1 21 8V18A2 2 0 0 1 19 20H5A2 2 0 0 1 3 18Z";
        public const string Star = "M12 2L14.9 8.26L22 9.27L16.8 14.14L18.18 21.02L12 17.77L5.82 21.02L7.2 14.14L2 9.27L9.1 8.26Z";
        public const string Disc = "M12 2A10 10 0 1 0 12 22A10 10 0 1 0 12 2ZM12 9A3 3 0 1 0 12 15A3 3 0 1 0 12 9Z";
        public const string MiniHud = "M3 5A2 2 0 0 1 5 3H19A2 2 0 0 1 21 5V19A2 2 0 0 1 19 21H5A2 2 0 0 1 3 19ZM11 13H19V19H11Z";
        public const string Pin = "M12 17V22M8 3H16L14 10L17 13V15H7V13L10 10Z";
        public const string Expand = "M15 3H21V9M9 21H3V15M21 3L14 10M3 21L10 14";
        public const string Close = "M18 6L6 18M6 6L18 18";
        public const string Minimize = "M5 12H19";
        public const string Maximize = "M5 5H19V19H5Z";
        public const string ChevronUp = "M18 15L12 9L6 15";
        public const string ChevronDown = "M6 9L12 15L18 9";
        public const string ArrowLeft = "M15 18L9 12L15 6";
        public const string ArrowRight = "M9 6L15 12L9 18";
        public const string Sparkles = "M12 2L13.9 8.1L20 10L13.9 11.9L12 18L10.1 11.9L4 10L10.1 8.1Z";
        public const string AudioWave = "M2 12H5M8 7V17M12 4V20M16 7V17M19 12H22";
        public const string MoreDots = "M5 12A1 1 0 1 0 5.01 12M12 12A1 1 0 1 0 12.01 12M19 12A1 1 0 1 0 19.01 12";
        public const string CheckMark = "M5 13L9 17L19 7";

        private static readonly Dictionary<string, Geometry> GeoCache = new Dictionary<string, Geometry>();

        public static Geometry GetGeometry(string pathData)
        {
            Geometry cached;
            if (GeoCache.TryGetValue(pathData, out cached)) return cached;
            var geo = Geometry.Parse(pathData);
            if (!geo.IsFrozen) geo.Freeze();
            GeoCache[pathData] = geo;
            return geo;
        }

        public static Path Create(string pathData, double size, Brush brush, bool filled, double strokeWidth = 1.9)
        {
            var p = new Path
            {
                Data = GetGeometry(pathData),
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Fill = filled ? brush : Brushes.Transparent,
                Stroke = filled ? null : brush,
                StrokeThickness = filled ? 0 : strokeWidth,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                SnapsToDevicePixels = false
            };
            if (filled && pathData == PlayFill)
            {
                // Optical center offset for right-pointing triangle
                p.Margin = new Thickness(Math.Max(1.0, Math.Round(size * 0.14)), 0, 0, 0);
            }
            return p;
        }
    }

    public static class WpfArtGenerator
    {
        private static ImageSource _defaultCover;
        private static ImageSource _heartCover;

        public static ImageSource GetTrackArt(Track track)
        {
            if (track != null && !string.IsNullOrEmpty(track.ArtworkUrl))
            {
                var hd = OnlineSearchService.GetCachedHdArtwork(track.ArtworkUrl);
                if (hd != null) return hd;
                var online = OnlineSearchService.GetCachedArtwork(track.ArtworkUrl);
                if (online != null) return online;
            }
            return GetCleanSlateCover(false);
        }

        public static ImageSource GetHdTrackArt(Track track)
        {
            if (track != null && !string.IsNullOrEmpty(track.ArtworkUrl))
            {
                var hd = OnlineSearchService.GetCachedHdArtwork(track.ArtworkUrl);
                if (hd != null) return hd;
                var online = OnlineSearchService.GetCachedArtwork(track.ArtworkUrl);
                if (online != null) return online;
            }
            return GetCleanSlateCover(false);
        }

        public static ImageSource GetCleanSlateCover(bool isHeart)
        {
            if (isHeart && _heartCover != null) return _heartCover;
            if (!isHeart && _defaultCover != null) return _defaultCover;

            var group = new DrawingGroup();
            var bg = new SolidColorBrush(isHeart ? Color.FromRgb(0, 102, 204) : Color.FromRgb(39, 39, 41));
            group.Children.Add(new GeometryDrawing(bg, null, new RectangleGeometry(new Rect(0, 0, 120, 120), 18, 18)));

            var glyphBrush = new SolidColorBrush(Color.FromArgb(240, 255, 255, 255));
            if (isHeart)
            {
                var heartGeo = Geometry.Parse("M60,82 C36,66 28,50 38,38 C46,30 56,34 60,42 C64,34 74,30 82,38 C92,50 84,66 60,82 Z");
                group.Children.Add(new GeometryDrawing(glyphBrush, null, heartGeo));
            }
            else
            {
                var blueAccent = new SolidColorBrush(Color.FromRgb(41, 151, 255));
                group.Children.Add(new GeometryDrawing(glyphBrush, null, new RectangleGeometry(new Rect(40, 48, 7, 26), 3.5, 3.5)));
                group.Children.Add(new GeometryDrawing(blueAccent, null, new RectangleGeometry(new Rect(56, 33, 7, 52), 3.5, 3.5)));
                group.Children.Add(new GeometryDrawing(glyphBrush, null, new RectangleGeometry(new Rect(72, 42, 7, 36), 3.5, 3.5)));
            }

            var img = new DrawingImage(group);
            img.Freeze();
            if (isHeart) _heartCover = img;
            else _defaultCover = img;
            return img;
        }

        public static Tuple<Color, Color> ExtractAmbientPalette(ImageSource source)
        {
            Color defA = WpfTheme.ThemeGlowColor;
            Color defB = WpfTheme.ThemeSecondaryGlowColor;
            var bmp = source as BitmapSource;
            if (bmp == null || bmp.PixelWidth < 4 || bmp.PixelHeight < 4)
                return Tuple.Create(defA, defB);

            try
            {
                var scaled = new TransformedBitmap(bmp, new ScaleTransform(10.0 / bmp.PixelWidth, 10.0 / bmp.PixelHeight));
                var bgra = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth;
                int h = bgra.PixelHeight;
                byte[] pixels = new byte[w * h * 4];
                bgra.CopyPixels(pixels, w * 4, 0);

                Color best = defA;
                double bestScore = -1;
                long rSum = 0, gSum = 0, bSum = 0;
                int count = 0;

                for (int i = 0; i < pixels.Length; i += 4)
                {
                    byte b = pixels[i];
                    byte g = pixels[i + 1];
                    byte r = pixels[i + 2];
                    int max = Math.Max(r, Math.Max(g, b));
                    int min = Math.Min(r, Math.Min(g, b));
                    double luma = (0.299 * r + 0.587 * g + 0.114 * b);
                    if (luma < 28 || luma > 235) continue;

                    double pinkPenalty = (r > 165 && b > 140 && g < 100) ? 0.25 : 1.0;
                    double chroma = (max - min) * pinkPenalty;
                    rSum += r; gSum += g; bSum += b; count++;
                    if (chroma > bestScore)
                    {
                        bestScore = chroma;
                        best = Color.FromRgb(r, g, b);
                    }
                }

                Color avg = count > 0
                    ? Color.FromRgb((byte)(rSum / count), (byte)(gSum / count), (byte)(bSum / count))
                    : defB;

                return Tuple.Create(Blend(defA, best, bestScore > 25 ? 0.45 : 0.22), Blend(defB, avg, 0.35));
            }
            catch
            {
                return Tuple.Create(defA, defB);
            }
        }

        private static Color Blend(Color baseCol, Color overlay, double weight)
        {
            byte r = (byte)(baseCol.R * (1 - weight) + overlay.R * weight);
            byte g = (byte)(baseCol.G * (1 - weight) + overlay.G * weight);
            byte b = (byte)(baseCol.B * (1 - weight) + overlay.B * weight);
            return Color.FromRgb(r, g, b);
        }

        public static ImageSource LoadProfileAvatar(string filePath, int decodePx = 160)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !System.IO.File.Exists(filePath)) return null;
            try
            {
                using (var fs = System.IO.File.OpenRead(filePath))
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.DecodePixelWidth = decodePx;
                    bmp.StreamSource = fs;
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }

        private static DrawingImage _cachedBrandMark;

        public static ImageSource CreateBrandMark()
        {
            if (_cachedBrandMark != null) return _cachedBrandMark;
            var group = new DrawingGroup();

            var bg = new LinearGradientBrush(Color.FromRgb(12, 16, 28), Color.FromRgb(26, 36, 62), new Point(0, 0), new Point(1, 1));
            var rim = new Pen(new SolidColorBrush(Color.FromArgb(90, 41, 151, 255)), 2.0);
            group.Children.Add(new GeometryDrawing(bg, rim, new RectangleGeometry(new Rect(2, 2, 60, 60), 17, 17)));

            // Stylized Vesper prism wave mark
            var prismGrad = new LinearGradientBrush(Color.FromRgb(56, 189, 248), Color.FromRgb(0, 102, 204), new Point(0, 0), new Point(1, 1));
            var vLeft = Geometry.Parse("M17,19 L30.5,47 L23,47 L11.5,23 Z");
            var vRight = Geometry.Parse("M47,19 L33.5,47 L41,47 L52.5,23 Z");
            group.Children.Add(new GeometryDrawing(Brushes.White, null, vLeft));
            group.Children.Add(new GeometryDrawing(prismGrad, null, vRight));

            // Center acoustic frequency core dot + top arc
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(56, 189, 248)), null, new RectangleGeometry(new Rect(29.5, 16, 5, 17), 2.5, 2.5)));

            var di = new DrawingImage(group);
            di.Freeze();
            _cachedBrandMark = di;
            return di;
        }

        public static ImageSource CreateWindowIcon()
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var bg = new LinearGradientBrush(Color.FromRgb(10, 14, 24), Color.FromRgb(24, 34, 58), 45);
                var rim = new Pen(new SolidColorBrush(Color.FromArgb(110, 41, 151, 255)), 2.2);
                dc.DrawRoundedRectangle(bg, rim, new Rect(3, 3, 58, 58), 16, 16);

                var prismGrad = new LinearGradientBrush(Color.FromRgb(56, 189, 248), Color.FromRgb(0, 102, 204), 45);
                dc.DrawGeometry(Brushes.White, null, Geometry.Parse("M17,19 L30.5,47 L23,47 L11.5,23 Z"));
                dc.DrawGeometry(prismGrad, null, Geometry.Parse("M47,19 L33.5,47 L41,47 L52.5,23 Z"));
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(56, 189, 248)), null, new Rect(29.5, 16, 5, 17), 2.5, 2.5);
            }
            var rtb = new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }
    }
}