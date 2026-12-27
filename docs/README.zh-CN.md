# Flos 开发指南

[English](README.md) · [仓库首页](../README.zh-CN.md) · [Flos Studio](studio.zh-CN.md) · [插件参考](../plugins/README.zh-CN.md)

## 项目配置

在平时运行项目命令的目录中执行 [`npx flos init`](../README.zh-CN.md#快速开始)。
生成的 `flos.project.mjs` 是一个 JavaScript 模块，默认导出一个以动作名为键、
以[动作定义](../flos.d.ts)为值的对象。

动作名就是在命令行中使用的名称。`command` 可以直接填写一条 Shell 命令，也可以用
数组依次给出可执行文件和参数。用 JavaScript 实现的操作可以写成 `run` 函数。
Flos 会等函数执行完毕再开始下一个动作。

文件路径相对于项目根目录。本机的工具路径可以写入 `.flos.env`。Flos 在读取项目配置
前加载这个文件，终端中已经设置的环境变量优先。

## 依赖关系

在 `inputs` 中列出动作读取的文件，在 `outputs` 中列出生成的文件。另一个动作读取这些
产物时，Flos 会先执行生成它们的动作。每个文件由一个动作生成。没有文件传递的前置操作，
比如让编辑器导入资源，可以通过 `needs` 指定动作名。

项目变大后，可以将相关动作放在独立的模块里。从 `@ieunn/flos` 导入 `group`，将
`group(prefix, actions)` 的返回值展开到项目中，动作名就会带上以点分隔的前缀。
`needs` 对组内动作的引用会加上相同的前缀，组外动作名和文件路径保持原样。

## 执行动作

运行 `npx flos` 查看项目中的动作，运行 `npx flos <名称>` 执行指定动作。一次给出多个
动作名时，它们共有的依赖只会执行一次。

运行 `npx flos --plan` 查看整个工作流，也可以在动作名后加上 `--plan`，只看这次执行
涉及的步骤。计划会列出文件路径、重新构建的原因和 `guide` 关联的项目说明。
运行 `npx flos --affected <文件>` 可以追踪生成该文件的动作及其下游。两种查询
都会加载项目模块，查询期间不会执行其中的动作。

当前置动作都已是最新，且所有产物的修改时间都不早于输入文件、前置动作的产物和
`flos.project.mjs` 时，Flos 会复用这些产物。影响结果的脚本与配置文件也应列入
`inputs`。更新外部工具或环境变量后，可以用 `--force` 连同依赖一起重新构建。

标有 `interactive` 的命令、没有输出或没有来源文件的动作每次都会执行。对于主要效果
发生在声明文件之外的操作，可以设置 `always`。计划中需要重新执行的步骤会带动下游
步骤一起执行。

## 插件

插件是一个返回单个动作或一组动作的函数。在 `flos.project.mjs` 中导入插件，给返回的
动作取名，就能把它们纳入项目的制作流程。[插件参考](../plugins/README.zh-CN.md)介绍了
Flos 自带的插件。

`title` 用于在项目中显示动作说明。命令成功后，`collect` 可以接收标准输出的原始字节。
在 Windows 上，设置 `interactive` 可以显示命令的窗口。插件还可以用本地文件 URL 将
`guide` 指向随插件分发的文档。

图像、音频和视频产物默认可供预览。通过 `preview` 依次指定希望展示的项目文件，
还可以将参考图、`.txt` 或 `.md` 文件与结果放在一起。传入空数组可以关闭预览。

## 编程 Agent

编程 Agent 可以通过 `npx flos --json` 读取项目。查看计划或执行动作时加上 `--json`，
Flos 会按动作名返回结果，工具日志写入标准错误。使用 `--report <文件>` 可以把同一份
JSON 写入文件。运行在项目目录中的程序也可以从 `@ieunn/flos` 导入 `loadProject`、
`plan` 和 `run`。返回的步骤见[类型声明](../flos.d.ts)。

使用 [Pi 扩展](../.pi/extensions/flos.ts)时，在游戏项目根目录启动 Pi。

```sh
pi -e ./node_modules/@ieunn/flos/.pi/extensions/flos.ts
```

`/flos` 命令接受与命令行相同的动作名和选项。`/flos status` 显示 Pi 当前使用的服务商、
模型和推理强度。Agent 通过 `flos` 工具执行动作时，选定的图像和文本会进入当前对话。

## OhMyGame

可选的 [OhMyGame 插件](../integrations/ohmygame)为项目添加 Flos 面板。安装
[OhMyGame](https://github.com/WhiteTowerAI/ohmygame) 后，在游戏目录中运行以下命令。
已有 OhMyGame 项目可以跳过 `omg init`。

```sh
omg init
omg plugin add ./node_modules/@ieunn/flos/integrations/ohmygame --yes
omg open
```

打开项目，在 **+** 菜单中选择 **Flos**，点击**加载工作流**。选择动作即可查看它的
前置依赖和产物预览。点击**影响范围**可以按文件筛选动作，点击**加入对话**会将
文件路径放入输入框。命令行中也可以使用 `omg flos plan` 和 `omg flos run <名称>`。
两者都会加载项目的 JavaScript 配置。更新插件后，重新执行上面的 `omg plugin add` 命令。

会话、生成任务和试玩由 OhMyGame 管理。开发网页游戏时，让项目的 `npm run build`
脚本调用生成 `dist/index.html` 的 Flos 动作，工作台预览和 `omg play` 就能使用同一份
构建。原生游戏可以在面板或终端里直接执行项目的启动动作。
