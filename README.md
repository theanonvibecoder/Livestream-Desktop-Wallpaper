# Active Wallpaper App for Livestreams

**Version:** `v0.0.0.1` (see root `VERSION` and csproj `InformationalVersion`)  
**License:** [Apache License 2.0](LICENSE) — Copyright 2026 The Active Wallpaper App For Livestreams authors  
**Authors:** Active Wallpaper contributors

Windows desktop wallpaper that plays a YouTube livestream **behind** your icons, controlled from the system tray.

**Stack:** .NET 8 · WPF · WebView2 · NotifyIcon tray · WorkerW / Progman HWND layering

## Build

```powershell
cd <path-to>\ActiveWallpaperAppForLivestreams
dotnet build
```

## Run

```powershell
dotnet run --project .\src\ActiveWallpaperAppForLivestreams\ActiveWallpaperAppForLivestreams.csproj
```

Or launch the built exe under `src\ActiveWallpaperAppForLivestreams\bin\Debug\net8.0-windows\`.

**Requirements**

- Windows 10/11
- [.NET 8](https://dotnet.microsoft.com/download/dotnet/8.0) (or a newer SDK that can target `net8.0-windows`)
- [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (usually already installed)

## First-run default

If settings are missing, the app starts on:

`https://www.youtube.com/@dustupstexas/live` (Dust Ups Texas)

Audio is **muted by default**. Last URL, selected catalog stream id, and mute/pause flags are saved under:

`%AppData%\ActiveWallpaperAppForLivestreams\settings.json`

## Family Friendly stream catalog

A curated, data-driven catalog ships as `Catalog/stream-catalog.json` (also embedded in the assembly).

- Categories → streams (`id`, `name`, `url`, optional `channelId`, optional `notes`)
- MVP ships only **Family Friendly** content
- Current category: **Wildlife & Habitat Restoration** (Dust Ups Texas, Explore Africa, Explore Live Nature Cams, International Wolf Center, Monterey Bay Aquarium, Cornell Lab Bird Cams)
- Tray: **Streams** submenu + **Browse catalog…** picker
- Selecting a stream persists it; custom **Set URL…** also persists

## Tray menu

- **Set URL…** — paste a YouTube watch / live / embed / shorts / youtu.be URL
- **Browse catalog…** / **Streams** — pick a curated Family Friendly stream
- **Mute / Unmute** — rebuilds embed `mute=` and applies DOM/script backup after navigation
- **Pause / Resume** — **best-effort only** via page JS / player postMessage; may no-op on some embeds. Mute and Reload remain reliable.
- **Reload**
- **Quit** — detaches WorkerW, disposes WebView2, removes tray icon

## Known limitations

- **YouTube ToS / embedding:** playback uses the official YouTube embed (or channel live page when needed). Respect YouTube’s Terms of Service; some streams block embedding or require interaction.
- **Channel `/live` URLs:** when a UC channel id is known, the app uses `embed/live_stream?channel=…`. Otherwise it opens the live page in WebView2.
- **Pause/resume:** not guaranteed across all YouTube page variants; treat as optional convenience.
- **Multi-monitor:** primary monitor only in this cut.
- **Performance:** full-screen WebView2 uses GPU/CPU; session lock attempts WebView2 suspend; quit or pause when idle.
- **Explorer restart:** WorkerW attachment is retried with backoff if the desktop shell restarts.

## Project layout

```
ActiveWallpaperAppForLivestreams.sln
LICENSE / NOTICE / VERSION
src/ActiveWallpaperAppForLivestreams/
  WallpaperHost.xaml(.cs)
  Services/DesktopWallpaper.cs
  Services/TrayIconService.cs
  Services/YouTubeUrlHelper.cs
  Services/StreamCatalogService.cs
  Catalog/stream-catalog.json
  Models/
```
