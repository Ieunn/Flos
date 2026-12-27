# Flos

[English](README.md) · [开发指南](docs/README.zh-CN.md)

Flos 是一套轻量的游戏开发工具，用于将项目已有的命令和脚本组织成开发者与编程 Agent
共用的工作流。

在 `flos.project.mjs` 中写下每个动作读取和生成的文件。Flos 根据文件路径推导依赖，
确定启动游戏前需要准备哪些资源、哪些产物可以复用，以及修改文件后会影响哪些构建。

工作流随游戏代码一起维护，可以从终端、[Pi](docs/README.zh-CN.md#编程-agent)
或 [OhMyGame 工作台](docs/README.zh-CN.md#ohmygame)运行。

## 快速开始

安装 [Node.js](https://nodejs.org/) 24.4 或更高版本，在游戏项目的根目录打开终端。

```sh
npm install --save-dev github:Ieunn/Flos
npx flos init
```

先为第一个动作取名，再输入你平时在这个目录里使用的一条命令。Flos 会将这个动作写入
`flos.project.mjs`。运行终端最后显示的命令，就能执行刚才定义的动作。

运行 `npx flos` 查看项目中的动作。打开 `flos.project.mjs`，将命令读取的文件写入 `inputs`，
生成的文件写入 `outputs`。运行 `npx flos --plan`，查看下一次构建会执行哪些动作及其原因。

## 文档

[Flos 开发指南](docs/README.zh-CN.md)介绍文件依赖、动作分组和工作台接入。
[插件参考](plugins/README.zh-CN.md)介绍如何在项目中使用 Luban、Blender、Godot 和 Unreal Engine。

## 许可证

Flos 使用 [MIT 许可证](LICENSE)。
