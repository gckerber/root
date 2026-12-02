// src/utils/context.jsx
import { createContext, useContext, useState, useCallback, useEffect } from 'react'
import { SESSION_KEY, expiredStoredSession, readSession } from './session'

// ── Auth ─────────────────────────────────────────────────────
const AuthContext = createContext(null)

function endSession() {
  sessionStorage.removeItem(SESSION_KEY)
  if (!window.location.pathname.startsWith('/login')) {
    window.location.assign('/login?expired=1')
  }
}

export function AuthProvider({ children }) {
  const [auth, setAuth] = useState(() => {
    const raw = sessionStorage.getItem(SESSION_KEY)
    const session = readSession(raw)
    if (!session) {
      if (expiredStoredSession(raw)) sessionStorage.setItem('slv_session_expired', '1')
      sessionStorage.removeItem(SESSION_KEY)
    }
    return session
  })

  const login = useCallback((session) => {
    sessionStorage.setItem(SESSION_KEY, JSON.stringify(session))
    setAuth(session)
  }, [])

  const logout = useCallback(() => {
    sessionStorage.removeItem(SESSION_KEY)
    setAuth(null)
  }, [])

  useEffect(() => {
    const original = window.fetch.bind(window)
    window.fetch = async (input, init) => {
      const res = await original(input, init)
      const url = typeof input === 'string' ? input : input instanceof Request ? input.url : ''
      if (res.status !== 401 || !url.startsWith(API_BASE) || url.includes('/api/admin-login')) return res
      const hadSession = !!sessionStorage.getItem(SESSION_KEY)
      let code = ''
      try {
        code = (await res.clone().json()).code || ''
      } catch { /* the body is not JSON */ }
      if (hadSession || code === 'session_expired') {
        sessionStorage.removeItem(SESSION_KEY)
        setAuth(null)
        if (!window.location.pathname.startsWith('/login')) {
          window.location.assign('/login?expired=1')
        }
      }
      return res
    }
    return () => { window.fetch = original }
  }, [])

  useEffect(() => {
    if (!auth?.expiresAt) return undefined
    const delay = Math.max(0, auth.expiresAt - Date.now())
    const timer = setTimeout(() => {
      sessionStorage.removeItem(SESSION_KEY)
      setAuth(null)
      endSession()
    }, delay)
    return () => clearTimeout(timer)
  }, [auth])

  useEffect(() => {
    if (!auth?.key) return undefined
    let cancel = false
    fetch(`${API_BASE}/api/admin-session`, { headers: { 'x-admin-key': auth.key } })
      .then(async (res) => {
        if (cancel || !res.ok) return null
        return res.json()
      })
      .then((data) => {
        if (cancel || !data) return
        const expiresAt = typeof data.expiresAt === 'string' ? Date.parse(data.expiresAt) : Number.NaN
        const role = data.role === 'admin' || data.role === 'village' || data.role === 'police' ? data.role : auth.role
        if (!Number.isFinite(expiresAt)) return
        setAuth((current) => {
          if (!current || current.key !== auth.key) return current
          if (current.expiresAt === expiresAt && current.role === role) return current
          const next = { ...current, role, expiresAt }
          sessionStorage.setItem(SESSION_KEY, JSON.stringify(next))
          return next
        })
      })
      .catch(() => {})
    return () => { cancel = true }
  }, [auth?.key])

  return (
    <AuthContext.Provider value={{ auth, login, logout, isLoggedIn: !!auth, role: auth?.role || '' }}>
      {children}
    </AuthContext.Provider>
  )
}

export const useAuth = () => useContext(AuthContext)

// ── Toast ─────────────────────────────────────────────────────
const ToastContext = createContext(null)

export function ToastProvider({ children }) {
  const [toasts, setToasts] = useState([])

  const toast = useCallback((message, type = 'success') => {
    const id = Date.now()
    setToasts((t) => [...t, { id, message, type }])
    setTimeout(() => setToasts((t) => t.filter((x) => x.id !== id)), 3500)
  }, [])

  return (
    <ToastContext.Provider value={toast}>
      {children}
      {/* Toast container */}
      <div className="fixed bottom-6 right-6 z-50 flex flex-col gap-2 pointer-events-none">
        {toasts.map((t) => (
          <div
            key={t.id}
            className={`toast-enter flex items-center gap-3 px-4 py-3 rounded-xl shadow-2xl text-sm font-medium pointer-events-auto max-w-sm ${
              t.type === 'success'
                ? 'bg-green-500 text-white'
                : t.type === 'error'
                ? 'bg-red-500 text-white'
                : 'bg-slate-700 text-white'
            }`}
          >
            <span>{t.type === 'success' ? '✓' : t.type === 'error' ? '✕' : 'ℹ'}</span>
            {t.message}
          </div>
        ))}
      </div>
    </ToastContext.Provider>
  )
}

export const useToast = () => useContext(ToastContext)

// ── API helper ────────────────────────────────────────────────
export const API_BASE = 'https://func-village-prod.azurewebsites.net'

export async function apiCall(method, path, body, adminKey) {
  const res = await fetch(`${API_BASE}/api${path}`, {
    method,
    headers: {
      'Content-Type': 'application/json',
      'x-admin-key': adminKey || '',
    },
    body: body ? JSON.stringify(body) : undefined,
  })
  if (!res.ok) {
    const err = await res.json().catch(() => ({}))
    throw new Error(err.message || `HTTP ${res.status}`)
  }
  return res.json()
}

export async function uploadFile(file, container, adminKey) {
  // Get a SAS upload URL from the API
  const { uploadUrl, publicUrl } = await apiCall(
    'POST',
    '/upload-url',
    { container, filename: file.name, contentType: file.type },
    adminKey
  )
  // Upload directly to blob storage
  await fetch(uploadUrl, {
    method: 'PUT',
    headers: {
      'x-ms-blob-type': 'BlockBlob',
      'Content-Type': file.type,
    },
    body: file,
  })
  return publicUrl
}
