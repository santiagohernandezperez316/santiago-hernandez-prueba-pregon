import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import {
  Cancelado,
  esperaBackoff,
  listarContactables,
  registrarProspecto,
  type PoliticaReintentos,
} from './cliente'

const politica: PoliticaReintentos = { intentos: 3, timeoutMs: 1000, baseMs: 400, maxMs: 4000 }
const solicitud = { campana: 'NAV-2026', nombreCompleto: 'María', correo: 'm@correo.com' }

const json = (status: number, cuerpo: unknown) =>
  new Response(JSON.stringify(cuerpo), { status, headers: { 'Content-Type': 'application/json' } })

describe('esperaBackoff', () => {
  it('crece exponencialmente, con jitter y nunca es inmediato', () => {
    expect(esperaBackoff(0, politica, () => 0)).toBe(200)
    expect(esperaBackoff(0, politica, () => 1)).toBe(400)
    expect(esperaBackoff(2, politica, () => 0)).toBe(800)
    expect(esperaBackoff(10, politica, () => 1)).toBe(4000)
  })
})

describe('registrarProspecto', () => {
  beforeEach(() => vi.useFakeTimers())
  afterEach(() => vi.useRealTimers())

  it('reintenta un fallo de red con backoff y la MISMA Idempotency-Key', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch')
      .mockRejectedValueOnce(new TypeError('Failed to fetch'))
      .mockResolvedValueOnce(json(201, { id: 'P-1004', campana: 'NAV-2026', contactable: true }))

    const promesa = registrarProspecto(solicitud, 'clave-1', politica)
    await vi.advanceTimersByTimeAsync(0)
    expect(fetchMock).toHaveBeenCalledTimes(1)

    await vi.advanceTimersByTimeAsync(199)
    expect(fetchMock).toHaveBeenCalledTimes(1)

    await vi.advanceTimersByTimeAsync(400)
    const resultado = await promesa

    expect(resultado).toEqual({ tipo: 'registrado', nuevo: true, respuesta: { id: 'P-1004', campana: 'NAV-2026', contactable: true } })
    const claves = fetchMock.mock.calls.map(([, init]) => new Headers(init?.headers).get('Idempotency-Key'))
    expect(claves).toEqual(['clave-1', 'clave-1'])
  })

  it('agota los intentos y devuelve reintentable', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockRejectedValue(new TypeError('Failed to fetch'))

    const promesa = registrarProspecto(solicitud, 'clave-1', politica)
    await vi.advanceTimersByTimeAsync(10_000)

    expect(await promesa).toEqual({ tipo: 'reintentable' })
    expect(fetchMock).toHaveBeenCalledTimes(3)
  })

  it('aborta un intento que supera el timeout y reintenta', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation((_, init) =>
      new Promise((_, reject) => init?.signal?.addEventListener('abort', () => reject(new DOMException('abort', 'AbortError')))))

    const promesa = registrarProspecto(solicitud, 'clave-1', politica)
    await vi.advanceTimersByTimeAsync(1000)
    expect(fetchMock.mock.calls[0][1]?.signal?.aborted).toBe(true)

    await vi.advanceTimersByTimeAsync(20_000)
    expect(await promesa).toEqual({ tipo: 'reintentable' })
    expect(fetchMock).toHaveBeenCalledTimes(3)
  })

  it('reintenta 503 del gateway pero no un 422', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(new Response(null, { status: 503 }))
      .mockResolvedValueOnce(json(422, { errores: [{ campo: 'celular', codigo: 'FORMATO', mensaje: 'x' }] }))

    const promesa = registrarProspecto(solicitud, 'clave-1', politica)
    await vi.advanceTimersByTimeAsync(10_000)

    expect(await promesa).toEqual({ tipo: 'invalido', errores: [{ campo: 'celular', codigo: 'FORMATO', mensaje: 'x' }] })
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })

  it('envía no-store y el cuerpo con las claves del contrato', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(json(200, { id: 'P-1001', campana: 'NAV-2026', contactable: true }))

    await registrarProspecto(solicitud, 'clave-1', politica)

    const [url, init] = fetchMock.mock.calls[0]
    expect(url).toBe('/api/v1/prospectos')
    expect(init?.cache).toBe('no-store')
    expect(JSON.parse(init?.body as string)).toEqual(solicitud)
  })
})

describe('listarContactables', () => {
  it('envía el cursor codificado y se cancela con el AbortSignal', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation((_, init) =>
      new Promise((_, reject) => init?.signal?.addEventListener('abort', () => reject(new DOMException('abort', 'AbortError')))))
    const controlador = new AbortController()

    const promesa = listarContactables('NAV-2026', 'MTIz+/=', controlador.signal, politica)
    controlador.abort()

    await expect(promesa).rejects.toBeInstanceOf(Cancelado)
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/campanas/NAV-2026/prospectos?cursor=MTIz%2B%2F%3D')
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })
})
