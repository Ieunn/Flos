import type { ExtensionAPI } from '@earendil-works/pi-coding-agent'
import { Type } from 'typebox'
import { readFile } from 'node:fs/promises'
import { resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const cli = fileURLToPath(new URL('../../flos.mjs', import.meta.url))

export default function (pi: ExtensionAPI) {
  pi.registerCommand('flos', {
    description: 'Flos · list actions, run an action, or inspect the active model with status',
    async handler(args, ctx) {
      if (args.trim() === 'status') {
        const model = ctx.model ? `${ctx.model.provider}/${ctx.model.id}` : 'unconfigured'
        ctx.ui.notify(`${model} · thinking=${pi.getThinkingLevel()}`, 'info')
        return
      }
      const words = args.trim().split(/\s+/).filter(Boolean)
      const result = await pi.exec('node', [cli, ...words], { cwd: ctx.cwd })
      if (result.code) ctx.ui.notify(result.stderr.trim(), 'error')
      else ctx.ui.notify(result.stdout.trim(), 'info')
    },
  })

  pi.registerTool({
    name: 'flos',
    label: 'Flos',
    description: 'List or plan game actions with their sources, guide paths and outputs. Run an action to return its rendered PNGs.',
    parameters: Type.Object({
      action: Type.Optional(Type.String({ description: 'Omit to list available actions' })),
      plan: Type.Optional(Type.Boolean({ description: 'Show steps without running tools' })),
    }),
    async execute(_id, { action, plan }, signal, _update, ctx) {
      const args = [cli, '--json']
      if (plan) args.push('--plan')
      if (action) args.push('--', action)
      const result = await pi.exec('node', args, { cwd: ctx.cwd, signal })
      if (result.code || result.killed) throw Error(result.stderr.trim() || 'Flos interrupted')
      const details = JSON.parse(result.stdout)
      const outputs: string[] = action && !plan ? details[action].outputs : []
      const images = await Promise.all(outputs.filter(path => path.endsWith('.png')).map(async path => ({
        type: 'image' as const, mimeType: 'image/png', data: await readFile(resolve(ctx.cwd, path), 'base64'),
      })))
      return { content: [{ type: 'text', text: result.stdout.trim() }, ...images], details }
    },
  })
}
