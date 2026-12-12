# Componentes de terceros / Third-party components

Kiri se publica bajo GPL-3.0 (ver `LICENSE`). Estas partes vienen de otros proyectos y conservan sus avisos.
Kiri is released under GPL-3.0 (see `LICENSE`). These parts come from other projects and keep their notices.

## Código en el repositorio / Code in this repository

| Archivo (`src/Core/Turnabout.Core/`) | Procede de / Comes from | Copyright | Licencia / Licence |
|---|---|---|---|
| `G7221Tables.cs` | [FFmpeg](https://ffmpeg.org) `libavcodec/siren.c` (tablas / tables) | 2012 Youness Alaoui, 2018 Paul B Mahol, 2019 Lynne | LGPL-2.1-or-later |
| `S14s.cs` | FFmpeg `libavcodec/siren.c` (referencia / reference) | idem | LGPL-2.1-or-later |
| `Hca.cs`, `HcaEncoder.cs` | FFmpeg `libavcodec/hcadec.c`, `hca_data.h`, `libavformat/hca.c` | FFmpeg authors; 2020 Paul B Mahol | LGPL-2.1-or-later |
| `Moflex.cs` | FFmpeg `libavformat/moflex.c` | 2015-2016 Florian Nouwt, 2017 Adib Surani, 2020 Paul B Mahol | LGPL-2.1-or-later |
| `Moflex.cs` | [Mobipeg](https://github.com/quatric/mobipeg) `libavformat/moflexenc.c` | 2026 quatric | LGPL-2.1-or-later |
| `MoflexTrack.cs` | FFmpeg `libavcodec/fastaudio.c`, `adpcm.c`; Mobipeg `moflexenc.c` | los anteriores / as above | LGPL-2.1-or-later |

Texto de la licencia / Licence text: [`licenses/LGPL-2.1.txt`](licenses/LGPL-2.1.txt) (en la descarga / in the download: `bin/licenses`).
Las tablas de G.722.1 (Siren7/Siren14) son las del estándar ITU-T G.722.1. / The G.722.1 tables are those of
the ITU-T standard.

## Recursos / Assets

| Recurso | Licencia / Licence |
|---|---|
| Letra **Nunito** (`src/App/fonts/`), © The Nunito Project Authors | SIL Open Font License 1.1: [`licenses/Nunito-OFL.txt`](licenses/Nunito-OFL.txt) |
| Icono, logotipo, banner e iconos de la interfaz / icon, logo, banner and UI icons | propios de Kiri / Kiri's own (GPL-3.0) |

## Incluido en el programa compilado / Included in the built program

La publicación autocontenida incluye el entorno **.NET** y **WPF** (© .NET Foundation and Contributors, licencia
MIT, ver abajo) y componentes redistribuibles de Microsoft, con sus propias condiciones
(<https://github.com/dotnet/core/blob/main/license-information-windows.md>).
The self-contained build includes .NET and WPF (MIT, below) and Microsoft redistributable components under
their own terms. See additional permission 3 in `LICENSE`.

```
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Programas que NO se incluyen / Programs NOT included

Kiri puede descargar, si el usuario lo pide, herramientas externas (Azahar, Batch CIA 3DS Decryptor Redux,
FFmpeg, llama.cpp y modelos de traducción, Mobipeg, whisper.cpp y modelos de voz). No forman parte de este
repositorio ni de Kiri y cada una tiene sus propias condiciones.
Kiri can download external tools when the user asks for them. They are not part of this repository or of Kiri,
and each has its own terms.

Kiri no tiene relación con Nintendo ni con los fabricantes de los juegos. / Kiri is not affiliated with
Nintendo or any game publisher.
