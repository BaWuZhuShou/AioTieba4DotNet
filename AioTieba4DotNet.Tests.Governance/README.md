# AioTieba4DotNet.Tests.Governance

本项目检查项目结构、场景发现、环境配置、操作清理、公开 API 基线和[覆盖矩阵](../docs/related/public-api-coverage-matrix.md)。测试项目使用 `net11.0`。

## 只运行离线契约测试

从新检出的仓库运行时，先在仓库根目录构建整个解决方案。场景发现检查会读取 [Online](../AioTieba4DotNet.Tests.Online/README.md) 的编译结果，改动在线测试后也需要重新构建。

```bash
dotnet build AioTieba4DotNet.sln --configuration Release
dotnet test AioTieba4DotNet.Tests.Governance --configuration Release --filter "FullyQualifiedName~.Contracts.&FullyQualifiedName!~ThreadWebSocketOnlineContractTests"
```

保留上述筛选条件。直接运行整个 Governance 项目还会选中 [ThreadWebSocketOnlineContractTests](Contracts/ThreadWebSocketOnlineContractTests.cs) 中两条连接真实服务的 WebSocket 测试，分别验证主题列表和帖子列表读取。

## 在线场景

常规和受限场景直接在 [Online 项目](../AioTieba4DotNet.Tests.Online/README.md) 中运行。用 `--list-tests` 可先查看筛选结果。
