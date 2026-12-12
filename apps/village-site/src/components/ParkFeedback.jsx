// Home-page notice for the Licking County Health Department park survey.
import { ArrowRight, FileText, Mail, Phone } from 'lucide-react'

const SURVEY_URL = 'https://forms.cloud.microsoft/r/W2s18w9NJq'
const FLYER_URL = '/documents/st-louisville-municipal-park-feedback.pdf'
const FLYER_PREVIEW = '/documents/st-louisville-municipal-park-feedback.webp'
const EMAIL = 'jmoore@lickingcohealth.org'
const PHONE = '740-349-6497'

const LABEL = {
  fontSize: '10px',
  fontWeight: 700,
  letterSpacing: '.12em',
  textTransform: 'uppercase',
}

const button = {
  display: 'inline-flex',
  alignItems: 'center',
  gap: 8,
  fontWeight: 800,
  padding: '.8rem 1.35rem',
  fontSize: '.8125rem',
  letterSpacing: '.06em',
  textTransform: 'uppercase',
  borderRadius: 10,
}

export default function ParkFeedback() {
  return (
    <section
      id="park-feedback"
      aria-labelledby="park-feedback-heading"
      style={{
        padding: 'clamp(1.5rem, 4vw, 2.75rem) var(--px)',
        background: '#fff',
        scrollMarginTop: 96,
        borderBottom: '1px solid #f1f5f9',
      }}
    >
      <div
        className="flex mob-stack"
        style={{
          alignItems: 'center',
          gap: 'clamp(1.25rem, 3vw, 2.75rem)',
          background: 'var(--c-surface)',
          border: '1px solid #e2e8f0',
          borderRadius: 18,
          padding: 'clamp(1rem, 2.5vw, 1.5rem)',
          boxShadow: '0 10px 28px rgba(15,23,42,.08)',
        }}
      >
        <a
          href={FLYER_URL}
          target="_blank"
          rel="noopener noreferrer"
          className="mob-photo"
          style={{
            flex: '0 0 auto',
            width: 'min(100%, 300px)',
            margin: '0 auto',
            display: 'block',
            lineHeight: 0,
            borderRadius: 10,
            overflow: 'hidden',
            boxShadow: '0 8px 20px rgba(15,23,42,.16)',
            border: '1px solid rgba(15,23,42,.08)',
            background: '#fff',
          }}
        >
          <img
            src={FLYER_PREVIEW}
            alt="Flyer: Help shape the future of St. Louisville Municipal Park, from the Licking County Health Department."
            width={1224}
            height={1584}
            style={{ width: '100%', height: 'auto', display: 'block' }}
          />
          <span className="sr-only">View or download the PDF flyer (opens in a new tab)</span>
        </a>

        <div style={{ flex: '1 1 340px', minWidth: 0, width: 'min(100%, 680px)' }}>
          <p style={{ ...LABEL, color: 'var(--c-brand)', margin: '0 0 .5rem' }}>
            Creating Healthy Communities
          </p>
          <h2
            id="park-feedback-heading"
            style={{
              fontSize: 'clamp(1.55rem, 3.4vw, 2.15rem)',
              fontWeight: 900,
              letterSpacing: '-.02em',
              lineHeight: 1.15,
              color: '#0f172a',
              margin: 0,
            }}
          >
            Help shape the future of St. Louisville Municipal Park
          </h2>
          <p style={{ margin: '.85rem 0 0', color: '#475569', lineHeight: 1.65, maxWidth: 640, fontSize: '.975rem' }}>
            The Licking County Health Department is gathering community feedback on potential improvements
            to St. Louisville Municipal Park through its Creating Healthy Communities grant. Share your ideas
            for features and enhancements that would make the park more enjoyable for everyone.
          </p>

          <div style={{ display: 'flex', flexWrap: 'wrap', gap: '.75rem', marginTop: '1.25rem' }}>
            <a
              href={SURVEY_URL}
              target="_blank"
              rel="noopener noreferrer"
              style={{ ...button, background: 'var(--c-brand)', color: '#fff' }}
            >
              Take the survey
              <ArrowRight size={16} aria-hidden="true" />
              <span className="sr-only">(opens in a new tab)</span>
            </a>
            <a
              href={FLYER_URL}
              target="_blank"
              rel="noopener noreferrer"
              style={{ ...button, background: '#fff', color: 'var(--c-primary)', border: '2px solid var(--c-primary)' }}
            >
              <FileText size={16} aria-hidden="true" />
              View the flyer
              <span className="sr-only">(PDF, opens in a new tab)</span>
            </a>
          </div>

          <div style={{ marginTop: '1.15rem', paddingTop: '1rem', borderTop: '1px solid #e2e8f0' }}>
            <p style={{ ...LABEL, color: '#94a3b8', margin: '0 0 .45rem' }}>Prefer to email or call?</p>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: '.4rem 1.25rem', fontSize: '.95rem', fontWeight: 600 }}>
              <a href={`mailto:${EMAIL}`} style={{ display: 'inline-flex', alignItems: 'center', gap: 6, color: 'var(--c-primary)' }}>
                <Mail size={15} aria-hidden="true" />
                {EMAIL}
              </a>
              <a href="tel:+17403496497" style={{ display: 'inline-flex', alignItems: 'center', gap: 6, color: 'var(--c-primary)' }}>
                <Phone size={15} aria-hidden="true" />
                {PHONE}
              </a>
            </div>
          </div>
        </div>
      </div>
    </section>
  )
}
