<p align="center">
  <b>English</b> ·
  <a href="PRIVACY.ar.md">العربية</a> ·
  <a href="PRIVACY.es.md">Español</a> ·
  <a href="PRIVACY.fr.md">Français</a>
</p>

# Privacy

Zanzel runs on your computer. It has no account, no sign-in, no telemetry, no analytics
and no crash reporting. Nothing about you, your files or your usage is sent to the author
or to any third party.

## What leaves your computer

Only the requests you ask for:

- When you paste a link, Zanzel fetches that link, and yt-dlp fetches the media behind it,
  from the same public internet address you could open in a browser.
- The browser extension talks to Zanzel on `127.0.0.1` only. It sends the address of the
  page you clicked on, and nothing else. It never contacts a server of ours.

There is no server of ours. The download service listens on `127.0.0.1` (loopback) and
refuses anything that is not a loopback request.

## What is stored on your computer

- Your settings, job history and a log file: `%LOCALAPPDATA%\Zanzel`.
- Downloaded files: the folders you chose, by default `%USERPROFILE%\Downloads\Zanzel`.
- A WebView2 profile for the app window: `%LOCALAPPDATA%\Zanzel\WebView2` (inside the data folder above).

Uninstalling removes the program. Those folders are yours and stay until you delete them.

## Cookies and sites that need a sign-in

Some sites (YouTube in particular) ask for a signed-in browser before they serve a video.
If you choose to point Zanzel at your own browser profile, yt-dlp reads cookies from that
profile on your machine and sends them only to that site, exactly as your browser would.
Zanzel never uploads them anywhere else.

## Children, ads, tracking

There are none. Zanzel shows no ads and contains no tracking code.
