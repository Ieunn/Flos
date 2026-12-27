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
      const words = Array.from(args.matchAll(/"([^"]*)"|'([^']*)'|(\S+)/g), m => m[1] ?? m[2] ?? m[3])
      const result = await pi.exec('node', [cli, ...words], { cwd: ctx.cwd })
      if (result.code) ctx.ui.notify(result.stderr.trim(), 'error')
      else ctx.ui.notify(result.stdout.trim(), 'info')
    },
  })

  pi.registerTool({
    name: 'flos',
    label: 'Flos',
    description: 'List, plan or run project actions. Inspect the impact of a file change. Running a target returns its image and text previews.',
    parameters: Type.Object({
      action: Type.Optional(Type.String({ description: 'Omit to list available actions' })),
      plan: Type.Optional(Type.Boolean({ description: 'Show steps without running tools' })),
      affected: Type.Optional(Type.String({ description: 'Only inspect actions affected by this file' })),
    }),
    async execute(_id, { action, plan, affected }, signal, _update, ctx) {
      const args = [cli, '--json']
      if (plan) args.push('--plan')
      if (affected) args.push('--affected', affected)
      if (action) args.push('--', action)
      const result = await pi.exec('node', args, { cwd: ctx.cwd, signal })
      if (result.code || result.killed) throw Error(result.stderr.trim() || 'Flos interrupted')
      const details = JSON.parse(result.stdout)
      const content: ({ type: 'text', text: string } | { type: 'image', mimeType: string, data: string })[] =
        [{ type: 'text', text: result.stdout.trim() }]
      if (action && !plan && !affected) {
        for (const { path, type } of details[action].preview) {
          const file = resolve(ctx.cwd, path)
          if (type.startsWith('image/')) content.push({ type: 'image', mimeType: type, data: await readFile(file, 'base64') })
          if (type.startsWith('text/')) content.push({ type: 'text', text: await readFile(file, 'utf8') })
        }
      }
      return { content, details }
    },
  })
}
