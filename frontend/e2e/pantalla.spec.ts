import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'

const ETIQUETAS_WCAG = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

type Simulacion = { posts: { clave: string | null; cuerpo: unknown }[]; fallosPendientes: number; listados: number }

async function simularApi(page: Page, fallosDeRed = 0): Promise<Simulacion> {
  const sim: Simulacion = { posts: [], fallosPendientes: fallosDeRed, listados: 0 }

  await page.route('**/api/v1/campanas/*/prospectos**', route => {
    sim.listados++
    return route.fulfill({
      json: {
        items: [
          { id: 'P-1004', nombreCompleto: 'María Fernanda Ríos Gómez', correo: 'm•••••@correo.com', celular: '••••••8776', fechaAutorizacionContacto: '2026-12-15T10:00:00-05:00' },
          { id: 'P-1003', nombreCompleto: 'Luisa Ocampo Restrepo', correo: 'l•••••@correo.com', celular: '••••••4567', fechaAutorizacionContacto: '2026-09-02T09:05:00-05:00' },
        ],
        siguienteCursor: 'cursor-2',
      },
      headers: { 'Cache-Control': 'no-store' },
    })
  })

  await page.route('**/api/v1/prospectos', route => {
    sim.posts.push({ clave: route.request().headers()['idempotency-key'] ?? null, cuerpo: route.request().postDataJSON() })
    if (sim.fallosPendientes > 0) {
      sim.fallosPendientes--
      return route.abort('internetdisconnected')
    }
    return route.fulfill({ status: 201, json: { id: 'P-1005', campana: 'NAV-2026', contactable: true } })
  })

  return sim
}

async function llenarFormulario(page: Page) {
  await page.getByLabel('Nombre completo', { exact: true }).fill('María Fernanda Ríos Gómez')
  await page.getByLabel('Correo electrónico', { exact: true }).fill('mfrios@correo.com')
  await page.getByLabel('Celular', { exact: true }).fill('3209988776')
  await page.getByLabel('Fecha de nacimiento', { exact: true }).fill('1994-08-21')
  await page.getByLabel(/^CONTACTO/).check()
}

async function analizarAccesibilidad(page: Page) {
  const resultado = await new AxeBuilder({ page }).withTags(ETIQUETAS_WCAG).analyze()
  expect(resultado.violations.map(v => `${v.id}: ${v.nodes.map(n => n.target.join(' ')).join(', ')}`)).toEqual([])
}

test.describe('pantalla del asesor', () => {
  test('sin violaciones WCAG 2.2 AA en el estado inicial con listado', async ({ page }) => {
    await simularApi(page)
    await page.goto('/')
    await expect(page.getByRole('table', { name: /Contactables de NAV-2026/ })).toBeVisible()

    await analizarAccesibilidad(page)
  })

  test('sin violaciones WCAG 2.2 AA con errores de validación', async ({ page }) => {
    await simularApi(page)
    await page.goto('/')

    await page.getByRole('button', { name: 'Registrar' }).click()

    await expect(page.getByLabel('Nombre completo', { exact: true })).toBeFocused()
    await expect(page.getByRole('alert')).toContainText('datos por corregir')
    await analizarAccesibilidad(page)
  })

  test('fallo de red: bloquea la edición, Reintentar usa la misma clave y es accesible', async ({ page }) => {
    const sim = await simularApi(page, 3)
    await page.goto('/')
    await llenarFormulario(page)

    await page.getByRole('button', { name: 'Registrar' }).click()

    const reintentar = page.getByRole('button', { name: 'Reintentar' })
    await expect(reintentar).toBeVisible({ timeout: 15_000 })
    await expect(reintentar).toBeFocused()
    await expect(page.getByRole('alert')).toContainText('No sabemos si el registro llegó; reintenta antes de editar')
    await expect(page.getByLabel('Nombre completo', { exact: true })).toHaveValue('María Fernanda Ríos Gómez')
    await expect(page.getByLabel('Celular', { exact: true })).toHaveValue('3209988776')
    await expect(page.getByLabel('Celular', { exact: true })).not.toBeEditable()
    await expect(page.getByLabel(/^CONTACTO/)).toBeDisabled()
    await page.getByLabel('Celular', { exact: true }).press('End')
    await page.keyboard.type('9')
    await expect(page.getByLabel('Celular', { exact: true })).toHaveValue('3209988776')
    await analizarAccesibilidad(page)

    await reintentar.focus()
    await page.keyboard.press('Enter')

    await expect(page.getByRole('status').filter({ hasText: 'Prospecto registrado: P-1005' })).toBeVisible()
    expect(sim.posts).toHaveLength(4)
    expect(new Set(sim.posts.map(p => p.clave)).size).toBe(1)
    await expect(page.getByLabel('Nombre completo', { exact: true })).toHaveValue('')
  })

  test('paginar con teclado conserva el foco en Siguiente', async ({ page }) => {
    await simularApi(page)
    await page.goto('/')
    await expect(page.getByRole('table', { name: /página 1/ })).toBeVisible()
    const siguiente = page.getByRole('button', { name: 'Siguiente' })

    await siguiente.focus()
    await page.keyboard.press('Enter')

    await expect(page.getByRole('table', { name: /página 2/ })).toBeVisible()
    await expect(siguiente).toBeFocused()
  })

  test('operable solo con teclado y recarga la primera página tras registrar', async ({ page }) => {
    const sim = await simularApi(page)
    await page.goto('/')
    await expect(page.getByRole('table')).toBeVisible()

    const orden: string[] = []
    for (let i = 0; i < 20 && !orden.includes('registrar'); i++) {
      await page.keyboard.press('Tab')
      const actual = await page.evaluate(() => {
        const el = document.activeElement as HTMLElement | null
        return el?.id || (el?.textContent === 'Registrar' ? 'registrar' : el?.tagName ?? '')
      })
      if (orden[orden.length - 1] !== actual) orden.push(actual)
    }
    expect(orden).toEqual([
      'campana',
      'campo-nombreCompleto',
      'campo-correo',
      'campo-celular',
      'campo-fechaNacimiento',
      'campo-finalidad-contacto',
      'campo-finalidad-correo',
      'registrar',
    ])

    await llenarFormulario(page)
    await page.getByLabel(/^CORREO/).focus()
    await page.keyboard.press('Space')
    await expect(page.getByLabel(/^CORREO/)).toBeChecked()
    const listadosAntes = sim.listados
    await page.getByLabel('Nombre completo', { exact: true }).focus()
    await page.keyboard.press('Enter')

    await expect(page.getByRole('status').filter({ hasText: 'Prospecto registrado: P-1005' })).toBeVisible()
    await expect.poll(() => sim.listados).toBeGreaterThan(listadosAntes)
    expect(sim.posts[0].cuerpo).toMatchObject({ finalidades: { CONTACTO: true, CORREO: true } })
  })

  test('no guarda nada en el almacenamiento del navegador', async ({ page }) => {
    await simularApi(page, 1)
    await page.goto('/')
    await llenarFormulario(page)
    await page.getByRole('button', { name: 'Registrar' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Prospecto registrado' })).toBeVisible({ timeout: 15_000 })

    const almacenamiento = await page.evaluate(async () => ({
      local: localStorage.length,
      sesion: sessionStorage.length,
      cookies: document.cookie,
      caches: 'caches' in window ? (await caches.keys()).length : 0,
      indexedDB: 'databases' in indexedDB ? (await indexedDB.databases()).length : 0,
    }))
    expect(almacenamiento).toEqual({ local: 0, sesion: 0, cookies: '', caches: 0, indexedDB: 0 })
    expect(await page.context().cookies()).toEqual([])
  })
})
