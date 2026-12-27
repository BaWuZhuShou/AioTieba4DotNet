# 共享测试设施维护指南

Platform 提供场景执行基类、配置读取、能力检查、补偿审计和仓库路径工具。

## 适用工作

修改两个测试项目共享的设施或[环境模板](README.md)时读这里。具体场景放在 [Online](../AioTieba4DotNet.Tests.Online/AGENTS.md)，离线断言放在 [Governance](../AioTieba4DotNet.Tests.Governance/AGENTS.md)。

## 先读文件

1. [执行基类](Execution/OnlineExecutionTestBase.cs)在每条用例初始化时清空旧环境。[OnlineRunPolicy](Execution/OnlineRunPolicy.cs) 先检查进程变量 `TIEBA_ONLINE_ENABLED`，只有精确的 `1` 才调用配置加载器，其余值直接标记 `Inconclusive`。
2. [OnlineTestEnvironment](Configuration/OnlineTestEnvironment.cs) 读取两份模板。显式字典取代进程环境，未提供字典才查进程变量。键存在就覆盖模板，缺键才用模板值。变量名和相对路径见[配置定义](Configuration/OnlineTestEnvironmentFiles.cs)。共享路径使用 [RepositoryPaths](Support/RepositoryPaths.cs)。
3. [OnlineExecutionGate](Execution/OnlineExecutionGate.cs) 按能力检查。Safe 的认证和消息操作要求专用账号，不能承担管理权限。Restricted 依次检查 `optIn`、专用账号和所需的 Moderation 或 Admin 能力。专用资源由各场景继续检查。

## 修改边界

[补偿作用域](Execution/OnlineTestCompensationScope.cs)逐例记录资源与恢复动作，逆序执行一次。回调抛错或取消时继续尝试其他动作，将失败和未恢复资源写入 `CompensationAudit` 并抛出审计异常。审计会输出描述和错误消息，写入前须脱敏。

## 最小验证

按 [Governance 命令](../AioTieba4DotNet.Tests.Governance/README.md)核对 [OnlineRunPolicyTests](../AioTieba4DotNet.Tests.Governance/Contracts/OnlineRunPolicyTests.cs)、`OnlineEnvironmentContractTests`、`OnlineGatingContractTests`、`OnlineCleanupContractTests` 和 `OnlineCleanupFailureContractTests`。复用 `SyntheticOnlineEnvironment` 的临时模板与空字典，给探针注入合成值。检查关闭时零次加载、缺配置跳过、失败和取消后的清理顺序及审计结果。

## 禁止事项

不从构造器或静态初始化提前读环境，不回退到旧配置或其他层的账号。模板中不写真实资源，日志、异常和测试输出不留凭据。
