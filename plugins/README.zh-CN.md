# Flos 插件

[English](README.md) · [开发指南](../docs/README.zh-CN.md)

`@ieunn/flos/plugins/` 下的模块导出用于创建项目动作的函数。在 `flos.project.mjs` 中
按需导入这些函数。本机工具路径可以写在 `.flos.env` 中。

## Luban

[`luban.mjs`](luban.mjs) 导出 `luban` 函数。`conf` 指定配置文件，`target` 指定生成目标，
`definitions` 和 `sources` 分别列出定义文件和数据源文件。返回的 `schema` 动作将表定义
写入 `schema` 指定的路径，默认为 `.flos/schema.json`。

`data` 动作负责生成配置数据和代码。`data` 和 `code` 两组输出分别通过 `format`、`dir`
和 `files` 指定格式、目标目录和文件名。额外的 Luban 参数写入 `args`。生成成功后，
Flos 将声明的文件复制到项目中。

`LUBAN_DLL` 和 `LUBAN_AGENT_DLL` 分别指定两个工具的 DLL 路径，默认在 `.tools/Luban`
和 `.tools/Luban.Agent` 中查找。

## 资源

[`local.mjs`](local.mjs) 导出的 `localAsset(source, output)` 用于将已有资源复制到项目中。
[`blender.mjs`](blender.mjs) 导出的 `blender` 函数通过 Blender 运行 `script` 指定的
Python 脚本。脚本从参数分隔符 `--` 之后依次读取 `recipe` 和 `output` 路径，以及 `args`
提供的额外参数。将贴图等源文件列入 `inputs`，Flos 就能跟踪它们的变化。`BLENDER`
指定可执行文件。

## Godot

[`godot.mjs`](godot.mjs) 导出 `godot` 函数。`project` 指向包含 `project.godot` 的目录。
`needs` 声明准备资源所需的动作，`inputs` 列出工程源文件。

将返回的导入动作命名为 `import`。`play`、`preview` 和 `movie` 共用这一步。
`play` 和 `preview(output, ...args)` 默认运行主场景，也可以将 `scene` 设为 `res://`
路径来指定试玩和 PNG 截图使用的场景。

`movie({ scene, output, fps, frames })` 按指定帧率和帧数录制场景。文件扩展名应选用
[Godot 影片写入器](https://docs.godotengine.org/en/stable/tutorials/animation/creating_movies.html)支持的格式。

`pack(preset, output)` 生成资源包。`release(preset, output, files)` 按指定预设导出游戏。
导出时生成的其他文件可以列入可选的 `files` 数组。`GODOT` 指定编辑器路径。
某个目标需要使用另一套编辑器时，可以单独传入 `executable`。

## Unreal Engine

[`unreal.mjs`](unreal.mjs) 导出 `unrealImport` 函数。`project` 指向 `.uproject` 文件，
`file` 指向源资产，`folder` 指定内容浏览器中的目标目录。工程需要启用 Python Editor
Script Plugin。导入时会替换同名资产，返回的对象路径以 JSON 格式写入 `report`。
`UE_EDITOR` 指定命令行编辑器。
