// Short seasonal greeting. Dismissed through the end of the current season.
import { useState } from 'react'
import { X } from 'lucide-react'
import { useSeason } from './ThemeProvider'
import { seasonEndDate } from './seasons'

const KEY = 'slv-season-banner'

function dismissToken(seasonId) {
  const end = seasonEndDate(seasonId)
  const day = `${end.getFullYear()}-${String(end.getMonth() + 1).padStart(2, '0')}-${String(end.getDate()).padStart(2, '0')}`
  return `${seasonId}:${day}`
}

function isDismissed(seasonId) {
  try {
    return localStorage.getItem(KEY) === dismissToken(seasonId)
  } catch {
    return false
  }
}

export default function HolidayBanner() {
  const season = useSeason()
  const [hidden, setHidden] = useState(() => !season.greeting || isDismissed(season.id))
  if (!season.greeting || hidden) return null

  return (
    <div
      role="region"
      aria-label={`${season.name} greeting`}
      style={{
        background: 'var(--c-primary)',
        color: '#fff',
        padding: '.35rem var(--px)',
        display: 'flex',
        alignItems: 'center',
        gap: '.75rem',
      }}
    >
      <p style={{ flex: '1 1 auto', margin: 0, fontSize: '.9rem', lineHeight: 1.4, minWidth: 0 }}>
        <strong style={{ fontWeight: 800 }}>{season.greeting}.</strong> {season.tagline}
      </p>
      <button
        type="button"
        aria-label="Dismiss greeting"
        onClick={() => {
          try { localStorage.setItem(KEY, dismissToken(season.id)) } catch { /* ignore */ }
          setHidden(true)
        }}
        style={{
          flex: '0 0 auto',
          minWidth: 44,
          minHeight: 44,
          display: 'inline-flex',
          alignItems: 'center',
          justifyContent: 'center',
          background: 'transparent',
          border: 'none',
          color: '#fff',
          cursor: 'pointer',
          padding: 0,
        }}
      >
        <X size={18} />
      </button>
    </div>
  )
}
