// Shared helpers for water-account SSN handling.
// The HMAC key is the same 32-byte Key Vault secret used for AES-256-CBC
// (ssn-encryption-key). No second secret is required.
const crypto = require('crypto')

const RATE_WINDOW_MS = 10 * 60 * 1000
const RATE_MAX = 10

function hmacLast4(last4, key) {
  return crypto.createHmac('sha256', key).update(String(last4)).digest('hex')
}

function encryptSSN(ssn, key) {
  const iv = crypto.randomBytes(16)
  const cipher = crypto.createCipheriv('aes-256-cbc', key, iv)
  const encrypted = Buffer.concat([cipher.update(String(ssn), 'utf8'), cipher.final()])
  return `${iv.toString('hex')}:${encrypted.toString('hex')}`
}

function decryptSSN(encryptedValue, key) {
  const [ivHex, encHex] = String(encryptedValue).split(':')
  const decipher = crypto.createDecipheriv('aes-256-cbc', key, Buffer.from(ivHex, 'hex'))
  return Buffer.concat([decipher.update(Buffer.from(encHex, 'hex')), decipher.final()]).toString('utf8')
}

function last4Digits(ssn) {
  return String(ssn || '').replace(/\D/g, '').slice(-4)
}

function maskSSN(ssn) {
  const last4 = last4Digits(ssn)
  if (last4.length < 4) return '***-**-****'
  return `***-**-${last4}`
}

// Decrypts only this one account so the response can show ***-**-1234.
// The lookup itself never decrypts the account list.
function sanitizeAccount(account, key) {
  const sanitized = { ...account }
  if (sanitized.ssnEncrypted) {
    try {
      sanitized.ssnMasked = maskSSN(decryptSSN(sanitized.ssnEncrypted, key))
    } catch {
      sanitized.ssnMasked = '***-**-****'
    }
  }
  delete sanitized.ssnEncrypted
  delete sanitized.ssnLast4Hmac
  for (const field of ['_rid', '_self', '_etag', '_attachments', '_ts']) delete sanitized[field]
  return sanitized
}

function createMemoryLimiter() {
  const store = new Map()
  return function isLimited(ip, now = Date.now()) {
    const rec = store.get(ip)
    if (!rec || now - rec.start > RATE_WINDOW_MS) {
      store.set(ip, { count: 1, start: now })
      return false
    }
    rec.count += 1
    return rec.count > RATE_MAX
  }
}

function statusOf(err) {
  return err.statusCode || err.code
}

function ipDocumentId(ip, key) {
  return crypto.createHmac('sha256', key).update(`lookup-rate:${ip}`).digest('hex')
}

// Prefers a Cosmos counter so the limit survives a restart. Falls back to
// memory when the container is missing or the write conflicts too many times.
async function isRateLimited(container, memoryLimiter, ip, key) {
  if (!container) return memoryLimiter(ip)
  const id = ipDocumentId(ip, key)
  const now = Date.now()
  for (let attempt = 0; attempt < 4; attempt++) {
    let doc = null
    try {
      const res = await container.item(id, id).read()
      doc = res.resource || null
    } catch (err) {
      if (statusOf(err) !== 404) return memoryLimiter(ip)
    }
    const fresh = !doc || now - doc.start > RATE_WINDOW_MS
    const next = fresh
      ? { id, start: now, count: 1, ttl: 1200 }
      : { id, start: doc.start, count: doc.count + 1, ttl: 1200 }
    try {
      if (!doc) await container.items.create(next)
      else {
        await container.item(id, id).replace(next, {
          accessCondition: { type: 'IfMatch', condition: doc._etag },
        })
      }
      return next.count > RATE_MAX
    } catch (err) {
      if (statusOf(err) === 409 || statusOf(err) === 412) continue
      return memoryLimiter(ip)
    }
  }
  return memoryLimiter(ip)
}

module.exports = {
  RATE_WINDOW_MS,
  RATE_MAX,
  hmacLast4,
  encryptSSN,
  decryptSSN,
  last4Digits,
  maskSSN,
  sanitizeAccount,
  createMemoryLimiter,
  isRateLimited,
}
