// apps/admin/src/pages/FindSantaAdmin.jsx
// Anonymous Find Santa totals. Read-only: nothing here can reset the counts.
import { useCallback, useEffect, useState } from 'react'
import { Gift, RefreshCw } from 'lucide-react'
import { useAuth, useToast } from '../utils/context'

// Same Function App as the other admin pages. A local `npm run dev` can point
// elsewhere with VITE_API_BASE_URL; the production build always uses this host.
const API = !import.meta.env.PROD && import.meta.env.VITE_API_BASE_URL
  ? import.meta.env.VITE_API_BASE_URL
  : 'https://func-village-prod.azurewebsites.net'

function fmtDay(iso) {
  if (!iso) return ''
  const [y, m, d] = iso.split('-').map(Number)
  return new Date(y, m - 1, d).toLocaleDateString('en-US', {
    month: 'short', day: 'numeric', year: 'numeric',
  })
}

const empty = { plays: 0, santasFound: 0, completions: 0 }

export default function FindSantaAdmin() {
  const { auth } = useAuth()
  const toast = useToast()
  const [data, setData] = useState(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const res = await fetch(`${API}/api/find-santa`, {
        headers: { 'x-admin-key': auth.key },
      })
      const body = await res.json().catch(() => ({}))
      if (!res.ok) throw new Error(body.message || `Could not load counts (HTTP ${res.status})`)
      setData(body)
    } catch (err) {
      // Keep the last counts on screen; the error shows above them.
      setError(err.message || 'Could not load counts')
      toast(err.message || 'Could not load counts', 'error')
    }
    setLoading(false)
  }, [auth.key, toast])

  useEffect(() => { load() }, [load])

  const totals = data?.totals || empty
  const today = data?.todayCounts || empty
  const ready = !!data

  return (
    <div className="max-w-3xl">
      <div className="section-header">
        <div>
          <h2 className="text-xl font-semibold text-white flex items-center gap-2">
            <Gift size={20} className="text-red-400" /> Find Santa
          </h2>
          <p className="text-slate-500 text-sm mt-1">
            How many times the holiday game has been played. No names or other personal details are stored.
          </p>
        </div>
        <button onClick={load} disabled={loading} className="btn-ghost">
          <RefreshCw size={14} className={loading ? 'animate-spin' : ''} /> Refresh
        </button>
      </div>

      {error && (
        <div className="card p-4 mb-4 border-red-600/30 text-red-300 text-sm">{error}</div>
      )}

      {!ready && !error && loading && (
        <p className="text-slate-500 text-sm">Loading counts…</p>
      )}

      {ready && (
      <>
      <div className="grid sm:grid-cols-3 gap-4 mb-4">
        <Stat label="Games started" value={totals.plays} hint="Someone pressed Start and the streets loaded" />
        <Stat label="Santas found" value={totals.santasFound} hint="Each time a player catches Santa" />
        <Stat label="Games finished" value={totals.completions} hint="All five spots found" />
      </div>

      <div className="card p-5 mb-4">
        <div className="text-xs font-medium text-slate-500 uppercase tracking-wider mb-3">
          Today{data?.today ? ` · ${fmtDay(data.today)}` : ''} · Eastern time
        </div>
        <div className="grid grid-cols-3 gap-3 text-center">
          <Mini label="Started" value={today.plays} />
          <Mini label="Santas" value={today.santasFound} />
          <Mini label="Finished" value={today.completions} />
        </div>
      </div>

      <div className="card overflow-hidden">
        <div className="px-5 py-4 border-b border-slate-800 text-sm text-slate-400">
          Daily totals
        </div>
        {loading && !data ? (
          <p className="px-5 py-8 text-slate-500 text-sm">Loading counts…</p>
        ) : !data?.days?.length ? (
          <p className="px-5 py-8 text-slate-500 text-sm">
            No plays yet. Totals show up here after someone starts the game.
          </p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="text-left text-slate-500">
                  <th className="px-5 py-3 font-medium">Date</th>
                  <th className="px-5 py-3 font-medium">Started</th>
                  <th className="px-5 py-3 font-medium">Santas found</th>
                  <th className="px-5 py-3 font-medium">Finished</th>
                </tr>
              </thead>
              <tbody>
                {data.days.map((d) => (
                  <tr key={d.date} className="border-t border-slate-800 text-slate-200">
                    <td className="px-5 py-3 whitespace-nowrap">{fmtDay(d.date)}</td>
                    <td className="px-5 py-3">{d.plays}</td>
                    <td className="px-5 py-3">{d.santasFound}</td>
                    <td className="px-5 py-3">{d.completions}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <p className="text-slate-600 text-xs mt-4 leading-relaxed">
        The game runs from November 20 through January 6. A play is counted when the streets
        finish loading, not when someone only opens the page. Repeat clicks a few seconds apart
        are ignored. These numbers cannot be reset from this page.
        {data?.storage === 'memory' && ' The database is not connected, so these numbers are only on this server and will disappear when it restarts.'}
      </p>
      </>
      )}
    </div>
  )
}

function Stat({ label, value, hint }) {
  return (
    <div className="card p-5">
      <div className="text-3xl font-semibold text-white tabular-nums">{value ?? '—'}</div>
      <div className="text-slate-200 text-sm mt-1">{label}</div>
      <div className="text-slate-500 text-xs mt-2 leading-relaxed">{hint}</div>
    </div>
  )
}

function Mini({ label, value }) {
  return (
    <div>
      <div className="text-2xl font-semibold text-white tabular-nums">{value ?? 0}</div>
      <div className="text-slate-500 text-xs mt-1">{label}</div>
    </div>
  )
}
