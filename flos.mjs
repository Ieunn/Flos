#!/usr/bin/env node
import { execFileSync, execSync } from 'node:child_process'
import { existsSync, mkdirSync, statSync, writeFileSync } from 'node:fs'
import { dirname, relative, resolve } from 'node:path'
import { createInterface } from 'node:readline'
import { fileURLToPath, pathToFileURL } from 'node:url'
import { parseArgs } from 'node:util'

const manifest = 'flos.project.mjs'

async function init() {
  const terminal = createInterface({ input: process.stdin, output: process.stdout })
  const [name, command] = await new Promise(resolve => {
    terminal.question('Action name: ', action => {
      terminal.question('Command: ', line => {
        terminal.close()
        resolve([action.trim(), line.trim()])
      })
    })
  })
  if (!name || !command) throw Error('Enter an action name and a command.')

  const project = JSON.stringify({ [name]: { command } }, null, 2)
  const source = `/** @satisfies {import('@ieunn/flos').Project} */\nexport default ${project}\n`
  writeFileSync(manifest, source, { flag: 'wx' })
  console.log(`Created ${manifest}. Run the action with npx flos "${name}".`)
}

function schedule(actions, targets) {
  const ordered = new Map()
  const visiting = new Set()
  function visit(name) {
    if (ordered.has(name)) return
    if (!Object.hasOwn(actions, name)) throw Error(`Unknown action: ${name}`)
    if (visiting.has(name)) throw Error(`Circular dependency: ${[...visiting, name].join(' → ')}`)
    visiting.add(name)
    for (const dep of actions[name].needs ?? []) visit(dep)
    visiting.delete(name)
    ordered.set(name, actions[name])
  }
  targets.forEach(visit)
  return ordered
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
  collect?.(result)
}

function current({ needs, inputs, outputs }) {
  if (needs.length || !inputs.length || !outputs.length) return false
  const modified = path => statSync(path, { throwIfNoEntry: false })?.mtimeMs
  const latest = Math.max(modified(manifest), ...inputs.map(modified))
  return outputs.every(file => modified(file) >= latest)
}

async function main() {
  const { values, positionals } = parseArgs({ allowPositionals: true, options: {
    plan: { type: 'boolean' },
    json: { type: 'boolean' },
    force: { type: 'boolean' },
    help: { type: 'boolean', short: 'h' },
  } })
  if (values.help) return console.log('flos init\nflos [action ...] [--plan] [--force] [--json]')
  if (!existsSync(manifest)) {
    if (positionals[0] === 'init') return init()
    throw Error('Run npx flos init in your project directory.')
  }
  if (existsSync('.flos.env')) process.loadEnvFile('.flos.env')
  const { default: actions } = await import(pathToFileURL(resolve(manifest)))
  const listing = !positionals.length
  const jobs = listing ? Object.entries(actions) : schedule(actions, positionals)
  const results = Object.create(null)
  for (const [name, action] of jobs) {
    const { inputs = [], outputs = [], needs = [], command } = action
    const title = action.title ?? (Array.isArray(command) ? command.join(' ') : command)
    const guide = action.guide instanceof URL
      ? relative('.', fileURLToPath(action.guide)).replaceAll('\\', '/') + action.guide.hash
      : action.guide
    const item = results[name] = { title, inputs, outputs, needs, guide, status: 'available' }
    if (listing) continue
    if (!values.force && current(item)) {
      item.status = 'current'
      continue
    }
    item.status = 'planned'
    if (values.plan) continue
    console.error('→', name)
    await execute(action)
    item.status = 'built'
  }

  if (values.json) return console.log(JSON.stringify(results))
  const width = Math.max(...Object.keys(results).map(name => name.length))
  for (const [name, item] of Object.entries(results)) {
    const label = listing ? item.title : item.status
    const links = listing ? item.needs : item.outputs
    console.log([name.padEnd(width), label, ...links].filter(Boolean).join('  '))
    if (values.plan && item.inputs.length) console.log('  ←', item.inputs.join(' '))
    if (values.plan && item.guide) console.log('  ↗', item.guide)
  }
}

main().catch(error => {
  console.error(error.stdout?.toString().trim() || error.message)
  process.exitCode = error.status || 1
})
