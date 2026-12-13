<p align="center">
  <a href="TESTED.md">English</a> ·
  <a href="TESTED.ar.md">العربية</a> ·
  <a href="TESTED.es.md">Español</a> ·
  <b>Français</b>
</p>

# Zanzel : ce qui a été testé, et ce qui ne l'a pas été

Deux machines font les tests. Une machine Linux x64 exécute les tests unitaires et le script de bout en
bout (.NET 10.0.405, yt-dlp 2026.10.21, ffmpeg 8.1.3). Un runner Windows compile la vraie application,
la démarre et la pilote à chaque envoi. Ce fichier dit quelle vérification a tourné, où, et ce que
personne n'a encore lancé.

## Testé pour de vrai (chaque point a tourné de bout en bout, fichiers vérifiés avec ffprobe)

| # | Quoi | Source | Résultat |
|---|---|---|---|
| 1 | Le service démarre et annonce les versions | local | `yt-dlp 2026.10.21`, `ffmpeg 8.1.3` |
| 2 | Inspecter une vidéo : titre, durée, 5 qualités | flux HLS de test | 1080/720/480/288/184 |
| 3 | Télécharger une vidéo à la qualité choisie | flux HLS de test | 635 s, 184p, 19,5 Mo, lisible |
| 4 | Couper un segment de 30 s | flux HLS de test | 30,03 s exactement |
| 5 | L'audio d'un segment en MP3 | flux HLS de test | 20,00 s, audio seul, pas de vidéo |
| 6 | La compression est un vrai réencodage | flux HLS de test | 3,1 → 1,9 Mo, toujours lisible |
| 7 | Inspecter une liste de podcast (RSS) | flux The Daily | 300 épisodes avec titres et durées |
| 8 | Télécharger 2 éléments choisis seulement | flux The Daily | exactement 2 tâches et 2 fichiers |
| 9 | Un élément en échec n'arrête pas la file | URL cassée + tâche saine | échec `not_found`, la suivante a fini |
| 10 | Annuler un téléchargement en cours | flux HLS de test | état `canceled`, arbre de processus tué |
| 11 | Relancer une tâche en échec | URL cassée | remise en file, puis terminée |
| 12 | Mettre en pause | flux HLS de test | `paused`, fichiers partiels gardés |
| 13 | Reprendre une pause | flux HLS de test | terminé, 166 Mo |
| 14 | Historique après redémarrage | local | 10 tâches relues du disque |
| 16 | La compilation élaguée fonctionne encore | publish linux-x64 élagué | santé, langues, inspection, téléchargement réel |
| 17 | Programmer un téléchargement | flux HLS de test | attendu en `scheduled`, puis terminé |
| 18 | Aller-retour des réglages | tests unitaires | enregistrés et relus |
| 19 | Télécharger une vraie image | JPG gstatic.com | 43 Ko, rangée dans `Images` |
| 20 | Télécharger un vrai document | PDF pdfobject.com | 18 Ko, rangé dans `Documents` |
| 21 | Tests unitaires | `dotnet test` | 131 réussis |

À lancer vous-même :

```bash
dotnet test
dotnet run --project src/Zanzel.Api &
python3 scripts/e2e-test.py
```

## Ce que prouve l'exécution Windows

`.github/workflows/windows-smoke.yml` compile la vraie application Windows sur un runner
`windows-latest`, la démarre, trouve sa fenêtre et la pilote. Chaque vérification ci-dessous est une
ligne dans la sortie de cette tâche, et une exécution ne compte que si la tâche est verte.

- L'application démarre, sa fenêtre apparaît, tient dans la zone de travail, et son bord gauche est de la
  couleur de la page (pas de bande de cadre).
- La page ne défile pas horizontalement : vérifié à 1024x720, puis la vraie fenêtre est redimensionnée à
  800x600 et 1280x800 et la page est revérifiée à chaque taille.
- Le service répond sur son port, `yt-dlp`, `ffmpeg` et `ffprobe` embarqués sont trouvés, et `ffmpeg`
  affiche sa version et fusionne une vidéo avec un audio via `-c copy`.
- Une vraie image se télécharge dans `Images` ; un vrai flux HLS se télécharge en 240p dans
  `Video\Generic`, et le fichier existe et n'est pas vide.
- Inspecter un flux liste ses formats (5), ce qui remplit la liste des qualités.
- **Le contrôle de qualité s'ouvre sur un vrai clic de souris** : le test clique là où clique une
  personne, la liste est au-dessus et ouverte, et choisir une qualité change la valeur et ferme la liste.
- Un nom plein de caractères interdits par Windows se télécharge quand même, avec un nom nettoyé de 104
  caractères.
- Une tâche impossible échoue avec une raison lisible (`The site answered 404 Not Found.`), la tâche en
  échec se met devant d'elle-même, et l'écran qui la montre est capturé.
- Le dossier de l'extension voyage avec l'application, un navigateur capable de la charger est trouvé, et
  un appel de l'extension fait passer l'écran de « pas encore connectée » à « connectée ».
- Une liste de 300 épisodes montre une durée et une vignette sur chaque ligne, des totaux au-dessus, et
  une barre d'actions dès qu'on choisit une ligne ; Tout sélectionner et Vider fonctionnent.
- La fenêtre est capturée en anglais (clair et sombre), arabe, espagnol et français.

Le runner est le seul endroit où l'exe tourne. La machine de développement est sous Linux.

## Testé à la main ou en lisant, pas par une exécution complète

- **Les quatre langues** : chaque fichier de langue charge, les jeux de clés sont identiques, l'arabe va
  de droite à gauche (couvert par des tests unitaires), et l'interface a été vérifiée visuellement en
  arabe. Les textes espagnol et français sont traduits mais pas relus par un natif.
- **L'interface web** : rendue dans Chrome sans fenêtre à 1100 px et inspectée : panneau, file, états,
  texte d'erreur traduit. Les vues réglages et aide ont été vérifiées dans le DOM, pas en image.
- **L'extension de navigateur** : l'API qu'elle appelle est couverte par l'exécution Windows, et
  l'application n'affiche « connectée » qu'après un appel de l'extension. Mais personne ne l'a encore
  chargée dans un vrai profil Chrome ou Edge. **Chargez-la une fois chez vous pour confirmer.**
- **Les tailles de la liste** sont des estimations à partir du débit de la qualité et de la durée. Les
  flux de podcast n'annoncent pas de débit, donc ces lignes montrent une durée et une vignette sans
  taille ; la taille réelle n'est connue qu'une fois l'en-tête du fichier lu au téléchargement.
- **L'icône de la zone de notification et l'instance unique** : la fenêtre tourne sous Windows à chaque
  exécution verte, mais aucune personne n'a cliqué l'icône ni ouvert une seconde copie.
- **Les cookies du navigateur** : l'argument est passé et couvert par des tests unitaires ; il n'a pas été
  exercé avec un vrai profil de navigateur.

## La liste qu'il nous a donnée (sa playlist YouTube)

`https://www.youtube.com/playlist?list=PLSDQgpYHlexE`

Testée via le service en marche, pas avec yt-dlp directement :

- **Inspection : fonctionne.** 19 éléments avec titres, durées et URL, et le titre de la liste
  (« إزاي تبدأ تجارة إلكترونية في مصر من الصفر », chaîne Ahmed Omar).
- **Téléchargement : échoue.** Le premier élément renvoie `errorCode: bot_check`, et le texte de yt-dlp
  est `ERROR: [youtube] dYUtegd94q4: Sign in to confirm you're not a bot.`
- yt-dlp avertit aussi : `No supported JavaScript runtime could be found ... YouTube extraction without a
  JS runtime has been deprecated`.

Donc : 19 inspectés, 0 téléchargé, et la raison est la vérification anti-robot de YouTube et l'absence
d'environnement JavaScript, pas l'application. Sous Windows, les deux se règlent en une minute :
`winget install DenoLand.Deno`, puis Réglages → Cookies du navigateur → Chrome ou Edge connecté à YouTube.

## Pas testé du tout

- **YouTube**. YouTube bloque les téléchargements automatiques depuis la machine de compilation par une
  vérification humaine. Tout le reste du chemin est prouvé sur d'autres sources ; le chemin YouTube est la
  seule chose à vérifier chez vous, et s'il demande une vérification humaine, mettez
  **Réglages → Cookies du navigateur** sur Chrome ou Edge connecté.
