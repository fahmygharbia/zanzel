<p align="center">
  <a href="README.md">English</a> ·
  <a href="README.ar.md">العربية</a> ·
  <a href="README.es.md">Español</a> ·
  <b>Français</b>
</p>

# Zanzel

[English](README.md) · [العربية](README.ar.md) · [Español](README.es.md) · **Français**

Un téléchargeur pour Windows qui accepte n'importe quel lien public — vidéo, audio, image,
document, archive, installateur —, le télécharge et le range dans un dossier selon son type.
Tout se passe sur votre machine : un service local sur `127.0.0.1`, une fenêtre à lui et une
extension pour Chrome et Edge. Rien n'est envoyé à un serveur qui nous appartiendrait, il n'y en
a pas.

![La fenêtre de Zanzel](docs/screenshots/app-fr-light.png)

## Télécharger

- **Dernière version :** [github.com/fahmygharbia/zanzel/releases/latest](https://github.com/fahmygharbia/zanzel/releases/latest) — ce qu'est cette version, ce qui change, et l'installateur en bas de page.
- **Toutes les versions :** [github.com/fahmygharbia/zanzel/releases](https://github.com/fahmygharbia/zanzel/releases)
- **Le fichier :** [Zanzel-1.0.0-x64.msi](https://github.com/fahmygharbia/zanzel/releases/latest/download/Zanzel-1.0.0-x64.msi) — environ 159 Mo, Windows 10 ou 11, 64 bits.

Pas besoin de cloner ni de compiler quoi que ce soit pour utiliser Zanzel.

## Installer sous Windows

1. Téléchargez **`Zanzel-Setup-1.0.0-x64.msi`** et double-cliquez dessus.
2. Windows peut afficher un avertissement : « Windows protected your PC ». Choisissez
   **More info**, puis **Run anyway**. C'est parce que le fichier n'est pas encore signé par un
   certificat, pas à cause du programme.
3. L'installateur place Zanzel dans `C:\Program Files\Zanzel`, crée un raccourci **Zanzel** sur
   le Bureau et dans le menu Démarrer, et s'inscrit dans **Ajout ou suppression de programmes**.

Ensuite, il n'y a rien à configurer : ouvrez le raccourci, une fenêtre normale s'affiche,
collez un lien, appuyez sur **Inspecter**, choisissez ce que vous voulez et ajoutez-le aux
téléchargements. La fenêtre a une icône de zone de notification avec **Quitter**.

### Désinstaller

**Paramètres → Applications → Applications installées → Zanzel → Désinstaller** (ou *Ajout ou
suppression de programmes*). Cela retire le programme, les raccourcis et sa ligne dans la liste,
et laisse vos fichiers téléchargés là où ils sont.

### Extension du navigateur (facultatif)

L'application a un onglet **Extension** qui fait les trois premières étapes : il trouve Chrome, Edge
ou Brave, ouvre la page des extensions de ce navigateur, montre le dossier à choisir et le copie, et
passe de « Pas encore connectée » à « Connectée » seulement quand l'extension a vraiment appelé
l'application.

1. Ouvrez `chrome://extensions` (ou `edge://extensions`).
2. Activez le **Mode développeur**.
3. Cliquez sur **Charger l'extension non empaquetée** et choisissez
   `C:\Program Files\Zanzel\extension`.
4. Un bouton **Télécharger** apparaît sur les pages qui contiennent une vidéo.

L'extension ne parle qu'à Zanzel sur `127.0.0.1`. Elle ne contacte jamais internet.

### Rien d'autre à installer

`ffmpeg`, `ffprobe` et `yt-dlp` sont **dans l'application**, dans son dossier `bin`, et Zanzel
les cherche là avant tout autre emplacement de la machine. Pas de winget, pas de Python, pas
d'étape supplémentaire.

### Nouveautés de 1.0.2

- Un téléchargement en échec affiche la vraie raison de l'outil, avec un bouton **Copier**, au lieu
  d'un échec générique.
- Le nom du fichier s'affiche avant le téléchargement et peut être modifié ; une ligne dessous dit
  ce qui a changé et pourquoi.
- Le contrôle de qualité est dessiné par Zanzel : il s'ouvre au clic et fait la même taille dans
  toutes les langues.
- Les lignes de la liste montrent une vignette, la durée et une taille estimée ; les totaux sont
  au-dessus, et une barre avec **Tout sélectionner**, **Vider la sélection** et
  **Télécharger la sélection** apparaît dès qu'on choisit.
- Un nouvel onglet **Extension** explique l'installation du bouton et s'il est connecté.

## Ce qu'il fait

- N'importe quel lien public : vidéo, audio, image, document, archive, application. Zanzel
  reconnaît le type et le range dans `Video`, `Audio`, `Images`, `Documents`, `Applications` ou
  `Other`.
- Vidéo et audio : choisir la qualité, un extrait à la minute et à la seconde, l'audio seul, ou
  les sous-titres par nom de langue.
- Listes de lecture : les afficher, prendre certains éléments ou tout télécharger.
- Mettre en pause et reprendre, même après avoir fermé l'application ; réessayer ce qui a
  échoué ; annuler ce qui est en cours.
- Compresser après téléchargement : la vidéo sort en MP4/H.264, l'audio en MP3 ou AAC.
- Programmer un téléchargement plus tard, limiter le débit, en lancer plusieurs à la fois.
- Surveiller le presse-papiers et prévenir quand un téléchargement se termine.
- Quatre langues : arabe, anglais, espagnol, français. Le thème et le fuseau horaire suivent le
  système.

## Taille

| Fichier | Taille | Ce qu'il faut |
|---|---|---|
| `Zanzel-Setup-1.0.0-x64.msi` | **environ 159 Mo** | rien : un fichier, un double-clic |
| version portable (dossier) | à peu près pareil une fois décompressée | rien |

Presque toute cette taille vient de FFmpeg et de .NET à l'intérieur de l'application, ce qui
évite à l'utilisateur d'installer quoi que ce soit d'autre. Les composants embarqués sont listés
dans [THIRD-PARTY.md](THIRD-PARTY.md).

## Compiler depuis les sources

Il faut le SDK .NET 10 et, sous Linux ou macOS, `wixl` (fourni par `msitools`) pour
l'installateur.

```bash
git clone https://github.com/fahmygharbia/zanzel
cd zanzel
scripts/fetch-tools.sh            # télécharge yt-dlp et FFmpeg dans src/Zanzel.Api/tools-win
scripts/package.sh                # icônes -> publication win-x64 -> dossier portable -> MSI
```

Lancer depuis les sources pendant le développement :

```bash
dotnet run --project src/Zanzel.Api      # sert http://127.0.0.1:8731
./start-zanzel.sh                        # pareil, et ouvre le navigateur
```

La fenêtre Windows héberge WebView2 : elle n'existe donc que dans la version Windows ; ailleurs,
l'interface est la même page dans un navigateur.

### L'installateur

```bash
python3 scripts/make-installer.py          # écrit installer/Zanzel.wxs depuis le dossier publié
wixl -a x64 -o release/Zanzel-1.0.0-x64.msi installer/Zanzel.wxs
```

`installer/Zanzel.wxs` est en syntaxe WiX v3, il se compile donc aussi sous Windows avec WiX
3.14. WiX 4 et suivants ne savent pas produire un MSI sous Linux : ils appellent l'API de
Windows.

## Tests

```bash
dotnet test                                  # 131 tests unitaires
python3 scripts/e2e-test.py                  # tests réels contre un service démarré
```

`.github/workflows/windows-smoke.yml` exécute le vrai programme sous Windows : il le démarre,
exige une fenêtre intitulée Zanzel, la capture, teste l'API et télécharge un vrai fichier dans
son dossier de catégorie. [TESTED.md](TESTED.md) indique ce qui a été vérifié et ce qui demande
encore une personne devant un Windows.

## Confidentialité

Pas de compte, pas de télémétrie, pas de statistiques, pas de rapport de plantage, pas de serveur
à nous. À lire dans [PRIVACY.md](PRIVACY.md).

## Licence

Le code de Zanzel est sous **MIT** ([LICENSE](LICENSE)). Les composants embarqués gardent leurs
propres licences ; [THIRD-PARTY.md](THIRD-PARTY.md) donne pour chacun sa version, sa licence et
l'adresse de ses sources.

## Organisation du dépôt

```
src/Zanzel.Api        le service local, l'interface web et la fenêtre Windows
src/Zanzel.Core       téléchargements, ffmpeg, yt-dlp, réglages, langues
src/Zanzel.Tray       une petite application de zone de notification, compilée depuis les sources
extension/            l'extension Chrome et Edge
installer/            sources WiX du MSI
scripts/              packaging, génération de l'installateur, tests réels, test Windows
tests/                tests unitaires
docs/                 captures d'écran et brouillon de la demande de signature
```
