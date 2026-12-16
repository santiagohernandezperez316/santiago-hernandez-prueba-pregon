# Guía de extensión: agregar la finalidad SMS de extremo a extremo

Para alguien que empieza. Sigue los pasos **en orden**: cada uno dice qué archivo tocar, qué comando correr para comprobarlo y qué resultado esperar. Si el resultado no es el esperado, no sigas: vuelve a leer el paso. Todos los comandos se corren desde la raíz del repositorio en Git Bash (en Windows) o bash.

Antes de empezar: `./test.sh` debe terminar con `==> OK: todas las pruebas pasaron` sobre la rama de la que partes. Cierra cualquier API (`dotnet run`, puerto 5080) o interfaz (`npm run dev`, puerto 5173) que tengas abierta: `dotnet test` no puede sobrescribir la API en ejecución y Playwright **reutiliza** un servidor que ya esté en el 5173 (`reuseExistingServer`), así que probaría tu interfaz vieja y no la que estás cambiando.

## 0. Supuestos de negocio de esta guía

Son **supuestos** (no decisiones confirmadas con negocio ni con cumplimiento): están en la tabla de Supuestos de `DECISIONES.md` con lo que cambiaría si fueran falsos. Confírmalos con tu líder antes de empezar.

| Pregunta | Supuesto | En DECISIONES.md |
|---|---|---|
| ¿Qué cubre SMS? | "SMS: mensajes de texto al celular". | — (texto de la casilla) |
| ¿Cambia la versión de la política? | **Sí.** El titular debe aceptar un texto que describa la finalidad nueva: `PT-2027-01` en esta guía, como ejemplo. | S-10 |
| ¿SMS afecta a "contactable"? | **No.** "Contactable" sigue siendo la última manifestación de CONTACTO; el listado no cambia. | S-11 |
| ¿Qué pasa con los prospectos existentes? | **Nada.** No tienen manifestación de SMS hasta que manifiesten algo en un registro nuevo; no se crean manifestaciones retroactivas. | S-12 |

Conceptos que debes tener claros (glosario del enunciado y `DECISIONES.md`):
- Una **manifestación** es una fila en `autorizacion`. Nunca se modifica ni se borra (D-02).
- Cada finalidad llega como **booleano explícito**; ausente es un error `REQUERIDO`, nunca `false` (D-15).
- La validación existe **dos veces** (C# y TypeScript) y se prueba con los **mismos vectores** de `casos-validacion.json` (D-13).
- La versión vigente de la política vive en **tres** lugares que deben coincidir: `backend/src/Pregon.Api/appsettings.json`, `casos-validacion.json` y `frontend/src/config.ts`. Hay pruebas que fallan si no coinciden (`VersionPoliticaTests` en xUnit y "versión de la política" en Vitest).
- Convención de nombres: negocio en español, técnico en inglés (D-24). Sin comentarios en el código (D-25).

## 1. Base de datos

**Archivo:** `db/schema.sql`

1.1. En `CREATE TABLE autorizacion`, amplía el CHECK de la columna `finalidad`:
```sql
finalidad         text NOT NULL CHECK (finalidad IN ('CONTACTO', 'CORREO', 'SMS')),
```

1.2. En el seed de `politica` (`INSERT INTO politica (version, texto_corto) VALUES …`), agrega la versión nueva **sin borrar las anteriores** (hay manifestaciones que las referencian). El texto corto debe **terminar** en la versión, igual que el de `PT-2026-03`:
```sql
('PT-2027-01', 'Autorizo a Pregón Mercadeo Directo S.A.S. a tratar mis datos personales para las finalidades que marqué, según su política de tratamiento PT-2027-01')
```

1.3. **No toques** `fn_autorizacion_proyeccion` ni `trg_autorizacion_proyeccion`: el trigger tiene `WHEN (NEW.finalidad = 'CONTACTO')`, así que SMS no afecta la proyección (S-11). Tampoco hace falta tocar los `GRANT`: `pregon_app` ya puede insertar cualquier fila en `autorizacion`.

**Verifica:**
```bash
docker compose down -v && docker compose up -d --wait db
docker compose exec -T db psql -U pregon_owner -d pregon -c "\d autorizacion" | grep finalidad_check
docker compose exec -T db psql -U pregon_owner -d pregon -c "SELECT version FROM politica ORDER BY version"
```
**Esperado:** `"autorizacion_finalidad_check" CHECK (finalidad = ANY (ARRAY['CONTACTO'::text, 'CORREO'::text, 'SMS'::text]))` y tres versiones: `PT-2025-01`, `PT-2026-03`, `PT-2027-01`. Si `docker compose up` falla con `Falta la variable de entorno PREGON_…_PASSWORD`, estás corriendo el contenedor sin `docker-compose.yml`.

1.4. Para bases que ya existen (no hay herramienta de migraciones, D-01), crea `db/agregar-sms.sql` para operación; se corre como `pregon_owner`. El nombre de la restricción es `autorizacion_finalidad_check` (lo viste en la verificación anterior). El texto de la política es el mismo de 1.2, completo:
```sql
BEGIN;
ALTER TABLE autorizacion DROP CONSTRAINT autorizacion_finalidad_check;
ALTER TABLE autorizacion ADD CONSTRAINT autorizacion_finalidad_check CHECK (finalidad IN ('CONTACTO', 'CORREO', 'SMS'));
INSERT INTO politica (version, texto_corto) VALUES
    ('PT-2027-01', 'Autorizo a Pregón Mercadeo Directo S.A.S. a tratar mis datos personales para las finalidades que marqué, según su política de tratamiento PT-2027-01')
    ON CONFLICT (version) DO NOTHING;
COMMIT;
```

**Verifica** (se puede correr sobre la base que acabas de crear; el `ON CONFLICT` lo hace repetible):
```bash
MSYS_NO_PATHCONV=1 docker compose exec -T db psql -U pregon_owner -d pregon -v ON_ERROR_STOP=1 -f /db/agregar-sms.sql
```
**Esperado:** `BEGIN`, `ALTER TABLE`, `ALTER TABLE`, `INSERT 0 0` (en una base vieja, `INSERT 0 1`) y `COMMIT`. `MSYS_NO_PATHCONV=1` evita que Git Bash convierta `/db/…` en una ruta de Windows; en Linux o macOS no hace falta.

## 2. Versión vigente de la política (los tres lugares)

| Archivo | Cambio |
|---|---|
| `backend/src/Pregon.Api/appsettings.json` | `"Politica": { "VersionVigente": "PT-2027-01" }` |
| `casos-validacion.json` | `"versionVigente": "PT-2027-01"` y, dentro de `base`, `"versionPolitica": "PT-2027-01"` |
| `frontend/src/config.ts` | `VERSION_POLITICA = 'PT-2027-01'` y `TEXTO_POLITICA` con el texto nuevo (el mismo de 1.2) |

No cambies `Politica.Anterior` en `backend/tests/Pregon.Api.Tests/Integracion/Politica.cs` (`PT-2025-01`): sigue siendo una versión no vigente. Las pruebas del backend leen la vigente de `appsettings.json` (`Politica.Vigente`) y las de la interfaz de `config.ts`, así que no hay que tocarlas por la versión (la prueba que simula un cambio de versión vigente usa `Politica.Vigente + "-SIGUIENTE"`, que nunca coincide con la vigente). `perf/comun.js` también trae una versión por defecto; se cambia en el paso 7. Los `INSERT` con `'PT-2026-03'` dentro del SQL de las pruebas son manifestaciones históricas con una política que sigue existiendo: tampoco se tocan.

**Verifica:**
```bash
dotnet test backend/Pregon.slnx --filter "FullyQualifiedName~VersionPoliticaTests"
npm --prefix frontend test -- -t "versión de la política"
```
**Esperado:** ambas en verde (2 pruebas en xUnit; 1 en Vitest). Si falla, una de las tres fuentes o el seed no tiene la versión nueva. En este punto `dotnet test backend/Pregon.slnx` y `npm --prefix frontend test` completos siguen en verde.

## 3. Vectores compartidos (escríbelos antes del código)

**Archivo:** `casos-validacion.json` (lo leen xUnit **y** Vitest).

3.1. En `base.finalidades` agrega `"SMS": false`.

3.2. Tres casos **reemplazan** `finalidades` completo; ahora también deben decir algo de SMS:
- `"valido: ninguna finalidad otorgada (false explícito)"`: `{ "CONTACTO": false, "CORREO": false, "SMS": false }`.
- `"finalidad CONTACTO ausente"`: `{ "CORREO": true, "SMS": true }`.
- `"finalidades ausentes"`: agrega `{ "campo": "finalidades.SMS", "codigo": "REQUERIDO" }` **al final** de `errores` (el orden de los errores es el orden de las reglas).

3.3. Agrega dos casos nuevos junto a los de finalidades:
```json
{ "descripcion": "finalidad SMS ausente", "cambios": { "finalidades": { "CONTACTO": true, "CORREO": false } }, "errores": [ { "campo": "finalidades.SMS", "codigo": "REQUERIDO" } ] },
{ "descripcion": "valido: solo SMS otorgada", "cambios": { "finalidades": { "CONTACTO": false, "CORREO": false, "SMS": true } }, "errores": [] },
```

**Verifica (deben FALLAR, porque aún no hay código):**
```bash
dotnet test backend/Pregon.slnx --filter "FullyQualifiedName~Casos_compartidos"
npm --prefix frontend test -- src/validacion
```
**Esperado:** en xUnit fallan `finalidades ausentes` y `finalidad SMS ausente`, cada uno en dos pruebas (`Casos_compartidos` del validador y `Casos_compartidos_por_HTTP`); en Vitest fallan esos mismos dos casos. Los casos válidos pasan, porque hoy un `SMS` desconocido se ignora (S-05).

## 4. Servidor (C#)

| Paso | Archivo | Cambio |
|---|---|---|
| 4.1 | `backend/src/Pregon.Api/Dominio/Reglas.cs` | En la clase `Finalidad`, agrega `public const string Sms = "SMS";`. |
| 4.2 | `backend/src/Pregon.Api/Features/Prospectos/Registrar/RegistrarRequest.cs` | En el record `FinalidadesRequest`, agrega un tercer parámetro `[property: JsonPropertyName("SMS")] bool? Sms`. El nombre JSON va en mayúsculas, igual que `CONTACTO` y `CORREO`. |
| 4.3 | `backend/src/Pregon.Api/Features/Prospectos/Registrar/RegistrarValidator.cs` | En el record `RegistroValido`, agrega `bool Sms` después de `bool Correo`. En el método `Validar`, justo después de la regla de `finalidades.CORREO`, agrega `if (r.Finalidades?.Sms is null) Error("finalidades.SMS", CodigoError.Requerido, "Indique si autoriza la finalidad SMS");`. En el `return` final, pasa `r.Finalidades.Sms!.Value` después de `r.Finalidades.Correo!.Value`. |
| 4.4 | `backend/src/Pregon.Api/Features/Prospectos/Registrar/RegistrarHandler.cs` | En el método `Handle`, en la sentencia `INSERT INTO autorizacion (…) VALUES …`, agrega una tercera fila `(@id, @fSms, @estadoSms, @version, @canal, @asesorId)` (sin `recibida_en`: la asigna la BD y `pregon_app` no puede escribirla) y, en el objeto anónimo de parámetros de esa misma sentencia, `fSms = Finalidad.Sms, estadoSms = EstadoAutorizacion.DesdeCasilla(datos.Sms),`. |
| 4.5 | `backend/tests/Pregon.Api.Tests/Dominio/ReglasTests.cs` | **Sin este paso el proyecto de pruebas no compila** (`error CS7036`), porque la prueba `Datos_validos_quedan_normalizados` construye los records con argumentos posicionales: `new FinalidadesRequest(true, false)` pasa a `new FinalidadesRequest(true, false, false)`, y en el `RegistroValido` esperado agrega `false` (Sms) después de `true, false`. |

No cambies nada en `Features/Prospectos/ListarContactables/`: el listado no muestra finalidades.

**Verifica:**
```bash
dotnet build backend/Pregon.slnx
dotnet test backend/Pregon.slnx --filter "FullyQualifiedName~Casos_compartidos"
```
**Esperado:** `0 Error(s)` y todos los `Casos_compartidos` en verde. Si ves `error CS7036` en `ReglasTests.cs`, te faltó el paso 4.5.

## 5. Pruebas del servidor

Corre todas: `dotnet test backend/Pregon.slnx`. **Esperado ahora:** fallan **14** pruebas, todas de integración: las que registran sin `SMS` en el cuerpo (responden 422 `finalidades.SMS REQUERIDO`; entre ellas `Error_inesperado_en_el_registro_responde_500_sin_datos_personales`, que ya no llega a la BD) y las que cuentan manifestaciones (cada registro crea **3**, no 2). Son 10 de `RegistrarTests` (`Maria_existente_…`, `Prospecto_nuevo_…`, `El_mismo_correo_en_NFD_y_en_NFC_…`, `Julian_menor_de_edad_…`, `Version_anterior_de_la_politica_…`, `Misma_clave_dos_veces_…`, `Misma_clave_en_paralelo_…`, `Reintento_con_la_misma_clave_…`, `Misma_clave_con_otros_datos_…`, `Dos_asesores_…`) y una de cada uno de `ListarTests`, `ErroresTests`, `AutenticacionTests` y `PresupuestoTests` (en `TimeoutsTests.cs`). Corrígelas así:

1. **Cuerpos de las pruebas.** Agrega `SMS = false` a **cada** `finalidades = new { CONTACTO = …, CORREO = … }` de `backend/tests/Pregon.Api.Tests/Integracion/`. Son 8; para encontrarlas:
   ```bash
   grep -rn "finalidades = new" backend/tests --include=*.cs
   ```
   Quedan así: `finalidades = new { CONTACTO = true, CORREO = false, SMS = false }` (respeta los valores de `CONTACTO` y `CORREO` que ya tenían). `Andres_con_celular_de_9_digitos_*` no falla (revisa solo el primer error), pero cámbialo igual para que su cuerpo sea válido salvo el celular.

2. **Conteos de manifestaciones** (cada registro crea 3):

| Archivo | Cambio |
|---|---|
| `backend/tests/Pregon.Api.Tests/Integracion/RegistrarTests.cs` | En `Maria_existente_se_actualiza_con_200_y_conserva_su_historial`, `Assert.Equal(2, nuevas.Count)` pasa a `3` y, debajo, agrega `Assert.Contains(nuevas, m => m is { Finalidad: "SMS", Estado: "NO_OTORGADA" });`. En `Prospecto_nuevo_responde_201_con_el_siguiente_id`, `Historial(1004)).Count` pasa de `2` a `3`. Los **cuatro** `Assert.Equal(7L, … count(*) FROM autorizacion)` (5 del seed + 2) pasan a `8L`. En `Dos_asesores_registran_a_la_misma_persona_a_la_vez_sin_duplicar`, `Assert.Equal(4, (await Historial(id)).Count)` pasa a `6`. Los `5L` (solo el seed) no cambian. |
| `backend/tests/Pregon.Api.Tests/Integracion/TimeoutsTests.cs` | En la clase `PresupuestoTests`, `7L` pasa a `8L`. |
| `backend/tests/Pregon.Api.Tests/Integracion/AutenticacionTests.cs` | En `Con_token_valido_guarda_el_id_del_asesor_en_cada_manifestacion`, `2L` pasa a `3L`. |

3. **Prueba nueva** en `backend/tests/Pregon.Api.Tests/Integracion/EsquemaTests.cs`: insertar una manifestación `SMS` `OTORGADA` para 1003 (con `recibida_en` pasada, p. ej. `'2026-12-01T12:00:00Z'`) no cambia `contacto_estado` (sigue `OTORGADA`), y una con `finalidad = 'WHATSAPP'` lanza `PostgresException` (CHECK). Guíate por `Manifestacion_de_correo_no_cambia_la_proyeccion_de_contacto`.

**Verifica:** `dotnet test backend/Pregon.slnx`. **Esperado:** `Failed: 0` y **cinco pruebas más** que al empezar: cuatro por los dos vectores nuevos del paso 3 (cada vector corre en el validador y por HTTP) y la de `EsquemaTests`.

## 6. Interfaz (React)

| Paso | Archivo | Cambio |
|---|---|---|
| 6.1 | `frontend/src/validacion/validar.ts` | En el tipo `SolicitudRegistro`, dentro de `finalidades`, agrega `SMS?: boolean \| null`. En la función `validar`, después de la regla de `finalidades.CORREO`, agrega la de `finalidades.SMS` con el **mismo** código y mensaje que en C#: `if (typeof r.finalidades?.SMS !== 'boolean') error('finalidades.SMS', CodigoError.Requerido, 'Indique si autoriza la finalidad SMS')`. |
| 6.2 | `frontend/src/components/FormularioRegistro.tsx` | En el tipo `Valores` agrega `finalidadSms: boolean`, y en `VACIO`, `finalidadSms: false` (**desmarcada**). En `ID_DE_CAMPO`, agrega `'finalidades.SMS': 'campo-finalidad-sms'` después de la de CORREO (el orden define a qué campo va el foco). En la función `solicitud`, agrega `SMS: valores.finalidadSms` dentro de `finalidades`. Copia completo el `<div>` que envuelve la casilla de CORREO (el que contiene `id="campo-finalidad-correo"`, desde su `<div className="my-2 grid …">` hasta su `</div>`), pégalo debajo, dentro del mismo `<fieldset>`, y cambia el `id` (`campo-finalidad-sms`, también en el `htmlFor` de la etiqueta), el `checked`, el `onChange` (`cambiar('finalidadSms', …)`), los textos de `errorDe`/`describir`/`textoError` a `'finalidades.SMS'` y la etiqueta: "SMS: mensajes de texto al celular". Deja `disabled={bloqueado}` igual que en las otras casillas (D-27). |
| 6.3 | `frontend/src/components/FormularioRegistro.test.tsx` | En `tras un registro exitoso limpia el formulario…`, el cuerpo esperado lleva `finalidades: { CONTACTO: true, CORREO: false, SMS: false }`. En `las casillas de finalidades aparecen desmarcadas…`, agrega `expect(screen.getByLabelText(/^SMS/)).not.toBeChecked()`. En `tras un fallo de red bloquea la edición…`, agrega `expect(screen.getByLabelText(/^SMS/)).toBeDisabled()`. |
| 6.4 | `frontend/e2e/pantalla.spec.ts` | En la prueba de teclado, agrega `'campo-finalidad-sms'` después de `'campo-finalidad-correo'` en el orden esperado. |

`frontend/e2e-smoke/registro-real.spec.ts` no requiere cambios: la casilla SMS queda desmarcada, que envía `false` explícito. Las pruebas de Playwright ubican los campos con `getByLabel('Celular', { exact: true })`: la etiqueta nueva ("…al **celular**") también contiene la palabra, y sin `exact` Playwright encontraría dos campos (`strict mode violation`). Si agregas una prueba e2e nueva, usa `exact: true`.

**Verifica:**
```bash
npm --prefix frontend run build
npm --prefix frontend test
(cd frontend && npx playwright test)
```
**Esperado:** el build sin errores de tipos; Vitest con `0 failed` (dos pruebas más que al empezar: las de los vectores nuevos); Playwright con todas las pruebas en verde en cada navegador, incluido el escaneo de accesibilidad (la casilla nueva también debe pasarlo). Si la prueba de teclado dice que falta `campo-finalidad-sms`, tienes otro `npm run dev` abierto y Playwright lo está reutilizando: ciérralo y repite.

## 7. Pruebas de rendimiento

`perf/comun.js` (función `registrar`) arma el cuerpo del registro que usan `perf/registro.js` y `perf/mixto.js`. Dos cambios en ese archivo:
- En `finalidades`, agrega `SMS: false`.
- La constante `VERSION_POLITICA` toma `__ENV.VERSION_POLITICA` y, si no viene, un valor por defecto: cámbialo de `'PT-2026-03'` a `'PT-2027-01'`. Es un cuarto lugar con la versión, que ninguna prueba compara; si lo olvidas, k6 recibirá 422 en cada registro.

k6 no corre dentro de `./test.sh`. **Verifica** con una corrida corta, solo con registros nuevos (los re-registros necesitan la carga de volumen), con la API arriba (`dotnet run --project backend/src/Pregon.Api`, en otra terminal):
```bash
MSYS_NO_PATHCONV=1 docker run --rm -v "$(pwd -W 2>/dev/null || pwd)/perf:/perf" -e API_URL=http://host.docker.internal:5080 -e VUS=2 -e DURACION=5s -e PROPORCION_REREGISTROS=0 grafana/k6 run --quiet /perf/registro.js
```
**Esperado:** `checks_succeeded` en 100 % y `http_req_failed` en 0 %. `MSYS_NO_PATHCONV=1` y `pwd -W` son para Git Bash (sin ellos convierte `/perf/…` en una ruta de Windows y k6 no encuentra el script); en bash no estorban. Cierra la API antes del paso 9.

## 8. Documentación

- `README.md`: el ejemplo del cuerpo del POST y la tabla de campos de error (`finalidades.SMS` → `REQUERIDO`).
- `DECISIONES.md`: una entrada nueva ("Finalidad SMS independiente de la contactabilidad"), con alternativas, y la confirmación (o no) de los supuestos S-10 a S-12.

## 9. Verificación final

```bash
docker compose down -v
./test.sh
```
**Esperado:** `==> OK: todas las pruebas pasaron` (xUnit, build, Vitest, Playwright + axe y la prueba de humo contra la API real).

Prueba a mano también (con la base del paso 9 arriba, la API con `dotnet run --project backend/src/Pregon.Api` y la interfaz con `cd frontend && npm run dev`, cada una en su terminal): abre http://localhost:5173, registra desde la pantalla a alguien con solo SMS marcado y revisa
```bash
docker compose exec -T db psql -U pregon_owner -d pregon -c "SELECT finalidad, estado, version_politica FROM autorizacion ORDER BY id DESC LIMIT 3"
```
**Esperado:** la pantalla anuncia "Prospecto registrado: P-…. No es contactable." y la consulta devuelve tres filas: `SMS OTORGADA`, `CORREO NO_OTORGADA`, `CONTACTO NO_OTORGADA`, todas con `PT-2027-01`. Esa persona no aparece en el listado de contactables (no otorgó CONTACTO).

Esta guía se recorrió completa, paso a paso, en una copia desechable del repositorio: los resultados "Esperado" de cada paso son los que se obtuvieron.

## Errores que debes evitar

1. **Marcar la casilla SMS por defecto.** Ninguna casilla aparece marcada de antemano (requisito legal).
2. **Tratar SMS ausente como `false`** (`r.Finalidades?.Sms ?? false`). Debe ser un error `REQUERIDO`.
3. **Crear manifestaciones retroactivas** para prospectos existentes, con cualquier estado y por cualquier vía (script, migración, job): una manifestación solo existe cuando el titular la hizo, y cada una es la prueba ante la SIC (S-12). `UPDATE`/`DELETE` sobre `autorizacion` además fallan por diseño (privilegios y trigger, D-02).
4. **Cambiar la validación en una sola capa.** Si `dotnet test` pasa y `npm --prefix frontend test` falla (o al revés), te faltó el espejo o el vector.
5. **Olvidar el `JsonPropertyName("SMS")`** o escribirlo en minúsculas: el servidor no leería la casilla y respondería `REQUERIDO` siempre.
6. **Tocar el trigger de proyección o el índice del listado.** SMS no define quién es contactable (S-11).
7. **Cambiar la versión de la política en uno solo de los tres lugares** (paso 2) o borrar del seed la versión anterior.
8. **Desplegar el servidor sin la interfaz** (o al revés): el servidor exigirá `SMS` y la versión nueva. Se despliegan juntos (R-08).
9. **Agregar comentarios en el código** para explicar el cambio: las razones van en `DECISIONES.md` (D-25).
