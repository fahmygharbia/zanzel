<p align="center">
  <a href="THIRD-PARTY.md">English</a> ·
  <a href="THIRD-PARTY.ar.md">العربية</a> ·
  <b>Español</b> ·
  <a href="THIRD-PARTY.fr.md">Français</a>
</p>

# Componentes de terceros en Zanzel

El código propio de Zanzel tiene licencia MIT (ver `LICENSE`). El instalador de Windows también
incluye los programas que Zanzel usa para descargar y convertir archivos. Están dentro de la carpeta
de la aplicación, en `app\bin`, y Zanzel los arranca como programas separados desde ahí. No se instala
nada en el sistema ni se añade nada al PATH.

| Componente | Archivos | Versión en esta entrega | Licencia | Origen |
|---|---|---|---|---|
| yt-dlp | `yt-dlp.exe` | 2026.12.12 | Unlicense (dominio público) | https://github.com/yt-dlp/yt-dlp |
| FFmpeg | `ffmpeg.exe`, `ffprobe.exe` y sus bibliotecas | BtbN, `master-latest`, `win64-gpl-shared`, descargado el 2026-12-13 | **GPL v3** (texto completo en `licenses/FFMPEG-GPL-LICENSE.txt`) | https://github.com/BtbN/FFmpeg-Builds y https://ffmpeg.org |
| .NET runtime | dentro de `Zanzel.Api.exe` (compilación autocontenida) | 10.0 | MIT | https://github.com/dotnet/runtime |
| SDK de Microsoft Edge WebView2 | dentro de `Zanzel.Api.exe` | 1.0.4370.26 | Licencia del SDK de WebView2 de Microsoft | https://learn.microsoft.com/microsoft-edge/webview2/ |

## FFmpeg: la compilación GPL y qué significa aquí

Zanzel no enlaza con FFmpeg ni contiene código suyo. Arranca `ffmpeg.exe` y `ffprobe.exe` como
programas separados, sin modificar, desde su propia carpeta. El paquete es por tanto una agregación de
programas independientes, y la licencia MIT de Zanzel no cambia: nada del código de Zanzel pasa a GPL.

Los binarios de FFmpeg siguen bajo GPL v3, y sus obligaciones se cumplen así:

- se incluye el texto completo de la licencia en `licenses/FFMPEG-GPL-LICENSE.txt`;
- se declara la compilación exacta de arriba, con las versiones originales de las que viene;
- **oferta por escrito**: el código fuente correspondiente está publicado por BtbN FFmpeg-Builds en
  https://github.com/BtbN/FFmpeg-Builds y por FFmpeg en https://ffmpeg.org/download.html, y cualquier
  receptor que lo pida puede obtener el código de la revisión exacta, sin coste, escribiendo al
  mantenedor indicado en `LICENSE`.

La compilación GPL es la que trae libx264, y por eso los vídeos comprimidos salen en MP4 con H.264.
Zanzel detecta los codificadores que realmente tiene el FFmpeg que encuentra: libx264 si está, si no
VP9 en `.webm`, si no MPEG-4. Con el FFmpeg incluido en este paquete, es libx264.

## El runtime de WebView2

Viene con Windows 10 y 11 y no se redistribuye aquí. Zanzel solo usa el SDK para alojar su ventana.

## Sumas de los binarios exactos de esta entrega

```
4ecf269cf8d492df9a1e5c8b52658a2b531bb18cb7739045229707fa3d8c76b6  bin/yt-dlp.exe
b42aa1decdd8727266e2337aa2bba89de64356e2ab8a3571c899732dc6a6ed4f  bin/ffmpeg.exe
bbbd289c4f3b9d870a9360837e09326cf2362a0730213d05acc2680759d339fb  bin/ffprobe.exe
```

`scripts/fetch-tools.sh` descarga exactamente estos componentes al compilar desde el código, así que
una recompilación desde una copia limpia lleva el mismo conjunto.
