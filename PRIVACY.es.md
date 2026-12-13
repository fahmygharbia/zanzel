<p align="center">
  <a href="PRIVACY.md">English</a> ·
  <a href="PRIVACY.ar.md">العربية</a> ·
  <b>Español</b> ·
  <a href="PRIVACY.fr.md">Français</a>
</p>

# Privacidad

Zanzel se ejecuta en tu ordenador. No tiene cuenta, ni inicio de sesión, ni telemetría, ni analíticas,
ni informes de fallos. No se envía nada sobre ti, tus archivos o tu uso al autor ni a terceros.

## Qué sale de tu ordenador

Solo las peticiones que pides:

- Cuando pegas un enlace, Zanzel lo descarga y yt-dlp descarga el contenido multimedia que hay detrás,
  desde la misma dirección pública que abrirías en un navegador.
- La extensión del navegador habla con Zanzel solo en `127.0.0.1`. Envía la dirección de la página en
  la que hiciste clic, y nada más. Nunca contacta con un servidor nuestro.

No hay ningún servidor nuestro. El servicio de descargas escucha en `127.0.0.1` (bucle local) y
rechaza cualquier petición que no venga del propio equipo.

## Qué se guarda en tu ordenador

- Tus ajustes, el historial de descargas y un archivo de registro: `%LOCALAPPDATA%\Zanzel`.
- Los archivos descargados: las carpetas que elegiste, por defecto `%USERPROFILE%\Downloads\Zanzel`.
- Un perfil de WebView2 para la ventana: `%LOCALAPPDATA%\Zanzel\WebView2` (dentro de la carpeta anterior).

Desinstalar quita el programa. Esas carpetas son tuyas y se quedan hasta que las borres.

## Cookies y sitios que piden iniciar sesión

Algunos sitios (YouTube en particular) piden un navegador con sesión iniciada antes de servir un vídeo.
Si decides apuntar Zanzel a tu propio perfil de navegador, yt-dlp lee las cookies de ese perfil en tu
equipo y las envía solo a ese sitio, igual que haría tu navegador. Zanzel no las sube a ningún otro lugar.

## Menores, anuncios, rastreo

No hay nada de eso. Zanzel no muestra anuncios ni contiene código de rastreo.
