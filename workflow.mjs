import { execFileSync, execSync } from 'node:child_process'
import { existsSync, mkdirSync, statSync } from 'node:fs'
import { dirname, extname, relative, resolve } from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'

export const manifest = 'flos.project.mjs'

export async function loadProject() {
  if (existsSync('.flos.env')) process.loadEnvFile('.flos.env')
  return (await import(pathToFileURL(resolve(manifest)))).default
}

export function group(prefix, actions) {
  const local = name => Object.hasOwn(actions, name) ? `${prefix}.${name}` : name
  return Object.fromEntries(Object.entries(actions).map(([name, action]) => [
    local(name), { ...action, needs: action.needs?.map(local) },
  ]))
}

const media = {
  '.png': 'image/png', '.jpg': 'image/jpeg', '.jpeg': 'image/jpeg', '.webp': 'image/webp',
  '.mp4': 'video/mp4', '.webm': 'video/webm', '.ogv': 'video/ogg', '.wav': 'audio/wav', '.ogg': 'audio/ogg',
  '.mp3': 'audio/mpeg', '.txt': 'text/plain', '.md': 'text/markdown',
}

function previews({ outputs = [], preview }) {
  const files = []
  for (const path of preview ?? outputs) {
    const type = media[extname(path).toLowerCase()]
    if (type && (preview || !type.startsWith('text/'))) files.push({ path, type })
  }
  return files
}

function key(path) {
  const full = resolve(path)
  return process.platform === 'win32' ? full.toLowerCase() : full
}

// Named prerequisites cover operations such as an editor import that have no file to link.
function producers(actions) {
  const files = new Map()
  for (const [name, action] of Object.entries(actions)) {
    for (const file of action.outputs ?? []) {
      const path = key(file)
      const other = files.get(path)
      if (other && other !== name) throw Error(`${file} is produced by both ${other} and ${name}.`)
      files.set(path, name)
    }
  }
  return files
}

function rebuild(item, steps, modified) {
  if (item.always) return 'Runs on request'
  const sources = new Set(item.inputs)
  for (const name of item.needs) {
    const step = steps.get(name)
    if (step.status !== 'current') return `Waiting for ${name}`
    for (const file of step.outputs) sources.add(file)
  }
  if (!sources.size) return 'No inputs declared'
  let oldest = Infinity
  for (const file of item.outputs) {
    const time = modified(file)
    if (time == null) return `Missing output · ${file}`
    oldest = Math.min(oldest, time)
  }
  for (const file of [manifest, ...sources]) {
    const time = modified(file)
    if (time == null) return `Missing input · ${file}`
    if (time > oldest) return `Changed · ${file}`
  }
}

export function plan(actions, targets = [], { force, affected, list } = {}) {
  const files = producers(actions)
  const times = new Map()
  const modified = path => {
    if (!times.has(path)) times.set(path, statSync(path, { throwIfNoEntry: false })?.mtimeMs)
    return times.get(path)
  }
  const steps = new Map()
  const visiting = new Set()
  function visit(name) {
    if (steps.has(name)) return
    if (!Object.hasOwn(actions, name)) throw Error(`Unknown action: ${name}`)
    if (visiting.has(name)) throw Error(`Circular dependency: ${[...visiting, name].join(' → ')}`)
    visiting.add(name)
    const action = actions[name]
    const { title = name, inputs = [], outputs = [] } = action
    const dependencies = new Set(action.needs)
    for (const input of inputs) {
      const source = files.get(key(input))
      if (source && source !== name) dependencies.add(source)
    }
    dependencies.forEach(visit)
    visiting.delete(name)
    const guide = action.guide instanceof URL
      ? relative('.', fileURLToPath(action.guide)).replaceAll('\\', '/') + action.guide.hash
      : action.guide
    const item = {
      title, inputs, outputs, needs: [...dependencies], preview: previews(action), guide,
      always: Boolean(action.always || action.interactive || !outputs.length), status: 'available',
    }
    steps.set(name, item)
    if (!list) {
      item.reason = force ? 'Forced' : rebuild(item, steps, modified)
      item.status = item.reason ? 'planned' : 'current'
    }
  }
  for (const name of targets.length ? targets : Object.keys(actions)) visit(name)
  if (!affected) return steps
  const path = key(affected)
  if (path === key(manifest)) return steps
  const matches = new Map()
  for (const [name, step] of steps) {
    if (files.get(path) === name || step.inputs.some(file => key(file) === path) ||
        step.needs.some(dep => matches.has(dep))) matches.set(name, step)
  }
  return matches
}

function execute(action) {
  for (const file of action.outputs ?? []) mkdirSync(dirname(file), { recursive: true })
  if (action.run) return action.run()

  const { command, collect } = action
  const options = {
    windowsHide: !action.interactive,
    stdio: ['inherit', collect ? 'pipe' : 2, 'inherit'],
  }
  const result = typeof command === 'string'
    ? execSync(command, options)
    : execFileSync(command[0], command.slice(1), options)
  return collect?.(result)
}

export async function run(actions, steps) {
  for (const [name, step] of steps) {
    if (step.status !== 'planned') continue
    console.error('→', name)
    await execute(actions[name])
    step.status = 'built'
  }
}
