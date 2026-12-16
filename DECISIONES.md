# Registro de decisiones — DS-FS-20261215-7lsp
Inicio: 18:50 · Fin de la Parte 1: 19:11 · Fin: 19:48

La reclutadora indicó que el plazo era de entrega; la versión inicial quedó a la hora de Fin y después incorporé correcciones a partir de revisiones independientes (ver sección de correcciones).

## Supuestos
| # | Supuesto | Por qué lo asumí | Qué cambiaría si es falso |
|---|---|---|---|
| S-01 | La identidad del titular es el correo normalizado (NFC, sin espacios ni tabuladores ASCII en los extremos y en minúsculas; un correo con caracteres Cc o Cf se rechaza). | El enunciado identifica a María por su correo (con espacios y mayúsculas distintas) como la misma P-1001. | Si la misma persona usa otro correo queda duplicada: habría que usar una clave compuesta o una verificación por celular + fecha de nacimiento. |
| S-02 | P-1002 no existe en los datos: es un hueco de la secuencia. El `setval` deja el siguiente id en 1004. | Los datos de ejemplo saltan de P-1001 a P-1003. | Si P-1002 existiera (p. ej. borrado lógico), habría que cargarlo en el seed. |
| S-03 | "Del más reciente al más antiguo" se refiere a la fecha de la última autorización de CONTACTO (`contacto_en DESC, id DESC`). | Es la fecha que se muestra en el listado (`fechaAutorizacionContacto`) y la que hace a alguien contactable. | Si fuera la fecha de registro, el índice parcial cambiaría a `(campana_origen, actualizado_en DESC, id DESC)`. |
| S-04 | El tamaño de página es fijo en 50; no se expone un parámetro `tamano`. | El enunciado fija 50 por página; un tamaño libre permite pedir páginas enormes. | Agregar `tamano` con tope máximo validado. |
| S-05 | Una finalidad desconocida en el cuerpo (p. ej. `SMS`) se ignora. | Solo existen CONTACTO y CORREO en este corte. | Validarla como error 422 o agregarla (ver GUIA-EXTENSION.md). |
| S-06 | `recibida_en` la asigna la BD (`clock_timestamp()`); ninguna manifestación puede tener fecha posterior a la hora de la BD, sin margen: con margen, otro escritor (`pregon_owner`, la línea de privacidad) podría insertar una OTORGADA unos minutos en el futuro que anularía para siempre una revocación posterior. Una de CONTACTO con fecha anterior a la vigente (p. ej. una carga de `pregon_owner` con fecha explícita) no cambia la proyección; queda registrada en `manifestacion_fuera_de_orden` para que cumplimiento la revise (D-34). | El glosario dice que para cada finalidad rige la última manifestación, y la fecha de una manifestación es la hora en que la compañía la recibió (`recibida_en`): un solo reloj (el de la BD) la hace comparable entre escritores. | Si rigiera el orden de inserción, se quitaría la guarda de fecha del trigger; si una REVOCADA debiera ganar siempre, la guarda cambiaría para ese estado (alternativas en D-34). |
| S-07 | La retención de la tabla de idempotencia (24 h) se documenta pero no se implementa la purga. | Fuera del alcance de un corte de 120 min. | Agregar un job de purga por `creado_en`. |
| S-08 | "Una campaña típica, como VERANO-26, tiene 18.400" se refiere a manifestaciones: VERANO-26 ≈ 9.200 prospectos con 2 manifestaciones cada uno. Factor frente a NAV-2026: ≈185× (3,4 M / 18.400); si fueran prospectos sería ≈64× (1,18 M / 18.400). | La frase del enunciado es ambigua; la cifra de NAV-2026 que la precede habla de prospectos y de manifestaciones. Elegí manifestaciones porque es la unidad que cuentan los informes a la SIC y la que crece en cada registro. | Con prospectos, `db/volumen.sql` cargaría 18.400 prospectos en VERANO-26 (≈36.800 manifestaciones). La conclusión de INCIDENTE.md no cambia: el costo depende del tamaño de la campaña con cualquiera de los dos factores. |
| S-09 | Una fecha de nacimiento que da más de 120 años cumplidos es un error de digitación (`FUERA_DE_RANGO`). Años de cuatro cifras menores que 100 (`0050`) son fechas válidas del calendario y caen en ese tope; el año `0000` no existe (`FORMATO`). Agregado después de la entrega inicial. | El enunciado solo fija la mayoría de edad; sin tope, `1800-01-01` o `0050-01-01` pasaban, y el cliente (por la conversión de `Date.UTC` de años 0–99 a 19xx) y el servidor no coincidían. 120 años está por encima de cualquier persona viva registrada. | Si negocio fija otro tope, se cambia `Edad.Maxima` (C#) y `EDAD_MAXIMA` (TS) y los vectores de 120/121 años. |
| S-10 | Agregar una finalidad (p. ej. SMS, GUIA-EXTENSION.md) exige una versión nueva de la política que la describa. | El titular autoriza las finalidades que describe el texto que acepta; una finalidad que el texto no menciona no se puede autorizar con él. Sin confirmar con cumplimiento. | Si cumplimiento acepta la finalidad con la versión vigente, la guía se salta el paso 2 (versión en los tres lugares) y el seed de `politica`. |
| S-11 | Una finalidad nueva no cambia la definición de "contactable", que sigue siendo la última manifestación de CONTACTO. | El glosario define contactable solo por CONTACTO, y CONTACTO ya cubre llamadas y WhatsApp. Sin confirmar con negocio. | Habría que proyectar la finalidad nueva (columna y trigger), revisar el índice parcial del listado y su prueba de carga. |
| S-12 | Los prospectos existentes no reciben manifestaciones de una finalidad nueva: no se crean manifestaciones retroactivas con ningún estado. | Cada manifestación es la prueba de algo que el titular decidió (glosario) y los informes a la SIC las cuentan; inventarlas sería falsear la prueba. | Si cumplimiento exigiera un estado inicial explícito, tendría que ser un estado distinto de los del titular (p. ej. "SIN_MANIFESTACION") y no una fila en `autorizacion`. |

## Decisiones

### D-01 Esquema en SQL plano como única fuente, sin migraciones EF
- **Tema:** datos
- **Contexto:** El esquema necesita un índice parcial, dos triggers (append-only y proyección), CHECKs y un seed con fechas exactas. Lo usan docker-compose (initdb) y las pruebas (Testcontainers).
- **Alternativas consideradas:** (a) Migraciones de EF Core: versionado automático, pero el índice parcial y los triggers terminan como `migrationBuilder.Sql(...)`, es decir, SQL escondido en C# y dos lugares donde mirar. (b) Herramienta de migraciones (Flyway/DbUp): buena para evolución en producción, pero es una pieza más para un solo corte. (c) Un `schema.sql` plano.
- **Decisión:** `db/schema.sql` plano, montado en `/docker-entrypoint-initdb.d` y ejecutado por Testcontainers.
- **Por qué:** una sola fuente de verdad, legible de corrido, que corre igual en desarrollo y en pruebas. Lo que importa aquí (índice parcial, triggers) es SQL puro.
- **Consecuencias y trade-offs:** no hay versionado incremental: para evolucionar en producción habría que adoptar DbUp/Flyway con este archivo como línea base. Cambiar el esquema en dev exige `docker compose down -v`.
- **Dónde se ve:** `db/schema.sql`, `docker-compose.yml`.

### D-02 Tabla `autorizacion` append-only: privilegios mínimos más trigger
- **Tema:** datos | seguridad
- **Contexto:** Las manifestaciones son la prueba ante la SIC: no se modifican ni se borran, y cada manifestación es exactamente un registro. La versión original de esta decisión se apoyaba solo en el trigger y la API se conectaba con el superusuario del contenedor, que podía saltárselo con `SET session_replication_role = replica` o `ALTER TABLE … DISABLE TRIGGER` (verificado en la revisión). Corregida después de la entrega inicial.
- **Alternativas consideradas:** (a) Confiar en el código de la aplicación: no protege contra otro sistema (línea de privacidad) ni contra un `UPDATE` manual. (b) Solo trigger `BEFORE UPDATE OR DELETE` + `BEFORE TRUNCATE`: protege contra errores, pero no contra quien es dueño de la tabla o superusuario. (c) Solo privilegios (`REVOKE`): protege a la aplicación, pero no al dueño. (d) Ambos: dos roles creados por `schema.sql`, más el trigger como segunda barrera.
- **Decisión:** (d). `pregon_owner` es dueño del esquema y de todos los objetos, y corre `schema.sql` (tras la creación de los roles) y `volumen.sql`. `pregon_app` (la API) es `NOSUPERUSER`, no es dueño de nada, y solo tiene `SELECT` en `campana`/`politica`, `SELECT` e `INSERT` sin la columna `recibida_en` en `autorizacion`, `SELECT` e `INSERT`/`UPDATE` de las columnas de datos de `prospecto` (no de `contacto_estado` ni `contacto_en`), `SELECT, INSERT, UPDATE` en `idempotencia` y `USAGE` solo en `prospecto_id_seq` (las columnas identity de `autorizacion` y `manifestacion_fuera_de_orden` no lo necesitan); ningún `DELETE` ni `TRUNCATE`. `REVOKE ALL ON SCHEMA public FROM PUBLIC` y `USAGE` explícito para `pregon_app`, que no puede crear objetos. Las funciones de los triggers son `SECURITY DEFINER` de `pregon_owner` con `search_path = public, pg_temp`, así el trigger de proyección puede actualizar columnas que la aplicación no puede tocar, sin abrir una vía de escalamiento por `search_path`. Las contraseñas se leen del entorno (`\getenv`); `schema.sql` falla si faltan.
- **Por qué:** con `pregon_app`, `UPDATE`/`DELETE`/`TRUNCATE` sobre `autorizacion`, `SET session_replication_role`, `ALTER TABLE … DISABLE TRIGGER`, el `UPDATE` de la proyección y `CREATE TABLE` fallan con `insufficient_privilege` (pruebas en `PrivilegiosTests`); la regla vive en la BD y aplica a cualquier cliente.
- **Consecuencias y trade-offs:** `pregon_owner` **sigue pudiendo** deshabilitar los triggers (es el dueño): es una credencial de administración, que en producción vive en el gestor de secretos, con acceso auditado y nunca la usa la aplicación (R-01). Como evidencia forense adicional quedan como mejora futura `pgaudit` (registro de DDL y de sentencias del dueño) o una cadena de hashes por manifestación (cada fila guarda el hash de la anterior, así una alteración se detecta). El rol de la línea de privacidad (otro sistema) debe crearse con los mismos privilegios que `pregon_app` sobre `autorizacion`. No se revoca `TEMP` de la base: los objetos temporales viven solo en la sesión y no afectan el esquema. Un volumen de desarrollo anterior hay que recrearlo (`docker compose down -v`). Las correcciones se hacen insertando una nueva manifestación, nunca editando.
- **Dónde se ve:** `db/schema.sql` (roles, `GRANT`/`REVOKE`, `fn_autorizacion_inmutable`, `trg_autorizacion_append_only`, `trg_autorizacion_no_truncate`), `docker-compose.yml`, `appsettings.json`, `backend/tests/.../PrivilegiosTests.cs`, `PostgresFixture.cs`.

### D-03 Proyección `contacto_estado`/`contacto_en` mantenida por trigger AFTER INSERT
- **Tema:** rendimiento | datos
- **Contexto:** "Contactable" = la última manifestación de CONTACTO está OTORGADA. Calcularlo con una subconsulta correlacionada por fila fue la causa raíz del incidente (líneas 03, 22, 29 y 30 del log). Las revocaciones las inserta otro sistema.
- **Alternativas consideradas:** (a) Subconsulta correlacionada / `LATERAL`: siempre correcta, pero recorre el historial de 1,2 M prospectos por petición. (b) Vista materializada: el refresco es por lotes y una revocación quedaría visible tarde (riesgo legal: llamar a quien revocó). (c) Actualizar la proyección desde la API: no se entera de las revocaciones que inserta la línea de privacidad. (d) Trigger `AFTER INSERT` en `autorizacion`.
- **Decisión:** (d), con guarda de fecha (`NEW.recibida_en >= contacto_en`) para que una manifestación tardía con fecha anterior no pise la vigente (supuesto S-06).
- **Por qué:** se actualiza en la misma transacción del INSERT, sin importar qué sistema inserte, y convierte el listado en un recorrido de índice.
- **Consecuencias y trade-offs:** cada INSERT de CONTACTO bloquea la fila de `prospecto` (`SELECT … FOR UPDATE`) y la actualiza, o registra la anomalía si llega fuera de orden (D-34); el bloqueo es corto. La proyección es estado derivado: si alguien deshabilita el trigger, queda desincronizada; `db/reconciliacion.sql` lo detecta y se puede recalcular con un `UPDATE ... FROM (SELECT DISTINCT ON ...)`, como en `db/volumen.sql`.
- **Dónde se ve:** `db/schema.sql` (`fn_autorizacion_proyeccion`, `trg_autorizacion_proyeccion`, `manifestacion_fuera_de_orden`), `db/reconciliacion.sql`.

### D-04 Índice parcial para el listado de contactables
- **Tema:** rendimiento
- **Contexto:** El listado filtra por campaña y contactable y ordena por `contacto_en DESC, id DESC`, con p95 ≤ 300 ms en cualquier página con 1,2 M prospectos.
- **Alternativas consideradas:** (a) Índice completo `(campana_origen, contacto_estado, contacto_en DESC, id DESC)`: también sirve, pero incluye a los no contactables. (b) Índice parcial `(campana_origen, contacto_en DESC, id DESC) WHERE contacto_estado = 'OTORGADA'`.
- **Decisión:** (b).
- **Por qué:** el índice contiene exactamente las filas que se listan, en el orden en que se listan: con keyset, cada página es un `Index Scan` de 51 entradas, sin `Sort`.
- **Consecuencias y trade-offs:** la consulta debe repetir literalmente `contacto_estado = 'OTORGADA'` para que el planner use el índice. Cambiar el orden del listado implica cambiar el índice.
- **Dónde se ve:** `db/schema.sql` (`ix_prospecto_contactables`).

### D-05 Identidad del titular por correo normalizado con restricción UNIQUE
- **Tema:** datos
- **Contexto:** Una persona se registra una sola vez; dos asesores pueden registrarla a la vez. María llega como `"  MFRios@Correo.com "` y debe resolver a P-1001.
- **Alternativas consideradas:** (a) Buscar y luego insertar desde la aplicación: condición de carrera entre dos asesores. (b) Índice único sobre `lower(btrim(correo))` guardando el correo original: conserva lo digitado, pero obliga a repetir la expresión en cada consulta. (c) Guardar solo `correo_normalizado` con UNIQUE + `CHECK` de que ya viene normalizado, y registrar con `INSERT ... ON CONFLICT`.
- **Decisión:** (c).
- **Por qué:** la BD resuelve la concurrencia de forma atómica y la columna es directamente la clave natural.
- **Consecuencias y trade-offs:** no se conserva la capitalización original del correo (irrelevante para contactar). La misma persona con otro correo queda duplicada (supuesto S-01).
- **Dónde se ve:** `db/schema.sql` (`uq_prospecto_correo`, `ck_prospecto_correo_normalizado`).

### D-06 IDs públicos `P-<n>` derivados de una secuencia
- **Tema:** diseño
- **Contexto:** El marcador llama con el id del prospecto; los datos de ejemplo usan P-1001 y P-1003.
- **Alternativas consideradas:** (a) UUID: no enumerables, pero no coinciden con el formato existente que usa el marcador. (b) Columna texto `codigo` aparte: dos identificadores que mantener. (c) `bigint` de una secuencia que arranca en 1001, formateado como `P-<n>` solo en la API.
- **Decisión:** (c).
- **Por qué:** coincide con el formato del marcador, y el `bigint` sirve directamente como desempate del keyset.
- **Consecuencias y trade-offs:** los ids son enumerables; se mitiga porque la API exige autenticación del gateway y el listado ya va enmascarado. P-1002 es un hueco (S-02). La secuencia tendrá más huecos: `INSERT ... ON CONFLICT` evalúa `nextval` aunque termine en UPDATE (cada re-registro consume un número); es aceptable porque el id solo debe ser único, no consecutivo.
- **Dónde se ve:** `db/schema.sql` (`prospecto_id_seq`), formateo en la API.

### D-07 .NET 10 + Minimal API en un solo proyecto con Vertical Slice
- **Tema:** stack | arquitectura
- **Contexto:** Un corte vertical: 2 endpoints y 2 entidades, en 120 minutos, que otro debe poder extender.
- **Alternativas consideradas:** (a) Clean Architecture con 4 proyectos (Domain/Application/Infrastructure/Api): separa capas, pero son proyectos e interfaces sin un segundo consumidor. (b) Controllers MVC: más ceremonia para 2 endpoints. (c) Un proyecto con Minimal APIs organizado por feature (`Features/Prospectos/<Caso>`) y reglas puras en `Dominio/`.
- **Decisión:** (c), sobre .NET 10 (LTS). Sin MediatR ni repositorios genéricos: cada slice tiene su endpoint y su handler concreto.
- **Por qué:** todo lo que cambia junto (endpoint, request, validación, SQL) está junto; un junior agrega una finalidad tocando una carpeta y `Dominio/`.
- **Consecuencias y trade-offs:** si el sistema crece mucho, habrá que extraer piezas compartidas; hoy no hay nada que compartir que lo justifique.
- **Dónde se ve:** `backend/src/Pregon.Api/`.

### D-08 Dapper + Npgsql, sin EF Core
- **Tema:** stack | datos
- **Contexto:** El incidente fue de SQL (subconsulta correlacionada, `count(*)`, `OFFSET`). Las consultas clave son `INSERT ... ON CONFLICT ... RETURNING (xmax = 0)`, keyset con comparación de tuplas `(contacto_en, id) < (@en, @id)` e idempotencia en la misma transacción.
- **Alternativas consideradas:** (a) EF Core completo: LINQ no expresa bien el upsert ni la comparación de tuplas y el SQL generado queda fuera de la vista. (b) EF Core solo para mapeo + `SqlQuery`: casi todo sería SQL crudo y EF quedaría sin uso real, con su costo de configuración. (c) Dapper + Npgsql.
- **Decisión:** (c).
- **Por qué:** control explícito de cada consulta, que es justamente lo que falló en el incidente; el SQL que se revisa es el SQL que corre.
- **Consecuencias y trade-offs:** sin change tracking ni migraciones (el esquema es SQL plano, D-01); el mapeo de columnas es manual (alias en el SELECT).
- **Dónde se ve:** `backend/src/Pregon.Api/Features/**/*Handler.cs`, `Infraestructura/Configuracion.cs`.

### D-09 Pruebas de integración: un contenedor por ejecución + base por prueba desde plantilla
- **Tema:** pruebas
- **Contexto:** Las pruebas modifican el seed (María pasa a NAV-2026, revocaciones). Deben ser independientes y correr contra PostgreSQL real (triggers, índice parcial, ON CONFLICT).
- **Alternativas consideradas:** (a) Un contenedor por prueba: aislamiento total, pero varios segundos por prueba. (b) Base compartida con datos únicos por prueba: rápido, pero el seed queda contaminado y el orden importa. (c) Un contenedor, `schema.sql` aplicado una vez a `pregon_plantilla` y `CREATE DATABASE ... TEMPLATE` por prueba.
- **Decisión:** (c).
- **Por qué:** cada prueba arranca del seed exacto del enunciado en milisegundos, y el esquema probado es el mismo archivo que usa docker-compose.
- **Consecuencias y trade-offs:** requiere Docker para `dotnet test`; las pruebas de integración corren en serie (una colección xUnit). Cada prueba recibe tres cadenas de conexión a su base: la del superusuario `postgres` (para preparar o romper datos a propósito), la de `pregon_app` (la que usa la API, D-02) y la de `pregon_owner`; los roles son del clúster, así que `schema.sql` los crea una sola vez y la plantilla ya tiene los permisos.
- **Dónde se ve:** `backend/tests/Pregon.Api.Tests/Integracion/PostgresFixture.cs`, `IntegracionBase.cs`.

### D-10 "Hoy" con TimeProvider y hora de Colombia con respaldo a offset fijo
- **Tema:** diseño | pruebas
- **Contexto:** La mayoría de edad se evalúa en la fecha del registro en hora de Colombia; las pruebas necesitan fijar "hoy" (Julián: 2026-12-15). Los contenedores Linux mínimos pueden no traer tzdata.
- **Alternativas consideradas:** (a) `DateTime.Now`: no se puede probar y depende de la zona del servidor. (b) Offset fijo -05:00 siempre: correcto hoy, pero oculta la intención. (c) `TimeProvider` inyectado + `TimeZoneInfo` "America/Bogota", con respaldo a -05:00 si no resuelve.
- **Decisión:** (c). En pruebas se usa `FakeTimeProvider`.
- **Por qué:** Colombia no tiene horario de verano, así que el respaldo es exacto; y la fecha de recepción (`recibida_en`) la asigna la BD (D-34), no este reloj.
- **Consecuencias y trade-offs:** si Colombia adoptara horario de verano, el respaldo sería incorrecto en entornos sin tzdata (mitigación: instalar tzdata en la imagen).
- **Dónde se ve:** `backend/src/Pregon.Api/Dominio/HoraColombia.cs`, `backend/tests/.../IntegracionBase.cs`.

### D-11 Pool y timeouts escalonados de adentro hacia afuera: BD 2 s < API 5 s < cliente 8 s
- **Tema:** rendimiento | operación
- **Contexto:** En el incidente, el pool de 20 se agotó y las solicitudes esperaron 30 s por una conexión (línea 18); subir el pool a 60 empeoró la CPU (líneas 25-27); el cliente abandonaba a los 10 s mientras el servidor seguía trabajando (líneas 12 y 15). La versión original de esta decisión ponía el cliente (8 s) por debajo del gateway (15 s) y la suma de esperas de la API (conexión 5 s + comandos de 5 s) por encima del cliente: repetía el amplificador que señala INCIDENTE.md. Corregida después de la entrega inicial.
- **Alternativas consideradas:** (a) Valores por defecto de Npgsql (espera de conexión 15 s, comando 30 s) y sin presupuesto en la API: el servidor trabaja para clientes que ya se fueron. (b) Pool más grande: más consultas concurrentes compitiendo por la misma CPU. (c) Solo timeouts de Npgsql: acotan cada sentencia, pero no la petición (el registro tiene seis sentencias). (d) Escalonar de adentro hacia afuera: `Timeout=2` (espera de conexión) y `Command Timeout=2` en Npgsql, presupuesto total de la API de 5 s con `RequestTimeouts`, cliente de 8 s por intento, y la cancelación (`HttpContext.RequestAborted`) propagada a cada comando de Dapper (`CommandDefinition` con `cancellationToken`) y a la transacción del registro.
- **Decisión:** (d). Cuando se agota la espera de la BD o el presupuesto de la API, la respuesta es **504** con `{ "errores": [ { "campo": null, "codigo": "TIEMPO_AGOTADO", "mensaje": "…" } ] }` y `no-store`. El presupuesto es configurable (`Api:PresupuestoSegundos`).
- **Por qué:** cada capa se rinde antes que la que la espera (la BD antes que la API, la API antes que el navegador), así nadie trabaja para una respuesta que nadie espera: si el navegador cancela, Npgsql cancela el comando en PostgreSQL (prueba `Peticion_cancelada_por_el_cliente_cancela_el_comando_en_la_BD`). Con consultas por índice (D-04) 20 conexiones sobran: a 48 peticiones/s y ~5 ms por petición hay ~0,25 conexiones ocupadas en promedio (ley de Little).
- **Por qué es seguro reintentar un POST tras un 504:** todo el registro (reserva de la `Idempotency-Key`, upsert del prospecto, manifestaciones y respuesta guardada) va en **una sola transacción**. Si el presupuesto se agota antes del `COMMIT`, la cancelación aborta la transacción y no queda nada: ni manifestaciones ni la fila de idempotencia (prueba `Registro_que_agota_el_presupuesto_a_mitad_de_la_transaccion_no_deja_nada_y_el_reintento_registra_una_vez`). Si se agota después del `COMMIT` pero antes de escribir la respuesta, la fila de idempotencia ya tiene el status y el cuerpo, y el reintento con la **misma** clave devuelve esa respuesta sin insertar nada. En ambos casos el reintento deja exactamente un juego de manifestaciones.
- **Consecuencias y trade-offs:** ante una degradación real se ven errores rápidos en vez de esperas largas; el cliente reintenta los 504 con backoff y jitter (máx. 3 intentos, D-27), así que una degradación sostenida aún multiplica hasta ×3 la carga del listado (acotado y espaciado, no inmediato como en el incidente). El gateway no lo controlamos: su espera debe quedar **entre** el presupuesto de la API y el timeout del cliente (p. ej. 6–7 s); con los 15 s actuales, el navegador abandona primero (riesgo R-12). `RequestTimeouts` no aplica con un depurador adjunto (comportamiento de ASP.NET Core).
- **Dónde se ve:** `backend/src/Pregon.Api/appsettings.json`, `Infraestructura/Presupuesto.cs`, `Infraestructura/ManejoErrores.cs`, `frontend/src/api/cliente.ts` (`POLITICA_POR_DEFECTO`), pruebas `TimeoutsTests` y `PresupuestoTests`.

### D-12 `Cache-Control: no-store` y `X-Content-Type-Options: nosniff` en todas las respuestas, sin encabezado `Server`
- **Tema:** seguridad
- **Contexto:** Los equipos se comparten entre turnos y está prohibido guardar datos personales en la caché del navegador.
- **Alternativas consideradas:** (a) Encabezado solo en los endpoints con datos personales: fácil de olvidar en uno nuevo. (b) Middleware global.
- **Decisión:** (b), más un manejador global de excepciones (`UseExceptionHandler`) que responde 500 con `{ "errores": [ { "campo": null, "codigo": "ERROR_INTERNO", "mensaje": "…" } ] }` y fija `no-store` él mismo. El mismo middleware agrega `X-Content-Type-Options: nosniff`, y Kestrel no envía `Server` (`AddServerHeader = false`), para no anunciar la tecnología del servidor.
- **Por qué:** es seguro por defecto, incluido cualquier endpoint futuro y las respuestas de error. Sin el manejador, Kestrel respondía los 500 sin cuerpo y sin `Cache-Control` (verificado deteniendo la BD).
- **Consecuencias y trade-offs:** nada de la API se cachea (no hay nada que convenga cachear en este corte). El cuerpo del 500 es un mensaje fijo: no incluye el mensaje de la excepción, SQL ni datos de la solicitud; el detalle queda solo en el log del servidor (Npgsql no incluye valores de parámetros en sus mensajes).
- **Dónde se ve:** `backend/src/Pregon.Api/Infraestructura/Configuracion.cs` (`UseEncabezadosDeRespuesta`), `Program.cs` (`ConfigureKestrel`), `Infraestructura/ManejoErrores.cs`, pruebas `ErroresTests`, `Toda_respuesta_lleva_no_store_y_nosniff`, `Kestrel_no_envia_el_encabezado_Server` y `*_lleva_no_store`.

### D-13 Validador escrito a mano, espejo del de TypeScript, con vectores compartidos
- **Tema:** patrón | pruebas
- **Contexto:** La validación debe ser coherente en cliente y servidor, y debo poder demostrarlo.
- **Alternativas consideradas:** (a) FluentValidation en el servidor y otra librería (zod) en el cliente: dos DSL distintos, más difícil mostrar que son equivalentes. (b) Generar el validador del cliente desde un esquema (JSON Schema/OpenAPI): no expresa bien la mayoría de edad ni el 29 de febrero, y agrega tooling. (c) Una función escrita a mano en cada capa, con los mismos campos, el mismo orden de reglas y los mismos códigos, probadas ambas con `casos-validacion.json`.
- **Decisión:** (c). Un error por campo (la primera regla que falla). La existencia de la campaña la verifica el handler (`soloServidor` en los vectores).
- **Por qué:** se lee de corrido, no tiene dependencias y el archivo de vectores es la especificación ejecutable que comparten xUnit y Vitest.
- **Consecuencias y trade-offs:** una regla nueva se escribe dos veces; los vectores detectan si una capa se queda atrás, pero solo en los casos que contienen. El regex del celular usa `[0-9]` y no `\d` (en .NET `\d` acepta dígitos Unicode; hay un vector con dígitos arábigos). La revisión encontró una divergencia que los vectores no cubrían: en TypeScript `Date.UTC` convierte los años 0–99 en 1900–1999, así que `0050-01-01` daba `FORMATO` en el cliente y era válida en el servidor. Se corrigió después de la entrega inicial: el cliente arma la fecha con `setUTCFullYear` (sin esa conversión) y rechaza el año 0, como `DateOnly`; ambas capas aplican el tope de 120 años (S-09, `FUERA_DE_RANGO`), y los vectores cubren `0000`, `0001`, `0050`, 120 y 121 años. La última ronda encontró otra: `string.Trim` y `\s` de .NET no tratan igual que `trim` y `\s` de JavaScript los espacios y caracteres invisibles (un nombre con U+0085 era válido en el cliente y 422 en el servidor; un correo con BOM creaba en el servidor una identidad distinta). Regla única en ambas capas (`Normalizacion.Texto`, `normalizarTexto`): NFC, recortar solo espacio y tabulador ASCII, y `FORMATO` si el nombre o el correo contienen caracteres de las categorías Cc o Cf; cuatro vectores lo cubren.
- **Dónde se ve:** `backend/src/Pregon.Api/Features/Prospectos/Registrar/RegistrarValidator.cs`, `frontend/src/validacion/validar.ts` (`leerFecha`), `casos-validacion.json`, `backend/tests/.../Dominio/ReglasTests.cs`, `frontend/src/validacion/validar.test.ts`.

### D-14 Edad por comparación de (mes, día): el 29 de febrero cumple el 1 de marzo
- **Tema:** diseño
- **Contexto:** "18 años cumplidos en la fecha del registro". Luisa nació el 29 de febrero.
- **Alternativas consideradas:** (a) `nacimiento.AddYears(18) <= hoy`: .NET lleva el 29-feb al 28-feb, así que quien nació el 29-feb sería mayor un día antes. (b) Restar años y descontar uno si (mes, día) de hoy es anterior al de nacimiento.
- **Decisión:** (b): en años no bisiestos se cumplen años el 1 de marzo.
- **Por qué:** es el criterio conservador (nunca se acepta a alguien antes de cumplir) y se implementa igual en C# y TypeScript.
- **Consecuencias y trade-offs:** si el área legal define el 28 de febrero, se cambia una comparación en cada capa y dos vectores.
- **Dónde se ve:** `backend/src/Pregon.Api/Dominio/Reglas.cs` (`Edad`), vectores "29 de febrero".

### D-15 Campos del request como texto/nullable; 422 por regla, 400 solo si el JSON es ilegible
- **Tema:** diseño
- **Contexto:** El contrato pide 422 con un error por campo; las finalidades deben ser booleanos explícitos.
- **Alternativas consideradas:** (a) Tipos fuertes (`DateOnly`, `bool`): una fecha mal escrita o una finalidad ausente rompe la deserialización (400 sin campo) o se vuelve `false` en silencio. (b) `string?` y `bool?`, y la validación decide.
- **Decisión:** (b). Lo que no es una regla de negocio responde 400 con el mismo formato `{ "errores": [...] }`: cuerpo vacío, JSON ilegible o raíz que no es objeto → `campo: "cuerpo"`, `codigo: "FORMATO"`; un tipo incompatible (p. ej. `"CONTACTO": "si"`) → el campo es la ruta JSON (`finalidades.CONTACTO`), `codigo: "FORMATO"`. Un `Content-Type` que no es JSON responde 415 con `campo: "cuerpo"`. El endpoint lee el cuerpo él mismo (`JsonDocument` y luego `Deserialize`) en vez de usar `[FromBody]`, cuyo 400 sale sin cuerpo.
- **Por qué:** una finalidad ausente nunca se interpreta como "no otorgada" (sería registrar una manifestación que el titular no hizo); y el cliente recibe siempre el mismo formato de error, con el campo cuando se puede saber.
- **Consecuencias y trade-offs:** el handler trabaja con `RegistroValido`, el resultado tipado de la validación. Leer el cuerpo a mano son ~40 líneas en el endpoint; a cambio, separar "no es JSON" (parseo) de "tipo inválido" (deserialización) es explícito y probado. Un 400 no consume la `Idempotency-Key`.
- **Dónde se ve:** `RegistrarRequest.cs`, `RegistrarValidator.cs`, `RegistrarEndpoint.cs` (`LeerCuerpo`), pruebas `Cuerpo_ilegible_*`, `*_tipo_*`, `Cuerpo_que_no_es_json_responde_415_*`.

### D-16 Idempotencia con `Idempotency-Key` obligatorio, en la misma transacción del registro
- **Tema:** patrón | datos
- **Contexto:** La red del centro de contacto se corta varias veces por turno; el cliente reintenta. Cada manifestación debe ser exactamente un registro (los informes a la SIC cuentan manifestaciones): un reintento no puede duplicarlas.
- **Alternativas consideradas:** (a) Sin clave, deduplicar por (correo, ventana de tiempo): heurístico, y descarta re-registros legítimos. (b) Caché en memoria/Redis de claves: no es atómica con el INSERT; si el proceso cae entre ambos, se duplica o se pierde. (c) Tabla `idempotencia` con PK en la clave, reservada con `INSERT ... ON CONFLICT DO NOTHING` y completada con la respuesta en la misma transacción.
- **Decisión:** (c). Sin encabezado → 400. Misma clave y mismo cuerpo (hash SHA-256) → se devuelve el mismo status y los mismos bytes (la columna es `text`, no `jsonb`, porque `jsonb` reformatea). Misma clave con otro cuerpo → 409. Los 422 no se guardan (la clave queda libre). La clave se busca **antes** de validar: si ya tiene respuesta guardada con el mismo hash, se devuelve aunque las reglas hayan cambiado entre el envío y el reintento (p. ej. un despliegue que cambia `Politica:VersionVigente`, R-08); validar primero respondía 422 a un registro ya confirmado y el cliente, al liberar la clave, podía duplicar manifestaciones. Cuesta una consulta por clave en cada registro, incluidos los inválidos.
- **Por qué:** la PK serializa dos peticiones concurrentes con la misma clave (la segunda espera al commit de la primera), y como todo está en una transacción, o queda el registro con su respuesta o no queda nada.
- **Consecuencias y trade-offs:** una fila por registro exitoso; la purga por antigüedad queda pendiente (S-07). La clave la genera el cliente (`crypto.randomUUID`).
- **Dónde se ve:** `RegistrarHandler.cs` (método `Handle`: el `INSERT INTO idempotencia … ON CONFLICT (clave) DO NOTHING` al inicio de la transacción y el `UPDATE idempotencia SET status, respuesta` antes del `COMMIT`), `db/schema.sql` (`idempotencia`), pruebas `Misma_clave_dos_veces_crea_un_solo_juego_de_manifestaciones`, `Reintento_con_la_misma_clave_devuelve_la_respuesta_guardada_aunque_cambie_la_version_vigente`, `Misma_clave_en_paralelo_crea_un_solo_juego_de_manifestaciones`, `Misma_clave_con_otros_datos_responde_409` y `Registro_que_agota_el_presupuesto_a_mitad_de_la_transaccion_no_deja_nada_y_el_reintento_registra_una_vez`.

### D-17 Upsert con `ON CONFLICT ... RETURNING (xmax = 0)` para distinguir 201 de 200
- **Tema:** datos | patrón
- **Contexto:** Nuevo → 201, existente → 200 (actualiza nombre, celular, fecha de nacimiento y campaña de origen), sin condiciones de carrera entre asesores.
- **Alternativas consideradas:** (a) `SELECT` y luego `INSERT`/`UPDATE`: carrera entre dos asesores (el segundo INSERT viola la UNIQUE). (b) `INSERT` y capturar la violación de unicidad para hacer `UPDATE`: funciona, pero aborta la transacción en PostgreSQL (requiere savepoint). (c) `INSERT ... ON CONFLICT DO UPDATE ... RETURNING id, (xmax = 0)`.
- **Decisión:** (c).
- **Por qué:** una sola sentencia atómica; `xmax = 0` solo es verdadero en la fila recién insertada.
- **Consecuencias y trade-offs:** `xmax` es un detalle interno de PostgreSQL (estable y muy usado, pero no estándar SQL); consume `nextval` también en el UPDATE (ver D-06).
- **Dónde se ve:** `RegistrarHandler.cs` (método `Handle`, sentencia `INSERT INTO prospecto … ON CONFLICT (correo_normalizado) DO UPDATE … RETURNING id, (xmax = 0)`), prueba `Dos_asesores_registran_a_la_misma_persona_a_la_vez_sin_duplicar`.

### D-18 Paginación keyset con cursor opaco, sin OFFSET ni count(*)
- **Tema:** rendimiento | diseño
- **Contexto:** p95 ≤ 300 ms en cualquier página con 1,2 M prospectos. En el incidente, `count(*)` tardó 9,8 s (línea 03) y la página 380 con `OFFSET 18950` 6,2 s (línea 22).
- **Alternativas consideradas:** (a) `OFFSET`/`LIMIT` con `pagina` y `total`: el costo crece con la página y el `count(*)` recorre toda la campaña en cada petición. (b) Keyset con parámetros visibles (`?despuesDe=fecha&id=`): funciona, pero acopla al cliente al orden interno. (c) Keyset con cursor opaco (base64url de `microsegundos|id`) y `siguienteCursor` en la respuesta.
- **Decisión:** (c). Se leen 51 filas para saber si hay otra página. "Anterior" lo resuelve el cliente con una pila de cursores en memoria. Hay dos variantes del SQL (con y sin cursor) en lugar de `@cursor IS NULL OR ...`, para que el planner siempre use el índice.
- **Por qué:** cada página es un recorrido de 51 entradas del índice parcial, sin importar qué tan profunda sea; el cursor microsegundo+id es estable con empates de fecha.
- **Consecuencias y trade-offs:** no hay "ir a la página N" ni total de registros (el asesor no los necesita para llamar). `fechaAutorizacionContacto` se publica truncada a segundos, como el ejemplo del contrato; el cursor conserva los microsegundos, así que varios prospectos en el mismo segundo se paginan sin duplicados ni faltantes (prueba `La_fecha_sale_en_segundos_y_el_cursor_conserva_los_microsegundos`). El cursor no está firmado: alterarlo solo mueve la posición dentro de la misma campaña. Si alguien se vuelve contactable mientras se pagina, aparece arriba (en la página 1), no duplicado.
- **Dónde se ve:** `Features/Prospectos/ListarContactables/` (`Cursor.cs`, `ListarHandler.cs`), prueba `Keyset_recorre_todas_las_paginas_sin_duplicados_ni_faltantes`.

### D-19 Enmascaramiento en el servidor
- **Tema:** seguridad
- **Contexto:** Ley 1581: el asesor solo ve correo y celular enmascarados. En el incidente, el navegador recibía los datos completos y los enmascaraba al pintar (línea 06): cualquiera con las herramientas de desarrollo los veía.
- **Alternativas consideradas:** (a) Enmascarar en el cliente: los datos completos viajan y quedan en memoria/red del equipo compartido. (b) Enmascarar en SQL: mezcla presentación con la consulta. (c) Enmascarar en el handler del listado con funciones puras de `Dominio`.
- **Decisión:** (c). El listado nunca devuelve correo ni celular completos; el marcador llama con el id.
- **Por qué:** lo que no sale del servidor no se puede filtrar en el cliente.
- **Consecuencias y trade-offs:** el asesor no puede leer el número a un titular por teléfono (no lo necesita: llama el marcador).
- **Dónde se ve:** `Dominio/Reglas.cs` (`Enmascarado`), `ListarHandler.cs`, prueba `El_listado_no_contiene_correo_ni_celular_completos`.

### D-20 No implementar búsqueda en el listado
- **Tema:** rendimiento | diseño
- **Contexto:** La búsqueda (`ILIKE '%...%'` sin índice, una petición por tecla) amplificó el incidente (líneas 08-15, 23) y operación la desactivó (línea 28). El enunciado no la pide.
- **Alternativas consideradas:** (a) Búsqueda con `pg_trgm` + debounce + cancelación: viable, pero es otro índice grande y otro endpoint que el enunciado no pide. (b) No implementarla.
- **Decisión:** (b). El endpoint no acepta parámetros de búsqueda ni de tamaño.
- **Por qué:** el flujo del asesor es registrar a quien llama y tomar contactables en orden; buscar a un titular por nombre/correo además expone datos personales.
- **Consecuencias y trade-offs:** si negocio la pide, va con índice trigram, mínimo de caracteres, debounce, `AbortController` y su propia prueba de carga.
- **Dónde se ve:** `ListarEndpoint.cs`, INCIDENTE.md.

### D-21 Campaña inexistente: 404 en el listado y 422 en el registro
- **Tema:** diseño
- **Contexto:** El listado recibe la campaña en la ruta; el registro, en el cuerpo.
- **Alternativas consideradas:** (a) Listado vacío para cualquier campaña: oculta errores de digitación. (b) Validar siempre la existencia antes de consultar: una consulta extra por página. (c) 404 en el listado, verificando la existencia solo cuando la página sale vacía; 422 (`campana NO_EXISTE`) en el registro.
- **Decisión:** (c).
- **Por qué:** en una ruta el recurso inexistente es un 404; en el cuerpo es un dato inválido (422). La verificación extra solo cuesta cuando no hay filas.
- **Consecuencias y trade-offs:** ninguno relevante.
- **Dónde se ve:** `ListarHandler.cs`, `RegistrarHandler.cs`.

### D-22 Autenticación: la resuelve el gateway; la API valida su JWT y no arranca sin configuración fuera de Development
- **Tema:** seguridad
- **Contexto:** "La autenticación la resuelve el gateway corporativo". El comité de cumplimiento necesita saber qué asesor recibió cada manifestación. La versión original de esta decisión desactivaba la autenticación si `Auth:Authority` estaba vacío **en cualquier entorno** (valor por defecto de `appsettings.json`): un despliegue sin esa variable exponía la API sin autenticación (verificado en la revisión). Corregida después de la entrega inicial.
- **Alternativas consideradas:** (a) Confiar ciegamente en el gateway (sin validar nada en la API): si alguien llega a la API por la red interna, salta la autenticación. (b) Encabezado `X-Asesor` puesto por el gateway: cualquier cliente dentro de la red puede falsificar un encabezado suelto. (c) Validar el JWT, pero desactivarlo si falta la configuración: falla "abierta" justo cuando hay un error de despliegue. (d) Validar el JWT y fallar "cerrado": fuera de Development, si faltan `Auth:Authority` o `Auth:Audience`, la API no arranca.
- **Decisión:** (d). Cómo se integra con el gateway: el gateway autentica al asesor contra el proveedor corporativo y reenvía el JWT en `Authorization: Bearer`; la API lo valida contra el JWKS que publica la `Authority` (descubierto vía OpenID Connect) y exige explícitamente firma (`RequireSignedTokens`, `ValidateIssuerSigningKey`), emisor (`ValidateIssuer`), audiencia (`ValidAudience`) y vigencia (`ValidateLifetime`, `RequireExpirationTime`, tolerancia de reloj de 30 s). Política por defecto: usuario autenticado en todos los endpoints. El claim `sub` se guarda en `autorizacion.asesor_id` (`MapInboundClaims = false` para que no se renombre). Ningún encabezado suelto (`X-Asesor`, `X-User`) se usa para identificar al asesor. Solo en Development, y solo si **ambas** claves están vacías, la API arranca sin autenticación; una configuración a medias falla en cualquier entorno.
- **Por qué:** no depende de que la red sea confiable ni de que el despliegue esté bien configurado: un error de configuración se ve al arrancar, no en producción con datos personales expuestos. No requiere integrar al proveedor real (solo configuración) y deja trazabilidad por asesor.
- **Consecuencias y trade-offs:** en Development corre sin autenticación (`asesor_id` queda null); la prueba de humo y k6 arrancan el binario con `ASPNETCORE_ENVIRONMENT=Development`. Las pruebas de integración corren en el entorno `Testing` con autenticación real: el JWKS se reemplaza por una llave simétrica local y cada petición lleva un token válido (`GatewayDePrueba`); se prueban los rechazos por emisor, audiencia, firma inválida, token sin firma, vencido y sin vencimiento, y el arranque fallido. Mejora pendiente: mTLS entre el gateway y la API, para que solo el gateway pueda llegar a ella aunque alguien obtenga un token válido dentro de la red.
- **Dónde se ve:** `Infraestructura/Autenticacion.cs`, `RegistrarEndpoint.cs`, `backend/tests/.../AutenticacionTests.cs`, `GatewayDePrueba.cs`, README ("Autenticación y entornos").

### D-23 Volumen con `generate_series` y proyección calculada en bloque
- **Tema:** rendimiento | pruebas
- **Contexto:** Hay que medir con la campaña más grande (1,2 M prospectos, 3,5 M manifestaciones), incluidas revocaciones, y la proyección debe quedar consistente.
- **Alternativas consideradas:** (a) Insertar con el trigger activo: correcto por construcción, pero son ~2,3 M UPDATE individuales de `prospecto`. (b) Generar con la API: realista, pero horas de carga. (c) Desactivar solo `trg_autorizacion_proyeccion` dentro de la transacción, insertar en bloque y calcular la proyección con un `UPDATE ... FROM (SELECT DISTINCT ON (prospecto_id) ... ORDER BY recibida_en DESC, id DESC)`, que es la misma regla del trigger.
- **Decisión:** (c). El trigger append-only sigue activo. El script corre como `pregon_owner` (el único rol, además del superusuario, que puede deshabilitar un trigger; se niega a correr con otro), se niega a correr dos veces y usa `max_parallel_maintenance_workers = 0` para el `VACUUM` (con `shm_size: 256mb` en docker-compose).
- **Por qué:** carga en ~2 min 20 s y la proyección queda idéntica a la que calcularía el trigger.
- **Consecuencias y trade-offs:** el script de carga duplica la regla de proyección (SQL) en lugar de reutilizar la función; si la regla cambia, hay que cambiar ambos. Los datos son sintéticos (distribución uniforme), no reproducen sesgos reales.
- **Dónde se ve:** `db/volumen.sql`, `db/explain-listado.sql`, README (resultados).

### D-24 Nombres: términos de negocio en español, términos técnicos en inglés
- **Tema:** proceso | diseño
- **Contexto:** El enunciado, el contrato JSON, los valores de dominio y el esquema están en español; el stack y sus patrones (Endpoint, Handler, Request) están en inglés.
- **Alternativas consideradas:** (a) Todo en inglés: requería `JsonPropertyName` en todos los records del contrato, alias en cada `SELECT` de Dapper (`nombre_completo AS FullName`), `[FromRoute(Name = "campana")]`, mapeo explícito de los valores de dominio y nombres de campo de error en constantes. Es una capa de traducción entre el código y el contrato que agrega riesgo (un alias olvidado rompe el contrato en silencio) sin aportar valor. (b) Todo en español: obliga a traducir conceptos técnicos sin equivalente de uso común ("Manejador", "Punto de conexión") y choca con las APIs del framework. (c) Lenguaje ubicuo: términos de negocio en español, igual que el enunciado y el contrato (Prospecto, Autorizacion, Finalidad, Campana, Politica, Edad, Enmascarado), y términos técnicos en inglés (Endpoint, Handler, Validator, Request, Response, Cursor, Options, Fixture, Tests).
- **Decisión:** (c), en backend y frontend (componentes `FormularioRegistro`, `ListadoContactables`, `ResumenErrores`; carpeta `validacion/`).
- **Por qué:** el código habla el mismo idioma que el negocio, el contrato y la BD, así que no hay mapeos que mantener; y el glosario legal (autorización, finalidad, manifestación) no tiene un equivalente exacto en inglés que el comité de cumplimiento reconozca.
- **Consecuencias y trade-offs:** nombres mixtos (`RegistrarHandler`, `ListadoResponse`); un desarrollador que no hable español necesita el glosario del enunciado. Sin tildes ni ñ en identificadores (`Campana`, `Autorizacion`) para evitar problemas de codificación.
- **Dónde se ve:** todo `backend/src/`, `backend/tests/` y `frontend/src/`.

### D-25 Sin comentarios en el código
- **Tema:** proceso
- **Contexto:** Decisión propia para esta entrega (no una regla del enunciado): quería que el código se explicara con nombres y estructura, y que las razones de diseño quedaran en un solo lugar, el que se revisa y se defiende (DECISIONES.md).
- **Alternativas consideradas:** (a) Comentarios XML/JSDoc en cada tipo: documentan, pero se desactualizan y duplican lo que dice DECISIONES.md. (b) Comentarios solo en lo no obvio: criterio subjetivo, difícil de revisar. (c) Cero comentarios en C#, TS/TSX, SQL, YAML y scripts; las explicaciones viven en README.md y DECISIONES.md.
- **Decisión:** (c). Única excepción: el shebang de `test.sh`, que es obligatorio para ejecutarlo como `./test.sh`. Las correcciones posteriores a la entrega inicial siguen la misma regla.
- **Por qué:** una sola fuente de explicación, que además es la que se evalúa y se sustenta.
- **Consecuencias y trade-offs:** quien lee un archivo aislado no ve el "por qué" (p. ej. la guarda de fecha del trigger o el `[0-9]` del regex); debe ir a DECISIONES.md. Los nombres de pruebas son descriptivos para compensar.
- **Dónde se ve:** todo el repositorio.

### D-26 Proxy de Vite hacia la API en desarrollo (sin CORS)
- **Tema:** arquitectura | seguridad
- **Contexto:** En desarrollo la interfaz corre en `localhost:5173` y la API en `localhost:5080`. En producción ambas se sirven detrás del mismo gateway, con el mismo origen.
- **Alternativas consideradas:** (a) Habilitar CORS en la API: configuración que no se usaría en producción y una superficie más que asegurar. (b) Proxy del servidor de desarrollo de Vite: `/api` → `http://localhost:5080`.
- **Decisión:** (b). La interfaz siempre llama a rutas relativas (`/api/v1/...`).
- **Por qué:** desarrollo replica el escenario de producción (mismo origen detrás del gateway) y la API no necesita CORS.
- **Consecuencias y trade-offs:** el proxy solo existe en `npm run dev`; para servir el build hace falta el gateway o un servidor que haga lo mismo.
- **Dónde se ve:** `frontend/vite.config.ts`.

### D-27 Red inestable: timeout por intento, backoff con jitter y reintento con la misma clave y los mismos datos hasta una respuesta definitiva
- **Tema:** patrón | rendimiento
- **Contexto:** La red del centro de contacto se corta varias veces por turno y una llamada atendida no se puede perder. En el incidente, el cliente abandonaba a los 10 s (gateway: 15 s) y reintentaba de inmediato (líneas 12-13), multiplicando la carga. La versión original de esta decisión generaba una clave nueva en cuanto el asesor editaba un campo, también tras un fallo de red: si el servidor había confirmado el registro y la respuesta se perdió, corregir una tilde y reintentar creaba un segundo juego de manifestaciones del mismo acto del titular (verificado en la revisión). Corregida después de la entrega inicial.
- **Alternativas consideradas:** (a) Sin reintentos automáticos, solo el botón: el asesor reintenta a mano en cada corte de segundos. (b) Reintentos inmediatos: amplifican cualquier degradación (el incidente). (c) Backoff exponencial "full jitter" (espera aleatoria entre 0 y el techo): puede salir ~0 ms, es decir, inmediato. (d) Hasta 3 intentos con timeout de 8 s por intento, espera `techo/2 + aleatorio·techo/2` con `techo = min(4 s, 500 ms·2^n)` ("equal jitter": nunca menos de la mitad del techo), solo ante error de red, timeout o 502/503/504. Para el estado tras agotar los intentos: (e1) permitir editar y generar una clave nueva al editar: duplica manifestaciones si el primer envío sí llegó; (e2) permitir editar y conservar la clave: el servidor respondería 409 (misma clave con otro cuerpo) y el asesor quedaría atascado; (e3) deduplicar en el servidor por contenido y ventana de tiempo: heurístico, y descarta re-registros legítimos (D-16); (e4) bloquear la edición hasta una respuesta definitiva.
- **Decisión:** (d) + (e4). Tras un error de red, un timeout o un 5xx la respuesta es **ambigua** (no se sabe si el registro llegó): el formulario conserva la clave **y una copia exacta de la solicitud**, deja los campos de solo lectura (`readOnly` en los de texto y fecha; `disabled` en las casillas, porque un checkbox nativo no tiene estado de solo lectura) y muestra "No sabemos si el registro llegó; reintenta antes de editar" en una región `role="alert"`, con el foco en "Reintentar". Mientras se envía tampoco se puede editar; el botón "Registrar" usa `aria-disabled` en vez de `disabled` para que el foco no se pierda. La clave solo se libera ante una respuesta **definitiva**: un 2xx (el formulario queda limpio) o un 4xx (422 con errores por campo, 409, 400…), y entonces el siguiente envío usa una clave nueva.
- **Por qué:** la idempotencia del servidor (D-16) solo protege si el reintento lleva la misma clave **y** el mismo cuerpo; bloquear la edición es la única opción que garantiza ambas cosas sin heurísticas, y el aviso le dice al asesor por qué no puede corregir todavía. Reenviar la copia guardada (no el estado actual de la pantalla) evita que un cambio de campaña en el selector altere un registro pendiente.
- **Consecuencias y trade-offs:** si el corte dura más que los reintentos, el asesor no puede corregir un dato hasta que la red vuelva y llegue una respuesta; es el precio de no duplicar manifestaciones (si el dato estaba mal, se corrige con un re-registro, que es una manifestación nueva y legítima). En el peor caso el asesor espera ~8 s × 3 + ~1,5 s antes de ver "Reintentar". `fetch` no expone si la petición alcanzó al servidor; por eso la misma clave es obligatoria.
- **Dónde se ve:** `frontend/src/api/cliente.ts`, `frontend/src/components/FormularioRegistro.tsx` (`prepararEnvio`, estado `pendiente`), `frontend/src/estilos.ts` (`control`: borde punteado y fondo gris en `[readonly]`), pruebas en `FormularioRegistro.test.tsx`, `cliente.test.ts` y `e2e/pantalla.spec.ts` ("fallo de red: bloquea la edición…").

### D-28 Estado solo en memoria y formulario sin librerías
- **Tema:** seguridad | stack
- **Contexto:** Los equipos se comparten entre turnos: prohibido guardar datos personales en localStorage, sessionStorage, cookies o caché. Una llamada no se puede perder ante cortes de red.
- **Alternativas consideradas:** (a) Borrador en sessionStorage para sobrevivir a una recarga: viola la restricción. (b) Librería de formularios (React Hook Form) + zod: aporta poco para 6 campos y duplicaría la validación espejo (D-13). (c) `useState` de React + validador propio; la clave de idempotencia en un `useRef`.
- **Decisión:** (c). Además `autoComplete="off"` en el formulario y en cada campo (el autocompletado del navegador también persiste lo digitado), `cache: 'no-store'` en cada `fetch` y `<meta name="referrer" content="no-referrer">`.
- **Por qué:** lo digitado vive solo mientras la pestaña está abierta; sobrevive a fallos de red (que es el escenario del enunciado) sin tocar ningún almacenamiento.
- **Consecuencias y trade-offs:** si el asesor recarga la página o cierra la pestaña, pierde lo digitado; es el precio de no persistir PII en un equipo compartido. `autoComplete="off"` no incumple WCAG 1.3.5 (Identificar el propósito de la entrada, nivel AA): ese criterio aplica a los campos que recogen información **del propio usuario**, y aquí el asesor digita los datos de un tercero (el titular que llama), así que autocompletar con los datos del asesor o de llamadas anteriores sería incorrecto y además dejaría PII en el equipo compartido (ver D-29). Riesgo residual: algunos navegadores ignoran `autoComplete="off"` en ciertos campos (R-11).
- **Dónde se ve:** `frontend/src/components/FormularioRegistro.tsx`, pruebas "no escribe nada en localStorage…" (Vitest) y "no guarda nada en el almacenamiento del navegador" (Playwright: localStorage, sessionStorage, cookies, Cache API e IndexedDB).

### D-29 Accesibilidad: patrones nativos y verificación automática con axe en tres navegadores
- **Tema:** diseño | pruebas
- **Contexto:** WCAG 2.2 AA, operable con teclado, en Chrome, Edge y Firefox.
- **Alternativas consideradas:** (a) Librería de componentes accesibles: dependencia grande para una pantalla. (b) HTML nativo (label/`htmlFor`, `fieldset`/`legend`, `table` con `caption` y `scope`, botones reales) + ARIA mínimo (`aria-invalid`, `aria-describedby`, `role="alert"`, `role="status"` con `aria-live`).
- **Decisión:** (b). Resumen de errores con enlaces a cada campo y foco en el primer inválido; objetivos de 44 px (casillas de 24 px); foco visible: contorno de 2 px con separación de 2 px (D-35); «Anterior» y «Siguiente» del listado usan `aria-disabled` en vez de `disabled` (como «Registrar», D-27): deshabilitarlos mientras carga la página sacaba el foco del teclado al `<body>` (prueba Playwright "paginar con teclado conserva el foco en Siguiente"); colores con contraste ≥ 4,5:1. Verificación: `@axe-core/playwright` con tags `wcag2a`, `wcag2aa`, `wcag21a`, `wcag21aa`, `wcag22aa` en tres estados (inicial con listado, errores de validación, fallo de red) y una prueba del orden de tabulación.
- **Por qué:** lo nativo es accesible por defecto en los tres navegadores; axe detecta automáticamente contraste, nombres, ARIA inválido y tamaño de objetivos.
- **Consecuencias y trade-offs:** axe no cubre todo WCAG (p. ej. calidad de los anuncios con lector de pantalla); queda pendiente una revisión manual con NVDA/Narrador. WCAG 1.3.5 (Identificar el propósito de la entrada, AA) no exige `autocomplete="name"`/`"email"`/`"tel"`/`"bday"` aquí: el criterio cubre los campos con información del propio usuario, y el asesor registra los datos de un tercero; por eso se usa `autoComplete="off"`, que además protege el equipo compartido (D-28).
- **Dónde se ve:** `frontend/src/components/*.tsx`, `frontend/src/estilos.ts`, `frontend/src/index.css`, `frontend/e2e/pantalla.spec.ts`.

### D-30 Pruebas de la interfaz: Playwright con la API simulada por `page.route`; Edge solo si está instalado
- **Tema:** pruebas
- **Contexto:** Las pruebas de la interfaz deben ser deterministas (fallos de red, 422) y correr con un solo comando.
- **Alternativas consideradas:** (a) Playwright contra la API real: prueba la integración, pero depende de Docker y de datos, y no permite provocar un corte de red de forma confiable. (b) `page.route` simulando la API con el contrato del enunciado, incluido `route.abort('internetdisconnected')` para los fallos de red.
- **Decisión:** (b). Proyectos: Chromium y Firefox siempre; Edge (`channel: 'msedge'`) solo si el ejecutable existe en el equipo (en este equipo sí está, así que corren los tres).
- **Por qué:** cubre los escenarios difíciles (reintento con la misma clave, accesibilidad en estado de error) sin depender del backend; la integración real la cubren las pruebas de la API (Testcontainers).
- **Consecuencias y trade-offs:** un cambio en el contrato que no se refleje en los mocks no se detectaría aquí. Para cerrar ese hueco hay una prueba de humo contra la API real (siguiente decisión).
- **Dónde se ve:** `frontend/playwright.config.ts`, `frontend/e2e/pantalla.spec.ts`, `test.sh`.

### D-31 Prueba de humo de punta a punta contra la API real, al final de `test.sh`
- **Tema:** pruebas
- **Contexto:** Los mocks de `page.route` no detectan una divergencia entre el contrato simulado y la API real (proxy, rutas, serialización).
- **Alternativas consideradas:** (a) Solo verificación manual. (b) Una prueba Playwright (Chromium) que registra a un prospecto único desde la pantalla, a través del proxy de Vite, contra la API compilada en Release y la BD de docker-compose, y verifica que aparece enmascarado en la primera página del listado.
- **Decisión:** (b), como último paso de `test.sh` (levanta la BD con `docker compose up -d --wait`, compila y arranca la API en `.smoke/` con `ASPNETCORE_ENVIRONMENT=Development` —sin gateway, D-22—, y la detiene al terminar). La prueba espera a que el listado termine de cargar (tabla o mensaje de vacío) antes de registrar, así funciona también sobre una base recién creada, donde NAV-2026 no tiene contactables.
- **Por qué:** cubre la integración completa con un solo escenario feliz; los escenarios de error ya están cubiertos por capa.
- **Consecuencias y trade-offs:** deja un prospecto `humo<timestamp>@prueba.test` en la BD de desarrollo en cada corrida; requiere los puertos 5080 y 5173 libres y que no exista otro contenedor `pregon-db`. La primera versión esperaba la tabla del listado y fallaba en cada instalación limpia (la revisión lo encontró; corregido después de la entrega inicial).
- **Dónde se ve:** `frontend/e2e-smoke/registro-real.spec.ts`, `frontend/playwright.smoke.config.ts`, `test.sh`.

### D-32 Medición de rendimiento con k6 en Docker: páginas aleatorias, escenario frío y carga mixta
- **Tema:** rendimiento | pruebas
- **Contexto:** El enunciado exige medir el endpoint más exigido (listado: p95 ≤ 300 ms en cualquier página con 1,2 M prospectos) y pide p95 ≤ 500 ms en el registro con 140 asesores. k6 no estaba instalado en el equipo. La primera versión medía 4 páginas fijas (siempre las mismas, siempre en caché), el registro solo con prospectos nuevos y cada endpoint por separado: la revisión la consideró optimista. Corregida después de la entrega inicial.
- **Alternativas consideradas:** (a) Solo `EXPLAIN ANALYZE`: mide la consulta, no la API bajo concurrencia (pool, serialización, red). (b) k6 instalado localmente: otra herramienta que instalar en cada equipo. (c) k6 en Docker (`grafana/k6`) contra la API en Release y la BD con volumen, con umbrales como `thresholds` (la corrida falla si no se cumplen). Para las páginas: (c1) páginas fijas: reproducibles, pero miden siempre los mismos bloques ya en caché; (c2) recorrer la API página por página para obtener cursores reales: correcto, pero recorrer 20.000 páginas en el `setup` no aporta frente a (c3) cursores construidos con una fecha aleatoria en todo el rango del volumen, con el mismo formato que la API. Para el frío: (d1) solo reiniciar PostgreSQL (vacía `shared_buffers`, pero no la caché de páginas del sistema operativo); (d2) además vaciar la caché del sistema operativo de la VM de Docker con `drop_caches` desde un contenedor privilegiado.
- **Decisión:** (c) con (c3) y (d2). Listado: llegada constante de 48 req/s (2.880 por minuto, el pico del incidente), 10 % página 1 y 90 % cursor aleatorio. Registro: 140 VUs con 1 s de pausa, 80 % nuevos y 20 % re-registros de prospectos del volumen (camino del upsert). Mixto: ambos a la vez. Frío: el listado 30 s después de `drop_caches`, reiniciar PostgreSQL y reiniciar la API. Umbrales por operación y por tipo de registro.
- **Por qué:** mide la API completa a la tasa que tumbó la pantalla anterior, con el volumen exigido (no hay que extrapolar por volumen), en cualquier zona del índice, con lecturas y escrituras simultáneas y sin la ayuda de las cachés.
- **Consecuencias y trade-offs:** resultados (README, "Rendimiento con k6"): listado p95 9,4 ms en caliente y 11,7 ms en frío; registro p95 23,8 ms (nuevos 23,6; re-registros 24,0); mixto: listado 6,2 ms y registro 20,4 ms; 0 % de errores. La medición es local (k6, API y BD en el mismo portátil; sin gateway, TLS ni latencia de red real) y no corre en el hardware de producción; el margen frente a los objetivos absorbe esa diferencia y la extrapolación está en el README. Falta repetirla detrás del gateway real. Los cursores sintéticos dependen del formato interno del cursor (aceptable: es nuestro) y del rango de fechas del volumen (`FECHA_DESDE`/`FECHA_HASTA`). `drop_caches` necesita un contenedor privilegiado; si el entorno no lo permite, el escenario queda como "reinicio de PostgreSQL, caché del sistema operativo no vaciada". El p99 del registro aislado (~410 ms) lo atribuyo, sin haberlo aislado, a la ráfaga inicial contra un pool que abre sus 20 conexiones. La pausa de 1 s en el registro es generosa frente al ritmo real de un asesor; sin pausa sería una prueba de estrés, no de 140 asesores. k6 no corre dentro de `./test.sh` porque requiere la carga de volumen (~2,5 min) y no es una prueba funcional.
- **Dónde se ve:** `perf/comun.js`, `perf/listado.js`, `perf/registro.js`, `perf/mixto.js`, README ("Rendimiento con k6").

### D-33 Monorepo con `/backend` y `/frontend` separados
- **Tema:** arquitectura | proceso
- **Contexto:** El corte tiene dos capas con toolchains distintos (.NET 10 y Node/Vite) y piezas que usan ambas: el esquema y los scripts de BD, las pruebas de rendimiento y los vectores de validación.
- **Alternativas consideradas:** (a) Estructura mezclada en la raíz (`src/`, `tests/`, `web/`, `Pregon.slnx`): funciona, pero no deja ver dónde termina cada capa y mezcla los archivos de configuración de ambas. (b) Dos repositorios: despliegue independiente, pero los vectores de validación compartidos y el contrato quedarían duplicados o en un tercer paquete, y un cambio de contrato exigiría dos PR coordinados. (c) Un repositorio con `/backend` y `/frontend`; en la raíz, lo transversal (`db/`, `perf/`, `casos-validacion.json`, `docker-compose.yml`, `test.sh` y los documentos).
- **Decisión:** (c). Se movió con `git mv` para conservar la historia de cada archivo (`git log --follow`).
- **Por qué:** límites claros por capa, cada una con su toolchain y su propio comando (`dotnet test backend/Pregon.slnx`, `npm --prefix frontend test`), y cada una se puede construir y desplegar por separado; `db/`, `perf/` y los vectores quedan en la raíz porque los usan ambas capas (el backend aplica `db/schema.sql` en sus pruebas y ambos consumen `casos-validacion.json`).
- **Consecuencias y trade-offs:** las pruebas del backend ubican la raíz buscando `db/schema.sql` hacia arriba; mover `db/` exige actualizar ese punto (`PostgresFixture.cs`, `Rutas`). `test.sh` orquesta ambas capas desde la raíz.
- **Dónde se ve:** árbol del repositorio, `test.sh`, `backend/tests/Pregon.Api.Tests/Integracion/PostgresFixture.cs`, README ("Estructura").

### D-34 Manifestaciones fuera de orden: rige la última por `recibida_en`, con registro de anomalías y reconciliación
- **Tema:** datos | seguridad
- **Contexto:** La línea de privacidad (otro sistema) inserta revocaciones en el historial. Si su reloj está atrasado o la inserción llega tarde, puede entrar una REVOCADA con `recibida_en` anterior a la OTORGADA vigente. Con la regla del glosario ("para cada finalidad rige la última manifestación"), esa revocación no cambia la proyección y la persona sigue siendo contactable: si en realidad revocó después, se la llamaría (lo que sancionó la SIC). Y al revés: una OTORGADA con fecha futura (un nodo con el reloj adelantado) dejaba sin efecto todas las revocaciones posteriores. Agregada después de la entrega inicial; la fecha futura, en la última ronda.
- **Alternativas consideradas:** (a) Rige la última por `recibida_en`, sin más (lo que había): fiel al glosario, pero el caso dudoso pasa en silencio. (b) Una REVOCADA siempre gana sobre cualquier OTORGADA anterior en inserción: protege contra llamar a quien revocó, pero contradice el glosario y deja sin efecto un re-otorgamiento legítimo posterior que llegue antes que una revocación vieja. (c) Rige el orden de inserción: depende de la latencia entre sistemas, no de cuándo el titular manifestó; dos réplicas o un reproceso cambian el resultado. (d) (a) + registrar cada manifestación de CONTACTO fuera de orden en una tabla de anomalías para que cumplimiento la revise, + un script de reconciliación que compara la proyección con el historial.
- **Decisión:** (d), y además `recibida_en` la asigna la BD: `DEFAULT clock_timestamp()`, sin privilegio de `INSERT` sobre esa columna para `pregon_app` (la API ya no la envía), y un trigger `BEFORE INSERT` (`fn_autorizacion_sin_fecha_futura`) que rechaza con `check_violation` cualquier `recibida_en` posterior a `clock_timestamp()`, sin margen, sea cual sea el escritor (las cargas de `pregon_owner` con fechas pasadas, como el seed y `volumen.sql`, siguen funcionando). El trigger de proyección bloquea la fila del prospecto (`SELECT … FOR UPDATE`), y si `NEW.recibida_en` es anterior a `contacto_en` no toca la proyección e inserta en `manifestacion_fuera_de_orden` la manifestación, el estado vigente y desde cuándo rige. Solo CONTACTO, porque es la finalidad que define a quién se llama y el trigger ya filtra por ella (detectarlo en CORREO costaría una búsqueda en el historial por cada INSERT). `db/reconciliacion.sql` (como `pregon_owner`) lista los prospectos cuya proyección no coincide con la última manifestación de CONTACTO por `recibida_en DESC, id DESC`; sin discrepancias no devuelve filas.
- **Por qué:** mantiene la regla del glosario (que es la que se puede defender ante la SIC: la manifestación vigente es la más reciente) y a la vez deja evidencia revisable de cada caso dudoso, en vez de decidir en silencio. La reconciliación detecta una proyección desincronizada por cualquier causa (trigger deshabilitado por `pregon_owner`, restauración parcial).
- **Consecuencias y trade-offs:** con un solo reloj, una manifestación fuera de orden solo puede venir de un escritor con fecha explícita (`pregon_owner`) o de dos transacciones que confirman en orden inverso a su `clock_timestamp()`; en esos casos el riesgo legal no desaparece: entre la inserción y la revisión de cumplimiento, la persona sigue en el listado (R-02). Las dos manifestaciones de un mismo registro difieren en microsegundos (`clock_timestamp()` avanza por fila). La tabla de anomalías no tiene flujo de revisión (marcar como revisada) ni alerta automática; `pregon_app` no la puede leer ni modificar (solo la escribe el trigger, como `pregon_owner`). La reconciliación es un script manual; programarla con alerta queda pendiente. El trigger hace ahora un `SELECT … FOR UPDATE` más un `UPDATE` (antes, un `UPDATE` con la guarda en el `WHERE`): mismo bloqueo de fila, una lectura más por manifestación de CONTACTO.
- **Dónde se ve:** `db/schema.sql` (`manifestacion_fuera_de_orden`, `fn_autorizacion_proyeccion`), `db/reconciliacion.sql`, `backend/tests/.../ReconciliacionTests.cs`, RIESGOS R-02.

### D-35 Estilos con Tailwind CSS, sin librerías de componentes ni JS
- **Tema:** diseño | stack
- **Contexto:** Mejora visual no solicitada, hecha después de la entrega inicial. Condiciones: no tocar el marcado semántico, los roles, los labels, los atributos ARIA ni los textos (Playwright y axe dependen de ellos) y no perder nada de D-29.
- **Alternativas consideradas:** (a) CSS propio (lo que había): sin dependencias, pero con selectores globales por elemento y por clase que hay que mantener a mano. (b) Tailwind CSS con su plugin oficial de Vite, solo clases. (c) Flowbite (o una librería de componentes similar) sobre Tailwind: aporta componentes hechos, pero su JS inicializa y modifica el DOM (agrega atributos, maneja el foco y el teclado en menús y modales), lo que puede chocar con el control del foco que ya hace React (primer campo inválido, Reintentar, paginación) y con los roles que verifican las pruebas.
- **Decisión:** (b). Las clases van en los componentes; las que se repiten (campo, control, botón, alerta, celda) están en `frontend/src/estilos.ts`. `index.css` solo importa Tailwind y define en `@layer base` el color del texto y el foco visible global (`outline` de 2 px, `blue-700`, separado 2 px; contorno y no `box-shadow` para que se vea en el modo de alto contraste de Windows). Estados: inválido con borde `red-700`; solo lectura con borde punteado y fondo gris; `aria-disabled` en gris con `cursor-not-allowed` y sin efecto hover. Se eliminó todo el CSS anterior.
- **Por qué:** Tailwind solo genera CSS en tiempo de compilación: no ejecuta nada en el navegador, así que no puede alterar el DOM ni el foco. Los estados se expresan con variantes sobre los atributos que ya existen (`aria-invalid:`, `aria-disabled:`, `[readonly]`), sin marcado extra.
- **Consecuencias y trade-offs:** una dependencia de desarrollo más (`tailwindcss`, `@tailwindcss/vite`); las clases largas en el JSX son menos legibles que un selector con nombre. Contrastes: texto `slate-900`/`slate-600` y error `red-700` sobre blanco y sobre `red-50`, ≥ 4,5:1 (axe en 0 violaciones en los tres navegadores); bordes `slate-500` y foco `blue-700`, ≥ 3:1. Las casillas deshabilitadas durante un fallo de red usan el estilo nativo del navegador, que muestra la marca en gris claro; el texto de su etiqueta conserva el contraste.
- **Dónde se ve:** `frontend/vite.config.ts`, `frontend/src/index.css`, `frontend/src/estilos.ts`, `frontend/src/**/*.tsx` (solo `className`).

### D-36 La API no arranca si la versión vigente de la política no existe en la tabla `politica`
- **Tema:** operación | datos
- **Contexto:** La versión vigente vive en dos lugares: `Politica:VersionVigente` (con la que se valida la solicitud) y la tabla `politica` (FK de `autorizacion.version_politica`). Si se configura una versión que aún no está en la tabla, cada registro válido falla en la FK con 500; el cliente lo trata como reintentable y el formulario queda bloqueado en "pendiente" (D-27). Agregado después de una auditoría posterior a la entrega.
- **Alternativas consideradas:** (a) Validar contra la tabla en cada registro: una consulta más por registro y un error de configuración que llega al asesor como 422. (b) Leer la versión vigente solo de la tabla (columna `vigente`): una sola fuente, pero cambia el esquema y el contrato de despliegue de la interfaz (R-08). (c) Comprobarlo una vez al arrancar (`IHostedService`) y no arrancar si falta.
- **Decisión:** (c). `VerificacionPolitica` consulta `politica` al iniciar el host; si la versión no existe, la API no arranca y el mensaje dice qué hacer (cargar la versión y después cambiar la configuración).
- **Por qué:** es un error de configuración, no de datos del titular: debe detener el despliegue, no llegar a la pantalla del asesor.
- **Consecuencias y trade-offs:** la API necesita la BD disponible para arrancar (`test.sh` y el README ya levantan la BD antes). Un cambio de versión exige este orden: insertar la versión en `politica` y luego desplegar la configuración.
- **Dónde se ve:** `Infraestructura/Configuracion.cs` (`VerificacionPolitica`), `Program.cs`, prueba `La_API_no_arranca_si_la_version_vigente_no_existe_en_la_tabla_politica`.

## Qué probé, qué no y por qué

Conteos de la última corrida de `./test.sh` (después de las correcciones posteriores a la entrega inicial).

| Qué | Cómo | Resultado |
|---|---|---|
| Reglas de negocio del servidor (casos de prueba derivados del enunciado: las tres solicitudes de ejemplo, re-registro, versión de la política, historial append-only, revocaciones de otro sistema, keyset y enmascarado; además idempotencia, concurrencia, 409, 400/415 con errores por campo, 404, 500 controlado, timeouts y cancelación, privilegios de la BD, autenticación, anomalías y reconciliación) | xUnit + Testcontainers (PostgreSQL 16 real, `db/schema.sql`; la API de pruebas se conecta como `pregon_app` y con un JWT válido) | 197 pruebas en verde |
| Validación coherente en ambas capas | Los mismos 39 vectores de `casos-validacion.json` en xUnit (validador y HTTP) y en Vitest, más la consistencia de la versión vigente entre `appsettings.json`, los vectores y `config.ts` | En verde en ambas |
| Interfaz: validación, 422 por campo, red inestable (misma clave, bloqueo de la edición ante una respuesta ambigua), limpieza tras éxito, sin almacenamiento, paginación | Vitest + Testing Library | 64 pruebas en verde |
| Accesibilidad WCAG 2.2 AA y teclado | Playwright + axe en Chromium, Firefox y Edge, 3 estados de la pantalla (inicial, errores de validación, registro pendiente tras un fallo de red) + orden de tabulación + foco al paginar con teclado | 18 pruebas en verde, 0 violaciones |
| Integración completa interfaz → proxy → API → BD | Prueba de humo Playwright contra la API real (último paso de `./test.sh`), también sobre una base recién creada | En verde |
| Rendimiento del listado con 1,2 M prospectos | `EXPLAIN (ANALYZE, BUFFERS)` + k6 a 2.880 req/min con páginas aleatorias, en caliente, en frío y en carga mixta (D-32) | 0,2–0,4 ms en BD; p95 en la API: 9,4 ms caliente, 11,7 ms frío, 6,2 ms mixto |
| Rendimiento del registro con 140 asesores | k6, 140 VUs, 20 % de re-registros, solo y en carga mixta | p95 23,8 ms solo y 20,4 ms mixto, 0 % de errores |
| La guía de extensión | Recorrida completa en una copia desechable del repositorio (SMS + versión nueva de la política) | `./test.sh` en verde al final; corregidos los dos atascos que encontró |

**No probé:**
- Lectores de pantalla reales (NVDA, Narrador): axe no evalúa la calidad de los anuncios. Queda como revisión manual (R-10).
- Validación real del JWT contra un JWKS remoto: la prueba usa una llave local (no hay gateway en la prueba).
- Rendimiento en el hardware y la red de producción, y el comportamiento con el gateway real (hoy espera 15 s, más que el cliente: R-12).
- Recarga de la página con datos digitados (se pierden por diseño, R-05).
- El script de volumen y k6 dentro de `./test.sh`: tardan ~2,5 min más ~5 min; se ejecutaron manualmente y sus resultados están en el README.
- La causa de dos bloqueos aislados de Vitest (una prueba del formulario se quedó ~200 s sin avanzar, dentro y fuera de `./test.sh`, justo después de `dotnet test`). No se reprodujo en 15 repeticiones aisladas ni en las corridas completas siguientes; queda como riesgo de inestabilidad de la suite sin diagnóstico.

## Lo que dejé fuera y por qué
- **Búsqueda en el listado** (D-20): amplificó el incidente y el enunciado no la pide.
- **Purga de la tabla `idempotencia`** (S-07, R-04): job operativo fuera del alcance de un corte de 120 min.
- **Migraciones versionadas** (D-01): un solo `schema.sql` alcanza para el corte; en producción, DbUp/Flyway con este archivo como línea base.
- **Job programado de reconciliación de la proyección** (R-01): es un control de operación; el trigger y los privilegios ya cubren el caso funcional, y `db/reconciliacion.sql` existe para correrlo a mano (D-34).
- **Flujo de revisión de anomalías** (marcar como revisada, alertar): la tabla `manifestacion_fuera_de_orden` registra los casos; el proceso de cumplimiento queda por definir (D-34, R-02).
- **mTLS entre el gateway y la API** (D-22): es configuración de infraestructura.
- **Aviso `beforeunload`** con datos sin enviar (R-05).
- **Límite de peticiones por asesor**: corresponde al gateway.
- **Endpoint para leer la versión vigente de la política** desde la interfaz (R-08): el enunciado pide no ampliar endpoints sin necesidad; hoy la versión está en `frontend/src/config.ts` y `appsettings.json`, y las pruebas obligan a que coincidan.
- **Selección de campaña desde la BD**: la lista de campañas de la pantalla está fija en `frontend/src/config.ts` (no hay endpoint de campañas en el contrato).

## Si tuviera más tiempo
1. Job de reconciliación de la proyección + alerta sobre anomalías nuevas; `pgaudit` o cadena de hashes como evidencia forense de lo que haga `pregon_owner`.
2. Aviso `beforeunload` y una prueba e2e de recarga.
3. Revisión manual con NVDA y Narrador.
4. Correr k6 en el pipeline contra una BD con volumen preparada (imagen con datos) y detrás del gateway, con los umbrales como compuerta de despliegue.
5. Purga programada de `idempotencia` y métricas (`pg_stat_statements`, p95 por endpoint y campaña).
6. Que la interfaz obtenga la versión vigente de la política del servidor, para desacoplar los despliegues.
7. Diagnosticar los bloqueos aislados de Vitest (correr la suite en bucle con `--reporter=verbose` y un volcado del proceso cuando una prueba supere su timeout).
8. Errores sin campo propio (`campana NO_EXISTE`, `versionPolitica`): hoy salen dos veces (resumen y lista) y lejos de cualquier control; mostrarlos una vez, junto al selector de campaña o al texto de la política.
9. Errores de infraestructura coherentes: con la BD caída el listado responde 500 al instante y el registro 504 a los 2 s, y cada 504 se registra como `fail` con la traza completa; clasificarlos igual (503/504) y registrar los timeouts como advertencia sin traza.
10. Presupuesto de la API como tope duro: los 5 s de `RequestTimeouts` solo cancelan el token de la petición (cancelación cooperativa). El handler pasa ese token a cada llamada a la BD y Npgsql cancela el comando en curso, pero el 504 sale cuando la operación termina de cancelarse, no a los 5 s en punto; y código que no observe el token seguiría corriendo. El corte duro lo daría el timeout del gateway.
11. Prueba más fuerte del foco al paginar (N-3): la API simulada responde al instante, así que la prueba no cubre el intervalo en que la página siguiente está cargando y los botones cambian de estado; agregar una demora a la simulación y comprobar el foco durante la carga.

## Uso de IA
Usé Claude Code como agente. Yo definí la arquitectura y el alcance, aprobé, cambié o rechacé cada propuesta y decidí cada corrección. Todo lo que sigue se puede contrastar con este registro, el código y las pruebas.

**Actividades en las que la usé**
- Investigación de arquitecturas de referencia para el corte, antes de escribir código.
- Plan inicial del corte.
- Implementación: Claude Code como agente escribió SQL, API, interfaz, pruebas, escenarios de k6 y `test.sh`.
- Borradores de README, DECISIONES, INCIDENTE, RIESGOS y GUIA-EXTENSION, que revisé y contrasté con el código.
- Revisiones independientes simuladas: agentes separados, sin el contexto de quien implementó, revisaron código y documentos como lo haría un evaluador.

**Resultados que acepté** (después de revisar sus alternativas): paginación keyset con índice parcial sobre los contactables (D-04, D-18); proyección `contacto_estado`/`contacto_en` mantenida por trigger sobre el historial (D-03); idempotencia en la misma transacción del registro (D-16); Dapper + Npgsql con SQL explícito (D-08).

**Resultados que corregí** (yo o tras una revisión; detalle en "Correcciones posteriores a la entrega inicial"):
- Timeouts invertidos (cliente más corto que la API): quedaron BD 2 s < API 5 s < cliente 8 s (D-11).
- La API se conectaba como superusuario: roles `pregon_owner` y `pregon_app` de mínimo privilegio (D-02).
- Autenticación abierta por defecto si faltaba configuración: fuera de Development la API no arranca (D-22).
- La `Idempotency-Key` se reiniciaba al editar tras un fallo de red: se conserva hasta una respuesta definitiva (D-27).
- `recibida_en` futura anulaba revocaciones; la primera corrección dejó una tolerancia de 5 min que seguía permitiéndolo: ahora la asigna la BD y no se acepta ninguna fecha futura (S-06, D-34).
- Divergencia Unicode entre cliente y servidor (NFC, espacios e invisibles tratados distinto en .NET y JS): mismas reglas y vectores nuevos en ambas capas (D-13).
- GUIA-EXTENSION desactualizada tras las correcciones: la recorrí completa en una copia desechable y la corregí.
- Las horas de inicio y fin que la IA dedujo de las fechas de los commits no eran las reales: las corregí con mis propios registros.

**Resultados que descarté**
- Traducir el dominio al inglés: agregaba una capa de traducción (alias, `JsonPropertyName`, mapeos) contra un contrato en español (D-24).
- Flowbite: su JS altera el DOM y el ARIA que ya verificaba con axe; usé solo clases de Tailwind (D-35).
- FluentValidation: preferí un validador espejo escrito a mano en cada capa, con los mismos vectores (`casos-validacion.json`) (D-13).
- EF Core: el SQL del keyset, el upsert y los triggers queda más claro y controlable a mano (D-01, D-08).

**Cómo verifiqué antes de integrar**
- `./test.sh` en verde antes de cada commit: xUnit + Testcontainers (PostgreSQL 16 real), Vitest, Playwright + axe en tres navegadores y la prueba de humo contra la API real.
- Las pruebas nuevas de cada corrección las corrí también contra el commit anterior, para confirmar que fallaban con el bug.
- `curl` y `psql` a mano con cada rol (`pregon_app`, `pregon_owner`).
- `EXPLAIN (ANALYZE, BUFFERS)` del listado con 1,2 M prospectos y k6 para listado, registro y carga mixta (D-32).
- Un clon limpio del repositorio siguiendo el README paso a paso.

**Datos:** no compartí con la IA secretos, credenciales reales ni datos personales reales; los datos del enunciado son ficticios. Ninguna contraseña está versionada: las de desarrollo viven en `.env` (ignorado por git, copia de `.env.example`) y las pruebas usan contraseñas aleatorias por corrida.

## Historial consolidado
El trabajo original se hizo en 59 commits entre las horas registradas (18:50 del 15 de diciembre a 01:59 del 16), más dos de documentación antes de publicar. Antes de publicar reorganicé el historial por funcionalidad para que fuera legible: cada archivo entra en su versión final, en el commit de su funcionalidad, y cada commit compila y pasa sus pruebas. Las fechas de los commits son las de esa reorganización. Conservo el historial original y lo comparto si lo piden; por eso la sección siguiente describe cada corrección sin citar commits.

## Correcciones posteriores a la entrega inicial
Inicio: 20:32 · Fin: 01:59 del día siguiente

Hechas después de entregar, a partir de revisiones independientes que dirigí con agentes de IA (ver "Uso de IA"); cada hallazgo lo revisé y decidí yo antes de corregirlo. Cada commit pasó `./test.sh` antes de hacerse, salvo uno (el del recorrido de GUIA-EXTENSION): esa corrida falló por un conflicto de entorno (otro contenedor `pregon-db` levantado por la copia desechable con la que se recorrió la guía) y el script auxiliar que usaba no detuvo el commit; `./test.sh` se repitió en verde sobre ese mismo commit, sin cambios. En la última ronda, la primera corrida de la corrección N-6 falló por timeouts de Playwright (sobre todo en Firefox) sin cambios en la interfaz y la repetición sobre el mismo código quedó en verde (R-13). Las decisiones afectadas se actualizaron en su lugar y lo dicen en su contexto.

| Hallazgo | Corrección |
|---|---|
| C-1 `./test.sh` en rojo en una instalación limpia (la prueba de humo esperaba la tabla del listado) | La prueba espera la carga del listado (tabla o mensaje de vacío) antes de registrar |
| m-4 500 sin cuerpo ni `no-store`; fecha con microsegundos | Manejador global: 500 `ERROR_INTERNO` con `no-store` y sin detalles; `fechaAutorizacionContacto` en segundos, el cursor conserva microsegundos (D-12, D-18) |
| M-5 400 por JSON ilegible o tipo inválido sin cuerpo | 400 con `campo: "cuerpo"` o la ruta JSON del campo, código `FORMATO`; 415 si no es JSON (D-15) |
| M-1 Timeouts invertidos (cliente < gateway, API > cliente) | BD 2 s < API 5 s (`RequestTimeouts`, 504 `TIEMPO_AGOTADO`) < cliente 8 s; cancelación propagada y probada; reintento de POST tras 504 probado (D-11, R-12) |
| M-2 La API se conectaba como superusuario | Roles `pregon_owner` y `pregon_app` con mínimo privilegio; triggers `SECURITY DEFINER` con `search_path` fijo (D-02, R-01) |
| M-3 Autenticación abierta si faltaba configuración | Fuera de Development la API no arranca sin `Auth:Authority`/`Auth:Audience`; validación explícita de firma, emisor, audiencia y vigencia (D-22) |
| M-4 Clave de idempotencia reiniciada al editar tras un fallo de red | Clave y copia de la solicitud conservadas hasta una respuesta definitiva; edición bloqueada con aviso y foco en Reintentar (D-27) |
| m-2 Validación espejo inexacta en años < 100; sin tope de edad | Fecha sin la conversión de `Date.UTC`; tope de 120 años en ambas capas, `FUERA_DE_RANGO` (S-09, D-13) |
| m-5 Revocación con fecha anterior ignorada en silencio | Tabla `manifestacion_fuera_de_orden` llenada por el trigger y `db/reconciliacion.sql` (D-34, R-02) |
| m-1 Pruebas con la versión de la política fija | Las pruebas leen la versión de la configuración; pruebas de consistencia entre las tres fuentes y el seed |
| M-5 "Casos obligatorios 1 a 9" que no existen en el enunciado | Pruebas con nombres descriptivos |
| m-1 GUIA-EXTENSION incompleta para un junior | Guía recorrida de verdad, con archivo, comando y resultado esperado por paso; supuestos S-10 a S-12 |
| m-3 k6 optimista (4 páginas fijas, solo inserciones, sin carga mixta) | Páginas aleatorias, escenario frío con `drop_caches`, re-registros y carga mixta (D-32) |
| M-5 Documentación que no correspondía al código | Barrido de README, DECISIONES, INCIDENTE y RIESGOS contra el código y el comportamiento real |
| N-1 `recibida_en` futura (un reloj adelantado anulaba revocaciones posteriores) | La BD asigna `recibida_en` (`DEFAULT clock_timestamp()`, sin `INSERT` de esa columna para `pregon_app`) y un `BEFORE INSERT` rechaza fechas posteriores a la hora de la BD (S-06, D-34, R-02) |
| N-4 Se validaba antes de buscar la `Idempotency-Key` | La clave se busca antes de validar; el reintento devuelve la respuesta guardada aunque cambie la versión vigente (D-16) |
| N-6 Rama muerta `previa.Status is null` con un 409 engañoso | Estado imposible: 500 `ERROR_INTERNO` |
| N-3 El foco del teclado se perdía al paginar | `aria-disabled` en Anterior/Siguiente, prueba Playwright (D-29) |
| N-5 y N-7 Errores sin campo y errores de infraestructura | Registrados en "Si tuviera más tiempo" (8 y 9), sin implementar |
| Mejora no solicitada: estilos | Tailwind CSS solo con clases (sin Flowbite ni JS), mismo marcado y ARIA; foco de 2 px, estados inválido, solo lectura y deshabilitado diferenciados; CSS anterior eliminado (D-35) |
| Etiqueta de esta sección | "Posteriores a la entrega inicial": las primeras cuatro correcciones (C-1, m-4, M-5 de JSON ilegible y M-1) caen dentro de los 120 minutos |
| Ronda final: comentarios en `estilos.ts` e `index.css` | Eliminados; la razón del foco con contorno ya estaba en D-35 |
| Ronda final: margen de 5 min en `recibida_en` (permitía a otro escritor insertar una OTORGADA futura que anulaba una revocación posterior) | Se rechaza cualquier `recibida_en` posterior a `clock_timestamp()`, sin margen (S-06, D-34, R-02) |
| Ronda final: espacios y caracteres invisibles tratados distinto en .NET y en JavaScript | NFC, recorte solo de espacio y tabulador ASCII y `FORMATO` ante caracteres Cc o Cf en nombre y correo, en ambas capas; cuatro vectores (D-13) |
| Ronda final: GUIA-EXTENSION rota por las correcciones (`@ahora` en el INSERT, versión `PT-2027-01` fija en una prueba, `casilla` inexistente, conteos) | Guía corregida y recorrida de principio a fin en una copia desechable hasta `./test.sh` en verde con SMS |
| Ronda final: menores | `USAGE` solo en `prospecto_id_seq`; `X-Content-Type-Options: nosniff` en todas las respuestas y sin encabezado `Server` (D-02, D-12) |
