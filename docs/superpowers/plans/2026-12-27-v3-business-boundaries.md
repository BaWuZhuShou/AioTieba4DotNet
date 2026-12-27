# v3 第二阶段 · 按业务收拢职责 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 将六个模块的多步行为移到明确的业务目录，保留每个客户端的状态与现有结果。

**Architecture:** 保持统一组合入口，先以消息依赖为样例，再分离吧务、贴吧、帖子、用户、客户端生命周期与内容收集。内部文件移动保留既有命名空间，手写请求和协议源文件留在原目录。

**Tech Stack:** C# 14 共享源码、C# 15 测试、MSTest、IHttpClientFactory、Google.Protobuf。

**Spec:** [v3 持续迭代与测试设计](../specs/2026-12-27-v3-maintainability-design.md)

## Global Constraints

- 只在用户另行批准实施后执行。当前仅交付调研、设计和计划。保留一个 NuGet 包、`net10.0` 与 `net11.0`、六个公开模块、构造与 DI 和工厂入口。共享部分以 C# 14 为限，测试和生成器仅用 `net11.0` 与 C# 15，无预览语法。
- 保持公开签名、默认值、返回分类、异常、取消、调用顺序和状态所有权。按[台账](../../related/parity.md)核对 `aiotieba@02a503f2`。不新增上游能力、不删除旧入口、不改生成文件、不自动更新快照。
- 未获单独授权不得执行真实场景。GitHub Actions 保持原构建边界，不加 `dotnet test`、凭据或文档构建。全仓行与分支各 100% 的门槛不下调，未达标如实报告失败。
- 先完成第一阶段，取得离线可运行的 Governance 和初始覆盖报告。保留 `Clients/TiebaClientComposition.cs` 的单客户端组合，不把服务注册分散到各业务中。

## Review Focus

- 1. 用户名解析失败或调用已取消时不能进入私信初始化。任务 1。
- 2. 并发初始化、失败重试和游标推进不能丢失前一条记录的含义。任务 2。
- 3. 提及资料缺失时按现有条件再查一次，保留重复 ID 与顺序。任务 3。
- 4. 管理操作遇到冷缓存与认证失败时不能提前发出查询或写入。任务 4。
- 5. 同一片段类型随来源不同而分类不同，保留实例关系、媒体顺序与索引。任务 8。

---

[一 · 测试与基线](./2026-12-27-v3-maintainability.md) · [二 · 业务职责](./2026-12-27-v3-business-boundaries.md) · [三 · 运行时、指南与终验](./2026-12-27-v3-runtime-and-guides.md)

## 文件分工与执行约定

- `Protocols/{Messages,Admins,Forums,Threads,Users,Client}/` 各自承担编排，公开门面与现有接口保持签名。只有状态或规则需要独立验证时才新增类型。`Api/` 的请求类、`Contracts/` 和公开模型保留。
- `AioTieba4DotNet.Tests.Governance/Behavior/<业务>/` 放置行为测试，结构检查继续放在 `Contracts/`。复用 `ForumLookupTestTransport` 的预置响应和意外请求失败机制。真实场景按资源拆分，测试项目仍串行。
- `Internal/Mapping/Models/Contents/` 负责纯映射。吧群帧读写、会话与传输验证在第三阶段。任务 1–3 先做，消息试点通过后再推进其余业务。每个批次检查本次新增和迁移路径的覆盖，沿用第一阶段任务 6 的报告方式。

在第一阶段的命令会话继续，或从根目录重新执行以下设置。测试组名用 `FullyQualifiedName~类名`。每项需要实际运行定向测试、双目标编译和完整 Governance。代码片段是具名用例的核心断言，沿用已有 MSTest 引用和命名空间，给定变量由对应场景准备。

```bash
L=AioTieba4DotNet
G=AioTieba4DotNet.Tests.Governance
P=AioTieba4DotNet.Tests.Platform
O=AioTieba4DotNet.Tests.Online
S=AioTieba4DotNet.sln
unset TIEBA_ONLINE_ENABLED TIEBA_COVERAGE_REPORT
dotnet --version
git status --short --untracked-files=all
dotnet restore "$S" --locked-mode
```

各任务的 `files` 是创建、修改、删除文件的完整允许范围，移动包含两端。先确认相关路径没有他人的未提交改动。每项独立通过以下检查后由主会话提交，使用本项的 `subject`，只提交该任务实际变动的路径。未获单独授权不推送、不操作真实账号。

```bash
dotnet build "$S" -c Release --no-restore &&
dotnet test "$G" -c Release --no-build &&
git add -- "${files[@]}" &&
git diff --cached --check -- "${files[@]}" &&
git commit -m "$subject" -- "${files[@]}" &&
git status --short --untracked-files=all
```

保持原行为时，先在旧实现通过样例，临时反转断言验证能检出偏差，再还原正确预期。新增接口或约束应先看到对应测试失败。遇到产品行为不同于设计时，保存输入与实测差异，核对[台账](../../related/parity.md)并将纠偏从结构迁移中分开。

### Task 1: 把消息对用户的依赖缩到三个查询

**Files:** 移动消息协议，新增查询接口及调用记录替身。用户协议仍独立实现全量 `IUserProtocol`。

```bash
files=($L/Protocols/{MessagesProtocol,UserProtocol}.cs
       $L/Protocols/Messages/{IMessageUserQueries,MessagesProtocol}.cs
       $G/Contracts/MessageDependencyTests.cs
       $G/Behavior/Messages/{MessageLookupTests,RecordingMessageUsers}.cs)
subject='refactor: 限定消息业务依赖的三个用户查询'
```

**Interfaces:** 构造函数改为 `MessagesProtocol(TiebaOperationDispatcher dispatcher, IMessageUserQueries users, SendChatroomMessageHandler? sendChatroomMessageAsync = null)`。`UserProtocol` 以同一实例同时实现两个接口。新接口只有以下签名，保留默认令牌。

```csharp
internal interface IMessageUserQueries
{
    Task<UserInfo> GetPanelInfoAsync(string nameOrPortrait, CancellationToken cancellationToken = default);
    Task<UserInfo> GetSelfInfoAsync(CancellationToken cancellationToken = default);
    Task<UserInfoPf> GetProfileAsync(int userId, CancellationToken cancellationToken = default);
}
```

- [ ] **1. 先锁定依赖。** `MessageDependencyTests` 用反射读取唯一构造器参数 `types`。`RecordingMessageUsers` 实现三项查询，记录 `List<string> Calls` 并返回合成用户。`MessageLookupTests` 使用从未提供网络响应的处理器。下例用户 ID 为 0，另测预取消时查询次数为 0、有效 ID 后才发现正文为空。

```csharp
// MessageLookupIsNarrow()
Assert.IsFalse(types.Contains(typeof(IUserProtocol)));
Assert.IsTrue(types.Contains(typeof(IMessageUserQueries)));
Assert.HasCount(3, typeof(IMessageUserQueries).GetMethods());
// LookupFailureDoesNotStartSend()
await Assert.ThrowsExactlyAsync<TiebaProtocolException>(() => messages.SendMessageAsync("name", "msg"));
CollectionAssert.AreEqual(new[] { "panel:name" }, users.Calls);
```

- [ ] **2. 确认失败。** 先只写排除宽接口的断言，运行 `dotnet test "$G" -c Release --filter 'FullyQualifiedName~MessageDependencyTests'`，应看到当前仍接收 `IUserProtocol`。
- [ ] **3. 替换构造器参数。** 创建接口、移动原类、调整用户协议声明，复用现有组合中的 `userProtocol`，不另建实例。
- [ ] **4. 验证。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~Message'`，重载、构造器参数类型、异常和取消测试通过。
- [ ] **5. 提交。** 用阶段开头的命令完成双目标构建、完整离线验证和本项提交。

### Task 2: 私信读取、发送和已读共享一个游标

**Files:** 移动 `MessageCursorStore`，新增 `PrivateMessageFlow`。保留群消息两个重载和按名称查询入口。

```bash
files=($L/Protocols/MessageCursorStore.cs
       $L/Protocols/Messages/{MessageCursorStore,PrivateMessageFlow,MessagesProtocol}.cs
       $G/Behavior/Messages/{MessageCursorTests,PrivateMessageFlowTests}.cs)
subject='refactor: 集中私信操作并保持客户端游标语义'
```

**Interfaces:** `PrivateMessageFlow(TiebaOperationDispatcher dispatcher, MessageCursorStore cursors)` 使用现有 `IMessagesProtocol` 对应的两个 `GetGroupMessagesAsync`、按 `long userId` 的 `SendMessageAsync`、`SetMessageReadAsync(WsMessage message, CancellationToken cancellationToken = default)` 签名。每个 `MessagesProtocol` 构造一次，名称重载在解析后委托 ID 入口。

- [ ] **1. 写表征。** 以 `TaskCompletionSource` 控制两个等待者，一次加载失败后重试成功，等待取消不得改变已完成的初始化。无私信组时 `GetRecordId` 抛 `TiebaProtocolException`，零 ID 更新无效，溢出按 `checked` 抛出。

```csharp
// RecordUsesPreviousCursorAfterUpdate()
var store = new MessageCursorStore();
store.Initialize([new WsMsgGroupInfo { GroupType = 6, GroupId = 7, LastMessageId = 10 }]);
store.Update(7, 12);
Assert.AreEqual(1001L, store.GetRecordId());
store.Update(7, 14);
Assert.AreEqual(1201L, store.GetRecordId());
// ConcurrentInitializationSharesOneLoader()
await Task.WhenAll(first, second);
Assert.AreEqual(1, loadCount);
```

- [ ] **2. 确认测试有效。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~MessageCursorTests'` 首先通过。临时将第一个预期改为 1201，应得到实际 1001 的失败，再恢复。
- [ ] **3. 迁移私信编排。** 保留现有初始化检查、私信组类型 6、失败不推进、成功更新和空群短路。
- [ ] **4. 验证。** 用阻断发送的替身验证非私信回执在初始化前失败，发送失败后游标不变，同一客户端后续读取可见更新，第二个客户端独立。`dotnet test "$G" -c Release --filter 'FullyQualifiedName~Message'` 全部通过。
- [ ] **5. 提交。** 用阶段开头的命令完成双目标构建、完整离线验证和本项提交。

### Task 3: 将吧群发送与私信分开

**Files:** 新建吧群发送流程、请求值和行为测试，保留传输层的连接职责。

```bash
files=($L/Protocols/Messages/{MessagesProtocol,ChatroomFlow}.cs
       $L/Transport/Chatrooms/{ChatroomSendRequest,BlcpChatroomSender}.cs
       $G/Behavior/Messages/{ChatroomFlowTests,RecordingMessageUsers}.cs)
subject='refactor: 隔离吧群的前置查询、提及解析与发送'
```

**Interfaces:** `ChatroomFlow(TiebaOperationDispatcher dispatcher, IMessageUserQueries users, SendChatroomMessageHandler send)` 承接原 `IMessagesProtocol.SendChatroomMessageAsync`。`internal sealed class ChatroomSendRequest` 用只读属性保存原委托前八项，按原顺序为 `Session.Account Account`、`UserInfo SelfInfo`、`ForumLevelInfo ForumLevel`、`long ChatroomId`、`ulong ForumId`、`string Text`、`IReadOnlyList<ChatroomMention>? Mentions`、`int RobotCode`。不自动生成字段打印。委托和发送器改为 `Task<bool> SendChatroomMessageHandler(ChatroomSendRequest request, CancellationToken cancellationToken)` 与 `Task<bool> BlcpChatroomSender.SendMessageAsync(ChatroomSendRequest request, CancellationToken cancellationToken)`。

- [ ] **1. 固定顺序。** 在 `ChatroomFlowTests` 用原委托记录各参数，传入 `[9L,9L]`。第一份 `UserInfoPf` 缺头像，随后两份完整，均初始化 `VImage = new VirtualImagePf()`。当两个标识均在时不执行同步，缺一个时先同步再发送。另测空列表返回 null、超出 int 范围时溢出和前置查询失败零发送。

```csharp
// MissingPortraitRetriesOnceAndRetainsDuplicateMentions()
CollectionAssert.AreEqual(new[] { "self", "level", "profile:9", "profile:9",
    "profile:9", "sync", "send" }, calls);
CollectionAssert.AreEqual(new[] { 0, 1 }, mentions.Select(m => m.Position).ToArray());
Assert.AreEqual(-1, robotCode);
// SendFailureIsNotRetried()
Assert.AreSame(failure, observed);
Assert.AreEqual(1, sendCount);
```

- [ ] **2. 验证表征。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~ChatroomFlowTests'` 先通过，去掉第二次查询的预期应失败。只使用本地 HTTP 响应和记录委托。
- [ ] **3. 抽出提及和发送。** 将提及查询拆为 `Task<IReadOnlyList<ChatroomMention>?> ResolveChatroomMentionsAsync(IReadOnlyList<long>? atUserIds, CancellationToken cancellationToken)`，保留 `checked((int)userId)` 和昵称或头像为空白时只重试一次。调用原 `HttpOnly(true)` 前置逻辑。
- [ ] **4. 验证。** 适配记录委托并验证 `request.ToString()` 不含测试正文和账号值。再次运行 `dotnet test "$G" -c Release --filter 'FullyQualifiedName~ChatroomFlowTests'`，顺序与旧路径一致。
- [ ] **5. 提交。** 用阶段开头的命令完成双目标构建、完整离线验证和本项提交。

### Task 4: 吧务只接收带上下文的身份解析能力

**Files:** 新建管理查询接口，移动管理协议并复用既有身份解析器和行为测试。

```bash
files=($L/Protocols/{AdminProtocol,ForumIdentityResolver}.cs
       $L/Protocols/Admins/{AdminProtocol,IAdminForumLookup}.cs
       $G/Contracts/{ForumLookupArchitectureContractTests,ForumLookupBehaviorContractTests}.cs)
subject='refactor: 保留身份解析上下文并缩小吧务依赖'
```

**Interfaces:** `IAdminForumLookup` 仅含 `Task<ulong> ResolveFidForOperationAsync(string operationName, TiebaOperationCapabilities capabilities, string fname, CancellationToken cancellationToken)`。`ForumIdentityResolver` 用显式实现复用现有逻辑。`AdminProtocol(TiebaOperationDispatcher dispatcher, IAdminForumLookup identityResolver)` 保持同一实例。

- [ ] **1. 锁定依赖与顺序。** 复用现有 `AssertNarrowForumDependencies`。保留 `AdminEmptyTbsFailurePreservesConfigurationErrorAndDoesNotQueryIdentity`、`AdminIdentityFailureDoesNotWriteAndRetryReusesOnlySuccessfulTbs` 及认证期间其他调用预热缓存的用例。冷启动执行两次相同管理动作只允许首次解析身份。

```csharp
// AdminOnlyAcceptsOperationScopedLookup()
AssertNarrowForumDependencies(typeof(AdminProtocol), typeof(IAdminForumLookup));
Assert.HasCount(1, typeof(IAdminForumLookup).GetMethods());
// ColdThenWarmAdminLookup()
transport.AssertComplete(LoginPath, FidPath, BlockPath, BlockPath);
```

- [ ] **2. 确认失败。** 声明接口后执行 `dotnet test "$G" -c Release --filter 'FullyQualifiedName~ForumLookup'`，应因仍接收具体解析器而失败。
- [ ] **3. 限制吧务查询依赖。** 只替换依赖，保持操作名、能力声明、缓存检查、认证准备和实际查询的顺序。已有未命中请求在等待认证时即使被其他操作预热仍执行原查询。
- [ ] **4. 验证。** 再次运行 `dotnet test "$G" -c Release --filter 'FullyQualifiedName~ForumLookup'`，所有依赖与顺序断言通过。
- [ ] **5. 提交。** 用阶段开头的命令完成双目标构建、完整离线验证和本项提交。

### Task 5: 按媒体、关系和查询收拢 Forums

**Files:** 移动贴吧协议、身份解析器及可独立运行的业务测试。保留原测试传输供跨模块样例使用。

```bash
files=($L/Protocols/{ForumIdentityResolver,ForumProtocol}.cs
       $L/Protocols/Forums/{ForumIdentityResolver,ForumProtocol,ForumMedia,ForumRelations}.cs
       $G/Contracts/ForumLookupBehaviorContractTests.cs
       $G/Behavior/Forums/{ForumLookupBehaviorContractTests,ForumMediaTests}.cs)
subject='refactor: 分离贴吧媒体与关系操作并验证共享缓存'
```

**Interfaces:** `ForumMedia(TiebaOperationDispatcher dispatcher)` 承接 `IForumProtocol` 的 `GetImageBytesAsync`、`GetImageAsync`、`GetImageByHashAsync`、`GetPortraitAsync`。`ForumRelations(TiebaOperationDispatcher dispatcher, IForumIdentityResolver identities)` 承接 `FollowAsync`、`UnfollowAsync`、`DislikeAsync`、`UndislikeAsync` 的所有现有重载。原接口文件定义参数、返回类型与默认值，逐个原样复用。`ForumProtocol` 保持查询、签到、分类和组合职责，身份解析器仍由组合入口创建。

- [ ] **1. 锁定媒体与缓存。** 用 `ForumLookupTestTransport` 创建客户端，分别传相对路径、`file:` URL 和空白值，检查校验顺序。继续执行现有正反向映射、空名、零 ID、响应 ID 与请求 ID 不同、失败不回填及跨客户端隔离样例。

```csharp
// RelativeImageUrlIsRejectedBeforeIo()
var ex = await Assert.ThrowsExactlyAsync<ArgumentException>(
    () => client.Forums.GetImageBytesAsync("relative.jpg"));
Assert.AreEqual("imageUrl", ex.ParamName);
transport.AssertComplete();
// RepeatedNameResolvesOnce()
Assert.AreEqual(101UL, await client.Forums.GetFidAsync("sample"));
Assert.AreEqual("sample", await client.Forums.GetFnameAsync(101));
transport.AssertComplete(ForumLookupTestTransport.FidPath);
```

- [ ] **2. 确认灵敏度。** 对第二个样例先调用 `transport.ExpectFid("sample", 101)`。`dotnet test "$G" -c Release --filter 'FullyQualifiedName~Forum'` 应通过，增加一次预期请求应失败。记录每个关系重载的认证、身份解析与发送先后。
- [ ] **3. 分离媒体和关系操作。** 移动媒体 URI 校验和 URL 构造，保持 HTTP 与 HTTPS 支持、尺寸枚举和请求头。关系操作按原重载委托，维持身份解析与缓存共享。保留 `GetForumLevelAsync` 中昵称初始化和本人页查询的顺序。
- [ ] **4. 验证。** 再次运行 `dotnet test "$G" -c Release --filter 'FullyQualifiedName~Forum'`，缓存、媒体、关系和错误用例通过。
- [ ] **5. 提交。** 用阶段开头的命令完成双目标构建、完整离线验证和本项提交。

### Task 6: 分离帖子读取、互动和管理操作

**Files:** 保留 `ThreadModule` 现有别名逻辑，移动原协议，提取读取与批量删除单元。

```bash
files=($L/Protocols/ThreadProtocol.cs $L/Protocols/Threads/{ThreadProtocol,ThreadReads,ThreadBatchDeletion}.cs
       $G/Behavior/Threads/{ThreadActionTests,ThreadBatchDeletionTests}.cs
       $G/Contracts/ThreadWebSocketDirectContractTests.cs)
subject='refactor: 分离帖子读取与批量管理并固定互动标志'
```

**Interfaces:** `ThreadReads(TiebaOperationDispatcher dispatcher, IForumIdentityResolver identities)` 原样承接 `IThreadProtocol` 的 `GetThreadsAsync` 两个重载、`GetPostsAsync` 和 `GetCommentsAsync`。`ThreadBatchDeletion(TiebaOperationDispatcher dispatcher, IForumIdentityResolver identities)` 承接 `DelThreadsAsync` 和 `DelPostsAsync`。`ThreadProtocol` 保留下游仍需的两个窄查询依赖与管理前置步骤。

- [ ] **1. 表征请求。** 复用 `ForumLookupTestTransport.CreateTiebaClient(true)` 和 `ExpectJson`。先预置登录成功，再检查 `/c/c/agree/opAgree`。点赞、点踩、撤赞、撤踩的 `(agree_type,op_type)` 依次为 `(2,0)`、`(5,0)`、`(2,1)`、`(5,1)`。主题、普通楼层、楼中楼的 `obj_type` 分别为 3、1、2。批量删除覆盖 0、1、30、31 个 ID、非正值和预取消，非法批次不发送。

```csharp
// UndoDisagreeOnCommentKeepsWireFlags()
Assert.AreEqual("5", fields["agree_type"]);
Assert.AreEqual("1", fields["op_type"]);
Assert.AreEqual("2", fields["obj_type"]);
// TooManyThreadsFailsBeforeAuthentication()
var ex = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
    client.Threads.DelThreadsAsync("sample", Enumerable.Range(1, 31).Select(i => (long)i).ToArray()));
Assert.AreEqual("tids", ex.ParamName);
Assert.AreEqual(31, Assert.IsInstanceOfType<int>(ex.ActualValue));
transport.AssertComplete();
```

- [ ] **2. 验证旧实现。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~Thread'` 通过。临时将撤踩的 `op_type` 改为 0，必须失败。补齐 Direct 测试对分页参数、评论数、排序、空响应、业务错误和两种传输共用请求内容的断言。
- [ ] **3. 分离阅读和批量操作。** 复用同一组包逻辑，不改变 `WebSocketPreferred`、批次大小 30、恢复列表上限 50 或 `GoodAsync` 先认证再查身份与可选分类的顺序。
- [ ] **4. 验证。** 运行 `dotnet test "$G" -c Release --filter 'FullyQualifiedName~Thread|FullyQualifiedName~ForumLookup'`，预期互动标志、批量边界、共享缓存和传输用例通过。
- [ ] **5. 提交。** 用阶段开头的命令完成双目标构建、完整离线验证和本项提交。

### Task 7: 用户资料与社交操作分开，收拢客户端生命周期

**Files:** 移动用户协议与生命周期协议。新增本人资料合并和社交操作实现，保留任务 1 的三个查询及同一用户实例。

```bash
files=($L/Protocols/{UserProtocol,ClientProtocol}.cs
       $L/Protocols/Users/{UserProtocol,SelfProfile,UserRelations}.cs
       $L/Protocols/Client/ClientProtocol.cs
       $G/Behavior/Users/SelfProfileTests.cs $G/Behavior/Client/ClientBoundaryTests.cs)
subject='refactor: 明确本人资料来源、用户关系和客户端生命周期职责'
```

**Interfaces:** `internal static UserInfo SelfProfile.Merge(UserInfo initNickname, UserInfo moIndex)` 和 `UserRelations(TiebaOperationDispatcher dispatcher)` 原样承接 `IUserProtocol` 的 `FollowAsync`、`UnfollowAsync`、`GetFollowsAsync`、`GetFansAsync`、`RemoveFanAsync` 和名称含 `Blacklist` 的成员。`IClientProtocol` 仅保留 `InitWebSocketAsync`、`InitZIdAsync` 和 `SyncAsync`。

- [ ] **1. 写字段冲突样例。** 第一个输入的用户名为 `" "`、旧昵称为 `"old"`、TiebaUid 为 8。第二个输入的 UserId 为 9、用户名为 `"fallback"`、新昵称为 `"new"`。另测第一项用户名为空字符串才回退，手机号或私信等真实数据不得作为样例。

```csharp
// MergePreservesWhitespaceAndSourcePrecedence()
var result = SelfProfile.Merge(initNickname, moIndex);
Assert.AreEqual(" ", result.UserName);
Assert.AreEqual("old", result.NickNameOld);
Assert.AreEqual("new", result.NickNameNew);
Assert.AreEqual(9L, result.UserId);
Assert.AreEqual(8L, result.TiebaUid);
// LifecycleHasNoMessageMethods()
CollectionAssert.AreEquivalent(new[] { "InitWebSocketAsync", "InitZIdAsync", "SyncAsync" },
    typeof(IClientProtocol).GetMethods().Select(x => x.Name).ToArray());
```

- [ ] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~SelfProfileTests'` 因尚未提取 `SelfProfile` 而失败。
- [ ] **3. 迁移资料与关系。** 保持昵称初始化后请求本人页，前者失败不发第二次请求。沿用 `string.IsNullOrEmpty` 与原有字段映射，其余头像、性别、计数、签名和会员状态取第二项。用合成响应核对原社交请求、权限失败与取消。
- [ ] **4. 验证。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~User|FullyQualifiedName~Client|FullyQualifiedName~Message'` 全部通过。
- [ ] **5. 提交。** 用阶段开头的命令完成双目标构建、完整离线验证和本项提交。

### Task 8: 按来源重写内容收集，冻结现有分类

**Files:** 保留五个转换入口。新增内部收集器与来源分组测试。

```bash
files=($L/Internal/Mapping/Models/Contents/{ContentMapper,ContentCollector}.cs
       $G/Behavior/Mapping/ContentSourceTests.cs)
subject='refactor: 按来源收集内容片段并保留既有分类与索引'
```

**Interfaces:** `ContentMapper.FromTbData` 的输入分别为 `ThreadInfo.Types.OriginThreadInfo`、`ThreadInfo?`、`PostInfoList.Types.PostInfoContent`、`PostInfoList` 和 `IEnumerable<PbContent>?`，都返回 `Content`。新 `ContentCollector` 提供 `void Add(IFrag fragment)`、`Content Complete()`，在加入时保留引用，最后赋连续索引，分类只由原来源分支决定。

- [ ] **1. 写来源表。** `thread` 使用 `new ThreadInfo { FirstPostContent = { new PbContent { Type = 2, Uid = 7 }, new PbContent { Type = 4 }, new PbContent { Type = 11 } } }`。`history` 用 `PostInfoList.Types.PostInfoContent` 的 `PostContent` 集合放一条 `PostInfoList.Types.PostInfoContent.Types.Abstract`，其 `Type=2`。补转发、用户历史完整记录、楼层和楼中楼的实际入口。

```csharp
// CurrentThreadClassificationIsNotUpstreamParity()
var content = ContentMapper.FromTbData(thread);
Assert.AreSame(content.Frags[0], content.Ats.Single());
Assert.AreSame(content.Frags[1], content.Texts.Single());
Assert.AreSame(content.Frags[2], content.Emojis.Single());
CollectionAssert.AreEqual(new[] { 0, 1, 2 }, content.Frags.Select(f => f.Index).ToArray());
// HistoryTreatsTypeTwoAsEmoji()
Assert.HasCount(1, ContentMapper.FromTbData(history).Emojis);
Assert.IsEmpty(ContentMapper.FromTbData(history).Ats);
```

- [ ] **2. 验证旧分类。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~ContentSourceTests'` 先绿，暂把类型 2 改按表情断言，主题用例应失败。按来源逐项固定空输入、空集合、未知类型的输出、类型 10 和 5、媒体追加顺序、首条语音、合成正文与索引。覆盖非整秒样例，不能改变当前时长精度。
- [ ] **3. 替换片段处理字典。** 用 `switch` 和 `or` 替代前三个重载的处理字典，保留各自入口的媒体和未知值处理。不要把 `FragAt` 再加入文本或二次加入 `Frags`。公开集合、现有诊断和返回类型不动。
- [ ] **4. 验证。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~Mapping|FullyQualifiedName~ContentSource'`，各来源的分类与引用通过检查。
- [ ] **5. 提交。** 用阶段开头的命令完成双目标构建、完整离线验证和本项提交。

### Task 9: 让真实在线测试按资源和副作用分组

**Files:** 在原功能目录拆出媒体读取和关系写入，独立保留普通扩展查询。新支持文件只承载多处共用的资源查找。

```bash
D=$O/Tiers/Safe/Features/ForumExtensions/Scenarios
files=($D/{ForumExtensionsScenarioTests,ForumMediaScenarioTests,ForumRelationScenarioTests,ForumScenarioFixtures}.cs
       $G/Contracts/OnlineDiscoverySafetyTests.cs)
subject='test: 分开贴吧查询、媒体和关系写入场景'
```

**Interfaces:** 复用 `OnlineSafeExecutionTestBase` 与原 `Task` 测试方法名、类别和补偿。共用助手沿用原有签名，由 `ForumScenarioFixtures` 的内部静态方法提供，不存储当前账号和测试状态。

- [ ] **1. 写发现测试。** 首次执行前将重构前的 `TestMethod.Name` 和类别清单保存到忽略提交的 `artifacts/forum-scenarios-before.txt`。对 `DiscoverableTests` 按 `TestMethod.Name` 和所有类别排序，保留任务前清单。选择原来的 `GetImageBytesAsyncDedicatedForumImageProbeReturnsRawBytes`、`FollowAsyncDedicatedForumNameUsesCompensationAudit` 对应行。

```csharp
// ForumScenarioGroupsSeparateMutationFromMedia()
Assert.AreEqual("ForumMediaScenarioTests", media.TestClass.Name);
Assert.AreEqual("ForumRelationScenarioTests", follow.TestClass.Name);
Assert.IsTrue(follow.Categories.Contains("Tier:Safe"));
```

- [ ] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~OnlineDiscoverySafetyTests'` 应显示这两行仍归原类。
- [ ] **3. 迁移场景。** 将图片与头像四个场景移至媒体类，关注、取消关注、屏蔽、解除屏蔽及其补偿移至关系类。共用的准备与清理助手保留原先失败处理，每个场景独立登记补偿。核对清理早于客户端释放。
- [ ] **4. 验证。** 重新运行 `dotnet test "$G" -c Release --filter 'FullyQualifiedName~OnlineDiscoverySafetyTests'`，并执行 `dotnet test "$O" -c Release --no-build --list-tests`。与原方法名和类别清单逐条比对，允许类型名按本项变化。清单一致且补偿用例全部通过。
- [ ] **5. 提交。** 用阶段开头的命令完成双目标构建、完整离线验证和本项提交。

进入第三阶段前，用第一阶段任务 6 的命令创建新的独立报告目录，对比消息、管理、贴吧、帖子、用户和映射的新增与变化分支。未覆盖的新增路径须先补测，不以原有总覆盖不足为由放过新缺口。
