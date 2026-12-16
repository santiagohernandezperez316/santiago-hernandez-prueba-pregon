import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { PoliticaReintentos } from '../api/cliente'
import { TEXTO_POLITICA, VERSION_POLITICA } from '../config'
import { FormularioRegistro } from './FormularioRegistro'

const politica: PoliticaReintentos = { intentos: 2, timeoutMs: 500, baseMs: 2, maxMs: 4 }

const json = (status: number, cuerpo: unknown) =>
  new Response(JSON.stringify(cuerpo), { status, headers: { 'Content-Type': 'application/json' } })

let claves = 0
const generarClave = () => `clave-${++claves}`

const formulario = (campana: string, onRegistrado: () => void) => (
  <FormularioRegistro
    campana={campana}
    onRegistrado={onRegistrado}
    politicaReintentos={politica}
    generarClave={generarClave}
    hoy={() => '2026-12-15'}
  />
)

function renderizar() {
  claves = 0
  const onRegistrado = vi.fn()
  const { rerender } = render(formulario('NAV-2026', onRegistrado))
  return { onRegistrado, rerender, usuario: userEvent.setup() }
}

async function llenarMaria(usuario: ReturnType<typeof userEvent.setup>) {
  await usuario.type(screen.getByLabelText('Nombre completo'), 'María Fernanda Ríos Gómez')
  await usuario.type(screen.getByLabelText('Correo electrónico'), '  MFRios@Correo.com ')
  await usuario.type(screen.getByLabelText('Celular'), '3209988776')
  await usuario.type(screen.getByLabelText('Fecha de nacimiento'), '1994-08-21')
  await usuario.click(screen.getByLabelText(/^CONTACTO/))
}

const claveDe = (llamada: unknown[]) => new Headers((llamada[1] as RequestInit).headers).get('Idempotency-Key')

describe('FormularioRegistro', () => {
  beforeEach(() => localStorage.clear())

  it('las casillas de finalidades aparecen desmarcadas y son independientes', () => {
    renderizar()
    expect(screen.getByLabelText(/^CONTACTO/)).not.toBeChecked()
    expect(screen.getByLabelText(/^CORREO/)).not.toBeChecked()
    expect(screen.getByText(TEXTO_POLITICA)).toBeInTheDocument()
  })

  it('valida en el cliente, muestra el resumen y enfoca el primer campo inválido sin llamar al servidor', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch')
    const { usuario } = renderizar()
    await usuario.type(screen.getByLabelText('Celular'), '315778120')

    await usuario.click(screen.getByRole('button', { name: 'Registrar' }))

    expect(screen.getByRole('alert')).toHaveTextContent('Hay 4 datos por corregir')
    const nombre = screen.getByLabelText('Nombre completo')
    expect(nombre).toHaveFocus()
    expect(nombre).toHaveAttribute('aria-invalid', 'true')
    const celular = screen.getByLabelText('Celular')
    expect(celular).toHaveAccessibleDescription(/10 dígitos.*El celular debe tener 10 dígitos y empezar por 3/)
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('muestra junto a su campo un 422 del servidor y lo enfoca', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(json(422, {
      errores: [{ campo: 'fechaNacimiento', codigo: 'MENOR_DE_EDAD', mensaje: 'La persona debe ser mayor de edad (18 años cumplidos)' }],
    }))
    const { usuario } = renderizar()
    await llenarMaria(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Registrar' }))

    const fecha = screen.getByLabelText('Fecha de nacimiento')
    await waitFor(() => expect(fecha).toHaveFocus())
    expect(fecha).toHaveAttribute('aria-invalid', 'true')
    expect(fecha).toHaveAccessibleDescription(/La persona debe ser mayor de edad/)
    expect(screen.getByLabelText('Nombre completo')).toHaveValue('María Fernanda Ríos Gómez')
  })

  it('si falla la red conserva lo digitado y "Reintentar" usa la MISMA Idempotency-Key', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockRejectedValue(new TypeError('Failed to fetch'))
    const { usuario, onRegistrado } = renderizar()
    await llenarMaria(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Registrar' }))

    const reintentar = await screen.findByRole('button', { name: 'Reintentar' })
    expect(screen.getByRole('alert')).toHaveTextContent('los datos digitados se conservaron')
    expect(screen.getByLabelText('Nombre completo')).toHaveValue('María Fernanda Ríos Gómez')
    expect(screen.getByLabelText('Celular')).toHaveValue('3209988776')
    expect(screen.getByLabelText(/^CONTACTO/)).toBeChecked()
    expect(fetchMock).toHaveBeenCalledTimes(2)

    fetchMock.mockResolvedValue(json(201, { id: 'P-1004', campana: 'NAV-2026', contactable: true }))
    await usuario.click(reintentar)

    await waitFor(() => expect(onRegistrado).toHaveBeenCalledOnce())
    expect(fetchMock.mock.calls.map(claveDe)).toEqual(['clave-1', 'clave-1', 'clave-1'])
  })

  it('tras un fallo de red bloquea la edición, avisa que no se sabe si llegó y lleva el foco a Reintentar', async () => {
    vi.spyOn(globalThis, 'fetch').mockRejectedValue(new TypeError('Failed to fetch'))
    const { usuario } = renderizar()
    await llenarMaria(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Registrar' }))

    const reintentar = await screen.findByRole('button', { name: 'Reintentar' })
    expect(reintentar).toHaveFocus()
    expect(screen.getByRole('alert')).toHaveTextContent('No sabemos si el registro llegó; reintenta antes de editar')
    for (const campo of ['Nombre completo', 'Correo electrónico', 'Celular', 'Fecha de nacimiento'])
      expect(screen.getByLabelText(campo)).toHaveAttribute('readonly')
    expect(screen.getByLabelText(/^CONTACTO/)).toBeDisabled()
    expect(screen.getByLabelText(/^CORREO/)).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Registrar' })).toHaveAttribute('aria-disabled', 'true')

    await usuario.type(screen.getByLabelText('Celular'), '9')
    expect(screen.getByLabelText('Celular')).toHaveValue('3209988776')
  })

  it('no permite editar mientras se envía y el botón conserva el foco', async () => {
    let responder: (r: Response) => void = () => {}
    vi.spyOn(globalThis, 'fetch').mockReturnValue(new Promise<Response>(r => { responder = r }))
    const { usuario } = renderizar()
    await llenarMaria(usuario)
    const registrar = screen.getByRole('button', { name: 'Registrar' })

    await usuario.click(registrar)

    expect(screen.getByLabelText('Nombre completo')).toHaveAttribute('readonly')
    expect(registrar).toHaveAttribute('aria-disabled', 'true')
    expect(registrar).toHaveFocus()
    await usuario.type(screen.getByLabelText('Nombre completo'), 'X')
    expect(screen.getByLabelText('Nombre completo')).toHaveValue('María Fernanda Ríos Gómez')

    responder(json(201, { id: 'P-1004', campana: 'NAV-2026', contactable: true }))
    await waitFor(() => expect(screen.getByLabelText('Nombre completo')).not.toHaveAttribute('readonly'))
  })

  it('tras un 5xx conserva la clave y bloquea la edición', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(json(500, { errores: [{ campo: null, codigo: 'ERROR_INTERNO', mensaje: 'x' }] }))
    const { usuario, onRegistrado } = renderizar()
    await llenarMaria(usuario)
    await usuario.click(screen.getByRole('button', { name: 'Registrar' }))
    const reintentar = await screen.findByRole('button', { name: 'Reintentar' })
    expect(screen.getByLabelText('Nombre completo')).toHaveAttribute('readonly')

    fetchMock.mockResolvedValue(json(200, { id: 'P-1001', campana: 'NAV-2026', contactable: true }))
    await usuario.click(reintentar)

    await waitFor(() => expect(onRegistrado).toHaveBeenCalledOnce())
    expect(fetchMock.mock.calls.map(claveDe)).toEqual(['clave-1', 'clave-1'])
  })

  it('el reintento reenvía exactamente la misma solicitud aunque cambie la campaña de la pantalla', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockRejectedValue(new TypeError('Failed to fetch'))
    const { usuario, rerender, onRegistrado } = renderizar()
    await llenarMaria(usuario)
    await usuario.click(screen.getByRole('button', { name: 'Registrar' }))
    await screen.findByRole('button', { name: 'Reintentar' })

    rerender(formulario('VERANO-26', onRegistrado))
    fetchMock.mockResolvedValue(json(200, { id: 'P-1001', campana: 'NAV-2026', contactable: true }))
    await usuario.click(screen.getByRole('button', { name: 'Reintentar' }))

    await waitFor(() => expect(onRegistrado).toHaveBeenCalledOnce())
    const cuerpos = fetchMock.mock.calls.map(c => (c[1] as RequestInit).body)
    expect(new Set(cuerpos).size).toBe(1)
    expect(JSON.parse(cuerpos[2] as string).campana).toBe('NAV-2026')
    expect(new Set(fetchMock.mock.calls.map(claveDe))).toEqual(new Set(['clave-1']))
  })

  it.each([
    [409, { errores: [{ campo: 'Idempotency-Key', codigo: 'CONFLICTO', mensaje: 'La clave de idempotencia ya se usó con otros datos' }] }],
    [422, { errores: [{ campo: 'celular', codigo: 'FORMATO', mensaje: 'El celular debe tener 10 dígitos y empezar por 3' }] }],
  ])('una respuesta %i es definitiva: libera la edición y el siguiente envío usa una clave nueva', async (status, cuerpo) => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(json(status, cuerpo))
      .mockResolvedValue(json(201, { id: 'P-1004', campana: 'NAV-2026', contactable: true }))
    const { usuario, onRegistrado } = renderizar()
    await llenarMaria(usuario)
    await usuario.click(screen.getByRole('button', { name: 'Registrar' }))
    await waitFor(() => expect(screen.getByLabelText('Celular')).not.toHaveAttribute('readonly'))

    await usuario.clear(screen.getByLabelText('Celular'))
    await usuario.type(screen.getByLabelText('Celular'), '3209988777')
    await usuario.click(screen.getByRole('button', { name: 'Registrar' }))

    await waitFor(() => expect(onRegistrado).toHaveBeenCalledOnce())
    expect(fetchMock.mock.calls.map(claveDe)).toEqual(['clave-1', 'clave-2'])
  })

  it('tras un registro exitoso limpia el formulario, anuncia el resultado y avisa para recargar el listado', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(json(200, { id: 'P-1001', campana: 'NAV-2026', contactable: true }))
    const { usuario, onRegistrado } = renderizar()
    await llenarMaria(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Registrar' }))

    await waitFor(() => expect(onRegistrado).toHaveBeenCalledWith({ id: 'P-1001', campana: 'NAV-2026', contactable: true }))
    expect(screen.getByRole('status')).toHaveTextContent('Prospecto actualizado: P-1001. Es contactable.')
    expect(screen.getByLabelText('Nombre completo')).toHaveValue('')
    expect(screen.getByLabelText('Correo electrónico')).toHaveValue('')
    expect(screen.getByLabelText('Celular')).toHaveValue('')
    expect(screen.getByLabelText('Fecha de nacimiento')).toHaveValue('')
    expect(screen.getByLabelText(/^CONTACTO/)).not.toBeChecked()
    expect(screen.getByLabelText('Nombre completo')).toHaveFocus()
    const cuerpo = JSON.parse((fetchMock.mock.calls[0][1] as RequestInit).body as string)
    expect(cuerpo).toEqual({
      campana: 'NAV-2026',
      nombreCompleto: 'María Fernanda Ríos Gómez',
      correo: 'MFRios@Correo.com',
      celular: '3209988776',
      fechaNacimiento: '1994-08-21',
      finalidades: { CONTACTO: true, CORREO: false },
      versionPolitica: VERSION_POLITICA,
    })
  })

  it('no escribe nada en localStorage, sessionStorage ni cookies', async () => {
    const setItem = vi.spyOn(Storage.prototype, 'setItem')
    const descriptorCookie = Object.getOwnPropertyDescriptor(Document.prototype, 'cookie')!
    const escribirCookie = vi.fn()
    Object.defineProperty(document, 'cookie', { configurable: true, get: () => '', set: escribirCookie })
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockRejectedValueOnce(new TypeError('Failed to fetch'))
      .mockRejectedValueOnce(new TypeError('Failed to fetch'))
      .mockResolvedValue(json(201, { id: 'P-1004', campana: 'NAV-2026', contactable: true }))
    const { usuario, onRegistrado } = renderizar()

    try {
      await llenarMaria(usuario)
      await usuario.click(screen.getByRole('button', { name: 'Registrar' }))
      await usuario.click(await screen.findByRole('button', { name: 'Reintentar' }))
      await waitFor(() => expect(onRegistrado).toHaveBeenCalled())

      expect(fetchMock).toHaveBeenCalledTimes(3)
      expect(setItem).not.toHaveBeenCalled()
      expect(escribirCookie).not.toHaveBeenCalled()
      expect(localStorage.length).toBe(0)
      expect(sessionStorage.length).toBe(0)
    } finally {
      Object.defineProperty(document, 'cookie', descriptorCookie)
    }
  })
})
