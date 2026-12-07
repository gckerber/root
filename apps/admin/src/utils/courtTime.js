// Mayor's Court rows are stored as a zoneless clock, one hour later than the
// time on the public page. Every live session is "…T19:00". Formatting that
// string in Eastern time prints 7:00 PM in both winter (EST) and summer (EDT),
// because the value has no zone to convert. The public page shows 6:00 PM.
//
// Display subtracts that hour. Saving adds it back, so an unchanged edit writes
// the same stored timestamp and the public page does not move.

export const STORED_CLOCK_AHEAD_HOURS = 1

function pad(n) {
  return String(n).padStart(2, '0')
}

// Shift the clock digits only. UTC math keeps the shift at exactly one hour
// on DST boundaries instead of borrowing the browser's offset.
export function shiftCourtClock(value, deltaHours) {
  const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})(.*)$/.exec(value || '')
  if (!match) return value || ''
  const utc = new Date(Date.UTC(+match[1], +match[2] - 1, +match[3], +match[4], +match[5]))
  utc.setUTCHours(utc.getUTCHours() + deltaHours)
  const clock = `${utc.getUTCFullYear()}-${pad(utc.getUTCMonth() + 1)}-${pad(utc.getUTCDate())}T${pad(utc.getUTCHours())}:${pad(utc.getUTCMinutes())}`
  const suffix = match[6] && /^[:.]/.test(match[6]) && !/[zZ+-]/.test(match[6]) ? match[6] : ''
  return clock + suffix
}

export function storedToWallClock(stored) {
  if (!stored) return ''
  return shiftCourtClock(stored, -STORED_CLOCK_AHEAD_HOURS)
}

export function wallClockToStored(wall) {
  if (!wall) return ''
  return shiftCourtClock(wall, STORED_CLOCK_AHEAD_HOURS)
}

export function formatCourtTime(stored) {
  const wall = storedToWallClock(stored)
  const match = /T(\d{2}):(\d{2})/.exec(wall)
  if (!match) return '6:00 PM'
  const hour24 = Number(match[1])
  const ampm = hour24 >= 12 ? 'PM' : 'AM'
  const hour = hour24 % 12 || 12
  return `${hour}:${match[2]} ${ampm}`
}
