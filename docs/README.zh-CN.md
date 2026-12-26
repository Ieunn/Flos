# Flos 开发指南

[English](README.md) · [仓库首页](../README.zh-CN.md) · [插件参考](../plugins/README.zh-CN.md)

## 项目配置

在平时运行项目命令的目录中执行 [`npx flos init`](../README.zh-CN.md#快速开始)。
生成的 `flos.project.mjs` 是一个 JavaScript 模块，默认导出一个以动作名为键、
以[动作定义](../flos.d.ts)为值的对象。

动作名就是在命令行中使用的名称。`command` 可以直接填写一条 Shell 命令，也可以用
数组依次给出可执行文件和参数。用 JavaScript 实现的操作可以写成 `run` 函数。
Flos 会等函数执行完毕再开始下一个动作。

文件路径相对于项目根目录。本机的工具路径可以写入 `.flos.env`。Flos 在读取项目配置
前加载这个文件，终端中已经设置的环境变量优先。

## 执行动作

运行 `npx flos` 查看项目中的动作，运行 `npx flos <名称>` 执行指定动作。将需要先完成的
动作名写入 `needs`。一次请求多个动作时，它们共有的依赖只会执行一次。

在命令末尾加上 `--plan` 可以查看执行顺序。动作通过 `inputs` 和 `outputs` 分别声明
读取和生成的文件。执行计划会列出这些路径。若动作通过 `guide` 关联了项目说明，
计划中也会显示对应的位置。

同时声明了输入和输出且没有前置依赖的动作可以复用已有产物。当所有产物的修改时间
都不早于源文件和项目配置时，Flos 会跳过这个动作。升级外部工具后，可以用 `--force`
重新执行。

## 插件

插件是一个返回单个动作或一组动作的函数。在 `flos.project.mjs` 中导入插件，给返回的
动作取名，就能把它们纳入项目的制作流程。[插件参考](../plugins/README.zh-CN.md)介绍了
Flos 自带的插件。

`title` 用于在项目中显示动作说明。命令成功后，`collect` 可以接收标准输出的原始字节。
在 Windows 上，设置 `interactive` 可以显示命令的窗口。插件还可以用本地文件 URL 将
`guide` 指向随插件分发的文档。

## 编程 Agent

编程 Agent 可以通过 `npx flos --json` 读取项目。查看计划或执行动作时加上 `--json`，
Flos 会按动作名返回结果，工具日志写入标准错误。

使用 [Pi 扩展](../.pi/extensions/flos.ts)时，在游戏项目根目录启动 Pi。

```sh
pi -e ./node_modules/@ieunn/flos/.pi/extensions/flos.ts
```

`/flos` 命令接受与命令行相同的动作名和选项。Agent 调用 `flos` 工具时，还能直接看到
目标动作生成的 PNG 图像。`/flos status` 显示 Pi 当前使用的服务商、模型和推理强度。
