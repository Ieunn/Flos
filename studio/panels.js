import { t, h, icon, button, tool, link, api, notice, dialog, field, input, select, copy, media, url } from './ui.js'

const saveText = () => t('Save changes', '保存修改')
const removeText = () => t('Disconnect', '解除绑定')
const close = box => { box.close(); notice(t('Saved', '已保存')) }

function checks(options, picked = []) {
  const names = [...new Set([...picked, ...options])].filter(k => options.includes(k))
  const boxes = names.map(value => h('input', { type: 'checkbox', value, checked: picked.includes(value) }))
  return {
    list: h('div.checks', boxes.map(box => h('label', box, box.value))),
    value: () => boxes.filter(box => box.checked).map(box => box.value),
  }
}

export async function bind(ctx, index) {
  const previous = ctx.config.panels?.[index]
  const data = previous ?? {}
  const name = input(data.name, t('Panel name', '面板名称'))
  const files = previous ? [data.file] : ctx.files
  const file = select(files.map(f => [f, f]))
  file.disabled = !!previous
  const link = input(data.link, 'https://')
  link.type = 'url'
  const actions = checks(Object.keys(ctx.steps), data.actions)
  const fields = h('div')
  let keys
  async function showKeys() {
    const selected = file.value
    const available = await api('fields', { file: selected })
    if (selected !== file.value) return
    keys = checks(available, data.keys)
    fields.replaceChildren(...(available.length ? [h('h3', t('Fields · leave empty for all', '字段 · 留空显示全部')), keys.list] : []))
  }
  file.onchange = showKeys
  name.required = true
  const save = async () => {
    if (!name.reportValidity() || !link.reportValidity()) return
    await api('bind', { index, name: name.value, file: file.value, link: link.value, actions: actions.value(), keys: keys.value() })
    close(box)
    await ctx.refresh()
    if (!previous) ctx.go('panel-' + (ctx.config.panels ?? []).length)
  }
  if (files.length) await showKeys()
  const box = dialog(previous ? t('Edit connection', '编辑绑定') : t('Connect settings', '接入配置'),
    files.length ? h('div.form',
      field(t('Name', '名称'), name), field(t('JSON input', '配置文件'), file), fields,
      h('div', h('h3', t('Linked actions', '关联动作')), actions.list),
      field(t('External tool URL (optional)', '工具网址（可选）'), link),
      button(previous ? saveText() : t('Connect', '接入'), 'check', save, 'primary'))
      : h('p', t('Declare a JSON file as an action input to connect it.', '将 JSON 文件加入动作的 inputs 后即可绑定。')))
}

export function setup(ctx) {
  const { config: c, steps } = ctx
  const title = input(c.title), engine = input(c.engine), language = input(c.language)
  const keys = Object.keys(steps)
  const sites = keys.filter(k => steps[k].outputs.some(file => file.endsWith('.html')))
  const play = select([['', t('Disabled', '不启用')], ...sites.map(k => [k, k])], c.play)
  const shortcuts = checks(keys, c.shortcuts ?? keys.slice(0, 4))
  const featured = checks(keys.filter(k => steps[k].preview.some(file => !file.type.startsWith('text/'))), c.featured ?? [])
  const save = async () => {
    await api('project', { title: title.value, engine: engine.value, language: language.value, play: play.value,
      shortcuts: shortcuts.value(), featured: featured.value() })
    await ctx.refresh()
    notice(t('Project saved', '项目设置已保存'))
  }
  return h('div', { oninput: () => ctx.change(true) },
    h('div.heading', h('h1', t('Project settings', '项目设置')), h('code', ctx.path), button(saveText(), 'save', save, 'primary.run')),
    h('div.settings', h('div.card.form', field(t('Title', '项目名称'), title),
      h('div.columns', field(t('Engine', '引擎'), engine), field(t('Language', '主要语言'), language)),
      field(t('Web play action', '网页试玩入口'), play),
      h('h3', t('Quick actions', '常用动作')), shortcuts.list, h('h3', t('Featured previews', '优先展示的预览')), featured.list),
    h('div.side', h('div.card.form', h('h2', icon('code'), t('Build command', '构建入口')),
      h('code', (c.driver ?? ['npx', 'flos']).join(' ')),
      h('p', t('Edit the driver array in the Studio file to use a different command.', '可在工作台配置文件的 driver 数组中指定其他构建命令。'))),
    h('div.card.form', h('h2', t('Production settings', '制作设置')),
      (c.panels ?? []).map((p, i) => button(p.name, p.icon || 'list', () => ctx.go('panel-' + i), 'plain')),
      button(t('Connect settings', '接入配置'), 'add', () => bind(ctx))))))
}

function controls(data, labels, changed) {
  function entry(parent, key) {
    const value = parent[key]
    const label = labels[key] ?? key
    const update = next => { parent[key] = next; changed() }
    if (value && typeof value === 'object' && !Array.isArray(value)) {
      return h('fieldset', h('legend', label), group(value))
    }
    if (Array.isArray(value) && value.length && value.every(v => v && v.constructor === Object)) {
      const rows = h('div.records')
      const draw = () => rows.replaceChildren(...value.map((item, i) =>
        h('div.record', h('div.row', h('small', label + '  ' + String(i + 1).padStart(2, '0')),
          tool(t('Duplicate', '复制一行'), 'copy', () => { value.splice(i + 1, 0, structuredClone(item)); draw(); changed() }),
          value.length > 1 && tool(t('Remove row', '删除这一行'), 'close', () => { value.splice(i, 1); draw(); changed() })),
        group(item))))
      draw()
      return h('fieldset', h('legend', label), rows)
    }
    if (typeof value === 'boolean') {
      const box = h('input', { type: 'checkbox', checked: value })
      box.onchange = () => update(box.checked)
      return field(label, box)
    }
    const json = typeof value === 'object'
    const str = json ? JSON.stringify(value) : String(value)
    const control = str.length > 46 || str.includes('\n') ? h('textarea', { value: str, rows: Math.min(10, 2 + Math.ceil(str.length / 74)) }) : input(str)
    if (typeof value === 'number') Object.assign(control, { type: 'number', step: 'any', required: true })
    control.oninput = () => {
      control.setCustomValidity('')
      try { update(json ? JSON.parse(control.value) : typeof value === 'number' ? control.valueAsNumber : control.value) }
      catch (error) { changed(); control.setCustomValidity(error.message) }
    }
    if (/^#[0-9a-f]{6}$/i.test(str)) {
      const color = h('input', { type: 'color', value: str })
      color.oninput = () => { control.value = color.value; update(color.value) }
      control.addEventListener('input', () => { if (/^#[0-9a-f]{6}$/i.test(control.value)) color.value = control.value })
      return field(label, h('div.color', color, control))
    }
    const result = field(label, control)
    if (control.tagName === 'TEXTAREA' || json) result.classList.add('wide')
    return result
  }
  function group(data) { return h('div.fields', Object.keys(data).map(key => entry(data, key))) }
  return group(data)
}

function artwork(ctx, index, chosen) {
  const { selection } = ctx.config.panels[index]
  const image = h('input', { type: 'file', accept: 'image/png,image/jpeg,image/webp' })
  const job = input('', t('Optional job ID', '任务编号（可选）'))
  const apply = async source => {
    await api('select', { index, image: source, jobId: job.value.trim() })
    if (selection.actions?.length) await ctx.run(selection.actions)
    else await ctx.refresh()
  }
  const upload = () => {
    if (!image.files.length) return notice(t('Choose an image first', '请先选择图片'), true)
    const reader = new FileReader()
    reader.onload = () => apply(reader.result)
    reader.readAsDataURL(image.files[0])
  }
  return h('div.card.form', h('h2', icon('up'), t('Import artwork', '导入选图')),
    h('code', chosen?.file || t('Using the local guide', '使用本地构图参考')), chosen?.jobId && h('small', chosen.jobId),
    image, job, button(t('Apply & build', '应用并生成预览'), 'check', upload, 'run.source-change'),
    chosen?.file && button(t('Restore guide', '恢复构图参考'), 'refresh', () => apply(null), 'plain.run.source-change'))
}

export async function editor(ctx, index) {
  const panel = ctx.config.panels[index]
  const { values, time, chosen } = await api('settings', { index })
  const targets = (panel.actions ?? []).filter(k => ctx.steps[k])
  const form = h('form.form', { onsubmit: e => e.preventDefault() },
    controls(values, panel.labels ?? {}, () => { ctx.change(true); form.closest('.editor').classList.add('edited') }))
  const save = async run => {
    if (!form.reportValidity()) return
    await api('save', { index, time, values })
    ctx.change(false)
    if (run) return ctx.run(targets)
    await ctx.refresh()
    notice(t('Saved ', '已保存 ') + panel.file)
  }
  const scope = await api('affected', { file: panel.file })
  const previews = names => names.flatMap(k => ctx.steps[k]?.preview.filter(file => file.time) ?? [])
  const preview = file => {
    const text = file.type.startsWith('text/')
    const content = media(file)
    const copyFile = () => copy(content.textContent)
    return h('div.card.sample',
      h('div.row', h('code', file.path), text && tool(t('Copy text', '复制提示词'), 'copy', copyFile),
        h('a.icon', { href: url(file), download: file.path.split(/[\\/]/).pop(), title: t('Download', '下载') }, icon('download'))),
      content)
  }
  const remove = async () => {
    if (!confirm(t('Disconnect this panel? Its source file will be kept.', '解除此面板的绑定？源文件会保留。'))) return
    await api('unbind', { index })
    ctx.change(false)
    ctx.go('home')
    await ctx.refresh()
  }
  return h('div.editor', h('div.heading', h('h1', panel.name), h('code', panel.file),
    button(t('Edit connection', '编辑绑定'), 'list', () => bind(ctx, index), 'run.source-change')),
    h('div.settings',
      h('div', h('div.card', h('div.row.edit-tools', h('small.changed', t('Unsaved', '尚未保存')),
        button(saveText(), 'save', () => save(false), targets.length ? 'run' : 'primary.run'),
        targets.length > 0 && button(t('Save & run', '保存并执行'), 'play', () => save(true), 'primary.run')), form),
        h('div.row.impact', h('small', t('File impact', '文件影响范围')), h('span', scope.length),
          button(t('Inspect', '查看关联动作'), 'flow', () => ctx.showAction(scope[0], { file: panel.file, keys: scope }), 'plain'),
          button(removeText(), 'close', remove, 'plain'))),
      h('div.side', (targets.length || panel.link) ? h('div.card.form', h('h2', t('Linked actions', '关联动作')),
        targets.map(k => button(k, 'flow', () => ctx.showAction(k), 'plain')),
        panel.link && link(t('Open ', '打开 ') + panel.name, panel.link)) : null,
        previews(targets).map(preview), panel.selection && artwork(ctx, index, chosen),
        previews(panel.selection?.actions ?? []).map(preview))))
}
