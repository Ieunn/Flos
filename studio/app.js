import { $, t, h, icon, button, tool, api, notice, copy, dialog, media, url, link } from './ui.js'
import { editor, setup, bind } from './panels.js'
import { frameworks } from './frameworks.js'

let project, active, selected, gallery, scope, dirty, running
const config = () => project.config
const keys = () => Object.keys(project.steps)
const label = name => config().titles?.[name] || project.steps[name]?.title || name
const visuals = () => keys().filter(key => project.steps[key].preview.some(file => file.time && !file.type.startsWith('text/')))
const featured = () => {
  const available = visuals()
  const picked = (config().featured ?? []).filter(key => available.includes(key))
  return picked.length ? picked : available
}
const shortcuts = () => (config().shortcuts ?? keys().slice(0, 4)).filter(key => project.steps[key])
const stack = () => [config().engine, config().language].filter(Boolean).join('  /  ')
const nav = () => [
  ['home', 'home', t('Overview', '项目总览')],
  ['actions', 'flow', t('Workflow', '制作流程')],
  ['frameworks', 'stack', t('Frameworks', '工程选型')],
  ...(config().panels ?? []).map(({ icon, name }, i) => ['panel-' + i, icon || 'list', name]),
  ['setup', 'list', t('Project settings', '项目设置')],
]
const context = () => ({ ...project, label, run, refresh, go, showAction, change: value => { dirty = value } })

function leave() {
  return !dirty || confirm(t('Discard your unsaved edits?', '放弃尚未保存的修改？'))
}
function go(route, filter) {
  if (!leave()) return
  $('aside').classList.remove('expanded')
  dirty = false
  scope = filter
  if (location.hash === '#' + route) render()
  else location.hash = route
}
function showAction(name, filter) {
  selected = name
  go('actions', filter)
}
function navigation() {
  const routes = nav()
  const current = routes.find(([id]) => id === active) ?? routes[0]
  active = current[0]
  const item = ([id, symbol, name]) => {
    const row = button(name, symbol, () => go(id), active === id ? 'nav.on' : 'nav')
    if (id === 'actions') row.append(h('small', keys().length))
    return row
  }
  const c = config()
  $('aside').replaceChildren(
    h('div.brand', h('img', { src: '/flos.svg', alt: '' }), 'Flos', h('small', 'Studio'),
      button(current[2], 'list', () => $('aside').classList.toggle('expanded'), 'menu')),
    h('nav', h('div.caption', t('Workspace', '工作空间')), routes.slice(0, 3).map(item),
      h('div.caption', t('Production settings', '制作设置')), routes.slice(3, -1).map(item),
      button(t('Connect settings', '接入配置'), 'add', () => leave() && bind(context()), 'nav.add.run')),
    h('div.bottom', item(routes.at(-1)), h('div.version', h('i.dot'), 'Flos Studio  v' + project.version)),
  )
  const play = c.play && project.steps[c.play]
  $('header').replaceChildren(
    h('div.trail', button(c.title, '', () => go('home'), 'plain'), icon('next'), h('strong', current[2])),
    h('div.tools',
      tool(t('Refresh project', '重新读取工程'), 'refresh', () => leave() && refresh()),
      button(t('Copy for agent', '复制给 Agent'), 'copy', handoff, 'handoff'),
      play && button(t('Play', '网页试玩'), 'play', playGame, 'primary.run')))
}

function handoff() {
  const c = config()
  const panel = active.startsWith('panel-') ? c.panels[+active.slice(6)] : null
  const names = active === 'actions' ? [selected] : panel?.actions ?? shortcuts()
  const lines = names.filter(name => project.steps[name]).map(name => {
    const { inputs, outputs, needs, status } = project.steps[name]
    return [name + ' · ' + label(name), status, needs.join(' + '), inputs.join(', '), outputs.join(', ')].filter(Boolean).join(' → ')
  })
  copy([c.title + ' · ' + stack(), project.path, panel?.file, ...(c.frameworks ?? []).map(f => f.repo + '@' + f.commit),
    'Plan: ' + (c.driver ?? ['npx', 'flos']).join(' ') + ' --plan', ...lines].filter(Boolean).join('\n'))
}

function overview() {
  const c = config(), names = featured()
  if (!names.includes(gallery)) gallery = names[0]
  const frame = h('div.gallery')
  function display(key) {
    gallery = key
    const file = project.steps[key].preview.find(f => f.time && !f.type.startsWith('text/'))
    const tabs = names.map(name => button(label(name), '', () => display(name), key === name ? 'tab.on' : 'tab'))
    const full = tool(t('Full size', '放大查看'), 'expand', () => dialog(label(key), media(file), 'viewer'))
    frame.replaceChildren(h('div.canvas', media(file), full), h('div.tabs', ...tabs,
      tool(t('View action', '查看动作'), 'arrow', () => showAction(key))))
  }
  if (gallery) display(gallery)
  else frame.append(h('div.empty', icon('image'), h('h2', t('Project previews', '项目预览')),
    button(t('Open workflow', '打开制作流程'), 'flow', () => go('actions'))))

  const quick = h('div.card.quick', h('div.row', h('h2', t('Quick actions', '常用动作')),
    tool(t('Edit shortcuts', '编辑常用动作'), 'list', () => go('setup'))))
  for (const name of shortcuts()) {
    const row = h('div.quick-row', h('button.text', { onclick: () => showAction(name) },
      h('strong', label(name)), h('code', name)))
    const play = tool(t('Run ', '执行 ') + name, 'play', () => run([name]))
    play.classList.add('run')
    row.append(play)
    quick.append(row)
  }
  const tech = h('button.card.tech', { onclick: () => go('frameworks') },
    h('div.row', h('h2', icon('stack'), t('Engineering', '工程选型')), icon('arrow')),
    h('strong', stack() || t('Choose your stack', '选择工程技术栈')),
    h('small', (c.frameworks ?? []).map(f => f.repo.split('/')[1]).join(' · ') || t('Browse open-source frameworks', '浏览开源框架')))
  const panels = (c.panels ?? []).map((item, index) => h('button.binding', { onclick: () => go('panel-' + index) },
    h('span.glyph', icon(item.icon || 'list')), h('div.text', h('strong', item.name), h('code', item.file)), icon('next')))
  return h('div', h('div.heading', h('h1', c.title), h('span.meta', stack())),
    h('div.overview', frame, h('div.side', quick, tech)),
    h('div.row.subhead', h('h2', t('Production settings', '制作设置')),
      button(t('Connect settings', '接入配置'), 'add', () => bind(context()), 'plain')),
    h('div.binding-grid', ...panels, !panels.length && button(t('Select a JSON input', '选择工程中的 JSON 输入'), 'add', () => bind(context()))))
}

function status(step) {
  if (step.status === 'current') return [t('Current', '已是最新'), 'current']
  if (step.always) return [t('On demand', '按需执行'), 'manual']
  return [t('Pending', '待构建'), 'planned']
}
function workflow() {
  const list = h('div.targets'), info = h('div.detail')
  const names = scope ? keys().filter(key => scope.keys.includes(key)) : keys()
  if (!names.includes(selected)) selected = names[0]
  function choose(name) {
    selected = name
    list.replaceChildren(...names.map(key => {
      const [text, state] = status(project.steps[key])
      return h('button.target' + (key === name ? '.on' : ''), { onclick: () => choose(key) },
        h('i.dot.' + state, { title: text }), h('div.text', h('strong', label(key)), h('code', key)))
    }))
    if (!name) return info.replaceChildren(t('No matching actions', '没有关联动作'))
    const step = project.steps[name], [text, state] = status(step)
    const edges = (title, deps) => deps.length ? h('div.edges', h('small', title),
      deps.map(dep => button(dep, '', () => showAction(dep), 'tag'))) : null
    const paths = (title, files) => files.length ? h('div.paths', h('h3', title),
      files.map(file => h('div.row', h('code', file),
        tool(t('Copy path', '复制路径'), 'copy', () => copy(file)),
        tool(t('Affected actions', '查看影响'), 'flow', async () => {
          const affected = await api('affected', { file })
          showAction(affected[0], { file, keys: affected })
        })))) : null
    const previews = step.preview.filter(f => f.time).map(file =>
      h('div.preview', media(file), h('div.row', h('code', file.path),
        h('a.btn', { href: url(file), download: file.path.split(/[\\/]/).pop() }, icon('download')))))
    info.replaceChildren(...[h('div.row', h('h2', label(name)), h('span.badge.' + state, text)),
      h('code', name), h('div.tools',
        button(t('Run', '执行动作'), 'play', () => run([name]), 'primary.run'),
        button(t('Rebuild dependencies', '连同依赖重建'), 'refresh', () => run([name], true), 'run')),
      step.reason && h('p.muted', t(step.reason, reasonText(step.reason))),
      edges(t('Needs', '上游'), step.needs),
      edges(t('Used by', '下游'), keys().filter(k => project.steps[k].needs.includes(name))),
      ...previews, paths(t('Outputs', '产物'), step.outputs), paths(t('Inputs', '输入'), step.inputs)].filter(Boolean))
  }
  choose(selected)
  const driver = config().driver?.join(' ') || 'Flos'
  $('#view').replaceChildren(h('div.heading', h('h1', t('Workflow', '制作流程')), h('code', driver)),
    ...(scope ? [button(scope.file, 'close', () => { scope = null; workflow() }, 'scope')] : []),
    h('div.workflow', list, info))
}

function reasonText(reason) {
  return reason.replace(/^Runs on request$/, '按需执行').replace(/^No inputs declared$/, '未声明输入')
    .replace(/^Waiting for /, '等待上游动作 ').replace(/^Missing output/, '尚未生成')
    .replace(/^Missing input/, '缺少输入').replace(/^Changed/, '文件已修改')
}

async function render() {
  active = location.hash.slice(1) || 'home'
  navigation()
  const view = $('#view')
  const ctx = context(), route = active
  if (route === 'actions') workflow()
  else {
    const content = route === 'setup' ? setup(ctx)
      : route === 'frameworks' ? await frameworks(ctx)
      : route.startsWith('panel-') ? await editor(ctx, Number(route.slice(6))) : overview()
    if (route === active) view.replaceChildren(content)
  }
  document.body.classList.toggle('busy', !!running)
}

async function refresh() {
  project = await api('load')
  document.title = project.config.title + ' · Flos Studio'
  document.documentElement.lang = project.config.locale || navigator.language
  dirty = false
  await render()
  if (project.job?.running && !running) await watch(project.job)
}
async function watch(job) {
  const bar = $('#activity')
  bar.hidden = false
  document.body.classList.add('busy')
  running = true
  const line = h('span')
  const logs = h('pre')
  bar.replaceChildren(h('details', h('summary', line), logs),
    tool(t('Hide output', '收起输出'), 'close', () => { bar.hidden = true }))
  try {
    while (job.running) {
      line.textContent = t('Running ', '正在执行 ') + job.targets.join(' + ') + '   ·   ' + Math.ceil((Date.now() - job.started) / 1000) + ' s'
      logs.textContent = job.log
      await new Promise(resolve => setTimeout(resolve, 480))
      job = await api('status')
    }
  } finally {
    running = false
    document.body.classList.remove('busy')
  }
  if (job.error) {
    bar.firstElementChild.open = true
    line.textContent = t('Action failed', '执行失败')
    logs.textContent = job.error
    return false
  }
  const built = Object.entries(job.result).filter(([, s]) => s.status === 'built').map(([id]) => id)
  line.textContent = (built.length ? built.join(' → ') : t('Up to date', '已是最新')) + '   ·   ' + (job.elapsed / 1000).toFixed(2) + ' s'
  logs.textContent = job.log || JSON.stringify(job.result, null, 2)
  if (!dirty) await refresh()
  return true
}
async function run(targets, force = false) {
  if (running || !leave()) return false
  dirty = false
  return watch(await api('run', { targets, force }))
}
async function playGame() {
  if (!await run([config().play])) return
  const frame = h('iframe', { src: project.game, title: config().title, allow: 'fullscreen; gamepad' })
  dialog(config().title, h('div', frame, link(t('Open in a new tab', '新窗口试玩'), project.game)), 'viewer')
  frame.onload = () => frame.focus()
}

window.addEventListener('unhandledrejection', event => notice(event.reason.message, true))
window.addEventListener('beforeunload', event => { if (dirty) event.preventDefault() })
window.addEventListener('hashchange', () => {
  if (dirty && !leave()) return history.replaceState(null, '', '#' + active)
  dirty = false
  render()
})
refresh().catch(error => {
  $('#view').replaceChildren(h('h1', 'Flos Studio'), h('pre', error.message),
    button(t('Reload', '重新读取'), 'refresh', refresh))
})
