# Online music source research and integration status

Wicked Music keeps its local library first. Search providers are independent best-effort sources; one provider timing out must not prevent results from the others.

## Integrated search and playback sources

| Source | Current integration | Playback reality |
|---|---|---|
| Deezer | Public catalog search | Plays the supplied 30-second preview when present; not a full-track subscription entitlement. |
| Apple iTunes Search | Public catalog search | Plays the supplied preview clip when present; not full Apple Music playback. |
| YouTube Music | Piped search endpoint | Track playback uses the existing YouTube/yt-dlp path. Community endpoint availability may change. |
| YouTube Audio | Piped search endpoint | Uses the existing YouTube/yt-dlp path. |
| Invidious | Search endpoint | Returns YouTube video IDs; playback depends on yt-dlp. |
| Audius | Public search/trending API | Uses Audius track stream endpoint for streamable tracks. |
| YouTube via yt-dlp | Optional local yt-dlp search | Requires yt-dlp installed and an extractable public result. |
| SoundCloud via yt-dlp | Added provider using yt-dlp's `scsearch` prefix | Requires yt-dlp installed; selected public track is resolved/downloaded through yt-dlp. |
| Jamendo | Optional public catalog search using a user-supplied developer Client ID | Only tracks whose API response allows downloads and supplies a Creative Commons license URL are offered; audio is cached through the existing external-source path. |
| Radio Browser | Public directory station search | Live station URL is opened directly by WPF MediaPlayer; not cached as a finite file. Live stations do not support seek or offline stem separation. |
| Internet Archive audio | Advanced Search + per-item metadata lookup | Only audio files with Public Domain, CC0, CC BY, CC BY-SA, or CC BY-ND metadata are surfaced. Stream/download remains subject to item terms and metadata accuracy. |

The SoundCloud and external-source download path validates HTTP/HTTPS URLs, uses a per-track cache entry, rejects missing/empty output, and does not attempt to bypass paywalls or DRM. Live radio is handled as a direct stream and never sent through the finite-file download cache. Provider terms and creator permissions still apply. Search results and extraction can fail when upstream sites change.

## Candidate additions

- **Internet Archive audio:** integrated using advanced search and per-item metadata. Results are limited to files carrying Public Domain, CC0, CC BY, CC BY-SA, or CC BY-ND signals; this conservative metadata filter is not a legal review.
- **Jamendo:** integrated optional search using a user-supplied Client ID stored locally at `%AppData%\\Vesper\\jamendo-client-id.txt`; results are gated by Jamendo's `audiodownload_allowed` response and returned license URL.
- **Radio Browser:** integrated station search and direct live stream playback. Directory metadata and individual station uptime are not guaranteed; stations can disappear or reject playback.
- **Podcast directory:** integrated Apple public podcast catalog search to discover RSS feed URLs and subscribe. RSS/Atom remains the playback/download source; catalog entries are discovery metadata, not a proprietary paid podcast stream.
- **Podcast RSS/Atom:** publisher-provided enclosures, offline downloads, listened state and OPML import/export are integrated.
- **Subsonic-compatible servers:** optional user-configured Navidrome, Airsonic, or Gonic server connections; user supplies server URL and credentials locally.
- **Jellyfin:** separate user-authorized server integration; do not conflate it with the Subsonic API.
- **Jamendo:** possible catalog integration subject to a registered client ID and the provider's applicable usage terms.
- **ListenBrainz / MusicBrainz:** discovery, scrobbling, and metadata enrichment—not a full music-streaming catalog.
- **Bandcamp / Mixcloud / Audiomack and other yt-dlp extractors:** users can paste a public media URL into the Wicked Music search field; the app asks the installed yt-dlp to resolve metadata, then uses the same external-source cache/playback path. This is URL-based, not catalog search, and support varies by extractor/version.
- **Spotify, Apple Music full playback, TIDAL, Qobuz:** require provider-approved authorization and applicable subscriptions/terms. No credentials, premium entitlements, or DRM circumvention are included.

## Engineering guardrails

1. Provider failures are isolated and surfaced as source availability, not fatal player errors.
2. Cache downloaded audio under the existing Vesper cache directory and keep user library paths unchanged.
3. Respect preview duration; do not display a 30-second sample as if it were a full track.
4. Do not ship API keys, scrape private endpoints as if they were stable public APIs, or bypass DRM/paywalls.
5. Add a source only after its metadata mapping, playback path, timeouts, and failure behavior are covered by tests.
6. Avoid bundling third-party executables or drivers without license review and explicit user consent.

## Research references

- [yt-dlp supported extractors](https://github.com/yt-dlp/yt-dlp/blob/master/supportedsites.md) — documents the SoundCloud search prefix and supported site extractors.
- [yt-dlp project](https://github.com/yt-dlp/yt-dlp) — optional external extractor/download engine.
- [Aurral](https://aurral.org/) — discovery, local music library, playlist workflows, and integrations.
- [MusicWasp](https://giwisoft.github.io/music-wasp/) — local-first playback, podcast RSS/Atom, internet radio, custom themes and backgrounds.
- [Soundspan](https://github.com/soundspan/soundspan) — reference for combining local libraries, streaming integrations, podcasts, and discovery.
- [Lokal](https://github.com/lokal-music/desktop) — reference for multi-source search, user-provided links, and local library integration.

No source code from these projects is copied into Wicked Music by this research document. Check each project's current license and the relevant service terms before any reuse.
