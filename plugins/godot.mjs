import { join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const capture = fileURLToPath(new URL('./preview.gd', import.meta.url))

export function godot({ project, scene, needs, inputs = [], executable = process.env.GODOT ?? 'godot' }) {
  const engine = [executable, '--path', project]
  const sceneFile = path => join(project, path.replace(/^res:\/\//, '')).replaceAll('\\', '/')
  const start = scene ? ['--scene', scene] : []
  const scenes = scene ? [sceneFile(scene)] : []
  const build = (title, mode, preset, output, files = []) => ({
    title,
    needs,
    inputs: [...inputs, `${project}/export_presets.cfg`],
    outputs: [output, ...files],
    command: [...engine, '--headless', mode, preset, resolve(output)],
  })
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
      inputs: scenes,
      interactive: true,
      command: [...engine, ...start],
    },
    pack(preset, output) {
      return build('Export a Godot resource pack', '--export-pack', preset, output)
    },
    release(preset, output, files) {
      return build('Export the game', '--export-release', preset, output, files)
    },
    preview(output, ...args) {
      return {
        title: 'Capture the game',
        needs: ['import'],
        inputs: scenes,
        outputs: [output],
        command: [...engine, '--audio-driver', 'Dummy', '--script', capture,
          '--', '--capture', resolve(output), ...start, ...args],
      }
    },
    movie({ scene, output, fps, frames, args = [] }) {
      return {
        title: 'Record a Godot scene',
        needs: ['import'],
        inputs: [sceneFile(scene)],
        outputs: [output],
        command: [...engine, '--audio-driver', 'Dummy', '--scene', scene, '--disable-vsync',
          '--write-movie', resolve(output), '--fixed-fps', String(fps), '--quit-after', String(frames), ...args],
      }
    },
  }
}
