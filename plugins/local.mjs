import { copyFileSync, utimesSync } from 'node:fs'

export function localAsset(source, output) {
  return {
    title: 'Copy a local asset',
    inputs: [source],
    outputs: [output],
    run() {
      copyFileSync(source, output)
      // A copied asset may inherit a timestamp older than the project that selected it.
      const now = new Date()
      utimesSync(output, now, now)
    },
  }
}
