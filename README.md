# Flos

[简体中文](README.zh-CN.md) · [Guidebook](docs/README.md)

Flos is a lightweight harness for game development. It brings a project's existing commands
and scripts into a workflow that developers and coding agents can share.

A project defines actions and their dependencies in `flos.project.mjs`. Each action runs a
command or a function. When you launch the game or create a build, Flos runs the actions
that prepare the required data and assets in dependency order.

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

Run `npx flos` to list the actions available in the project. You can add more actions and
define their dependencies in the same file. Commit it alongside your game so that everyone
working on the project can use the same workflow.

## Documentation

The [Flos Guidebook](docs/README.md) covers project files, action execution and integration
with coding agents. The [plugin reference](plugins/README.md) describes how to connect
authoring tools and game engines to a project.

## License

Flos is available under the [MIT License](LICENSE).
