# Upload Livestream Desktop Wallpaper to GitHub with GitHub Desktop

This is the step-by-step path for publishing the current release with GitHub Desktop. GitHub Desktop pushes the source. It does not create a GitHub Release or attach installer files, so the release itself is finished on the GitHub website.

The local repository is `C:\Users\cfcon\CursorWork\ActiveWallpaperAppForLivestreams`.

The GitHub remote already exists:

`https://github.com/theanonvibecoder/Livestream-Desktop-Wallpaper.git`

The repository page is `https://github.com/theanonvibecoder/Livestream-Desktop-Wallpaper`.

The current version in `VERSION` is `v0.4.0.25`. Tag `v0.4.0.24` already exists on GitHub. This upload creates `v0.4.0.25`. Confirm the branch state in GitHub Desktop before you push: if `main` has local commits that are not on origin, push the source first so the release can target it.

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

`To_Upload` is not tracked by the local repository. Leave those files out of any commit. GitHub Desktop may list the untracked folder under Changes. Do not commit it.

## Push the source with GitHub Desktop

1. Open GitHub Desktop.
2. If it asks you to sign in, sign in to the GitHub account that can push to `theanonvibecoder/Livestream-Desktop-Wallpaper`. This is the account step you have to complete yourself.
3. If this repository is not already in the list, choose **File**, then **Add local repository**, and choose `C:\Users\cfcon\CursorWork\ActiveWallpaperAppForLivestreams`. If GitHub Desktop says the folder is already a repository, add that local folder.
4. Open the **Current repository** menu and select this repository. Confirm the local path is `C:\Users\cfcon\CursorWork\ActiveWallpaperAppForLivestreams`.
5. Open the **Current branch** menu and select `main`.
6. Look at **Changes**. The working tree should have no source changes to commit. If `To_Upload` appears, leave it unchecked and do not commit it.
7. Choose **Fetch origin** if that button is shown, so GitHub Desktop has the latest remote state.
8. If GitHub Desktop offers **Push origin**, choose it so GitHub has the `v0.4.0.25` commit. If the branch is already up to date with origin, skip the push and continue to the release.
9. If GitHub Desktop asks you to confirm the push, or asks for GitHub credentials, complete that prompt.
10. If the push is rejected because the remote has commits this computer does not have, stop and review that difference before pushing again. Do not force-push.
11. Choose **Repository**, then **View on GitHub**, or open `https://github.com/theanonvibecoder/Livestream-Desktop-Wallpaper` in the browser. Confirm the latest commit on `main` is `Prefer a landscape Dustups live and bump to v0.4.0.25.`

## Create the release on GitHub

GitHub Desktop has no release screen. Do this in the browser after the push succeeds (or when origin already has the `v0.4.0.25` commit).

1. On the repository page, open **Releases**. If the repository has no releases yet, use the link to create a new release.
2. Choose **Draft a new release**, or **Create a new release**.
3. In **Choose a tag**, type `v0.4.0.25` and create that new tag.
4. Set the target to `main`, which includes the `v0.4.0.25` commit.
5. Set the release title to `Livestream Desktop Wallpaper v0.4.0.25`. Change this if you want a different title.
6. Paste this description, then edit it if you want different notes:

```
Livestream Desktop Wallpaper v0.4.0.25 plays a Family Friendly YouTube livestream behind the desktop icons.

This release includes the Windows installer, the privacy policy, and the SHA3-256 checksums.

The installer needs the .NET 8 Desktop Runtime and the Microsoft Edge WebView2 Runtime. Setup does not download those runtimes.

The default Dustups Ranch stream is a landscape live. When a Dustups live is portrait, the app prefers another landscape Dustups live.
```

7. Under the release assets, attach the files listed above from `To_Upload`. Attach the self-contained zip or the sideload MSIX only if you decided to publish those packages.
8. Leave **Set as a pre-release** unchecked unless this upload should be marked as a pre-release. That choice is yours.
9. Choose **Publish release**. To review the draft first, choose **Save draft** and publish it later.
10. Open the published release and confirm the tag is `v0.4.0.25`, the attached files are the ones you chose, and each download starts.

## If the repository is missing from GitHub Desktop

Add the local folder again with **File**, then **Add local repository**. The remote is already set to `https://github.com/theanonvibecoder/Livestream-Desktop-Wallpaper.git`. Do not create a second GitHub repository for this upload.
