export type Project = Record<string, Action>

export type Action = {
  title?: string
  guide?: string | URL
  needs?: string[]
  inputs?: string[]
  outputs?: string[]
} & (
  | { command: string | string[]; interactive?: boolean; collect?: (stdout: Uint8Array) => void }
  | { run: () => void | Promise<void> }
)
