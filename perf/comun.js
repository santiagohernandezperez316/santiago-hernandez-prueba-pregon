import http from 'k6/http'
import encoding from 'k6/encoding'
import exec from 'k6/execution'
import { check } from 'k6'

export const BASE = __ENV.API_URL || 'http://localhost:5080'
export const CAMPANA = __ENV.CAMPANA || 'NAV-2026'
export const VERSION_POLITICA = __ENV.VERSION_POLITICA || 'PT-2026-03'

const DESDE = Date.parse(__ENV.FECHA_DESDE || '2026-12-01T05:00:00Z')
const HASTA = Date.parse(__ENV.FECHA_HASTA || '2026-12-14T15:00:00Z')
const PROPORCION_PRIMERA_PAGINA = Number(__ENV.PROPORCION_PRIMERA_PAGINA || 0.1)
const PROPORCION_REREGISTROS = Number(__ENV.PROPORCION_REREGISTROS || 0.2)
const PROSPECTOS_DEL_VOLUMEN = Number(__ENV.PROSPECTOS_DEL_VOLUMEN || 1200000)
const CORRIDA = Date.now().toString(36)

const urlListado = cursor =>
  `${BASE}/api/v1/campanas/${CAMPANA}/prospectos${cursor ? `?cursor=${encodeURIComponent(cursor)}` : ''}`

export function cursorAleatorio() {
  const micros = Math.floor(DESDE + Math.random() * (HASTA - DESDE)) * 1000
  return encoding.b64encode(`${micros}|9223372036854775807`, 'rawurl')
}

export function listarPaginaAleatoria() {
  const primera = Math.random() < PROPORCION_PRIMERA_PAGINA
  const r = http.get(urlListado(primera ? null : cursorAleatorio()), {
    tags: { operacion: 'listado', pagina: primera ? 'primera' : 'aleatoria' },
  })
  check(r, {
    'listado 200': x => x.status === 200,
    'listado no-store': x => x.headers['Cache-Control'] === 'no-store',
  })
}

export function registrar() {
  const reRegistro = Math.random() < PROPORCION_REREGISTROS
  const n = reRegistro
    ? 1 + Math.floor(Math.random() * PROSPECTOS_DEL_VOLUMEN)
    : `${CORRIDA}-${exec.vu.idInTest}-${exec.vu.iterationInScenario}`
  const cuerpo = {
    campana: CAMPANA,
    nombreCompleto: reRegistro ? `Prospecto Navidad ${n}` : `Carga ${n}`,
    correo: reRegistro ? `nav${n}@volumen.test` : `carga-${n}@k6.test`,
    celular: `3${String(exec.scenario.iterationInTest).padStart(9, '0').slice(-9)}`,
    fechaNacimiento: '1990-05-10',
    finalidades: { CONTACTO: Math.random() < 0.8, CORREO: false },
    versionPolitica: VERSION_POLITICA,
  }
  const r = http.post(`${BASE}/api/v1/prospectos`, JSON.stringify(cuerpo), {
    headers: { 'Content-Type': 'application/json', 'Idempotency-Key': `k6-${CORRIDA}-${exec.vu.idInTest}-${exec.vu.iterationInScenario}` },
    tags: { operacion: 'registro', tipo: reRegistro ? 're-registro' : 'nuevo' },
  })
  check(r, {
    'registro 201 si es nuevo, 200 si es re-registro': x => x.status === (reRegistro ? 200 : 201),
  })
}
