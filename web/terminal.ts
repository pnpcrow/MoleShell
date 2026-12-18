import { Terminal } from '@xterm/xterm'
import { FitAddon } from '@xterm/addon-fit'
import { t } from './i18n'

type Send = (type: string, payload?: Record<string, unknown>) => void

/** Each session keeps parsing output even when its pane has no visible viewport. */
export class TerminalPane {
  static localize(): void {
    Terminal.strings.promptLabel = t('prompt')
    Terminal.strings.tooMuchOutput = t('excessOutput')
  }

  updateLabel(): void {
    this.terminal.textarea?.setAttribute('aria-label', t('terminal', this.shell))
  }

  private readonly pane = document.createElement('div')
  private readonly terminal: Terminal
  private readonly fit = new FitAddon()
  private readonly observer = new ResizeObserver(() => this.layout())

  constructor(parent: HTMLElement, private readonly shell: string, private readonly send: Send) {
    this.pane.className = 'terminal-pane'
    this.pane.style.position = 'absolute'
    this.pane.style.inset = '0'
    this.pane.style.overflow = 'hidden'
    this.pane.hidden = true
    parent.append(this.pane)

    const build = Number(parent.dataset.windowsBuild)
    this.terminal = new Terminal({
      cols: 120,
      rows: 30,
      scrollback: 5000,
      windowsPty: Number.isInteger(build) ? { backend: 'conpty', buildNumber: build } : { backend: 'conpty' },
      fontFamily: 'Consolas, "Cascadia Mono", "Malgun Gothic", monospace',
      fontSize: 15,
      lineHeight: 1.18,
      cursorBlink: true,
      cursorStyle: 'bar',
      cursorWidth: 2,
      rightClickSelectsWord: false,
      theme: {
        background: '#11111b', foreground: '#eae8f8', cursor: '#c5a8ff', cursorAccent: '#11111b',
        selectionBackground: '#554378', selectionInactiveBackground: '#39334e',
        black: '#272639', red: '#ff8294', green: '#8ce5b6', yellow: '#f8d997',
        blue: '#91adff', magenta: '#fc76ae', cyan: '#82dce8', white: '#eae8f8',
        brightBlack: '#86859f', brightRed: '#ffacba', brightGreen: '#aff4c6', brightYellow: '#ffe7b4',
        brightBlue: '#b3c7ff', brightMagenta: '#c5a8ff', brightCyan: '#a8f4fa', brightWhite: '#ffffff',
      },
    })
    this.terminal.loadAddon(this.fit)
    // Shell output, including remote output, must never open links or access the clipboard.
    this.terminal.parser.registerOscHandler(8, () => true)
    this.terminal.parser.registerOscHandler(52, () => true)
    this.terminal.onData(data => send('input', { data }))
    this.terminal.onResize(({ cols, rows }) => send('resize', { cols, rows }))
    this.terminal.attachCustomKeyEventHandler(event => this.handleKey(event))

    // Intercept native clipboard events before xterm can bypass host confirmation.
    this.pane.addEventListener('paste', event => {
      event.preventDefault()
      event.stopPropagation()
      this.paste()
    }, true)
    this.pane.addEventListener('copy', event => {
      event.preventDefault()
      event.stopPropagation()
      this.copy()
    }, true)
    this.pane.addEventListener('contextmenu', event => {
      event.preventDefault()
      event.stopPropagation()
      if (this.terminal.hasSelection()) this.copy()
      else this.paste()
    }, true)
    this.observer.observe(this.pane)
  }

  private handleKey(event: KeyboardEvent): boolean {
    if (event.isComposing || event.altKey || event.metaKey) return true
    // Clearing a selection after copying must not turn a held Ctrl+C into SIGINT.
    const copy = event.ctrlKey && (
      (event.code === 'KeyC' && (event.shiftKey || event.repeat || this.terminal.hasSelection())) ||
      event.code === 'Insert'
    )
    const paste = (event.ctrlKey && event.code === 'KeyV') ||
      (event.shiftKey && event.code === 'Insert')
    if (!copy && !paste) return true

    event.preventDefault()
    if (event.type === 'keydown' && !event.repeat) {
      if (copy) this.copy()
      else this.paste()
    }
    return false
  }

  private layout(): void {
    if (this.pane.hidden || !this.pane.clientWidth || !this.pane.clientHeight) return
    // xterm needs a visible element for font measurements on its first open.
    if (!this.terminal.element) {
      this.terminal.open(this.pane)
      this.updateLabel()
    }
    this.fit.fit()
  }

  show(active: boolean): void {
    if (!active) this.terminal.blur()
    this.pane.hidden = !active
    if (active) this.layout()
  }

  write(data: string): void {
    // Acknowledge after parsing, independently of rendering or tab visibility.
    this.terminal.write(data, () => this.send('ack'))
  }

  focus(): void {
    if (!this.pane.hidden) this.terminal.focus()
  }

  clear(): void {
    this.terminal.clear()
    this.focus()
  }

  copy(): void {
    const data = this.terminal.getSelection()
    if (data) {
      this.send('copy', { data })
      this.terminal.clearSelection()
    }
    this.focus()
  }

  paste(): void {
    if (!this.pane.hidden) this.send('paste')
  }

  /** Called only after the host reads and approves the clipboard for this session. */
  pasteText(text: string): void {
    if (!this.pane.hidden && this.terminal.textarea && text) {
      this.terminal.paste(text)
      this.focus()
    }
  }

  dispose(): void {
    this.observer.disconnect()
    this.terminal.dispose()
    this.pane.remove()
  }
}
