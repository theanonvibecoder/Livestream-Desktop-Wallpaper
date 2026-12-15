# Upload Livestream Desktop Wallpaper to GitHub with Git

This is the command-line path for publishing the current release. Git pushes the source. Git does not create a GitHub Release or attach installer files. Use GitHub CLI (`gh`) for that when it is installed. If `gh` is missing from PATH, install GitHub CLI first, or create the release on the GitHub website after the push.

The local repository is `C:\Users\cfcon\CursorWork\ActiveWallpaperAppForLivestreams`.

The GitHub remote already exists:

`https://github.com/theanonvibecoder/Livestream-Desktop-Wallpaper.git`

The repository page is `https://github.com/theanonvibecoder/Livestream-Desktop-Wallpaper`.

The current version in `VERSION` is `v0.4.0.25`. Tag `v0.4.0.24` already exists on GitHub. This upload creates `v0.4.0.25`. Confirm `git status` before you push: if `main` is ahead of `origin/main`, push the source first so the release can target it.

There are no local Git tags for `v0.4.0.25` and no release notes file in the repository. The release title and notes below are a starting point. Edit them if you want different wording.

These instructions were not run. Nothing was pushed for this copy of the steps, and no `v0.4.0.25` GitHub Release was created from them.

## Files to attach

The files prepared for this upload are in:

`C:\Users\cfcon\CursorWork\ActiveWallpaperAppForLivestreams\To_Upload`

Attach these:

- `ActiveWallpaperAppForLivestreams-v0.4.0.25-win-x64.msi` — the 64-bit Windows installer.
- `privacy-policy.txt` — the privacy policy for `v0.4.0.25`.
- `SHA3SUMS.txt` — SHA3-256 hashes for the MSI, the Itch description, and the privacy policy.
- `itch-page-description.html` — the current description text. Attach it when the GitHub release should carry the same description.

Leave these instruction files off the release:

- `github-desktop-upload.md`
- `github-cli-upload.md`

Optional packages are under `artifacts`, and they are not in `To_Upload`:

- `artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-win-x64-self-contained.zip` — the self-contained zip. Attach it if the release should include that package. If you attach it, add its SHA3-256 line to `SHA3SUMS.txt` before you upload the hash file, or the hash list will not cover it.
- `artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-sideload.msix` — the local sideload package. It is signed with the local sideload certificate, which is not a publicly trusted publisher certificate. Attach it only if you intend to publish that sideload package.

`artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-win-x64-portable.zip` is not in `artifacts` or in `To_Upload` right now. Do not look for it in this upload set.

Do not upload `packaging\certs\ActiveWallpaper-Sideload.pfx`, and do not upload the `artifacts` folder itself.

`To_Upload` is not tracked by the local repository. Leave those files out of any commit.

## Push the source with Git

Open PowerShell and run:

```powershell
cd C:\Users\cfcon\CursorWork\ActiveWallpaperAppForLivestreams
git status
git branch -vv
git remote -v
git fetch origin
git push origin main
```

`git remote -v` should show `origin` as `https://github.com/theanonvibecoder/Livestream-Desktop-Wallpaper.git`.

If `git status` shows `main` ahead of `origin/main`, push so GitHub has the `v0.4.0.25` commit. If it already says up to date with `origin/main`, skip the push and continue to the release. If `To_Upload` appears as untracked, leave it untracked.

If Git asks for GitHub credentials, sign in as an account that can push to `theanonvibecoder/Livestream-Desktop-Wallpaper`. That sign-in is yours to complete.

If the push is rejected because the remote has commits this computer does not have, stop and review that difference. Do not force-push.

After the push (or when already up to date), confirm the remote commit:

```powershell
git log -1 --oneline origin/main
git status
```

`origin/main` should name `Prefer a landscape Dustups live and bump to v0.4.0.25.`

## Create the release with GitHub CLI

Install GitHub CLI first if `gh` is not available. On Windows with winget:

```powershell
winget install --id GitHub.cli
```

Then sign in:

```powershell
gh auth login
```

That sign-in is yours to complete. If `gh` is installed but not found in this PowerShell window, open a new window or call `"C:\Program Files\GitHub CLI\gh.exe"`.

Create the release and attach the prepared files:

```powershell
cd C:\Users\cfcon\CursorWork\ActiveWallpaperAppForLivestreams
gh release create v0.4.0.25 `
  --repo theanonvibecoder/Livestream-Desktop-Wallpaper `
  --target main `
  --title "Livestream Desktop Wallpaper v0.4.0.25" `
  --notes "Livestream Desktop Wallpaper v0.4.0.25 plays a Family Friendly YouTube livestream behind the desktop icons.`n`nThis release includes the Windows installer, the privacy policy, and the SHA3-256 checksums.`n`nThe installer needs the .NET 8 Desktop Runtime and the Microsoft Edge WebView2 Runtime. Setup does not download those runtimes.`n`nThe default Dustups Ranch stream is a landscape live. When a Dustups live is portrait, the app prefers another landscape Dustups live." `
  ".\To_Upload\ActiveWallpaperAppForLivestreams-v0.4.0.25-win-x64.msi" `
  ".\To_Upload\privacy-policy.txt" `
  ".\To_Upload\SHA3SUMS.txt" `
  ".\To_Upload\itch-page-description.html"
```

Add the self-contained zip to that command only if you decided to publish it, and update `SHA3SUMS.txt` first if you attach it:

```powershell
".\artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-win-x64-self-contained.zip"
```

Add the sideload package only if you decided to publish it:

```powershell
".\artifacts\ActiveWallpaperAppForLivestreams-v0.4.0.25-sideload.msix"
```

To review a draft before it is public, add `--draft` and publish it later from the release page.

Then check the release:

```powershell
gh release view v0.4.0.25 --repo theanonvibecoder/Livestream-Desktop-Wallpaper
```

Confirm the tag is `v0.4.0.25` and the attached files are the ones you chose.

## Create the release on the website if GitHub CLI is not installed

1. Open `https://github.com/theanonvibecoder/Livestream-Desktop-Wallpaper`.
2. Open **Releases**, then **Draft a new release** or **Create a new release**.
3. Create the tag `v0.4.0.25` and target `main`.
4. Use the title `Livestream Desktop Wallpaper v0.4.0.25`, or a title you prefer.
5. Use the same description as the GitHub CLI notes, and edit it if you want different wording.
6. Attach the files from `To_Upload` listed above.
7. Choose **Publish release**, or **Save draft** if you want to review it first.
8. Open the published release and confirm the attached files.
