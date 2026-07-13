# 兼容性

[开发指南](README.zh-CN.md) · [English](compatibility.md)

兼容性声明对应具体 Flos 发布产物。目标框架本身不能证明某个引擎、平台、部署方式或提前编译工具链
已经获得支持。

## Flos 0.1 发布产物

| 发布产物 | 目标框架 | 运行时依赖 |
|---|---|---|
| `Flos.Core` | .NET Standard 2.1 | 无 |
| `Flos.Config` | .NET Standard 2.1 | 无，且不依赖 Core |

仓库使用的构建 SDK 由 `global.json` 单独选择。引用已编译软件包的项目不会继承仓库 SDK 或源码
语言版本。

每个软件包包含独立 README 与 XML API 文档。打包过程还会生成带可移植 PDB 的 `.snupkg`，PDB
记录对应仓库提交的 Source Link 信息。两个主软件包在 .NET Standard 2.1 下均保持空依赖组。

## 宿主兼容性

Core 不依赖具体宿主。能够使用其目标框架，并遵守生命周期、线程和同步执行契约的环境可以调用
Core。应用程序仍需在所选环境中直接验证这些条件。

Flos 0.1 不发布 Unity、Godot 或其他引擎的正式桥接，因此不声明引擎版本范围。后续
`Flos.Hosting.*` 软件包需要独立确定公共 API、分发方式、最低与当前版本矩阵、编辑器与最终程序
覆盖范围、脚本后端与目标平台覆盖范围和关闭验证，完成这些工作后才能声明支持范围。

0.1 也不对浏览器或 WASM 部署、裁剪和 NativeAOT 作通用兼容性声明。即使相关工具链接受
.NET Standard 引用，仍需要直接验证运行行为。

## 版本规则

0.1 属于 1.0 之前的版本。后续早期版本可能包含破坏性变更，发布时应明确记录。软件包源码中的
`PublicAPI.Shipped.txt` 是供源码审查使用的接口清单，当前项目没有使用分析器自动比较该文件。
打包期间会运行 SDK package validation；产生首个稳定发布基线后，应将其版本设为兼容性比较
目标。这两项机制都不构成 0.x 版本的 1.0 稳定性承诺。

## 构建已声明源码范围

```sh
dotnet restore Flos.slnx
dotnet build Flos.slnx -c Release --no-restore
dotnet pack Flos.slnx -c Release --no-build
```

公开解决方案只包含上表列出的两个发布产物。
