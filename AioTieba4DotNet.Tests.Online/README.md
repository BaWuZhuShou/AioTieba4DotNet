# AioTieba4DotNet.Tests.Online

在线测试只运行于 `net11.0`，避免针对库的两个目标框架重复写入。MSTest 4.5.3 在同一次运行中串行执行用例，每个用例独立准备数据、验证结果并清理。用例之间不依赖执行顺序。一个用例失败后，其他满足前提的用例仍会执行。

## 列举场景

在仓库根目录用 Bash 分别列出常规与受限场景。`--list-tests` 只预览匹配结果，不执行用例。

```bash
unset TIEBA_ONLINE_ENABLED
dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Safe" --list-tests
dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Restricted" --list-tests
```

**默认筛选只在命令行没有提供筛选条件时生效。** 项目此时选择 `Tier:Safe`。仅按 Api、方法名筛选或在 IDE 中全部运行，都可能选中受限用例。例如 `Api:Threads.DelPostAsync` 在两个层级各有一条用例。

从[公开 API 覆盖矩阵](../docs/related/public-api-coverage-matrix.md)选择有直接在线验证的接口，用 `&` 组合 Tier 和 Api。下面分别预览常规层的贴吧信息查询和受限层的解封申诉列表查询。执行前逐项核对匹配结果，确认每条用例都在授权范围内。

```bash
dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Safe&TestCategory=Api:Forums.GetForumAsync" --list-tests
dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Restricted&TestCategory=Api:Admins.GetUnblockAppealsAsync" --list-tests
```

## 获准后执行常规场景

**Safe 包含真实写入。** 先确认授权范围、[专用账号和资源](../AioTieba4DotNet.Tests.Platform/README.md)，避免对同一账号同时启动多次测试。以下执行示例只为单次命令设置开关。IDE 测试进程可能继承启动环境中的值，运行前请核对。

只有 `TIEBA_ONLINE_ENABLED` 精确等于 `1` 时才读取在线配置。未设置、`true` 或带空白的 `1` 都会跳过用例。执行时保留预览中的 Tier 和 Api 组合筛选，整层筛选仅用于列举。

[WebSocket 主题列表和帖子列表读取](Tiers/Safe/Features/ThreadRead/Scenarios/ThreadWebSocketScenarioTests.cs)属于 `Tier:Safe`，需要专用贴吧资源。

- 关注、屏蔽和黑名单用例要求目标起初不在对应列表中。已存在关系时跳过。检查用户关注列表、旧版黑名单和屏蔽贴吧列表时最多读取 5 页，无法确认完整列表时跳过。
- 点赞和点踩需要测试账号自己的专用首楼，初始点赞数和点踩数都应为零。取消操作会在同一用例中先建立对应状态。临时回复只按作者、主题和唯一正文标记定位并清理。
- 私信用例需要专用收件人。发送成功后会尝试发送一条补偿通知，原消息无法撤回。字符串收件人解析失败会标记 `Inconclusive`，不能计作发送成功。

以下命令仅查询专用贴吧的信息。

```bash
TIEBA_ONLINE_ENABLED=1 dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Safe&TestCategory=Api:Forums.GetForumAsync"
```

## 获准后执行受限场景

无论通过何种筛选选中受限场景，仍须独立开启 `restricted.optIn` 并配置专用账号、对应权限和测试资源。缺少必要条件时，用例会在写入前停止。**主题推荐会消耗真实配额，无法撤销**。以下命令仅查询专用贴吧的解封申诉列表。

```bash
TIEBA_ONLINE_ENABLED=1 dotnet test AioTieba4DotNet.Tests.Online --configuration Release --filter "TestCategory=Tier:Restricted&TestCategory=Api:Admins.GetUnblockAppealsAsync"
```

环境模板和清理机制见 [Platform](../AioTieba4DotNet.Tests.Platform/README.md)。无须访问线上服务时，请使用 [Governance 离线验证命令](../AioTieba4DotNet.Tests.Governance/README.md)。
