export type SolicitudRegistro = {
  campana?: string | null
  nombreCompleto?: string | null
  correo?: string | null
  celular?: string | null
  fechaNacimiento?: string | null
  finalidades?: { CONTACTO?: boolean | null; CORREO?: boolean | null } | null
  versionPolitica?: string | null
}

export type ErrorCampo = { campo: string; codigo: string; mensaje: string }

export const CodigoError = {
  Requerido: 'REQUERIDO',
  Formato: 'FORMATO',
  Longitud: 'LONGITUD',
  MenorDeEdad: 'MENOR_DE_EDAD',
  FechaFutura: 'FECHA_FUTURA',
  VersionNoVigente: 'VERSION_NO_VIGENTE',
  FueraDeRango: 'FUERA_DE_RANGO',
} as const

export const MAX_NOMBRE = 120
export const MAX_CORREO = 254
const MAYORIA_DE_EDAD = 18
export const EDAD_MAXIMA = 120
const CELULAR_VALIDO = /^3[0-9]{9}$/
const CORREO_VALIDO = /^[^\s@]+@[^\s@]+\.[^\s@]+$/
const FECHA_ISO = /^([0-9]{4})-([0-9]{2})-([0-9]{2})$/
const ESPACIOS_EN_LOS_EXTREMOS = /^[ \t]+|[ \t]+$/g
const INVISIBLES = /[\p{Cc}\p{Cf}]/u

export function normalizarTexto(texto: string): string {
  return texto.normalize('NFC').replace(ESPACIOS_EN_LOS_EXTREMOS, '')
}

export function normalizarCorreo(correo: string): string {
  return normalizarTexto(correo).toLowerCase()
}

export function tieneInvisibles(texto: string): boolean {
  return INVISIBLES.test(texto)
}

type Fecha = { anio: number; mes: number; dia: number }

export function leerFecha(texto: string): Fecha | null {
  const m = FECHA_ISO.exec(texto)
  if (!m) return null
  const [anio, mes, dia] = [Number(m[1]), Number(m[2]), Number(m[3])]
  if (anio < 1) return null
  const d = new Date(0)
  d.setUTCFullYear(anio, mes - 1, dia)
  if (d.getUTCFullYear() !== anio || d.getUTCMonth() !== mes - 1 || d.getUTCDate() !== dia) return null
  return { anio, mes, dia }
}

export function calcularEdad(nacimiento: Fecha, hoy: Fecha): number {
  let edad = hoy.anio - nacimiento.anio
  if (hoy.mes < nacimiento.mes || (hoy.mes === nacimiento.mes && hoy.dia < nacimiento.dia)) edad--
  return edad
}

export function hoyEnColombia(ahora: Date = new Date()): string {
  try {
    return new Intl.DateTimeFormat('en-CA', {
      timeZone: 'America/Bogota',
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
    }).format(ahora)
  } catch {
    return new Date(ahora.getTime() - 5 * 60 * 60 * 1000).toISOString().slice(0, 10)
  }
}

export function validar(r: SolicitudRegistro, hoy: string, versionVigente: string): ErrorCampo[] {
  const errores: ErrorCampo[] = []
  const error = (campo: string, codigo: string, mensaje: string) => errores.push({ campo, codigo, mensaje })

  const campana = r.campana?.trim() ?? ''
  if (campana.length === 0)
    error('campana', CodigoError.Requerido, 'La campaña es obligatoria')

  const nombre = normalizarTexto(r.nombreCompleto ?? '')
  if (nombre.length === 0)
    error('nombreCompleto', CodigoError.Requerido, 'El nombre completo es obligatorio')
  else if (nombre.length > MAX_NOMBRE)
    error('nombreCompleto', CodigoError.Longitud, `El nombre completo admite máximo ${MAX_NOMBRE} caracteres`)
  else if (tieneInvisibles(nombre))
    error('nombreCompleto', CodigoError.Formato, 'El nombre completo contiene caracteres de control o invisibles')

  const correo = normalizarCorreo(r.correo ?? '')
  if (correo.length === 0)
    error('correo', CodigoError.Requerido, 'El correo es obligatorio')
  else if (correo.length > MAX_CORREO)
    error('correo', CodigoError.Longitud, `El correo admite máximo ${MAX_CORREO} caracteres`)
  else if (tieneInvisibles(correo) || !CORREO_VALIDO.test(correo))
    error('correo', CodigoError.Formato, 'El correo no tiene un formato válido')

  const celular = r.celular ?? ''
  if (celular.length === 0)
    error('celular', CodigoError.Requerido, 'El celular es obligatorio')
  else if (!CELULAR_VALIDO.test(celular))
    error('celular', CodigoError.Formato, 'El celular debe tener 10 dígitos y empezar por 3')

  const textoFecha = r.fechaNacimiento?.trim() ?? ''
  const nacimiento = leerFecha(textoFecha)
  const fechaHoy = leerFecha(hoy)!
  if (textoFecha.length === 0)
    error('fechaNacimiento', CodigoError.Requerido, 'La fecha de nacimiento es obligatoria')
  else if (nacimiento === null)
    error('fechaNacimiento', CodigoError.Formato, 'La fecha de nacimiento debe tener el formato AAAA-MM-DD')
  else if (textoFecha > hoy)
    error('fechaNacimiento', CodigoError.FechaFutura, 'La fecha de nacimiento no puede ser futura')
  else if (calcularEdad(nacimiento, fechaHoy) < MAYORIA_DE_EDAD)
    error('fechaNacimiento', CodigoError.MenorDeEdad, 'La persona debe ser mayor de edad (18 años cumplidos)')
  else if (calcularEdad(nacimiento, fechaHoy) > EDAD_MAXIMA)
    error('fechaNacimiento', CodigoError.FueraDeRango, `La fecha de nacimiento no es válida: la persona tendría más de ${EDAD_MAXIMA} años`)

  if (typeof r.finalidades?.CONTACTO !== 'boolean')
    error('finalidades.CONTACTO', CodigoError.Requerido, 'Indique si autoriza la finalidad CONTACTO')
  if (typeof r.finalidades?.CORREO !== 'boolean')
    error('finalidades.CORREO', CodigoError.Requerido, 'Indique si autoriza la finalidad CORREO')

  const version = r.versionPolitica?.trim() ?? ''
  if (version.length === 0)
    error('versionPolitica', CodigoError.Requerido, 'La versión de la política es obligatoria')
  else if (version !== versionVigente)
    error('versionPolitica', CodigoError.VersionNoVigente, `La versión de la política vigente es ${versionVigente}`)

  return errores
}
