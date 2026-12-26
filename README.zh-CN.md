# Flos

[English](README.md) · [开发指南](docs/README.zh-CN.md)

Flos 是一套轻量的游戏开发工具，用于将项目已有的命令和脚本组织成开发者与编程 Agent
共用的工作流。

项目在 `flos.project.mjs` 中定义动作及其依赖关系。每个动作执行一条命令或一个函数。
启动或打包游戏时，Flos 会按照依赖顺序准备所需的数据和资源。

## 快速开始

安装 [Node.js](https://nodejs.org/) 24.4 或更高版本，在游戏项目的根目录打开终端。

```sh
npm install --save-dev github:Ieunn/Flos
npx flos init
```

先为第一个动作取名，再输入你平时在这个目录里使用的一条命令。Flos 会将这个动作写入
`flos.project.mjs`。运行终端最后显示的命令，就能执行刚才定义的动作。

在项目根目录执行 `npx flos` 可以查看已有的动作。后续可以直接在同一份文件里添加动作、
声明依赖关系。将这份文件随游戏代码一起提交，团队成员就能使用相同的制作流程。

## 文档

[Flos 开发指南](docs/README.zh-CN.md)介绍项目配置、动作执行和编程 Agent 的接入方式。
[插件参考](plugins/README.zh-CN.md)介绍如何在项目中使用制作工具和游戏引擎。

## 许可证

Flos 使用 [MIT 许可证](LICENSE)。
