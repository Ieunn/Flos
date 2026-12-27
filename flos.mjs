#!/usr/bin/env node
import { existsSync, writeFileSync } from 'node:fs'
import { createInterface } from 'node:readline'
import { parseArgs } from 'node:util'
import { loadProject, manifest, plan, run } from './workflow.mjs'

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

async function main() {
  if (process.argv[2] === 'studio') {
    const { start } = await import('./studio/server.mjs')
    return start(process.argv.slice(3))
  }
  const { values, positionals } = parseArgs({ allowPositionals: true, options: {
    plan: { type: 'boolean' },
    affected: { type: 'string' },
    json: { type: 'boolean' },
    report: { type: 'string' },
    force: { type: 'boolean' },
    help: { type: 'boolean', short: 'h' },
  } })
  if (values.help) return console.log('flos init\nflos studio [--no-open] [--port number]\nflos [action ...] [--plan] [--affected file] [--force] [--json] [--report file]')
  if (!existsSync(manifest)) {
    if (positionals[0] === 'init') return init()
    throw Error('Run npx flos init in your project directory.')
  }
  // Keep console output from project modules and JavaScript actions out of the JSON stream.
  if (values.json) console.log = console.info = console.error
  const actions = await loadProject()
  const inspect = values.plan || values.affected !== undefined
  const list = !positionals.length && !inspect
  const steps = plan(actions, positionals, { ...values, list })
  if (!list && !inspect) await run(actions, steps)

  if (values.json || values.report) {
    const result = JSON.stringify(Object.fromEntries(steps))
    if (values.report) writeFileSync(values.report, result)
    if (values.json) process.stdout.write(result + '\n')
    return
  }
  if (!steps.size) return console.log('No matching actions.')
  const width = Math.max(...Array.from(steps.keys(), name => name.length))
  for (const [name, item] of steps) {
    const label = list ? item.title !== name && item.title : item.status
    const links = list ? item.needs : item.outputs
    console.log([name.padEnd(width), label, ...links].filter(Boolean).join('  '))
    if (inspect && item.inputs.length) console.log('  ←', item.inputs.join(' '))
    if (inspect && item.reason) console.log('  ·', item.reason)
    if (inspect && item.guide) console.log('  ↗', item.guide)
  }
}

main().catch(error => {
  console.error(error.stdout?.toString().trim() || error.message)
  process.exitCode = error.status || 1
})
