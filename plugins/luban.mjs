import { execFileSync } from 'node:child_process'
import { copyFileSync, mkdtempDisposableSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

export function luban({ conf, target, definitions = [], sources = [], data, code, args = [], schema = '.flos/schema.json' }) {
  const tool = process.env.LUBAN_DLL ?? '.tools/Luban/Luban.dll'
  const agent = process.env.LUBAN_AGENT_DLL ?? '.tools/Luban.Agent/Luban.Agent.dll'
  const select = ['--conf', conf, '-t', target]
  const outputs = new Map()
  const formats = []
  for (const [kind, spec] of Object.entries({ Data: data, Code: code })) {
    if (!spec) continue
    formats.push(kind === 'Data' ? '-d' : '-c', spec.format)
    for (const file of spec.files) outputs.set(join(spec.dir, file), join(kind, file))
  }

  return {
    schema: {
      title: 'Read the Luban schema',
      inputs: [conf, ...definitions],
      outputs: [schema],
      command: ['dotnet', agent, 'schema', ...select],
      collect: bytes => writeFileSync(schema, bytes),
    },
    data: {
      title: 'Generate game data and types',
      guide: new URL('./README.md#luban', import.meta.url),
      inputs: [conf, ...definitions, ...sources],
      outputs: [...outputs.keys()],
      run() {
        // Luban can write files before a failed generation exits.
        using temp = mkdtempDisposableSync(join(tmpdir(), 'flos-luban-'))
        execFileSync('dotnet', [tool, ...select, ...formats, ...args,
          '-x', `outputDataDir=${join(temp.path, 'Data')}`,
          '-x', `outputCodeDir=${join(temp.path, 'Code')}`,
        ], { stdio: ['ignore', 2, 'inherit'], windowsHide: true })
        for (const [file, source] of outputs) copyFileSync(join(temp.path, source), file)
      },
    },
  }
}
