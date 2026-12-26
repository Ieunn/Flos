# Flos Plugins

[简体中文](README.zh-CN.md) · [Guidebook](../docs/README.md)

The modules in `@ieunn/flos/plugins/` export functions that create project actions. Import
the functions you use in `flos.project.mjs`. Paths to the tools can be set in `.flos.env`.

## Luban

[`luban.mjs`](luban.mjs) exports `luban`. Pass the configuration path in `conf`, the build
target in `target`, and the source files in `definitions` and `sources`. The returned
`schema` action writes the table definitions to the path given by `schema`. The default
is `.flos/schema.json`.

The `data` action generates the selected data and code. Each output group, `data` or
`code`, declares a format (`format`), a destination (`dir`) and the files to publish
(`files`). Additional Luban arguments go in `args`. Flos copies the declared files into
the project when generation completes successfully.

Set `LUBAN_DLL` and `LUBAN_AGENT_DLL` to the respective DLL paths. By default, Flos looks
under `.tools/Luban` and `.tools/Luban.Agent`.

## Assets

[`local.mjs`](local.mjs) exports `localAsset(source, output)` to copy an asset into the
project. [`blender.mjs`](blender.mjs) exports `blender` to run a Python `script` in
Blender. The script receives the `recipe` and `output` paths after the argument separator
`--`. Set `BLENDER` to select the executable.

## Godot

[`godot.mjs`](godot.mjs) exports `godot`. Set `project` to the directory containing
`project.godot`. Use `needs` for actions that prepare resources and `inputs` for the
project's source files.

Register the returned import action as `import`. Both `play` and `preview(output, ...args)`
use this action. The preview runs the main scene and captures it to a PNG.
`pack(preset, output)` exports a resource pack using the named export preset. Set `GODOT` to select
the executable.

## Unreal Engine

[`unreal.mjs`](unreal.mjs) exports `unrealImport`. Set `project` to the `.uproject` file,
`file` to the source asset and `folder` to the destination in the Content Browser.
The project uses the Python Editor Script Plugin. The import replaces matching assets and
writes the returned object paths as JSON to `report`. Set `UE_EDITOR` to select the
command-line editor.
