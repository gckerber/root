import test from 'node:test'
import assert from 'node:assert/strict'
import { THEME, seasonForDate } from './seasons.js'

const day = (y, m, d) => new Date(y, m - 1, d)

test('christmas runs December 1 through December 26', () => {
  assert.equal(seasonForDate(day(2026, 11, 30)), 'thanksgiving')
  assert.equal(seasonForDate(day(2026, 12, 1)), 'christmas')
  assert.equal(seasonForDate(day(2026, 12, 26)), 'christmas')
  assert.equal(seasonForDate(day(2026, 12, 27)), 'winter')
  assert.equal(seasonForDate(day(2027, 1, 1)), 'winter')
})

test('extending the christmas end date keeps it through New Year’s Day', () => {
  const christmas = THEME.seasons.find((s) => s.id === 'christmas')
  const previous = christmas.end
  christmas.end = '01-01'
  try {
    assert.equal(seasonForDate(day(2026, 12, 31)), 'christmas')
    assert.equal(seasonForDate(day(2027, 1, 1)), 'christmas')
    assert.equal(seasonForDate(day(2027, 1, 2)), 'winter')
  } finally {
    christmas.end = previous
  }
})

test('the master switch turns every season off', () => {
  const previous = THEME.enabled
  THEME.enabled = false
  try {
    assert.equal(seasonForDate(day(2026, 12, 10)), 'off')
    assert.equal(seasonForDate(day(2026, 7, 4)), 'off')
  } finally {
    THEME.enabled = previous
  }
})

test('the rest of the year still maps to a season', () => {
  assert.equal(seasonForDate(day(2026, 10, 31)), 'halloween')
  assert.equal(seasonForDate(day(2026, 3, 1)), 'spring')
  assert.equal(seasonForDate(day(2026, 5, 25)), 'summer')
  assert.equal(seasonForDate(day(2026, 9, 21)), 'summer')
  assert.equal(seasonForDate(day(2026, 9, 22)), 'autumn')
})
