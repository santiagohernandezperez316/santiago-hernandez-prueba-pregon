import { useEffect, useRef, useState, type FormEvent } from 'react'
import {
  POLITICA_POR_DEFECTO,
  registrarProspecto,
  type PoliticaReintentos,
  type RespuestaRegistro,
} from '../api/cliente'
import { TEXTO_POLITICA, VERSION_POLITICA } from '../config'
import { hoyEnColombia, validar, type ErrorCampo, type SolicitudRegistro } from '../validacion/validar'
import { alerta, ayuda, boton, campo, control, errorCampo, estado as claseEstado, etiqueta } from '../estilos'
import { ResumenErrores } from './ResumenErrores'

type Valores = {
  nombreCompleto: string
  correo: string
  celular: string
  fechaNacimiento: string
  contacto: boolean
  finalidadCorreo: boolean
}

const VACIO: Valores = {
  nombreCompleto: '',
  correo: '',
  celular: '',
  fechaNacimiento: '',
  contacto: false,
  finalidadCorreo: false,
}

const ID_DE_CAMPO: Record<string, string> = {
  nombreCompleto: 'campo-nombreCompleto',
  correo: 'campo-correo',
  celular: 'campo-celular',
  fechaNacimiento: 'campo-fechaNacimiento',
  'finalidades.CONTACTO': 'campo-finalidad-contacto',
  'finalidades.CORREO': 'campo-finalidad-correo',
}

const ORDEN_CAMPOS = Object.keys(ID_DE_CAMPO)

const ID_AVISO_PENDIENTE = 'aviso-registro-pendiente'

type Estado = 'inactivo' | 'enviando' | 'pendiente' | 'rechazado'

type EnvioEnCurso = { clave: string; solicitud: SolicitudRegistro }

type Props = {
  campana: string
  onRegistrado: (respuesta: RespuestaRegistro) => void
  politicaReintentos?: PoliticaReintentos
  generarClave?: () => string
  hoy?: () => string
}

export function FormularioRegistro({
  campana,
  onRegistrado,
  politicaReintentos = POLITICA_POR_DEFECTO,
  generarClave = () => crypto.randomUUID(),
  hoy = () => hoyEnColombia(),
}: Props) {
  const [valores, setValores] = useState<Valores>(VACIO)
  const [errores, setErrores] = useState<ErrorCampo[]>([])
  const [estado, setEstado] = useState<Estado>('inactivo')
  const [anuncio, setAnuncio] = useState('')
  const [rechazo, setRechazo] = useState('')
  const [enfocarPrimerError, setEnfocarPrimerError] = useState(0)
  const envio = useRef<EnvioEnCurso | null>(null)
  const reintentar = useRef<HTMLButtonElement>(null)

  const bloqueado = estado === 'enviando' || estado === 'pendiente'

  useEffect(() => {
    if (enfocarPrimerError === 0) return
    const primero = ORDEN_CAMPOS.find(campo => errores.some(e => e.campo === campo))
    if (primero) document.getElementById(ID_DE_CAMPO[primero])?.focus()
  }, [enfocarPrimerError, errores])

  useEffect(() => {
    if (estado === 'pendiente') reintentar.current?.focus()
  }, [estado])

  const errorDe = (campo: string) => errores.find(e => e.campo === campo)

  const cambiar = <K extends keyof Valores>(campo: K, valor: Valores[K]) => {
    if (bloqueado) return
    setValores(v => ({ ...v, [campo]: valor }))
  }

  const mostrarErrores = (lista: ErrorCampo[]) => {
    setErrores(lista)
    setAnuncio('')
    setEnfocarPrimerError(n => n + 1)
  }

  const solicitud = (): SolicitudRegistro => ({
    campana,
    nombreCompleto: valores.nombreCompleto,
    correo: valores.correo,
    celular: valores.celular,
    fechaNacimiento: valores.fechaNacimiento,
    finalidades: { CONTACTO: valores.contacto, CORREO: valores.finalidadCorreo },
    versionPolitica: VERSION_POLITICA,
  })

  const prepararEnvio = (): EnvioEnCurso | null => {
    if (envio.current) return envio.current
    const datos = solicitud()
    const erroresCliente = validar(datos, hoy(), VERSION_POLITICA)
    if (erroresCliente.length > 0) {
      mostrarErrores(erroresCliente)
      return null
    }
    envio.current = { clave: generarClave(), solicitud: datos }
    return envio.current
  }

  const enviar = async () => {
    const actual = prepararEnvio()
    if (!actual) return

    setErrores([])
    setRechazo('')
    setEstado('enviando')
    setAnuncio('Registrando…')

    const resultado = await registrarProspecto(actual.solicitud, actual.clave, politicaReintentos)

    switch (resultado.tipo) {
      case 'registrado': {
        const { id, contactable } = resultado.respuesta
        envio.current = null
        setValores(VACIO)
        setEstado('inactivo')
        setAnuncio(`${resultado.nuevo ? 'Prospecto registrado' : 'Prospecto actualizado'}: ${id}. ${contactable ? 'Es contactable.' : 'No es contactable.'}`)
        document.getElementById(ID_DE_CAMPO.nombreCompleto)?.focus()
        onRegistrado(resultado.respuesta)
        break
      }
      case 'invalido':
        envio.current = null
        setEstado('inactivo')
        mostrarErrores(resultado.errores)
        break
      case 'rechazado':
        envio.current = null
        setEstado('rechazado')
        setRechazo(resultado.errores[0]?.mensaje ?? `El servidor rechazó el registro (${resultado.status}).`)
        setAnuncio('')
        break
      case 'reintentable':
        setEstado('pendiente')
        setAnuncio('')
        break
    }
  }

  const alEnviar = (evento: FormEvent) => {
    evento.preventDefault()
    if (!bloqueado) void enviar()
  }

  const describir = (campo: string, ayuda?: string) =>
    [ayuda, errorDe(campo) ? `error-${campo}` : undefined, estado === 'pendiente' ? ID_AVISO_PENDIENTE : undefined]
      .filter(Boolean).join(' ') || undefined

  const textoError = (campo: string) => {
    const error = errorDe(campo)
    return error ? <p id={`error-${campo}`} className={errorCampo}>{error.mensaje}</p> : null
  }

  const erroresSinCampo = errores.filter(e => !ID_DE_CAMPO[e.campo])
  const campanaMostrada = envio.current && bloqueado ? envio.current.solicitud.campana ?? campana : campana

  return (
    <form className="mb-8" onSubmit={alEnviar} noValidate autoComplete="off" aria-labelledby="titulo-formulario">
      <h2 id="titulo-formulario" className="mb-1 text-xl font-semibold">Registrar a quien llama</h2>
      <p className={`${ayuda} mb-4`}>Campaña de origen: <strong>{campanaMostrada}</strong>. Todos los campos son obligatorios.</p>

      <ResumenErrores errores={errores} idDeCampo={campo => ID_DE_CAMPO[campo]} />
      {erroresSinCampo.length > 0 && (
        <ul className={`${errorCampo} mb-4 list-disc pl-6`}>{erroresSinCampo.map(e => <li key={e.campo}>{e.mensaje}</li>)}</ul>
      )}

      <div className={campo}>
        <label htmlFor="campo-nombreCompleto" className={etiqueta}>Nombre completo</label>
        <input
          id="campo-nombreCompleto"
          className={control}
          type="text"
          autoComplete="off"
          readOnly={bloqueado}
          value={valores.nombreCompleto}
          onChange={e => cambiar('nombreCompleto', e.target.value)}
          aria-invalid={errorDe('nombreCompleto') ? true : undefined}
          aria-describedby={describir('nombreCompleto')}
        />
        {textoError('nombreCompleto')}
      </div>

      <div className={campo}>
        <label htmlFor="campo-correo" className={etiqueta}>Correo electrónico</label>
        <input
          id="campo-correo"
          className={control}
          type="email"
          autoComplete="off"
          spellCheck={false}
          readOnly={bloqueado}
          value={valores.correo}
          onChange={e => cambiar('correo', e.target.value)}
          aria-invalid={errorDe('correo') ? true : undefined}
          aria-describedby={describir('correo')}
        />
        {textoError('correo')}
      </div>

      <div className={campo}>
        <label htmlFor="campo-celular" className={etiqueta}>Celular</label>
        <p id="ayuda-celular" className={ayuda}>10 dígitos, empieza por 3. Ejemplo: 3001234567</p>
        <input
          id="campo-celular"
          className={control}
          type="text"
          inputMode="numeric"
          autoComplete="off"
          readOnly={bloqueado}
          value={valores.celular}
          onChange={e => cambiar('celular', e.target.value)}
          aria-invalid={errorDe('celular') ? true : undefined}
          aria-describedby={describir('celular', 'ayuda-celular')}
        />
        {textoError('celular')}
      </div>

      <div className={campo}>
        <label htmlFor="campo-fechaNacimiento" className={etiqueta}>Fecha de nacimiento</label>
        <p id="ayuda-fechaNacimiento" className={ayuda}>Debe ser mayor de edad (18 años cumplidos).</p>
        <input
          id="campo-fechaNacimiento"
          className={control}
          type="date"
          autoComplete="off"
          readOnly={bloqueado}
          value={valores.fechaNacimiento}
          onChange={e => cambiar('fechaNacimiento', e.target.value)}
          aria-invalid={errorDe('fechaNacimiento') ? true : undefined}
          aria-describedby={describir('fechaNacimiento', 'ayuda-fechaNacimiento')}
        />
        {textoError('fechaNacimiento')}
      </div>

      <fieldset className="mb-4 max-w-2xl rounded border-2 border-slate-500 px-4 py-3">
        <legend className="px-1 font-semibold">Autorizaciones (marque solo las que el titular autorice)</legend>
        <p id="texto-politica" className={ayuda}>{TEXTO_POLITICA}</p>
        <div className="my-2 grid grid-cols-[auto_1fr] items-center gap-x-3 gap-y-1 [&>p]:col-start-2">
          <input
            id="campo-finalidad-contacto"
            className="m-0 size-6 cursor-pointer accent-blue-700 disabled:cursor-not-allowed"
            type="checkbox"
            disabled={bloqueado}
            checked={valores.contacto}
            onChange={e => cambiar('contacto', e.target.checked)}
            aria-invalid={errorDe('finalidades.CONTACTO') ? true : undefined}
            aria-describedby={describir('finalidades.CONTACTO', 'texto-politica')}
          />
          <label htmlFor="campo-finalidad-contacto">
            CONTACTO: llamadas y mensajes de WhatsApp del centro de contacto
          </label>
          {textoError('finalidades.CONTACTO')}
        </div>
        <div className="my-2 grid grid-cols-[auto_1fr] items-center gap-x-3 gap-y-1 [&>p]:col-start-2">
          <input
            id="campo-finalidad-correo"
            className="m-0 size-6 cursor-pointer accent-blue-700 disabled:cursor-not-allowed"
            type="checkbox"
            disabled={bloqueado}
            checked={valores.finalidadCorreo}
            onChange={e => cambiar('finalidadCorreo', e.target.checked)}
            aria-invalid={errorDe('finalidades.CORREO') ? true : undefined}
            aria-describedby={describir('finalidades.CORREO', 'texto-politica')}
          />
          <label htmlFor="campo-finalidad-correo">CORREO: ofertas por correo electrónico</label>
          {textoError('finalidades.CORREO')}
        </div>
      </fieldset>

      {estado === 'pendiente' && (
        <div className={alerta} role="alert">
          <p id={ID_AVISO_PENDIENTE}>
            No sabemos si el registro llegó; reintenta antes de editar. Por un problema de conexión no hubo respuesta:
            los datos digitados se conservaron y quedan bloqueados para no registrar dos veces a la misma persona.
          </p>
          <button type="button" className={boton} ref={reintentar} onClick={() => void enviar()}>Reintentar</button>
        </div>
      )}
      {estado === 'rechazado' && (
        <div className={alerta} role="alert"><p>{rechazo}</p></div>
      )}

      <button type="submit" className={boton} aria-disabled={bloqueado ? true : undefined}>
        {estado === 'enviando' ? 'Registrando…' : 'Registrar'}
      </button>

      <p role="status" aria-live="polite" className={`${claseEstado} mt-2`}>{anuncio}</p>
    </form>
  )
}
