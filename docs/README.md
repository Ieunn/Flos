# Flos Guidebook

[简体中文](README.zh-CN.md) · [Repository overview](../README.md) · [Flos Studio](studio.md) · [Plugin reference](../plugins/README.md)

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

## Dependencies

Declare the files an action reads in `inputs` and the files it writes in `outputs`.
When another action reads one of those outputs, Flos schedules the producer first.
Give each output one producer. Use `needs` to name prerequisites that have no shared
file, such as importing resources in an editor.

As the project grows, move related actions into modules. Import `group` from
`@ieunn/flos` and spread `group(prefix, actions)` into the project to give the actions
dotted names. References in `needs` to actions in the group get the same prefix.
References to other actions and paths keep their original names.

## Running actions

Run `npx flos` to list the project's actions. Use `npx flos <name>` to run one, or give
several names to run them together. Shared dependencies run once per invocation.

Use `npx flos --plan` to inspect the whole workflow or append `--plan` to a command to
see the steps for the requested actions. The plan shows file paths, reasons for rebuilding
and links to project notes supplied through `guide`. Use `npx flos --affected <file>`
to trace a file to its producer and downstream actions. Both queries load the project
module without running its actions.

Flos reuses a step when its prerequisites are current and every output is at least as
recent as its inputs, its prerequisites' outputs and `flos.project.mjs`. Include any
scripts and configuration files that affect the result in `inputs`. After changing a
tool or environment setting, `--force` rebuilds the requested actions and their dependencies.

Commands marked `interactive` and actions without outputs or source files run each time
they are requested. Set `always` for operations whose main effect is outside the
declared files. A step scheduled to run also schedules its dependents in the plan.

## Plugins

A plugin is a function that creates one or more actions. Import it into `flos.project.mjs`
and assign the returned actions names in the project. The [plugin reference](../plugins/README.md)
describes the functions included with Flos.

Set `title` to describe an action in the project listing. A command can use `collect`
to receive its standard output as bytes on success. Set `interactive` to show a command's
window on Windows. A plugin can resolve its own documentation with a file URL in `guide`.

Image, audio and video outputs are available for preview. Set `preview` to an ordered
list of project files to choose what to show, include a reference image or display a
`.txt` or `.md` file alongside the result. An empty list hides all previews.

## Coding agents

Coding agents can read the project through `npx flos --json`. Adding `--json` to a plan
or execution returns the result for each action under its name. Tool logs go to standard
error. Use `--report <file>` to write the same JSON to disk. A caller running in the
project directory can also import `loadProject`, `plan` and `run` from `@ieunn/flos`.
The [type declarations](../flos.d.ts) describe the returned steps.

To use the [Pi extension](../.pi/extensions/flos.ts), start Pi from the game directory.

```sh
pi -e ./node_modules/@ieunn/flos/.pi/extensions/flos.ts
```

The `/flos` command accepts the same action names and options as the CLI. Use `/flos status`
to see the provider, model and reasoning level active in Pi. When an agent runs an action
through the `flos` tool, the selected images and text enter the conversation.

## OhMyGame

The optional [OhMyGame plugin](../integrations/ohmygame) adds a Flos panel to a project.
With [OhMyGame](https://github.com/WhiteTowerAI/ohmygame) installed, run these commands
in the game directory. Existing OhMyGame projects can skip `omg init`.

```sh
omg init
omg plugin add ./node_modules/@ieunn/flos/integrations/ohmygame --yes
omg open
```

Open the project, choose **+ → Flos** and select **Load workflow**. Select an action to
see its prerequisites and preview its output. **Impact** filters the list by file.
**Add to chat** places the path in the composer. The same commands are available as
`omg flos plan` and `omg flos run <name>`. Both load the project's JavaScript configuration.
Run `omg plugin add` again after updating the plugin.

OhMyGame manages sessions, generation jobs and playtests. For a web game, point the
project's `npm run build` script at the Flos action that produces `dist/index.html`.
The workbench preview and `omg play` can then use the same build. For a native game,
run the project's launch action from the panel or terminal.
