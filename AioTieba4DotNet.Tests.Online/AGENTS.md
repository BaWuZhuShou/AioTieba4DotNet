# 在线场景维护指南

Online 在专用资源上验证公开 API，两个层级都可能真实写入。

## 适用工作

新增或调整 [Safe](Tiers/Safe/Features/) 与 [Restricted](Tiers/Restricted/Features/) 下的独立场景。修改开关、能力或补偿机制先读 [Platform 指南](../AioTieba4DotNet.Tests.Platform/AGENTS.md)。

## 先读文件

- 先按[覆盖矩阵](../docs/related/public-api-coverage-matrix.md)确认层级、专用资源和可用标签，再从[元数据定义](../AioTieba4DotNet.Tests.Platform/Contracts/OnlineTestMetadata.cs)选取 Feature、Tier 与 Api。暂缓验证的接口不能声明已有直接在线覆盖。
- [项目文件](AioTieba4DotNet.Tests.Online.csproj)只在筛选为空时默认选 Safe。按 [README](README.md) 组合 Tier 和 Api。仅按接口、方法名筛选或从 IDE 全部运行，可能选中 Restricted。

## 修改边界

- 继承对应的 `OnlineSafeExecutionTestBase` 或 `OnlineRestrictedExecutionTestBase`，走统一执行检查。真实执行需单独授权，进程开关 `TIEBA_ONLINE_ENABLED` 精确为 `1` 才加载配置。受限操作还需 `restricted.optIn`、专用账号、权限和资源。无法确认前提时标记 `Inconclusive`。
- 保留[程序集串行执行](Properties/AssemblyInfo.cs)。每条场景独立准备、断言和恢复，不依赖顺序或上条结果。先声明客户端，再声明异步补偿作用域。可逆写入成功后立即登记恢复，确保异常退出时也先清理再释放客户端。审计失败或遗留资源须使该用例失败。
- [私信场景](Tiers/Safe/Features/Messaging/Scenarios/MessagingScenarioTests.cs)的补偿通知仍会留下原消息。主题推荐消耗不可恢复的真实配额。执行前须确认授权覆盖这些后果。

## 最小验证

保持开关关闭，只用 README 的 `--list-tests` 分别列出 Safe、Restricted 和目标接口，再运行[完整 Governance](../AioTieba4DotNet.Tests.Governance/README.md)核对发现结果和矩阵。列举与跳过都不能证明实网成功。

## 禁止事项

不将开关或筛选视作授权。不并发复用账号、不借用公共资源、不清理其他用例或用户的数据，不用补偿通知冒充撤回。
