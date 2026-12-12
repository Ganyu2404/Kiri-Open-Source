<p align="center">
  <img src="src/package/banner-opensource.png" alt="Kiri 3ds Universal Translator" width="100%">
</p>

# Kiri 3ds Universal Translator — Open Source 1.0.0

Creado originalmente por **KiriLUL** · Licencia [GPL-3.0](LICENSE) con términos adicionales

[Español](#español) · [English](#english) · [Código / Source](https://github.com/Ganyu2404/Kiri-Open-Source) · [Descargas / Downloads](https://github.com/Ganyu2404/Kiri-3ds-Universal-Translator/releases/latest)

---

## Español

Kiri es un programa para Windows que traduce juegos de Nintendo 3DS a cualquier idioma: saca los textos, imágenes,
letras, sonidos y vídeos de **tus propios juegos**, te deja cambiarlos y vuelve a crear el juego para el emulador o
para tu consola.

**Open Source 1.0.0** es la primera edición con el código abierto. El programa que sale al compilarla es la
versión **1.1.4** (ese es el número que verás dentro); los proyectos son los mismos que con la 1.1.4 publicada.

### Para usar Kiri

- Windows 10 (1607 o posterior) u 11, de 64 bits. No hace falta instalar .NET ni nada más.
- [Descargar la última versión](https://github.com/Ganyu2404/Kiri-3ds-Universal-Translator/releases/latest).

### Herramientas opcionales y dónde se descargan

No vienen con Kiri. Solo hacen falta para algunas funciones, y cada una tiene su propia licencia.

| Herramienta | Para qué | Descarga |
|---|---|---|
| FFmpeg | vídeo, audio y subtítulos | [ffmpeg.org](https://ffmpeg.org/download.html) o `winget install Gyan.FFmpeg` |
| Mobipeg | codificar vídeos Moflex | [github.com/quatric/mobipeg](https://github.com/quatric/mobipeg/releases) |
| Azahar | probar el juego en el PC | [github.com/azahar-emu/azahar](https://github.com/azahar-emu/azahar/releases) |
| Batch CIA 3DS Decryptor Redux | desencriptar tus juegos | [github.com/xxmichibxx](https://github.com/xxmichibxx/Batch-CIA-3DS-Decryptor-Redux/releases) |
| llama.cpp | traducción automática en tu PC | [github.com/ggml-org/llama.cpp](https://github.com/ggml-org/llama.cpp/releases) |
| Modelos Gemma | traducción automática | [huggingface.co/ggml-org](https://huggingface.co/ggml-org) |
| whisper.cpp | autosubtítulos | [github.com/ggml-org/whisper.cpp](https://github.com/ggml-org/whisper.cpp/releases) |
| Modelos Whisper | autosubtítulos | [huggingface.co/ggerganov/whisper.cpp](https://huggingface.co/ggerganov/whisper.cpp/tree/main) |

### Compilar desde cero

Solo si quieres cambiar el código. Necesitas:

- Windows 10 (1607 o posterior) u 11, de 64 bits.
- [SDK de .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) (elige «SDK», Windows x64; con «Runtime» no basta).
- .NET Framework 4 (ya viene con Windows; solo se usa para el lanzador).
- Conexión a internet la primera vez (el SDK descarga los componentes para publicar).

En PowerShell, desde la carpeta del repositorio:

```powershell
powershell -ExecutionPolicy Bypass -File .\src\build.ps1
```

El script publica el programa, ejecuta la prueba de retrocompatibilidad (si falla, no empaqueta) y deja:

- `dist\Kiri.exe` — ábrelo para usar Kiri (mete tu juego en `dist\Decrypted games`).
- `dist\Kiri-1.1.4.zip` — lo mismo, listo para compartir.

Ojo: volver a compilar **borra y rehace** `dist\bin\Kiri`. Tus proyectos (`dist\output`) no se tocan, pero no uses
`dist` como tu instalación de trabajo sin copia de seguridad.

### Pruebas

No necesitan juegos:

```powershell
dotnet run --project .\src\Tools\CompatCheck -c Release -- .\src\Tests\compat
```
```powershell
dotnet run --project .\src\Tools\ReglasCheck -c Release
```
```powershell
dotnet run --project .\src\Tools\FormatosCheck -c Release
```

Las demás herramientas de `src\Tools` se usan con **copias** de tus propios juegos ([cómo se usan](src/Tools/README.md)).
No subas nunca al repositorio archivos, textos, imágenes ni capturas de juegos. En el código hay pocos comentarios, en inglés y muy sencillos, además de los avisos de licencia y de autoría.

### Estructura

| Carpeta | Qué hay |
|---|---|
| `src/Core` | formatos, compresiones, códecs, proyectos, exportación |
| `src/App` | la interfaz (WPF) |
| `src/Launcher` | el lanzador `Kiri.exe` |
| `src/Data` | [reglas de formatos](src/Data/README-reglas.md) en JSON |
| `src/Tools`, `src/Tests` | comprobaciones y datos de prueba inventados |

### La comunidad puede mantenerlo

Puedes estudiar, cambiar y compartir Kiri según la [licencia](LICENSE). Te pedimos —no es obligatorio— que:

- mantengas el nombre **Kiri**;
- etiquetes a **@Ganyu2404**;
- hagas el fork desde [este repositorio](https://github.com/Ganyu2404/Kiri-Open-Source);
- nos envíes tus cambios con un **Pull Request**, para que salgan las 1.0.1, 1.0.2…

Nosotros seguiremos actualizando Kiri. Lee [CONTRIBUTING.md](CONTRIBUTING.md) antes de enviar cambios.

Lo que sí es obligatorio (lo dice la licencia): conservar el crédito «Kiri 3ds Universal Translator, creado
originalmente por KiriLUL» en el código y en «Acerca de», marcar las versiones modificadas como tales y, si repartes
el programa, ofrecer también su código fuente bajo la misma licencia.

### Cosas que conviene saber

- Usa Kiri **solo con juegos tuyos**, sacados de tu propia consola. Kiri no incluye juegos ni nada de ellos.
  No compartas juegos traducidos completos: tienen derechos de sus autores.
- Los juegos que exporta llevan la línea «Traducido por Kiri & (tu nombre)», y los `.cia`/`.cci` creados llevan
  además una marca de 32 bytes (huella calculada del proyecto y del nombre del traductor, y la fecha).
- Algunas funciones descargan herramientas externas, solo cuando tú lo pides. No forman parte de Kiri y tienen sus
  propias condiciones ([avisos](THIRD-PARTY-NOTICES.md)).
- **Sin garantía**: el programa se da tal cual y lo usas bajo tu responsabilidad.

Dudas: [Issues](https://github.com/Ganyu2404/Kiri-3ds-Universal-Translator/issues) o kiri3ds@gmail.com.

---

## English

Kiri is a Windows program that translates Nintendo 3DS games into any language: it extracts the texts, images,
fonts, sounds and videos from **your own games**, lets you change them and rebuilds the game for the emulator or
your console.

**Open Source 1.0.0** is the first edition with open source code. The program you get by building it is version
**1.1.4** (that is the number shown inside); projects are the same as with the published 1.1.4.

### To use Kiri

- Windows 10 (1607 or later) or 11, 64-bit. No need to install .NET or anything else.
- [Download the latest version](https://github.com/Ganyu2404/Kiri-3ds-Universal-Translator/releases/latest).

### Optional tools and where to get them

They do not come with Kiri. Only some features need them, and each has its own licence.

| Tool | Used for | Download |
|---|---|---|
| FFmpeg | video, audio and subtitles | [ffmpeg.org](https://ffmpeg.org/download.html) or `winget install Gyan.FFmpeg` |
| Mobipeg | encoding Moflex videos | [github.com/quatric/mobipeg](https://github.com/quatric/mobipeg/releases) |
| Azahar | testing the game on your PC | [github.com/azahar-emu/azahar](https://github.com/azahar-emu/azahar/releases) |
| Batch CIA 3DS Decryptor Redux | decrypting your games | [github.com/xxmichibxx](https://github.com/xxmichibxx/Batch-CIA-3DS-Decryptor-Redux/releases) |
| llama.cpp | machine translation on your PC | [github.com/ggml-org/llama.cpp](https://github.com/ggml-org/llama.cpp/releases) |
| Gemma models | machine translation | [huggingface.co/ggml-org](https://huggingface.co/ggml-org) |
| whisper.cpp | auto subtitles | [github.com/ggml-org/whisper.cpp](https://github.com/ggml-org/whisper.cpp/releases) |
| Whisper models | auto subtitles | [huggingface.co/ggerganov/whisper.cpp](https://huggingface.co/ggerganov/whisper.cpp/tree/main) |

### Build from scratch

Only if you want to change the code. You need:

- Windows 10 (1607 or later) or 11, 64-bit.
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (pick "SDK", Windows x64; the "Runtime" is not enough).
- .NET Framework 4 (already part of Windows; used only for the launcher).
- An internet connection the first time (the SDK downloads the publishing components).

In PowerShell, from the repository folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\src\build.ps1
```

The script publishes the program, runs the backwards-compatibility check (no package if it fails) and leaves:

- `dist\Kiri.exe` — run it to use Kiri (put your game in `dist\Decrypted games`).
- `dist\Kiri-1.1.4.zip` — the same, ready to share.

Note: building again **deletes and recreates** `dist\bin\Kiri`. Your projects (`dist\output`) are left alone, but do
not use `dist` as your working installation without a backup.

### Checks

No games needed:

```powershell
dotnet run --project .\src\Tools\CompatCheck -c Release -- .\src\Tests\compat
```
```powershell
dotnet run --project .\src\Tools\ReglasCheck -c Release
```
```powershell
dotnet run --project .\src\Tools\FormatosCheck -c Release
```

The other tools in `src\Tools` are used with **copies** of your own games ([usage](src/Tools/README.md)).
Never commit game files, texts, images or screenshots. The code has a few comments, in simple English, plus the licence and authorship notices; identifiers and
messages are mostly in Spanish.

### The community can maintain it

You may study, change and share Kiri under the [licence](LICENSE). We ask —it is not mandatory— that you:

- keep the name **Kiri**;
- tag **@Ganyu2404**;
- fork from [this repository](https://github.com/Ganyu2404/Kiri-Open-Source);
- send your changes as a **Pull Request**, so that 1.0.1, 1.0.2… can come out.

We will keep updating Kiri. Read [CONTRIBUTING.md](CONTRIBUTING.md) before sending changes.

What is mandatory (the licence says so): keep the credit "Kiri 3ds Universal Translator, creado originalmente por
KiriLUL" in the code and in "About", mark modified versions as such and, if you distribute the program, offer its
source code under the same licence.

### Good to know

- Use Kiri **only with your own games**, dumped from your own console. Kiri includes no games and nothing from them.
  Do not share complete translated games: they are their authors' property.
- Exported games carry the line "Traducido por Kiri & (your name)", and the `.cia`/`.cci` files Kiri builds also
  carry a 32-byte mark (a fingerprint computed from the project and the translator's name, and the date).
- Some features download external tools, only when you ask. They are not part of Kiri and have their own terms
  ([notices](THIRD-PARTY-NOTICES.md)).
- **No warranty**: the program is provided as is and you use it at your own risk.

Questions: [Issues](https://github.com/Ganyu2404/Kiri-3ds-Universal-Translator/issues) or kiri3ds@gmail.com.
