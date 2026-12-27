# AioTieba4DotNet.Tests.Platform

这是 `net11.0` 共享测试库。用 [Governance](../AioTieba4DotNet.Tests.Governance/README.md) 在本地验证配置和清理逻辑。真实场景的授权、列举与执行见 [Online](../AioTieba4DotNet.Tests.Online/README.md)。

## 配置来源

未获准执行时保持 `TIEBA_ONLINE_ENABLED` 关闭。在线用例仅在测试进程中该值精确为 `1` 时才同时读取[常规模板](online-test.safe.template.json)和[受限模板](online-test.restricted.template.json)。模板是受版本管理的默认结构，凭据和专用资源留空，受限开关关闭。

获准执行后，只为目标进程提供所需的环境变量。变量名按[配置定义](Configuration/OnlineTestEnvironmentFiles.cs)填写，使用双下划线分隔层级。

| 配置 | 对应环境变量示例 |
| --- | --- |
| 常规账号与专用贴吧 | `TIEBA_ONLINE_SAFE__ACCOUNT__BDUSS`、`TIEBA_ONLINE_SAFE__ASSETS__FORUMNAME` |
| 受限操作与独立账号 | `TIEBA_ONLINE_RESTRICTED__OPTIN`、`TIEBA_ONLINE_RESTRICTED__ACCOUNT__BDUSS` |
| 受限权限与资源 | `TIEBA_ONLINE_RESTRICTED__CAPABILITIES__MODERATION`、`TIEBA_ONLINE_RESTRICTED__CAPABILITIES__ADMIN`、`TIEBA_ONLINE_RESTRICTED__ASSETS__MODERATIONFORUMID` |

同名变量覆盖模板，未提供时使用模板值。布尔配置用 `true` 或 `false`，资源 ID 用正整数。按场景提供 STOKEN。权限开关只声明测试前提，不能授予账号实际权限。离线验证传入显式字典，空字典也会阻止读取进程配置值。

## 资源清理

先声明 `using var client`，再声明 `await using var cleanup = scope.Compensation`。可逆写入成功后立即登记资源和恢复动作，异常退出时也会在释放客户端前逆序清理。需要核对恢复结果时可显式调用 `await cleanup.ExecuteAsync()`，后续释放不会重复执行。

逐条检查 `CompensationAudit`。清理失败或仍有未处理的资源时，该用例失败。保留脱敏后的失败信息和待处理资源，确认恢复情况后再决定是否重跑。
