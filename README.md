# Wicked Music

Wicked Music is a Windows desktop audio player based on the uploaded Vesper WPF application. The original WPF interface, playback engine, local library, playlists, queue, themes, mini-player, and vocal tools are retained as the starting foundation.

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
build.bat
```

Or:

```powershell
msbuild WickedMusic.csproj /p:Configuration=Release /p:Platform=x64
```

GitHub Actions installs the MSBuild toolchain, builds on a Windows runner, and publishes the executable as a workflow artifact.

## Baseline and follow-up

This initial commit establishes the branded source baseline and reproducible Windows CI build. It does not claim that optional integrations such as synchronized music video, external lyrics providers, or Discord Rich Presence are already implemented. Those will be added as separately tested feature work.

Review and add the appropriate license before redistributing the upstream Vesper-derived source.


## Optional Discord Rich Presence

Wicked Music includes a dependency-free Discord Rich Presence bridge. When Discord desktop is running, it can publish the current track title and artist and update the playback state. It is opt-in: create a Discord application in the Discord Developer Portal, then put its Application ID in `%AppData%\Vesper\discord-app-id.txt`. Restart Wicked Music after adding the ID. Remove the file to disable presence. No Discord credentials or bot token are requested or stored. The existing Vesper settings/library folder is retained so the original library and preferences remain available.
