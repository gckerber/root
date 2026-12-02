// Plain session helpers. The server token is the credential. A stored sign-in
// without an expiry is an old session from when the website held the API key,
// and those are discarded.

export const SESSION_KEY = 'slv_admin'

const ROLES = new Set(['admin', 'village', 'police'])

export function readSession(raw, now = Date.now()) {
  if (!raw || typeof raw !== 'string') return null
  let data
  try {
    data = JSON.parse(raw)
  } catch {
    return null
  }
  if (!data || typeof data.key !== 'string' || data.key.length === 0) return null
  if (typeof data.expiresAt !== 'number' || !Number.isFinite(data.expiresAt)) return null
  if (now >= data.expiresAt) return null
  if (!ROLES.has(data.role)) return null
  return { key: data.key, role: data.role, expiresAt: data.expiresAt }
}

// True only when a previously valid session is past its server expiry.
// Older saved sign-ins, which have no expiry, are just discarded.
export function expiredStoredSession(raw, now = Date.now()) {
  if (!raw || readSession(raw, now)) return false
  try {
    const data = JSON.parse(raw)
    return typeof data?.expiresAt === 'number' && Number.isFinite(data.expiresAt) && now >= data.expiresAt
  } catch {
    return false
  }
}

export function sessionFromLogin(token, role, expiresAtIso, now = Date.now()) {
  const expiresAt = typeof expiresAtIso === 'string' ? Date.parse(expiresAtIso) : Number.NaN
  if (typeof token !== 'string' || token.length === 0) return null
  if (!ROLES.has(role)) return null
  if (!Number.isFinite(expiresAt) || expiresAt <= now) return null
  return { key: token, role, expiresAt }
}
