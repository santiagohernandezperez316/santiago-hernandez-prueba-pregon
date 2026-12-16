import { describe, expect, it } from 'vitest'
import vectores from '../../../casos-validacion.json'
import { TEXTO_POLITICA, VERSION_POLITICA } from '../config'
import { hoyEnColombia, validar, type SolicitudRegistro } from './validar'

type Caso = {
  descripcion: string
  hoy?: string
  soloServidor?: boolean
  cambios: Record<string, unknown>
  errores: { campo: string; codigo: string }[]
}

function armarCuerpo(caso: Caso): SolicitudRegistro {
  const cuerpo: Record<string, unknown> = structuredClone(vectores.base)
  for (const [campo, valor] of Object.entries(caso.cambios)) {
    if (valor === null) delete cuerpo[campo]
    else cuerpo[campo] = valor
  }
  return cuerpo as SolicitudRegistro
}

describe('validar con casos-validacion.json (mismos vectores que xUnit)', () => {
  const casos = (vectores.casos as Caso[]).filter(c => !c.soloServidor)

  it.each(casos.map(c => [c.descripcion, c] as const))('%s', (_, caso) => {
    const errores = validar(armarCuerpo(caso), caso.hoy ?? vectores.hoyPorDefecto, vectores.versionVigente)

    expect(errores.map(e => ({ campo: e.campo, codigo: e.codigo }))).toEqual(caso.errores)
  })

  it('cubre todos los casos que no dependen del servidor', () => {
    expect(casos.length).toBe(vectores.casos.length - 1)
  })
})

describe('hoyEnColombia', () => {
  it('a las 03:00 UTC en Colombia aún es el día anterior', () => {
    expect(hoyEnColombia(new Date('2026-12-15T03:00:00Z'))).toBe('2026-12-14')
  })

  it('a las 15:00 UTC es el mismo día', () => {
    expect(hoyEnColombia(new Date('2026-12-15T15:00:00Z'))).toBe('2026-12-15')
  })
})

describe('versión de la política', () => {
  it('la interfaz usa la misma versión vigente que los vectores compartidos', () => {
    expect(VERSION_POLITICA).toBe(vectores.versionVigente)
    expect(vectores.base.versionPolitica).toBe(vectores.versionVigente)
    expect(TEXTO_POLITICA.endsWith(VERSION_POLITICA)).toBe(true)
  })
})
