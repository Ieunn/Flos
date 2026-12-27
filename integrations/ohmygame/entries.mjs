import { randomUUID } from 'node:crypto'
import { existsSync } from 'node:fs'
import { mkdir, readFile, rm } from 'node:fs/promises'
import { join, resolve } from 'node:path'

const cli = 'node_modules/@ieunn/flos/flos.mjs'
const action = { type: 'string', minLength: 1, description: 'Project action name' }
const timeoutMs = 30 * 60 * 1000

// The host keeps only the tail of stdout. A project graph can be larger than that.
async function invoke(host, flags, targets) {
  const report = join(host.data, `${randomUUID()}.json`)
  await mkdir(host.data, { recursive: true })
  try {
    const args = [cli, '--report', report, ...flags, '--', ...targets]
    const result = await host.run('node', args, { timeoutMs })
    if (result.exitCode) throw Error(result.stderr.trim() || result.output.trim())

    const data = JSON.parse(await readFile(report, 'utf8'))
    const files = []
    const rows = Object.entries(data).map(([name, step]) => {
      if (step.status === 'planned') step.preview = step.preview.filter(file => existsSync(resolve(host.project, file.path)))
      if (step.status === 'built') files.push(...step.outputs.map(file => resolve(host.project, file)))
      return [name, step.status, ...step.outputs].join('  ')
    })
    return { text: rows.join('\n') || 'No matching actions.', data, files }
  } finally {
    await rm(report, { force: true })
  }
}

// Even a plan imports the project's executable manifest. Both commands use the host's write policy.
export default [
  {
    name: 'plan',
    summary: 'Load the Flos project and inspect dependencies without running actions',
    risk: 'write',
    scope: 'project',
    positional: ['action'],
    input: { type: 'object', properties: { action, affected: { type: 'string', minLength: 1 } } },
    examples: [{ input: {}, about: 'Inspect all project actions' }],
    run({ action, affected }, host) {
      const flags = affected ? ['--affected', affected] : ['--plan']
      return invoke(host, flags, action ? [action] : [])
    },
  },
  {
    name: 'run',
    summary: 'Run a Flos project action and return its outputs',
    risk: 'write',
    scope: 'project',
    positional: ['action'],
    input: { type: 'object', required: ['action'], properties: {
      action, also: { type: 'array', items: action }, force: { type: 'boolean' },
    } },
    run({ action, also = [], force }, host) {
      return invoke(host, force ? ['--force'] : [], [action, ...also])
    },
  },
]
