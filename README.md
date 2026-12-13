# Zanzel

Zanzel برنامج تنزيل محلي: انسخ أي رابط عام — فيديو، صوت، صورة، مستند، ملف مضغوط، برنامج —
والبرنامج ينزّله ويرتّبه في مجلد نوعه. يعمل على جهازك بالكامل: الخدمة تستمع على `127.0.0.1`
فقط، ولا يُرسل شيء إلى أي سيرفر.

وإن كان الرابط فيديو أو قائمة تشغيل، تحصل على المزيد: أي جودة متاحة، مقطع محدد بالدقيقة
والثانية، صوت فقط، عناصر مختارة من قائمة تشغيل، ضغط بعد التنزيل، وإيقاف واستكمال.

![الواجهة](docs/screenshot-ar.png)

---

## التثبيت على Windows (ملف واحد)

1. نزّل **`Zanzel-Setup-1.0.0-x64.msi`** واضغط عليه مرتين، ثم اتبع الخطوات العادية.
2. أول مرة قد يظهر تحذير Windows: «Windows protected your PC». اضغط **More info** ثم
   **Run anyway**. السبب أن الملف غير موقّع بشهادة رقمية، وليس عيبًا في البرنامج.
3. بعد التثبيت: اختصار **Zanzel** على سطح المكتب وفي قائمة ابدأ، وسطر في
   «إضافة أو إزالة البرامج» لإلغاء التثبيت.

بعد كده مفيش أي إعداد: اضغط الأيقونة، تفتح نافذة البرنامج نفسها (مش تاب في المتصفح)،
وتنزّل. لو حابب تقفله، فيه أيقونة في شريط المهام (tray) فيها **Exit**.

خيار «اضغط بعد التنزيل» يطلّع فيديو **MP4 بترميز H.264** (نفس الصيغة اللي بيتوقعها أي
مشغّل على ويندوز)، وصوت MP3 أو AAC حسب نوع الملف.

**الإضافة (اختياري):** افتح `chrome://extensions` أو `edge://extensions`، شغّل
**Developer mode**، اضغط **Load unpacked**، واختر `C:\Program Files\Zanzel\extension`.

### إلغاء التثبيت

من **Settings → Apps → Installed apps** (أو «إضافة أو إزالة البرامج») اختر **Zanzel** ثم
**Uninstall**. يمشي على البرنامج نفسه: يمسح الملفات والاختصارات وسطر البرنامج من القائمة،
ويسيب مجلد تنزيلاتك كما هو.

### لا حاجة لتنزيل أي شيء آخر

`ffmpeg` و `ffprobe` و `yt-dlp` **داخل البرنامج نفسه** في مجلد `bin`، والبرنامج يبحث
فيهم هناك أولًا قبل أي مكان في الجهاز. مش محتاج winget ولا Python ولا أي تثبيت إضافي.

---

## المتطلبات

| ما تحتاجه | متى |
|---|---|
| **لا شيء** | لتشغيل ملف التثبيت: البرنامج فيه .NET و ffmpeg و yt-dlp بداخله. |
| **.NET 10 SDK** | فقط إذا أردت البناء من المصدر. |
| **نفس الأدوات للتطوير** | إذا بنيت من المصدر: `scripts/fetch-tools.sh` ينزّل ffmpeg و yt-dlp في مكانهم. |

---

## الحجم

| النسخة | الحجم | ما تحتاجه |
|---|---|---|
| `Zanzel-1.0.0-x64.msi` | **156.8 ميجابايت** (164,426,752 بايت) | لا شيء: ملف واحد بضغطة |
| `Zanzel-win-x64.zip` | **151.2 ميجابايت** (158,583,810 بايت) | لا شيء، نسخة محمولة للمتقدّمين |

الحجم كله تقريبًا من ffmpeg (مكتبة `avcodec` وحدها 123 ميجابايت) ومن .NET داخليًا.
النسخة القديمة 9 ميجابايت لم تكن تحمل ffmpeg ولا yt-dlp، وكانت تطلب من المستخدم
تثبيتهما بنفسه؛ النسخة الحالية لا تطلب منه شيئًا.

---

## البناء من المصدر

```bash
git clone <repo-url> zanzel
cd zanzel
dotnet build
dotnet run --project src/Zanzel.Api      # الخدمة + الواجهة على http://127.0.0.1:8731
```

لبناء نسخة Windows جاهزة للتوزيع (من أي نظام):

```bash
dotnet publish src/Zanzel.Api -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -o dist/api
dotnet publish src/Zanzel.Tray -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -o dist
```

`scripts/package.sh` يعمل كل شيء: الأيقونات، نشر Windows، الحزمة المحمولة، وملف MSI.

### بناء ملف التثبيت (MSI)

```bash
python3 scripts/make-installer.py          # يولّد installer/Zanzel.wxs من محتوى الحزمة
wixl -a x64 -o release/Zanzel-1.0.0-x64.msi installer/Zanzel.wxs
```

`wixl` من حزمة `msitools` (`apt install wixl`). الملف مكتوب بصيغة WiX v3 فيعمل أيضًا
على Windows مع WiX 3.14. ملاحظة: WiX 4 وما بعده لا يستطيع بناء MSI على Linux لأنه
يستدعي `msi.dll` من Windows، ولذلك استُخدم `wixl`.

### بنية المشروع

```
src/Zanzel.Core/     المنطق: yt-dlp، ffmpeg، الطابور، البودكاست، اللغات، أسماء الملفات
src/Zanzel.Api/      خدمة ASP.NET Core على 127.0.0.1 + الواجهة المحلية (wwwroot)
src/Zanzel.Tray/     أيقونة شريط المهام على Windows (تُشغّل الخدمة وتفتح الواجهة)
extension/           إضافة Chrome و Edge (Manifest V3)
tests/Zanzel.Tests/  اختبارات الوحدة (62 اختبارًا)
scripts/             الاختبار الحي، أيقونات، سكربتات البناء والتشغيل
```

### واجهة الـ API

| الطلب | الوظيفة |
|---|---|
| `GET /api/health` | حالة الخدمة والأدوات |
| `POST /api/inspect` | فحص رابط: العنوان، المدة، الجودات، عناصر القائمة |
| `POST /api/jobs` | إنشاء تنزيل (واحد أو عدة عناصر) |
| `GET /api/jobs` | قائمة التنزيلات وتقدمها |
| `POST /api/jobs/{id}/cancel` | إلغاء |
| `POST /api/jobs/{id}/retry` | إعادة محاولة |
| `GET/PUT /api/settings` | الإعدادات |
| `POST /api/open-folder` | فتح مجلد التنزيل |

الواجهة والإضافة تستخدمان نفس هذه الـ API، فالنسخة الويب مستقبلًا لا تحتاج إعادة كتابة.

---

## الاختبارات

```bash
dotnet test                                   # 62 اختبار وحدة
python3 scripts/e2e-test.py                   # اختبار حي (الخدمة يجب أن تكون شغالة)
```

انظر [TESTED.md](TESTED.md) لقائمة ما اختُبر فعليًا وما لم يُختبر.

---

## اللغات

كل النصوص في `src/Zanzel.Core/Localization/i18n/*.json` (ملف لكل لغة)، ونصوص الإضافة في
`extension/_locales/*/messages.json`.

**لإضافة لغة:** انسخ `en.json` إلى `xx.json`، ترجم القيم، أعد البناء. أو ضع الملف في مجلد
`i18n` بجوار `Zanzel.exe` ليعمل بدون إعادة بناء. لا حاجة لتغيير أي كود.

---

## رفع المشروع إلى GitHub بحسابك (بدون أن يرفع أحد غيرك)

المشروع هنا جاهز مع تاريخ commits حقيقي. الخطوات على جهازك:

### ١. أنشئ المستودع

من [github.com/new](https://github.com/new): اسم `zanzel`، واختر **Private** أو **Public**،
ولا تُضف README (المشروع عنده واحد).

### ٢. اربط المستودع وارفع

```bash
cd path/to/zanzel
git remote add origin git@github.com:<USERNAME>/zanzel.git
git branch -M main
git push -u origin main
```

### ٣. اجعل الـ commits موقعة

**بمفتاح SSH (الأسهل على Windows، Git 2.34+):**

```bash
ssh-keygen -t ed25519 -C "your@email.com"        # لو ليس عندك مفتاح
git config --global gpg.format ssh
git config --global user.signingkey ~/.ssh/id_ed25519.pub
git config --global commit.gpgsign true
```

ثم في GitHub: **Settings ← SSH and GPG keys ← New SSH key**، والصق محتوى
`~/.ssh/id_ed25519.pub` واختر **Key type: Signing Key** (وليس Authentication Key).

**أو بمفتاح GPG:**

```bash
gpg --full-generate-key                            # اختر RSA 4096
gpg --list-secret-keys --keyid-format=long         # خذ المعرّف بعد sec
git config --global user.signingkey <KEY_ID>
git config --global commit.gpgsign true
gpg --armor --export <KEY_ID>                      # الصقه في GitHub كـ GPG key
```

**توقيع الـ commits الموجودة قبل التفعيل:**

```bash
git rebase --exec 'git commit --amend --no-edit -S' -i --root
git push --force-with-lease
```

**للتأكد:** كل commit في GitHub تظهر بجانبه شارة **Verified**.

---

## الخصوصية

- الخدمة تستمع على `127.0.0.1` فقط، وترفض أي طلب ليس من الجهاز نفسه.
- لا حسابات، لا تتبّع، لا سيرفر وسيط. الأدوات (yt-dlp و ffmpeg) تتصل بالمواقع التي تطلبها فقط.
- بياناتك: `%LOCALAPPDATA%\Zanzel` (السجل والإعدادات)، والملفات في مجلد التنزيل.

## الترخيص

المشروع نفسه بترخيص **MIT** (`LICENSE`).

- المكوّنات التي تأتي مع الحزمة (yt-dlp، FFmpeg، .NET، WebView2) وتراخيصها وأماكن سورسها:
  [`THIRD-PARTY.md`](THIRD-PARTY.md).
- الخصوصية: [`PRIVACY.md`](PRIVACY.md) — لا تيليمتري، ولا حساب، ولا سيرفر لنا.
- ما تم اختباره فعلًا وما لم يُختبر بعد: [`TESTED.md`](TESTED.md).

## الترخيص

MIT — استخدمه وعدّله كما تريد.
