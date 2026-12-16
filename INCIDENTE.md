# Incidente del 1 de diciembre de 2026 — pantalla de asesores (NAV-2026)

> Las referencias `[NN]` son las líneas del extracto de log del enunciado (hora de Colombia).

## Resumen

La pantalla de los asesores dejó de responder casi una hora, como dice el enunciado. El log lo ubica así: la indisponibilidad crítica (timeouts, errores 500, pool agotado y VERANO-26 caída) va de ~09:02 a ~09:40 [12–29]; contando desde la primera lentitud (08:55 [05]) son ~45 minutos, coherente con "casi una hora". Además, la degradación de NAV-2026 **no se resolvió**: a las 10:15 seguía con p95 de 9,6 s [30], porque la mitigación quitó los amplificadores pero no la causa. El jefe de operaciones concluyó que la causa fue la búsqueda. **La evidencia no lo confirma: la búsqueda fue un amplificador, no la causa raíz.** El listado de NAV-2026 ya tardaba ~10 s antes de que nadie buscara [03, 05] y siguió tardando ~10 s después de desactivar la búsqueda y con menos de un tercio de los asesores [29, 30]. La causa raíz está en la **capa de datos**: la consulta del listado calcula "contactable" con una subconsulta correlacionada por fila, cuenta el total con `count(*)` en cada petición y pagina con `OFFSET`; la búsqueda añadía `ILIKE '%…%'` sin índice. Su costo crece con el tamaño de la campaña, y NAV-2026 es entre ≈64 y ≈185 veces más grande que una campaña típica (ver "Factor de volumen").

Hallazgo adicional de seguridad: el servidor enviaba correo y celular **completos** al navegador, que los enmascaraba solo al pintarlos [06].

## Impacto

| Dimensión | Evidencia |
|---|---|
| Indisponibilidad crítica | ≈ 09:02–09:40: peticiones abandonadas a los 10 s y reintentadas [12–13], pool agotado [17], 500 en VERANO-26 [18–19], 504 [23], hasta 22 % de 500 [26]; termina cuando se desactiva la búsqueda y se revierte el pool [28, 29]. Contando desde la primera lentitud (08:55 [05]) son ~45 min, coherente con el "casi una hora" del enunciado. |
| Degradación no resuelta | NAV-2026 sigue con p95 de 9,7 s a las 09:40 [29] y de 9,6 s a las 10:15 [30], igual que a las 08:55 [05]: la mitigación quitó los amplificadores, no la causa. La pantalla de NAV-2026 sigue fuera del objetivo (≤ 300 ms) al cierre del extracto. |
| Latencia | p95 del listado NAV-2026: 14,9 s [24] → 38,4 s [26] → 9,7 s [29] → 9,6 s [30]. Objetivo del corte: ≤ 300 ms. |
| Errores | Hasta 22 % de respuestas 500 [26]; 504 del gateway [23]. |
| Otras campañas | VERANO-26, que no tenía ningún problema propio (112 ms [01]), llegó a p95 de 31,2 s [24] y a 500 por falta de conexiones [18, 19]. |
| Personas | De 140 asesores conectados al inicio del turno [07] quedaban 40 a las 10:15 [30]; el log no dice por qué se desconectaron, pero durante la indisponibilidad las llamadas atendidas no se podían registrar ni consultar. |
| Infraestructura | CPU de la BD 97–100 % [20, 26]; 41.000 IOPS frente a 2.500 normales [20]. |
| Legal (Ley 1581) | Datos personales completos expuestos en el navegador de equipos compartidos [06]. |

## Línea de tiempo

| Hora | Línea | Hecho | Lectura |
|---|---|---|---|
| 08:55:03 | [01] | VERANO-26 página 1 en 112 ms. | Línea base sana: el sistema funciona con una campaña típica (VERANO-26, ≈64–185 veces más pequeña). |
| 08:55:40 | [02] | CC-114 pide NAV-2026 página 1. | Aún turno anterior (35 asesores), sin búsqueda. |
| 08:55:50 | [03] | `SELECT count(*) … (SELECT a.estado … ORDER BY a.creado_en DESC LIMIT 1) = 'OTORGADA'` tarda **9.802 ms**. | El conteo con subconsulta correlacionada recorre todos los prospectos de la campaña y, por cada uno, su historial. |
| 08:55:50 | [04] | La consulta de datos de la misma página tarda 46 ms. | La página 1 es barata; lo caro es contar el total. |
| 08:55:50 | [05] | Respuesta 200 en **9.914 ms**. | **Ya hay ~10 s por petición sin búsqueda y sin carga.** |
| 08:55:50 | [06] | 50 registros con correo y celular completos; la pantalla los enmascara al pintarlos. | Hallazgo de seguridad. |
| 09:00:00 | [07] | 140 asesores conectados (antes 35). | La carga se multiplica por 4. |
| 09:02:11 | [08–11] | "m", "ma", "mar", "mari" en 450 ms: una petición por tecla. | Sin *debounce* ni cancelación. |
| 09:02:21 | [12–13] | A los 10 s el navegador abandona y reintenta **de inmediato** (1 de 3). | Timeout del cliente (10 s) menor que el del gateway (15 s) + reintento sin espera. |
| 09:02:23 | [14] | Búsqueda: `ILIKE '%' \|\| $2 \|\| '%'` sobre nombre y correo + subconsulta correlacionada: **11.806 ms**. | `ILIKE` con comodín inicial no usa índices B-tree: recorre toda la campaña. |
| 09:02:23 | [15] | La API responde a los 11,8 s, cuando el navegador ya no esperaba. | Trabajo desperdiciado: la BD sigue ocupada para nadie. |
| 09:03:40 | [16] | 2.870 solicitudes por minuto al listado (promedio 310). | ×9,3 con solo ×4 asesores: el resto lo ponen las teclas y los reintentos. |
| 09:04:12 | [17] | Pool 20/20 en uso, 214 solicitudes en espera. | Las conexiones están ocupadas por consultas de ~10 s. |
| 09:04:42 | [18–19] | VERANO-26 recibe 500 tras esperar 30 s una conexión; CC-087 ve el error. | El pool es compartido: una campaña tumba a las demás. |
| 09:05:15 | [20] | CPU BD 97 %, 41.000 IOPS. | Recorridos completos de tabla y de historial. |
| 09:06:02 | [21–22] | Página 380: `OFFSET 18950 LIMIT 50` tarda **6.214 ms**. | `OFFSET` lee y descarta 18.950 filas (cada una con su subconsulta). |
| 09:07:30 | [23] | Gateway: 504 tras 15 s en una búsqueda. | Consecuencia, no causa. |
| 09:08:00 | [24] | p95 NAV-2026 14,9 s; VERANO-26 31,2 s. | VERANO-26 está peor porque además espera el pool. |
| 09:12:45 | [25] | Se sube el pool de 20 a 60 y el timeout del gateway de 15 a 60 s. | Mitigación equivocada. |
| 09:20:00 | [26] | CPU 100 %, p95 NAV-2026 38,4 s, 22 % de 500. | **Empeora**: más consultas caras en paralelo sobre la misma CPU. |
| 09:21:10 | [27] | 58 sesiones activas, 51 ejecutando el listado de NAV-2026. | La BD está saturada por una sola consulta. |
| 09:31:00 | [28] | Se revierten pool (20) y gateway (15 s); se desactiva la búsqueda. | |
| 09:40:00 | [29] | p95 NAV-2026 **9,7 s**; VERANO-26 140 ms; 0,4 % de 500. | Sin búsqueda, NAV-2026 vuelve a ~10 s, **igual que a las 08:55 [05]**. |
| 10:15:00 | [30] | 40 asesores; p95 NAV-2026 **9,6 s**; VERANO-26 110 ms. | Con menos carga que al inicio del turno, NAV-2026 sigue en ~10 s: el problema no depende de la carga. |

## Hipótesis

| # | Hipótesis | Veredicto | Evidencia |
|---|---|---|---|
| H1 | **Fue la búsqueda** (conclusión del jefe de operaciones). | **Descartada como causa raíz; confirmada como amplificador.** | En contra: a las 08:55, sin búsqueda y con 35 asesores, NAV-2026 ya tardaba 9,9 s [03, 05]; con la búsqueda desactivada siguió en 9,7 s [29] y 9,6 s [30]. A favor de que amplificó: petición por tecla [08–11], reintentos inmediatos [12–13], consulta de 11,8 s [14], ×9 de tráfico [16], 504 [23]. Desactivarla quitó el pico (22 % → 0,4 % de 500 [26, 29]) y le devolvió el pool a VERANO-26, pero no arregló NAV-2026. |
| H2 | Fue la carga del cambio de turno (140 asesores). | Descartada como causa raíz; amplificador. | La lentitud existe antes [05] y después, con 40 asesores [30]. La carga multiplicó un costo que ya era inaceptable [07, 16]. |
| H3 | Faltaban conexiones en el pool. | **Descartada.** | Subir el pool a 60 empeoró todo: CPU 100 %, p95 38,4 s, 22 % de 500 [25–27]. El cuello de botella es la CPU/E/S de la BD, no el número de conexiones; el pool lleno [17] es un síntoma. |
| H4 | Red o gateway. | **Descartada.** | VERANO-26 responde en 112 ms antes [01] y en 110–140 ms después [29, 30] por la misma red y el mismo gateway. Los 504 [23] son consecuencia de consultas lentas. |
| H5 | **La consulta del listado (capa de datos).** | **Confirmada: causa raíz.** | `count(*)` con subconsulta correlacionada: 9,8 s [03]. `OFFSET` profundo: 6,2 s [22]. `ILIKE '%…%'` + subconsulta: 11,8 s [14]. Lentitud estable en NAV-2026 sin búsqueda y con poca carga [29, 30] mientras VERANO-26 está sano [29, 30]: el costo depende del tamaño de la campaña, no del tráfico. |

## Factor de volumen

El enunciado dice que NAV-2026 "supera 1,18 millones de prospectos y 3,4 millones de manifestaciones" y que "una campaña típica, como VERANO-26, tiene 18.400", sin decir 18.400 de qué (supuesto S-08 en DECISIONES.md):

| Si 18.400 son… | Factor |
|---|---|
| prospectos | 1,18 M / 18.400 ≈ **64×** |
| manifestaciones | 3,4 M / 18.400 ≈ **185×** |

La conclusión no cambia con ninguna de las dos lecturas: el mismo código responde en ~110 ms con VERANO-26 [01, 30] y en ~10 s con NAV-2026 [05, 30], es decir, el costo crece con el tamaño de la campaña y no con el tráfico. El script de volumen usa la lectura de manifestaciones (VERANO-26: 9.200 prospectos y 18.400 manifestaciones).

## Causa raíz (capa de datos)

La consulta del listado no escala con el tamaño de la campaña:

1. **"Contactable" por subconsulta correlacionada** [03, 04, 14]: por cada prospecto de la campaña se busca su última manifestación de CONTACTO (`ORDER BY a.creado_en DESC LIMIT 1`). Con 1,18 M prospectos y 3,4 M manifestaciones, cada petición recorre la campaña completa y su historial. VERANO-26 es ≈64–185 veces más pequeña y por eso respondía en ~110 ms [01, 30].
2. **`count(*)` en cada petición** [03]: para mostrar el total de páginas se cuenta toda la campaña cada vez; es el 99 % del tiempo de la página 1 (9.802 de 9.914 ms [03–05]).
3. **Paginación con `OFFSET`** [22]: la página 380 obliga a producir y descartar 18.950 filas, cada una con su subconsulta (6,2 s).
4. **`ILIKE '%…%'` sin índice** [14]: con el comodín al inicio no hay índice B-tree utilizable; recorre todos los nombres y correos.

No es un problema de la interfaz ni de la infraestructura: la misma consulta tarda ~10 s con 40 usuarios [30].

## Amplificadores

| Amplificador | Capa | Evidencia | Efecto |
|---|---|---|---|
| Una petición por tecla, sin *debounce* ni cancelación | Cliente | [08–11] | 4 consultas de ~12 s por una palabra. |
| Reintentos inmediatos (hasta 3) | Cliente | [12–13] | Cada timeout genera otra consulta cara sin esperar. |
| Timeout del cliente (10 s) menor que el del gateway (15 s) | Cliente / gateway | [12, 15, 23] | El navegador abandona y reintenta mientras el servidor sigue ejecutando la consulta original: trabajo duplicado. |
| Cambio de turno: 35 → 140 asesores | Operación | [07, 16] | ×4 usuarios, ×9 tráfico. |
| Pool de conexiones compartido entre campañas | Servidor | [17–19, 24] | Las consultas de NAV-2026 acaparan las 20 conexiones; VERANO-26 falla esperando 30 s. |
| Subir el pool a 60 y el gateway a 60 s | Operación | [25–27] | Más consultas caras en paralelo sobre una CPU ya saturada, y esperas más largas: empeoró p95 y errores. |

## Hallazgo de seguridad [06]

El listado enviaba correo y celular **completos** al navegador y la pantalla los enmascaraba al pintarlos [06] (la consulta [04] selecciona `p.correo, p.celular`). Cualquiera con las herramientas de desarrollo, una extensión, un proxy o un volcado de memoria del equipo veía los datos completos, en equipos compartidos entre turnos. Contradice el requisito de la Ley 1581 del enunciado ("el asesor solo ve correo y celular enmascarados"). Debe tratarse como incidente de seguridad de datos personales aparte (evaluar si hay que reportarlo).

## Corrección en este corte

| Problema | Corrección | Dónde |
|---|---|---|
| Subconsulta correlacionada | Proyección `contacto_estado`/`contacto_en` en `prospecto`, mantenida por un trigger `AFTER INSERT` en `autorizacion` (funciona también con las revocaciones que inserta la línea de privacidad). | `db/schema.sql`, D-03 |
| `count(*)` + `OFFSET` | Paginación keyset con cursor opaco (`(contacto_en, id) < (…)`), 51 filas, sin total. | `ListarHandler.cs`, D-18 |
| Recorridos completos | Índice parcial `(campana_origen, contacto_en DESC, id DESC) WHERE contacto_estado = 'OTORGADA'`. Medido con 1,2 M prospectos / 3,5 M manifestaciones: 0,2–0,3 ms en la página 1, en la 380 y en la última (README). | `db/schema.sql`, D-04 |
| Búsqueda con `ILIKE` | No se implementa búsqueda. | D-20 |
| Petición por tecla, sin cancelación | No hay búsqueda; el listado cancela la petición anterior con `AbortController`. | `ListadoContactables.tsx` |
| Reintentos inmediatos | Backoff exponencial con jitter (nunca inmediato), máximo 3 intentos, solo ante errores de red/502/503/504. | `cliente.ts`, D-27 |
| Timeouts desalineados | Escalonados de adentro hacia afuera: BD 2 s (espera de conexión y de comando) < presupuesto de la API 5 s (`RequestTimeouts`, 504 `TIEMPO_AGOTADO`) < cliente 8 s. La cancelación del navegador llega a PostgreSQL (`RequestAborted` → Dapper → Npgsql). El gateway (15 s) queda fuera de nuestro control: debe configurarse por debajo del cliente (R-12). | `appsettings.json`, `Presupuesto.cs`, D-11 |
| Pool | 20 conexiones con espera máxima de 2 s (falla rápido en vez de encolar 30 s). | D-11 |
| PII en el navegador [06] | Enmascaramiento en el servidor; `Cache-Control: no-store`; nada en el almacenamiento del navegador. | `Enmascarado`, D-19, D-12, D-28 |

## Prevención

1. **Prueba de carga con volumen real en el pipeline**: k6 contra el listado con 1,2 M prospectos (`perf/`), con páginas aleatorias en todo el rango, en frío y en carga mixta con 140 asesores registrando, y umbral p95 ≤ 300 ms. Si se hubiera corrido con NAV-2026 antes del 1 de diciembre, el problema se habría visto antes del lanzamiento.
2. **Revisión de `EXPLAIN (ANALYZE, BUFFERS)`** obligatoria en todo cambio de SQL de rutas calientes (`db/explain-listado.sql`).
3. **Observabilidad**: `pg_stat_statements` y alertas por p95 por endpoint y por campaña; `statement_timeout` por rol de aplicación.
4. **Aislamiento**: límite de peticiones por asesor en el gateway; si una campaña puede degradar a otras, pools o réplicas de lectura separados (bulkhead).
5. **Runbook**: ante saturación de CPU, no subir el pool ni los timeouts [25–27]; desactivar funciones costosas por *feature flag* y revisar `pg_stat_activity`.
6. **Funciones nuevas con costo variable** (como una búsqueda) solo con índice adecuado (`pg_trgm`), longitud mínima, *debounce*, cancelación y su propia prueba de carga.
