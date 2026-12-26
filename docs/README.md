# Flos Guidebook

[简体中文](README.zh-CN.md) · [Repository overview](../README.md) · [Plugin reference](../plugins/README.md)

## Project files

Run [`npx flos init`](../README.md#quick-start) in the directory where you normally run
your project commands. The resulting `flos.project.mjs` is a JavaScript module. Its default
export maps action names to [action definitions](../flos.d.ts).

An action's name is the name you use on the command line. Its `command` can be a shell
command or an array containing an executable followed by its arguments. For work written
in JavaScript, define a `run` function. Flos waits for the function to finish before starting
the next action.

Keep paths relative to the project root. Local tool paths can go in `.flos.env`, which
Flos loads before it reads the project file. Environment variables already set in the
terminal take precedence.

## Running actions

Use `npx flos` to list the project's actions and `npx flos <name>` to run one. The `needs`
field holds the names of actions that must finish first. You can request several actions
in a single command. Flos runs their shared dependencies once.

Append `--plan` to inspect the execution order. An action can declare the files it reads
in `inputs` and the files it produces in `outputs`. The plan displays these paths and
links to any project notes supplied through `guide`.

For an action with inputs, outputs and no prerequisites, Flos reuses the outputs when
they are at least as recent as the sources and the project file. Use `--force` to run
the action again after updating an external tool.

## Plugins

A plugin is a function that creates one or more actions. Import it into `flos.project.mjs`
and assign the returned actions names in the project. The [plugin reference](../plugins/README.md)
describes the functions included with Flos.

Set `title` to describe an action in the project listing. A command can use `collect`
to receive its standard output as bytes on success. Set `interactive` to show a command's
window on Windows. A plugin can resolve its own documentation with a file URL in `guide`.

## Coding agents

Coding agents can read the project through `npx flos --json`. Adding `--json` to a plan
or execution returns the result for each action under its name. Tool logs go to standard
error.

To use the [Pi extension](../.pi/extensions/flos.ts), start Pi from the game directory.

```sh
pi -e ./node_modules/@ieunn/flos/.pi/extensions/flos.ts
```

The `/flos` command accepts the same action names and options as the CLI. The `flos` tool
also returns PNG files produced by the requested action. Use `/flos status` to see the
provider, model and reasoning level active in Pi.
