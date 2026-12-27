# 离线测试维护指南

Governance 在本地验证产品行为、公开契约、在线场景发现和仓库规则。

## 适用工作

- [Behavior](Behavior/) 按业务或运行时职责放交互测试，包括生成器、并发和资源释放。
- [Contracts](Contracts/) 保护公开元数据、既定协议差异、项目结构、场景标签和环境约束。
- [Support](Support/) 放可复用的离线辅助代码，如 [ControlledHttpHandler](Support/ControlledHttpHandler.cs)。仅一个业务组需要的替身就近放置。

## 先读文件

[项目文件](AioTieba4DotNet.Tests.Governance.csproj)构建同配置的 Online 和两个目标的库。[ScenarioAssembly](Contracts/ScenarioAssembly.cs) 根据 `online-target.txt` 校验程序集，[场景发现](Contracts/DiscoverableOnlineTestApiCategoryContract.cs)收集类和方法标签，通过[矩阵契约](Contracts/PublicApiCoverageMatrixContract.cs)核对[公开 API 覆盖矩阵](../docs/related/public-api-coverage-matrix.md)。这里只检查场景元数据。

## 修改边界

- 重构前保留公开快照和现有行为样例。用合成输入、内存传输和受控任务断言请求、返回、异常、取消、状态及调用顺序。为失败或无效输入补负例，确认会在预期位置失败。
- [公开基线测试](Contracts/PublicApiBaselineContractTests.cs)按 `library-targets.txt` 读取两个不同的库输出，各自与同一份[只读快照](Contracts/Baselines/README.md)比较。缺文件、目标混用或依赖错误应失败。契约变更须独立审阅。
- 保持[吧群前置校验](Behavior/Messages/ChatroomFlowTests.cs)在建立 TCP 连接前拒绝缺少本人资料或 SampleId 的请求。正常发送用内存替身。

## 最小验证

干净检出按 [README](README.md) 直接运行 Governance。迭代可按类筛选，交付前跑完整离线集并检查执行数。涉及手写库或生成器时，按[覆盖复核步骤](README.md#采集和复核覆盖率)核对同次 XML 和 JSON。[仓库门槛](../Directory.Build.targets)按库与生成器的手写代码合计行、分支各 100% 判定，测试通过、报告有效、达到门槛分别说明。

## 禁止事项

不连接真实服务、不读账号、不执行 Online 用例、不自动更新快照。不用日志或仅未抛异常代替行为断言，不以跳过、扩大排除或替换目标文件消除失败。
