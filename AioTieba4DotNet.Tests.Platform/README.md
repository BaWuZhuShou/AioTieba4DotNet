# AioTieba4DotNet.Tests.Platform

本项目是面向 `net11.0` 的共享测试库，提供环境配置加载、执行基类、仓库路径查找和测试资源清理。

- [常规模板](online-test.safe.template.json)和[受限模板](online-test.restricted.template.json)只展示配置结构。请保持凭据和线上资源字段为空，受限操作默认关闭。
- 每个在线用例负责登记自己的写入和恢复操作。用例结束时，执行基类清理资源并输出 `CompensationAudit`。清理失败或仍有未处理的资源时，该用例失败。

在线场景见 [Online](../AioTieba4DotNet.Tests.Online/README.md)，离线契约测试见 [Governance](../AioTieba4DotNet.Tests.Governance/README.md)。
