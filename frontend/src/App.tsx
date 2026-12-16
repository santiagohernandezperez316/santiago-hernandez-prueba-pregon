import { useState } from 'react'
import { FormularioRegistro } from './components/FormularioRegistro'
import { ListadoContactables } from './components/ListadoContactables'
import { CAMPANAS } from './config'
import { control, etiqueta } from './estilos'

export default function App() {
  const [campana, setCampana] = useState<string>(CAMPANAS[0])
  const [registros, setRegistros] = useState(0)

  return (
    <>
      <header className="mx-auto flex max-w-5xl flex-wrap items-end justify-between gap-4 border-b border-slate-500 p-4">
        <h1 className="text-2xl font-bold">Registro de prospectos</h1>
        <div className="flex flex-col gap-1">
          <label htmlFor="campana" className={etiqueta}>Campaña de la línea</label>
          <select id="campana" className={control} value={campana} onChange={e => setCampana(e.target.value)}>
            {CAMPANAS.map(c => <option key={c} value={c}>{c}</option>)}
          </select>
        </div>
      </header>
      <main className="mx-auto max-w-5xl p-4">
        <FormularioRegistro campana={campana} onRegistrado={() => setRegistros(n => n + 1)} />
        <ListadoContactables key={`${campana}:${registros}`} campana={campana} />
      </main>
    </>
  )
}
