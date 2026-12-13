# Chrome Web Store submission — ready to paste

Everything here is prepared. Nothing has been paid for and nothing has been submitted.

The package to upload: **`dist/store/zanzel-extension-1.0.0.zip`** (19,554 bytes, 19 files,
`manifest.json` at the root). It is the `extension/` folder exactly as the app installs it,
with the `scripting` permission removed because the extension never used it.

Screenshot for the listing: **`dist/store/store-screenshot-1-1280x800.png`** (1280×800).

## Listing fields

**Name** (45 characters max): `Zanzel — download any link`

**Summary / short description** (132 characters max):
`Send the video on the page you are watching to Zanzel, the downloader running on your own computer. No account, no tracking.`

**Category:** Productivity
**Language:** English
**Homepage:** https://github.com/fahmygharbia/zanzel
**Support:** https://github.com/fahmygharbia/zanzel/issues

**Detailed description:**

```
Zanzel is a downloader for Windows that runs entirely on your own computer. This extension is
its button in the browser: when a page has a video, a Download button appears, and pressing it
hands the link to Zanzel, which downloads the file and files it into a folder for its type.

Zanzel itself is a free, open-source program (MIT) that you install on Windows. The extension
does nothing on its own: it only talks to the Zanzel program on 127.0.0.1, on your machine.

What the extension does
• Shows a Download button on pages that contain a video, audio or a link Zanzel can fetch.
• Sends the page address and the media address to the local Zanzel program.
• Opens Zanzel's window so you can choose a quality, a segment or subtitles.

What it never does
• No account, no sign-in, no telemetry, no analytics, no ads.
• It never sends anything to a server of ours, because there is no server of ours.
• It does not read page content beyond what it needs to find a downloadable media address.

The full program and its source: https://github.com/fahmygharbia/zanzel
```

## Permission justifications (the form asks per permission)

| Permission | What it is for |
|---|---|
| `storage` | Remembers the port Zanzel listens on (default 8731) so the popup and the button can reach it. |
| `activeTab` | Lets the popup act on the tab you are looking at when you press the button. |
| `host_permissions: http://127.0.0.1/*, http://localhost/*` | The extension's only network destination is the Zanzel program on your own machine. |
| `content_scripts: http://*/*, https://*/*` | The Download button has to appear on whatever page you are watching, so the script runs on all sites. It reads only media and meta tags on the page it is on. |

**Single purpose statement:** `Send the media address of the page you are watching to the Zanzel downloader running on the same computer.`

**Remote code:** none. The extension loads no remote scripts and evaluates no remote code.

**Data usage declaration:** the extension collects nothing. It does not sell or transfer data,
does not use it for purposes unrelated to its single purpose, and does not use it to determine
creditworthiness. Nothing leaves the machine.

## What only he can do

1. **Pay the one-time developer registration fee** with his own Google account at
   https://chrome.google.com/webstore/devconsole — that account becomes the publisher.
2. **Verify his identity** with Google if it asks (it usually does for a new publisher).
3. **Create the item** in the developer console and upload `zanzel-extension-1.0.0.zip`.
4. **Paste the listing text above**, add the 1280×800 screenshot, and fill the privacy
   questionnaire with the answers in this file.
5. **Submit for review.** Reviews for a small extension like this usually take a few days.
6. **Send me the item ID** once it is published (it looks like `abcdefghijklmnop...`).
   With the item ID in hand I will add the registry registration to the installer so the
   extension appears by itself on Windows, which is the behaviour IDM has: Chrome only allows
   that when the `update_URL` points at the Chrome Web Store, which is exactly what a listing
   provides (https://developer.chrome.com/docs/extensions/how-to/distribute/install-extensions).

Until then the app ships the guided manual install, and the extension works the moment it is
loaded by hand.
