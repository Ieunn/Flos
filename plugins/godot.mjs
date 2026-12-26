import { resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const capture = fileURLToPath(new URL('./preview.gd', import.meta.url))

export function godot({ project, needs, inputs = [] }) {
  const engine = [process.env.GODOT ?? 'godot', '--path', project]
  return {
    import: {
      title: 'Import Godot resources',
      guide: new URL('./README.md#godot', import.meta.url),
      needs,
      inputs,
      command: [...engine, '--headless', '--import'],
    },
    play: {
      title: 'Run the game',
      needs: ['import'],
      interactive: true,
      command: engine,
    },
    pack(preset, output) {
      return {
        title: 'Export a Godot resource pack',
        needs,
        inputs: [...inputs, `${project}/export_presets.cfg`],
        outputs: [output],
        command: [...engine, '--headless', '--export-pack', preset, resolve(output)],
      }
    },
    preview(output, ...args) {
      return {
        title: 'Capture the main scene',
        needs: ['import'],
        outputs: [output],
        command: [...engine, '--audio-driver', 'Dummy', '--script', capture,
          '--', '--capture', resolve(output), ...args],
      }
    },
  }
}
