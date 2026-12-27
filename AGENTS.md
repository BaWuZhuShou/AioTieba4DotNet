# AioTieba4DotNet 维护指南

## 先选任务

从仓库根目录启动 Codex 时，主动阅读涉及目录的局部指南。跨目录任务逐项核对。稳定规则先更新所属指南，共用约定维护在这里，操作命令见相应 README。

| 工作 | 先读 |
| --- | --- |
| 构造、DI、业务 API、会话与传输 | [库](AioTieba4DotNet/AGENTS.md) |
| 修改协议或重新生成代码 | [ProtoGenerator](ProtoGenerator/AGENTS.md) |
| 离线行为、契约、快照和覆盖率 | [Governance](AioTieba4DotNet.Tests.Governance/AGENTS.md) |
| 测试环境、权限、共享路径与清理 | [Platform](AioTieba4DotNet.Tests.Platform/AGENTS.md) |
| 在线场景、筛选与专用资源 | [Online](AioTieba4DotNet.Tests.Online/AGENTS.md) |
| 用户文档、上游核对、发布与迁移 | [文档](docs/AGENTS.md) |

## 产品与上游边界

- 当前维护 v3。一个 NuGet 包同时提供 `net10.0` 与 `net11.0`，公开 API 一致。使用 [global.json](global.json) 指定的 .NET 11 SDK。共享源码限 C# 14，生成器和三个测试相关项目只用 `net11.0` 与 C# 15。禁用预览语法。
- 保留 `TiebaClient`、`ITiebaClient`、`AddAioTiebaClient(...)`、`ITiebaClientFactory` 和 `TiebaClientFactory`。六个公开模块为 `Forums`、`Threads`、`Users`、`Admins`、`Messages`、`Client`。
- 以[对齐台账](docs/related/parity.md)固定的 Python 导出路径和符号核对参数、打包、解析、错误和可观察行为。实现映射与认证注记只记在台账。未经批准不引入额外参数、行为或传输语义。独立的 `aiotieba/` 仅供参照，不参与提交、覆盖和发布。

## 验证和真实写入

按[开发说明](README.md#开发与贡献)和局部指南在本地验证。重构前保留公开基线与离线行为样例。按[覆盖矩阵](docs/related/public-api-coverage-matrix.md)核对验证方式。GitHub Actions 的构建检查限还原、构建、生成与打包，不加入测试、测试凭据或文档构建。

**未经单独授权不得运行真实场景。** Safe 也会真实写入。日常离线验证运行 Governance。只查看在线用例时用[列举命令](AioTieba4DotNet.Tests.Online/README.md)。验证解决方案的默认测试行为时，先清除测试进程继承的 `TIEBA_ONLINE_ENABLED`，再运行并核对 Online 用例的跳过数。

## 提交与发布

- 用户已授权主会话在相关检查通过后，按任务范围自主创建本地 Git 提交，无需再次确认。子代理只回报，由主会话统一提交。提交说明使用 Conventional Commit 类型前缀和中文说明，不夹带无关修改、凭据或缓存。该授权不包含远程推送、历史改写或跳过检查。
- 删除旧入口、实现或说明前，先核对 v3 兼容用途、文档承诺、台账及发布与迁移路径，另行评审删除范围。公开签名、异常、默认行为、支持框架或文档承诺变化时，按 SemVer 评估用户影响并同步必要说明。
- 发布前检查主包包含两个目标的程序集，符号包与主包版本一致。正式发布由 [`vMAJOR.MINOR.PATCH` 标签](.github/workflows/publish.yml)驱动，工作流从标签取版本。
