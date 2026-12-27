# Flos Studio

[简体中文](studio.zh-CN.md) · [Flos Guidebook](README.md) · [Repository overview](../README.md)

Run `npx flos studio` in the project directory. Studio opens a local page in your browser
and loads the project's build plan. Keep the terminal open while you work. Press `Ctrl+C`
to close the server.

## Overview

Choose the project name, engine, language and quick actions in **Project settings**.
The overview displays the images, video and audio declared as action previews. Select a
preview and follow the arrow to its producer. **Copy for agent** copies the current action
names, paths and framework revisions to the clipboard.

For browser play, select an action that produces an HTML entry point. Keep its assets in
the same export directory. **Play** runs that action and serves the resulting directory on
a separate local port. For a desktop game, add its launch action to **Quick actions**.

## Workflow

Select an action to see its inputs, outputs and neighbors. Follow an upstream or downstream
link to inspect the next step. The branch icon beside a file filters the list to affected
actions. **Run** reuses current outputs. **Rebuild dependencies** forces the selected
action and its prerequisites to run again.

## Production settings

Select **Connect settings** and choose a JSON file declared in the workflow's `inputs`.
Name the panel, select its fields and choose the actions that use them. Leave the field
selection empty to expose the entire file. Several panels can share one input.

**Save changes** updates the original JSON. **Save & run** also runs the linked actions.
Studio edits numbers, switches, colors, text, arrays and records. The build system tracks
files, so put settings with independent consumers in separate files.

An optional web link opens an external tool. For a manual artwork handoff, add a `selection`
object to the panel in `flos.studio.json`. Set `file` to the project's selection record,
`folder` to the local image directory and `actions` to the names of the downstream actions.
Studio copies a chosen PNG, JPEG or WebP into that directory. The record contains a
project-relative `file` and an optional `jobId`. Restoring the local guide sets `file` to
`null`. The project reads this record when choosing its texture input.

## Frameworks

Browse the [catalog](../studio/catalog.json) or enter a GitHub repository. Choose a branch
or tag to resolve with Git, or enter a full commit ID. Studio saves the repository, ref
and commit in the project settings. Review engine compatibility and license terms in the
linked upstream project.

**Export dependencies** groups supported entries by package manager. Merge the entries into
[GodotEnv](https://github.com/chickensoft-games/GodotEnv#installing-addons),
[Unity Package Manager](https://docs.unity3d.com/Manual/upm-git.html) or
[Cargo](https://doc.rust-lang.org/cargo/reference/specifying-dependencies.html) manifests.
Other repositories include a Git checkout command and a source archive. Your project
controls installation and activation.

## Project settings file

Studio writes `flos.studio.json` when you first save settings. Commit it to share a project
layout with the team. Keep credentials in the tools that use them.

| Field | Purpose |
| --- | --- |
| `title`, `engine`, `language` | Project identity and the initial catalog filter |
| `locale` | Optional interface language, `en` or `zh-CN`. Defaults to the browser language |
| `titles` | Display names keyed by action name |
| `shortcuts`, `featured` | Ordered action names for quick actions and previews |
| `play` | The action that produces the web entry point |
| `panels` | Connections with `name`, `file`, optional `keys`, `labels`, `actions`, `link` and `selection` |
| `frameworks` | Selected GitHub repositories and their pinned commits |
| `driver` | Executable and arguments for an external build driver |

Pass `--config <file>` to keep the layout outside the project. Use `--port <number>` to
choose a port or `--no-open` to print the address without opening the browser.

## Build drivers

Studio calls the Flos CLI by default. To use an existing build system, point `driver` at
a command that reports the project's actions. The first array element is the executable.
The remaining elements are fixed arguments. Studio starts it in the project directory
and appends the requested operation.

| Arguments | Result |
| --- | --- |
| `--plan` | List the workflow and current build status |
| `--affected <path>` | List the actions affected by a file |
| `-- <actions…>` | Run the named actions and their dependencies |
| `--force -- <actions…>` | Rebuild the named actions and their dependencies |

Write a JSON object to standard output, keyed by action name. Each value contains
`inputs`, `outputs` and `needs` as string arrays, `preview` as an array of `path` and
`type` pairs, and a `status` of `planned`, `current` or `built`. See
[Step](../flos.d.ts) for the full report. Send progress to standard error and exit with
a nonzero status on failure. The driver owns dependency resolution, caching and execution.
