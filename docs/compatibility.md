# Compatibility

[Guidebook](README.md) · [简体中文](compatibility.zh-CN.md)

Compatibility claims are attached to a specific Flos artifact. A target framework alone does not
establish support for an engine, platform, deployment model, or ahead-of-time compiler.

## Flos 0.1 artifacts

| Artifact | Target framework | Runtime dependencies |
|---|---|---|
| `Flos.Core` | .NET Standard 2.1 | None |
| `Flos.Config` | .NET Standard 2.1 | None; no dependency on Core |

The repository build SDK is selected separately in `global.json`. Consumers of compiled packages
do not inherit the repository SDK or source-language setting.

## Host compatibility

Core has no dependency on a specific host and can be called by any environment that can consume
its target framework and honor its lifecycle, threading, and synchronous-execution contracts.
Applications remain responsible for verifying those conditions in their chosen environment.

Flos 0.1 publishes no official Unity, Godot, or other engine bridge and therefore declares no engine
version range. A future `Flos.Hosting.*` artifact needs its own public API, distribution method,
minimum and current version matrix, editor and player coverage, backend coverage, and teardown
evidence before it can make a support claim.

The 0.1 scope also makes no general compatibility claim for browser/WASM deployment, trimming, or
NativeAOT. These environments require direct validation even when their toolchain accepts a .NET
Standard reference.

## Versioning

The 0.1 line is pre-1.0. Breaking changes may occur in a later pre-1.0 release and should be stated
explicitly in that release. Public API baselines in the package source prevent accidental surface
changes during development; they do not create a 1.0 stability promise.

## Build the declared source scope

```sh
dotnet restore Flos.slnx
dotnet build Flos.slnx -c Release --no-restore
```

The public solution contains only the two artifacts listed above.
