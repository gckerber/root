import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { formatCourtTime, storedToWallClock, wallClockToStored } from './courtTime.js'

const here = dirname(fileURLToPath(import.meta.url))

test('stored T19:00 sessions display as 6:00 PM', () => {
  for (const stored of [
    '2026-05-20T19:00',
    '2026-07-15T19:00',
    '2026-11-04T19:00',
    '2026-12-30T19:00',
    '2027-01-27T19:00',
  ]) {
    assert.equal(formatCourtTime(stored), '6:00 PM')
    assert.equal(storedToWallClock(stored).slice(0, 16), stored.slice(0, 10) + 'T18:00')
  }
})

test('saving the displayed time writes the original timestamp', () => {
  const stored = '2026-12-30T19:00'
  const shownToTheEditor = storedToWallClock(stored)
  assert.equal(shownToTheEditor, '2026-12-30T18:00')
  assert.equal(wallClockToStored(shownToTheEditor), stored)
})

test('a real time change stays one hour ahead in storage and still displays what was entered', () => {
  assert.equal(wallClockToStored('2026-12-30T20:00'), '2026-12-30T21:00')
  assert.equal(formatCourtTime('2026-12-30T21:00'), '8:00 PM')
})

test('the one-hour shift wraps midnight without using the browser zone', () => {
  assert.equal(storedToWallClock('2026-01-01T00:30'), '2025-12-31T23:30')
  assert.equal(wallClockToStored('2025-12-31T23:30'), '2026-01-01T00:30')
})

test('the public site and the PD site use this same clock', () => {
  const canonical = readFileSync(join(here, 'courtTime.js'), 'utf8')
  const village = readFileSync(join(here, '../../../village-site/src/utils/courtTime.js'), 'utf8')
  const pd = readFileSync(join(here, '../../../pd-site/src/utils/courtTime.js'), 'utf8')
  assert.equal(village, canonical)
  assert.equal(pd, canonical)
})
