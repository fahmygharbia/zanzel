<p align="center">
  <a href="PRIVACY.md">English</a> ·
  <a href="PRIVACY.ar.md">العربية</a> ·
  <a href="PRIVACY.es.md">Español</a> ·
  <b>Français</b>
</p>

# Confidentialité

Zanzel tourne sur votre ordinateur. Pas de compte, pas de connexion, pas de télémétrie, pas de mesure
d'audience, pas de rapport de plantage. Rien sur vous, vos fichiers ou votre usage n'est envoyé à
l'auteur ni à un tiers.

## Ce qui sort de votre ordinateur

Seulement les requêtes que vous demandez :

- Quand vous collez un lien, Zanzel récupère ce lien et yt-dlp récupère le média derrière, depuis la
  même adresse publique que vous ouvririez dans un navigateur.
- L'extension de navigateur parle à Zanzel uniquement sur `127.0.0.1`. Elle envoie l'adresse de la page
  sur laquelle vous avez cliqué, et rien d'autre. Elle ne contacte jamais un serveur à nous.

Il n'y a aucun serveur à nous. Le service de téléchargement écoute sur `127.0.0.1` (boucle locale) et
refuse toute requête qui ne vient pas de la machine elle-même.

## Ce qui est stocké sur votre ordinateur

- Vos réglages, l'historique des téléchargements et un journal : `%LOCALAPPDATA%\Zanzel`.
- Les fichiers téléchargés : les dossiers que vous avez choisis, par défaut `%USERPROFILE%\Downloads\Zanzel`.
- Un profil WebView2 pour la fenêtre : `%LOCALAPPDATA%\Zanzel\WebView2` (dans le dossier ci-dessus).

La désinstallation retire le programme. Ces dossiers vous appartiennent et restent jusqu'à ce que vous
les supprimiez.

## Cookies et sites qui demandent une connexion

Certains sites (YouTube en particulier) exigent un navigateur connecté avant de servir une vidéo. Si
vous décidez de pointer Zanzel vers votre propre profil de navigateur, yt-dlp lit les cookies de ce
profil sur votre machine et les envoie uniquement à ce site, exactement comme votre navigateur.
Zanzel ne les envoie nulle part ailleurs.

## Enfants, publicité, pistage

Il n'y en a pas. Zanzel n'affiche pas de publicité et ne contient aucun code de pistage.
