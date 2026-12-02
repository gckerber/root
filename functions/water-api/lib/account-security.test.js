const test = require('node:test')
const assert = require('node:assert/strict')
const crypto = require('crypto')
const {
  RATE_WINDOW_MS,
  RATE_MAX,
  hmacLast4,
  encryptSSN,
  decryptSSN,
  maskSSN,
  sanitizeAccount,
  createMemoryLimiter,
  isRateLimited,
} = require('./account-security')

const key = crypto.randomBytes(32)

test('hmac of the last four does not require decrypting the stored SSN', () => {
  const encrypted = encryptSSN('123-45-6789', key)
  assert.equal(decryptSSN(encrypted, key), '123-45-6789')
  assert.equal(hmacLast4('6789', key), hmacLast4('6789', key))
  assert.notEqual(hmacLast4('6789', key), hmacLast4('6788', key))
  assert.equal(maskSSN('123-45-6789'), '***-**-6789')
})

test('a response drops the encrypted SSN and the hash', () => {
  const safe = sanitizeAccount({
    id: '1',
    name: 'Ada',
    ssnEncrypted: encryptSSN('111-22-3333', key),
    ssnLast4Hmac: 'secret-hash',
  }, key)
  assert.equal(safe.name, 'Ada')
  assert.equal(safe.ssnMasked, '***-**-3333')
  assert.equal(safe.ssnEncrypted, undefined)
  assert.equal(safe.ssnLast4Hmac, undefined)
})

test('memory rate limit blocks the request after the window max', () => {
  const limit = createMemoryLimiter()
  const now = 1_700_000_000_000
  for (let i = 0; i < RATE_MAX; i++) assert.equal(limit('10.0.0.8', now), false)
  assert.equal(limit('10.0.0.8', now), true)
  assert.equal(limit('10.0.0.8', now + RATE_WINDOW_MS + 1), false)
})

test('cosmos rate limit counts without storing the raw IP', async () => {
  const docs = new Map()
  const container = {
    item(id) {
      return {
        async read() {
          if (!docs.has(id)) {
            const err = new Error('missing')
            err.code = 404
            throw err
          }
          return { resource: { ...docs.get(id) } }
        },
        async replace(next) {
          docs.set(id, { ...next, _etag: 'e' })
        },
      }
    },
    items: {
      async create(next) {
        docs.set(next.id, { ...next, _etag: 'e' })
      },
    },
  }
  const memory = createMemoryLimiter()
  for (let i = 0; i < RATE_MAX; i++) {
    assert.equal(await isRateLimited(container, memory, '203.0.113.5', key), false)
  }
  assert.equal(await isRateLimited(container, memory, '203.0.113.5', key), true)
  const stored = [...docs.keys()]
  assert.equal(stored.length, 1)
  assert.equal(stored[0].includes('203.0.113.5'), false)
})
