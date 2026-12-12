# Contribuir / Contributing

## Español

1. **Retrocompatibilidad obligatoria.** Todo proyecto `.tsproj` de versiones anteriores tiene que abrirse siempre,
   sin perder ni mover una sola traducción. Pasa `CompatCheck` antes de enviar nada; si cambias el formato, añade
   migración con copia de seguridad y una prueba nueva.
2. **Lo aprendido sirve para todos los juegos.** Un arreglo para un juego debe escribirse de forma general (formato,
   detector o [regla](src/Data/README-reglas.md)), sin romper los demás.
3. **Solo código que puedas ceder.** Nada copiado o traducido de proyectos con licencia incompatible con GPL-3.0.
   Si usas código compatible, dilo en el propio archivo (autor, origen y licencia) y en `THIRD-PARTY-NOTICES.md`.
4. **Nada de juegos en el repositorio**: ni archivos, ni textos, ni imágenes, ni capturas, ni claves. Las pruebas
   usan datos inventados.
5. **Sin datos personales** en el código (rutas de tu PC, correos, claves).
6. Los textos de la interfaz se escriben en español con `Tr.T`/`Tr.F` y su traducción va en
   `src/Core/Strings-en.tsv`.

Al enviar un Pull Request aceptas que tu aportación se publique con la licencia del proyecto (`LICENSE`, incluidos
sus términos adicionales).

## English

1. **Backwards compatibility is mandatory.** Every `.tsproj` project from earlier versions must always open, without
   losing or moving a single translation. Run `CompatCheck` before sending anything; if you change the format, add a
   migration with a backup and a new check.
2. **Lessons apply to all games.** A fix for one game must be written in a general way (format, detector or
   [rule](src/Data/README-reglas.md)) without breaking the others.
3. **Only code you are allowed to give.** Nothing copied or translated from projects whose licence is incompatible
   with GPL-3.0. If you use compatible code, say so in the file itself (author, origin, licence) and in
   `THIRD-PARTY-NOTICES.md`.
4. **No game content in the repository**: no files, texts, images, screenshots or keys. Checks use made-up data.
5. **No personal data** in the code (paths from your PC, emails, keys).
6. Interface texts are written in Spanish with `Tr.T`/`Tr.F`; their translation goes in `src/Core/Strings-en.tsv`.

By sending a Pull Request you agree that your contribution is published under the project licence (`LICENSE`,
including its additional terms).
