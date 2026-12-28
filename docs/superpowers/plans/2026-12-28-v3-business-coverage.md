# v3 第三阶段 · 业务与请求 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 从业务入口补齐基线 1,625 行和 307 个分支的遗漏。

**Architecture:** 沿模块、协议、请求到受控传输形成纵向用例。每项用业务结果和捕获的请求交叉验证，输入相同的重载共用样本。

**Tech Stack:** .NET SDK 11.0.101、C# 14/15、MSTest 4.5.3、Coverlet MSBuild 10.1.1、Bash。

**Spec:** [关闭契约与覆盖率设计](../specs/2026-12-28-v3-websocket-and-coverage-design.md)（已确认，提交 `a347bf8`）。

## Global Constraints

- 保留六个公开模块、双目标、签名、默认值和既有语义，仅修复设计指定的关闭故障。库共享源兼容 C# 14，测试及生成器使用 net11.0 和 C# 15。禁止预览、改快照、改生成文件、发布和推送。
- 只用合成输入、内存替身及有界本机回环，禁用外部请求与真实账号。不得关闭生产证书验证、引入只供测试命中的生产分支或用睡眠决定时序。
- 保持两个程序集全仓行、分支各 100% 的门槛和现有排除。每项以最新报告为准，记录实际分母与遗漏。未达标的全仓报告必须标失败。每项由新实施者和不同的审查者执行，主会话负责核验和按路径本地提交。

## Review Focus

1. 群列表和游标长度不相等，任务 1。
2. 未实现的默认接口方法必须立即拒绝，任务 2。
3. 图片无内容类型和吧群缺字段，任务 3。
4. 空账号、服务错误与业务失败不得误写缓存，任务 4、5。
5. 回复要求验证、管理操作被拒绝不得重发，任务 6–8。

---

[一 · 关闭](./2026-12-28-v3-websocket-shutdown.md) · [二 · 运行时](./2026-12-28-v3-runtime-coverage.md) · [三 · 业务](./2026-12-28-v3-business-coverage.md) · [四 · 映射与终验](./2026-12-28-v3-mapping-coverage.md)

## 文件分工与验证

文件按实际归属划分。同一协议、模块出现在相邻任务时，只核查本项列出的请求及相关重载，最后一个任务复核该业务的类级余项。请求路径重用 `ITiebaHttpCore`、`ITiebaWsCore`，生产模块优先通过合成客户端或依赖注入的实际协议驱动。每一输入至少验证请求和业务状态两者之一，写入还核对调用次数。

测试文件以 `AioTieba4DotNet.Tests.Governance/Behavior/` 为根。下列库和生成器路径指核对范围。只有经证据确认需要修正或等价简化时才改生产实现。测试片段中的变量来自同项夹具。每项先复查命中情况，再写断言。若既有行为测试首次即通过，在隔离副本对关键结果做一次可还原的反例验证，禁止提交变异。

在仓库根目录激活 SDK 后执行。每项的筛选至少命中一个测试且不得失败或跳过。按 [Governance 步骤](../../../AioTieba4DotNet.Tests.Governance/README.md#采集和复核覆盖率)串行复核同轮 XML 与 JSON。阶段结束还要全量运行、审查并记录剩余位置。

```bash
unset TIEBA_ONLINE_ENABLED TIEBA_COVERAGE_REPORT
G=AioTieba4DotNet.Tests.Governance
dotnet restore AioTieba4DotNet.sln --locked-mode
dotnet test "$G" -c Release --no-restore
```

主会话核对变更、测试结果和文件归属后，将本项实际变更的路径存入 Bash 数组 `files`，使用每项末尾的 `subject` 创建本地提交。独立审查按提交区间进行，修正另作提交并复审。审查通过后才完成该项，阶段末统一更新计划勾选和实测记录。

```bash
git add -- "${files[@]}" && git diff --cached --check -- "${files[@]}" &&
git commit -m "$subject" -- "${files[@]}" && git status --porcelain -uall
```

### Task 1: 消息与客户端请求

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Messages/MessagesProtocol.cs`、`AioTieba4DotNet/Modules/MessagesModule.cs`、`AioTieba4DotNet/Api/InitWebSocket/InitWebSocket.cs`、`AioTieba4DotNet/Api/GetAts/GetAts.cs`、`AioTieba4DotNet/Api/GetGroupMsg/GetGroupMsg.cs`、`AioTieba4DotNet/Api/GetReplys/GetReplys.cs`、`AioTieba4DotNet/Api/ApiResponseValidator.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Messages/MessageRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Messages/MessageTestWebSocket.cs`（阶段整审后移至 `Support/QueuedWebSocket.cs`）。

**Interfaces:**
- Consumes: `Task<WsMsgGroups> GetGroupMessagesAsync(IReadOnlyList<long> groupIds, int getType, CancellationToken cancellationToken = default)`，`JObject ParseJsonBody(string body, string codeField = "error_code", string msgField = "error_msg")`。
- Produces: 用 `MessageRequestTests` 检查提及、回复、群消息、预热和公共错误解析。

- [x] **1. ShortCursorListPadsOnlyMissingIds 检查两个群只有一个游标的请求**

```csharp
Assert.AreEqual(202003, command);
CollectionAssert.AreEqual(new long[] { 7, 0 }, lastIds);
Assert.AreEqual(1, sent);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Messages"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 覆盖原始请求、重载、空账号、分页、初始化和公共错误字段有无、读取失败与游标更新顺序。隔离每个客户端的合成会话。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 补齐消息读取和初始化请求的离线契约'`

### Task 2: 贴吧关系与接口缺省行为

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Forums/ForumProtocol.cs`、`AioTieba4DotNet/Protocols/IForumProtocol.cs`、`AioTieba4DotNet/Modules/ForumModule.cs`、`AioTieba4DotNet/Api/DislikeForum/DislikeForum.cs`、`AioTieba4DotNet/Api/GetCid/GetCid.cs`、`AioTieba4DotNet/Api/GetDislikeForums/GetDislikeForums.cs`、`AioTieba4DotNet/Api/GetFollowForums/GetFollowForums.cs`、`AioTieba4DotNet/Api/GetForum/GetForum.cs`、`AioTieba4DotNet/Api/GetSelfFollowForums/GetSelfFollowForums.cs`、`AioTieba4DotNet/Api/GetSelfFollowForumsV1/GetSelfFollowForumsV1.cs`、`AioTieba4DotNet/Api/LikeForum/LikeForum.cs`、`AioTieba4DotNet/Api/Sign/Sign.cs`、`AioTieba4DotNet/Api/SignForums/SignForums.cs`、`AioTieba4DotNet/Api/SignGrowth/SignGrowth.cs`、`AioTieba4DotNet/Api/UndislikeForum/UndislikeForum.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Forums/ForumAccountRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Forums/ForumDefaultContractTests.cs`。

**Interfaces:**
- Consumes: `Task<bool> SignAsync(string fname, CancellationToken cancellationToken = default)`、`Task<int> GetCidAsync(ulong fid, string cname = "", CancellationToken cancellationToken = default)`。
- Produces: 仅实现必需成员的 `IForumProtocol` 测试对象和真实 `ForumModule` 用例。

- [x] **1. DefaultForumMethodsRejectSynchronously 与 ForumLookupDoesNotCacheFailures 保护异常时机**

```csharp
Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetCidAsync(17UL); });
Assert.AreEqual(2, lookupsAfterFailureAndRetry);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Forums"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 逐一调用全部 22 个默认实现并核对异常。覆盖实际认证、查询、关注、旧新版列表、签名和签到。核对缺失数据、空值、认证先后和服务错误对缓存的影响。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 验证贴吧关系请求及缺省接口的拒绝行为'`

### Task 3: 贴吧查询、图像与列表

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Forums/ForumProtocol.cs`、`AioTieba4DotNet/Modules/ForumModule.cs`、`AioTieba4DotNet/Api/GetImages/GetImages.cs`、`AioTieba4DotNet/Api/GetLastReplyers/GetLastReplyers.cs`、`AioTieba4DotNet/Api/GetMemberUsers/GetMemberUsers.cs`、`AioTieba4DotNet/Api/GetRankForums/GetRankForums.cs`、`AioTieba4DotNet/Api/GetRecomStatus/GetRecomStatus.cs`、`AioTieba4DotNet/Api/GetRoomListByFid/GetRoomListByFid.cs`、`AioTieba4DotNet/Api/GetSquareForums/GetSquareForums.cs`、`AioTieba4DotNet/Api/GetStatistics/GetStatistics.cs`、`AioTieba4DotNet/Api/SearchExact/SearchExact.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Forums/ForumDiscoveryRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Forums/ForumListingRequestTests.cs`。

**Interfaces:**
- Consumes: `Task<ForumImageBytes> GetImageBytesAsync(string imageUrl, CancellationToken cancellationToken = default)`、`Task<RoomList> RequestAsync(ulong fid, CancellationToken cancellationToken = default)`。
- Produces: 真实贴吧查询和图片下载经过内存处理器。

- [x] **1. RoomQueryPreservesForumIdAndOrigin 断言房间查询和缺失列表**

```csharp
Assert.AreEqual("/c/f/chat/getRoomListByFid", uri.AbsolutePath);
Assert.AreEqual("frs", form["call_from"]);
Assert.AreEqual("17", form["fid"]);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Forums"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 核对图像内容类型空与失败、搜索参数、吧名与 ID、HTTP/WS 读取、排行与统计、推荐状态和空列表。复核 ForumProtocol、ForumModule 剩余位置，不提前改变映射规则。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 覆盖贴吧搜索排行和列表请求'`

### Task 4: 用户资料、登录与会话

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Users/UserProtocol.cs`、`AioTieba4DotNet/Modules/UserModule.cs`、`AioTieba4DotNet/Api/GetSelfInfoInitNickname/GetSelfInfoInitNickname.cs`、`AioTieba4DotNet/Api/GetSelfInfoMoIndex/GetSelfInfoMoIndex.cs`、`AioTieba4DotNet/Api/GetUInfoGetUserInfoApp/GetUInfoGetUserInfoApp.cs`、`AioTieba4DotNet/Api/GetUInfoGetUserInfoWeb/GetUInfoGetUserInfoWeb.cs`、`AioTieba4DotNet/Api/GetUInfoPanel/GetUInfoPanel.cs`、`AioTieba4DotNet/Api/GetUInfoUserJson/GetUInfoUserJson.cs`、`AioTieba4DotNet/Api/GetUserForumInfo/GetUserForumInfo.cs`、`AioTieba4DotNet/Api/Login/Login.cs`、`AioTieba4DotNet/Api/Profile/GetHomepage/GetHomepage.cs`、`AioTieba4DotNet/Api/Profile/GetUInfoProfile/GetUInfoProfile.cs`、`AioTieba4DotNet/Api/SetNicknameOld/SetNicknameOld.cs`、`AioTieba4DotNet/Api/SetProfile/SetProfile.cs`、`AioTieba4DotNet/Api/TiebaUid2UserInfo/TiebaUid2UserInfo.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Users/UserProfileRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Users/UserSessionRequestTests.cs`。

**Interfaces:**
- Consumes: `Task<UserForumInfo> GetUserForumInfoAsync(ulong fid, string portrait, CancellationToken cancellationToken = default)`、`Task<LoginResult> LoginAsync(CancellationToken cancellationToken = default)`。
- Produces: `UserProfileRequestTests` 和 `UserSessionRequestTests` 分别保护请求参数与登录状态发布。

- [x] **1. ForumLevelUsesIdAndPortrait 与 FailedLoginDoesNotPublishTbs**

```csharp
Assert.AreEqual("17", form["forum_id"]);
Assert.AreEqual("avatar", form["friend_portrait"]);
Assert.AreEqual(previousTbs, account.Tbs);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Users"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 核对用户 ID、用户名与头像重载，初始化、登录、改名和更新资料的请求与错误码优先级。检查空父对象、缺项、显式 null 和响应解析失败。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 验证用户资料与登录状态的端到端请求'`

### Task 5: 关系、名单与用户内容

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Users/UserProtocol.cs`、`AioTieba4DotNet/Modules/UserModule.cs`、`AioTieba4DotNet/Api/AddBlacklistOld/AddBlacklistOld.cs`、`AioTieba4DotNet/Api/DelBlacklistOld/DelBlacklistOld.cs`、`AioTieba4DotNet/Api/FollowUser/FollowUser.cs`、`AioTieba4DotNet/Api/GetBlacklist/GetBlacklist.cs`、`AioTieba4DotNet/Api/GetFans/GetFans.cs`、`AioTieba4DotNet/Api/GetFollows/GetFollows.cs`、`AioTieba4DotNet/Api/GetRankUsers/GetRankUsers.cs`、`AioTieba4DotNet/Api/GetUserContents/GetPosts.cs`、`AioTieba4DotNet/Api/GetUserContents/GetUserThreads.cs`、`AioTieba4DotNet/Api/RemoveFan/RemoveFan.cs`、`AioTieba4DotNet/Api/SetBlacklist/SetBlacklist.cs`、`AioTieba4DotNet/Api/UnfollowUser/UnfollowUser.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Users/UserRelationsRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Users/UserContentRequestTests.cs`。

**Interfaces:**
- Consumes: `Task<UserList> GetFollowsAsync(long userId, int pn, CancellationToken cancellationToken = default)`、`Task<RankUsers> GetRankUsersAsync(string fname, int pn, CancellationToken cancellationToken = default)`。
- Produces: 身份、名单与分页请求由 `UserModule` 委托真实实现。

- [x] **1. RankUsersPreservesEncodingAndPage 检查翻页和编码**

```csharp
Assert.AreEqual("/f/like/furank", uri.AbsolutePath);
Assert.AreEqual("2", query["pn"]);
Assert.AreEqual("utf-8", query["ie"]);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Users"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 覆盖旧版与当前名单、关注与移除、空会话、帖子/主题查询、公开性和版本分支。检查失败无重发并复核所有用户模块、协议余项。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 覆盖用户关系和内容列表的请求边界'`

### Task 6: 发回复与互动

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Threads/ThreadProtocol.cs`、`AioTieba4DotNet/Modules/ThreadModule.cs`、`AioTieba4DotNet/Api/AddPost/AddPost.cs`、`AioTieba4DotNet/Api/Agree/Agree.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Threads/PostSubmissionTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Threads/ThreadInteractionRequestTests.cs`。

**Interfaces:**
- Consumes: `Task<bool> AddPostAsync(string fname, long tid, string content, string? showName, CancellationToken cancellationToken = default)`，HTTP 和 WebSocket 发送接口。
- Produces: 真实 AddPost 编解码使用合成响应，保留现有服务错误和验证提示。

- [x] **1. AddPostRequiresVerificationWithoutReplay 与 AgreeDistinguishesCommentAndThread**

```csharp
Assert.AreEqual(309731, command);
Assert.AreEqual("Need verify code", error.Message);
Assert.AreEqual(1, sent);
Assert.AreEqual("2", commentForm["obj_type"]);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Threads"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 两条传输路径核对请求体、昵称、空值、缺少 Data 和 Info 以及服务端拒绝。逐项测主题、帖子、评论，赞踩及撤销。仅断言现有验证错误，不访问服务。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 锁定回复和互动的打包与单次发送行为'`

### Task 7: 主题管理、恢复与分区

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Threads/ThreadProtocol.cs`、`AioTieba4DotNet/Modules/ThreadModule.cs`、`AioTieba4DotNet/Api/DelPost/DelPost.cs`、`AioTieba4DotNet/Api/DelThread/DelThread.cs`、`AioTieba4DotNet/Api/GetRecoverInfo/GetRecoverInfo.cs`、`AioTieba4DotNet/Api/GetRecovers/GetRecovers.cs`、`AioTieba4DotNet/Api/GetTabMap/GetTabMap.cs`、`AioTieba4DotNet/Api/Move/Move.cs`、`AioTieba4DotNet/Api/Recommend/Recommend.cs`、`AioTieba4DotNet/Api/Recover/Recover.cs`、`AioTieba4DotNet/Api/SetThreadPrivacy/SetThreadPrivacy.cs`、`AioTieba4DotNet/Api/Top/Top.cs`、`AioTieba4DotNet/Api/Ungood/Ungood.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Threads/ThreadManagementRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Threads/ThreadRecoveryRequestTests.cs`。

**Interfaces:**
- Consumes: `Task<RecoverInfo> GetRecoverInfoAsync(ulong fid, long tid, long pid, CancellationToken cancellationToken = default)`、`Task<TabMap> GetTabMapAsync(ulong fid, CancellationToken cancellationToken = default)`。
- Produces: 主题操作与恢复样本分别断言参数、响应和顺序。

- [x] **1. RecoveryChoosesPostOrThreadSubtype 检查正帖子编号和零编号**

```csharp
Assert.AreEqual("2", postQuery["sub_type"]);
Assert.AreEqual("1", threadQuery["sub_type"]);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Threads"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 覆盖查询恢复、分区、移动、置顶、推荐、精华、删除、隐私、按吧名或 ID 解析和验证先后。汇总线程协议和模块其余路径。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 补齐主题管理恢复和分区查询路径'`

### Task 8: 吧务与日志

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Admins/AdminProtocol.cs`、`AioTieba4DotNet/Modules/AdminModule.cs`、`AioTieba4DotNet/Api/AddBaWu/AddBaWu.cs`、`AioTieba4DotNet/Api/AddBawuBlacklist/AddBawuBlacklist.cs`、`AioTieba4DotNet/Api/Block/Block.cs`、`AioTieba4DotNet/Api/DelBaWu/DelBaWu.cs`、`AioTieba4DotNet/Api/DelBawuBlacklist/DelBawuBlacklist.cs`、`AioTieba4DotNet/Api/GetBawuBlacklist/GetBawuBlacklist.cs`、`AioTieba4DotNet/Api/GetBawuInfo/GetBawuInfo.cs`、`AioTieba4DotNet/Api/GetBawuPerm/GetBawuPerm.cs`、`AioTieba4DotNet/Api/GetBawuPostlogs/GetBawuPostlogs.cs`、`AioTieba4DotNet/Api/GetBawuUserlogs/GetBawuUserlogs.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Admins/AdminActionRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Admins/AdminLogRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Admins/AdminReadRequestTests.cs`。

**Interfaces:**
- Consumes: `Task<BawuUserLogs> GetBawuUserLogsAsync(string fname, BawuUserLogQueryOptions? options = null, CancellationToken cancellationToken = default)` 和 `AdminModule` 入口。
- Produces: 按读、写、日志三组测试固定实际鉴权、参数与操作顺序。

- [x] **1. LogFilterUsesUtf8AndSelectedPage 与 RejectedAdminWriteDoesNotSend**

```csharp
Assert.AreEqual("/bawu2/platform/listUserLog", uri.AbsolutePath);
Assert.AreEqual("utf-8", query["ie"]);
Assert.AreEqual(0, writesAfterAuthFailure);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Admins"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 验证权限、角色、名单、封禁、申诉和日志查询的筛选类型、日期范围、默认值及失败路径。核对模块委托与请求解析，复采并检查整个 Api、Protocols、Modules 目录。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 验证吧务操作和日志筛选的请求契约'`

## 阶段实测

下表记录各项实施与独立审查后的源码版本。主会话按已核验的源码提交，再以提交差异做独立审查。通过后才进入下一项，计划勾选和实测记录统一在阶段末归档。每行来自单次 Release 离线采集，报告另行复核。

| 任务 | 提交 | Governance 通过数 | 行命中 | 分支命中 | 全仓门槛 |
| --- | --- | ---: | ---: | ---: | --- |
| 1 · 消息与客户端请求 | `9ee0917` | 669 | 5723/8348 | 1414/2557 | 失败，退出 1 |
| 2 · 贴吧关系与接口缺省行为 | `5a99a15` | 702 | 6009/8348 | 1481/2557 | 失败，退出 1 |
| 3 · 贴吧查询、图像与列表 | `d0057f2` | 729 | 6445/8348 | 1594/2557 | 失败，退出 1 |
| 4 · 用户资料、登录与会话 | `b9792ff` | 793 | 6690/8348 | 1699/2557 | 失败，退出 1 |
| 5 · 关系、名单与用户内容 | `6e4d704` | 822 | 6843/8348 | 1749/2557 | 失败，退出 1 |
| 6 · 发回复与互动 | `42eea05` | 847 | 6953/8348 | 1773/2557 | 失败，退出 1 |
| 7 · 主题管理、恢复与分区 | `1c2d3e2` | 882 | 7380/8348 | 1886/2557 | 失败，退出 1 |
| 8 · 吧务与日志 | `02c9016` | 917 | 7981/8348 | 2020/2557 | 失败，退出 1 |

### 用例和反例

- 消息用例直接解析出站 protobuf。两个群只给一个游标时保留首个值，第二个补零。响应带错误时不推进游标，也不重复初始化。默认吧群发送器在取完资料后收到个人取消，仍先报告缺少 `selfInfo`，连接跟踪只见测试宿主的本机回环。第二阶段移交的默认转发行已命中。
- 贴吧协议的 22 个默认方法都要在调用时同步拒绝。把一个方法换成返回已失败的任务即可使测试失败。另核对失败不写身份缓存、已解析的 ID 不因后续写入被拒绝而丢失、查询编码、图片 HTTP 错误优先级及响应释放。任务 3 将当时的五处 multipart 读取归入 [MultipartProtobuf](../../../AioTieba4DotNet.Tests.Governance/Support/MultipartProtobuf.cs)，各业务用例独立断言字段。最初三处同时核对命令号，阶段整审后补齐另两处。旧测试未检出错误起始边界，新夹具对错误起始边界、结束边界、分隔符和空负载四组反例各检出 37 项，恢复后 178/178 通过。
- 登录成功后才发布新 TBS。服务拒绝、解析失败或校验失败时，账号、会话和公开读取都保留旧值。用户关系组核查两套名单错误码优先级、独立权限和操作次数。用户回复和主题使用同一个命令号，测试分别解析字段、版本、分页和返回对象。公开用户回复仍只走 HTTP，底层独立的 WebSocket 请求单独验证。
- 发回复区分预热失败与业务拒绝。HTTP 和 WebSocket 下，若服务错误与验证提示同时出现，服务错误优先，业务写入不重发。主题、帖子和评论分别检查赞、撤赞、踩、撤踩。恢复用例核对查询类型、目标、掩码、分页和可选用户编号，分区用例区分连接不可用与服务拒绝。登录失败时管理写入不查吧名、不发业务请求。
- 吧务读写和日志测试区分角色、权限组合、名单操作、封禁天数与申诉顺序。两类日志分别核对操作人或目标用户、UTF-8 查询、分页、开始时间和可选结束时间。故意在空账号被本地认证拒绝后多发一次，或在服务拒绝后重复写入，两种改动都能被测试检出。

### 兼容行为与后续修复条件

登录接口缺少或显式置空 `user`、将 `anti` 显式置空或在 `anti` 内省略 `tbs` 时，当前会抛出 `NullReferenceException`。省略整个 `anti` 或将 `tbs` 显式置空则在公开调用上抛出 `TiebaConfigurationException`。吧内等级查询省略 `error_code` 时按成功处理，显式置空会抛出 `InvalidCastException`。本轮保留这些历史差异。若另批统一异常类型，须约定缺失与显式空值的处理、服务错误的优先级和对旧调用者的兼容方式，并复测失败不覆盖已有会话、后续调用不重发。

### 独立复核

在 `02c9016`，Debug 和 Release 解决方案各通过 917 项离线测试，89 项在线用例逐项核实为开关关闭而跳过。完整离线运行只观测到本机回环连接。上海、纽约和奥克兰时区下，吧务与主题筛选各通过 140 项。单独在干净副本复核两轮生成，每轮 66 个文件的路径和 SHA-256 都与基线一致。补充的 .NET 10 宿主通过 741 项库行为测试，未计入覆盖率。维护分析保留 406 条既有诊断，无新增。文档站 19 页、820 个链接和 310 个锚点均通过检查。

本阶段只改测试。对比第二阶段整审后的 `3b90c97`，全仓分母不变，多命中 2,378 行、641 个分支。其中 `Api`、`Protocols` 和 `Modules` 的 121 个文件从 1,957/3,583 行、323/630 分支提升至 3,583/3,583 行、630/630 分支。业务用例还使映射与模型多命中 752 行、334 个分支。

正式报告复核 40/40，PDB、XML 与 JSON 同为 361 个来源文件，编译器生成的记录复制构造器仍是唯一未单列起点。XML 行明细省略的 22 个分支按同轮 JSON 复核。逐项比对八次采集时的源码输入摘要和对应提交，未见差异。**全仓仍失败，退出 1**。未命中的 367 行、537 分支分布在映射与模型的 110 个文件中，移交第四阶段。

## 阶段整审修正

整审发现，贴吧复用了消息组的队列替身，用户和吧务复用了主题组的记录器。提交 `b89365c` 把跨组使用的 [WebSocket 队列](../../../AioTieba4DotNet.Tests.Governance/Support/QueuedWebSocket.cs)和[传输记录器](../../../AioTieba4DotNet.Tests.Governance/Support/TransportFixtures.cs)移入 `Support`。前者核对命令顺序，后者保存请求副本并统计调用次数。主题专用响应仍归主题组。发回复和主题管理共用[空缓存模块构造](../../../AioTieba4DotNet.Tests.Governance/Behavior/Threads/ThreadTestFixture.cs)，读取用例仍预填吧名缓存。

在隔离副本里分别改错等级查询的 `301005` 和吧详情查询的 `303021`，把资料映射提前到服务错误检查之前，裁剪回复昵称的首尾空格，再让恢复指定回复时丢失隐藏标志。原筛选 14 项均未检出。补强后 18 项中 6 项按预期失败，其中昵称在 HTTP 和 WebSocket 各检出一次。恢复后 18/18 通过。迁移夹具前后同组 454 项均通过。吧务 `perm` 编码 2 和 4 仍需在[第四阶段任务 5](./2026-12-28-v3-mapping-coverage.md)单独验证。

Debug 和 Release 解决方案各通过 921 项离线测试，89 项在线用例均因未启用而跳过。完整连接跟踪只见本机回环。三个时区的用户、主题和吧务用例各通过 261 项，独立的 .NET 10 宿主通过 745 项。维护分析仍为 406 条既有诊断。报告验证 40/40，679 个构建输入摘要与提交一致。行和分支的所有位置及命中状态与任务 8 相同。用 `3b90c97` 的库和生成器搭配本次测试独立构建，复现相同结果。**全仓门槛仍失败，退出 1**。
