// src/pages/Login.jsx
import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { useAuth, useToast, API_BASE } from '../utils/context'
import { sessionFromLogin } from '../utils/session'
import { Lock, Eye, EyeOff, Shield } from 'lucide-react'

const ROLE_GREETINGS = {
  admin:   'Welcome back!',
  village: 'Welcome, Village Admin!',
  police:  'Welcome, Police Admin!',
}

export default function Login() {
  const { login } = useAuth()
  const toast = useToast()
  const navigate = useNavigate()
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [showPw, setShowPw] = useState(false)
  const [loading, setLoading] = useState(false)
  const [shake, setShake] = useState(false)

  useEffect(() => {
    const url = new URL(window.location.href)
    const flagged = sessionStorage.getItem('slv_session_expired') === '1'
    if (url.searchParams.get('expired') !== '1' && !flagged) return
    sessionStorage.removeItem('slv_session_expired')
    url.searchParams.delete('expired')
    const next = url.pathname + (url.search ? url.search : '')
    window.history.replaceState({}, '', next)
    toast('Your session expired. Sign in again.', 'error')
  }, [toast])

  async function handleSubmit(e) {
    e.preventDefault()
    setLoading(true)
    try {
      const res = await fetch(`${API_BASE}/api/admin-login`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ username, password }),
      })
      const data = await res.json().catch(() => ({}))
      const session = sessionFromLogin(data.token, data.role, data.expiresAt)
      if (!res.ok || !session) {
        setShake(true)
        setTimeout(() => setShake(false), 600)
        toast(data.message || (res.ok ? 'Sign-in did not return a valid session. Please try again.' : 'Invalid username or password'), 'error')
        return
      }
      login(session)
      toast(ROLE_GREETINGS[data.role] || 'Welcome back!', 'success')
      navigate('/', { replace: true })
    } catch {
      toast('Could not reach the sign-in service. Please try again.', 'error')
    } finally {
      setLoading(false)
    }
  }

  return (
    <div className="min-h-screen bg-slate-950 flex items-center justify-center p-4">
      <div className="absolute inset-0 overflow-hidden pointer-events-none">
        <div className="absolute top-0 left-1/2 -translate-x-1/2 w-[800px] h-[600px] bg-blue-900/10 rounded-full blur-3xl" />
      </div>

      <div className="relative w-full max-w-sm">
        <style>{`
          @keyframes shake {
            0%,100%{transform:translateX(0)}
            20%{transform:translateX(-8px)}
            40%{transform:translateX(8px)}
            60%{transform:translateX(-6px)}
            80%{transform:translateX(6px)}
          }
          .shake { animation: shake 0.5s ease-in-out; }
        `}</style>

        <div className="text-center mb-8">
          <div className="inline-flex items-center justify-center w-16 h-16 bg-blue-600/20 border border-blue-500/30 rounded-2xl mb-4">
            <Shield size={28} className="text-blue-400" />
          </div>
          <h1 className="text-2xl font-semibold text-white">Admin Panel</h1>
          <p className="text-slate-500 text-sm mt-1">Village of Saint Louisville, Ohio</p>
        </div>

        <div className={`card p-6 ${shake ? 'shake' : ''}`}>
          <form onSubmit={handleSubmit} className="space-y-4">
            <div>
              <label className="label">Username</label>
              <input
                type="text"
                required
                value={username}
                onChange={(e) => setUsername(e.target.value)}
                placeholder="username"
                className="input"
                autoComplete="username"
                autoFocus
              />
            </div>
            <div>
              <label className="label">Password</label>
              <div className="relative">
                <input
                  type={showPw ? 'text' : 'password'}
                  required
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  placeholder="••••••••••••"
                  className="input pr-12"
                  autoComplete="current-password"
                />
                <button
                  type="button"
                  onClick={() => setShowPw((s) => !s)}
                  className="absolute right-3 top-1/2 -translate-y-1/2 text-slate-500 hover:text-slate-300 transition-colors"
                >
                  {showPw ? <EyeOff size={16} /> : <Eye size={16} />}
                </button>
              </div>
            </div>
            <button
              type="submit"
              disabled={loading}
              className="w-full py-3 bg-blue-600 hover:bg-blue-500 disabled:opacity-50 text-white font-medium rounded-xl transition-all flex items-center justify-center gap-2"
            >
              <Lock size={15} />
              {loading ? 'Signing in…' : 'Sign In'}
            </button>
          </form>
        </div>
      </div>
    </div>
  )
}
