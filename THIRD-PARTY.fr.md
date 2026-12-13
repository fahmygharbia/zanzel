<p align="center">
  <a href="THIRD-PARTY.md">English</a> ·
  <a href="THIRD-PARTY.ar.md">العربية</a> ·
  <a href="THIRD-PARTY.es.md">Español</a> ·
  <b>Français</b>
</p>

# Composants tiers dans Zanzel

Le code de Zanzel est sous licence MIT (voir `LICENSE`). L'installateur Windows embarque aussi les
programmes que Zanzel utilise pour télécharger et convertir. Ils sont dans le dossier de l'application,
dans `app\bin`, et Zanzel les lance comme programmes séparés depuis là. Rien n'est installé sur le
système et rien n'est ajouté au PATH.

| Composant | Fichiers | Version dans cette livraison | Licence | Source |
|---|---|---|---|---|
| yt-dlp | `yt-dlp.exe` | 2026.12.12 | Unlicense (domaine public) | https://github.com/yt-dlp/yt-dlp |
| FFmpeg | `ffmpeg.exe`, `ffprobe.exe` et leurs bibliothèques | build BtbN, `master-latest`, `win64-gpl-shared`, téléchargé le 2026-12-13 | **GPL v3** (texte complet dans `licenses/FFMPEG-GPL-LICENSE.txt`) | https://github.com/BtbN/FFmpeg-Builds et https://ffmpeg.org |
| .NET runtime | dans `Zanzel.Api.exe` (build autonome) | 10.0 | MIT | https://github.com/dotnet/runtime |
| SDK Microsoft Edge WebView2 | dans `Zanzel.Api.exe` | 1.0.4370.26 | Licence du SDK WebView2 de Microsoft | https://learn.microsoft.com/microsoft-edge/webview2/ |

## FFmpeg : le build GPL et ce que cela implique ici

Zanzel ne se lie pas à FFmpeg et n'en contient aucun code. Il lance `ffmpeg.exe` et `ffprobe.exe`
comme programmes séparés, non modifiés, depuis leur propre dossier. Le paquet est donc un agrégat de
programmes indépendants, et la licence MIT de Zanzel n'est pas affectée : rien dans le code de Zanzel
ne devient GPL.

Les binaires FFmpeg restent sous GPL v3, et leurs obligations sont remplies par :

- le texte complet de la licence dans `licenses/FFMPEG-GPL-LICENSE.txt` ;
- l'indication du build exact ci-dessus, avec les versions amont dont il vient ;
- **une offre écrite** : le code source correspondant est publié par BtbN FFmpeg-Builds sur
  https://github.com/BtbN/FFmpeg-Builds et par FFmpeg sur https://ffmpeg.org/download.html, et tout
  destinataire qui le demande peut obtenir la source de la révision exacte, sans frais, en écrivant au
  mainteneur indiqué dans `LICENSE`.

C'est le build GPL qui porte libx264, et c'est pourquoi les vidéos compressées sortent en MP4 H.264.
Zanzel détecte les encodeurs réellement présents dans le FFmpeg qu'il trouve : libx264 s'il existe,
sinon VP9 en `.webm`, sinon MPEG-4. Avec le FFmpeg embarqué ici, c'est libx264.

## Le runtime WebView2

Il fait partie de Windows 10 et 11 et n'est pas redistribué ici. Zanzel n'utilise le SDK que pour
héberger sa propre fenêtre.

## Sommes des binaires exacts de cette livraison

```
4ecf269cf8d492df9a1e5c8b52658a2b531bb18cb7739045229707fa3d8c76b6  bin/yt-dlp.exe
b42aa1decdd8727266e2337aa2bba89de64356e2ab8a3571c899732dc6a6ed4f  bin/ffmpeg.exe
bbbd289c4f3b9d870a9360837e09326cf2362a0730213d05acc2680759d339fb  bin/ffprobe.exe
```

`scripts/fetch-tools.sh` télécharge exactement ces composants lors d'une compilation depuis les
sources, donc une reconstruction depuis une copie propre porte le même ensemble.
