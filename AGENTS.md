# AioTieba4DotNet 项目指引

AioTieba4DotNet 是参考 [aiotieba Python 版](https://github.com/lumina37/aiotieba) 的 C#/.NET 实现，便于 C# 用户在不同宿主中调用。功能语义以 Python 版为参照，接口设计遵循 .NET 使用习惯。上游固定基线与实际对齐情况见[对齐台账](docs/related/parity.md)，验证范围见[公开 API 覆盖矩阵](docs/related/public-api-coverage-matrix.md)。

## 维护约定

- 跨目录维护、测试和发布规则见[编码指南](.junie/guidelines.md)。修改库或生成器时，分别参阅[库指南](AioTieba4DotNet/AGENTS.md)和[生成器指南](ProtoGenerator/AGENTS.md)。
- 用户已授权主会话在相关检查通过后，按任务范围自主创建本地 Git 提交，无需再次确认。子代理只回报，由主会话统一提交。提交说明使用 Conventional Commit 类型前缀和中文说明，不夹带无关修改、凭据或缓存。该授权不包含远程推送、历史改写或跳过检查。
