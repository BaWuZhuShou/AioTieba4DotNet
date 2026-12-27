# AioTieba4DotNet.Tests.Online

在线测试只运行于 `net11.0`，避免针对库的两个目标框架重复写入。MSTest 4.5.3 在同一次运行中串行执行用例，每个用例独立准备数据、验证结果并清理。用例之间不依赖执行顺序。一个用例失败后，其他满足前提的用例仍会执行。

## 预览与常规验证

在仓库根目录运行以下命令，只列出常规场景。任何测试命令都可以加上 `--list-tests` 预览匹配结果。

```bash
dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Safe" --list-tests
```

只有测试进程中的 `TIEBA_ONLINE_ENABLED` 精确等于 `1` 时才会读取在线配置。未设置、`true` 或带空白的 `1` 都会跳过用例。`--list-tests` 无须开启开关。以下 Bash 示例仅为单次命令设置开关。IDE 测试进程可能继承启动环境中的值，运行前请核对。

[WebSocket 主题列表和帖子列表读取](Tiers/Safe/Features/ThreadRead/Scenarios/ThreadWebSocketScenarioTests.cs)属于 `Tier:Safe`，需要专用贴吧资源。

命令行未指定筛选条件时，Online 项目默认选择 `Tier:Safe`。**常规场景包含真实写入**，请使用专用账号和测试资源，避免对同一账号同时启动多次测试。

- 关注、屏蔽和黑名单用例要求目标起初不在对应列表中。已存在关系时跳过。检查用户关注列表、旧版黑名单和屏蔽贴吧列表时最多读取 5 页，无法确认完整列表时跳过。
- 点赞和点踩需要测试账号自己的专用首楼，初始点赞数和点踩数都应为零。取消操作会在同一用例中先建立对应状态。临时回复只按作者、主题和唯一正文标记定位并清理。
- 私信用例需要专用收件人。每次成功发送测试消息后会再发送一条补偿通知，原消息仍然保留。

```bash
TIEBA_ONLINE_ENABLED=1 dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Safe"
```

## 受限验证

受限的吧务和管理场景需显式选择 `Tier:Restricted`。开启进程开关后，仍须独立开启 `restricted.optIn` 并配置专用账号、对应权限和测试资源。缺少必要条件时，用例会在写入前停止。**主题推荐会消耗真实配额，无法撤销**。

```bash
TIEBA_ONLINE_ENABLED=1 dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Restricted"
```

## 按接口筛选

从[公开 API 覆盖矩阵](../docs/related/public-api-coverage-matrix.md)选择有直接在线验证的接口，用 `&` 组合对应的 `Tier:*` 和 `Api:*` 条件。例如，要验证贴吧信息查询，可以运行下面的命令。

```bash
TIEBA_ONLINE_ENABLED=1 dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Safe&TestCategory=Api:Forums.GetForumAsync"
```

环境模板和清理机制见 [Platform](../AioTieba4DotNet.Tests.Platform/README.md)。无须访问线上服务时，请使用 [Governance 离线验证命令](../AioTieba4DotNet.Tests.Governance/README.md)。
