# نزّل · Nazzel

برنامج تنزيل محلي يشبه Internet Download Manager: زر يظهر على أي صفحة فيها فيديو أو صوت،
وبرنامج على جهازك ينزّل الفيديو أو الصوت، قائمة تشغيل كاملة أو عناصر مختارة منها، مقطعًا
محددًا من الفيديو أو الصوت، بأي جودة متاحة، مع ضغط الملف بعد التنزيل.

يعمل بالكامل على جهازك: الخدمة تستمع على `127.0.0.1` فقط، ولا يُرسل شيء إلى أي سيرفر.

![الواجهة](docs/screenshot-ar.png)

---

## المتطلبات

| ما تحتاجه | متى |
|---|---|
| **لا شيء** | إذا نزّلت الحزمة الجاهزة (Windows x64) وفككت الضغط: البرنامج يحتوي على .NET بداخله. |
| **.NET 10 SDK** | فقط إذا أردت البناء من المصدر. |
| **ffmpeg** و **yt-dlp** | دائمًا. البرنامج يكتشفهما ويخبرك بما ينقص. |

### تثبيت ffmpeg و yt-dlp على Windows

افتح PowerShell (أو Terminal) والصق:

```powershell
winget install yt-dlp
winget install Gyan.FFmpeg
```

أغلق النافذة وافتحها مرة أخرى بعد التثبيت.

**بديل بدون winget:** نزّل `yt-dlp.exe` من
[github.com/yt-dlp/yt-dlp/releases](https://github.com/yt-dlp/yt-dlp/releases/latest)
و `ffmpeg.exe` و `ffprobe.exe` من
[gyan.dev/ffmpeg/builds](https://www.gyan.dev/ffmpeg/builds/)، وضعها كلها في مجلد اسمه
`bin` بجوار `Nazzel.exe`. البرنامج يبحث في هذا المجلد أولًا.

---

## التشغيل

1. فك ضغط الحزمة في أي مكان، مثل `C:\Nazzel`.
2. شغّل **`start-nazzel.bat`**.
3. سيفتح المتصفح على `http://127.0.0.1:8731` وستظهر أيقونة نزّل في شريط المهام بجوار الساعة.
4. ألصق رابطًا واضغط **فحص**، اختر ما تريد، ثم **أضف إلى التنزيلات**.

الملفات تنزل افتراضيًا في `%USERPROFILE%\Downloads\Nazzel`، ويمكن تغيير المجلد من الإعدادات.

### إضافة المتصفح (Chrome أو Edge)

1. افتح `chrome://extensions` (أو `edge://extensions`).
2. شغّل **وضع المطوّر / Developer mode**.
3. اضغط **تحميل غير مضغوط / Load unpacked** واختر مجلد `extension` من الحزمة.
4. افتح أي صفحة فيها فيديو: سيظهر زر **نزّل** في زاوية الصفحة.

الإضافة تتحدث مع البرنامج المحلي فقط، ولا ترسل شيئًا إلى الإنترنت.

---

## الميزات

- **فيديو واحد** بأي جودة متاحة (من 144p حتى 4K، حسب الموقع).
- **صوت فقط**: MP3 أو M4A أو Opus، مع إزالة الفيديو.
- **قائمة تشغيل كاملة**، أو **عناصر محددة فقط** (بالنقر أو بنطاق مثل `1-5,8,12`).
  العناصر غير المختارة لا تُنزّل إطلاقًا.
- **مقطع محدد** من الفيديو أو من الصوت: من `00:01:00` إلى `00:02:30` مثلًا.
  يُقص أثناء التنزيل نفسه (سريع)، وإذا كان الموقع لا يسمح بذلك يُنزّل ثم يُقص محليًا.
  وإذا جاء القص على حدود مقاطع HLS أطول من المطلوب، يُعاد ضبطه بدقة.
- **ضغط بعد التنزيل**: إعادة ترميز حقيقية بـ ffmpeg (ليست نسخًا)، بثلاث درجات، مع خيار
  تحديد أقصى دقة (1080p أو 720p أو 480p).
- **قوائم البودكاست**: الصق رابط RSS أو رابط صفحة البودكاست، واختر الحلقات التي تريدها.
- **طابور تنزيلات**: تقدم لكل عنصر، إلغاء، إعادة محاولة، فتح المجلد. فشل عنصر لا يوقف الباقي.
- **أسماء ملفات آمنة على Windows**، وحفظ للسجل بعد إغلاق البرنامج.
- **أربع لغات**: العربية، English، Español، Français. والبرنامج يتبع لغة النظام أو اختيارك.

### مهم ليوتيوب

يوتيوب يطلب أحيانًا إثبات أنك إنسان. الحل من **الإعدادات ← ملفات تعريف الارتباط من المتصفح**:
اختر Chrome أو Edge (يجب أن تكون مسجلًا في يوتيوب على ذلك المتصفح). هذا يجعل yt-dlp
يستخدم جلستك الحقيقية، وهو الحل المعتاد لهذه الحالة.

---

## الحجم

| النسخة | الحجم | ما تحتاجه |
|---|---|---|
| `Nazzel-win-x64.zip` | **9.2 ميجابايت** مضغوطة (14.5 ميجابايت بعد فك الضغط) | لا شيء، تعمل مباشرة |
| نسخة تحتاج .NET Runtime | **0.5 ميجابايت** | تثبيت .NET 10 Desktop Runtime مرة واحدة |

الحزمة مضغوطة بترميز trimming لتصل إلى هذا الحجم، لذلك لا يشترط أن يكون .NET مثبتًا.
أيقونة شريط المهام (`src/Nazzel.Tray`) موجودة في المصدر وتُبنى بأمر واحد، لكنها غير
موجودة في الحزمة الجاهزة لأن WinForms لا يقبل الترميز، وحجمها وحده 51 ميجابايت.
البرنامج في الحزمة يعمل بنفس الشكل: شغّل `start-nazzel.bat` وستفتح الواجهة في المتصفح.

الحزمة المُسلَّمة هي **self-contained**: لا يشترط أن يعرف المستخدم ما هو .NET.

---

## البناء من المصدر

```bash
git clone <repo-url> nazzel
cd nazzel
dotnet build
dotnet run --project src/Nazzel.Api      # الخدمة + الواجهة على http://127.0.0.1:8731
```

لبناء نسخة Windows جاهزة للتوزيع (من أي نظام):

```bash
dotnet publish src/Nazzel.Api -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -o dist/api
dotnet publish src/Nazzel.Tray -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -o dist
```

`scripts/publish.sh` ينفّذ الخطوتين ويعبّئ الحزمة.

### بنية المشروع

```
src/Nazzel.Core/     المنطق: yt-dlp، ffmpeg، الطابور، البودكاست، اللغات، أسماء الملفات
src/Nazzel.Api/      خدمة ASP.NET Core على 127.0.0.1 + الواجهة المحلية (wwwroot)
src/Nazzel.Tray/     أيقونة شريط المهام على Windows (تُشغّل الخدمة وتفتح الواجهة)
extension/           إضافة Chrome و Edge (Manifest V3)
tests/Nazzel.Tests/  اختبارات الوحدة (62 اختبارًا)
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

كل النصوص في `src/Nazzel.Core/Localization/i18n/*.json` (ملف لكل لغة)، ونصوص الإضافة في
`extension/_locales/*/messages.json`.

**لإضافة لغة:** انسخ `en.json` إلى `xx.json`، ترجم القيم، أعد البناء. أو ضع الملف في مجلد
`i18n` بجوار `Nazzel.exe` ليعمل بدون إعادة بناء. لا حاجة لتغيير أي كود.

---

## رفع المشروع إلى GitHub بحسابك (بدون أن يرفع أحد غيرك)

المشروع هنا جاهز مع تاريخ commits حقيقي. الخطوات على جهازك:

### ١. أنشئ المستودع

من [github.com/new](https://github.com/new): اسم `nazzel`، واختر **Private** أو **Public**،
ولا تُضف README (المشروع عنده واحد).

### ٢. اربط المستودع وارفع

```bash
cd path/to/nazzel
git remote add origin git@github.com:<USERNAME>/nazzel.git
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
- بياناتك: `%LOCALAPPDATA%\Nazzel` (السجل والإعدادات)، والملفات في مجلد التنزيل.

## الترخيص

MIT — استخدمه وعدّله كما تريد.
