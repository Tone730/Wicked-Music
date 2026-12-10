# Classic skin and floating overlay research

## Current implementation

Wicked Music now has two distinct compact-player experiences:

- **MiniHUD:** the existing compact mode within the main Wicked Music window.
- **Classic Desktop Overlay:** a separate top-level WPF window, independently draggable and shown outside the main studio window. It binds to the existing audio engine rather than opening a second playback session.

The overlay currently supports:
- Track title and artist.
- Playback position, elapsed/total time, and seeking.
- Previous, play/pause, and next.
- Volume control.
- Thirty-five built-in original WPF theme presets: Winamp 2, Windows Media Player 10, iPod Classic, Windows 95, Carbon, Matrix Terminal, Cyberpunk Neon, Synthwave Sunset, Vaporwave, Arctic Ice, Blood Moon, Toxic Waste, Ocean Deep, Royal Purple, Rose Gold, Amber CRT, Solarized Light, Midnight Blue, Sakura, Dracula, Nord Frost, Forest Green, Lava Flow, Monochrome, Retro Beige, Electric Blue, Ghost White, Pumpkin Spice, Emerald City, Chrome Silver, Deep Space, Miami Vice, Raspberry, Golden Hour, and Terminal Amber.
- Always-on-top pin, windowshade, and return-to-studio controls.
- Persisted theme, pin, and opacity preferences in the existing Vesper settings file.

It is an independent window, not a separate process or executable. The current themes are original Wicked Music styling; no third-party skin artwork is packaged.

## Projects reviewed

| Project | Useful research | Integration decision |
|---|---|---|
| [Webamp](https://github.com/captbaritone/webamp) | MIT-licensed Winamp 2 interface and classic .wsz skin loading; main/equalizer/playlist behavior. | Best reference for classic .wsz behavior and skin format. Its browser/React renderer is not directly reusable as a WPF window without an embedded web runtime. |
| [qtWasabi](https://github.com/qtWasabi/qtWasabi) | Qt 6 rendering of Winamp Modern .wal skins and Maki scripting. | Separate modern-skin engine; Qt is not part of this WPF app. Audit source provenance and license before any reuse. |
| [Rustamp](https://github.com/rust-amp/rustamp) | Native Windows classic Winamp-style player, .wsz skins, windowshade, docking, and modern playback pipeline. | Strong desktop behavior reference. Do not copy code until its repository and dependency licenses are checked. |
| [WimPyAmp](https://github.com/mikeypdev/wimpyamp) | Retro desktop player with Winamp skin support. | Review its loader and documented skinning approach; no source copied. |
| [Wamp](https://github.com/wishval/wamp) | .wsz sprite sheets, bitmap fonts, playlist colors, and classic skin loading. | Useful format reference; macOS implementation is not a WPF dependency. |
| [SkinSpace](https://github.com/bitm4ncer/SkinSpace) | Windows Media Player-inspired skins ported to VLC skins2. | Reference only; skin artwork rights must be checked individually. |
| [Classic skin archive](https://github.com/dschreck/classic_winamp_skins) | Historical .wsz examples and authorship context. | Do not redistribute the archive wholesale: its README states copyrights remain with the respective skin authors. |

## Format and licensing boundaries

- **Winamp Classic .wsz** is the classic Winamp 2 skin archive format, typically containing bitmap sprite sheets and INI/text resources.
- **Winamp Modern .wal** is a different skin system with XML layout and Maki scripting. A classic .wsz loader cannot be described as .wal support.
- **Windows Media Player .wmz** skins are a separate format and scripting model.
- A renderer's MIT/GPL/open-source license does not automatically grant redistribution rights for third-party skin artwork.
- Wicked Music should support importing user-selected local skin archives first, keep the original archive untouched, and extract only into a dedicated folder under the existing `%AppData%\\Vesper` data directory. A future importer should reject path traversal, cap archive entry count and expanded size, validate image dimensions, and never execute skin scripts.

## Next compatibility milestones

1. Implement safe local .wsz import and skin-library management, then build a renderer that maps the classic sprite sheets and bitmap fonts to the overlay controls.
2. Render the classic main-window background and sprite regions from a user-selected .wsz, with an explicit supported-skin status and fallback to the built-in theme.
3. Add optional equalizer and playlist companion windows, all sharing the existing player state.
4. Investigate .wal and .wmz as separate future engines only if the dependency, license, and runtime cost are justified.

Do not claim arbitrary .wsz/.wal/.wmz support until format fixtures and Windows runtime tests pass. No VPS or Wicked Player service is required for any of this work.
