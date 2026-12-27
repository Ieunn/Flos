import { execFile, spawn } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { existsSync, mkdirSync, readFileSync, realpathSync, statSync, writeFileSync } from 'node:fs'
import { basename, dirname, extname, isAbsolute, join, relative, resolve, sep } from 'node:path'
import { promisify } from 'node:util'

const cli = resolve(import.meta.dirname, '../flos.mjs')
const read = path => JSON.parse(readFileSync(path, 'utf8').replace(/^\uFEFF/, ''))
const write = (path, value) => writeFileSync(path, JSON.stringify(value, null, 2) + '\n')
const stamp = path => statSync(path, { throwIfNoEntry: false })?.mtimeMs ?? 0
const root = realpathSync('.')

export function local(file, base = root) {
  const path = realpathSync(resolve(base, file))
  const rel = relative(base, path)
  if (isAbsolute(rel) || rel.split(sep).some(part => part.startsWith('.') && part !== '.flos')) throw Error('Outside project')
  return path
}

function invoke(config, args, log = () => {}) {
  const [command, ...flags] = config.driver ?? [process.execPath, cli, '--json']
  return new Promise((done, fail) => {
    const proc = spawn(command, [...flags, ...args], { windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] })
    let result = '', tail = ''
    proc.stdout.setEncoding('utf8').on('data', chunk => { result += chunk })
    proc.stderr.setEncoding('utf8').on('data', chunk => {
      tail = (tail + chunk).slice(-4096)
      log(tail)
    })
    proc.on('error', fail)
    proc.on('close', code => {
      if (code !== 0) return fail(Error(tail.trim() || `${command} exited with ${code}`))
      try { done(JSON.parse(result)) } catch (error) { fail(error) }
    })
  })
}

async function pin(repo, ref) {
  if (!/^[\w-]+\/[\w-][\w.-]*$/.test(repo) || !/^[\w][\w./+-]*$/.test(ref)) throw Error('Expected owner/repo and a Git ref.')
  if (/^[\da-f]{40}$/i.test(ref)) return ref.toLowerCase()
  const match = ref === 'HEAD' ? ['HEAD'] : [`refs/tags/${ref}^{}`, `refs/tags/${ref}`, `refs/heads/${ref}`]
  const { stdout } = await promisify(execFile)('git', ['ls-remote', '--exit-code', `https://github.com/${repo}.git`, ...match],
    { windowsHide: true, timeout: 30000, env: { ...process.env, GIT_TERMINAL_PROMPT: '0' } })
  const refs = new Map(stdout.trim().split('\n').map(line => line.trim().split('\t').reverse()))
  const commit = match.map(name => refs.get(name)).find(Boolean)
  if (!commit) throw Error(`No match for ${repo} ${ref}`)
  return commit
}

export function workspace(path) {
  let config, steps, revision, job
  const media = new Map()
  const bindings = () => config.panels ?? []
  const panel = index => bindings()[index]
  const files = () => [...new Set(Object.values(steps).flatMap(s => s.inputs))]
    .filter(file => extname(file) === '.json' && !file.endsWith('.local.json') && existsSync(file))
    .filter(file => { try { local(file); return true } catch { return false } })
  function configuration(file) {
    if (!files().includes(file) && !bindings().some(p => p.file === file)) throw Error('Choose a project JSON input')
    return read(local(file))
  }
  function update(patch) {
    if (stamp(path) !== revision) throw Error(`${path} changed. Reload the project.`)
    config = { ...config, ...patch }
    write(path, config)
    revision = stamp(path)
  }
  function check(names) {
    for (const name of names) if (!Object.hasOwn(steps, name)) throw Error(`Unknown action ${name}`)
  }
  function settings({ index }) {
    const { file, keys, selection } = panel(index)
    const data = configuration(file)
    const values = keys ? Object.fromEntries(keys.map(k => [k, data[k]])) : data
    const chosen = selection && existsSync(selection.file) ? read(selection.file) : null
    return { values, time: stamp(file), chosen }
  }
  const api = {
    async load() {
      if (!job?.running) {
        const next = existsSync(path) ? read(path) : {}
        const time = stamp(path)
        steps = await invoke(next, ['--plan'])
        config = next
        revision = time
        media.clear()
        for (const step of Object.values(steps)) {
          for (const file of step.preview) {
            file.time = stamp(file.path)
            if (file.time) media.set(file.path, file.type)
          }
        }
      }
      const title = basename(root)
      return { job, config: { title, ...config }, steps, files: files(), path: basename(path) }
    },
    run({ targets, force }) {
      check(targets)
      if (!targets.length) throw Error('Choose an action')
      const current = job = { targets, running: true, started: Date.now(), log: '' }
      const args = [...(force ? ['--force'] : []), '--', ...targets]
      invoke(config, args, tail => { current.log = tail }).then(
        result => { current.result = result },
        error => { current.error = error.message },
      ).finally(() => {
        current.elapsed = Date.now() - current.started
        current.running = false
      })
      return current
    },
    status: () => job ?? {},
    async affected({ file }) {
      return Object.keys(await invoke(config, ['--affected', file]))
    },
    project({ title, engine, language, play, shortcuts, featured }) {
      check([...shortcuts, ...featured, ...(play ? [play] : [])])
      update({ title, engine, language, play, shortcuts, featured })
    },
    fields({ file }) {
      const data = configuration(file)
      return Array.isArray(data) ? [] : Object.keys(data)
    },
    bind({ index, name, file, actions, keys, link }) {
      const data = configuration(file)
      if (!name.trim() || keys.some(key => !Object.hasOwn(data, key))) throw Error('Choose a name and valid fields')
      if (link && !/^https?:\/\//i.test(link)) throw Error('Use a web URL')
      check(actions)
      const panels = [...bindings()]
      const i = index ?? panels.length
      panels[i] = { ...panels[i], name: name.trim(), file, actions, keys: keys.length ? keys : undefined, link: link || undefined }
      update({ panels })
    },
    unbind({ index }) {
      update({ panels: bindings().filter((_, i) => i !== index) })
    },
    settings,
    save({ index, time, values }) {
      const { file, keys } = panel(index)
      const target = local(file)
      if (time !== stamp(target)) throw Error(`${file} changed. Reload the project.`)
      const data = read(target)
      const next = keys ? { ...data, ...Object.fromEntries(keys.map(k => [k, values[k]])) } : values
      if (JSON.stringify(data) !== JSON.stringify(next)) write(target, next)
    },
    select({ index, image, jobId }) {
      const { selection } = panel(index)
      let file = null
      if (image) {
        const [, type, data] = image.match(/^data:image\/(png|jpeg|webp);base64,(.+)$/) ?? []
        if (!data) throw Error('Select a PNG, JPEG or WebP file')
        const folder = selection.folder ?? 'artwork.local'
        mkdirSync(folder, { recursive: true })
        file = join(folder, randomUUID() + '.' + type)
        writeFileSync(file, Buffer.from(data, 'base64'))
      }
      write(selection.file, { file, jobId: file && jobId || undefined })
    },
    async framework({ repo, ref, remove }) {
      const frameworks = (config.frameworks ?? []).filter(item => item.repo !== repo)
      if (!remove) frameworks.push({ repo, ref, commit: await pin(repo, ref) })
      update({ frameworks })
    },
  }
  return {
    media,
    game() {
      const html = steps?.[config.play]?.outputs.find(path => extname(path) === '.html')
      if (!html || !existsSync(html)) throw Error('Build the game first')
      const entry = local(html)
      return { base: dirname(entry), home: basename(entry) }
    },
    async request(name, input) {
      if (!Object.hasOwn(api, name)) throw Error('Unknown operation')
      if (job?.running && !['load', 'status', 'settings', 'affected', 'fields'].includes(name)) throw Error('An action is running')
      return await api[name](input) ?? {}
    },
  }
}
