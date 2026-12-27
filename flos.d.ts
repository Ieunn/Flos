export type Project = Record<string, Action>

export type Action = {
  title?: string
  guide?: string | URL
  needs?: string[]
  inputs?: string[]
  outputs?: string[]
  preview?: string[]
  always?: boolean
} & (
  | { command: string | string[]; interactive?: boolean; collect?: (stdout: Uint8Array) => void | Promise<void> }
  | { run: () => void | Promise<void> }
)

export type Step = {
  title: string
  guide?: string
  needs: string[]
  inputs: string[]
  outputs: string[]
  preview: { path: string; type: string }[]
  always: boolean
  status: 'available' | 'current' | 'planned' | 'built'
  reason?: string
}

export const manifest: string
export function group(prefix: string, actions: Project): Project
export function loadProject(): Promise<Project>
export function plan(actions: Project, targets?: string[], options?: {
  force?: boolean
  affected?: string
  list?: boolean
}): Map<string, Step>
export function run(actions: Project, steps: Map<string, Step>): Promise<void>
