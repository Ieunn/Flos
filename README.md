# Flos

[简体中文](README.zh-CN.md) · [Guidebook](docs/README.md)

Flos is a local game development workbench. Bring your build commands and production
tools into one project, then use the same workflow from Flos Studio, a terminal or a
coding agent.

[Flos Studio](docs/studio.md) opens on your game. Edit production settings, preview the
result and play the latest web build. Choose open-source frameworks for your project
and keep the selected revisions alongside the source.

Describe actions in `flos.project.mjs` and Flos will infer their dependencies from the
files they read and write. Studio can also [use an existing build system](docs/studio.md#build-drivers).

## Quick start

Install [Node.js](https://nodejs.org/) 24.4 or later and open a terminal in the root of
your game project.

```sh
npm install --save-dev github:Ieunn/Flos
npx flos init
```

Name the first action and enter a command you already use in this directory. Flos saves
the action in `flos.project.mjs`. Start the workbench from the same directory.

```sh
npx flos studio
```

Open **Workflow** to run the action. In `flos.project.mjs`, add the files it reads to
`inputs` and the files it creates to `outputs`. Refresh Studio to see the build plan.
Use **Connect settings** to edit a JSON input and **Project settings** to choose the
actions and previews on the overview.

## Documentation

The [Flos Guidebook](docs/README.md) covers dependencies, action groups, [coding agents](docs/README.md#coding-agents)
and [OhMyGame](docs/README.md#ohmygame). The [plugin reference](plugins/README.md) describes
how to use Luban, Blender, Godot and Unreal Engine in your project.

## License

Flos is available under the [MIT License](LICENSE).
