# AioTieba4DotNet.Tests.Platform

本项目是面向 `net11.0` 的共享测试库，提供环境配置加载、执行基类、仓库路径查找和测试资源清理。

- [常规模板](online-test.safe.template.json)和[受限模板](online-test.restricted.template.json)只展示配置结构。请保持凭据和线上资源字段为空，受限操作默认关闭。
- 执行基类在每条用例初始化时先检查进程变量 `TIEBA_ONLINE_ENABLED`，值精确等于 `1` 才会读取在线环境。之后按场景检查账号、权限和专用资源，受限场景另需 `restricted.optIn`。离线清理探针通过构造函数传入合成环境。
- 每个用例在可逆写入成功后立即登记恢复操作。先声明 `using var client`，再声明 `await using var cleanup = scope.Compensation`，确保异常退出时也能在释放客户端前清理。需要验证恢复结果时可显式调用 `await cleanup.ExecuteAsync()`，后续释放不会重复执行。
- 执行基类输出每个用例的 `CompensationAudit`。清理失败或仍有未处理的资源时，该用例失败。私信通知和主题推荐的限制见在线测试说明。

在线场景见 [Online](../AioTieba4DotNet.Tests.Online/README.md)，离线契约测试见 [Governance](../AioTieba4DotNet.Tests.Governance/README.md)。
