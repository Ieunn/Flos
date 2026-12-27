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
`--`, followed by any additional `args`. List textures and other source files in `inputs`
to track changes to them. Set `BLENDER` to select the executable.

## Godot

[`godot.mjs`](godot.mjs) exports `godot`. Set `project` to the directory containing
`project.godot`. Use `needs` for actions that prepare resources and `inputs` for the
project's source files.

Register the returned import action as `import`. The `play`, `preview` and `movie` actions
share that step. Set `scene` to a `res://` path to launch a particular scene for play
and PNG capture with `preview(output, ...args)`. Both default to the project's main scene.

Use `movie({ scene, output, fps, frames })` to record a scene for a fixed number of
frames. Choose a file extension supported by [Godot's movie writer](https://docs.godotengine.org/en/stable/tutorials/animation/creating_movies.html).

`pack(preset, output)` creates a resource pack. `release(preset, output, files)` exports
the game using the named preset. List any additional files produced by the export in
the optional `files` array. Set `GODOT` to select the editor or pass `executable` when
a particular target needs a different build.

## Unreal Engine

[`unreal.mjs`](unreal.mjs) exports `unrealImport`. Set `project` to the `.uproject` file,
`file` to the source asset and `folder` to the destination in the Content Browser.
The project uses the Python Editor Script Plugin. The import replaces matching assets and
writes the returned object paths as JSON to `report`. Set `UE_EDITOR` to select the
command-line editor.
