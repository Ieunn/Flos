# Flos

[English](README.md) · [开发指南](docs/README.zh-CN.md)

Flos 是一个用于组织 C# 游戏逻辑的轻量基础库，由应用程序控制其执行时机与运行环境。

宿主可以是无图形界面进程、专用服务器、Web 应用、自定义工具或游戏引擎。项目可以长期使用
同一种宿主，也可以在需要时接入其他宿主。Flos 提供可复用的运行时与执行契约，不预设项目的
开发和部署路径。

> **当前状态：** Flos 0.1 正在开发，发布范围仅包含 `Flos.Core` 与 `Flos.Config`。
> 1.0 发布前，公共 API 仍可能调整。

## 主要能力

- 应用程序继续控制主循环、时钟、线程、输入、表现层和平台生命周期。
- 强类型同步调度在执行前编译显式依赖图。
- 模块提供有序启动、失败回滚、关闭流程和明确的资源所有权。
- 有界收件箱负责将离散结果从多个生产者交给单一消费者，容量不会无限增长。
- 固定步长运算不附带主循环或时钟。
- 配置候选值可以并发验证和暂存，并通过原子操作发布。
- 两个 0.1 软件包均以 .NET Standard 2.1 为目标框架，没有第三方运行时依赖。

## 软件包

| 软件包 | 用途 |
|---|---|
| `Flos.Core` | 运行时组合、生命周期、强类型执行图、有界交接、固定步长运算和运行时故障报告 |
| `Flos.Config` | 强类型配置根的独立验证、暂存与原子发布 |

`Flos.Config` 不依赖 `Flos.Core`。

## 快速开始

下列程序构建一个调度，启动其运行时，执行一次调度，并读取已经完成的输出。

```csharp
using System;
using Flos;

var builder = new RuntimeBuilder();
ScheduleBuilder<int, int> score = builder.Schedule<int, int>("score");

score.Step("score.validate", static (in int value) =>
{
    if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
});
score.SetOutput(static (in int value) => checked(value * 2));

GameRuntime runtime = builder.Build();
ScheduleHandle<int, int> handle = runtime.GetHandle(score);

try
{
    await runtime.StartAsync();

    RunResult<int> result = handle.Run(3);
    if (result.TryGetOutput(out int output))
    {
        Console.WriteLine(output);
    }
    else if (result.TryGetFault(out RuntimeFault? fault))
    {
        Console.Error.WriteLine(fault.Exception);
    }
}
finally
{
    await runtime.DisposeAsync();
}
```

宿主调用 `Run`，Flos 不会安装或驱动主循环。调度节点使用 `ScheduleStep<TInput>`；其只读
`in` 参数使 C# 编译器直接拒绝异步实现。长时间工作由 `ModuleOperations` 或宿主设施承载，完成后
可将不可变结果写入 `BoundedInbox<T>`，由后续调用读取。

## 文档

[Flos 开发指南](docs/README.zh-CN.md)中系统说明编程模型、运行时生命周期、调度执行、宿主接入、
配置管理、公共 API 和兼容性策略。

每个软件包都会生成公共 XML 文档，其中记录可调用成员的契约。

## 构建

仓库通过 `global.json` 固定 .NET SDK 版本。

```sh
dotnet restore Flos.slnx
dotnet build Flos.slnx -c Release --no-restore
```

0.1 解决方案只包含 `Flos.Core` 与 `Flos.Config`。

## 范围

Flos 为项目代码提供基础能力。渲染、物理、音频、网络、持久化、序列化、依赖注入和引擎对象
模型由项目或宿主负责。后续可以通过独立软件包提供引擎桥接，同时保持 Core 不依赖具体引擎。

## 许可证

Flos 使用 [MIT 许可证](LICENSE)。
