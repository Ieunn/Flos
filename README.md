# Flos

[简体中文](README.zh-CN.md) · [Guidebook](docs/README.md)

Flos is a lightweight harness for game development. It brings a project's existing commands
and scripts into a workflow that developers and coding agents can share.

Describe the files each action reads and produces in `flos.project.mjs`. Flos uses those
paths to work out what to run before you launch the game, which assets it can reuse and
which builds a change will affect.

The same workflow runs from the terminal, [Pi](docs/README.md#coding-agents) and the
[OhMyGame workbench](docs/README.md#ohmygame). It lives alongside your game.

## Quick start

Install [Node.js](https://nodejs.org/) 24.4 or later and open a terminal in the root of
your game project.

```sh
npm install --save-dev github:Ieunn/Flos
npx flos init
```

Choose a name for your first action. At the second prompt, enter a command you already use
in this directory. Flos writes the action to `flos.project.mjs` and prints the command to
run it.

Run `npx flos` to list the project's actions. Open `flos.project.mjs` and add the files
your command reads to `inputs` and the files it creates to `outputs`. Run `npx flos --plan`
to see what would run next and why.

## Documentation

The [Flos Guidebook](docs/README.md) covers dependencies, action groups and workbench
integration. The [plugin reference](plugins/README.md) describes how to use Luban, Blender,
Godot and Unreal Engine in your project.

## License

Flos is available under the [MIT License](LICENSE).
