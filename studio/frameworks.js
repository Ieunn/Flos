import { t, h, icon, button, tool, link, api, dialog, field, input, select, copy } from './ui.js'
import catalog from './catalog.json' with { type: 'json' }

const source = repo => 'https://github.com/' + repo
const frameworksFor = item => item.engine.split(' / ')
function manifests(pins) {
  const addons = {}, dependencies = {}, crates = [], sources = []
  for (const { repo, commit, addon, upm, path, crate } of pins) {
    const git = source(repo) + '.git'
    if (addon) addons[addon] = { url: git, source: 'remote', checkout: commit, subfolder: 'addons/' + addon }
    else if (upm) dependencies[upm] = `${git}?path=/${path}#${commit}`
    else if (crate) crates.push(`${crate} = { git = "${git}", rev = "${commit}" }`)
    else sources.push(`git clone --filter=blob:none --no-checkout ${git}\ngit -C ${repo.split('/')[1]} checkout --detach ${commit}`)
  }
  const result = []
  if (Object.keys(addons).length) result.push(['GodotEnv · addons.json', JSON.stringify({ addons }, null, 2)])
  if (Object.keys(dependencies).length) result.push(['Unity · Packages/manifest.json', JSON.stringify({ dependencies }, null, 2)])
  if (crates.length) result.push(['Cargo.toml', ['[dependencies]', ...crates].join('\n')])
  if (sources.length) result.push(['Git', sources.join('\n\n')])
  return result
}

function exportPins(pins) {
  dialog(t('Dependency entries', '导出依赖'), h('div.form',
    h('p', t('Merge entries into your project manifests before running each package manager.', '将所需条目合入项目现有的依赖清单，再由对应的包管理器安装。')),
    manifests(pins).map(([name, source]) => h('div',
      h('div.row', h('h3', name), tool(t('Copy', '复制'), 'copy', () => copy(source)),
        h('a.icon', { title: t('Download', '下载'), download: name === 'Git' ? 'sources.txt' : name.split(/[ /]/).at(-1),
          href: 'data:text/plain;charset=utf-8,' + encodeURIComponent(source + '\n') }, icon('download'))),
      h('pre', source)))))
}

function choose(ctx, item = {}) {
  const repo = input(item.repo, 'owner/repository'), ref = input(item.ref || 'HEAD')
  repo.required = ref.required = true
  repo.readOnly = !!item.repo
  const problem = h('p.problem')
  const save = button(t('Pin revision', '固定到工程'), 'pin', async () => {
    if (!repo.reportValidity() || !ref.reportValidity()) return
    save.disabled = true
    problem.textContent = t('Resolving revision…', '正在解析版本…')
    try {
      const slug = repo.value.trim().replace(/^https:\/\/github\.com\//i, '').replace(/\/$/, '').replace(/\.git$/, '')
      await api('framework', { repo: slug, ref: ref.value.trim() })
      box.close()
      await ctx.refresh()
    } catch (error) {
      problem.textContent = error.message
      save.disabled = false
    }
  }, 'primary')
  const box = dialog(item.name || t('Custom framework', '自定义框架'),
    h('div.form', field(t('GitHub repository', 'GitHub 仓库'), repo),
      field(t('Branch, tag or full commit', '分支、标签或完整提交号'), ref),
      h('p', t('Save the exact Git revision in ', '将 Git 提交号记录到 '), h('code', ctx.path),
        t('. Review the integration before adding it to the game.', '，可在选型中查看接入方式。')), problem, save))
}

function details(ctx, item) {
  const [[title, snippet]] = manifests([item])
  const url = source(item.repo)
  const remove = button(t('Remove pin', '移出选型'), 'close', async () => {
    await api('framework', { repo: item.repo, remove: true })
    box.close()
    await ctx.refresh()
  }, 'plain')
  const box = dialog(item.name || item.repo, h('div.form',
    h('div.row', link(item.repo, url + '/tree/' + item.commit),
      button(t('Change version', '更换版本'), 'pin', () => choose(ctx, item))),
    h('code', item.commit), h('div.row', h('h3', title), tool(t('Copy', '复制'), 'copy', () => copy(snippet))),
    h('pre', snippet), h('p', title === 'Git'
      ? t('Check out the source and follow the project’s installation guide.', '获取对应版本的源码，按仓库说明完成接入。')
      : t('Merge this entry into the existing manifest, then run the package manager.', '将此条目合入原有依赖清单，再由项目的包管理器安装。')),
    h('div.row', link(t('Source archive', '源码压缩包'), url + '/archive/' + item.commit + '.zip', 'download'), remove)))
}

export async function frameworks(ctx) {
  const pins = (ctx.config.frameworks ?? []).map(pin => ({ ...catalog.find(i => i.repo === pin.repo), ...pin }))
  const engines = [...new Set(catalog.flatMap(frameworksFor))].filter(name => name !== '*')
  const current = engines.find(key => ctx.config.engine?.toLowerCase().includes(key.toLowerCase()))
  const all = t('All platforms', '全部平台')
  const engine = select([['', all], ...engines.map(name => [name, name])], current || '')
  const search = input('', t('Find by name, role or repository', '搜索名称、用途或仓库'))
  search.type = 'search'
  const grid = h('div.frameworks'), count = h('small')
  function render() {
    const query = search.value.toLowerCase().trim()
    const items = catalog.filter(item => (!engine.value || item.engine === '*' || frameworksFor(item).includes(engine.value))
      && [item.name, item.repo, item.engine, item.en, item.zh].join(' ').toLowerCase().includes(query))
    count.textContent = items.length + ' / ' + catalog.length
    grid.replaceChildren(...items.map(item => {
      const pin = pins.find(v => v.repo === item.repo)
      const tech = item.engine === '*' ? t('Cross-engine', '跨引擎') : item.engine
      return h('div.card.framework', h('div.row', h('h3', item.name), h('small', tech)),
        h('p', t(item.en, item.zh)), h('div.row', link(item.repo, source(item.repo)),
          pin ? button(t('Pinned', '已固定'), 'check', () => details(ctx, pin), 'pinned')
            : button(t('Select', '选用'), 'add', () => choose(ctx, item))))
    }))
    if (!items.length) grid.append(h('p', t('No results. Try another platform.', '没有匹配项，可切换平台或添加自己的仓库。')))
  }
  search.oninput = engine.onchange = render
  render()
  return h('div', h('div.heading', h('h1', t('Frameworks', '工程选型')),
    button(t('Custom repository', '自定义仓库'), 'add', () => choose(ctx), 'primary.run')),
    h('div.card.pins', h('div.row', h('h2', t('Project stack', '当前工程')),
      h('code', [ctx.config.engine, ctx.config.language].filter(Boolean).join(' / ')),
      pins.length > 0 && button(t('Export dependencies', '导出依赖'), 'download', () => exportPins(pins), 'plain'),
      tool(t('Project settings', '项目设置'), 'list', () => ctx.go('setup'))),
      pins.length ? h('div.flow', pins.map(item => button((item.name || item.repo) + ' · ' + item.commit.slice(0, 7),
        'pin', () => details(ctx, item), 'pinned'))) :
        h('p', t('Select a repository to pin its revision and inspect the dependency entry.', '选择框架后，可在这里查看固定版本及依赖清单。'))),
    h('div.row.subhead', h('h2', t('Open-source catalog', '开源框架')), count, engine,
      h('div.search', icon('search'), search)), grid)
}
