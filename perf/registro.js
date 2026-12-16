import { sleep } from 'k6'
import { registrar } from './comun.js'

export const options = {
  scenarios: {
    asesores: {
      executor: 'constant-vus',
      vus: Number(__ENV.VUS || 140),
      duration: __ENV.DURACION || '60s',
    },
  },
  thresholds: {
    'http_req_duration{operacion:registro}': ['p(95)<500'],
    'http_req_duration{tipo:nuevo}': ['p(95)<500'],
    'http_req_duration{tipo:re-registro}': ['p(95)<500'],
    http_req_failed: ['rate<0.01'],
    checks: ['rate>0.99'],
  },
  summaryTrendStats: ['avg', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
}

export default function () {
  registrar()
  sleep(Number(__ENV.PAUSA_SEGUNDOS || 1))
}
