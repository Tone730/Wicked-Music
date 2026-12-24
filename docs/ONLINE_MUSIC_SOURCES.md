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
| Jamendo | Optional public catalog search using a user-supplied developer Client ID | Uses the API audio stream directly (no offline download/cache); stores the exact Creative Commons license URL and opens the artist/track attribution page from the source column. API use is non-commercial unless Jamendo separately approves/licences commercial use. |
| Radio Browser | Public directory station search | Live station URL is opened directly by WPF MediaPlayer; not cached as a finite file. Live stations do not support seek or offline stem separation. |
| Internet Archive audio | Advanced Search + per-item metadata lookup | Only audio files with Public Domain, CC0, CC BY, CC BY-SA, or CC BY-ND metadata are surfaced. Stream/download remains subject to item terms and metadata accuracy. |

The SoundCloud and external-source download path validates HTTP/HTTPS URLs, uses a per-track cache entry, rejects missing/empty output, and does not attempt to bypass paywalls or DRM. Live radio is handled as a direct stream and never sent through the finite-file download cache. Provider terms and creator permissions still apply. Search results and extraction can fail when upstream sites change.

## Candidate additions

- **Internet Archive audio:** integrated using advanced search and per-item metadata. Results are limited to files carrying Public Domain, CC0, CC BY, CC BY-SA, or CC BY-ND signals; this conservative metadata filter is not a legal review.
- **Jamendo:** integrated optional search using a user-supplied Client ID stored locally at `%AppData%\\Vesper\\jamendo-client-id.txt`; playback uses the API-provided HTTPS audio stream directly, validates and stores the returned Creative Commons license URL, and exposes the Jamendo attribution backlink. No Jamendo download or offline cache is offered.
- **Radio Browser:** integrated station search and direct live stream playback. Directory metadata and individual station uptime are not guaranteed; stations can disappear or reject playback.
- **Podcast directory:** integrated Apple public podcast catalog search to discover RSS feed URLs and subscribe. RSS/Atom remains the playback/download source; catalog entries are discovery metadata, not a proprietary paid podcast stream.
- **Podcast RSS/Atom:** publisher-provided enclosures, offline downloads, listened state and OPML import/export are integrated.
- **Subsonic-compatible servers:** optional user-configured Navidrome, Airsonic, or Gonic server connections; user supplies server URL and credentials locally.
- **Jellyfin:** separate user-authorized server integration; do not conflate it with the Subsonic API.
- **Jamendo:** implemented optional catalog and direct streaming, subject to a registered client ID and the provider's applicable usage terms.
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


## Provider access review — December 22, 2026

This section distinguishes catalog discovery, metadata import, preview playback, and full-track streaming. A provider appearing in search does not mean Wicked Music can legally play its full catalog.

### SoundCloud

- Existing implementation: yt-dlp search using the scsearch20: prefix. This is extractor-backed, not official SoundCloud API integration; it depends on installed yt-dlp and public track availability.
- Official API: current documentation describes OAuth 2.1 and app credentials. App registration currently requires SoundCloud Artist Pro. Public API access is subject to review; API rules generally prohibit commercial use and downloading/storing SoundCloud content.
- Direction: retain public-link/search only where permitted. Do not add a downloader, offline cache, or private-content workaround for SoundCloud. If official API access becomes available, implement it separately with attribution and no provider-audio persistence.

References: https://developers.soundcloud.com/docs/api/guide.html ; https://developers.soundcloud.com/docs/api/register-app.html ; https://help.soundcloud.com/hc/en-us/articles/115003446727-SoundCloud-Public-APIs

### Spotify

- Existing implementation: no native Spotify catalog or audio provider is registered. Search recognizes HTTPS Spotify track, album, playlist, artist, show, and episode links and opens them in the user's browser.
- Spotify Development Mode is intended for personal, non-commercial projects. The app owner needs Premium, a Development Mode app is limited to five authorized users, and Spotify says its platform cannot be used for commercial streaming integrations without approval.
- The Web Playback SDK requires Spotify Premium. It streams Spotify content inside a browser player; it is not a free full-track source for Wicked Music.
- Direction: external Spotify link opening is implemented. Investigate authorized metadata/playlist import only after the user supplies approved Spotify app credentials. Do not extract Spotify audio, bypass Premium, scrape private endpoints, or represent metadata as playable audio. For a commercial/public release, obtain Spotify Business access and written approval before shipping Spotify integration.

References: https://developer.spotify.com/personal/documentation/web-api/concepts/access-tiers ; https://developer.spotify.com/personal/documentation/web-playback-sdk/tutorials/getting-started ; https://developer.spotify.com/blog/2026-02-06-update-on-developer-access-and-platform-security

### Deezer

- Existing implementation: public Deezer catalog search; Wicked Music now returns only entries with a valid HTTP(S) preview URL and caps playback duration at 30 seconds. Catalog-only entries without a playable preview are omitted; no full-track playback.
- Important upcoming change: Deezer's community team announced on December 19, 2026 that developers.deezer.com will close and unauthenticated public API access will be discontinued in January 2027. This threatens the current search integration; the normal Deezer listener service is not shutting down.
- Direction: treat current Deezer search as temporary/at-risk. Keep provider errors isolated, and disable the endpoint when shutdown takes effect unless Deezer provides a supported partner route. Do not replace it with undocumented endpoints or scrape private APIs.

Reference: https://en.deezercommunity.com/features-feedback-44/permission-to-use-deezer-30-second-previews-in-a-music-quiz-game-app-not-video-83699

### Open-source music apps worth studying

These are reference implementations, not automatic code donors. Their UI and architecture can inform Wicked Music; copied code must pass license, attribution, dependency, and compatibility review.

| Project | Repository license reported by GitHub | Useful ideas | Reuse caution |
|---|---|---|---|
| Nuclear — https://github.com/nukeop/nuclear | AGPL-3.0 | Provider/plugin SDK, source-specific search, unified queue, playlists, lyrics, themes, plugin store, MCP control | AGPL obligations can affect distribution of derivative/combined work. Prefer architecture study unless we deliberately accept compliance. |
| Riff — https://github.com/rootscripts/riff | AGPL-3.0 | SoundCloud + YouTube Music + local library, source fallback, lyrics, audio effects, playlist import, visualizers | AGPL; inspect code and service terms before reuse. |
| Soranix — https://github.com/mixooo/Soranix | MIT | Unified multi-service queue, classic desktop UX, Spotify/SoundCloud/YouTube Music/Plex/Navidrome/radio, lyrics, Discord and scrobbling | Preserve notices and separately review every provider integration. |
| OpenWave — https://github.com/bebeyat/openwave | Apache-2.0 | Audio pipeline, playlist import, effects, remote control, portable packaging | Validate maturity and per-file notices before reuse. |
| Harmonoid — https://github.com/harmonoid/harmonoid | NOASSERTION reported by GitHub API | Local library performance, tag handling, gapless playback, ReplayGain, lyrics, media keys | No clear repository SPDX license detected; do not copy code until license is confirmed. |
| SpotyCloud — https://github.com/sqweeet/SpotyCloud | MIT | SoundCloud playback UI, queue controls, media keys, radio-like discovery | Small project; verify API usage and maintenance before relying on it. |
| Muffon — https://github.com/Russ76/muffon_music | AGPL-3.0 | Multi-source discovery across Deezer, SoundCloud, Spotify, Bandcamp, YouTube Music, metadata and recommendation UX | Older repository activity and AGPL obligations; research only until reviewed. |

Nuclear is the strongest architectural reference for a source-provider plugin system. Soranix is the strongest reference for a unified desktop queue across services. Harmonoid is useful for local-library/audio-engine ideas, but its license must be clarified before code reuse.

### Implementation sequence

1. Keep the current local library and queue as the canonical app model. Each provider should return a normalized Track with explicit SourceProvider, source URL, preview/full-track status, attribution URL, and playback capability.
2. Separate capabilities: Search, Metadata, PlaylistImport, PreviewPlayback, FullPlayback, and ExternalOpen. Never infer full playback from a search result.
3. Add Spotify URL recognition and external-open behavior first; implement authorized metadata/playlist import only after credentials and account tier are configured. Do not promise Spotify free in-app playback.
4. Keep SoundCloud search visibly labeled as yt-dlp/extractor-based, separate from official OAuth API. Enforce provider-specific download/cache rules rather than routing every source through the same downloader.
5. Mark Deezer preview-only and sunset-sensitive. Build provider health/availability state so a retired endpoint does not stall unified search.
6. Prioritize genuinely playable and rights-clear catalogs: Audius, Jamendo tracks with validated Creative Commons license metadata and direct-stream-only handling, Internet Archive items with explicit public-domain/CC license metadata, user-owned Subsonic/Navidrome libraries, and publisher podcast/radio streams.
7. Add provider-level tests for URL validation, metadata normalization, timeouts, cancellation, preview limits, attribution, and queue fallback. Keep credentials out of source control and logs.

No code from the projects listed above has been copied into Wicked Music by this research update.


### Jamendo API compliance

Jamendo API content is published under individual Creative Commons licenses. Wicked Music validates that the returned license URL is on the Creative Commons domain and matches a recognized CC or public-domain URL before showing the result. The exact license URL and a Jamendo track backlink are retained on the Track model; the source-column text opens that attribution page.

Jamendo API terms require crediting the artist, crediting Jamendo as provider, and providing a direct backlink to each track. The API is free for non-commercial use; commercial use requires contacting Jamendo for a separate quote/approval. The terms also prohibit designing an app around offline caching or offline access. For that reason, Jamendo now uses its API audio stream directly and is explicitly excluded from the normal download/cache and offline stem-separation path. Do not add Jamendo offline downloads or route these tracks through StreamCache.

References:
- https://devportal.jamendo.com/api_terms_of_use
- https://developer.jamendo.com/v3.0/tracks
- https://developer.jamendo.com/v3.0/tracks/file

