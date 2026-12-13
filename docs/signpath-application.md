# SignPath Foundation application - drafted answers

Everything below is written and ready to paste. Fields marked **HE FILLS** are his alone:
they are about his identity and his accounts, and I have deliberately left them blank.

## 1. Project

**Name:** Zanzel

**One line:** A Windows downloader for any public link, with a local-only service, a
browser extension and a window of its own.

**Description (about 600 characters, fits most forms):**
Zanzel is an open-source downloader for Windows. Paste any public link - video, audio,
image, document, archive or installer - and Zanzel downloads it and files it into a folder
for its type. It handles playlists, a chosen quality, a chosen segment of a video, audio
only, subtitle languages, pause and resume across restarts, retry, scheduling and
compression. It runs entirely on the machine: a local service on 127.0.0.1, a window built
with WebView2, and a Chrome/Edge extension. ffmpeg and yt-dlp ship inside the app, so the
user installs one MSI and nothing else. Four languages: Arabic, English, Spanish, French.

**Repository URL:** **HE FILLS** - the plan is `https://github.com/<his-username>/zanzel`,
public, containing exactly what is in `Zanzel-source.zip` plus the git history.

**License:** MIT (`LICENSE`) for Zanzel's own code. No dual licensing, no commercial
edition, no closed component. Third-party components and their licenses are listed in
`THIRD-PARTY.md`: yt-dlp (Unlicense), an FFmpeg **GPL v3** build, the .NET runtime (MIT) and
the WebView2 SDK (BSD-style). No proprietary component is shipped.

**About the GPL component:** Zanzel does not link against FFmpeg and contains none of its
code; it starts `ffmpeg.exe` and `ffprobe.exe` as separate programs from their own folder,
so the package is an aggregate of independent programs and Zanzel's MIT license is
unaffected. FFmpeg's own obligations are met: the complete GPL v3 text ships in
`licenses/FFMPEG-GPL-LICENSE.txt`, the exact build is named in `THIRD-PARTY.md`, and the
corresponding source is published by BtbN FFmpeg-Builds and by ffmpeg.org, with a written
offer to supply the source of the exact revision on request. The GPL build is the one that
carries libx264, which is what makes MP4/H.264 compression possible.

**Download page:** **HE FILLS** once the repo is public - GitHub Releases on that repo is
enough. The release must carry the exact MSI that was signed, with its SHA-256 next to it,
so the "released in the form that is signed" condition is visibly met.

## 2. Maintainers and signing roles

**Maintainer:** Fahmy Gharbia, sole maintainer and copyright holder.

| Role | Who | Notes |
|---|---|---|
| SignPath Administrator | Fahmy Gharbia | Only person with access to the SignPath project |
| Signing Approver | Fahmy Gharbia | Approves each signing request |
| Signing Submitter | GitHub Actions (automated) | The release workflow submits the built MSI; nothing else can |

One person holds all roles today because the project has one maintainer. MFA is required on
both accounts (GitHub and SignPath) and is part of his checklist below.

## 3. How the build is produced

Two commands, no manual steps, no files edited by hand:

```bash
scripts/fetch-tools.sh     # downloads yt-dlp and the FFmpeg LGPL build into src/Zanzel.Api/tools-win
scripts/package.sh         # icons -> dotnet publish (win-x64, self-contained, single file) ->
                           # portable zip -> installer/Zanzel.wxs -> MSI
```

- `dotnet publish src/Zanzel.Api -c Release -f net10.0-windows -r win-x64 --self-contained
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true` produces
  `Zanzel.Api.exe`: GUI subsystem, no console, self-contained. The FFmpeg and yt-dlp
  binaries come from `scripts/fetch-tools.sh`, so the build carries exactly the components
  named in `THIRD-PARTY.md`.
- `scripts/make-installer.py` writes the WiX source from the published folder;
  `wixl` (msitools) turns it into `Zanzel-1.0.0-x64.msi`.
- Tests: `dotnet test` (117 tests). `TESTED.md` records what was checked and what still
  needs a Windows machine.

**Where signing wires in:** one step at the end of the release workflow, after the MSI is
built and before the artifact is uploaded:

```yaml
- uses: signpath/github-action-submit-signing-request@v1
  with:
    api-token: ${{ secrets.SIGNPATH_API_TOKEN }}
    organization-id: ${{ vars.SIGNPATH_ORG_ID }}
    project-slug: zanzel
    signing-policy-slug: release-signing
    artifact-configuration-slug: msi
    github-artifact-id: ${{ steps.upload.outputs.artifact-id }}
    wait-for-completion: true
    output-artifact-directory: signed
```

The signing policy requires approval from the Signing Approver, which is the same single
maintainer. Nothing is signed that did not come out of this workflow from the public repo.

## 4. The conditions they publish, and where each one is met

| Condition | How it is met |
|---|---|
| OSI-approved license | MIT for the project; every bundled component OSI-approved, listed in `THIRD-PARTY.md` |
| GPL component handled correctly | FFmpeg GPL v3 ships as a separate program, unmodified, with its license text, its exact build named, its source published, and a written offer to supply it |
| No commercial dual licensing | One license, MIT, for everyone |
| No proprietary component | Nothing closed ships; the WebView2 runtime is part of Windows and is not redistributed |
| Actively maintained | Committed today, released today, one maintainer who uses it |
| Released in the form to be signed | The MSI published on the repo's Releases page is the signed one, with its SHA-256 |
| MFA on SignPath and the code repository | Required for the GitHub account and the SignPath account; see his checklist |
| Named code-signing roles | Administrator, Approver, Submitter named above |
| Uninstall exists | The MSI registers in Add or Remove Programs and uninstalls cleanly (shortcuts, files, registry value) |
| No system changes without warning | The installer writes only Program Files\Zanzel, a Desktop shortcut, a Start menu shortcut, and one registry value under HKCU\Software\Zanzel |
| No data collection | `PRIVACY.md`: no telemetry, no accounts, no server of ours; only the requests the user asks for |

## 5. What he must do, and nothing else can do it

1. Create the public GitHub repository and push this source with its history (the archive
   `Zanzel-source.zip` holds the files; the git history is in the folder I can hand over).
2. Turn on two-factor authentication on that GitHub account, and keep recovery codes safe.
3. Publish a Release with the MSI and its SHA-256, so the download page exists.
4. Create the SignPath account, enable MFA there, and apply to the Foundation with the text
   above; accept the project and policy slugs they assign (the workflow above uses
   `zanzel` and `release-signing`).
5. Add `SIGNPATH_API_TOKEN` and `SIGNPATH_ORG_ID` as repository secrets/variables, and add
   the workflow file to the repo.
6. After the first signed build, replace the MSI on the Release page with the signed one and
   update the SHA-256 there.
7. Confirm on his own machine that the unsigned build installs and runs, before any of the
   above - signing a build that does not run would waste the application.
