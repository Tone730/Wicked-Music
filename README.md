# Wicked Music

**Created by John Wick**

**Discord support:** [Join the Wickz Leakz Discord](https://discord.gg/wickzleakz)

Wicked Music is a Windows desktop audio player based on the uploaded Vesper WPF application. The original WPF interface, playback engine, local library, playlists, queue, themes, mini-player, and vocal tools are retained as the starting foundation. Track ratings, per-track play counts, and last-played timestamps are saved in the local library.

## Branding and project boundaries

- Product name: **Wicked Music**
- Desktop target: Windows x64, .NET Framework 4.7.2
- Project file: `WickedMusic.csproj`
- Executable output: `WickedMusic.exe`
- Standalone: no dependency on Wicked Player's backend, accounts, paid services, or VPS.
- Existing Vesper settings intentionally remain in their original AppData location during this first branding pass so existing user data is not silently abandoned.

## Build

On Windows with .NET Framework 4.7.2 targeting support:

```bat
build.bat (runs MSBuild with NuGet package restore)
```

Or:

```powershell
msbuild WickedMusic.csproj /restore /m /p:Configuration=Release /p:Platform=x64
```

GitHub Actions restores NuGet dependencies, builds on a Windows runner, and publishes the complete Release output folder (executable plus required runtime DLLs) as a workflow artifact.

## Baseline and follow-up

The source retains Vesper's existing LRCLIB lyrics lookup, synchronized lyric display, playback engine, and MiniHUD. Discord Rich Presence is included as an optional integration. The MiniHUD now has 14 independent skin presets, including Wicked Player-inspired Minimal, Winamp, Xbox, WMP 10, iPod, Alien, Classic 95, Carbon, and Ultra Bar styles, saved separately from the main studio theme, plus adjustable opacity, an album-art visibility toggle, and a custom background image copied into the app's existing Vesper data folder. Synced lyrics can be calibrated in 0.1- or 0.5-second increments, and a keyless lyrics.ovh fallback supplies plain lyrics when LRCLIB has no result; synced LRCLIB lyrics remain preferred. A local soundboard studio is included: create named boards, rename the selected board, safely delete boards (their clips move to Default and audio files are preserved), import WAV/MP3/WMA effects into the selected board, rename and search clips, assign per-clip keyboard shortcuts, overlap up to 12 clips across both output buses (up to 24 routed playback instances), choose Both/Headphones/Stream routing per pad, adjust shared master volume plus independent per-pad volume controls, and stop all playback. Pad routing uses the Voice Lab's saved headphone/stream device selections, enable/mute states, and independent bus levels; stream routing can feed a virtual-cable endpoint. On first run it generates eight original synthetic starter effects (UI click, confirm, retro error, arcade coin, sci-fi laser, power-up, digital glitch, and warning pulse); these are newly synthesized sounds, not copyrighted samples. Sound files and board data stay under `%AppData%\\Vesper\\Soundboard`. Shortcut assignments are saved locally, duplicate key assignments move to the newest clip, and typing in a text field will not trigger a sound. It does not require an account or network connection. Local playback-synchronized music video is now available by assigning a video file to a track from its context menu; the video window follows the audio player's position and play/pause state. Automatic online music-video matching and streaming remain future work.

Review and add the appropriate license before redistributing the upstream Vesper-derived source.


## Local Creator & Profile Studio

The Profile page now opens the separate **Creator Studio** editor. Profile backup JSON can be exported and imported from the Profile Designer; backups preserve profile fields, tag definitions, featured playlist references, and saved-media paths, but do not bundle the actual media files, which remain in the local Assets folder. When moving to another device, copy the Creator Studio Assets folder separately and reselect any media paths that changed. It stores a local profile with display name, bio, status, avatar, animated GIF avatar, animated GIF banner, background, avatar frame, animated profile tags, featured playlist references, and a saved media vault under `%AppData%\\Vesper\\CreatorStudio`. Multi-frame GIFs animate in the local profile editor preview; GIF frame timing currently uses a uniform 100 ms interval. Tag controls include independent style, animation, effect, speed, and enabled state. Imported local media assets are copied into the Creator Studio Assets folder (50 MB per file limit). The custom media-skin editor saves named palettes, font, VFX selection, corner radius, and opacity. The media vault can open/play selected saved assets with their Windows default application and copy their local file paths. Saved custom skins are loaded by the Classic Desktop Overlay as `Custom: <name>` choices and apply their saved palette, font family and size, glow intensity, opacity, and supported VFX mode.

These are local desktop features. Profile sharing, public account pages, cross-device cloud sync, social interactions, creator marketplace, and paid entitlement processing are not implemented yet; they remain separate online-service work and are not required for local profile editing.

## Optional Discord Rich Presence

Wicked Music includes a dependency-free Discord Rich Presence bridge. When Discord desktop is running, it can publish the current track title and artist and update the playback state. It is opt-in: create a Discord application in the Discord Developer Portal, then put its Application ID in `%AppData%\Vesper\discord-app-id.txt`. Restart Wicked Music after adding the ID. Remove the file to disable presence. No Discord credentials or bot token are requested or stored. The existing Vesper settings/library folder is retained so the original library and preferences remain available.


## Discord community and in-app controls

- **Created by:** John Wick
- **Support and community:** [Join the Wickz Leakz Discord](https://discord.gg/wickzleakz)
- The Settings page includes a clickable **Join Wickz Leakz Discord** button that opens the invite in your default browser.
- Discord Rich Presence can be configured directly in Settings: enter your Discord Application ID and choose **Save & Enable Presence**, or disable it from the same card. When Discord desktop is running, your current track and playback state are shared. No bot token is required.


## Classic desktop overlay

A separate floating **Classic Desktop Overlay** window is now included alongside the original in-window MiniHUD. It can remain outside the main studio window and provides track title/artist, playback progress and seeking, previous/play-pause/next, volume, a skin selector, always-on-top pinning, windowshade mode, and a one-click return to the studio. Its original Wicked Music theme library now contains 35 selectable presets: Winamp 2, Windows Media Player 10, iPod Classic, Windows 95, Carbon, Matrix Terminal, Cyberpunk Neon, Synthwave Sunset, Vaporwave, Arctic Ice, Blood Moon, Toxic Waste, Ocean Deep, Royal Purple, Rose Gold, Amber CRT, Solarized Light, Midnight Blue, Sakura, Dracula, Nord Frost, Forest Green, Lava Flow, Monochrome, Retro Beige, Electric Blue, Ghost White, Pumpkin Spice, Emerald City, Chrome Silver, Deep Space, Miami Vice, Raspberry, Golden Hour, and Terminal Amber. These are native WPF color/font themes and work with the existing overlay controls; they are not third-party skin archive imports. The overlay is a separate WPF window in the same application process; it is not a separate executable. It now supports a user-selected custom image background copied into `%AppData%\\Vesper\\OverlayBackgrounds`, a custom accent-color picker, plus five selectable animated VFX modes (Spectrum, Orbit Rings, Neon Wave, Pulse Grid, Digital Rain) with an on/off control. Spectrum and Neon Wave use live WASAPI loopback capture of the Windows default output mix; this includes audio from other applications and is not isolated to Wicked Music. Orbit Rings, Pulse Grid, and Digital Rain remain procedural visual effects. The selected background, skin, and effect mode are saved locally.

The first overlay milestone uses original theme styling rather than redistributing historical skin artwork. Importing arbitrary Winamp `.wsz` and modern Winamp `.wal` packs is a separate compatibility milestone and is not claimed as implemented yet. Classic Winamp 2 `.wsz` skins and Winamp Modern `.wal` skins are different formats/engines; support for one does not imply support for the other. Existing MiniHUD skins remain available and unchanged.

## Online music discovery sources

The existing search pipeline queries Deezer, Apple's iTunes Search catalog, YouTube Music through Piped, YouTube Audio through Piped, an Invidious instance, Audius, and yt-dlp's YouTube search. This update adds SoundCloud search through yt-dlp when yt-dlp is installed. Deezer and Apple results use their 30-second preview URLs when supplied; they are previews, not full-track entitlements. Audius tracks use its stream endpoint. SoundCloud playback resolves and downloads the selected public track through yt-dlp. Users can also paste a public media URL into search; yt-dlp attempts to resolve supported links such as Bandcamp, Mixcloud, Audiomack, and other currently supported extractors, depending on the installed yt-dlp version. This is link-based resolution, not a claim that every site has a searchable catalog API. YouTube playback continues to depend on the installed yt-dlp path and the availability of the source. These community endpoints can change or become unavailable, so each provider must fail independently without breaking the others.

The provider roadmap includes Internet Archive audio with license/rights filtering, Radio Browser live stations, RSS podcasts with per-show and refresh-all controls, offline episode downloads and explicit offline-copy deletion, OPML import/export, user-configured Subsonic-compatible libraries (such as Navidrome/Airsonic), Jellyfin, and optional account-authorized services. Download filenames include a hash of the media URL to prevent GUID collisions between different podcast feeds. Spotify, Apple Music full catalog playback, TIDAL, Qobuz, and other subscription services are not represented as unlocked or free; they require supported authorization and provider terms. See [Online music sources research](docs/ONLINE_MUSIC_SOURCES.md).

## Podcast, soundboard and voice studio roadmap

Wicked Music's scope also includes a native podcast library, custom multi-board soundboard studio, microphone mixer, virtual-microphone routing, and real-time voice effects. The detailed feature scope, open-source research, Windows audio-driver boundaries, and implementation order are documented in [Podcast, Soundboard, and Voice Studio Roadmap](docs/PODCAST_VOICE_AUDIO_ROADMAP.md).

**Current vs planned:** named boards, local clip import, rename/search, per-clip keyboard shortcuts, up to 12 overlapping clips, shared volume, stop-all, and eight original generated starter effects are implemented. Still planned: drag-and-drop, board export/import/duplication, per-pad gain/fades/loops, global hotkeys, MIDI/controller mapping, a dedicated low-latency mixer, and virtual-microphone routing. Podcast RSS/Atom subscriptions, refresh controls, offline downloads, OPML import/export, downloaded-episode playback, episode search, and persistent listened/unlistened tracking are implemented; Windows CI validation is ongoing and actual desktop runtime testing remains outstanding. The local Wicked Voice Lab is implemented with selectable microphone input and playback output, live input/processed-output meters, adjustable gain and dry/effect blend, and Clean, Robot, Radio, Monster, Alien ring modulation, Echo, Telephone, Underwater, Megaphone, Demon, Space, Vintage, Cyborg, and Deep Radio processing modes. It includes mic mute, hold-to-bleep, global FX bypass, an optional noise gate with adjustable threshold, an optional compressor with adjustable threshold and 2:1–10:1 ratio, and an optional -1 dBFS peak limiter, processed WAV test recording, device refresh, and locally saved named audio profiles (effect, gain, blend, microphone input, headphone output, stream output, headphone/stream levels, monitor state, stream routing/mute state, FX state, push-to-talk state, gate threshold, compressor threshold/ratio, and limiter state). The microphone now feeds separate headphone and stream output buses with independent level controls; stream routing can target a separately selected playback endpoint such as a user-installed virtual cable. The Voice Lab now also includes four independent auxiliary input strips (Chat, Game, Music, System / Line-In), each with a selectable Windows recording endpoint, fader, mute, solo, and headphone/stream routing. Each strip needs its own distinct recording endpoint, commonly supplied by a virtual audio cable; it does not automatically isolate application audio. Route each Windows app to a separate virtual playback endpoint first, then select that cable's recording endpoint for the matching strip. Each strip also has its own live input meter, and its endpoint, fader, mute, solo, and headphone/stream routing are saved in local Voice Lab preferences and named profile exports. Auxiliary fader changes are smoothed sample-by-sample (about 10 ms for a full 0–200% gain change at 44.1 kHz) to reduce abrupt waveform steps and potential clicks; this still needs listening tests on Windows hardware. Automatic per-process capture, per-channel DSP/pan, and a full routing matrix remain future work. Separate headphone and stream bus meters are displayed, with an independent stream mute. The real-time capture callbacks reuse per-source PCM buffers to reduce recurring garbage-collection allocations; this is a code-level optimization, not a measured latency claim. F8 toggles mic mute, F9 toggles voice FX, F10 toggles headphone monitoring, and F11 toggles stream mute, and optional push-to-talk uses hold-F12 (also bindable through Steam Input); push-to-talk releases automatically if the Voice Lab window loses focus. Steam Deck use is currently a Windows-install target only: the app is WPF/.NET Framework and is not a native SteamOS/Linux build. These are classic DSP character effects, not AI voice identities or true pitch/formant shifting. The current voice path is still local mic processing/monitoring, not a full GoXLR-equivalent multi-bus mixer or system-wide virtual microphone. Discord, games, and OBS routing requires a compatible virtual audio device/driver; Wicked Music will not silently install one. Actual microphone-device runtime testing on Windows is still outstanding.

## Open-source feature research

These projects are being used as feature references, not as code copied into Wicked Music. Review each project's current license and dependency requirements before considering any source reuse.

- [Strawberry](https://github.com/strawberrymusicplayer/strawberry) — library organization, smart playlists, audio analysis, equalizer, waveform seekbar, ReplayGain/EBU R128, metadata tagging, MusicBrainz/AcoustID, and multiple lyrics providers.
- [fooyin](https://github.com/fooyin/fooyin) — waveform/spectrogram/oscilloscope views, DSP chains, ReplayGain scanning, crossfade, MusicBrainz, advanced library filters, autoplaylists, and plugin-based decoders/effects.
- [Quod Libet](https://github.com/quodlibet/quodlibet) — large-library browsing, custom tag fields, batch metadata editing, watched folders, ReplayGain, and a broad plugin collection.
- [Audacious](https://github.com/audacious-media-player/audacious) — lightweight playback, Winamp skin support, equalizer/effects, visualizers, ReplayGain, and modular input/output plugins.
- [DeaDBeeF](https://github.com/DeaDBeeF-Player/deadbeef) — waveform seekbar, spectrogram, VU meter, dynamic-range tools, ReplayGain scanner, and fade plugins.
- [Astra](https://astramusic.dev/) — parametric EQ, ReplayGain, local metadata cleanup, LUFS metering, and configurable audio scopes.
- [WaveFlow](https://github.com/instazdll/waveflow) — local-first architecture, word-synced lyrics, smart playlists, gapless playback, crossfade modes, and sandboxed WebAssembly plugins.\n- [Webamp](https://github.com/captbaritone/webamp) — MIT-licensed browser reimplementation of the classic Winamp 2 interface, including main, equalizer, playlist windows, and classic `.wsz` skin loading; useful as a behavior and format reference, not a drop-in WPF control.\n- [qtWasabi](https://github.com/qtWasabi/qtWasabi) — Qt 6 renderer for Winamp Modern `.wal` skins and the Maki scripting model; technically interesting, but its Qt architecture is not a direct fit for this WPF/.NET Framework app.\n- [Rustamp](https://github.com/rust-amp/rustamp) — native Windows Winamp 2.x-style player with classic `.wsz` support, windowshade, docking, and a modern audio pipeline; use as a feature reference pending a full license audit.\n- [WimPyAmp](https://github.com/mikeypdev/wimpyamp) — open-source retro desktop player using Winamp skins; useful for reviewing skin-loader and desktop-player implementation ideas.\n- [Wamp](https://github.com/wishval/wamp) — macOS Winamp 2.x skin renderer with sprite-sheet, bitmap-font, and playlist-color handling; useful format reference, not a Windows/WPF dependency.\n- [SkinSpace](https://github.com/bitm4ncer/SkinSpace) — fan-made Windows Media Player-inspired VLC skins; historical skin artwork remains subject to its original creators’ rights.\n\nNo third-party skin artwork or upstream player code is bundled by these references. Before importing or redistributing any third-party skin, preserve its author/credit and verify the skin’s own redistribution terms; an open-source renderer does not make every skin archive open source.

## Library intelligence and extension foundations

- **Smart library organization:** Top Rated, Most Played, Recently Played, Unrated, Never Played, genre mixes, year collections, album-artist collections, and a unified Album Collection view are generated from local ratings, play history, and metadata. Album collections sort by disc and track number; year/artist collections sort by release year and album. Smart mixes update from library data and are not manually edited.
- **Library tag editor:** Edit title, artist, album, genre, album artist, composer, year, track number, disc number, and BPM metadata stored in the Wicked Music library without changing the source audio file or embedded tags.
- **MusicBrainz lookup:** Search recording metadata without an API key, review candidate matches, and apply the selected title, artist, album, and recording ID to the library. Requests are throttled and use a descriptive User-Agent.
- **Plugin foundation:** Optional plugin contracts and a local plugin folder at \`%AppData%\\Vesper\\Plugins\` are in place. DLL discovery does not execute plugin code; loading is an explicit action for a future plugin manager.

Synced LRC files with inline `<mm:ss.xx>` word timestamps now highlight individual words during playback; standard line-timestamp LRC continues to display and highlight by line. This depends on the lyric provider supplying word-level timestamps—ordinary LRCLIB line timing is not artificially interpolated. Lyrics lookup now checks a matching local `.lrc` sidecar first (both `track.lrc` and `track.ext.lrc` naming styles), then LRCLIB for synced/plain metadata, then lyrics.ovh for plain-text fallback. The lyrics panel identifies the provider used. Local sidecars are read only; Wicked Music does not overwrite them.

The current playback engine is still WPF MediaPlayer. A local-file audio analyzer is included through NAudio 2.3.0: it calculates sample peak, RMS, crest factor, estimated file bitrate, and an 80-bin waveform preview for supported local files. The track context menu exposes **Analyze Audio & View Waveform** for local files. This is an offline analysis view, not yet a live playback waveform seekbar or EBU R128/LUFS scanner. A real-time equalizer/DSP chain, ReplayGain scanning/playback, crossfade, and live waveform seekbar still require the separate audio pipeline and are not represented as implemented. Automatic online video matching remains future work; word-level lyric timing is supported when the source LRC includes inline word timestamps.


## Podcast feed foundation

The codebase now includes a local-first RSS 2.0 and Atom feed service in `PodcastFeedService.cs`. It can parse podcast metadata and audio enclosures, persist subscriptions in `%AppData%\\Vesper\\Podcasts\\podcasts.json`, refresh feeds over HTTP/HTTPS, and download individual episodes for offline use. Feed parsing disables DTDs and external XML resolution, caps feed documents at 5 MB and episode lists at 500 per feed, and accepts only HTTP/HTTPS feed, enclosure, and image links. Episode downloads are capped at 1 GB. The service is connected to the Podcasts screen, including per-show refresh, refresh-all, OPML import/export, offline download management, and playback of downloaded episodes. The feature has Windows CI coverage; real feed compatibility and Windows desktop playback still need runtime testing.


### Podcast subscriptions and offline episodes

The Podcasts section now has a user-facing RSS/Atom subscription screen: paste a feed URL, subscribe, refresh a show, browse episode titles/descriptions, download an episode, and play a downloaded episode through the existing player. **Play Downloaded** queues all available offline episodes from the selected show in feed order. **Play Unlistened** queues only downloaded episodes not yet marked listened. **Play All Shows** queues downloaded episodes from every subscription, grouped in subscription/feed order. The episode search field filters the selected show's titles and descriptions as you type. **Download Show** downloads every episode not already available offline, one at a time, and reports saved/failed counts. OPML subscription import/export is also available. Subscriptions and downloaded episode metadata are stored under `%AppData%\\Vesper\\Podcasts`; downloaded audio is stored in its `Downloads` subfolder. Refreshing a feed preserves existing local downloads when episode IDs or audio URLs still match. The initial interface and follow-up podcast changes are being validated by separate Windows CI runs. No Windows desktop runtime test has been performed yet.


### Live audio-reactive overlay visualizer

The Classic Desktop Overlay's Spectrum and Neon Wave modes now use NAudio WASAPI loopback capture and an FFT-derived 32-band display. Loopback reads the Windows default output mix, so it reacts to Wicked Music and any other application playing through that output; it is not an isolated tap of Wicked Music's internal player stream. Capture starts only while overlay effects are enabled and stops when effects are disabled or the overlay closes. If Windows has no available output endpoint or capture cannot start, the existing animated fallback remains. This feature is compile-tested by Windows CI when the current workflow completes; actual device behavior still requires a Windows desktop test.


The Classic Desktop Overlay includes 50 built-in visual themes, plus saved custom Creator Studio skins; the 14 MiniHUD presets remain separate.


### Live microphone voice effects

The Voice Changer window is available from the app context menu. It captures a selected Windows microphone through NAudio, applies local real-time Clean, Robot, Radio, or Monster processing, and can monitor the processed signal through the default Windows playback device. Input gain is adjustable, and capture/playback are stopped and disposed when the window closes. Use headphones to prevent acoustic feedback.

**Important integration boundary:** this first microphone module is a live effects monitor, not a system-wide virtual microphone driver. It does not yet appear as a selectable microphone in Discord, games, or other applications. That requires a virtual audio endpoint/driver or a supported virtual-cable integration, plus device-routing validation on Windows. The current effects are modulation/filter/saturation effects; they are not pitch-shifting. Actual microphone hardware and Windows privacy behavior still require desktop runtime testing.


### Wicked Voice Lab and expanded skin designer

Wicked Voice Lab now has an adjustable dry/effect blend, so the microphone signal can be mixed with the selected effect instead of forcing a fully processed signal. Its window uses the Wicked dark glass / cyan-and-fire accent treatment. Creator Studio's custom skin editor also adds saved font sizing and neon-glow intensity controls with a live preview; older skin JSON files remain compatible through sensible editor defaults.

Voice Lab named profiles now support JSON import and export. Import merges profiles by name (matching names are updated; new names are added), clamps imported slider values to supported ranges, and does not change the active audio setup until a profile is loaded. This makes effect, gain, routing, device-name, push-to-talk, noise-gate, and compressor presets portable between installations; device names that do not exist on the receiving PC are retained as unavailable selections rather than creating devices. Loading a profile now explicitly reports when its saved stream output is unavailable, alongside missing microphone or headphone endpoints. The microphone feature remains a local monitor/effects path. A true system-wide Wicked virtual microphone endpoint, low-latency device routing, pitch shifting, and device-by-device runtime verification remain separate unfinished milestones. Windows CI verifies compilation, not microphone hardware behavior.
