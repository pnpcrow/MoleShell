import ko from './locales/ko.json'
import en from './locales/en.json'
import ja from './locales/ja.json'

const messages = { ko, en, ja } satisfies Record<string, typeof ko>
export type Locale = keyof typeof messages
export type Language = Locale | 'auto'
type Key = keyof typeof ko
let locale: Locale = 'en'

export function t(key: Key, argument?: number | string): string {
  const value = messages[locale][key]
  // Profile names may contain literal replacement characters such as "$&".
  return argument === undefined ? value : value.replace('{0}', () => String(argument))
}

// Only update labelled UI nodes. Keep the same inputs, tabs and xterm buffers.
export function setLocale(next: Locale) {
  if (document.documentElement.lang === next) return
  locale = next
  for (const el of document.querySelectorAll<HTMLElement>('[data-text]'))
    el.textContent = t(el.dataset.text as Key)
  for (const el of document.querySelectorAll<HTMLElement>('[data-title]')) {
    const label = t(el.dataset.title as Key)
    el.title = el.dataset.hint ? label + ' (' + el.dataset.hint + ')' : label
    el.setAttribute('aria-label', label)
  }
  for (const el of document.querySelectorAll<HTMLElement>('[data-label]'))
    el.setAttribute('aria-label', t(el.dataset.label as Key))
  for (const el of document.querySelectorAll<HTMLInputElement>('[data-placeholder]'))
    el.placeholder = t(el.dataset.placeholder as Key)
  document.documentElement.lang = locale
}
