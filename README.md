# Livestream Desktop Wallpaper

**Version:** `v0.4.0.25` (see root `VERSION` and csproj `InformationalVersion`)  
**License:** [Apache License 2.0](LICENSE) — Copyright 2026 The Active Wallpaper App For Livestreams authors  
**Authors:** Active Wallpaper contributors

**Livestream Desktop Wallpaper** plays a Family Friendly YouTube livestream **behind** your icons, controlled from the system tray. It is free. The project folder and executable stay `ActiveWallpaperAppForLivestreams`. **About…** on the tray menu shows the name, version, that it is free, and a brief Apache License 2.0 pointer.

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
- [.NET 8 Desktop runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (or a newer SDK that can target `net8.0-windows`)
- [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (usually already installed)

## Developer options

Fast local workflow via `scripts\Dev.ps1` (portable publish preferred over MSIX):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 install
powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 install -NoStartAtLogon
powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 install -NoFirstAvailable
powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 uninstall
powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 uninstall -Purge
powershell -ExecutionPolicy Bypass -File .\scripts\Dev.ps1 test
```

| Command | What it does |
| --- | --- |
| `install` | **Quick Install** — publishes portable `win-x64` if missing/stale, ensures a Start menu shortcut, and starts the app so the livestream wallpaper is up. It stops and names the download page when the .NET 8 Desktop Runtime or the WebView2 Runtime is missing. It does not download or install those runtimes. It also adds a shortcut in the per-user Startup folder so the tray icon and wallpaper load the next time you sign in to Windows. That sign-in shortcut is on by default. Pass `-NoStartAtLogon` to leave it out, which also removes one from an earlier install. Pass `-NoFirstAvailable` to leave auto-switch off for the first launch: it writes `%AppData%\ActiveWallpaperAppForLivestreams\no-first-available` only when `settings.json` is not already there, and a later tray choice is kept. Installing again without that switch removes the marker when `settings.json` is still absent. Idempotent if already running (skips republish/restart). The sign-in shortcut is still updated. Quick Install registers the portable app in Windows Settings → Apps. |
| `uninstall` | **Quick Uninstall** — signals the app’s named quit event (`Local\ActiveWallpaperAppForLivestreams-Quit`) so WorkerW/WebView/tray tear down cleanly, then removes Start menu shortcuts, the sign-in Startup shortcut, the Windows Settings entry, and AppX registration if present. **Does not** delete the portable install folder, `%AppData%\ActiveWallpaperAppForLivestreams` (settings, the availability log, and pre-recorded links), or `%LocalAppData%\ActiveWallpaperAppForLivestreams\WebView2` unless you pass `-Purge`. `-Purge` uninstalls the per-machine MSI with `msiexec /x` and that install's product code when Windows Installer still has it, then removes `%LocalAppData%\ActiveWallpaperAppForLivestreams` including the WebView2 user-data and cache folder, plus settings and logs. If PowerShell is not already elevated, Windows asks to approve that uninstall. The built MSI file under `artifacts` is kept. Uninstall from Windows Settings runs `ActiveWallpaperAppForLivestreams.exe --uninstall`, which removes the portable program folder and shortcuts that point at it, and keeps that settings folder. A portable folder that contains a directory junction is left in place. |
| `test` | **Run tests** — `dotnet test` on the solution (URL resolve, catalog, availability schedule, and playback helpers). |

Also: `dotnet test` from the repo root.

## Packages (portable + MSIX sideload)

```powershell
powershell -ExecutionPolicy Bypass -File .\packaging\Build-Packages.ps1
```

| Artifact | Location |
| --- | --- |
| Portable zip | `artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-win-x64-portable.zip` |
| Portable folder | `artifacts\portable\win-x64\` |
| Self-contained zip | `artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-win-x64-self-contained.zip` |
| MSI | `artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-win-x64.msi` |
| Sideload MSIX | `artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-sideload.msix` |

Details: [`packaging/README.md`](packaging/README.md).

### Sideload the MSIX (Windows 11, local self-signed)

1. Build packages (creates a **self-signed** cert if needed).
2. Enable **Sideload apps** or **Developer Mode** (Settings → System → For developers).
3. Install the public cert into **Local Machine\Trusted People** (elevated):

```powershell
powershell -ExecutionPolicy Bypass -File .\packaging\Install-SideloadCertificate.ps1
```

4. Install the package:

```powershell
Add-AppxPackage -Path .\artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-sideload.msix
```

**Signing limitations:** the included publisher cert (`CN=Active Wallpaper Sideload Authors`) is for **local sideload only**. It is not a publicly trusted certificate and must not be treated as a Store or Authenticode public publisher identity. The private PFX is gitignored.

### Microsoft Store (later — not submitted here)

The MSIX uses desktop-bridge / `runFullTrust` layout suitable for a future Store package. Before Store submission you must reserve the name in Partner Center, replace Identity `Name`/`Publisher` with Store-assigned values, and sign with Store/Partner Center certificates — not the sideload PFX. No Store submission is performed by this repo’s scripts.

### Portable run

Unzip the portable archive (or use `artifacts\portable\win-x64\`) and run `ActiveWallpaperAppForLivestreams.exe`. Requires .NET 8 Desktop + WebView2 on the machine. The zip includes `LICENSE`, `NOTICE`, and `FIRST-RUN.txt`. That note names the runtime requirements, says settings stay under `%AppData%\ActiveWallpaperAppForLivestreams`, and says uninstall keeps those settings unless Purge is used. `NOTICE` names the system WebView2 Runtime as a machine dependency that is not bundled with the app.

The self-contained zip is a separate artifact. It includes the .NET 8 Desktop Runtime, so that runtime does not have to be installed first. It still needs the Microsoft Edge WebView2 Runtime. Unzip `artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-win-x64-self-contained.zip` and run `ActiveWallpaperAppForLivestreams.exe`. The framework-dependent portable zip, the MSI, and the MSIX stay the normal packages.

Quick Install and the developer CLI `install` in `scripts\Dev.ps1` stop when the .NET 8 Desktop Runtime or the WebView2 Runtime is missing. The message names the missing runtime and the download page: https://dotnet.microsoft.com/download/dotnet/8.0 for the x64 .NET 8 Desktop Runtime, and https://developer.microsoft.com/microsoft-edge/webview2/ for the Evergreen WebView2 Runtime. Setup does not download or install either runtime. The MSI stops with the same names and pages when a required runtime is missing. If WebView2 is missing when the app starts, a prompt names that runtime and the same download page. A framework-dependent copy cannot show its own prompt when the .NET 8 Desktop Runtime is missing, because the app has not started. Use the self-contained zip in that case, or install the runtime first.

### Install the MSI

The MSI is a 64-bit per-machine setup. It asks for administrator approval and installs to `Program Files\Active Wallpaper App for Livestreams`. It adds a Start menu shortcut named Livestream Desktop Wallpaper. **Start when you sign in** is selected by default and puts a shortcut in that user's Startup folder. Clear that feature on the setup’s feature page, or install from a command line. When setup finishes, **Launch Livestream Desktop Wallpaper** is checked, and the app starts in the installing user's session rather than as the elevated setup process. A quiet or basic install starts it too. Pass `WIXUI_EXITDIALOGOPTIONALCHECKBOX=0` to leave it stopped:

```powershell
msiexec /i .\artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-win-x64.msi REMOVE=StartAtLogon
msiexec /i .\artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-win-x64.msi NOFIRSTAVAILABLE=1
msiexec /i .\artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-win-x64.msi WIXUI_EXITDIALOGOPTIONALCHECKBOX=0
```

Windows Settings shows the green leaf from the app icon. Uninstall from Windows Settings, or `msiexec /x` with the same file. Before the installer deletes files, it runs the installed app with `--signal-quit` so the running wallpaper can leave the desktop. That uses the same quit event as Quick Uninstall. Uninstall removes the program files and the shortcuts. Settings, the availability log, and pre-recorded links stay in `%AppData%\ActiveWallpaperAppForLivestreams`. The MSI keeps its shortcut markers in `HKCU\Software\ActiveWallpaperAppForLivestreams\WindowsInstaller` for the user who runs setup, and removes those values on uninstall. The same .NET 8 Desktop runtime and WebView2 Runtime requirement applies. The MSI is signed with the local sideload certificate.

## First-run default

If settings are missing, the app starts on:

`https://www.youtube.com/watch?v=OKsSl9Rs4Cg` — Dustups Ranch (Sierra Blanca, TX, USA). When Dustups has more than one live and the current one is portrait, the app prefers a landscape Dustups live.

Audio is **muted by default**. **Auto-switch to first livestream** is on: startup plays the first catalog livestream a check has marked live, or waits for that check and then switches. The choice is `autoSwitchToFirstAvailable` in `settings.json`. A file that omits the key keeps it on. Turning it off in the tray stays off on the next launch. Quick Install `-NoFirstAvailable`, or `msiexec /i` with `NOFIRSTAVAILABLE=1`, writes a `no-first-available` marker so the first launch starts with it off. That marker does not replace a settings file that is already there.

Last URL, selected catalog stream id, mute, volume, brightness, quiet hours, wallpaper screens, and pause are saved under:

`%AppData%\ActiveWallpaperAppForLivestreams\settings.json`

Every save writes `appVersion` with the running program version. A file that omits it still loads, and the log says the version was missing. A file written by a different version also loads; the log names both versions and the known fields are kept. The next save records this build. A file that cannot be parsed is still moved to `settings.json.bad` and the app starts from defaults.

## Family Friendly stream catalog

A curated, data-driven catalog ships as `Catalog/stream-catalog.json` (also embedded in the assembly).

- Categories → streams (`id`, `name`, `url`, optional `channelId`, optional `notes`, optional `timeZone`, optional `donationUrl`, optional `aboutUrl`). `timeZone` is an IANA zone for that camera site. A channel that spans more than one zone, or a site that is not known, leaves it out. When it is set, the tray row tooltip and **Browse catalog…** name the zone and estimate daytime there (about 7:00 a.m. to 7:00 p.m. at the site) in your local time. The checks log adds the same line. The menu label stays the stream name.
- MVP ships only **Family Friendly** content
- Categories: **Wildlife & Habitat Restoration**, **Aquariums**, **Zoos**, and **Conservation Organizations**. Dustups Ranch (Sierra Blanca, TX, USA) stays the default.
- Tray and **Browse catalog…** share the same list. Selecting a row plays that stream and does not pin it. A saved pin list from an older settings file is cleared the next time settings load. A background check adds a stream to **Live now** as soon as that stream is found live, marks playable streams with **●**, and sorts those to the top of each category. The lookup for the stream that is playing does the same when its saved answer had dropped out of the menu. Live now does not wait until every stream has been checked. If the tray menu is open, the new row is applied when the menu closes. A failed check is left unmarked. The progress log notes the selected livestream first, or the one queued while the current picture stays up. On a first launch that is Dustups Ranch. A check that is still fresh is named from the saved result and is not asked again. The Dustups Ranch pre-recorded list is checked next and that line is written to the same log. When the list changes, the tray menu updates, including the first time a video appears. The other livestreams follow in the progress log: ones that were live on the last saved check, in a random order, then the other streams that are due, also in a random order. The last completed check is saved in `%AppData%\ActiveWallpaperAppForLivestreams\availability-log.json` and kept across uninstall unless you pass `-Purge`. A stream is not asked again until the check interval has passed.
- **Pre-recorded** lists links to recent completed livestreams from Shaun Overton's Dustups Ranch channel only. Up to eight of those videos are listed directly under **Pre-recorded**. A longer list is grouped by category and channel. Other catalog channels stay live streams and are not listed there. The timeline and the tray name use that same list, so a saved link from another channel is not treated as a pre-recorded video. The app does not download the videos. It reads that channel's Streams page about every 3 minutes, and skips it for 12 hours after a successful check. The tray list is updated when those links change. The links are saved in `%AppData%\ActiveWallpaperAppForLivestreams\prerecorded.json` and kept across uninstall unless you pass `-Purge`. That Streams-page check runs during the availability sweep, after the selected or queued livestream and before the other livestreams, so a new video can show up in the menu without waiting for every camera. It still skips for 12 hours after a successful check. A completed episode is not added to **Live now**.
- Selecting a stream persists it. While a livestream is already playing, a different livestream is checked first and the picture stays until that one is on air. A saved recording and a pasted watch video switch immediately. Custom **Set YouTube URL…** persists the same way. **None** and **Quit** still stop playback.

## Tray menu

Left-click or right-click the leaf icon to open the menu. Choosing a stream does not show a balloon. If the new livestream is not on air while another is already playing, the same tray cue says so and the current picture stays. That cue has **Open Live now**, which opens the tray menu with **Family Friendly streams** and **Live now** expanded. It does not change the stream. On startup a small cue sits just to the left of the corner for about six seconds. A drawn arrow, like ↘, sits in the corner nearest the notification area. Its stroke is a soft curve, because the tray only sits roughly that way. A Windows balloon there does not cover the cue, and the wallpaper is not the only sign that the app is running. It uses system colors in High Contrast and a light or dark pair otherwise. Click it, press Escape if it has focus, or wait and it closes. It does not cover the desktop and does not take over the mouse for the rest of the screen.

- **Set YouTube URL…** — paste a YouTube watch / live / embed / shorts / youtu.be URL
- **Donate to …** — shown only while the playing stream is a Family Friendly catalog stream whose `donationUrl` is an https page for that project on the default port, with no user name or password, no loopback host, and no local, private, or link-local address. It opens that page. If a direct open is refused unless the visit came from the project's own site, Donate opens the catalog about page when that page is on the same site, otherwise the site home, otherwise the page one level up. A browser check that only a real browser can pass still opens the donation page. The address rules above still apply to every page it opens. A name that resolves to a private or local network is not fetched or opened, and a short tray cue says the page stayed closed. A name that cannot be looked up stays closed, and the cue says that name could not be looked up. The row is bold, and its color is chosen so the words stay readable on a light menu, a dark menu, and in High Contrast. It does not animate. The item is hidden for **None (No Live Stream)**, a custom URL, a pre-recorded video, and any stream with no donation link. The catalog does not invent links. explore.org is omitted because its public donate page says it cannot accept a direct donation. A Store build that defines `STORE_BUILD` compiles this item out.
- **About {stream}** — the same kind of row, shown only when donations are compiled in, Donate is hidden, and the catalog has an `aboutUrl` for that stream. It uses the same address rules and opens that project's about page. A name that resolves to a private or local network, or that cannot be looked up, stays closed. It is hidden when the page is unknown. This is not the app's **About…** item.
- **None (No Live Stream)** — the first item under **Family Friendly streams**, above **Live now**, and the same row at the top of **Browse catalog…**. It stops the player and clears the unavailable and loading messages. The tray stays open. The choice is saved in `settings.json`, so the next start stays blank until you pick a stream or paste a URL.
- **Browse catalog…** / **Family Friendly streams** — pick a curated stream. **Family Friendly streams** is the last visible row on the main menu, next to the tray, unless a pre-recorded video is playing. Then **Recording transport…** is the bottom row.
- **Switch to first available livestream** — plays the first catalog stream a check has marked live, in catalog order. Pre-recorded links are skipped. The item stays enabled while no live stream is known, including at startup while checks are still running. Choosing it then waits for a live stream or for that check to finish, switches when one is found, and shows a balloon when the check finishes with none live or cannot tell. When a saved check already shows that none are live, choosing it shows that balloon right away. While startup auto-switch is still waiting for the catalog check, this command stays in that waiting state: a lookup of the stream already on screen does not make it say none are live, and choosing it does not cancel the wait. The item is disabled when that first live stream is already playing. A channel lookup that finds nothing on air also clears the other catalog rows for that channel, so this command does not open a specific watch URL from the same channel.
- **Auto-switch to first livestream** — one row with a check when it is on. On is the default. While it is on, startup uses the same choice as the command above and does it without a balloon: it plays a livestream a saved check has already marked live, or waits until the catalog check finishes and switches when one is found. A lookup of the stream already on screen does not cancel that wait, and Live now keeps saying the check is still running. The one-shot command stays available either way. The choice is saved as `autoSwitchToFirstAvailable` in `settings.json`.
- **Livestream Checks Progress Log…** — a window that lists each catalog availability check as it finishes, including when the next check starts. It opens at half the primary screen's width, as tall as that monitor's usable desktop, above the taskbar, and stays fully on that screen. It keeps the newest 300 lines. The log text uses embedded Figtree (the SIL Open Font License text is `Fonts/Figtree-OFL.txt`) and does not download a font. The check frequency is shown in its own area at the top, with this sweep's stream count and about how long the one-at-a-time pauses will take. A result line stays short, such as `Wolf · live · Central · day 5:00 AM–5:00 PM`. The selected or queued livestream is noted first, then a pre-recorded line such as `Pre-recorded · Dustups Ranch (Sierra Blanca, TX, USA) · Morning walk`, then the other livestreams. Those hours are your local time. The tray tooltip still uses the longer zone sentence. Opening it does not check more often.
- **Recording transport…** — the bottom row of the main menu when a pre-recorded video is playing. A separator sits above it. The words are bold, and their color is a blue chosen so they stay readable on a light menu, a dark menu, and in High Contrast. That blue is not the green used for **Donate**. Hidden unless a pre-recorded video is playing, and the separator hides with it, so **Family Friendly streams** stays the last visible row. A livestream, **None (No Live Stream)**, and a custom URL that is not one of those saved recordings do not show it. When it is shown, it opens a thin bar on the desktop, separate from the wallpaper, mostly the timeline, at the bottom-right of the usable desktop beside the system tray. It offers pause, restart, back and forward 15 seconds, back and forward 1 minute, a slider, and a readout such as `12:40 of 48:00`. It stays open while you move through a long recording. Pause and seeking are best-effort, the same as tray pause.
- **Hide unavailable message** / **Show unavailable message** — the desktop sentence is on by default. Hiding it leaves a black desktop when the selected stream has nothing on air, including when the player reports that the video is unavailable. A playing video is not reloaded. The choice is saved in `settings.json`.
- **Loading** — while a livestream is opening, the desktop shows a message and a progress estimate, such as `Loading "Dustups Ranch (Sierra Blanca, TX, USA)".` on one centered line and `About 42% — opening the player.` on the next. A long name wraps inside that first line. The percent and the stage stay whole, and wrap only between those parts. The estimate moves through finding the broadcast, opening the player, and waiting for the picture. The page shown while the broadcast is still being found has no video, and that estimate stays up until the player opens. It stays short of done until the picture is actually up. If the player reports that the video is unavailable, the message comes down: the named sentence replaces it, or the desktop stays black when that sentence is hidden.
- **Screens** — choose **All screens** or turn each monitor on or off. The menu labels a screen **On** or **Off**. The default is the primary screen, and the last screen stays on. One picture spans the screens that are on, and a screen left off stays clear even when it sits between two that are on. The choice is `wallpaperAllScreens` and `wallpaperScreenDeviceNames` in `settings.json`. A saved screen that is unplugged is skipped; if none of the saved screens are connected, the primary screen is used until one returns.
- **Quiet hours…** — off until you turn it on. It pauses the wallpaper between two local times, saved as `quietHoursEnabled`, `quietHoursStartMinutes`, and `quietHoursEndMinutes`. A window that crosses midnight, such as 22:00 to 07:00, is quiet from the start until the end. The same start and end do nothing. The check uses the existing once-a-second timer. The tray status says `Paused for quiet hours`. When the window starts or ends while the app is already running, the tray shows one note and closes it after 10 seconds. Starting the app during quiet hours does not show that note. The note says the wallpaper is paused until the end time. When the window ends, it says the wallpaper is playing again only if sleep, a fullscreen app, your Pause, and **None (No Live Stream)** are all clear. Sleep is named first, then a fullscreen app, then quiet hours. Your Pause checkmark stays as you set it.
- **Brightness** — a slider from 0 to 100, saved as `maxBrightness`. It dims the video with a CSS brightness filter on the video element. It does not change the volume. 100 leaves the picture unchanged. A settings file that omits it stays at full brightness. Dragging previews the level. Releasing the slider, or closing the menu, saves it.
- **Volume** — a slider from 0 to 100, saved as `volume`. Dragging previews the level. The player keeps the newest level instead of catching up through every step of the drag. Releasing the slider, or closing the menu, saves it. Mute still silences the stream. Unmute uses the slider level.
- **Mute / Unmute** — rebuilds embed `mute=` and applies DOM/script backup after navigation. The caption is the action, with no checkmark.
- **Pause / Resume** — **best-effort only** via page JS / player postMessage; may no-op on some embeds. Mute and Reload remain reliable.
- **Reload**
- **Show live chat** — a top-level item on the leaf tray menu. Chat stays off until you turn it on. While chat is open, the same item reads **Hide live chat**. It shows YouTube's live chat for the current stream in a separate window, and it does not open at launch. The choice is not saved. While the session is locked, a fullscreen app is in front, or quiet hours are on, an open chat window is hidden and its browser is suspended, then shown again when playback resumes.
- **Dim at the site's night** — off until you turn it on. Outside the playing site's daytime window, about 7:00 to 19:00 in that site's time zone, the picture uses 60 percent of the brightness slider. Volume stays as it is. A site with no known time zone keeps the slider brightness. The choice is saved as `dimAtSiteNight`.
- **Clear browser data on next start** — a check means the next launch deletes the WebView2 folder, the WebView2Screen folders, and the WebView2Chat folder under `%LocalAppData%\ActiveWallpaperAppForLivestreams`. Those folders hold YouTube playback data and live chat data on this PC. Choosing it does not delete anything until the next start, after the browser has exited. Choosing it again cancels that. A short cue confirms it is armed.
- **Check for updates…** — opens **Version Updates**. That window shows the running version. **Check For Updates** on the window is the only check, and nothing checks at startup or on a timer. This copy has no update page, so the button says so and does not contact a server. A build compiled with `STORE_BUILD` uses that same button to open Microsoft Store updates.
- **Quit Livestream Desktop Wallpaper** — sits above **About…** on the main menu. A click next to the tray hits **Family Friendly streams** first, unless **Recording transport…** is showing, when that bottom row is nearest the tray. It detaches WorkerW, waits briefly for an in-flight suspend or player command, stops a stream change that is still running, disposes WebView2, and removes the tray icon. If that player work does not finish, quit continues. Closing the process does not wait on the UI thread for the WebView dispose.
- **About…** — the product name, version, that the app is free, a brief Apache License 2.0 pointer, where playback and live chat data are stored, that **Show live chat** stays off until you turn it on and reads **Hide live chat** while chat is open, that a donation link or project About page to a private network is left closed, that a refused page says **Donation page stayed closed** or **About page stayed closed**, that the page is opened by its host name after the public-address check, and that uninstall keeps settings, the availability log, and pre-recorded links unless Purge is used. **Quit** stays above it. **Family Friendly streams** is the last visible row unless a pre-recorded video is playing, when **Recording transport…** is the bottom row under a separator.

## Known limitations

- **YouTube ToS / embedding:** playback uses the official YouTube embed (or channel live page when needed). Respect YouTube’s Terms of Service; some streams block embedding or require interaction.
- **WebView and lookups:** the main page is HTTPS only: the local player page, YouTube, or the Google account and consent hosts YouTube uses. Video and image hosts load only inside a frame. Cleartext pages, other sites, downloads, and permission prompts are blocked. A catalog lookup that is redirected off YouTube is ignored. The log records the host, not the full address.
- **Channel `/live` URLs:** when a UC channel id is known, the app looks up the current broadcast and plays that video. A finished lookup with nothing on air shows `Livestream "Name" is unavailable.` That page is not used when you pick a different livestream while one is already playing: the current picture stays, and the tray cue says the new one isn't available. That click checks the new channel again first. If the check finds it offline, the row leaves Live now. A Live now mark lasts until the next check of that stream finishes. If that check itself fails, the cue says it couldn't check, and the current picture still stays. A smaller line under it is omitted when another livestream is already known live and auto-switch will not change the stream you picked. While auto-switch is still waiting and one is already marked live, that line names it, such as `Switching to "Wolf"`. `Checking other livestreams.` appears only while a catalog check is running and no other livestream is marked live yet. `The first livestream found will play.` is added only when that wait will switch after the check. The same lookup marks every catalog row for that channel offline, including a pinned watch URL. **Hide unavailable message** leaves that desktop black instead, and an embed error does not invent the sentence. A failed lookup keeps the previous broadcast instead of treating the channel as offline. A lookup that finds a broadcast marks the channel live rows, and marks a pinned watch URL live only when that video is the one on air. The background catalog check asks one stream at a time, with a short pause after each. Streams that were live on the last saved check go first, in a random order, and the other due streams follow in a random order. It does not repeat a completed check until 15 minutes have passed. **Livestream Checks Progress Log…** shows that progress, how many streams this sweep will check, about how long those pauses will take, the check frequency, and, when the catalog names one time zone, a short zone name and the local daytime window.
- **Pre-recorded links:** only Dustups Ranch recordings are listed. Choosing one plays that video and does not follow the channel's next live broadcast. A channel that stays live around the clock may have few saved recordings on its Streams page.
- **Fullscreen apps:** about once a second the app looks at the foreground window. Two samples in a row must agree. An exclusive Direct3D fullscreen app, a borderless window that covers its whole monitor, or a presentation that covers the monitor suspends the WebView2 player. That is the same suspend used when the screen locks: the renderer stops, which drops the livestream's CPU and GPU use, and the tray app stays running. Coming back to the desktop for two samples resumes the stream and keeps whatever pause setting you had. A normal maximized window does not do this while the taskbar is showing, because that window stops at the work area. If the taskbar hides itself, a maximized window with a title bar still does not suspend. Fullscreen video and a browser in F11 do suspend, because they cover the monitor the same way a borderless game does. Game Mode is not checked; Windows does not offer a stable way to ask whether the foreground process is a game. While the session is locked the tray status says `Paused for sleep`. While a fullscreen app is in front it says `Paused for a game`. Quiet hours use that same suspend and say `Paused for quiet hours`. The Pause item stays at the setting you chose. A catalog check can still run in the background. It does not keep the player decoding.
- **Pause/resume and recording transport:** not guaranteed across all YouTube page variants. The transport window can pause and move through a saved recording; a livestream has no timeline.
- **Multi-monitor:** one player covers the screens you check. Monitors with different scaling share that one window's scale. A screen you do not check is not covered.
- **Performance:** full-screen WebView2 uses GPU/CPU; session lock attempts WebView2 suspend; quit or pause when idle.
- **Explorer restart:** WorkerW attachment is retried with backoff if the desktop shell restarts.

## Dependencies

The app targets **.NET 8** (`net8.0-windows`) and the pinned **WebView2 SDK** `1.0.4314.35`. Playback uses the Evergreen WebView2 Runtime already installed with Edge; the package does not pin that browser build. The only direct NuGet package in the app is that SDK. Catalog checks use `HttpClient` in `YouTubeUrlHelper` for YouTube documents. The WebView loads YouTube. Nothing else in the app opens a network client.

`scripts/Check-Dependencies.ps1` checks those target frameworks and exact package versions, rejects a floating version, and rejects a new `HttpClient` outside `YouTubeUrlHelper`. It prints the installed Evergreen runtime when it finds one. A missing runtime is a warning unless you pass `-RequireRuntime`.

## Privacy

Playback and the catalog live check contact YouTube. **Donate** or a project **About** page opens that https page in a locked-down window in this app, using the public address the app checked. After that public-address check, the page is opened by its host name so the certificate is checked for that name, and the connection uses the public address already checked for that name. A name with no saved address is looked up again, and a private or local address stays closed. A later redirect stays closed until the app has checked it, and an unexpected host stays closed unless **Allow unexpected donation hosts** is on. A donation name that points at a private network is left closed. A build that defines `STORE_BUILD` leaves both out. Settings, the availability log, pre-recorded links, and `app.log` stay under `%AppData%\ActiveWallpaperAppForLivestreams`. YouTube playback data stays under `%LocalAppData%\ActiveWallpaperAppForLivestreams\WebView2`, and live chat data stays under `%LocalAppData%\ActiveWallpaperAppForLivestreams\WebView2Chat`, until **Clear browser data on next start** removes both folders. Donation and About page data stays under `%LocalAppData%\ActiveWallpaperAppForLivestreams\WebView2Donation`. **Show live chat** stays off until you turn it on from the leaf tray menu. A donation name or project About name that points at a private network, or that cannot be looked up, is left closed. The app does not send its own telemetry. **Check For Updates** does not contact a server in this build. `clearWebViewDataOnNextStart` in `settings.json` is that tray choice.

A Microsoft Store listing needs a public privacy policy URL. This repo does not have one. Add the URL when a page is published; do not invent one.

## Project layout

```
ActiveWallpaperAppForLivestreams.sln
LICENSE / NOTICE / VERSION
scripts/Dev.ps1                  # Quick Install / Uninstall / test
scripts/Check-Dependencies.ps1   # .NET 8, NuGet pins, YouTube-only HttpClient
packaging/                       # MSIX manifest, MSI authoring, cert + build scripts
src/ActiveWallpaperAppForLivestreams/
  WallpaperHost.xaml(.cs)
  Services/...
  Catalog/stream-catalog.json
tests/ActiveWallpaperAppForLivestreams.Tests/
```
