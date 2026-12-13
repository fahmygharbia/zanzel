<p align="center">
  <a href="TESTED.md">English</a> ·
  <a href="TESTED.ar.md">العربية</a> ·
  <b>Español</b> ·
  <a href="TESTED.fr.md">Français</a>
</p>

# Zanzel: qué se probó y qué no

Dos máquinas hacen las pruebas. Una máquina Linux x64 ejecuta las pruebas unitarias y el script de
extremo a extremo (.NET 10.0.405, yt-dlp 2026.10.21, ffmpeg 8.1.3). Un runner de Windows compila la app
real, la arranca y la maneja en cada envío. Este archivo dice qué comprobación se ejecutó, dónde, y qué
no ha ejecutado nadie todavía.

## Probado de verdad (cada punto se ejecutó de principio a fin, archivos verificados con ffprobe)

| # | Qué | Fuente | Resultado |
|---|---|---|---|
| 1 | El servicio arranca e informa versiones | local | `yt-dlp 2026.10.21`, `ffmpeg 8.1.3` |
| 2 | Inspeccionar un vídeo: título, duración, 5 calidades | stream HLS de prueba | 1080/720/480/288/184 |
| 3 | Descargar un vídeo en la calidad elegida | stream HLS de prueba | 635 s, 184p, 19.5 MB, se reproduce |
| 4 | Cortar un segmento de 30 s | stream HLS de prueba | 30.03 s exactos |
| 5 | Audio de un segmento a MP3 | stream HLS de prueba | 20.00 s, solo audio, sin vídeo |
| 6 | La compresión es una recodificación real | stream HLS de prueba | 3.1 MB → 1.9 MB, sigue reproduciéndose |
| 7 | Inspeccionar una lista de podcast (RSS) | feed The Daily | 300 episodios con títulos y duraciones |
| 8 | Descargar solo 2 elementos elegidos | feed The Daily | exactamente 2 tareas y 2 archivos |
| 9 | Un elemento fallido no detiene la cola | URL rota + tarea buena | falló con `not_found`, la siguiente terminó |
| 10 | Cancelar una descarga en curso | stream HLS de prueba | estado `canceled`, árbol de procesos terminado |
| 11 | Reintentar una tarea fallida | URL rota | volvió a la cola y terminó |
| 12 | Pausar una descarga | stream HLS de prueba | `paused`, archivos parciales conservados |
| 13 | Reanudar una descarga en pausa | stream HLS de prueba | terminó, 166 MB |
| 14 | Historial tras reiniciar | local | 10 tareas leídas del disco |
| 16 | La compilación recortada sigue funcionando | publish linux-x64 recortado | salud, idiomas, inspección y una descarga real |
| 17 | Programar una descarga para más tarde | stream HLS de prueba | esperó como `scheduled` y terminó |
| 18 | Ida y vuelta de ajustes | pruebas unitarias | guardados y recargados |
| 19 | Descargar una imagen real | JPG de gstatic.com | 43 KB, en la carpeta `Images` |
| 20 | Descargar un documento real | PDF de pdfobject.com | 18 KB, en la carpeta `Documents` |
| 21 | Pruebas unitarias | `dotnet test` | 131 correctas |

Ejecútalas tú mismo:

```bash
dotnet test
dotnet run --project src/Zanzel.Api &
python3 scripts/e2e-test.py
```

## Lo que demuestra la ejecución en Windows

`.github/workflows/windows-smoke.yml` compila la app real de Windows en un runner `windows-latest`, la
arranca, encuentra su ventana y la maneja. Cada comprobación de abajo es una línea en la salida de ese
trabajo, y una ejecución solo cuenta si el trabajo está en verde.

- La app arranca, aparece su ventana, cabe en el área de trabajo y su borde izquierdo es del color de la
  página (sin franja de marco).
- La página no se desplaza en horizontal: se comprueba a 1024x720, luego la ventana real se redimensiona
  a 800x600 y 1280x800 y se vuelve a comprobar en cada tamaño.
- El servicio responde en su puerto, se encuentran `yt-dlp`, `ffmpeg` y `ffprobe` incluidos, y `ffmpeg`
  imprime su versión y une un vídeo con un audio usando `-c copy`.
- Una imagen real se descarga en la carpeta `Images`; un stream HLS real se descarga a 240p en
  `Video\Generic`, y el archivo existe y no está vacío.
- Inspeccionar un stream lista sus formatos (5), que es lo que llena la lista de calidades.
- **El control de calidad se abre con un clic real**: la prueba hace clic donde hace clic una persona,
  la lista está encima y abierta, y elegir una calidad cambia el valor y cierra la lista.
- Un nombre lleno de caracteres que Windows prohíbe se descarga igual, con un nombre limpio de 104 caracteres.
- Una tarea imposible falla con una razón legible (`The site answered 404 Not Found.`), la tarea fallida
  se pone delante sola y se captura la pantalla que la muestra.
- La carpeta de la extensión viaja con la app, se encuentra un navegador capaz de cargarla, y un aviso de
  la extensión cambia la pantalla de "aún no conectada" a "conectada".
- Una lista de 300 episodios muestra duración y miniatura en cada fila, totales encima y una barra de
  acciones al elegir una fila; Seleccionar todo y Quitar selección funcionan.
- La ventana se captura en inglés (claro y oscuro), árabe, español y francés.

El runner es el único sitio donde corre el exe. La máquina de desarrollo es Linux.

## Probado a mano o leyendo, no con una ejecución completa

- **Los cuatro idiomas**: cada archivo de idioma carga, los conjuntos de claves son idénticos, el árabe
  va de derecha a izquierda (cubierto por pruebas unitarias) y la interfaz se revisó visualmente en árabe.
  Los textos en español y francés están traducidos pero no revisados por un nativo.
- **La interfaz web**: se renderizó en Chrome sin ventana a 1100 px y se inspeccionó: panel, cola,
  estados, texto de error traducido. Las vistas de ajustes y ayuda se comprobaron en el DOM, no en imagen.
- **La extensión del navegador**: la API que llama está cubierta por la ejecución en Windows, y la app
  solo dice "conectada" cuando la extensión avisa. Pero nadie la ha cargado aún en un perfil real de
  Chrome o Edge. **Cárgala una vez en tu equipo para confirmarlo.**
- **Los tamaños de la lista** son estimaciones a partir del bitrate de la calidad y la duración. Los
  feeds de podcast no declaran bitrate, así que esas filas muestran duración y miniatura sin tamaño; el
  tamaño real solo se sabe cuando la descarga lee las cabeceras del archivo.
- **El icono de la bandeja y la instancia única**: la ventana corre en Windows en cada ejecución verde,
  pero ninguna persona ha pulsado el icono ni ha abierto una segunda copia.
- **Cookies desde el navegador**: el argumento se pasa y está probado en unitarias; no se ejercitó con un
  perfil de navegador real.

## La lista que nos dio (su lista de YouTube)

`https://www.youtube.com/playlist?list=PLSDQgpYHlexE`

Probada a través del servicio en marcha, no con yt-dlp directamente:

- **Inspección: funciona.** 19 elementos con títulos, duraciones y URLs, y el título de la lista
  ("إزاي تبدأ تجارة إلكترونية في مصر من الصفر", canal Ahmed Omar).
- **Descarga: falla.** El primer elemento devuelve `errorCode: bot_check`, y el texto de yt-dlp es
  `ERROR: [youtube] dYUtegd94q4: Sign in to confirm you're not a bot.`
- yt-dlp también avisa: `No supported JavaScript runtime could be found ... YouTube extraction without a
  JS runtime has been deprecated`.

Así que: 19 inspeccionados, 0 descargados, y la razón es la comprobación anti-robot de YouTube y la falta
de un entorno JavaScript, no la app. En Windows ambos se arreglan en un minuto:
`winget install DenoLand.Deno` y luego Ajustes → Cookies desde el navegador → Chrome o Edge con la sesión
de YouTube iniciada.

## Sin probar en absoluto

- **YouTube**. YouTube bloquea las descargas automáticas desde la máquina de compilación con una
  comprobación humana. Todo lo demás del proceso está probado con otras fuentes; el camino de YouTube es
  lo único que hay que verificar en tu equipo, y si pide una comprobación humana pon
  **Ajustes → Cookies desde el navegador** en Chrome o Edge con la sesión iniciada.
