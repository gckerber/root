#!/usr/bin/env node
// Backfill ssnLast4Hmac on water accounts.
//
// Decrypts each stored SSN once, writes HMAC-SHA256 of the last four digits,
// and leaves ssnEncrypted in place. Safe to run more than once.
//
//   cd functions/water-api
//   npm install
//   export COSMOS_CONNECTION_STRING="..."
//   export SSN_ENCRYPTION_KEY="$(az keyvault secret show --name ssn-encryption-key --vault-name YOUR_VAULT --query value -o tsv)"
//   node scripts/migrate-ssn-last4-hmac.js --dry-run
//   node scripts/migrate-ssn-last4-hmac.js
//
// The key is the existing ssn-encryption-key (64 hex characters). No new secret.

const { CosmosClient } = require('@azure/cosmos')
const { decryptSSN, hmacLast4, last4Digits } = require('../lib/account-security')

const dryRun = process.argv.includes('--dry-run')

async function main() {
  const connection = process.env.COSMOS_CONNECTION_STRING
  const keyHex = (process.env.SSN_ENCRYPTION_KEY || '').trim()
  if (!connection || !keyHex) {
    console.error('Set COSMOS_CONNECTION_STRING and SSN_ENCRYPTION_KEY (hex) before running.')
    process.exit(1)
  }
  const key = Buffer.from(keyHex, 'hex')
  if (key.length !== 32) {
    console.error('SSN_ENCRYPTION_KEY must be 32 bytes (64 hex characters).')
    process.exit(1)
  }

  const client = new CosmosClient(connection)
  const container = client.database('waterdb').container('accounts')
  const { resource: info } = await container.read()
  const pkPath = (info.partitionKey.paths[0] || '/id').replace(/^\//, '')

  const { resources } = await container.items.query('SELECT * FROM c').fetchAll()
  let updated = 0
  let unchanged = 0
  let skipped = 0
  let failed = 0

  for (const doc of resources) {
    if (!doc.ssnEncrypted || doc.id === undefined) {
      skipped += 1
      continue
    }
    let last4
    try {
      last4 = last4Digits(decryptSSN(doc.ssnEncrypted, key))
    } catch (err) {
      failed += 1
      console.error(`Could not decrypt ${doc.accountNumber || doc.id}: ${err.message}`)
      continue
    }
    if (last4.length !== 4) {
      failed += 1
      console.error(`No 4-digit SSN on ${doc.accountNumber || doc.id}`)
      continue
    }
    const hmac = hmacLast4(last4, key)
    if (doc.ssnLast4Hmac === hmac) {
      unchanged += 1
      continue
    }
    const pk = doc[pkPath]
    if (pk === undefined) {
      failed += 1
      console.error(`Missing partition key ${pkPath} on ${doc.accountNumber || doc.id}`)
      continue
    }
    if (!dryRun) {
      await container.item(doc.id, pk).replace({ ...doc, ssnLast4Hmac: hmac })
    }
    updated += 1
    console.log(`${dryRun ? 'Would update' : 'Updated'} ${doc.accountNumber || doc.id}`)
  }

  console.log(`${dryRun ? 'Dry run. ' : ''}Updated ${updated}, already current ${unchanged}, skipped ${skipped}, failed ${failed}.`)
  if (failed > 0) process.exit(1)
}

main().catch((err) => {
  console.error(err.message)
  process.exit(1)
})
