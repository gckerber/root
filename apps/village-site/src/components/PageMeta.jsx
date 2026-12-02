// Per-route title, description, and Open Graph tags for the public village site.
import { useEffect } from 'react'
import { useLocation } from 'react-router-dom'

const SITE = 'Village of Saint Louisville, Ohio'

const PAGES = {
  '/': {
    title: SITE,
    description: 'Official website of the Village of Saint Louisville, Ohio. Council minutes, ordinances, village notices, and local contacts.',
  },
  '/minutes': {
    title: `Council Minutes | ${SITE}`,
    description: 'Read minutes from Village of Saint Louisville council meetings.',
  },
  '/officials': {
    title: `Village Officials | ${SITE}`,
    description: 'Meet the mayor and village council of Saint Louisville, Ohio.',
  },
  '/police': {
    title: `Police Department | ${SITE}`,
    description: 'Saint Louisville Police Department contacts, mayor’s court dates, and local safety information.',
  },
  '/ordinances': {
    title: `Ordinances | ${SITE}`,
    description: 'Browse ordinances for the Village of Saint Louisville, Ohio.',
  },
  '/fun-stuff': {
    title: `Fun Stuff and History | ${SITE}`,
    description: 'Photos, stories, and a short history of the Village of Saint Louisville, Ohio.',
  },
  '/survey': {
    title: `Community Survey | ${SITE}`,
    description: 'Share what matters most in Saint Louisville. The village community survey is optional and anonymous.',
  },
}

const ALIASES = {
  '/history': '/fun-stuff',
  '/about': '/officials',
  '/community': '/',
  '/bulletin': '/',
  '/calendar': '/',
}

function upsert(selector, attr, key, content) {
  let el = document.head.querySelector(selector)
  if (!el) {
    el = document.createElement('meta')
    el.setAttribute(attr, key)
    document.head.appendChild(el)
  }
  el.setAttribute('content', content)
}

export default function PageMeta() {
  const { pathname } = useLocation()

  useEffect(() => {
    const path = ALIASES[pathname] || pathname
    const page = PAGES[path] || PAGES['/']
    const origin = window.location.origin || 'https://saintlouisvilleohio.gov'
    document.title = page.title
    upsert('meta[name="description"]', 'name', 'description', page.description)
    upsert('meta[property="og:title"]', 'property', 'og:title', page.title)
    upsert('meta[property="og:description"]', 'property', 'og:description', page.description)
    upsert('meta[property="og:url"]', 'property', 'og:url', origin + pathname)
    upsert('meta[property="og:image"]', 'property', 'og:image', `${origin}/hero.jpg`)
    upsert('meta[property="og:type"]', 'property', 'og:type', 'website')
    upsert('meta[property="og:site_name"]', 'property', 'og:site_name', SITE)
  }, [pathname])

  return null
}
