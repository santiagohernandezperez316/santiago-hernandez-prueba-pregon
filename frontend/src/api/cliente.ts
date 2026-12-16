import type { ErrorCampo, SolicitudRegistro } from '../validacion/validar'

export type PoliticaReintentos = {
  intentos: number
  timeoutMs: number
  baseMs: number
  maxMs: number
}

export const POLITICA_POR_DEFECTO: PoliticaReintentos = {
  intentos: 3,
  timeoutMs: 8000,
  baseMs: 500,
  maxMs: 4000,
}

export type RespuestaRegistro = { id: string; campana: string; contactable: boolean }

export type ResultadoRegistro =
  | { tipo: 'registrado'; nuevo: boolean; respuesta: RespuestaRegistro }
  | { tipo: 'invalido'; errores: ErrorCampo[] }
  | { tipo: 'rechazado'; status: number; errores: ErrorCampo[] }
  | { tipo: 'reintentable' }

export type ProspectoContactable = {
  id: string
  nombreCompleto: string
  correo: string
  celular: string
  fechaAutorizacionContacto: string
}

export type PaginaContactables = { items: ProspectoContactable[]; siguienteCursor: string | null }

export class ErrorRed extends Error {
  constructor() {
    super('No fue posible comunicarse con el servidor')
    this.name = 'ErrorRed'
  }
}

export class ErrorHttp extends Error {
  readonly status: number
  constructor(status: number) {
    super(`El servidor respondió ${status}`)
    this.name = 'ErrorHttp'
    this.status = status
  }
}

export class Cancelado extends Error {
  constructor() {
    super('Solicitud cancelada')
    this.name = 'Cancelado'
  }
}

const STATUS_REINTENTABLES = new Set([502, 503, 504])

export function esperaBackoff(intento: number, politica: PoliticaReintentos, aleatorio: () => number = Math.random): number {
  const techo = Math.min(politica.maxMs, politica.baseMs * 2 ** intento)
  return techo / 2 + aleatorio() * (techo / 2)
}

function dormir(ms: number, signal?: AbortSignal): Promise<void> {
  return new Promise((resolve, reject) => {
    const temporizador = setTimeout(() => {
      signal?.removeEventListener('abort', alCancelar)
      resolve()
    }, ms)
    function alCancelar() {
      clearTimeout(temporizador)
      reject(new Cancelado())
    }
    signal?.addEventListener('abort', alCancelar, { once: true })
  })
}

async function fetchConTimeout(url: string, init: RequestInit, timeoutMs: number, signal?: AbortSignal): Promise<Response> {
  const controlador = new AbortController()
  const temporizador = setTimeout(() => controlador.abort(), timeoutMs)
  const alCancelar = () => controlador.abort()
  signal?.addEventListener('abort', alCancelar, { once: true })
  try {
    return await fetch(url, { ...init, signal: controlador.signal })
  } finally {
    clearTimeout(temporizador)
    signal?.removeEventListener('abort', alCancelar)
  }
}

export async function fetchConReintentos(
  url: string,
  init: RequestInit,
  politica: PoliticaReintentos,
  signal?: AbortSignal,
): Promise<Response> {
  for (let intento = 0; ; intento++) {
    if (signal?.aborted) throw new Cancelado()
    const ultimo = intento === politica.intentos - 1
    try {
      const respuesta = await fetchConTimeout(url, init, politica.timeoutMs, signal)
      if (!STATUS_REINTENTABLES.has(respuesta.status)) return respuesta
      if (ultimo) throw new ErrorRed()
    } catch (e) {
      if (signal?.aborted) throw new Cancelado()
      if (e instanceof ErrorRed || ultimo) throw new ErrorRed()
    }
    await dormir(esperaBackoff(intento, politica), signal)
  }
}

async function leerErrores(respuesta: Response): Promise<ErrorCampo[]> {
  try {
    const cuerpo = await respuesta.json()
    return Array.isArray(cuerpo?.errores) ? cuerpo.errores : []
  } catch {
    return []
  }
}

export async function registrarProspecto(
  solicitud: SolicitudRegistro,
  claveIdempotencia: string,
  politica: PoliticaReintentos = POLITICA_POR_DEFECTO,
): Promise<ResultadoRegistro> {
  let respuesta: Response
  try {
    respuesta = await fetchConReintentos('/api/v1/prospectos', {
      method: 'POST',
      cache: 'no-store',
      credentials: 'same-origin',
      headers: { 'Content-Type': 'application/json', 'Idempotency-Key': claveIdempotencia },
      body: JSON.stringify(solicitud),
    }, politica)
  } catch {
    return { tipo: 'reintentable' }
  }

  if (respuesta.status === 201 || respuesta.status === 200)
    return { tipo: 'registrado', nuevo: respuesta.status === 201, respuesta: await respuesta.json() }
  if (respuesta.status === 422)
    return { tipo: 'invalido', errores: await leerErrores(respuesta) }
  if (respuesta.status >= 500)
    return { tipo: 'reintentable' }
  return { tipo: 'rechazado', status: respuesta.status, errores: await leerErrores(respuesta) }
}

export async function listarContactables(
  campana: string,
  cursor: string | null,
  signal: AbortSignal,
  politica: PoliticaReintentos = POLITICA_POR_DEFECTO,
): Promise<PaginaContactables> {
  const consulta = cursor ? `?cursor=${encodeURIComponent(cursor)}` : ''
  const respuesta = await fetchConReintentos(
    `/api/v1/campanas/${encodeURIComponent(campana)}/prospectos${consulta}`,
    { cache: 'no-store', credentials: 'same-origin' },
    politica,
    signal,
  )
  if (!respuesta.ok) throw new ErrorHttp(respuesta.status)
  return respuesta.json()
}
