# Flos

[English](README.md) · [开发指南](docs/README.zh-CN.md)

Flos 是一款在本地运行的游戏开发工作台。将已有的构建命令和制作工具接入项目，
就能在 Flos Studio、终端和编程 Agent 中使用同一套工作流。

打开 [Flos Studio](docs/studio.zh-CN.md)，直接调整制作参数、预览产物、试玩最新的
网页构建。还可以为工程选择开源框架，将选定的版本随源码一起维护。

在 `flos.project.mjs` 中描述动作，Flos 会根据每个动作读取和生成的文件推导依赖。
Studio 也可以[接入已有的构建系统](docs/studio.zh-CN.md#构建驱动)。

## 快速开始

安装 [Node.js](https://nodejs.org/) 24.4 或更高版本，在游戏项目的根目录打开终端。

```sh
npm install --save-dev github:Ieunn/Flos
npx flos init
```

为第一个动作取名，输入平时在这个目录里使用的一条命令。Flos 会将动作写入
`flos.project.mjs`。在同一目录启动工作台。

```sh
npx flos studio
```

打开**制作流程**执行动作。在 `flos.project.mjs` 中将动作读取的文件写入 `inputs`，
生成的文件写入 `outputs`，刷新工作台即可查看构建计划。通过**接入配置**编辑 JSON 输入，
在**项目设置**里选择首页展示的动作和预览。

## 文档

[Flos 开发指南](docs/README.zh-CN.md)介绍文件依赖、动作分组、[编程 Agent](docs/README.zh-CN.md#编程-agent)
和 [OhMyGame](docs/README.zh-CN.md#ohmygame) 接入。
[插件参考](plugins/README.zh-CN.md)介绍如何在项目中使用 Luban、Blender、Godot 和 Unreal Engine。

## 许可证

Flos 使用 [MIT 许可证](LICENSE)。
