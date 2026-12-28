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

主会话将已核对的实际变更和本项复选框所在计划存入 Bash 数组 `files`，使用每项末尾的 `subject`。提交前检查差异和文件归属。

```bash
git add -- "${files[@]}" && git diff --cached --check -- "${files[@]}" &&
git commit -m "$subject" -- "${files[@]}" && git status --porcelain -uall
```

### Task 1: 消息与客户端请求

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Messages/MessagesProtocol.cs`、`AioTieba4DotNet/Modules/MessagesModule.cs`、`AioTieba4DotNet/Api/InitWebSocket/InitWebSocket.cs`、`AioTieba4DotNet/Api/GetAts/GetAts.cs`、`AioTieba4DotNet/Api/GetGroupMsg/GetGroupMsg.cs`、`AioTieba4DotNet/Api/GetReplys/GetReplys.cs`、`AioTieba4DotNet/Api/ApiResponseValidator.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Messages/MessageRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Messages/MessageTestWebSocket.cs`。

**Interfaces:**
- Consumes: `Task<WsMsgGroups> GetGroupMessagesAsync(IReadOnlyList<long> groupIds, int getType, CancellationToken cancellationToken = default)`，`JObject ParseJsonBody(string body, string codeField = "error_code", string msgField = "error_msg")`。
- Produces: 用 `MessageRequestTests` 检查提及、回复、群消息、预热和公共错误解析。

- [ ] **1. ShortCursorListPadsOnlyMissingIds 检查两个群只有一个游标的请求**

```csharp
Assert.AreEqual(202003, command);
CollectionAssert.AreEqual(new long[] { 7, 0 }, lastIds);
Assert.AreEqual(1, sent);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Messages"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 覆盖原始请求、重载、空账号、分页、初始化和公共错误字段有无、读取失败与游标更新顺序。隔离每个客户端的合成会话。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 补齐消息读取和初始化请求的离线契约'`

### Task 2: 贴吧关系与接口缺省行为

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Forums/ForumProtocol.cs`、`AioTieba4DotNet/Protocols/IForumProtocol.cs`、`AioTieba4DotNet/Modules/ForumModule.cs`、`AioTieba4DotNet/Api/DislikeForum/DislikeForum.cs`、`AioTieba4DotNet/Api/GetCid/GetCid.cs`、`AioTieba4DotNet/Api/GetDislikeForums/GetDislikeForums.cs`、`AioTieba4DotNet/Api/GetFollowForums/GetFollowForums.cs`、`AioTieba4DotNet/Api/GetForum/GetForum.cs`、`AioTieba4DotNet/Api/GetSelfFollowForums/GetSelfFollowForums.cs`、`AioTieba4DotNet/Api/GetSelfFollowForumsV1/GetSelfFollowForumsV1.cs`、`AioTieba4DotNet/Api/LikeForum/LikeForum.cs`、`AioTieba4DotNet/Api/Sign/Sign.cs`、`AioTieba4DotNet/Api/SignForums/SignForums.cs`、`AioTieba4DotNet/Api/SignGrowth/SignGrowth.cs`、`AioTieba4DotNet/Api/UndislikeForum/UndislikeForum.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Forums/ForumAccountRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Forums/ForumDefaultContractTests.cs`。

**Interfaces:**
- Consumes: `Task<bool> SignAsync(string fname, CancellationToken cancellationToken = default)`、`Task<int> GetCidAsync(ulong fid, string cname = "", CancellationToken cancellationToken = default)`。
- Produces: 仅实现必需成员的 `IForumProtocol` 测试对象和真实 `ForumModule` 用例。

- [ ] **1. DefaultForumMethodsRejectSynchronously 与 ForumLookupDoesNotCacheFailures 保护异常时机**

```csharp
Assert.ThrowsExactly<NotSupportedException>(() => { _ = defaults.GetCidAsync(17UL); });
Assert.AreEqual(2, lookupsAfterFailureAndRetry);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Forums"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 逐一调用全部 22 个默认实现并核对异常。覆盖实际认证、查询、关注、旧新版列表、签名和签到。核对缺失数据、空值、认证先后和服务错误对缓存的影响。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 验证贴吧关系请求及缺省接口的拒绝行为'`

### Task 3: 贴吧查询、图像与列表

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Forums/ForumProtocol.cs`、`AioTieba4DotNet/Modules/ForumModule.cs`、`AioTieba4DotNet/Api/GetImages/GetImages.cs`、`AioTieba4DotNet/Api/GetLastReplyers/GetLastReplyers.cs`、`AioTieba4DotNet/Api/GetMemberUsers/GetMemberUsers.cs`、`AioTieba4DotNet/Api/GetRankForums/GetRankForums.cs`、`AioTieba4DotNet/Api/GetRecomStatus/GetRecomStatus.cs`、`AioTieba4DotNet/Api/GetRoomListByFid/GetRoomListByFid.cs`、`AioTieba4DotNet/Api/GetSquareForums/GetSquareForums.cs`、`AioTieba4DotNet/Api/GetStatistics/GetStatistics.cs`、`AioTieba4DotNet/Api/SearchExact/SearchExact.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Forums/ForumDiscoveryRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Forums/ForumListingRequestTests.cs`。

**Interfaces:**
- Consumes: `Task<ForumImageBytes> GetImageBytesAsync(string imageUrl, CancellationToken cancellationToken = default)`、`Task<RoomList> RequestAsync(ulong fid, CancellationToken cancellationToken = default)`。
- Produces: 真实贴吧查询和图片下载经过内存处理器。

- [ ] **1. RoomQueryPreservesForumIdAndOrigin 断言房间查询和缺失列表**

```csharp
Assert.AreEqual("/c/f/chat/getRoomListByFid", uri.AbsolutePath);
Assert.AreEqual("frs", form["call_from"]);
Assert.AreEqual("17", form["fid"]);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Forums"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 核对图像内容类型空与失败、搜索参数、吧名与 ID、HTTP/WS 读取、排行与统计、推荐状态和空列表。复核 ForumProtocol、ForumModule 剩余位置，不提前改变映射规则。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 覆盖贴吧搜索排行和列表请求'`

### Task 4: 用户资料、登录与会话

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Users/UserProtocol.cs`、`AioTieba4DotNet/Modules/UserModule.cs`、`AioTieba4DotNet/Api/GetSelfInfoInitNickname/GetSelfInfoInitNickname.cs`、`AioTieba4DotNet/Api/GetSelfInfoMoIndex/GetSelfInfoMoIndex.cs`、`AioTieba4DotNet/Api/GetUInfoGetUserInfoApp/GetUInfoGetUserInfoApp.cs`、`AioTieba4DotNet/Api/GetUInfoGetUserInfoWeb/GetUInfoGetUserInfoWeb.cs`、`AioTieba4DotNet/Api/GetUInfoPanel/GetUInfoPanel.cs`、`AioTieba4DotNet/Api/GetUInfoUserJson/GetUInfoUserJson.cs`、`AioTieba4DotNet/Api/GetUserForumInfo/GetUserForumInfo.cs`、`AioTieba4DotNet/Api/Login/Login.cs`、`AioTieba4DotNet/Api/Profile/GetHomepage/GetHomepage.cs`、`AioTieba4DotNet/Api/Profile/GetUInfoProfile/GetUInfoProfile.cs`、`AioTieba4DotNet/Api/SetNicknameOld/SetNicknameOld.cs`、`AioTieba4DotNet/Api/SetProfile/SetProfile.cs`、`AioTieba4DotNet/Api/TiebaUid2UserInfo/TiebaUid2UserInfo.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Users/UserProfileRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Users/UserSessionRequestTests.cs`。

**Interfaces:**
- Consumes: `Task<UserForumInfo> GetUserForumInfoAsync(ulong fid, string portrait, CancellationToken cancellationToken = default)`、`Task<LoginResult> LoginAsync(CancellationToken cancellationToken = default)`。
- Produces: `UserProfileRequestTests` 和 `UserSessionRequestTests` 分别保护请求参数与登录状态发布。

- [ ] **1. ForumLevelUsesIdAndPortrait 与 FailedLoginDoesNotPublishTbs**

```csharp
Assert.AreEqual("17", form["forum_id"]);
Assert.AreEqual("avatar", form["friend_portrait"]);
Assert.AreEqual(previousTbs, account.Tbs);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Users"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 核对用户 ID、用户名与头像重载，初始化、登录、改名和更新资料的请求与错误码优先级。检查空父对象、缺项、显式 null 和响应解析失败。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 验证用户资料与登录状态的端到端请求'`

### Task 5: 关系、名单与用户内容

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Users/UserProtocol.cs`、`AioTieba4DotNet/Modules/UserModule.cs`、`AioTieba4DotNet/Api/AddBlacklistOld/AddBlacklistOld.cs`、`AioTieba4DotNet/Api/DelBlacklistOld/DelBlacklistOld.cs`、`AioTieba4DotNet/Api/FollowUser/FollowUser.cs`、`AioTieba4DotNet/Api/GetBlacklist/GetBlacklist.cs`、`AioTieba4DotNet/Api/GetFans/GetFans.cs`、`AioTieba4DotNet/Api/GetFollows/GetFollows.cs`、`AioTieba4DotNet/Api/GetRankUsers/GetRankUsers.cs`、`AioTieba4DotNet/Api/GetUserContents/GetPosts.cs`、`AioTieba4DotNet/Api/GetUserContents/GetUserThreads.cs`、`AioTieba4DotNet/Api/RemoveFan/RemoveFan.cs`、`AioTieba4DotNet/Api/SetBlacklist/SetBlacklist.cs`、`AioTieba4DotNet/Api/UnfollowUser/UnfollowUser.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Users/UserRelationsRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Users/UserContentRequestTests.cs`。

**Interfaces:**
- Consumes: `Task<UserList> GetFollowsAsync(long userId, int pn, CancellationToken cancellationToken = default)`、`Task<RankUsers> GetRankUsersAsync(string fname, int pn, CancellationToken cancellationToken = default)`。
- Produces: 身份、名单与分页请求由 `UserModule` 委托真实实现。

- [ ] **1. RankUsersPreservesEncodingAndPage 检查翻页和编码**

```csharp
Assert.AreEqual("/f/like/furank", uri.AbsolutePath);
Assert.AreEqual("2", query["pn"]);
Assert.AreEqual("utf-8", query["ie"]);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Users"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 覆盖旧版与当前名单、关注与移除、空会话、帖子/主题查询、公开性和版本分支。检查失败无重发并复核所有用户模块、协议余项。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 覆盖用户关系和内容列表的请求边界'`

### Task 6: 发回复与互动

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Threads/ThreadProtocol.cs`、`AioTieba4DotNet/Modules/ThreadModule.cs`、`AioTieba4DotNet/Api/AddPost/AddPost.cs`、`AioTieba4DotNet/Api/Agree/Agree.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Threads/PostSubmissionTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Threads/ThreadInteractionRequestTests.cs`。

**Interfaces:**
- Consumes: `Task<bool> AddPostAsync(string fname, long tid, string content, string? showName, CancellationToken cancellationToken = default)`，HTTP 和 WebSocket 发送接口。
- Produces: 真实 AddPost 编解码使用合成响应，保留现有服务错误和验证提示。

- [ ] **1. AddPostRequiresVerificationWithoutReplay 与 AgreeDistinguishesCommentAndThread**

```csharp
Assert.AreEqual(309731, command);
Assert.AreEqual("Need verify code", error.Message);
Assert.AreEqual(1, sent);
Assert.AreEqual("2", commentForm["obj_type"]);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Threads"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 两条传输路径核对请求体、昵称、空值、缺少 Data 和 Info 以及服务端拒绝。逐项测主题、帖子、评论，赞踩及撤销。仅断言现有验证错误，不访问服务。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 锁定回复和互动的打包与单次发送行为'`

### Task 7: 主题管理、恢复与分区

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Threads/ThreadProtocol.cs`、`AioTieba4DotNet/Modules/ThreadModule.cs`、`AioTieba4DotNet/Api/DelPost/DelPost.cs`、`AioTieba4DotNet/Api/DelThread/DelThread.cs`、`AioTieba4DotNet/Api/GetRecoverInfo/GetRecoverInfo.cs`、`AioTieba4DotNet/Api/GetRecovers/GetRecovers.cs`、`AioTieba4DotNet/Api/GetTabMap/GetTabMap.cs`、`AioTieba4DotNet/Api/Move/Move.cs`、`AioTieba4DotNet/Api/Recommend/Recommend.cs`、`AioTieba4DotNet/Api/Recover/Recover.cs`、`AioTieba4DotNet/Api/SetThreadPrivacy/SetThreadPrivacy.cs`、`AioTieba4DotNet/Api/Top/Top.cs`、`AioTieba4DotNet/Api/Ungood/Ungood.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Threads/ThreadManagementRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Threads/ThreadRecoveryRequestTests.cs`。

**Interfaces:**
- Consumes: `Task<RecoverInfo> GetRecoverInfoAsync(ulong fid, long tid, long pid, CancellationToken cancellationToken = default)`、`Task<TabMap> GetTabMapAsync(ulong fid, CancellationToken cancellationToken = default)`。
- Produces: 主题操作与恢复样本分别断言参数、响应和顺序。

- [ ] **1. RecoveryChoosesPostOrThreadSubtype 检查正帖子编号和零编号**

```csharp
Assert.AreEqual("2", postQuery["sub_type"]);
Assert.AreEqual("1", threadQuery["sub_type"]);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Threads"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 覆盖查询恢复、分区、移动、置顶、推荐、精华、删除、隐私、按吧名或 ID 解析和验证先后。汇总线程协议和模块其余路径。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 补齐主题管理恢复和分区查询路径'`

### Task 8: 吧务与日志

**Files:**
- 核对或修改 `AioTieba4DotNet/Protocols/Admins/AdminProtocol.cs`、`AioTieba4DotNet/Modules/AdminModule.cs`、`AioTieba4DotNet/Api/AddBaWu/AddBaWu.cs`、`AioTieba4DotNet/Api/AddBawuBlacklist/AddBawuBlacklist.cs`、`AioTieba4DotNet/Api/Block/Block.cs`、`AioTieba4DotNet/Api/DelBaWu/DelBaWu.cs`、`AioTieba4DotNet/Api/DelBawuBlacklist/DelBawuBlacklist.cs`、`AioTieba4DotNet/Api/GetBawuBlacklist/GetBawuBlacklist.cs`、`AioTieba4DotNet/Api/GetBawuInfo/GetBawuInfo.cs`、`AioTieba4DotNet/Api/GetBawuPerm/GetBawuPerm.cs`、`AioTieba4DotNet/Api/GetBawuPostlogs/GetBawuPostlogs.cs`、`AioTieba4DotNet/Api/GetBawuUserlogs/GetBawuUserlogs.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Admins/AdminActionRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Admins/AdminLogRequestTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Admins/AdminReadRequestTests.cs`。

**Interfaces:**
- Consumes: `Task<BawuUserLogs> GetBawuUserLogsAsync(string fname, BawuUserLogQueryOptions? options = null, CancellationToken cancellationToken = default)` 和 `AdminModule` 入口。
- Produces: 按读、写、日志三组测试固定实际鉴权、参数与操作顺序。

- [ ] **1. LogFilterUsesUtf8AndSelectedPage 与 RejectedAdminWriteDoesNotSend**

```csharp
Assert.AreEqual("/bawu2/platform/listUserLog", uri.AbsolutePath);
Assert.AreEqual("utf-8", query["ie"]);
Assert.AreEqual(0, writesAfterAuthFailure);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Admins"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 验证权限、角色、名单、封禁、申诉和日志查询的筛选类型、日期范围、默认值及失败路径。核对模块委托与请求解析，复采并检查整个 Api、Protocols、Modules 目录。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 验证吧务操作和日志筛选的请求契约'`
