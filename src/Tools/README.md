# Herramientas / Tools

Se ejecutan con `dotnet run --project src\Tools\<nombre> -c Release -- <argumentos>`. Usa siempre **copias** de tus
propios juegos y carpetas de trabajo nuevas: algunas borran y vuelven a crear subcarpetas dentro de la carpeta de trabajo.

Run them with `dotnet run --project src\Tools\<name> -c Release -- <arguments>`. Always use **copies** of your own games
and fresh work folders: some tools delete and recreate subfolders inside the work folder.

| Herramienta / Tool | Argumentos / Arguments |
|---|---|
| `CompatCheck` | `<fixtures>` · `--make-fixture <proyecto/project> <destino/target>` |
| `ReglasCheck` | (sin argumentos / none) |
| `FormatosCheck` | `[romfs]` |
| `AnalizaJuego` | `<trabajo/work> <copia/copy .cia\|.cci\|romfs> [--e2e]` |
| `AudioCheck` | `--survey <juego/game> <trabajo/work>` · `--hca <file.hca> …` · `--project <juego/game> <trabajo/work>` · `--s14s <carpeta de voces/voice folder> <trabajo/work>` · `--acb <carpeta/folder>` |
| `GeneralCheck` | `<trabajo/work> <juego/game.cci> [...]` |
| `UsmCheck` | `<carpeta con .usm / folder with .usm> [trabajo/work] [romfs]` |

`AnalizaJuego` necesita en la carpeta de trabajo `tools\` con ctrtool, decrypt, makerom y seeddb (copias).
`AnalizaJuego` expects a `tools\` folder with copies of ctrtool, decrypt, makerom and seeddb inside the work folder.
