import test from 'node:test'
import assert from 'node:assert/strict'
import { expiredStoredSession, readSession, sessionFromLogin } from './session.js'

const future = Date.parse('2026-12-02T20:00:00.000Z')
const now = Date.parse('2026-12-02T15:00:00.000Z')

test('a session without an expiry is dropped', () => {
  const old = JSON.stringify({ key: 'leaked-api-key', role: 'admin', loggedInAt: now })
  assert.equal(readSession(old, now), null)
})

test('an expired session is dropped', () => {
  const raw = JSON.stringify({ key: 'token', role: 'village', expiresAt: now - 1 })
  assert.equal(readSession(raw, now), null)
  assert.equal(expiredStoredSession(raw, now), true)
})

test('an old sign-in with no expiry is not reported as expired', () => {
  const old = JSON.stringify({ key: 'leaked-api-key', role: 'admin', loggedInAt: now })
  assert.equal(expiredStoredSession(old, now), false)
})

test('a session that is still inside its window is kept', () => {
  const raw = JSON.stringify({ key: 'token', role: 'police', expiresAt: future })
  assert.deepEqual(readSession(raw, now), { key: 'token', role: 'police', expiresAt: future })
})

test('a tampered role is not treated as signed in', () => {
  const raw = JSON.stringify({ key: 'token', role: 'admin ', expiresAt: future })
  assert.equal(readSession(raw, now), null)
})

test('login rejects a token the server already considers expired', () => {
  assert.equal(sessionFromLogin('token', 'admin', '2026-12-02T14:00:00.000Z', now), null)
})

test('login keeps the server expiry', () => {
  const session = sessionFromLogin('token', 'village', '2026-12-02T20:00:00.000Z', now)
  assert.equal(session.role, 'village')
  assert.equal(session.expiresAt, future)
})
