import { resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

export function unrealImport({ project, needs, file, folder, report }) {
  const script = fileURLToPath(new URL('./unreal_import.py', import.meta.url))
  return {
    title: 'Import an Unreal Engine asset',
    always: true,
    guide: new URL('./README.md#unreal-engine', import.meta.url),
    needs,
    inputs: [project, file, script],
    outputs: [report],
    command: [process.env.UE_EDITOR ?? 'UnrealEditor-Cmd', resolve(project),
      '-run=pythonscript', `-script=${script}`, `-FlosFile=${resolve(file)}`,
      `-FlosFolder=${folder}`, `-FlosReport=${resolve(report)}`,
      '-unattended', '-nop4', '-nullrhi', '-nosound', '-stdout', '-NoSplash'],
  }
}
