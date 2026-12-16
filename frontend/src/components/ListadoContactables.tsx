import { useEffect, useState } from 'react'
import {
  Cancelado,
  listarContactables,
  POLITICA_POR_DEFECTO,
  type PaginaContactables,
  type PoliticaReintentos,
} from '../api/cliente'
import { alerta, boton, celda, estado as claseEstado } from '../estilos'

type Props = {
  campana: string
  politicaReintentos?: PoliticaReintentos
}

type Estado =
  | { tipo: 'cargando' }
  | { tipo: 'listo'; pagina: PaginaContactables }
  | { tipo: 'error' }

const formatearFecha = (iso: string) => `${iso.slice(0, 10)} ${iso.slice(11, 16)}`

export function ListadoContactables({ campana, politicaReintentos = POLITICA_POR_DEFECTO }: Props) {
  const [pilaCursores, setPilaCursores] = useState<(string | null)[]>([null])
  const [estado, setEstado] = useState<Estado>({ tipo: 'cargando' })
  const [intento, setIntento] = useState(0)
  const cursor = pilaCursores[pilaCursores.length - 1]
  const numeroPagina = pilaCursores.length

  useEffect(() => {
    const controlador = new AbortController()
    setEstado({ tipo: 'cargando' })
    listarContactables(campana, cursor, controlador.signal, politicaReintentos)
      .then(pagina => setEstado({ tipo: 'listo', pagina }))
      .catch(e => {
        if (!(e instanceof Cancelado)) setEstado({ tipo: 'error' })
      })
    return () => controlador.abort()
  }, [campana, cursor, intento, politicaReintentos])

  const pagina = estado.tipo === 'listo' ? estado.pagina : null
  const hayAnterior = numeroPagina > 1 && estado.tipo !== 'cargando'

  return (
    <section className="mb-8" aria-labelledby="titulo-listado">
      <h2 id="titulo-listado" className="mb-1 text-xl font-semibold">Prospectos contactables</h2>

      <p role="status" aria-live="polite" className={claseEstado}>
        {estado.tipo === 'cargando' ? 'Cargando prospectos…' : ''}
      </p>

      {estado.tipo === 'error' && (
        <div className={alerta} role="alert">
          <p>No fue posible cargar los prospectos.</p>
          <button type="button" className={boton} onClick={() => setIntento(n => n + 1)}>Reintentar</button>
        </div>
      )}

      {pagina && pagina.items.length === 0 && (
        <p>No hay prospectos contactables en {campana}.</p>
      )}

      {pagina && pagina.items.length > 0 && (
        <div className="overflow-x-auto" aria-busy={estado.tipo !== 'listo'}>
          <table className="w-full border-collapse">
            <caption className="pb-2 text-left font-semibold">Contactables de {campana}, página {numeroPagina}, del más reciente al más antiguo</caption>
            <thead>
              <tr>
                <th scope="col" className={`${celda} font-semibold`}>Id</th>
                <th scope="col" className={`${celda} font-semibold`}>Nombre completo</th>
                <th scope="col" className={`${celda} font-semibold`}>Correo</th>
                <th scope="col" className={`${celda} font-semibold`}>Celular</th>
                <th scope="col" className={`${celda} font-semibold`}>Autorización de contacto</th>
              </tr>
            </thead>
            <tbody>
              {pagina.items.map(p => (
                <tr key={p.id}>
                  <th scope="row" className={`${celda} font-medium`}>{p.id}</th>
                  <td className={celda}>{p.nombreCompleto}</td>
                  <td className={celda}>{p.correo}</td>
                  <td className={celda}>{p.celular}</td>
                  <td className={celda}><time dateTime={p.fechaAutorizacionContacto}>{formatearFecha(p.fechaAutorizacionContacto)}</time></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <nav aria-label="Paginación del listado" className="mt-4 flex items-center gap-4">
        <button
          type="button"
          className={boton}
          onClick={() => hayAnterior && setPilaCursores(p => p.slice(0, -1))}
          aria-disabled={hayAnterior ? undefined : true}
        >
          Anterior
        </button>
        <span>Página {numeroPagina}</span>
        <button
          type="button"
          className={boton}
          onClick={() => pagina?.siguienteCursor && setPilaCursores(p => [...p, pagina.siguienteCursor])}
          aria-disabled={pagina?.siguienteCursor ? undefined : true}
        >
          Siguiente
        </button>
      </nav>
    </section>
  )
}
