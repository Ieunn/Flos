export function blender({ script, recipe, output }) {
  return {
    title: 'Build a Blender asset',
    inputs: [script, recipe],
    outputs: [output],
    command: [process.env.BLENDER ?? 'blender', '--background', '--factory-startup',
      '--python-exit-code', '1', '--python', script, '--', recipe, output],
  }
}
