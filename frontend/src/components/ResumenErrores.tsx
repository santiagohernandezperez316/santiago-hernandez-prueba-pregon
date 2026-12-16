import { alerta, enlace } from '../estilos'
import type { ErrorCampo } from '../validacion/validar'

type Props = {
  errores: ErrorCampo[]
  idDeCampo: (campo: string) => string | undefined
}

export function ResumenErrores({ errores, idDeCampo }: Props) {
  if (errores.length === 0) return null

  const enfocar = (id: string) => (evento: React.MouseEvent) => {
    evento.preventDefault()
    document.getElementById(id)?.focus()
  }

  return (
    <div className={alerta} role="alert" aria-labelledby="resumen-errores-titulo">
      <h3 id="resumen-errores-titulo" className="font-semibold">
        {errores.length === 1 ? 'Hay 1 dato por corregir' : `Hay ${errores.length} datos por corregir`}
      </h3>
      <ul className="list-disc space-y-1 pl-6">
        {errores.map(e => {
          const id = idDeCampo(e.campo)
          return (
            <li key={e.campo}>
              {id ? <a href={`#${id}`} className={enlace} onClick={enfocar(id)}>{e.mensaje}</a> : e.mensaje}
            </li>
          )
        })}
      </ul>
    </div>
  )
}
