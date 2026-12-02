// "Find Santa in Saint Louisville" is a standalone Street View holiday game
// (find-santa.html). It is a separate page, so link to it with a plain <a>,
// not a react-router <Link>.
export const FIND_SANTA_URL = '/find-santa'

// Offer the game from Nov 20 through Jan 6.
export function isSantaSeason(date = new Date()) {
  const month = date.getMonth()
  const day = date.getDate()
  return (month === 10 && day >= 20) || month === 11 || (month === 0 && day <= 6)
}
