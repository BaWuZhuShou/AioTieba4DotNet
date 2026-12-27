# 文档维护指南

这里维护使用者文档、契约与验证记录，并保存不进入公开站点的设计和计划。

## 适用工作

改公开用法、同步上游、调整测试标签、记录版本变化或增删页面时，先确认哪份文档负责该信息。

## 先读文件

| 工作 | 维护入口 |
| --- | --- |
| 安装、初始化和场景示例 | [根 README](../README.md) 同时进入 NuGet 包。[站点首页](index.md)引向[快速开始](guide/getting-started.md)、[使用场景](how-to/)、[模块参考](reference/modules.md)、[进阶](guide/advanced.md)和[排障](guide/troubleshooting.md) |
| 长期产品契约、支持与兼容性 | [v3 ADR](adr-v3-contract.md) 说明决策及边界。[发布说明](related/release-notes-v3.md)写用户可见变化，[迁移指南](related/migration-v2-to-v3.md)写旧用法和替换步骤 |
| 上游版本、导出、请求族、认证和差异 | 只在[对齐台账](related/parity.md)维护当前基线，保留历史来源，其他文档链接台账 |
| 公开接口的验证方式与筛选标签 | [覆盖矩阵](related/public-api-coverage-matrix.md)与实际可发现的 Online 用例对应。暂缓项写清原因和复测条件 |
| 历史和内部资料 | [旧待办](archive/todo.md)及 v2 记录仅供追溯。[设计](superpowers/specs/)与[实施计划](superpowers/plans/)保留各自基线与验收范围 |

## 修改边界

公开用法按[模块接口](../AioTieba4DotNet/Contracts/)核对签名、默认值、异常和限制。安装、调用或模块归属变化时，同步检查[使用者技能](../skills/aiotieba4dotnet/SKILL.md)与[示例](../skills/aiotieba4dotnet/references/)。维护命令放在相应项目的 README。

## 最小验证

增删或移动页面后，检查入站链接、标题锚点及 [VitePress 配置](.vitepress/config.mts)的导航、侧栏和排除项。按[根 README](../README.md#开发与贡献)在本地安装依赖并构建，核对渲染页面与链接，确认产物无 `AGENTS.html`、内部设计和计划。改矩阵后再跑[离线契约](../AioTieba4DotNet.Tests.Governance/README.md)。

## 禁止事项

不把历史记录或待实施设计当作现行规则，不将离线测试、场景发现或跳过写成实网成功。不把维护指南和内部设计、计划加入公开站点，也不扩大死链忽略范围。
