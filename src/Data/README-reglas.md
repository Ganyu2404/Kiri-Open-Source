# Reglas de formatos de Kiri

Las reglas son **archivos JSON con solo datos** (nunca código ejecutable). Kiri las lee al arrancar de:

1. `bin\Data\formatos\*.json` — las del paquete (se copian desde `src\Data\formatos` con `build.ps1`).
2. `bin\Data\formatos-usuario\*.json` — las del usuario y las que Kiri aprende (ganan si repiten un `id`).

Así se amplía el soporte sin recompilar el `.exe`. Un archivo puede tener una regla (objeto) o varias (lista).
Una regla rota, con un campo desconocido o incoherente **se descarta** y el error queda en `RuleEngine.Errors`; nunca tira la app.
Una regla que encaja pero no se lee bien con los datos reales simplemente no abre el archivo.

Código: `Core\Turnabout.Core\Rules\` (`RuleEngine` carga/detecta/abre, `RuleMessages` lee y reescribe, `RuleText` codificación y códigos de control, `RuleMatch` detección, `RuleLearner` prototipo de aprendizaje).
Enganche: `Messages.Looks/Open` prueban las reglas **después** del código por formato (la migración es gradual).
Prueba: `dotnet run --project src\Tools\ReglasCheck` (datos sintéticos; compara con el código antiguo).

## Esquema (schema 1)

```jsonc
{
  "schema": 1,                       // obligatorio, de momento 1
  "id": "we2014-mensajes-zlib",      // único; el de usuario sustituye al del paquete
  "name": "Texto para personas",
  "status": "stable",                // stable = probada con datos reales · draft = sin comprobar · proposed = la propuso Kiri
  "game": "juego/archivo donde se vio", "notes": "lo aprendido, en prosa",
  "writable": true,                  // false = solo lectura

  "match": {                         // detección barata (al menos magic, checks, ext o path_regex)
    "magic":  [ { "at": 0, "hex": "00??0100" } ],            // «??» = cualquier byte
    "checks": [ { "at": 4, "type": "u32", "equals_to": "file_size" } ],   // también "min"/"max"; tipos u8 u16 u32 u16be u32be
    "ext": [".msg"], "path_regex": "dt01/005\\d\\d",         // solo si quien llama conoce el nombre
    "min_size": 40
  },

  "wrap": {                          // envoltura comprimida (opcional)
    "header": 32,                    // bytes que se copian tal cual antes del flujo
    "compression": "zlib",           // zlib | lz10 | lz11 (reutilizan Zlib/Lz de Core)
    "packed_size":   { "at": 4, "type": "u32" },   // se comprueba (= tamaño − header) y se reescribe
    "unpacked_size": { "at": 8, "type": "u32" },
    "unpacked_min": 16, "unpacked_max": 268435456
  },

  "layout": { "type": "…" },         // ver abajo
  "text": { … }                      // ver abajo
}
```

### `layout.type`

**`bundle_records`** — paquete de bloques, cada uno con tabla de registros (id, bytes, caracteres, desplazamiento) y cadenas con nulo.
`bundle_count_at`, `bundle_offsets_at` (8), `bundle_max_count`, `block_align` (16) y `block`: `header`, `magic_hex`, `size_fields`
(posiciones de la cabecera donde va el tamaño del cuerpo), `count_at`, `group_at`, `table_at`, `stride`, `id_at`, `bytes_at`, `chars_at` (−1 = no hay),
`offset_at` (relativo al cuerpo). Al guardar rehace tablas, tamaños y alineaciones; ids y grupo se conservan.

**`fixed_table`** — registros de ancho fijo con el texto en un campo con relleno de ceros: `start`, `stride`, `text_at`, `width`,
y el número de registros con `count`, `count_field` o, si no, `(tamaño − start) / (stride + tail_per_record)`.
Los registros vacíos se omiten. Al guardar escribe en el sitio (máximo `width` − terminador) y avisa si no cabe.
Varios textos por registro: `columns: [ { "text_at": 4, "width": 40 }, { "text_at": 44, "width": 172 } ]` (sustituye a `text_at`/`width`;
las secciones salen en orden registro a registro, columna a columna). `exact_size: true` exige `start + n × (stride + tail) == tamaño del archivo`
(así una tabla «u32 = nº de registros + registros» se detecta sin magia y sin falsos positivos; ver `bs7j-tablas-registros.json`).

**`offset_table`** — tabla de punteros u32 a cadenas con terminador: `table_field` o `table_at`, `offset_count` (campo) o `count`,
`offset_base`, `zero_is_empty`, `size_field` (tamaño total, se reescribe), `pad_to`. Al guardar reescribe las cadenas seguidas tras la tabla
(solo válido si tras la tabla no hay nada más; si no, `writable:false`).

### `text`

```jsonc
"text": {
  "encoding": "utf-8",               // utf-8 | utf-16le | utf-16be | shift-jis | latin1 | ascii (estrictas: bytes inválidos = no encaja)
  "newline_crlf": true,              // \n del juego se ve como CRLF en Textos
  "escape_lt": false,                // «<» se ve «<LT>»
  "controls": [                      // códigos de control del juego → marcadores <[tag]> o <[tag:args]>
    { "code": 17, "tag": "11", "args": "c[0-9a-f]{8}|[a-z]{2}" },
    { "code": 13, "tag": "0d" }
  ]
}
```

**`record_strings`** — tabla de registros (offset + longitud) a textos SIN terminador (la longitud manda): `table_field`/`table_at`,
`offset_count`/`count`, `stride`, `offset_at`, `length_at`, `length_unit` (chars|bytes), `mirror_length_at` (otros campos que repiten la longitud),
`align`, `write_terminator`, `tail_pointer` (campo que apunta a un «cierre» tras los textos que se conserva), `size_field`.

**`table_chain`** — tablas «u32 n + n registros de `stride` bytes» una tras otra hasta el final exacto del archivo: `tables: [ { "stride": 320, "columns": [ {"text_at":4,"width":40} ] }, … ]` (una tabla puede no tener columnas). Un campo que empieza por 0xCD/0xFE es memoria sin inicializar: vacío; dentro de un texto, 0xCD/0xFE también acaban la cadena.

**`data`** — no lee textos: clasifica como «datos, sin textos» los archivos de un juego (`match.games` y `match.path_regex` obligatorios) con la etiqueta `name` de la regla. El explorador los saca de «Desconocido»/«Detectado automáticamente».

## Niveles, prioridad y gestión (RuleStore)
- **Incluidas** (`bin\Data\formatos`, vienen con Kiri) y **aprendidas** (`bin\Data\formatos-usuario`). Una aprendida con el mismo `id` sustituye a la incluida.
- `priority` (entero, mayor = antes), `match.games` (lista de TitleID: la regla solo se usa en esos juegos; `Project` fija `RuleEngine.ActiveGame`).
- **Reglas de un juego** (`match.games` + `match.path_regex`): sin proyecto abierto (TitleID desconocido) NO se aplican nunca; con proyecto, el índice del proyecto
  (`Project.BuildIndex`) lee los archivos cuyo nombre encaja con su `path_regex` (`RuleEngine.WantsFile`) y, si la regla los abre (`RuleEngine.OpensForGame`),
  los lista en Textos. Las reglas generales (sin `games`) siguen sin tocar el índice, para no cambiar las claves de los proyectos antiguos.
- Desactivar/activar cualquier regla (`RuleStore.SetEnabled`, se recuerda en `estado.json`), borrar aprendidas, **exportar** (`Export`) e **importar** (`Import`: valida cada regla; las válidas pasan a aprendidas).
- Propuestas **pendientes** (`formatos-usuario\pendientes`): al analizar un juego, `Explorer` ofrece (`RuleStore.Offer`) una regla por cada archivo desconocido con textos, con su
  `confidence` (0-1; más textos, más cobertura y campo de tamaño la suben; las de solo lectura la bajan). `RuleStore.Pending()` las lista por confianza;
  `Confirm(id)` (un clic) las convierte en aprendidas para siempre; `Reject(id)` las descarta. Hasta confirmar no se usan.
- El explorador etiqueta los archivos que abre una regla como «Regla de formato: …».
- Límites: archivos > 128 MB no se prueban con reglas; la detección por magia es O(reglas) y no lee más allá de la cabecera hasta que una regla encaja.

## Qué NO está (todavía) en reglas
Contenedores con tabla de entradas (CPK, SARC, XFSA…), imágenes, audio y fuentes siguen en código: los contenedores ya los
abre Kiri y las reglas actúan sobre los **archivos de mensajes** que salen de ellos. Siguiente paso previsto: `layout.type = "container"`
(tabla de entradas: nombre, offset, tamaño, alineación) reutilizando `Container`.

## Aprender (`RuleLearner`)
Ante un archivo que ninguna regla abre, `RuleLearner.Propose` propone una regla: tabla «u32 nº de registros» (la del detector estructural),
`fixed_table` (cadenas a distancia fija) u `offset_table` (tabla de punteros contiguos, solo lectura). Cada propuesta se **prueba con el propio
intérprete** (se lee y, sin cambios, se reescribe idéntica) y se guarda como pendiente con una vista previa de sus textos (`preview`).
En la app: **Explorar → pestaña «Reglas»**: propuestas pendientes con vista previa y Confirmar/Rechazar, reglas confirmadas (activar,
borrar), exportar e importar. Solo lo confirmado se guarda en `formatos-usuario`.

## Detector estructural genérico (`StructuralTables`, cualquier juego)
Tablas «u32 nº de registros [+ u32 ancho] + registros de ancho fijo» con campos UTF-8 rellenos de 0 (o 0xCD/0xFE), sin saber nada del juego.
- Firma estricta: el tamaño cuadra exactamente y **todos** los registros respetan cada columna.
- Confianza **alta** (≥8 registros, ≥12 textos legibles y ≥8 distintos, ≥85 % legibles, parte con frases o japonés): sus textos se añaden solos.
- Confianza **media**: solo se propone (pestaña «Reglas»).
- Solo **añade** textos, detrás de los ya detectados y sin solapar (las claves de proyectos anteriores no cambian); nunca en `code.bin`
  ni en archivos con punteros. Cada texto se edita en su campo, sin mover nada.
- Las reglas `fixed_table` confirmadas por la persona (sin envoltura) se aplican igual, en cualquier juego.
- Las reglas `status: "draft"` (nunca probadas con datos reales) solo abren un archivo si sale ≥8 textos y ≥80 % legibles.
- Medición: `dotnet run --project Tools/GeneralCheck -- <carpeta_trabajo> <juego> […]` (solo lectura).

### Límites
No cubre SJIS/UTF-16 ni columnas no alineadas a 4; las reglas `offset_table` o envueltas confirmadas no alimentan la detección en otros
juegos; `table_chain` con anchos por tabla y las etiquetas `data` siguen atadas a su juego.
