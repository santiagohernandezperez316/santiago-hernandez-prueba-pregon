import { sleep } from 'k6'
import { listarPaginaAleatoria, registrar } from './comun.js'

const DURACION = __ENV.DURACION || '60s'

export const options = {
  scenarios: {
    asesores_registrando: {
      executor: 'constant-vus',
      vus: Number(__ENV.VUS || 140),
      duration: DURACION,
      exec: 'registrarConPausa',
    },
    listado: {
      executor: 'constant-arrival-rate',
      rate: Number(__ENV.TASA_POR_SEGUNDO || 48),
      timeUnit: '1s',
      duration: DURACION,
      preAllocatedVUs: 40,
      maxVUs: 200,
      exec: 'listar',
    },
  },
  thresholds: {
    'http_req_duration{operacion:listado}': ['p(95)<300'],
    'http_req_duration{operacion:registro}': ['p(95)<500'],
    'http_req_duration{tipo:nuevo}': ['p(95)<500'],
    'http_req_duration{tipo:re-registro}': ['p(95)<500'],
    http_req_failed: ['rate<0.01'],
    checks: ['rate>0.99'],
  },
  summaryTrendStats: ['avg', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
}

export function registrarConPausa() {
  registrar()
  sleep(Number(__ENV.PAUSA_SEGUNDOS || 1))
}

export function listar() {
  listarPaginaAleatoria()
}
