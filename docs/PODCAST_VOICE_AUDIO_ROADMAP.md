# Podcast, Soundboard, and Voice Studio Roadmap

Wicked Music is intended to grow from a music player into a local-first audio and voice studio. This document records product scope, open-source research, technical boundaries, and implementation order. It does not claim that planned features are already implemented.

## 1. Podcasts

Build a native podcast library alongside the music library, not as a separate server requirement.

Core requirements:
- Subscribe by RSS or Atom feed URL; parse show artwork, title, author, description, categories, episode GUID, publication date, duration, enclosure URL, MIME type, and episode artwork.
- Refresh feeds on demand and optionally on a configurable schedule; honor ETag and Last-Modified, redirects, retry/backoff, and download limits.
- Stream supported episodes and download for offline listening.
- Resume position, mark played/unplayed, favorite episodes, maintain a listening queue, and remember per-episode progress.
- Playback speed, skip-forward/back, sleep timer, search, and filters for downloaded, unplayed, favorites, and recent episodes.
- OPML import/export for subscription portability; local storage under the existing %AppData%/Vesper directory.
- Graceful handling of malformed feeds, missing enclosures, expired episode URLs, and password-protected feeds where practical.

Later: Podcasting 2.0 chapters/transcripts/people/funding metadata, transcript search, optional local transcription, video podcasts, and per-show auto-download rules.

Research: PinePods (https://github.com/madeofpendletonwool/PinePods) for broad podcast features; gPodder (https://github.com/gpodder/gpodder) for mature RSS/download behavior; AntennaPod (https://github.com/AntennaPod/AntennaPod) for mobile UX; PodFetch (https://github.com/SamTV12345/PodFetch) for transcript/archive ideas; Cardo (https://github.com/cardo-podcast/cardo) for lightweight desktop UX. gPodder is GPL-3.0, so do not copy its code into this differently licensed app without a deliberate license decision.

## 2. Custom soundboard studio

The current soundboard has named boards, local clip import, rename/search, per-clip keyboard shortcuts, per-pad volume, and up to 12 clips routed across headphone/stream buses (up to 24 NAudio playback instances). Each pad can target Both, Headphones, or Stream; playback uses the device selections, enable/mute states, and bus levels saved by Voice Lab. Eight original synthesized starter effects are generated locally on first launch. Remaining soundboard work includes per-pad DSP, fade/loop/hold modes, board import/export, global-hotkey service, MIDI/controller surface, and integration into the wider multi-channel mixer.

Remaining requirements:
- Board management: rename, duplicate, export, import, and delete boards without unexpectedly deleting source audio.
- Drag-and-drop clip import, folders/categories, tags, favorites, configurable pad grids, colors, icons, labels, and board-specific layouts.
- Per-pad trim, fade-in/out, loop, toggle/hold-to-play, playback priority, and independent DSP controls. Per-pad volume and Both/Headphones/Stream routing are implemented; each destination uses the Voice Lab's headphone/stream device and bus-level settings.
- Global shortcuts while the main window is unfocused, per-board shortcut scopes, panic controls, and later MIDI/controller mapping.
- Keep user media local and non-destructive. Do not bundle copyrighted meme/music packs; users bring media they are authorized to use.

## 3. Audio routing and microphone mixer

Current implementation: Wicked Voice Lab enumerates Windows microphone inputs and playback outputs, captures a selected mic with NAudio, applies live Clean, Robot, Radio, Monster, Alien, Echo, Telephone, Underwater, Megaphone, Demon, Space, Vintage, Cyborg, and Deep Radio processing, and monitors through a selected playback device. Gain and dry/effect blend are adjustable; the selected devices can be refreshed after plugging hardware in, provided capture is stopped. Effect/device/gain/blend/monitor preferences persist locally. It also supports processed WAV test recording, input and processed-output meters, mic mute, hold-to-bleep censor tone, global FX enable/bypass, and named local audio profiles. The mic path now feeds independent headphone and stream output buses, each with its own level control and output-device selection; stream routing is optional and can target a user-installed virtual cable. Profiles save effect, gain, blend, microphone input, headphone output, stream output, headphone/stream levels, monitor and stream-enable/mute state, FX state, and push-to-talk state. If a saved microphone or headphone endpoint is unavailable on the current PC, the profile keeps the current selection and reports the unavailable saved endpoint. The Voice Lab now also exposes four independent auxiliary input strips labeled Chat, Game, Music, and System / Line-In. Each strip can capture a separately selected Windows recording endpoint, with its own fader, mute, solo, and headphone/stream destination toggles; auxiliary capture is started and stopped with the main Voice Lab session and is mixed into the existing headphone and stream buses. Each strip requires a distinct recording endpoint (typically a virtual-cable capture endpoint); device selectors lock while capture is active so the UI cannot imply that a live input has switched when it has not; selecting the same endpoint as the main microphone or another strip is rejected. These are assignable input channels, not automatic per-application capture: Windows app audio must first be routed to separate virtual playback/recording endpoints by the user. Each auxiliary strip now has its own live input-level meter. Auxiliary device assignment, fader, mute, solo, and headphone/stream routing are saved in Voice Lab preferences and named profile JSON exports; unavailable saved endpoints are reported while retaining the current device selection. The channels still do not provide per-channel EQ/DSP/pan. F8 toggles mic mute, F9 toggles FX, and F10 toggles monitoring; Steam Input can map these keys to Steam Deck controls. These are classic DSP character effects, not AI voice identities or true pitch/formant shifting. The audio callback reads cached control values rather than synchronously blocking on the UI thread. Voice Lab now includes an optional -1 dBFS peak limiter with immediate gain reduction and an approximately 50 ms release; its toggle is saved in local settings and named profiles, and the limiter also covers the hold-to-bleep tone. The current architecture now has the microphone plus four independently assignable auxiliary capture channels feeding headphone and stream buses. Each source now has its own buffered input and the output buses sum concurrent PCM samples, rather than serially appending different sources into one shared FIFO; this allows mic and auxiliary inputs to be heard simultaneously. The mixer reuses its sample accumulator and input snapshot rather than allocating those structures on every output read, and the headphone/stream bus meters report the combined mixed output peak (including routed auxiliary sources), not just the microphone level. Per-process audio capture now has an integrated experimental Voice Lab path using the sidecar helper and named-pipe client; Windows runtime verification remains outstanding. A complete bus-to-bus routing matrix, general PC endpoint loopback capture, and a system-wide virtual microphone endpoint are still not implemented. Steam Deck support currently means Windows-installed use with Steam Input mappings; native SteamOS/Linux support is not implemented because the app uses WPF/.NET Framework.

Microsoft's supported implementation path is the Application Loopback API: `ActivateAudioInterfaceAsync` with `VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK` and `AUDIOCLIENT_ACTIVATION_PARAMS`. It can include or exclude a target process tree and is not tied to one physical output endpoint. Microsoft documents Windows 10 build 20348 or later for this process-loopback activation path. This is research only; Wicked Music does not yet implement per-process capture. References: [Microsoft Application Loopback sample](https://github.com/microsoft/Windows-classic-samples/tree/main/Samples/ApplicationLoopback), [ActivateAudioInterfaceAsync](https://learn.microsoft.com/en-us/windows/win32/api/mmdeviceapi/nf-mmdeviceapi-activateaudiointerfaceasync), [AUDIOCLIENT_ACTIVATION_PARAMS](https://learn.microsoft.com/en-us/windows/win32/api/audioclientactivationparams/ns-audioclientactivationparams-audioclient_activation_params), and [AUDIOCLIENT_PROCESS_LOOPBACK_PARAMS](https://learn.microsoft.com/en-us/windows/win32/api/audioclientactivationparams/ns-audioclientactivationparams-audioclient_process_loopback_params).

Next mixer milestones: implement Windows per-process loopback capture so Chat/Game/Music can be isolated without requiring users to route apps manually; add a true bus-to-bus routing matrix, pan/balance, per-channel DSP, Console/Line-In and Sample/Soundboard strips, and Stream/Broadcast submixes; per-channel faders, mute/solo, meters, pan/balance, routing matrix, monitor mix versus stream mix, submixes, and saved routing profiles. Add independent headphone and stream mixes, per-bus faders/mute/solo/meters/pan, routing matrix, soundboard-to-headphone/stream routing, headphone/speaker output selection, optional PC loopback, and a virtual microphone/stream output for Discord, games, OBS, calls, and other apps. Profiles should continue expanding to cover future bus levels, mutes, routing matrices, and device selections. Hardware-specific motorized faders, physical buttons, analog preamps, XLR phantom power, and onboard processing cannot be reproduced by software alone.

Target signal path: physical microphone -> input gate/noise reduction -> voice effects -> compressor -> optional peak limiter -> mixer <- soundboard clips and optional PC loopback. Send the mixed signal to selected monitor outputs and, when configured, a virtual microphone endpoint.

Windows technical boundary:
- A normal WPF app cannot create a new system-wide microphone endpoint just by playing audio. Virtual-microphone routing requires a virtual audio driver/device or a separately built and signed virtual audio driver.
- Detect and explain a missing virtual endpoint. Never silently install drivers or request administrator rights.
- Prefer a user-installed, separately licensed driver. Do not bundle or redistribute third-party driver binaries without permission.
- Keep raw mic, processed mic, and monitor paths separate to prevent feedback. Warn before capturing the same communications output that contains remote callers. Recommend headphones for monitoring.
- Device selection, sample-rate negotiation, buffer size, latency display, clipping meter, mute, push-to-talk, and reconnect handling are first-class requirements.

## 4. Voice changer and microphone effects

Implemented first DSP milestone: Clean bypass, Robot amplitude modulation, Radio filtering/quantization, Monster saturation/filtering, Alien ring modulation, Echo delay, Telephone, Underwater, Megaphone, Demon, Space, Vintage, Cyborg, and Deep Radio. The window supports selectable and refreshable input/output devices, start/stop, adjustable input gain, adjustable dry/effect blend, a live input-level meter, processed-voice monitoring, mic mute, hold-to-bleep censor tone, global FX bypass, and local persistence of effect/device/gain/blend/monitor preferences. The current effects are fixed selectable modes, not a reorderable rack. Windows CI validates compilation, but physical microphone/output behavior and end-to-end latency have not yet been runtime-tested on a Windows device.

Remaining DSP work: true pitch and formant shift; high-quality reverb, chorus, flanger, phaser, delay and doubling; noise gate/expander, high-pass/low-pass filters, parametric EQ, compressor, limiter, de-esser and noise suppression; reorderable effect chains, per-effect bypass and wet/dry controls, multi-take local test recording, input/output/clip meters, and clear recording/streaming indicators. Add named voice presets and user-saveable preset files. Do not label basic modulation/filter presets as true pitch shifting.

AI voice conversion is a later optional module. Keep it local/offline where feasible; show model size, GPU/CPU requirements, latency and quality before download. Check model provenance and licenses. Only use voices the user owns or has permission to use; do not support impersonation, deception, harassment, or non-consensual voice cloning.

## 5. Global controls and integrations

GoXLR-style controls to implement in software: configurable global hotkeys; mic mute/cough; push-to-talk; mute-all/panic; sampler playback/stop; per-bus mute/solo; bleep/voice censor; instant voice-preset switching; soundboard banks; stream/monitor mix selection; and saved profiles for headphones, speakers, streaming, and voice chat. Add system-tray controls and a setup guide for selecting a virtual endpoint in Discord/OBS/games. Provide safe startup/shutdown, device-disconnect recovery, and a prominent stop-all control. Hardware-only controls (physical faders, scribble strips, RGB hardware lighting, XLR gain/phantom power, and onboard hardware effects) will be represented only where software equivalents are possible.

## Open-source research

Voice and routing:
- VoxShift (https://github.com/Metrix187/voxshift) — GPL-3.0; local voice effects, AI conversion, soundboard, hotkeys and virtual-mic routing. Review third-party notices and driver dependencies.
- Mootboard (https://github.com/fordi-off/mootboard) — real-time DSP rack, soundboard, hotkeys and virtual device architecture; audit repository license and driver implementation before reuse.
- Mask (https://github.com/guilhermeeng99/mask) — MIT; Rust audio processing with Tauri/React UI, voice effects, soundboard and virtual mic. A possible reference for an isolated audio-engine process.
- SoundDeck Studio (https://github.com/MaksimPeterburgskiy/sounddeck-studio) — custom soundboards, global hotkeys, virtual-mic routing and microphone cleanup.
- neonnathan/soundboard (https://github.com/neonnathan/soundboard) — Windows soundboard, overlapping clips, hotkeys, WASAPI loopback and virtual cable routing.
- gabrielbeg/soundboard (https://github.com/gabrielbeg/soundboard) — C#/WPF/NAudio reference close to this app's stack; verify current license and maintenance before considering code reuse.
- NAudio (https://github.com/naudio/NAudio) — already used for offline audio analysis; candidate foundation for WASAPI capture/device enumeration and decoded audio pipelines, subject to implementation and latency testing.

Podcast:
- PinePods (https://github.com/madeofpendletonwool/PinePods)
- gPodder (https://github.com/gpodder/gpodder)
- AntennaPod (https://github.com/AntennaPod/AntennaPod)
- PodFetch (https://github.com/SamTV12345/PodFetch)
- Cardo (https://github.com/cardo-podcast/cardo)

## Current Voice Lab implementation notes

- Named audio profiles can be exported to and imported from JSON files. Import merges by profile name, replacing matching names and adding new ones; it does not apply an imported profile automatically.
- Profiles preserve effect selection, gain, dry/effect mix, microphone and headphone device names, monitor/stream levels and routing, push-to-talk, noise gate, and compressor settings. Device names are matched against endpoints available on the destination PC when a profile is loaded.
- Noise gate and peak compressor are lightweight microphone-chain controls, not studio-grade noise suppression or loudness mastering.
- Main microphone and auxiliary capture callbacks reuse their PCM output buffers instead of allocating three fresh arrays for every callback. This reduces recurring managed allocations; CPU, latency, and device behavior still require Windows runtime measurement.
- Auxiliary mixer faders now ramp gain changes sample-by-sample (about 10 ms for a full 0–200% range at 44.1 kHz) to reduce abrupt waveform steps and audible clicks. This is a code-level transition, not a measured audio-quality claim; verify on real devices.
- The gate threshold is adjustable from 0.5% to 10% of full scale. Compressor threshold is adjustable from 20% to 90% with a 2:1–10:1 ratio. An optional peak limiter applies a -1 dBFS ceiling with fast attack and an approximately 50 ms release. These are simple sample-domain controls, not lookahead mastering or adaptive noise suppression.
- Gate/compressor controls and limiter state are persisted in local settings and named profile JSON; older profiles without the new fields use safe defaults.
- The live Voice Lab controls wrap for narrow Windows layouts, including 1280×800 Steam Deck desktop mode. SteamOS/Linux remains unsupported.

## Recommended implementation order

1. Continue stabilizing the audio capture/output path and add real Windows device/runtime validation without replacing the existing playback engine all at once.
2. Complete podcast RSS/Atom subscriptions, episode library, streaming/downloads, queue and OPML.
3. Expand the existing named-board soundboard with board import/export, pad layouts, per-pad controls, and a dedicated multi-channel mixer while preserving the existing local clip library.
4. Build the GoXLR-style software mixer and routing model (channel strips, stream/monitor buses, mute/solo, submixes, meters and saved profiles).
5. Add a virtual-mic output adapter for a user-installed compatible device; do not bundle or silently install a driver.
6. Expand the DSP rack with true pitch/formant processing, noise controls, reverb/chorus, presets, meters, and push-to-talk/global hotkeys.
7. Evaluate optional AI voice conversion after classic DSP and routing are stable.

## Validation gates

- Build on the existing Windows x64 CI workflow.
- Add tests for feed parsing, persistence, board migration and routing logic where possible.
- Test device changes, missing devices, exclusive/shared mode, sample-rate mismatch, mute, stop-all and app shutdown.
- Measure actual end-to-end microphone latency and CPU use; do not publish latency claims until measured on real hardware.
- Clearly distinguish implemented, build-tested, and runtime-tested functionality.

Everything here is local-first and does not require touching Wicked Player or any VPS.

## 6. Steam Deck and controller support

Current partial support: on a Windows installation, Steam Input can map F8 (mic mute), F9 (voice-FX bypass), and F10 (monitor toggle) to Deck back buttons or controller buttons. The current WPF/.NET Framework app is not a native SteamOS/Linux application. Remaining work: compact controller-first layouts, full keyboard/controller focus navigation, configurable bindings for transport, volume, soundboard pads and mixer mutes, readable 1280×800 scaling, touch-friendly controls, and a separate native Linux/SteamOS port assessment. Do not label SteamOS as supported until a Linux build and real Deck testing exist.


## Per-process capture compatibility decision

The current application targets .NET Framework 4.7.2 and uses NAudio 2.3.0. NAudio 3 provides a higher-level `WasapiRecorderBuilder.WithProcessLoopback(...)` API, but NAudio 3 requires .NET 9 and no longer supports .NET Framework. Do not upgrade the existing player by changing only its NuGet package. The preferred path is an optional self-contained .NET 9 capture helper using NAudio 3, communicating framed PCM plus format/status metadata to the existing WPF app over a local named pipe. The helper must handle asynchronous activation, explicit capture format/conversion, target exit, idle/no-buffer periods, cancellation, crashes, and cleanup. Detailed integration boundaries are in [PROCESS_LOOPBACK_IMPLEMENTATION_NOTES.md](PROCESS_LOOPBACK_IMPLEMENTATION_NOTES.md). This remains planned, not implemented; no per-process UI should be exposed until the helper is built and validated on Windows.
