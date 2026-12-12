# Possible roadmap for later consideration

This is a possible later roadmap, not a committed plan. None of these suggestions are implemented by this note.

Sorted by estimated user popularity, highest first.

| Area | Suggestion | Why |
| --- | --- | --- |
| UX/UI | Add a name filter and a Live now filter to Browse catalog. | The Family Friendly list is large, and finding one live camera takes scrolling through categories. |
| Functionality | Add a Recent streams submenu of the last few catalog choices, separate from the old pin list. | People switch among a few cameras often, and the catalog menu is long. Pins were removed on purpose, so this would be history rather than a pin. |
| UX/UI | Add type-ahead search on Family Friendly streams. | Finding a named camera in nested categories is slower than typing part of the name. |
| Functionality | Add Next live stream, which plays the next catalog stream already marked live. | Moving to another camera that is on air currently means opening Live now and choosing a row. |
| Performance | Offer an optional pause, or a lower check rate, while the PC is on battery or Energy Saver. | A full-screen live video uses CPU and GPU the whole time the wallpaper is up. |
| UX/UI | Remember the live chat window size and position. | The window opens near the tray at a fixed size, so a resized or moved window starts over the next time chat is shown. |
| Functionality | Draw each selected screen with that screen's own scale, or letterbox per screen. | One player spans the selected screens, and monitors with different scaling share that one window's scale. |
| Packaging | Have the MSI and Quick Install detect a missing .NET 8 Desktop runtime or WebView2 Runtime and say what to install. | Playback fails at startup when either runtime is missing, and the current message points at the log. |
| UX/UI | Show the recording title on the Dustups Ranch transport bar. | The bar shows pause, seek, and time. The title helps when several recent recordings are listed. |
| Functionality | Add previous and next recording controls on the transport bar, limited to the Dustups Ranch list. | Moving to another saved recording currently means returning to the tray list. |
| Correctness | Keep the last good picture on screen while the next stream is loading, if a frame can be held without saving the video. | A stream change shows the loading message. Holding the previous picture would make the desktop less blank during the switch. |
| Packaging | Offer a self-contained Windows build, or a first-run prompt, for machines without the .NET 8 Desktop runtime. | The portable zip and MSI are framework-dependent. |
| Product | Add an optional brightness schedule that follows the playing site's daytime window, off by default. | The catalog already estimates daytime at the site. A dimmer night picture would match that without changing volume. |
| Performance | Pause catalog availability checks while the session is locked or a fullscreen app is in front, then continue afterward. | Checks can still run while the player is suspended, which keeps network and CPU work going when the wallpaper is not visible. |
| Documentation | Update the README and About text for Hide live chat, donation redirect refusals, and the About page stayed closed message. | Those messages and captions changed in v0.4.0.5, and the README still describes Show live chat as the only caption. |
| Packaging | Sign public MSI and portable builds with a trusted Authenticode certificate. | The MSI is signed with the local sideload certificate, which Windows does not treat as a public publisher. |
| Packaging | Include a short first-run note in the portable zip that names the runtime requirements and where settings stay. | A portable copy has no setup page, so the requirements are only in the repo README. |
| Accessibility | Give tray volume and brightness sliders a keyboard path that is easy to reach, and announce the current percent. | The sliders live inside the tray menu. Keyboard and screen-reader users need the percent and a way to change it without a pointer. |
| Accessibility | Announce tray status changes, and a failed chat load, through a live region or an accessible status name. | A screen reader does not hear the tray status line, or that chat failed to load, unless that text is exposed as a status. |
| Accessibility | Apply High Contrast colors to the chat window, quiet hours dialog, and Version Updates window. | The tray cue and donation rows already follow High Contrast. These windows use their own layout. |
| Accessibility | Let the leaf menu move focus into the chat window after it opens. | Chat opens without activation, which keeps the desktop in front, and also makes the window harder to reach from the keyboard. |
| Accessibility | Set accessible descriptions on tray items from their tooltips, including pause being best-effort. | Tooltips carry the explanation, and a screen reader may not read a tooltip when the item is selected. |
| Accessibility | Associate the Quiet hours From and to labels with the start and end fields, and name the checkbox. | The time fields have accessible names. The visible labels are not tied to those fields. |
| UX/UI | Name automation properties on the Version Updates buttons, and announce the check result. | The result text changes after Check For Updates. A screen reader needs that result announced. |
| UX/UI | Keep the failed-pick cue opening Live now, and add the unavailable stream name to the cue's accessible name. | The cue already names the stream in its text. The accessible name should include that same name. |
| Product | Show the playing site's local time on the desktop only while the unavailable message is already visible. | The site time is already known for the tray tooltip. Showing it on a playing picture would cover the video. |
| Documentation | Note that uninstall keeps settings unless Purge is used, in the portable note and the About window. | Settings, the availability log, and pre-recorded links stay after uninstall. |
| Product | Remember the last chat window only for the current session, and keep chat off at the next launch. | Chat is not saved, which matches opening it only from the leaf menu. Restoring size is enough; restoring the open state would turn chat on at launch. |
| Functionality | Add a real update page for Itch and portable copies only after a published release page exists. | Check For Updates currently says no update page is set, and the feed is left empty so a guessed host is not contacted. |
| Security | Explain, in About or the README, that a donation or About host is opened by name after the public-address check. | The residual lookup is intentional. People who turn on unexpected hosts should know the browser does its own lookup. |
| Documentation | Mention the system WebView2 Runtime in NOTICE as a machine dependency, separate from bundled files. | NOTICE lists the app and Figtree. WebView2 is required and is not shipped inside the package. |
| Store readiness | Build a separate `STORE_BUILD` package with the reserved name Livestream Desktop Wallpaper, Partner Center identity, listing text, screenshots, and an age rating. | Store submission is not done yet. Donations stay compiled out of that package. |
| Store readiness | Publish a privacy policy URL that describes YouTube contact, local settings, and that the app sends no telemetry. | A Store listing needs a public privacy policy URL, and this repo does not have one. The page should be published before a URL is added. |
| Store readiness | Write the `runFullTrust` justification and the Family Friendly content declaration before submission. | A classic WPF package needs that capability declared, and the listing should say the catalog is Family Friendly. |
