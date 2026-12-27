const $ = selector => document.querySelector(selector)
const label = (en, zh) => document.documentElement.lang.startsWith('zh') ? zh : en
const status = $('#status')
const search = $('#search')
const scope = $('#scope')
const alert = $('[role=alert]')
const article = $('article')
const nav = $('nav')
const { omg } = window
let steps = {}
let selected
let filter
const urls = []

function element(tag, text, className) {
  const item = document.createElement(tag)
  if (text) item.textContent = text
  if (className) item.className = className
  return item
}

function button(text, click, className) {
  const item = element('button', text, className)
  item.onclick = click
  return item
}

function note(step) {
  if (step.always) return label('On request', '按需执行')
  if (step.status === 'current') return label('Up to date', '已是最新')
  if (step.status === 'built') return label('Completed', '已完成')
  const reason = step.reason ?? 'Ready to run'
  return label(reason, reason.replace(/^Waiting for /, '等待 ').replace(/^Changed · /, '已修改 · ')
    .replace(/^Missing input · /, '缺少输入 · ').replace(/^Missing output · /, '缺少产物 · ')
    .replace(/^No inputs declared$/, '未声明输入'))
}

function navigation() {
  nav.replaceChildren()
  const query = search.value.trim().toLowerCase()
  for (const [name, step] of Object.entries(steps)) {
    if (filter && !filter.has(name)) continue
    if (![name, step.title, ...step.inputs, ...step.outputs].some(value => value.toLowerCase().includes(query))) continue
    const item = button('', () => select(name))
    item.setAttribute('aria-current', String(name === selected))
    item.append(element('i', '', 'dot ' + (step.always ? 'always' : step.status)),
      element('code', name), element('small', step.title))
    nav.append(item)
  }
  if (!nav.childElementCount) nav.append(element('p', label('No matching actions', '没有匹配的动作')))
}

function resetFilter() {
  filter = undefined
  scope.hidden = true
  search.value = ''
  status.textContent = `${Object.keys(steps).length} ${label('actions', '个动作')}`
  navigation()
}

function fileRow(path) {
  const row = element('div', '', 'row')
  row.append(element('code', path),
    button(label('Impact', '影响范围'), () => request({ affected: path })),
    button(label('Add to chat', '加入对话'), async () => {
      try {
        await omg.attach({ name: path.split(/[\\/]/).pop(), text: path })
        status.textContent = label('Path added to the chat composer', '路径已加入对话输入框')
      } catch (error) { showError(error) }
    }))
  return row
}

async function renderPreview({ path, type }) {
  const figure = element('figure')
  article.append(figure)
  try {
    const { bytes } = await omg.file(path)
    if (!figure.isConnected) return
    const kind = type.split('/')[0]
    if (kind === 'text') {
      figure.append(element('pre', new TextDecoder().decode(bytes)))
    } else {
      const media = element(kind === 'image' ? 'img' : kind)
      const url = URL.createObjectURL(new Blob([bytes], { type }))
      urls.push(url)
      media.src = url
      media.alt = path
      media.controls = true
      figure.append(media)
    }
  } catch (error) {
    figure.append(element('pre', error.message))
  }
  figure.append(fileRow(path))
}

function select(name) {
  selected = name
  navigation()
  nav.querySelector('[aria-current=true]')?.scrollIntoView({ block: 'nearest', inline: 'nearest' })
  for (const url of urls.splice(0)) URL.revokeObjectURL(url)
  article.replaceChildren()
  article.scrollTop = 0
  const step = steps[name]
  if (!step) return

  const bar = element('div', '', 'bar')
  bar.append(element('h1', step.title))
  const force = step.status !== 'planned' && !step.always
  const command = force ? label('Rebuild with dependencies', '连同依赖重建') : label('Run', '执行')
  bar.append(button(command, () => request({ action: name, force }), 'primary'))
  article.append(bar, element('p', `${name}  ·  ${note(step)}`))

  if (step.needs.length) {
    const deps = element('div', '', 'deps')
    for (const dep of step.needs) deps.append(button(dep, () => { resetFilter(); select(dep) }))
    article.append(element('h2', label('Depends on', '前置动作')), deps)
  }

  const shown = new Set()
  if (step.status === 'planned' && step.preview.length) {
    article.append(element('h2', label('Previous output', '上次产物')))
  }
  for (const preview of step.preview) {
    shown.add(preview.path)
    renderPreview(preview)
  }
  for (const [title, paths] of [[label('Outputs', '产物'), step.outputs], [label('Inputs', '输入'), step.inputs]]) {
    const files = paths.filter(file => !shown.has(file))
    if (files.length) article.append(element('h2', title), ...files.map(fileRow))
  }
  omg.state(`Flos · ${name}`, { action: name, ...step })
}

function showError(error) {
  alert.hidden = false
  alert.textContent = error.message
}

async function request(input = {}) {
  const running = Boolean(input.action)
  alert.hidden = true
  $('main').inert = $('#load').disabled = $('#refresh').disabled = true
  status.textContent = running ? input.action : label('Reading workflow…', '读取工作流中…')
  try {
    const entry = running ? 'flos_run' : 'flos_plan'
    const { data } = await omg.call(entry, input, ({ message }) => {
      if (message) status.textContent = message
    })
    if (input.affected) {
      filter = new Set(Object.keys(data))
      search.value = ''
      scope.hidden = false
      scope.textContent = '×  ' + input.affected
      navigation()
      status.textContent = `${filter.size} ${label('affected', '个动作受影响')}`
      return
    }
    steps = running ? { ...steps, ...data } : data
    $('#welcome').hidden = true
    $('main').hidden = $('#refresh').hidden = false
    if (!running) resetFilter()
    const names = Object.keys(steps)
    const ready = names.find(name => steps[name].status === 'current' && steps[name].preview.length)
    select(Object.hasOwn(steps, selected) ? selected : ready ?? names[0])
    status.textContent = running
      ? label('Finished · Refresh to recheck the workflow', '执行完毕，可刷新查看整个工作流')
      : `${names.length} ${label('actions', '个动作')}`
  } catch (error) {
    status.textContent = label('Could not complete the request', '执行失败')
    showError(error)
  } finally {
    $('main').inert = $('#load').disabled = $('#refresh').disabled = false
  }
}

$('#intro').textContent = label('Load the project’s JavaScript configuration to inspect its actions and assets.',
  '加载项目的 JavaScript 配置，查看制作动作和资源依赖。')
$('#load').textContent = label('Load workflow', '加载工作流')
$('#refresh').textContent = label('Refresh', '刷新')
search.placeholder = label('Find an action or file', '查找动作或文件')
search.setAttribute('aria-label', search.placeholder)
search.oninput = navigation
scope.onclick = resetFilter
$('#load').onclick = $('#refresh').onclick = () => request()
omg.subscribe(['job.finished'], ({ data }) => {
  if (!data.entry.startsWith('flos_') && data.files.length && selected) {
    status.textContent = label('Project files changed · Refresh to inspect', '项目文件已变化，可刷新查看')
  }
})
