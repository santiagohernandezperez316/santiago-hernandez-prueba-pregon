import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import type { PoliticaReintentos } from '../api/cliente'
import { ListadoContactables } from './ListadoContactables'

const politica: PoliticaReintentos = { intentos: 1, timeoutMs: 500, baseMs: 1, maxMs: 1 }

const pagina = (id: string, siguienteCursor: string | null) => new Response(JSON.stringify({
  items: [{
    id,
    nombreCompleto: 'Luisa Ocampo Restrepo',
    correo: 'l•••••@correo.com',
    celular: '••••••4567',
    fechaAutorizacionContacto: '2026-09-02T09:05:00-05:00',
  }],
  siguienteCursor,
}), { status: 200, headers: { 'Content-Type': 'application/json' } })

describe('ListadoContactables', () => {
  it('pinta una tabla accesible con los datos enmascarados que entrega el servidor', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(pagina('P-1003', null))

    render(<ListadoContactables campana="VERANO-26" politicaReintentos={politica} />)

    const tabla = await screen.findByRole('table', { name: /Contactables de VERANO-26, página 1/ })
    expect(within(tabla).getAllByRole('columnheader')).toHaveLength(5)
    expect(within(tabla).getByRole('rowheader', { name: 'P-1003' })).toBeInTheDocument()
    expect(within(tabla).getByText('l•••••@correo.com')).toBeInTheDocument()
    expect(within(tabla).getByText('••••••4567')).toBeInTheDocument()
    expect(within(tabla).getByText('2026-09-02 09:05')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Siguiente' })).toHaveAttribute('aria-disabled', 'true')
  })

  it('pagina con la pila de cursores: Siguiente envía el cursor y Anterior vuelve sin él', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(pagina('P-3', 'cursor-2'))
      .mockResolvedValueOnce(pagina('P-2', 'cursor-3'))
      .mockResolvedValueOnce(pagina('P-3', 'cursor-2'))
    const usuario = userEvent.setup()
    render(<ListadoContactables campana="NAV-2026" politicaReintentos={politica} />)
    await screen.findByRole('rowheader', { name: 'P-3' })
    expect(screen.getByRole('button', { name: 'Anterior' })).toHaveAttribute('aria-disabled', 'true')

    await usuario.click(screen.getByRole('button', { name: 'Siguiente' }))
    await screen.findByRole('rowheader', { name: 'P-2' })
    expect(screen.getByRole('table', { name: /página 2/ })).toBeInTheDocument()

    await usuario.click(screen.getByRole('button', { name: 'Anterior' }))
    await screen.findByRole('rowheader', { name: 'P-3' })

    expect(fetchMock.mock.calls.map(c => c[0])).toEqual([
      '/api/v1/campanas/NAV-2026/prospectos',
      '/api/v1/campanas/NAV-2026/prospectos?cursor=cursor-2',
      '/api/v1/campanas/NAV-2026/prospectos',
    ])
  })

  it('si falla la carga ofrece reintentar', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch')
      .mockRejectedValueOnce(new TypeError('Failed to fetch'))
      .mockResolvedValueOnce(pagina('P-1003', null))
    const usuario = userEvent.setup()
    render(<ListadoContactables campana="VERANO-26" politicaReintentos={politica} />)

    await usuario.click(await screen.findByRole('button', { name: 'Reintentar' }))

    expect(await screen.findByRole('rowheader', { name: 'P-1003' })).toBeInTheDocument()
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })
})
