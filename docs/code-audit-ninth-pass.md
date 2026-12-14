# Code audit, ninth pass

**Scope:** review of `C:\Users\cfcon\CursorWork\ActiveWallpaperAppForLivestreams` at local commit `e473528f188cc2ed35e934ffea799af063555fe4` (`Bump version to v0.4.0.18 and improve chat focus, tray accessibility, update announcements, availability log writes, and failed chat lookup handling.`). `VERSION` is `v0.4.0.18`. The previous commit `2a3358a3647431d407d3451ec6a54ddb59066537` (`v0.4.0.17`, donation frame connections wait for the checked public address) was used only to judge behavior that this commit left in place. The version was not incremented for this audit. Product code was not changed. Nothing was committed or pushed during the audit.

**Reviewed:** Sunday, Dec 13, 2026, America/Los_Angeles (PT).

**Tests:** Release `dotnet test` on `tests/ActiveWallpaperAppForLivestreams.Tests/ActiveWallpaperAppForLivestreams.Tests.csproj`. 455 passed, 0 failed, 0 skipped. A second Release run of the tests that cover this change passed 9, failed 0, skipped 0.

**Method:** source review of chat focus, tray descriptions, tray slider names, tray and chat status names, Version Updates names and result text, High Contrast brushes, availability log writes, failed chat lookup handling, live chat defaults, the unexpected-host override, Family Friendly catalog filtering, update-check networking, and the donation address check left by `v0.4.0.17`. Focused checks ran against the Release assembly for log writes, failed lookup results, window automation properties, High Contrast brushes applied with the High Contrast argument set to true, and tray accessible names. The session High Contrast flag was false. No live screen-reader session was run, and High Contrast was not turned on for the session. Donation and About pages were not opened in a browser, and live chat was not opened against a running broadcast. The tray slider host did not become selected when the menu was shown from the focused check, so arrow movement of a selected slider host was reviewed in source.

**Priority:** security, then correctness, then performance. Within each area, higher severity comes first.

**Severity**

| Severity | Meaning |
| --- | --- |
| Critical | Exploitable now, or data loss / remote compromise |
| High | Realistic harm on a normal install, or a trust boundary that is already open |
| Medium | Real weakness with a limited trigger, or a failure that leaves a bad state |
| Low | Narrow, latent, or already partly mitigated |

No Critical, High, or Medium findings. The open items are Low.

**Counts:** security 2, correctness 10, performance 3.

## Numbered findings

| # | Severity | Area | Kind | Finding |
| --- | --- | --- | --- | --- |
| 1 | Low | Security | Remaining limit | The donation proxy still accepts local CONNECT requests while the window is open, from loopback clients, limited to port 443 and public addresses. |
| 2 | Low | Security | Remaining limit | Public packages are signed with the local sideload certificate. |
| 3 | Low | Correctness | Defect | A failed availability-log write clears the pending flag, so a later flush does not retry that write. |
| 4 | Low | Correctness | Remaining limit | A repeated live flag keeps the new check time in memory until Flush. A process stop before that flush leaves the older time on disk. |
| 5 | Low | Correctness | Remaining limit | A failed chat lookup clears the chat document and waits, including when the lookup failure is temporary. |
| 6 | Low | Correctness | Remaining limit | Chat opened while playback is held is hidden before focus moves, and showing it again does not move focus. |
| 7 | Low | Correctness | Remaining limit | The Version Updates result keeps the accessible name Update check result after the check finishes. |
| 8 | Low | Correctness | Remaining limit | High Contrast colors are applied when the chat window, quiet hours dialog, and Version Updates window are created. |
| 9 | Low | Correctness | Remaining limit | High Contrast brushes do not restyle the YouTube page inside the chat window. |
| 10 | Low | Correctness | Remaining limit | Quiet hours From and to labels are not tied to the time fields, and the checkbox has no separate accessible name. |
| 11 | Low | Correctness | Remaining limit | The tray status row stays disabled, and a screen reader was not used to hear the status change. |
| 12 | Low | Correctness | Remaining limit | Chat frames stay limited to `about:blank`, `/live_chat`, and `/live_chat_replay` on `youtube.com` or `www.youtube.com`. |
| 13 | Low | Performance | Remaining limit | A change to a different video reloads the chat document. |
| 14 | Low | Performance | Remaining limit | Each tray status change walks the menu and copies tooltips onto accessible descriptions. |
| 15 | Low | Performance | Remaining limit | Mixed-scale screens keep extra players, and a donation page still waits for a host check before a new resource host loads. |

## What passed

- Release tests: 455 passed, 0 failed, 0 skipped.
- The nine tests that cover this change and the kept-chat helper passed: chat status source, failed lookup, tray descriptions, slider percent names, tray status name, Version Updates names and result text, High Contrast window brushes, availability log reload, and the last-known chat video helper.
- Version fields name `v0.4.0.18` in `VERSION`, `AppVersion.Display`, the project file, README, packaging names, and the privacy policy.
- A first availability record writes the file. A later record with the same live flag updates the time in memory and leaves the file unchanged. Flush writes that time, and a new log instance reads it back. A channel change writes immediately. A live-flag change writes immediately and survives a reload.
- `ChatVideoAfterFailedLookup` returns no video. `LastKnownChatVideoId` still returns the remembered video for the same channel and playback. The retry delay stays 30 seconds.
- The chat window keeps `ShowActivated` false. `FocusFromLeafMenu` leaves a hidden window hidden. After the window is shown, that method activates it and keyboard focus is inside the window. Chat is created only from the Show live chat toggle.
- The chat status element is a polite live region and starts with the name Live chat status. The failed-load path sets that status through the live-region helper.
- Volume and brightness accessible names include the current percent, including `Brightness 15% (night, chosen 25%)` when night dimming applies a lower value. The volume track is a tab stop. The volume host description includes the tooltip and the current percent.
- Pause keeps the accessible description `Best-effort only — some YouTube embeds ignore pause.` Mute copies `Audio is muted.` or `Audio is on.` Show live chat copies its tooltip, which says chat stays off until it is turned on.
- The tray status accessible name matches the status text, including `Playing: Wolf` and `Paused: Wolf`. The status row stays disabled.
- Version Updates names Check For Updates and Close. The result element is a polite live region. Clicking Check For Updates writes `No update page is set for this copy.` Opening the dialog does not contact a server. `UpdateCheck.ContactsNetwork` is false while the feed is empty.
- With the High Contrast argument set to true, the chat window, quiet hours dialog, and Version Updates window use the window brush and window text brush. Quiet hours labels, fields, buttons, and the checkbox receive the matching system brushes. With the argument set to false, the chat background stays as it was.
- `_liveChatVisible` starts false. The chat window is created from the Show live chat toggle on the leaf menu. `AllowUnexpectedDonationHosts` defaults to false. Turning it on still asks first, and No is the default answer.
- Catalog loading still skips a category that is not marked Family Friendly. The shipped catalog categories checked here are marked Family Friendly.
- The privacy policy for `v0.4.0.18` still says the app sends no telemetry, live chat stays off until it is opened from the Leaf menu, and the catalog stays local while playback contacts YouTube.
- Donation frame and resource connections from `v0.4.0.17` still wait for `EnsureCheckedAddressAsync` and refuse a private or local address. An unexpected host stays closed unless the override is on.

## What failed or stayed limited

- The availability log retry check failed: after a write was blocked by a read-only file, a later Flush left the earlier check time on disk.
- Arrow movement of a selected slider host was not confirmed. `Select()` left the volume host unselected even though the host could be selected and the menu was visible.
- Screen-reader announcements and a live High Contrast session were not run.

## Constraints

- The app does not send telemetry. Check For Updates does not contact a server in this build.
- The catalog stays Family Friendly only. Categories that are not marked Family Friendly are skipped.
- Live chat stays closed until it is opened from the Leaf menu. Showing the window still does not activate it by itself. The leaf-menu open then moves focus into that window.
- The unexpected donation host override stays off by default.

## Earlier findings

Closed or changed since the eighth pass:

- Tray volume and brightness accessible names include the current percent. The brightness name uses the applied night percent when that differs from the chosen value.
- Tray items with a tooltip copy that tooltip onto the accessible description, including pause being best-effort.
- The tray status accessible name follows the current status text.
- Version Updates names the Check For Updates and Close buttons, and the result element is a polite live region.
- The chat status is a polite live region, and a failed load names that status.
- Opening chat from the leaf menu moves focus into the chat window after it is shown.
- High Contrast brushes are applied to the chat window, the quiet hours dialog, and the Version Updates window when those windows are created.
- A repeated availability answer with the same live flag no longer rewrites the log file on every record. The file is written when the live flag changes, when the channel changes, and when Flush writes the pending times.
- A failed chat lookup no longer keeps the previous broadcast as the current chat video.
- Donation frame connections from the previous commit wait for the checked public address before the proxy connects.

Left in place on purpose:

- Chat stays off by default and opens only from Show live chat on the leaf tray menu.
- The unexpected-host override stays off by default, with the existing warning that it is advised against.
- The catalog stays Family Friendly only.
- The app does not send telemetry. Check For Updates does not contact a server in this build.
- Chat frames stay limited to the two chat paths.
- A different video still loads its own chat document, because a smaller update would need script access.
- A redirect to a host outside the catalog stays closed unless Allow unexpected donation hosts is on.
- The donation proxy cannot require a client secret without a browser prompt, which would stop the donation window from loading. Local CONNECT stays limited to loopback, port 443, and public addresses, and only while the window is open.
- A failed lookup does not keep serving the previous broadcast as the current video.

## Defaults checked

`_liveChatVisible` starts false and is not stored in settings. The chat window is created from the Show live chat toggle. `AllowUnexpectedDonationHosts` defaults to false. `DimAtSiteNight` stays off until it is turned on. The focused tray check listed Show live chat on the leaf menu, and Allow unexpected donation hosts kept the description `Off. Donation and About pages open only on catalog hosts.`

## Security

### The donation proxy accepts local connections while the window is open

**Severity:** Low  
**Area:** Security  
**Kind:** Remaining limit  
**Tested:** Source review of the proxy left in place by `v0.4.0.17` and unchanged by `v0.4.0.18`. The donation window was not opened.  
**Evidence:** `src/ActiveWallpaperAppForLivestreams/Services/DonationPageProxy.cs` listens on loopback while a donation or About window is open, accepts CONNECT only for port 443, and connects only to a checked public address. The latest commit does not change that listener.  
**Why it matters:** local software can still use the open proxy as a narrow HTTPS tunnel. It cannot use that tunnel to reach a private address through this proxy.

### Public packages are signed with the local sideload certificate

**Severity:** Low  
**Area:** Security  
**Kind:** Remaining limit  
**Tested:** Source review of packaging names and the signing note. Packages were not rebuilt for this audit.  
**Evidence:** `packaging/Build-Packages.ps1` and `packaging/README.md` still name the local sideload certificate. The README still says that certificate is for local sideload only.  
**Why it matters:** Windows does not treat the local certificate as a public publisher. This is a packaging trust limit for copies given to other people.

## Correctness

### A failed availability-log write clears the pending flag

**Severity:** Low  
**Area:** Correctness  
**Kind:** Defect  
**Tested:** Focused check that recorded a repeated live flag, marked the log file read-only, called Flush, cleared the read-only flag, called Flush again, and reloaded the file.  
**Evidence:** `AvailabilityLog.Flush` and `Record` set `_unwritten` to false after `SaveLocked`. `SaveLocked` catches a write failure and returns. After the blocked write, the reloaded check time stayed at the earlier flushed time instead of the pending time.  
**File:** `src/ActiveWallpaperAppForLivestreams/Services/AvailabilityLog.cs` (`Record`, `Flush`, `SaveLocked`).  
**Why it matters:** if the log file cannot be written, the pending check time stays in memory for the running process, and a later Flush does not try again unless another repeated record marks the log unwritten. After a restart, the schedule uses the older saved time.

### A repeated live flag keeps the new check time in memory until Flush

**Severity:** Low  
**Area:** Correctness  
**Kind:** Remaining limit  
**Tested:** Focused check of record, reload, and Flush. Source review of Flush calls after a catalog sweep, after a stored channel lookup, after an offline mark, on quit, and on exit.  
**Evidence:** A repeated record left the file unchanged. A second `AvailabilityLog` loaded from that file still had the earlier `CheckedAt`. Flush then saved the newer time. A stop that skips Flush leaves that older time.  
**File:** `src/ActiveWallpaperAppForLivestreams/Services/AvailabilityLog.cs`, `src/ActiveWallpaperAppForLivestreams/App.xaml.cs`.  
**Why it matters:** the running process uses the in-memory time. After an abrupt stop, a stream can look due sooner and be checked again. A normal quit writes the pending times.

### A failed chat lookup clears the chat document

**Severity:** Low  
**Area:** Correctness  
**Kind:** Remaining limit  
**Tested:** `ChatLookup_DoesNotServeThePreviousBroadcastAfterAFailedLookup`, the focused lookup check, and source review of `RefreshLiveChatAsync` and `ShowChatAsync`. Live chat was not opened against a running broadcast.  
**Evidence:** A failed lookup and a wait after that failure both use `ChatVideoAfterFailedLookup`, which returns null. `ShowChatAsync` then sets the status to the sentence that chat needs the current stream's video, and navigates to `about:blank` when the chat view is ready. A later retry waits 30 seconds.  
**File:** `src/ActiveWallpaperAppForLivestreams/App.xaml.cs` (`RefreshLiveChatAsync`), `src/ActiveWallpaperAppForLivestreams/Services/LiveChatPolicy.cs` (`ChatVideoAfterFailedLookup`), `src/ActiveWallpaperAppForLivestreams/LiveChatWindow.xaml.cs` (`ShowChatAsync`).  
**Why it matters:** chat does not keep showing the previous broadcast after a failed lookup. A temporary lookup failure also clears the chat until a later lookup returns a video.

### Chat opened while playback is held does not receive focus

**Severity:** Low  
**Area:** Correctness  
**Kind:** Remaining limit  
**Tested:** Focused check of `FocusFromLeafMenu` on a hidden window and on a shown window. Source review of the leaf-menu open path. The running wallpaper was not started.  
**Evidence:** `ShowLiveChatWindowAsync` shows the window, hides it when playback is held, and calls `FocusFromLeafMenu` only when the window is visible. `FocusFromLeafMenu` returns when the window is hidden. `SetPlaybackHeldAsync` shows the window again without calling `FocusFromLeafMenu`. The focused check confirmed that focus does nothing while the window is hidden, and that a shown window becomes active with keyboard focus inside it.  
**File:** `src/ActiveWallpaperAppForLivestreams/App.xaml.cs` (`ShowLiveChatWindowAsync`), `src/ActiveWallpaperAppForLivestreams/LiveChatWindow.xaml.cs` (`FocusFromLeafMenu`, `SetPlaybackHeldAsync`).  
**Why it matters:** chat opened from the leaf menu while playback is held appears later without that focus move. Chat opened while the window stays visible does receive focus.

### The Version Updates result keeps a fixed accessible name

**Severity:** Low  
**Area:** Correctness  
**Kind:** Remaining limit  
**Tested:** `UpdateCheckDialog_NamesButtonsAndAnnouncesTheResult` and a focused check that clicked Check For Updates and read the accessible name. No screen reader was used.  
**Evidence:** After the click, the result text was `No update page is set for this copy.` The accessible name stayed `Update check result`. The element is a polite live region, and the click raises a live-region change. Chat status, by comparison, sets the accessible name to the status sentence.  
**File:** `src/ActiveWallpaperAppForLivestreams/UpdateCheckDialog.cs` (`RunCheck`, `AnnounceCheckResult`).  
**Why it matters:** the result is visible, and the live region is marked polite. A reader that announces the accessible name hears the fixed label. What a screen reader actually speaks was not checked.

### High Contrast colors are applied when the window is created

**Severity:** Low  
**Area:** Correctness  
**Kind:** Remaining limit  
**Tested:** `HighContrast_UsesSystemColorsOnChatQuietHoursAndUpdates` and a focused check that applied brushes with the High Contrast argument set to true. The session High Contrast flag was false.  
**Evidence:** `HighContrastWindow.Apply` runs from the chat window constructor, and from the quiet hours and Version Updates constructors before and after content is set. Nothing applies those brushes again when the system setting changes later. The forced apply set window, text, field, button, and checkbox brushes on those windows.  
**File:** `src/ActiveWallpaperAppForLivestreams/Services/HighContrastWindow.cs`, `src/ActiveWallpaperAppForLivestreams/LiveChatWindow.xaml.cs`, `src/ActiveWallpaperAppForLivestreams/QuietHoursDialog.cs`, `src/ActiveWallpaperAppForLivestreams/UpdateCheckDialog.cs`.  
**Why it matters:** a window opened while High Contrast is already on receives the system brushes. A window that is already open keeps the brushes from the time it was created.

### High Contrast brushes do not restyle the YouTube chat page

**Severity:** Low  
**Area:** Correctness  
**Kind:** Remaining limit  
**Tested:** Focused check of the chat window brushes after a forced High Contrast apply. The chat page was not loaded.  
**Evidence:** Apply walks the logical tree and sets brushes on the window, the status text, and the layout panel. The chat document is drawn by WebView2.  
**File:** `src/ActiveWallpaperAppForLivestreams/Services/HighContrastWindow.cs`, `src/ActiveWallpaperAppForLivestreams/LiveChatWindow.xaml`.  
**Why it matters:** the chat window chrome can follow the system colors. The YouTube chat page keeps its own page colors.

### Quiet hours labels are not tied to the time fields

**Severity:** Low  
**Area:** Correctness  
**Kind:** Remaining limit  
**Tested:** Focused check of the quiet hours dialog automation properties.  
**Evidence:** The start field has the accessible name Quiet hours start. `LabeledBy` on that field is empty. The checkbox content is `Pause the wallpaper during these hours`, and its accessible name is empty.  
**File:** `src/ActiveWallpaperAppForLivestreams/QuietHoursDialog.cs`.  
**Why it matters:** keyboard users can still edit the fields. A screen reader uses the field names, and the visible From and to labels are not associated with the fields.

### The tray status row stays disabled

**Severity:** Low  
**Area:** Correctness  
**Kind:** Remaining limit  
**Tested:** `TrayStatus_NamesTheCurrentStatusAndStaysDisabled` and a focused check of the status name. No screen reader was used.  
**Evidence:** The status accessible name matches `Playing: Wolf` and `Paused: Wolf`. The status item stays disabled. Status changes also try to raise an automation notification with the status text.  
**File:** `src/ActiveWallpaperAppForLivestreams/Services/TrayIconService.cs` (`AnnounceTrayStatus`, `ApplyPlaybackStatusText`).  
**Why it matters:** the current status is stored on the disabled row. Whether a screen reader speaks that change was not checked.

### Chat frames stay limited to the two chat paths

**Severity:** Low  
**Area:** Correctness  
**Kind:** Remaining limit  
**Tested:** Source review of the frame rule. Live chat was not opened against a running broadcast.  
**Evidence:** `IsAllowedFrameNavigation` uses the same allow-list as top-level chat navigation: `about:blank`, `/live_chat`, and `/live_chat_replay` on `youtube.com` or `www.youtube.com`.  
**File:** `src/ActiveWallpaperAppForLivestreams/Services/LiveChatPolicy.cs` (`IsAllowedFrameNavigation`, `IsAllowedNavigation`), `src/ActiveWallpaperAppForLivestreams/LiveChatWindow.xaml.cs` (`OnFrameNavigationStarting`).  
**Why it matters:** if YouTube's chat page navigates a child frame to another path, that part of the page stays unloaded. This keeps chat frames on the chat paths.

## Performance

### A change to a different video reloads the chat document

**Severity:** Low  
**Area:** Performance  
**Kind:** Remaining limit  
**Tested:** Source review of `ShowChatAsync`.  
**Evidence:** The same chat video is left loaded, including while that video is still loading. A different video navigates to a new chat URL. A failed lookup now navigates to `about:blank` instead of keeping the previous video.  
**File:** `src/ActiveWallpaperAppForLivestreams/LiveChatWindow.xaml.cs` (`ShowChatAsync`).  
**Why it matters:** each change to another stream loads the chat page again. This stays within the rule that the app does not script the chat document.

### Each tray status change walks the menu descriptions

**Severity:** Low  
**Area:** Performance  
**Kind:** Remaining limit  
**Tested:** Source review of `ApplyMenuAccessibleDescriptions` and the focused tray check, which built the leaf menu.  
**Evidence:** `UpdateStatus`, `UpdateMuteState`, `UpdatePauseState`, menu opening, and construction each walk the menu items and nested drop-down items to copy tooltip text. The catalog menu is part of that walk. The shipped catalog is a small local list.  
**File:** `src/ActiveWallpaperAppForLivestreams/Services/TrayIconService.cs` (`ApplyMenuAccessibleDescriptions`, `DescribeItems`).  
**Why it matters:** a status change does a short walk of the tray menu. The walk keeps descriptions current after mute, pause, and status text change.

### Mixed-scale screens and donation host checks stay as they were

**Severity:** Low  
**Area:** Performance  
**Kind:** Remaining limit  
**Tested:** Source review of the paths left unchanged by this commit. Mixed-scale playback and a donation page were not started.  
**Evidence:** Mixed-scale screens still keep extra players and sync them every second. Holding the last picture still captures a PNG of each visible player. A donation resource or frame host that has no checked address still waits for `EnsureCheckedAddressAsync` before that name is used. Repeated availability records with the same live flag no longer write the file on every record, and Flush writes the pending times later.  
**File:** `src/ActiveWallpaperAppForLivestreams/Services/WallpaperScreenSurfaces.cs`, `src/ActiveWallpaperAppForLivestreams/WallpaperHost.xaml.cs`, `src/ActiveWallpaperAppForLivestreams/DonationPageWindow.xaml.cs`, `src/ActiveWallpaperAppForLivestreams/Services/AvailabilityLog.cs`.  
**Why it matters:** those earlier costs remain. The availability log writes less often while the live flag stays the same.

## Privacy policy

`docs/privacy-policy.txt` states version `v0.4.0.18`. It matches the current behavior in the points checked for this audit: no telemetry, local settings and logs, uninstall keeps settings unless Purge is used, YouTube contact for playback and chat, live chat off until it is opened from the Leaf menu, donation and About pages only when chosen, and Store builds leave donations out.
