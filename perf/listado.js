import { listarPaginaAleatoria } from './comun.js'

export const options = {
  scenarios: {
    listado: {
      executor: 'constant-arrival-rate',
      rate: Number(__ENV.TASA_POR_SEGUNDO || 48),
      timeUnit: '1s',
      duration: __ENV.DURACION || '60s',
      preAllocatedVUs: 40,
      maxVUs: 200,
    },
  },
  thresholds: {
    'http_req_duration{operacion:listado}': ['p(95)<300'],
    http_req_failed: ['rate<0.01'],
    checks: ['rate>0.99'],
  },
  summaryTrendStats: ['avg', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
}

export default function () {
  listarPaginaAleatoria()
}
