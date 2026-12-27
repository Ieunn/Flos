export const $ = selector => document.querySelector(selector)
export const t = (en, zh) => document.documentElement.lang.startsWith('zh') ? zh : en

export function h(tag, ...children) {
  const [type, ...classes] = tag.split('.')
  const node = document.createElement(type)
  node.className = classes.join(' ')
  const attrs = children[0]
  if (attrs && typeof attrs === 'object' && !(attrs instanceof Node) && !Array.isArray(attrs)) {
    Object.assign(node, children.shift())
  }
  node.append(...children.flat(Infinity).filter(value => value != null && value !== false))
  return node
}

const strokes = {
  home: 'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',
  list: 'M4 6h10m4 0h2M4 12h2m4 0h10M4 18h10m4 0h2M14 4v4M10 10v4M14 16v4',
  flow: 'M3 3h7v6H3zM14 15h7v6h-7zM6.5 9v6q0 3 3 3H14M14 6h4M16 4v4',
  stack: 'm12 3 10 5-10 5L2 8zM2 12l10 5 10-5M2 16l10 5 10-5',
  box: 'm12 2 9 5v10l-9 5-9-5V7zM3 7l9 5 9-5M12 12v10M7.5 4.5l9 5',
  spark: 'M10 4q1 9 8 9-7 1-8 9-1-8-8-9 7-1 8-9ZM18 2v6m-3-3h6',
  game: 'M9 6h6q4-2 5 3l2 8q0 5-5 0l-2-2H9l-2 2q-5 5-5 0l2-8q1-5 5-3ZM6 11h4M8 9v4m8-1h.1M18 10h.1',
  film: 'M3 4h18v16H3zM7 4v16M17 4v16M3 9h4M17 9h4M3 15h4M17 15h4',
  play: 'M6 4v16l13-8z', run: 'M13 2 4 14h7l-1 8 10-13h-8z',
  check: 'm5 12 4 4L19 6', add: 'M4 12h16M12 4v16', close: 'm5 5 14 14M5 19 19 5',
  up: 'M12 16V3m-5 5 5-5 5 5M4 15v5h16v-5', next: 'm9 6 6 6-6 6',
  arrow: 'M4 12h16m-6-6 6 6-6 6', external: 'M13 4h7v7M20 4 9 15M9 5H4v15h15v-5',
  copy: 'M9 9h12v12H9zM5 15H3V3h12v2', save: 'M5 3h11l5 5v13H3V3h2ZM8 3v6h8V3M8 21v-7h8v7',
  refresh: 'M20 10a8 8 0 0 0-15-2L3 11m0-6v6h6M4 14a8 8 0 0 0 15 2l2-3m0 6v-6h-6',
  code: 'm7 6-5 6 5 6m10-12 5 6-5 6M14 3l-4 18', file: 'M5 3h10l4 4v14H5zM14 3v5h5M9 12h6m-6 4h6',
  image: 'M3 4h18v16H3zM4 17l6-6 5 5 3-3 3 3M16 8h.2',
  search: 'M16 16l5 5M3 10a7 7 0 1 0 14 0 7 7 0 1 0-14 0',
  download: 'M12 3v13m-5-5 5 5 5-5M4 16v5h16v-5', pin: 'm9 3 12 12-3 1-3-1-5 4-1-5-5-1 5-5-1-3zM3 21l6-7',
  expand: 'M4 9V4h5m6 0h5v5m0 6v5h-5m-6 0H4v-5',
}

export function icon(name) {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg')
  svg.setAttribute('viewBox', '0 0 24 24')
  svg.setAttribute('aria-hidden', 'true')
  const path = document.createElementNS(svg.namespaceURI, 'path')
  path.setAttribute('d', strokes[name] ?? strokes.file)
  svg.append(path)
  return svg
}

export const button = (text, symbol, onclick, style = '') =>
  h('button.' + style, { type: 'button', onclick }, symbol && icon(symbol), text)
export function tool(label, symbol, onclick) {
  const result = button('', symbol, onclick, 'icon')
  result.title = result.ariaLabel = label
  return result
}
export const link = (title, href, symbol = 'external') => h('a.btn', { href, target: '_blank', rel: 'noopener noreferrer' }, title, icon(symbol))
export const field = (name, control) => h('label.field', h('span', name), control)
export const input = (value = '', placeholder = '') => h('input', { value, placeholder })
export function select(items, current) {
  const el = h('select', items.map(([value, label]) => h('option', { value }, label)))
  if (current != null) el.value = current
  return el
}

export async function api(path, data = {}) {
  const result = await fetch('/' + path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(data) })
  if (!result.ok) throw Error(await result.text())
  return result.json()
}

let timer
export function notice(message, error = false) {
  const bar = $('[role=status]')
  bar.hidden = false
  bar.className = error ? 'error' : ''
  bar.textContent = message
  clearTimeout(timer)
  timer = setTimeout(() => { bar.hidden = true }, error ? 8500 : 3000)
}
export async function copy(text) {
  await navigator.clipboard.writeText(text)
  notice(t('Copied', '已复制'))
}
export function dialog(title, body, style = '') {
  const box = $('dialog')
  box.className = style
  box.replaceChildren(h('div.modal-head', h('h2', title), tool(t('Close', '关闭'), 'close', () => box.close())), body)
  box.onclose = () => box.replaceChildren()
  if (!box.open) box.showModal()
  return box
}

export const url = file => '/media?file=' + encodeURIComponent(file.path) + '&v=' + file.time
export function media(file) {
  const src = url(file)
  if (file.type.startsWith('text/')) {
    const content = h('pre', '…')
    fetch(src).then(result => result.text()).then(text => { content.textContent = text })
    return content
  }
  if (file.type.startsWith('image/')) return h('img', { src, alt: file.path })
  return h(file.type.startsWith('video/') ? 'video' : 'audio', { src, controls: true, preload: 'metadata' })
}
