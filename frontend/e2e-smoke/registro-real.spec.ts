import { expect, test } from '@playwright/test'

test('registra contra la API real y el prospecto aparece enmascarado en la primera página', async ({ page }) => {
  const marca = Date.now().toString()
  const nombre = `Prueba Humo ${marca}`
  const correo = `humo${marca}@prueba.test`
  const celular = `3${marca.slice(-9)}`

  await page.goto('/')
  const listado = page.getByRole('region', { name: 'Prospectos contactables' })
  await expect(
    listado.getByRole('table', { name: /Contactables de NAV-2026, página 1/ })
      .or(listado.getByText('No hay prospectos contactables en NAV-2026.')),
  ).toBeVisible()

  await page.getByLabel('Nombre completo', { exact: true }).fill(nombre)
  await page.getByLabel('Correo electrónico', { exact: true }).fill(correo)
  await page.getByLabel('Celular', { exact: true }).fill(celular)
  await page.getByLabel('Fecha de nacimiento', { exact: true }).fill('1990-05-10')
  await page.getByLabel(/^CONTACTO/).check()
  await page.getByRole('button', { name: 'Registrar' }).click()

  await expect(page.getByRole('status').filter({ hasText: /Prospecto registrado: P-\d+\. Es contactable\./ })).toBeVisible()
  const fila = listado.getByRole('table', { name: /Contactables de NAV-2026, página 1/ }).getByRole('row').filter({ hasText: nombre })
  await expect(fila).toBeVisible()
  await expect(fila).toContainText('h•••••@prueba.test')
  await expect(fila).toContainText(`••••••${celular.slice(-4)}`)
  await expect(page.locator('body')).not.toContainText(correo)
  await expect(page.locator('body')).not.toContainText(celular)
})
