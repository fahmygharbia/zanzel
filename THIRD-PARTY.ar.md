<p align="center">
  <a href="THIRD-PARTY.md">English</a> ·
  <b>العربية</b> ·
  <a href="THIRD-PARTY.es.md">Español</a> ·
  <a href="THIRD-PARTY.fr.md">Français</a>
</p>

# مكوّنات خارجية داخل زانزل

كود زانزل نفسه تحت رخصة MIT (انظر `LICENSE`). المثبّت على ويندوز يحمل أيضًا البرامج التي يستخدمها
زانزل للتنزيل والتحويل. وهي داخل مجلد التطبيق، في `app\bin`، ويشغّلها زانزل كبرامج منفصلة من هناك.
لا شيء يُثبَّت على النظام ولا شيء يُضاف إلى PATH.

| المكوّن | الملفات | الإصدار في هذا الإصدار | الرخصة | المصدر |
|---|---|---|---|---|
| yt-dlp | `yt-dlp.exe` | 2026.12.12 | Unlicense (ملكية عامة) | https://github.com/yt-dlp/yt-dlp |
| FFmpeg | `ffmpeg.exe`, `ffprobe.exe` ومكتباتها | بناء BtbN، `master-latest`، `win64-gpl-shared`، بتاريخ 2026-12-13 | **GPL v3** (النص الكامل في `licenses/FFMPEG-GPL-LICENSE.txt`) | https://github.com/BtbN/FFmpeg-Builds و https://ffmpeg.org |
| .NET runtime | داخل `Zanzel.Api.exe` (بناء مكتفٍ بذاته) | 10.0 | MIT | https://github.com/dotnet/runtime |
| Microsoft Edge WebView2 SDK | داخل `Zanzel.Api.exe` | 1.0.4370.26 | رخصة WebView2 SDK من مايكروسوفت | https://learn.microsoft.com/microsoft-edge/webview2/ |

## FFmpeg: بناء GPL وماذا يعني هنا

زانزل لا يرتبط بـ FFmpeg ولا يحتوي أي كود منه. هو يشغّل `ffmpeg.exe` و`ffprobe.exe` كبرامج منفصلة،
دون تعديل، من مجلدها. الحزمة إذن تجميع لبرامج مستقلة، ورخصة MIT الخاصة بزانزل لا تتأثر: لا شيء في
كود زانزل يصبح GPL.

ملفات FFmpeg نفسها تبقى تحت GPL v3، وتُوفَّى التزاماتها بـ:

- شحن نص الرخصة الكامل في `licenses/FFMPEG-GPL-LICENSE.txt`؛
- ذكر البناء بالتحديد أعلاه مع الإصدارات الأصلية التي جاء منها؛
- **عرض مكتوب**: الكود المصدري المقابل لهذه الملفات منشور من BtbN FFmpeg-Builds على
  https://github.com/BtbN/FFmpeg-Builds ومن FFmpeg على https://ffmpeg.org/download.html، وأي مستلم
  يطلب مصدر النسخة نفسها يحصل عليه بلا مقابل بمراسلة المشرف المذكور في `LICENSE`.

بناء GPL هو الذي يحمل libx264، ولهذا تخرج الفيديوهات المضغوطة MP4 بترميز H.264. زانزل يكتشف
المرمّزات المتاحة في FFmpeg الذي أمامه: libx264 إن وُجد، وإلا VP9 إلى `.webm`، وإلا MPEG-4. مع
FFmpeg المشحون في هذه الحزمة يكون libx264.

## WebView2 runtime

يأتي مع ويندوز 10 و11 ولا يُعاد توزيعه هنا. زانزل يستخدم SDK فقط لاستضافة نافذته.

## بصمات الملفات نفسها في هذا الإصدار

```
4ecf269cf8d492df9a1e5c8b52658a2b531bb18cb7739045229707fa3d8c76b6  bin/yt-dlp.exe
b42aa1decdd8727266e2337aa2bba89de64356e2ab8a3571c899732dc6a6ed4f  bin/ffmpeg.exe
bbbd289c4f3b9d870a9360837e09326cf2362a0730213d05acc2680759d339fb  bin/ffprobe.exe
```

`scripts/fetch-tools.sh` ينزّل هذه المكوّنات نفسها عند البناء من المصدر، فالبناء من نسخة نظيفة يحمل
نفس المجموعة.
