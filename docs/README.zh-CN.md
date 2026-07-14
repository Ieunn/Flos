# Flos 开发指南

[English](README.md) · [仓库首页](../README.zh-CN.md)

本指南系统说明 `Flos.Core` 与 `Flos.Config` 的使用方法。各章可以按顺序阅读，也可以在开发中
作为专题资料查阅。

本文所称“宿主”，指调用 Flos 的应用程序环境。无图形界面进程、服务器、Web 应用、开发工具
和游戏引擎都可以成为宿主。Flos 的编程模型不预设项目从哪一种宿主开始，也不要求项目更换宿主。

## 章节

| 章节 | 内容 |
|---|---|
| [入门](getting-started.zh-CN.md) | 用 Console Pong 构建、启动、执行并释放一个最小运行时 |
| [核心概念](core-concepts.zh-CN.md) | 宿主控制、组合、模块、调度与游戏状态 |
| [运行时与执行](runtime-execution.zh-CN.md) | 生命周期、同步调用、故障、并发与固定步长 |
| [宿主接入](host-integration.zh-CN.md) | 将任意应用循环或回调模型接入 Flos |
| [配置管理](configuration.zh-CN.md) | 验证、暂存并原子发布配置根对象 |
| [公共 API 导航](api-reference.zh-CN.md) | 按职责查找公共类型 |
| [兼容性](compatibility.zh-CN.md) | 目标框架、软件包范围与支持边界 |

首次使用时，建议依次阅读前四章。其余章节可在项目涉及对应主题时查阅。

## 名词与契约

文中的运行时、模块、调度和调用，分别围绕 `GameRuntime`、`ModuleBuilder`、
`ScheduleBuilder<TInput,TOutput>` 与一次 `Run` 执行展开。所有项目都先声明规格、调用 `Build()`，
再用 `GameRuntime.Bind` 取得强类型句柄；规模变化不会产生第二套入口。公共类型和成员使用代码格式
标记。示例里的项目类型只用于说明用法，不属于 Flos 公共 API。

本指南说明编程模型和接入方式。软件包生成的 XML 文档记录每个成员的精确契约，包括参数、
状态、所有权和失败行为。
