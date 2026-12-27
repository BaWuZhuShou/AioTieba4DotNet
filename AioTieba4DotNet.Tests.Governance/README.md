# AioTieba4DotNet.Tests.Governance

本项目负责有序在线套件和离线契约测试，检查测试项目结构、场景发现、环境配置、操作清理和公开 API 覆盖情况。

## 选择在线套件

在仓库根目录用 `dotnet test` 显式选择一个套件。MSTest 根据 `TestCategory` 选择入口，[OrderedSuiteHost](Execution/OrderedSuiteHost.cs) 按顺序执行 Online 项目的场景。某一阶段失败时，后续阶段会跳过。

常规验证选择 `Suite:SafeOrdered`，依次运行第 1 至 6 阶段。该套件包含写入和清理操作。

```bash
dotnet test AioTieba4DotNet.Tests.Governance --configuration Release --filter "TestCategory=Suite:SafeOrdered" -p:CollectCoverage=false
```

需要验证受限吧务和管理操作时，先配置专用账号、测试资源和 `restricted.optIn`，再显式选择第 7、8 阶段。

```bash
dotnet test AioTieba4DotNet.Tests.Governance --configuration Release --filter "TestCategory=Suite:RestrictedOrdered" -p:CollectCoverage=false
```

## 只查看套件入口

以下命令只列出匹配的测试，不执行在线操作。也可以在上面任一命令末尾加上 `--list-tests`，确认该筛选条件会选中哪个入口。

```bash
dotnet test AioTieba4DotNet.Tests.Governance --configuration Release --filter "TestCategory~Suite:" --list-tests
```

阶段顺序见 [OnlineSuiteExecutionContract](Contracts/OnlineSuiteExecutionContract.cs)。单个接口可用的筛选条件见[公开 API 覆盖矩阵](../docs/related/public-api-coverage-matrix.md)，上游映射见[对齐台账](../docs/related/parity.md)。
