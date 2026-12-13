<p align="center">
  <a href="README.md">English</a> ·
  <a href="README.ar.md">العربية</a> ·
  <b>Español</b> ·
  <a href="README.fr.md">Français</a>
</p>

# Zanzel

[English](README.md) · [العربية](README.ar.md) · **Español** · [Français](README.fr.md)

Un descargador para Windows que acepta cualquier enlace público —vídeo, audio, imagen,
documento, archivo comprimido, instalador—, lo descarga y lo guarda en una carpeta según su
tipo. Todo ocurre en tu equipo: un servicio local en `127.0.0.1`, una ventana propia y una
extensión para Chrome y Edge. No se envía nada a ningún servidor nuestro, porque no existe.

![La ventana de Zanzel](docs/screenshots/app-es-light.png)

## Descargar

- **Última versión:** [github.com/fahmygharbia/zanzel/releases/latest](https://github.com/fahmygharbia/zanzel/releases/latest) — qué es esta versión, qué cambia y el instalador al final de la página.
- **Todas las versiones:** [github.com/fahmygharbia/zanzel/releases](https://github.com/fahmygharbia/zanzel/releases)
- **El archivo:** [Zanzel-1.0.0-x64.msi](https://github.com/fahmygharbia/zanzel/releases/latest/download/Zanzel-1.0.0-x64.msi) — unos 159 MB, Windows 10 u 11, 64 bits.

No hace falta clonar ni compilar nada para usar Zanzel.

## Instalar en Windows

1. Descarga **`Zanzel-Setup-1.0.0-x64.msi`** y haz doble clic.
2. Puede que Windows avise primero: «Windows protected your PC». Elige **More info** y luego
   **Run anyway**. Es porque el archivo todavía no está firmado con un certificado, no por
   nada del programa.
3. El instalador coloca Zanzel en `C:\Program Files\Zanzel`, crea un acceso directo **Zanzel**
   en el escritorio y en el menú Inicio, y se registra en **Agregar o quitar programas**.

Después no hay nada que configurar: abre el acceso directo, aparece una ventana normal, pega un
enlace, pulsa **Inspeccionar**, elige lo que quieras y añádelo a las descargas. La ventana tiene
un icono en la bandeja con **Salir**.

### Desinstalar

**Configuración → Aplicaciones → Aplicaciones instaladas → Zanzel → Desinstalar** (o *Agregar o
quitar programas*). Quita el programa, los accesos directos y su entrada de la lista, y deja tus
archivos descargados donde están.

### Extensión del navegador (opcional)

La app tiene una pestaña **Extensión** que hace los tres primeros pasos: encuentra Chrome, Edge o
Brave, abre la página de extensiones de ese navegador, muestra la carpeta que hay que elegir y la
copia, y pasa de "Aún no conectada" a "Conectada" solo cuando la extensión ha llamado de verdad.

1. Abre `chrome://extensions` (o `edge://extensions`).
2. Activa el **Modo de desarrollador**.
3. Pulsa **Cargar descomprimida** y elige `C:\Program Files\Zanzel\extension`.
4. Aparece un botón **Descargar** en las páginas con vídeo.

La extensión solo habla con Zanzel en `127.0.0.1`. Nunca se conecta a internet.

### No hay nada más que instalar

`ffmpeg`, `ffprobe` y `yt-dlp` viajan **dentro de la aplicación**, en su carpeta `bin`, y Zanzel
los busca ahí antes que en cualquier otro sitio del equipo. Sin winget, sin Python, sin pasos
extra.

### Novedades de 1.0.2

- Una descarga fallida muestra el motivo real de la herramienta, con botón **Copiar**, en lugar de
  un fallo genérico.
- El nombre del archivo se ve antes de descargar y se puede editar; una línea debajo dice qué cambió
  y por qué.
- El control de calidad lo dibuja Zanzel: se abre al pulsarlo y mide lo mismo en todos los idiomas.
- Las filas de la lista muestran miniatura, duración y tamaño estimado; los totales van encima, y
  una barra con **Seleccionar todo**, **Quitar selección** y **Descargar selección** aparece al
  elegir algo.
- Una pestaña **Extensión** nueva explica cómo instalar el botón y si está conectado.

## Qué hace

- Cualquier enlace público: vídeo, audio, imagen, documento, archivo comprimido, aplicación.
  Zanzel detecta el tipo y lo guarda en `Video`, `Audio`, `Images`, `Documents`, `Applications`
  u `Other`.
- Vídeo y audio: elige la calidad, un fragmento por minuto y segundo, solo audio, o subtítulos
  por nombre de idioma.
- Listas de reproducción: ver la lista, elegir elementos sueltos o descargarla entera.
- Pausar y reanudar, incluso después de cerrar la aplicación; reintentar lo que falló; cancelar
  lo que está en marcha.
- Comprimir después de descargar: el vídeo sale en MP4/H.264 y el audio en MP3 o AAC.
- Programar una descarga para más tarde, limitar la velocidad y hacer varias a la vez.
- Vigilar el portapapeles y avisar cuando termina una descarga.
- Cuatro idiomas: árabe, inglés, español y francés. El tema y la zona horaria siguen al sistema.

## Tamaño

| Archivo | Tamaño | Qué necesitas |
|---|---|---|
| `Zanzel-Setup-1.0.0-x64.msi` | **unos 159 MB** | nada: un archivo, doble clic |
| versión portátil (carpeta) | parecido ya descomprimida | nada |

Casi todo el tamaño es FFmpeg y .NET dentro de la aplicación, y por eso el usuario no instala
nada más. Los componentes incluidos están en [THIRD-PARTY.md](THIRD-PARTY.md).

## Compilar desde el código

Necesitas el SDK de .NET 10 y, en Linux o macOS, también `wixl` (de `msitools`) si quieres el
instalador.

```bash
git clone https://github.com/fahmygharbia/zanzel
cd zanzel
scripts/fetch-tools.sh            # descarga yt-dlp y FFmpeg en src/Zanzel.Api/tools-win
scripts/package.sh                # iconos -> publicación win-x64 -> carpeta portátil -> MSI
```

Para ejecutarlo desde el código mientras desarrollas:

```bash
dotnet run --project src/Zanzel.Api      # sirve http://127.0.0.1:8731
./start-zanzel.sh                        # lo mismo, y abre el navegador
```

La ventana de Windows aloja WebView2, así que solo existe en la versión de Windows; en otros
sistemas la interfaz es la misma página en el navegador.

### El instalador

```bash
python3 scripts/make-installer.py          # escribe installer/Zanzel.wxs desde la carpeta publicada
wixl -a x64 -o release/Zanzel-1.0.0-x64.msi installer/Zanzel.wxs
```

`installer/Zanzel.wxs` está en sintaxis WiX v3, así que también compila en Windows con WiX 3.14.
WiX 4 y posteriores no pueden crear un MSI en Linux: llaman a la API del instalador de Windows.

## Pruebas

```bash
dotnet test                                  # 131 pruebas unitarias
python3 scripts/e2e-test.py                  # pruebas reales contra un servicio en marcha
```

`.github/workflows/windows-smoke.yml` ejecuta el programa de verdad en Windows: lo arranca, exige
una ventana titulada Zanzel, la captura, prueba la API y descarga un archivo real en su carpeta
de categoría. [TESTED.md](TESTED.md) recoge lo comprobado y lo que aún necesita una persona
delante de un Windows.

## Privacidad

Sin cuenta, sin telemetría, sin analíticas, sin informes de fallos y sin servidor nuestro. Lee
[PRIVACY.md](PRIVACY.md).

## Licencia

El código de Zanzel es **MIT** ([LICENSE](LICENSE)). Los componentes incluidos conservan sus
licencias; [THIRD-PARTY.md](THIRD-PARTY.md) nombra cada uno, su versión, su licencia y dónde se
publica su código fuente.

## Estructura del repositorio

```
src/Zanzel.Api        el servicio local, la interfaz web y la ventana de Windows
src/Zanzel.Core       descargas, ffmpeg, yt-dlp, ajustes, idiomas
src/Zanzel.Tray       una pequeña app de bandeja, se compila desde el código
extension/            la extensión para Chrome y Edge
installer/            fuentes WiX del MSI
scripts/              empaquetado, generación del instalador, pruebas reales, prueba en Windows
tests/                pruebas unitarias
docs/                 capturas y el borrador de la solicitud de firma
```
