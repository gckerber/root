// functions/water-api/lookup/index.js
//
// Account lookup for the water portal.
//   • Full SSNs are stored with AES-256-CBC. The key lives in Key Vault (ssn-encryption-key).
//   • Last-4 search compares HMAC-SHA256 of those four digits (ssnLast4Hmac).
//     It does not read or decrypt every account.
//   • The matched account is decrypted once so the response can show ***-**-1234.
//     The full SSN and the hash are removed before the response is sent.
//   • Lookups are rate-limited per IP. The counter is stored in Cosmos when that
//     container can be created, so a restart does not clear it.
//   • Account numbers and addresses are accepted in the POST body, not the URL.

const { CosmosClient } = require('@azure/cosmos')
const { DefaultAzureCredential } = require('@azure/identity')
const { SecretClient } = require('@azure/keyvault-secrets')
const {
  hmacLast4,
  sanitizeAccount,
  createMemoryLimiter,
  isRateLimited,
} = require('../lib/account-security')

let _cosmosClient = null
let _encryptionKey = null
let _rateContainer
let _hmacReady = false
const memoryLimited = createMemoryLimiter()

async function bootstrap() {
  if (_cosmosClient && _encryptionKey) return

  const cred = new DefaultAzureCredential()
  const kv = new SecretClient(process.env.KEY_VAULT_URI, cred)
  const [cosmosSecret, encKeySecret] = await Promise.all([
    kv.getSecret('cosmos-connection-string'),
    kv.getSecret('ssn-encryption-key'),
  ])

  _cosmosClient = new CosmosClient(cosmosSecret.value)
  _encryptionKey = Buffer.from(encKeySecret.value, 'hex')
}

async function rateContainer() {
  if (_rateContainer !== undefined) return _rateContainer
  try {
    const db = _cosmosClient.database('waterdb')
    const { container } = await db.containers.createIfNotExists({
      id: 'lookupRateLimits',
      partitionKey: { paths: ['/id'] },
      defaultTtl: 20 * 60,
    })
    _rateContainer = container
  } catch (err) {
    console.error('Rate-limit container unavailable; using the in-memory limit.', err.message)
    _rateContainer = null
  }
  return _rateContainer
}

async function hmacIndexReady(container) {
  if (_hmacReady) return true
  const { resources } = await container.items
    .query({ query: 'SELECT TOP 1 c.id FROM c WHERE IS_DEFINED(c.ssnLast4Hmac)' })
    .fetchAll()
  _hmacReady = resources.length > 0
  return _hmacReady
}

module.exports = async function (context, req) {
  const headers = {
    'Content-Type': 'application/json',
    'Access-Control-Allow-Origin': '*',
    'Cache-Control': 'no-store, no-cache, must-revalidate',
    Pragma: 'no-cache',
  }

  if (req.method === 'OPTIONS') {
    context.res = {
      status: 204,
      headers: { ...headers, 'Access-Control-Allow-Methods': 'POST', 'Access-Control-Allow-Headers': 'Content-Type' },
    }
    return
  }

  if (req.method !== 'POST') {
    context.res = { status: 405, headers, body: { message: 'Method not allowed' } }
    return
  }

  try {
    await bootstrap()
    const ip = req.headers['x-forwarded-for']?.split(',')[0]?.trim() || 'unknown'
    if (await isRateLimited(await rateContainer(), memoryLimited, ip, _encryptionKey)) {
      context.res = { status: 429, headers, body: { message: 'Too many lookup attempts. Please try again in 10 minutes.' } }
      return
    }

    const { method, query, ssnLast4 } = req.body || {}

    if (!method || !['address', 'account', 'ssn'].includes(method)) {
      context.res = { status: 400, headers, body: { message: 'Invalid lookup method' } }
      return
    }

    if (method === 'ssn') {
      if (!ssnLast4 || !/^\d{4}$/.test(ssnLast4)) {
        context.res = { status: 400, headers, body: { message: 'Last 4 digits of SSN required' } }
        return
      }
    } else if (!query?.trim() || query.trim().length < 3) {
      context.res = { status: 400, headers, body: { message: 'Search query is required' } }
      return
    }

    const container = _cosmosClient.database('waterdb').container('accounts')
    let account = null

    if (method === 'account') {
      const { resources } = await container.items
        .query({
          query: 'SELECT * FROM c WHERE c.accountNumber = @acct',
          parameters: [{ name: '@acct', value: query.trim().toUpperCase() }],
        })
        .fetchAll()
      account = resources[0] || null
    } else if (method === 'address') {
      const { resources } = await container.items
        .query({
          query: 'SELECT * FROM c WHERE CONTAINS(LOWER(c.address), @addr)',
          parameters: [{ name: '@addr', value: query.trim().toLowerCase() }],
        })
        .fetchAll()
      account = resources[0] || null
    } else {
      const { resources } = await container.items
        .query({
          query: 'SELECT * FROM c WHERE c.ssnLast4Hmac = @h',
          parameters: [{ name: '@h', value: hmacLast4(ssnLast4, _encryptionKey) }],
        })
        .fetchAll()
      account = resources[0] || null
      if (!account && !(await hmacIndexReady(container))) {
        context.res = {
          status: 503,
          headers,
          body: {
            message: 'SSN lookup is temporarily unavailable. Please look up your account by address or account number, or call (740) 568-7800.',
          },
        }
        return
      }
    }

    if (!account) {
      context.res = { status: 404, headers, body: { message: 'No account found. Please check your information.' } }
      return
    }

    const safeAccount = sanitizeAccount(account, _encryptionKey)
    context.log(`Account lookup successful: ${safeAccount.accountNumber} via ${method}`)
    context.res = { status: 200, headers, body: safeAccount }
  } catch (err) {
    context.log.error('Lookup error:', err.message)
    context.res = { status: 500, headers, body: { message: 'Lookup service unavailable. Please try again or call (740) 568-7800.' } }
  }
}
