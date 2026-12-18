import { createIcons, createElement, House, Terminal, Plus, ChevronDown, Layers, Settings, PanelBottomClose,
  SquareTerminal, ArrowUpRight, CirclePlus, RotateCw, X, Eraser, Keyboard, FolderOpen, Pencil, Play, Zap, Languages } from 'lucide'
import { TerminalPane } from './terminal'
import { setLocale, t, type Language, type Locale } from './i18n'
import { version } from '../package.json'

interface Profile {
  id: string; name: string; shell: string; directory: string; command: string; enabled: boolean
  onStartup: boolean; process: string; stopOnExit: boolean; startEvent: string; stopEvent: string
}
interface Session {
  id: string; profileId: string | null; name: string; shell: string; reason: string; pid: number; exitCode: number | null
}
interface State {
  type: 'state'; focus: string | null; saved: boolean; login: boolean; windowsBuild: number
  language: Language; locale: Locale
  sessions: Session[]; profiles: Profile[]
}
type Message = State | {type: 'output' | 'paste'; id: string; data: string} | {type: 'focus'} |
  {type: 'path'; field: string; path: string} | {type: 'error'; message: string}

const bridge = (window as unknown as { chrome: { webview: {
  addEventListener(type: 'message', handler: (event: MessageEvent<Message>) => void): void
  postMessage(data: unknown): void
}}}).chrome.webview
function send(type: string, payload: Record<string, unknown> = {}) { bridge.postMessage({type, ...payload}) }
const $ = <T extends HTMLElement = HTMLElement>(selector: string) => document.querySelector<T>(selector)!
function node<K extends keyof HTMLElementTagNameMap>(tag: K, cls = '', text = '') {
  const el = document.createElement(tag)
  el.className = cls
  el.textContent = text
  return el
}
function button(icon: typeof X, title: string, click: () => void) {
  const el = node('button')
  el.title = title
  el.setAttribute('aria-label', title)
  el.append(createElement(icon))
  el.onclick = click
  return el
}
createIcons({icons: { House, Terminal, Plus, ChevronDown, Layers, Settings, PanelBottomClose,
  SquareTerminal, ArrowUpRight, CirclePlus, RotateCw, X, Eraser, Keyboard, FolderOpen, Languages }})
$('#version').textContent = 'v' + version

const panes = new Map<string, TerminalPane>()
const home = $('#welcome'), drawer = $('#drawer'), tabs = $('#tabs'), chooser = $('#chooser')
const editor = $<HTMLDialogElement>('#editor'), options = $<HTMLDialogElement>('#options')
const form = $<HTMLFormElement>('#form'), login = $<HTMLInputElement>('#login')
const confirmBox = $<HTMLDialogElement>('#confirm')
const language = $<HTMLSelectElement>('#language')
let lastLanguage: Language = 'auto'
let sessions: Session[] = [], profiles: Profile[] = []
let active = '', editing = '', lastLogin = false, toastTimer = 0
const current = () => sessions.find(s => s.id === active)
const findSession = (id: string) => sessions.find(s => s.profileId === id && s.exitCode === null)

function focus() {
  if (!document.querySelector('dialog[open]') && drawer.hidden && chooser.hidden) panes.get(active)?.focus()
}
function select(id: string) {
  active = id
  const session = current()
  home.hidden = !!session
  $('#console').hidden = !session
  $('#home').classList.toggle('active', !session)
  $('#clear').hidden = !session
  for (const [key, pane] of panes) pane.show(key === id)
  for (const tab of tabs.children) {
    const selected = (tab as HTMLElement).dataset.id === id
    tab.classList.toggle('active', selected)
    tab.setAttribute('aria-selected', String(selected))
    if (selected) tab.scrollIntoView({block: 'nearest', inline: 'nearest'})
  }
  $('#stopped').hidden = !session || session.exitCode === null
  $('#stopped span').textContent = session?.exitCode != null ? t('exitCode', session.exitCode) : ''
  const count = sessions.filter(s => s.exitCode === null).length
  $('#status').textContent = count === 0 ? t('inTray') : count === 1 ? t('runningOne') : t('running', count)
  $('#detail').textContent = session ? [session.shell, session.reason, 'PID ' + session.pid].join('   /   ') : 'Windows · x64'
  focus()
}
function update(state: State) {
  if (document.documentElement.lang !== state.locale) {
    setLocale(state.locale)
    TerminalPane.localize()
    for (const pane of panes.values()) pane.updateLabel()
    $('#toast').hidden = true
  }
  language.value = lastLanguage = state.language
  const oldIndex = sessions.findIndex(s => s.id === active)
  const wasEmpty = sessions.length === 0
  sessions = state.sessions
  profiles = state.profiles
  login.checked = lastLogin = state.login
  if (state.saved && editor.open) editor.close()
  for (const [id, pane] of panes) {
    if (!sessions.some(s => s.id === id)) { pane.dispose(); panes.delete(id) }
  }
  const screens = $('#screens')
  screens.dataset.windowsBuild = String(state.windowsBuild)
  tabs.replaceChildren()
  for (const s of sessions) {
    if (!panes.has(s.id)) panes.set(s.id, new TerminalPane(screens, s.shell, (type, data) => send(type, {...data, id:s.id})))
    const tab = node('div', 'tab' + (s.exitCode === null ? '' : ' ended'))
    tab.setAttribute('role', 'tab')
    tab.dataset.id = s.id
    tab.title = s.name + ' · ' + s.shell + ' · PID ' + s.pid
    const label = node('button', 'label')
    label.append(node('span', 'lamp'), node('span', 'ellipsis', s.name))
    label.onclick = () => select(s.id)
    tab.append(label, button(X, t('closeTab'), () => closeTab(s)))
    tabs.append(tab)
  }
  renderProfiles()
  const replacement = sessions[Math.min(Math.max(oldIndex, 0), sessions.length - 1)]
  const next = !current() && (wasEmpty || oldIndex >= 0) ? replacement?.id ?? '' : active
  select(state.focus ?? next)
}
function ask(title: string, detail: string, action: string, callback: () => void) {
  $('#confirm h2').textContent = title
  $('#confirm p').textContent = detail
  $('#yes').textContent = action
  $('#yes').onclick = () => { confirmBox.close(); callback() }
  confirmBox.showModal()
}
function closeTab(s: Session) {
  const close = () => send('close', {id:s.id})
  if (s.exitCode !== null) close()
  else ask(t('closeQuestion'), t('closeDetail', s.name), t('end'), close)
}
function run(id: string) { drawer.hidden = true; send('run', {id}) }
function renderProfiles() {
  const list = $('#list'), favorites = $('#favorites')
  list.replaceChildren()
  favorites.replaceChildren()
  $('#total').textContent = String(profiles.length)
  if (!profiles.length) list.append(node('p', 'empty', t('empty')))
  for (const [i,p] of profiles.entries()) {
    const live = findSession(p.id)
    const automation = [p.onStartup && t('appStart'), p.process.split(/[\\/]/).pop(), p.startEvent, p.stopEvent].filter(Boolean).join(' · ')
    const row = node('div', 'profile-row')
    const label = node('button', 'profile-run')
    const info = node('span')
    info.append(node('b', 'ellipsis', p.name), node('small', 'ellipsis', !p.enabled ? t('disabled') : automation || t('manual')))
    label.append(live ? node('span', 'lamp') : createElement(Play), info)
    label.title = t(live ? 'goToTab' : 'run', p.name)
    label.onclick = () => run(p.id)
    row.append(label, button(Pencil, t('editProfile'), () => edit(p)))
    list.append(row)
    if (i < 3) {
      const item = node('button', 'favorite')
      item.title = label.title
      item.append(createElement(Zap), node('span', 'ellipsis', p.name), createElement(ArrowUpRight))
      item.onclick = label.onclick
      favorites.append(item)
    }
  }
}
const field = (name: string) => form.elements.namedItem(name) as HTMLInputElement
function updateRules() {
  $<HTMLFieldSetElement>('#rules').disabled = !field('enabled').checked
  field('stopOnExit').disabled = !field('process').value.trim()
  const event = field('startEvent').value.trim() || field('stopEvent').value.trim() || 'work.start'
  $('#example').textContent = 'MoleShell.exe --event ' + event + '\nmoleshell://event/' + event
}
function edit(profile?: Profile) {
  drawer.hidden = true
  form.reset()
  editing = profile?.id ?? ''
  $('#editor h2').textContent = t(profile ? 'editProfile' : 'newProfile')
  $('#editor .error').textContent = ''
  $('#delete').hidden = !profile
  const initial = profile ?? {enabled:true, stopOnExit:true}
  for (const [key,value] of Object.entries(initial)) {
    if (key === 'id') continue
    if (typeof value === 'boolean') field(key).checked = value
    else field(key).value = value
  }
  updateRules()
  editor.showModal()
  $('#editor .scroll').scrollTop = 0
  field('name').focus()
}
form.oninput = updateRules
form.onsubmit = e => {
  e.preventDefault()
  const profile: Record<string, unknown> = {id:editing}
  for (const input of Array.from(form.elements) as HTMLInputElement[]) {
    if (input.name) profile[input.name] = input.type === 'checkbox' ? input.checked : input.value
  }
  send('save', {profile})
}
$('#delete').onclick = () => ask(t('deleteQuestion'), t('deleteDetail'), t('delete'), () => send('delete',{id:editing}))
$('#add').onclick = $('#create').onclick = () => edit()
$('#profiles').onclick = () => { drawer.hidden = !drawer.hidden; focus() }
$('#new').onclick = () => send('new', {shell:'auto'})
$('#home').onclick = () => select('')
$('#choose').onclick = () => {
  chooser.hidden = !chooser.hidden
  chooser.style.left = Math.max(8, Math.min(window.innerWidth - 240, $('#new').getBoundingClientRect().left)) + 'px'
}
$('#restart').onclick = () => send('restart', {id:active})
$('#settings').onclick = $('#keys').onclick = () => { $('#options .error').textContent = ''; options.showModal() }
$('#hide').onclick = () => send('hide')
$('#clear').onclick = () => panes.get(active)?.clear()
login.onchange = () => send('login', {enabled:login.checked})
language.onchange = () => {
  $('#options .error').textContent = ''
  send('language', {language:language.value})
}
tabs.addEventListener('wheel', e => { tabs.scrollLeft += e.deltaY })
for (const el of document.querySelectorAll<HTMLElement>('[data-shell]')) {
  el.onclick = () => { chooser.hidden = true; send('new', {shell:el.dataset.shell}) }
}
for (const el of document.querySelectorAll<HTMLElement>('[data-close]')) {
  el.onclick = () => {
    const box = document.getElementById(el.dataset.close!)!
    if (box instanceof HTMLDialogElement) box.close()
    else { box.hidden = true; focus() }
  }
}
for (const el of document.querySelectorAll<HTMLElement>('[data-browse]')) {
  el.onclick = () => send('browse', {field:el.dataset.browse})
}
for (const el of [editor, confirmBox, options]) el.onclose = focus
document.addEventListener('pointerdown', e => {
  const target = e.target as Element
  if (!target.closest('#chooser, #choose')) chooser.hidden = true
  if (!target.closest('#drawer, #profiles')) drawer.hidden = true
})
document.addEventListener('keydown', e => {
  if (document.querySelector('dialog[open]') || e.isComposing) return
  if (e.key === 'Escape' && (!drawer.hidden || !chooser.hidden)) {
    drawer.hidden = chooser.hidden = true
    focus()
  } else if (!e.ctrlKey || e.altKey) return
  else if (e.code === 'KeyT' && e.shiftKey) $('#new').click()
  else if (e.code === 'KeyW' && e.shiftKey && current()) closeTab(current()!)
  else if (e.code === 'Tab' && sessions.length) {
    const index = sessions.findIndex(s => s.id === active)
    select(sessions[(index + sessions.length + (e.shiftKey ? -1 : 1)) % sessions.length].id)
  } else if (e.code === 'Comma') $('#settings').click()
  else return
  e.stopPropagation()
  e.preventDefault()
},true)

bridge.addEventListener('message', ({data:msg}) => {
  switch (msg.type) {
    case 'state': update(msg); break
    case 'output': panes.get(msg.id)?.write(msg.data); break
    case 'paste': panes.get(msg.id)?.pasteText(msg.data); break
    case 'focus': focus(); break
    case 'path': field(msg.field).value = msg.path; updateRules(); break
    case 'error':
      login.checked = lastLogin
      language.value = lastLanguage
      if (editor.open || options.open) {
        const error = $('dialog[open] .error')
        error.textContent = msg.message
        error.scrollIntoView({block:'nearest'})
      } else {
        const toast = $('#toast')
        toast.textContent = msg.message
        toast.hidden = false
        clearTimeout(toastTimer)
        toastTimer = window.setTimeout(() => { toast.hidden = true },6500)
      }
  }
})
send('ready')
