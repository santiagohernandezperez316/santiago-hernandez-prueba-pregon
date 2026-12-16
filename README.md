# Pregón — Registro de prospectos y autorizaciones (corte vertical)

Prueba técnica DS-FS-20261215-7lsp. El asesor registra a quien llama, con sus autorizaciones por finalidad, y consulta a quién puede contactar.

- Decisiones, supuestos y alternativas: [DECISIONES.md](DECISIONES.md)
- Incidente del 1 de diciembre: [INCIDENTE.md](INCIDENTE.md) · Riesgos: [RIESGOS.md](RIESGOS.md) · Extender (finalidad SMS): [GUIA-EXTENSION.md](GUIA-EXTENSION.md)

## Requisitos
- Docker (contenedores Linux) — PostgreSQL 16 para desarrollo y para las pruebas (Testcontainers)
- .NET SDK 10
- Node 24 (interfaz)
- Bash (en Windows: Git Bash) para `test.sh`

## Ejecutar

```bash
# 0. Credenciales de desarrollo local (.env no se versiona; ./test.sh lo crea solo si falta)
cp .env.example .env

# 1. Base de datos (aplica db/schema.sql: roles, tablas, índices, triggers, permisos y seed del enunciado)
docker compose up -d --wait db

# 2. API en http://localhost:5080 (arranca en Development: autenticación opcional)
dotnet run --project backend/src/Pregon.Api   # desde la raíz del repositorio
# o, desde la carpeta backend:
#   cd backend && dotnet run --project src/Pregon.Api

# 3. Interfaz en http://localhost:5173 (otra terminal)
cd frontend && npm ci && npm run dev
```

### Autenticación y entornos

`dotnet run` usa el perfil de `Properties/launchSettings.json`, que fija `ASPNETCORE_ENVIRONMENT=Development`. **Solo en Development** la API puede arrancar con `Auth:Authority` y `Auth:Audience` vacíos, y entonces no exige token (y `asesor_id` queda vacío).

En cualquier otro entorno (Production, Staging, …) exige estas variables y valida el JWT que reenvía el gateway (firma contra el JWKS publicado por la `Authority`, emisor, audiencia y vigencia, con 30 s de tolerancia de reloj):

| Variable | Ejemplo | Para qué |
|---|---|---|
| `Auth__Authority` | `https://sso.pregon.example/realms/asesores` | Emisor del JWT; de ahí se descubren el emisor válido y el JWKS |
| `Auth__Audience` | `pregon-api` | Audiencia que debe traer el token |
| `ConnectionStrings__Pregon` y `PREGON_APP_PASSWORD` | `Host=…;Username=pregon_app` y la contraseña desde el gestor de secretos | Conexión con el rol de la aplicación; si la cadena no trae `Password`, la API usa `PREGON_APP_PASSWORD` y, si tampoco está, no arranca |

Si faltan, la API no arranca y el error es este:

```
Unhandled exception. System.InvalidOperationException: La API no arranca sin autenticación: configure Auth:Authority y Auth:Audience (variables Auth__Authority y Auth__Audience). Solo en Development pueden quedar ambas vacías. Entorno: Production.
```

Configurar solo una de las dos falla igual, también en Development. Para correr el binario compilado sin gateway (prueba de humo, k6), hay que arrancarlo con `ASPNETCORE_ENVIRONMENT=Development`.

En desarrollo, Vite hace de proxy: la interfaz llama a `/api/...` en su mismo origen y Vite lo reenvía a `http://localhost:5080` (`frontend/vite.config.ts`). Así la API no necesita CORS y el escenario es igual al de producción, donde ambas van detrás del mismo gateway.

Para reiniciar la base desde cero (p. ej. tras cambiar `db/schema.sql`): `docker compose down -v && docker compose up -d --wait db`. Un volumen creado con una versión anterior de `schema.sql` (sin los roles) no sirve: hay que recrearlo así.

### Roles de la base de datos

`db/schema.sql` crea dos roles. Ninguna contraseña está versionada: `docker-compose.yml` las toma de `.env` (copia de `.env.example`, ignorado por git) y se detiene con `Falta POSTGRES_PASSWORD - cp .env.example .env` si no existe. La API lee `PREGON_APP_PASSWORD` del mismo `.env`, que carga **solo en Development** (busca `.env` desde su carpeta hacia arriba; las variables de entorno ya definidas tienen prioridad). Las pruebas de integración no usan `.env`: Testcontainers crea un contenedor con contraseñas aleatorias en cada corrida.

| Rol | Para qué | Variable | Cadena de conexión de desarrollo |
|---|---|---|---|
| `postgres` | Superusuario de arranque: solo lo usa el contenedor para ejecutar `schema.sql` | `POSTGRES_PASSWORD` | — |
| `pregon_owner` | Dueño del esquema; corre `schema.sql`, `volumen.sql` y las tareas de administración. **No lo usa la aplicación** | `PREGON_OWNER_PASSWORD` | `Host=localhost;Port=5432;Database=pregon;Username=pregon_owner;Password=<PREGON_OWNER_PASSWORD de .env>` |
| `pregon_app` | La API. No es superusuario ni dueño de nada: `SELECT` en `campana` y `politica`; `SELECT` e `INSERT` en `autorizacion` (sin la columna `recibida_en`, que asigna la BD); `SELECT` y `INSERT`/`UPDATE` solo de las columnas de datos de `prospecto` (no de `contacto_estado`/`contacto_en`); `SELECT, INSERT, UPDATE` en `idempotencia`; `USAGE` solo en `prospecto_id_seq`. Sin `DELETE` ni `TRUNCATE` en ninguna tabla | `PREGON_APP_PASSWORD` | `ConnectionStrings__Pregon` (por defecto, la de `appsettings.json`, sin contraseña) + `PREGON_APP_PASSWORD` |

Si falta alguna de las dos variables, `schema.sql` se detiene con `ERROR: Falta la variable de entorno PREGON_…_PASSWORD`.

## Probar (un solo comando)

```bash
./test.sh
```

Si no existe `.env`, lo crea desde `.env.example`. Requiere Docker en ejecución, los puertos 5080 y 5173 libres y que no exista otro contenedor llamado `pregon-db` (p. ej. de otra copia del repositorio: `docker compose down -v` en esa copia). En orden:

| Etapa | Qué corre |
|---|---|
| Backend | xUnit: unitarias de `Dominio` y del validador (vectores de `casos-validacion.json`) + integración con Testcontainers (PostgreSQL 16 real con el mismo `db/schema.sql`) |
| Frontend: build | `tsc -b` (tipos de la app, de las pruebas y de Playwright) + `vite build` |
| Frontend: Vitest | Validación con los mismos vectores, consistencia de la versión de la política, cliente HTTP (reintentos, timeout, misma clave), formulario (bloqueo de la edición ante una respuesta ambigua) y listado |
| Frontend: Playwright + axe | Chromium, Firefox y Edge (si está instalado), con la API simulada por `page.route`: escaneo WCAG 2.2 AA en tres estados, teclado, fallo de red y almacenamiento |
| Smoke e2e | Levanta la BD (docker compose), compila y arranca la API en Development (sin gateway), y registra desde la pantalla real verificando que aparece enmascarado en el listado |

Comandos sueltos: `dotnet test backend/Pregon.slnx`, `npm --prefix frontend test`, `cd frontend && npx playwright test`.

## Estructura

Monorepo con una carpeta por capa; en la raíz queda lo que usan ambas.

```
backend/                          .NET 10 (dotnet test backend/Pregon.slnx)
  Pregon.slnx
  src/Pregon.Api/
    Features/Prospectos/Registrar/           POST /api/v1/prospectos
    Features/Prospectos/ListarContactables/  GET  /api/v1/campanas/{campana}/prospectos
    Dominio/                      Reglas puras: edad, normalización, enmascarado, hora Colombia
    Infraestructura/              Conexión, carga de .env en Development, encabezados de respuesta, manejo de errores, presupuesto de tiempo, autenticación
  tests/Pregon.Api.Tests/         Dominio/ (unitarias) e Integracion/ (Testcontainers)
frontend/                         React + Vite + TypeScript (npm --prefix frontend test)
  src/
    api/cliente.ts                fetch con timeout, backoff con jitter y cancelación
    validacion/validar.ts         Espejo de RegistrarValidator
    components/                   FormularioRegistro, ResumenErrores, ListadoContactables
  e2e/                            Playwright + axe (API simulada)
  e2e-smoke/                      Prueba de humo contra la API real
db/
  schema.sql                      Única fuente del esquema (roles, permisos, tablas, índices, triggers, seed)
  volumen.sql                     Datos en volumen (1,2 M prospectos / 3,5 M manifestaciones)
  explain-listado.sql             EXPLAIN (ANALYZE, BUFFERS) del listado
  reconciliacion.sql              Discrepancias entre la proyección de contacto y el historial (como pregon_owner)
perf/                             k6: comun.js (operaciones), listado.js, registro.js y mixto.js
casos-validacion.json             Vectores de validación compartidos por xUnit y Vitest
docker-compose.yml                PostgreSQL 16 para desarrollo (contraseñas desde .env)
.env.example                      Credenciales de ejemplo para desarrollo local (cp .env.example .env; .env no se versiona)
test.sh                           Todas las pruebas con un solo comando
```

## API

### POST /api/v1/prospectos
Encabezado obligatorio `Idempotency-Key` (máx. 100 caracteres; el cliente usa un UUID).

```json
{
  "campana": "NAV-2026",
  "nombreCompleto": "María Fernanda Ríos Gómez",
  "correo": "mfrios@correo.com",
  "celular": "3209988776",
  "fechaNacimiento": "1994-08-21",
  "finalidades": { "CONTACTO": true, "CORREO": false },
  "versionPolitica": "PT-2026-03"
}
```

| Status | Cuándo | Cuerpo |
|---|---|---|
| 201 | Prospecto nuevo | `{ "id": "P-1004", "campana": "NAV-2026", "contactable": true }` |
| 200 | Prospecto existente (mismo correo normalizado): se actualizan nombre, celular, fecha de nacimiento y campaña de origen | igual |
| 422 | Datos inválidos, un error por campo | `{ "errores": [ { "campo", "codigo", "mensaje" } ] }` |
| 400 | Falta `Idempotency-Key` | `{ "errores": [ { "campo": "Idempotency-Key", "codigo": "REQUERIDO", … } ] }` |
| 400 | Cuerpo vacío, JSON ilegible o raíz que no es un objeto | `{ "errores": [ { "campo": "cuerpo", "codigo": "FORMATO", … } ] }` |
| 400 | Un campo con un tipo inválido (p. ej. `"CONTACTO": "si"`, `"fechaNacimiento": 19940821`) | `{ "errores": [ { "campo": "finalidades.CONTACTO", "codigo": "FORMATO", … } ] }` (el campo es la ruta JSON) |
| 415 | `Content-Type` distinto de `application/json` | `{ "errores": [ { "campo": "cuerpo", "codigo": "FORMATO", … } ] }` |
| 409 | Misma `Idempotency-Key` con otros datos | `{ "errores": [...] }` |
| 500 | Error inesperado del servidor | `{ "errores": [ { "campo": null, "codigo": "ERROR_INTERNO", "mensaje": "…" } ] }` (mensaje fijo, sin detalles técnicos ni datos personales) |

Repetir una `Idempotency-Key` con el mismo cuerpo devuelve exactamente la misma respuesta (status y bytes) sin crear manifestaciones nuevas.

Nombre y correo se normalizan igual en ambas capas: forma NFC y se recortan solo el espacio y el tabulador ASCII de los extremos; el correo, además, en minúsculas. Campos y códigos de error (`campo` → `codigo`):

| campo | códigos |
|---|---|
| `campana` | `REQUERIDO`, `NO_EXISTE` |
| `nombreCompleto` | `REQUERIDO`, `LONGITUD` (máx. 120), `FORMATO` (caracteres de control o invisibles: categorías Unicode Cc y Cf) |
| `correo` | `REQUERIDO`, `LONGITUD` (máx. 254), `FORMATO` (incluye caracteres Cc y Cf) |
| `celular` | `REQUERIDO`, `FORMATO` (`^3[0-9]{9}$`) |
| `fechaNacimiento` | `REQUERIDO`, `FORMATO` (AAAA-MM-DD; el año 0000 no existe), `FECHA_FUTURA`, `MENOR_DE_EDAD`, `FUERA_DE_RANGO` (más de 120 años cumplidos) |
| `finalidades.CONTACTO`, `finalidades.CORREO` | `REQUERIDO` (booleano explícito) |
| `versionPolitica` | `REQUERIDO`, `VERSION_NO_VIGENTE` |

Cada registro exitoso crea exactamente una manifestación por finalidad (`true` → OTORGADA, `false` → NO_OTORGADA), canal `CENTRO_CONTACTO`, con la hora de la BD (`recibida_en` = `clock_timestamp()`; se rechaza cualquier fecha posterior a la hora de la BD).

### GET /api/v1/campanas/{campana}/prospectos?cursor={cursor}
Prospectos contactables (última manifestación de CONTACTO = OTORGADA) cuya campaña de origen es `{campana}`, del más reciente al más antiguo por fecha de esa autorización (`contacto_en DESC, id DESC`), 50 por página.

```json
{
  "items": [
    { "id": "P-1003", "nombreCompleto": "Luisa Ocampo Restrepo", "correo": "l•••••@correo.com",
      "celular": "••••••4567", "fechaAutorizacionContacto": "2026-09-02T09:05:00-05:00" }
  ],
  "siguienteCursor": null
}
```

- Primera página: sin `cursor`. Siguiente: `?cursor=<siguienteCursor>`. `siguienteCursor: null` = última página.
- Paginación keyset (sin `OFFSET` ni `count(*)`); el cursor es opaco.
- 404 si la campaña no existe; 400 si el cursor no es válido.
- Correo y celular salen enmascarados desde el servidor.
- `fechaAutorizacionContacto` va en hora de Colombia con precisión de segundos; el cursor conserva internamente los microsegundos.
- 500: el mismo cuerpo `ERROR_INTERNO` del registro.

Todas las respuestas, incluidos los errores, llevan `Cache-Control: no-store` y `X-Content-Type-Options: nosniff`; Kestrel no envía el encabezado `Server`.

### Configuración (`backend/src/Pregon.Api/appsettings.json`, sobreescribible por variables de entorno)

| Clave | Valor por defecto | Para qué |
|---|---|---|
| `ConnectionStrings:Pregon` | localhost:5432, usuario `pregon_app`, pool 20, espera de conexión y de comando de 2 s; sin contraseña | BD |
| `PREGON_APP_PASSWORD` | ninguno (en desarrollo, de `.env`) | Contraseña de `pregon_app` cuando la cadena no la trae; sin ella la API no arranca |
| `Api:PresupuestoSegundos` | `5` | Tiempo máximo de una petición; al agotarse responde 504 `TIEMPO_AGOTADO` y cancela lo que esté en curso en la BD |
| `Politica:VersionVigente` | `PT-2026-03` | Versión vigente de la política. Debe existir en la tabla `politica`: si no, la API no arranca (D-36) |
| `Auth:Authority` / `Auth:Audience` | vacíos (solo válidos en Development) | Validación del JWT del gateway contra su JWKS; obligatorios fuera de Development (ver "Autenticación y entornos") |

## Manifestaciones fuera de orden y reconciliación

Rige la última manifestación por `recibida_en` (glosario). `recibida_en` la asigna la BD. Si llega una de CONTACTO con fecha anterior a la vigente (p. ej. una carga de `pregon_owner` con fecha explícita), no cambia la proyección y queda registrada en `manifestacion_fuera_de_orden` para que cumplimiento la revise (D-34, R-02):

```bash
docker compose exec -T db psql -U pregon_owner -d pregon -c "SELECT * FROM manifestacion_fuera_de_orden ORDER BY detectada_en DESC"
```

`db/reconciliacion.sql` compara la proyección (`prospecto.contacto_estado`/`contacto_en`) con la última manifestación de CONTACTO del historial y lista las discrepancias; en una base consistente no devuelve filas:

```bash
docker compose exec -T db psql -U pregon_owner -d pregon -f /db/reconciliacion.sql
```

## Rendimiento del listado con volumen

Carga (`db/volumen.sql`) en Docker Desktop sobre Windows 11, PostgreSQL 16-alpine:

```bash
docker compose exec -T db psql -U pregon_owner -d pregon -f /db/volumen.sql
docker compose exec -T db psql -U pregon_app -d pregon -f /db/explain-listado.sql
```

(En Git Bash anteponer `MSYS_NO_PATHCONV=1` para que no reescriba la ruta `/db/...`.)

| Paso | Filas | Tiempo |
|---|---|---|
| Prospectos NAV-2026 | 1.200.000 | 18,8 s |
| Prospectos VERANO-26 | 9.200 | 0,14 s |
| Primera manifestación (CONTACTO + CORREO) | 2.418.400 | 66,1 s |
| Segunda manifestación de CONTACTO (re-otorgamientos y revocaciones) | 1.104.000 | 30,1 s |
| Proyección en bloque (`DISTINCT ON`) | 1.209.200 | 27,9 s |
| `VACUUM ANALYZE` | — | 2,0 s |
| **Total** | | **≈ 2 min 25 s** |

Resultado: NAV-2026 con 1.200.000 prospectos (1.030.285 contactables) y 3.504.000 manifestaciones; VERANO-26 con 9.202 prospectos y 18.405 manifestaciones (incluye el seed).

`EXPLAIN (ANALYZE, BUFFERS)` de la consulta del listado (la misma de `ListarHandler.cs`). En `db/explain-listado.sql` los `OFFSET` solo sirven para obtener el cursor de una página profunda; la API nunca usa `OFFSET`:

**Página 1**
```
Limit  (cost=0.42..7.83 rows=51 width=75) (actual time=0.038..0.246 rows=51 loops=1)
  Buffers: shared hit=17 read=37
  ->  Index Scan using ix_prospecto_contactables on prospecto  (cost=0.42..149149.45 rows=1027430 width=75) (actual time=0.037..0.242 rows=51 loops=1)
        Index Cond: (campana_origen = 'NAV-2026'::text)
        Buffers: shared hit=17 read=37
Planning Time: 0.683 ms
Execution Time: 0.279 ms
```

**Página 380** (posición 18.950, la misma profundidad que tardó 6.214 ms con `OFFSET` en la línea 22 del incidente)
```
Limit  (cost=0.42..8.03 rows=51 width=75) (actual time=0.020..0.265 rows=51 loops=1)
  Buffers: shared hit=21 read=33
  ->  Index Scan using ix_prospecto_contactables on prospecto  (cost=0.42..150391.71 rows=1009130 width=75) (actual time=0.020..0.261 rows=51 loops=1)
        Index Cond: ((campana_origen = 'NAV-2026'::text) AND (ROW(contacto_en, id) < ROW('2026-12-13 20:10:07+00'::timestamp with time zone, 174753)))
        Buffers: shared hit=21 read=33
Planning Time: 0.066 ms
Execution Time: 0.311 ms
```

**Última página** (posición ≈ 1.030.000)
```
Limit  (cost=0.42..84.10 rows=51 width=75) (actual time=0.033..0.165 rows=30 loops=1)
  Buffers: shared hit=14 read=19
  ->  Index Scan using ix_prospecto_contactables on prospecto  (cost=0.42..16838.04 rows=10262 width=75) (actual time=0.033..0.163 rows=30 loops=1)
        Index Cond: ((campana_origen = 'NAV-2026'::text) AND (ROW(contacto_en, id) < ROW('2026-12-01 05:05:48+00'::timestamp with time zone, 1252292)))
        Buffers: shared hit=14 read=19
Planning Time: 0.041 ms
Execution Time: 0.203 ms
```

Lectura: las tres páginas son un `Index Scan` del índice parcial con la comparación de tupla dentro de `Index Cond`, sin `Sort` y leyendo ~35–55 bloques. El costo no depende de la profundidad ni del tamaño de la campaña: es O(tamaño de página). Por eso medir con este volumen extrapola a campañas mayores sin cambio en el plan.

## Rendimiento con k6

Medido en un portátil (Windows 11, Docker Desktop) con la BD cargada con `db/volumen.sql` (NAV-2026: 1,2 M prospectos, 1,03 M contactables, 3,5 M manifestaciones) y la API compilada en Release. Es la campaña del tamaño exigido, así que **no hay que extrapolar por volumen**.

**La medición es local:** k6 (en Docker, `grafana/k6`), la API y PostgreSQL corren en el mismo equipo. k6 llega a la API por `host.docker.internal`, un salto local dentro del mismo equipo. **No hay gateway, ni TLS, ni latencia de red real**, y el hardware no es el de producción.

**Cómo extrapolo al entorno real:** p95 real ≈ p95 medido + latencia del gateway (autenticación del JWT y enrutamiento) + ida y vuelta de red entre el centro de contacto y el centro de datos. En la API, el tiempo de la consulta es ~0,3 ms (`EXPLAIN`) y casi todo lo demás es costo fijo por petición (conexión del pool, serialización), que no crece con la campaña ni con la profundidad de la página. Con un p95 medido de ~6–12 ms en el listado quedan **más de 280 ms de margen** frente a los 300 ms: aun sumando, por ejemplo, 50–100 ms de gateway y red, o una BD varias veces más lenta, el objetivo se cumple. Lo que la medición local **no** puede confirmar es el comportamiento del gateway real; por eso propongo repetir estos escenarios contra el entorno de pruebas detrás del gateway, con los mismos umbrales como compuerta de despliegue.

```bash
docker compose up -d --wait db
docker compose exec -T db psql -U pregon_owner -d pregon -f /db/volumen.sql
dotnet build backend/src/Pregon.Api -c Release -o .smoke/api && (cd .smoke/api && ASPNETCORE_ENVIRONMENT=Development dotnet Pregon.Api.dll --urls http://localhost:5080)
docker run --rm -v "$PWD/perf:/perf" -e API_URL=http://host.docker.internal:5080 grafana/k6 run /perf/listado.js
docker run --rm -v "$PWD/perf:/perf" -e API_URL=http://host.docker.internal:5080 grafana/k6 run /perf/registro.js
docker run --rm -v "$PWD/perf:/perf" -e API_URL=http://host.docker.internal:5080 grafana/k6 run /perf/mixto.js
```

(En Git Bash usar `MSYS_NO_PATHCONV=1` y `$(pwd -W)` en lugar de `$PWD`.) Variables opcionales: `DURACION` (60s), `TASA_POR_SEGUNDO` (48), `VUS` (140), `PAUSA_SEGUNDOS` (1), `PROPORCION_PRIMERA_PAGINA` (0,1), `PROPORCION_REREGISTROS` (0,2), `VERSION_POLITICA` (`PT-2026-03`), `FECHA_DESDE`/`FECHA_HASTA` (rango de fechas de `volumen.sql`).

Los escenarios (`perf/comun.js` tiene las dos operaciones):

- **Listado:** llegada constante de 48 peticiones/s (2.880 por minuto, el pico del incidente, línea 16). El 10 % pide la página 1 y el 90 % una página **aleatoria en todo el rango**: un cursor construido con una fecha al azar entre el primer y el último `contacto_en` del volumen (mismo formato que el de la API, `base64url("microsegundos|id")`), así que cada petición cae en una zona distinta del índice: primeras, intermedias y últimas páginas.
- **Registro:** 140 usuarios virtuales (los 140 asesores del turno, línea 07), cada uno registra y espera 1 s. El 80 % son prospectos nuevos (201) y el 20 % **re-registros** de prospectos del volumen (`nav<n>@volumen.test`), que van por el camino del upsert (`ON CONFLICT DO UPDATE`, 200) y pueden coincidir dos asesores con la misma persona.
- **Mixto:** los dos anteriores al mismo tiempo durante 60 s.
- **Frío:** el listado durante 30 s justo después de vaciar la caché de páginas del sistema operativo de la VM de Docker (`docker run --rm --privileged --pid=host alpine sh -c 'sync && echo 3 > /proc/sys/vm/drop_caches'`, que en este equipo funcionó), reiniciar PostgreSQL (`docker compose restart db`, que vacía `shared_buffers`) y reiniciar la API (pool vacío).

| Escenario | Peticiones | p50 | p95 | p99 | Máx. | Umbral p95 | Errores |
|---|---|---|---|---|---|---|---|
| Listado (caliente) | 2.880 | 4,63 ms | **9,36 ms** | 13,11 ms | 452 ms | ≤ 300 ms ✅ | 0 % |
| Listado (frío) | 1.441 | 4,84 ms | **11,73 ms** | 17,08 ms | 293 ms | ≤ 300 ms ✅ | 0 % |
| Registro, todos | 8.260 (137/s) | 12,50 ms | **23,79 ms** | 413 ms | 683 ms | ≤ 500 ms ✅ | 0 % |
| — nuevos (201) | | 12,15 ms | 23,58 ms | 414 ms | 683 ms | ≤ 500 ms ✅ | |
| — re-registros (200) | | 13,89 ms | 23,99 ms | 410 ms | 434 ms | ≤ 500 ms ✅ | |
| Mixto: listado | ≈ 2.880 | 3,85 ms | **6,21 ms** | 10,21 ms | 54 ms | ≤ 300 ms ✅ | 0 % |
| Mixto: registro, todos | ≈ 8.400 (11.281 peticiones en total) | 10,70 ms | **20,40 ms** | 38,66 ms | 72 ms | ≤ 500 ms ✅ | 0 % |
| — nuevos (201) | | 10,51 ms | 20,02 ms | 39,10 ms | 72 ms | ≤ 500 ms ✅ | |
| — re-registros (200) | | 11,44 ms | 21,90 ms | 36,09 ms | 58 ms | ≤ 500 ms ✅ | |

Checks al 100 % en todos los escenarios (status esperado, `Cache-Control: no-store`; en el registro, 201 si es nuevo y 200 si es re-registro). Lectura:
- El frío solo sube el p95 del listado de ~9 a ~12 ms: cada página son ~35–55 bloques del índice parcial (ver `EXPLAIN`), que se leen rápido aun desde disco.
- En el registro aislado, el p99 (~410 ms) y el máximo son mucho mayores que en el mixto (~39 ms). Lo atribuyo, **sin haberlo aislado**, a la ráfaga inicial: los 140 usuarios arrancan a la vez contra un pool que todavía tiene que abrir sus 20 conexiones; en el mixto el pool ya venía caliente de la corrida anterior. Aun así el p95 queda en ~24 ms.
- Los re-registros (upsert sobre filas existentes, con su bloqueo de fila y el trigger de proyección) cuestan ~1–2 ms más que los nuevos.

Los resúmenes de k6 (`--summary-export`) de las corridas de esta tabla están versionados en `perf/resultados/`: `caliente-listado.json`, `frio-listado.json`, `caliente-registro.json` y `caliente-mixto.json`. Las corridas nuevas que se escriban ahí con otro nombre quedan ignoradas por git.
