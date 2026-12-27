# AioTieba4DotNet.Tests.Governance

本项目检查项目结构、场景发现、环境配置、操作清理、公开 API 基线和[覆盖矩阵](../docs/related/public-api-coverage-matrix.md)。测试项目使用 `net11.0`。

## 运行离线契约测试

在仓库根目录运行以下命令。构建 Governance 时会一并构建同一配置的 [Online](../AioTieba4DotNet.Tests.Online/README.md)。Governance 从构建生成的 `online-target.txt` 读取程序集路径，只检查场景元数据，不执行在线用例。

```bash
dotnet test AioTieba4DotNet.Tests.Governance --configuration Release
```

加上 `--no-build` 会复用已有产物。切换配置或更改场景后，请先用上面的命令重新构建并验证。

## 在线场景

常规和受限场景直接在 [Online 项目](../AioTieba4DotNet.Tests.Online/README.md) 中运行。用 `--list-tests` 可先查看筛选结果。
