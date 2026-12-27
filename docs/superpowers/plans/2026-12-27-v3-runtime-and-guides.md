# v3 第三阶段 · 运行时、维护指南与交付验证 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在本地验证资源所有权、并发退出和传输行为，交付可执行的项目指引与真实验收结论。

**Architecture:** 保留单客户端会话和统一调度。先通过受控任务和内存传输验证当前行为，再隔离超时、连接关闭和吧群帧处理。正式指南按实际代码与可用命令交付。

**Tech Stack:** C# 14/15、.NET 10/11、MSTest、MSBuild、Coverlet、VitePress、pnpm 10.14.0、Python 3 标准库。

**Spec:** [v3 持续迭代与测试设计](../specs/2026-12-27-v3-maintainability-design.md)

**验收记录**见[三阶段实施验收](./2026-12-27-v3-maintainability.md#三阶段实施验收)。勾选表示已执行，测试结果和未通过项以验收记录为准。

## Global Constraints

- 用户已批准按任务实施和独立审查。授权限本地开发与验证。保留一个 NuGet 包、`net10.0` 与 `net11.0`、六个公开模块、构造与 DI 和工厂入口。共享部分以 C# 14 为限，测试和生成器仅用 `net11.0` 与 C# 15，无预览语法。
- 保持公开签名、默认值、返回分类、异常、取消、调用顺序和状态所有权。按[台账](../../related/parity.md)核对 `aiotieba@02a503f2`。不新增上游能力、不删除旧入口、不改生成文件、不自动更新快照。
- 未获单独授权不得执行真实场景。GitHub Actions 保持原构建边界，不加 `dotnet test`、凭据或文档构建。全仓行与分支各 100% 的门槛不下调，未达标如实报告失败。
- 依赖第一阶段可信报告和第二阶段消息请求类型。所有新增测试使用内存替身或合成数据。保留已有协议算法、公开异常和同步 `Dispose()`，不把尚未证实的问题作为既成缺陷。

## Review Focus

- 1. 等待会话锁时取消不能改写上一次成功状态，释放外借客户端不得连带释放宿主资源。任务 1。
- 2. 调用方取消与内部超时重叠时，前者的取消语义不能丢失。写入不补发。任务 2。
- 3. 连接由监听或心跳任务发起关闭时，不能等待自身或遗留未完成的请求。任务 3。
- 4. 吧群读取遇到分段返回和中途结束时，必须区分正常拼接与流关闭。任务 4。
- 5. 构建成功但打包缺少一个目标、符号包混用或指引指向旧文件时，验收必须失败。任务 6–7。

---

[一 · 测试与基线](./2026-12-27-v3-maintainability.md) · [二 · 业务职责](./2026-12-27-v3-business-boundaries.md) · [三 · 运行时、指南与终验](./2026-12-27-v3-runtime-and-guides.md)

## 文件分工与执行约定

`Session` 管状态和锁，`Transport/Http` 管重试与超时，`Transport/WebSockets` 管退出和请求路由，`Transport/Chatrooms` 管消息构造与帧读写。`Behavior` 负责交互结果，`Contracts` 负责已批准差异和仓库约束。根文件给出全局约束，各局部指南给出工作入口，命令只在相应 README 维护。原始报告与测试包写入 `artifacts/`。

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

### Task 1: 固定状态回滚、作用域和资源所有权

**Files:** 新增会话和资源行为测试，把既有生命周期契约中重复的运行时样例迁出。保留独立的公开入口结构断言。

```bash
files=($G/Contracts/ClientLifecycleAndCompositionContractTests.cs
       $G/Behavior/Session/{SessionTransitionTests,ClientOwnershipTests}.cs
       $G/Support/ControlledHttpHandler.cs)
subject='test: 锁定会话取消回滚与客户端资源归属'
```

**Interfaces:** 使用 `TiebaClientSession.ExecuteZIdInitializationAsync(string, Func<CancellationToken,Task<string>>, CancellationToken)`、`ExecuteClientSyncAsync`、`EnsureTbsAsync`、`WarmUpWebSocketAsync` 和 `CurrentState`。测试替身 `ControlledHttpHandler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send) : HttpMessageHandler` 记录 `int SendCount` 与 `int DisposeCount`。

- [x] **1. 写并发测试。** 用 `TaskCompletionSource` 加 `RunContinuationsAsynchronously` 阻塞第一项，取消等待者，再明确释放第一项。按现有方法分别验证 TBS、ZId、客户端标识对及连接预热的互斥和成功或失败后再次调用。对标识先用 `UpdateZId("before")` 建立前态。失败后检查状态和值。不能假设所有操作都会合并并发请求。

```csharp
// FailedZIdRestoresPriorState()
var before = session.CurrentState;
await Assert.ThrowsExactlyAsync<IOException>(() => session.ExecuteZIdInitializationAsync(
    "InitZIdAsync", _ => Task.FromException<string>(new IOException("fixture"))));
Assert.AreEqual(before.ZIdState, session.CurrentState.ZIdState);
Assert.AreEqual("before", session.CurrentState.ZId);
// BorrowedClientSurvivesCoreDisposal()
using (var core = new HttpCore(borrowed)) { core.Dispose(); }
Assert.AreEqual(0, borrowedHandler.DisposeCount);
Assert.AreEqual(1, ownedHandler.DisposeCount);
```

- [x] **2. 确认约束。** 使用 `new HttpCore(new TiebaOptions(), owned, ownsHttpClient: true)` 作为对照，重复释放。`dotnet test "$G" -c Release --filter 'FullyQualifiedName~ClientOwnership|FullyQualifiedName~SessionTransition'` 应通过。反转借入与拥有的释放次数应失败。
- [x] **3. 集中资源归属样例。** 保留直接构造、同作用域相同实例、跨作用域不同实例和单例工厂创建独立客户端的测试。以合成 Cookie 在同一命名处理器池中核验容器是否共用，分开记录宿主行为和库会话状态，不能根据命名客户端推断隔离。恢复全局日志工厂，断言新日志不含测试账号、Cookie、正文或完整查询字符串。发现真实风险先列证据，禁止为通过本项改变 Cookie 配置或公开日志。
- [x] **4. 验证。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~ClientLifecycle|FullyQualifiedName~ClientOwnership|FullyQualifiedName~Session'` 所有本地样例通过。核对没有真实 HTTP 连接。
- [x] **5. 提交。** 用本阶段的命令提交资源归属断言与替身。

### Task 2: 用可控取消验证超时与回退，并精确核对现有差异

**Files:** 修改 HTTP 执行策略的内部时间入口与本地测试辅助，补重试和调度用例。仅把审核通过的固定差异写进 `WireExpectations.cs`。

```bash
files=($L/Transport/Http/TiebaHttpExecutionPolicy.cs
       $G/Contracts/{RetainedTransportParitySupport,WireParityContractTests,WireExpectations}.cs
       $G/Behavior/Transport/{HttpExecutionPolicyTests,TransportRoutingTests}.cs)
subject='refactor: 使 HTTP 超时可控并逐项验证传输差异'
```

**Interfaces:** 保留原二参构造。新增内部构造 `TiebaHttpExecutionPolicy(TimeSpan requestTimeout, int maxReadRetryAttempts, Func<TimeSpan,CancellationToken,CancellationTokenSource?> createTimeout)`。`internal static IReadOnlyList<TransportParityDiff> WireExpectations.For(string auditUnit)` 返回该行有序的差异三元组，未知行报错。

- [x] **1. 写明确的失败条件。** 只在测试内创建受控的关联令牌源，处理器报告进入后由测试触发取消。重试上限设为 1，允许重试的读第一次抛 `IOException`，第二次成功。写入同样失败只能发送一次。另测预取消、同时取消、总超时和单次请求对象不可复用。

```csharp
// CallerCancellationWinsOverTimeout()
await Assert.ThrowsAsync<OperationCanceledException>(() => canceledCall);
await Assert.ThrowsExactlyAsync<TiebaTimeoutException>(() => timeoutOnly);
// RetryOwnsOneBudgetAndTwoRequests()
Assert.AreEqual(1, timeoutFactories);
Assert.AreEqual(2, requests.Count);
Assert.AreNotSame(requests[0], requests[1]);
Assert.AreEqual(1, writes.SendCount);
// AutomaticFallbackIsObserved()
CollectionAssert.AreEqual(new[] { "ws.connect", "http.execute" },
    await RetainedTransportParitySupport.CaptureFallbackPathAsync("get_last_replyers"));
```

- [x] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~HttpExecutionPolicyTests'` 应因缺三参构造失败。单独保存原九条 `WireParityContractTests` 样例的实际差异，只能来自固定离线输入。对照现有预期和历史行为人工逐行审阅。
- [x] **3. 实现受控时间。** 原构造复用现有 `CancelAfter` 逻辑，无限时返回 null。整次操作只创建并释放一次源。移除 1 毫秒对 50 毫秒的竞争，测试在令牌触发后结束，保留 `<unknown-uri>` 等既有归一化信息。`Auto` 下仅按现有 `WebSocketException`、`TiebaWebSocketUnavailableException` 条件回退。验证 `WebSocketOnly`、发送后连接丢失、业务错误和调用方取消的 HTTP 计数为零。
- [x] **4. 收紧逐条差异检查。** 按 `AuditUnit` 逐行比较完整 `Path/Expected/Actual`、掩码列表与数量。新增 `WireRowsMatchReviewedDifferences`，逐项调用 `CollectionAssert.AreEqual(WireExpectations.For(row.AuditUnit).ToArray(), row.Comparison.Diffs.ToArray())`。不得自动重录或把旧上游样例改称最新版实测。
- [x] **5. 验证。** 测试中临时多加和删去一项，均应失败，恢复后运行 `dotnet test "$G" -c Release --filter 'FullyQualifiedName~Transport|FullyQualifiedName~ExecutionPolicy|FullyQualifiedName~Parity'`，预期全部通过。
- [x] **6. 提交。** 按本阶段命令提交时间入口和已审阅差异。

### Task 3: 异步观察 WebSocket 后台任务

**Files:** 仅改引擎内部的等待方式。新增可控连接替身和关闭契约，保留原连接上下文、路由器与延迟接口。

```bash
files=($L/Transport/WebSockets/TiebaWebSocketEngine.cs
       $G/Behavior/Transport/{WebSocketShutdownTests,ControlledWebSocketConnection}.cs)
subject='refactor: 异步等待连接后台任务并保留关闭错误顺序'
```

**Interfaces:** 将现有同步返回改为 `internal static Task<Exception?> TiebaWebSocketEngine.ObserveBackgroundTaskAsync(Task? task, CancellationToken cancellationToken, bool shouldAwait)`。用 `ControlledWebSocketConnection` 实现 `ITiebaWebSocketConnection` 与 `ITiebaWebSocketConnectionFactory`，仅针对单次连接，记录关闭次数。复用 `TiebaWebSocketConnectionContext.TryBeginShutdown()`。

- [x] **1. 固定边界。** 监听、心跳、外部关闭分别作为发起者。`blocked` 为尚未完成的 `TaskCompletionSource`。连接生命周期被取消与无关任务取消分开测。模拟同时出现关闭、监听和心跳错误时的报告次序，实际预期按原 `CombineFailures` 保留。

```csharp
// ObserverYieldsAndDoesNotWaitOnItself()
Assert.IsNull(await TiebaWebSocketEngine.ObserveBackgroundTaskAsync(blocked.Task, default, false));
var pending = TiebaWebSocketEngine.ObserveBackgroundTaskAsync(blocked.Task, default, true);
Assert.IsFalse(pending.IsCompleted);
var failure = new IOException("fixture");
blocked.SetException(failure);
Assert.AreSame(failure, await pending);
// ExactlyOneOwnerClosesConnection()
Assert.AreEqual(1, connection.CloseCount);
Assert.AreEqual(1, connection.DisposeCount);
```

- [x] **2. 确认失败并排查原行为。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~WebSocketShutdownTests'` 先因观察器不可访问且非异步返回而失败。另以可控连接重放发送后无响应、调用方取消、正常关闭、关闭被取消及故障退出。用发送屏障确定请求已登记，检查请求任务和推送枚举终态，清理时主动取消未决测试任务。测试设置总时限保护，不能靠定时睡眠判定顺序。
- [x] **3. 替换同步等待。** 原有 `shouldAwait=false` 与空任务立即完成。实际等待使用 `await task.ConfigureAwait(false)`，保留已识别异常的顺序和范围。先观察监听再观察心跳，发起者跳过自身。维持公开同步释放入口及单一关闭所有者，不把所有取消吞掉。验证关闭期间新请求不会写入已释放的连接。
- [x] **4. 核验退出状态。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~WebSocket|FullyQualifiedName~TransportRouting'`。特别检查正常关闭时 `Router.Complete()` 与故障时 `FailPending` 的不同作用。若旧路径确有悬挂，单独保留复现、影响和预期终态决策，不能靠改变异常类型、自动重发或忽略失败满足验收。未解决前不得宣称关闭完整性通过，其他独立任务可继续。
- [x] **5. 提交。** 结构调整通过本阶段验证后独立提交，不能包含未经同意的行为修复。

### Task 4: 单独测试吧群消息构造与帧读写

**Files:** 连接和协议流程留在发送器。将帧 I/O 与可确定的消息字段移出。

```bash
files=($L/Transport/Chatrooms/{BlcpChatroomSender,ChatroomFrames,ChatroomPayload}.cs
       $G/Behavior/Transport/{ChatroomFramesTests,ChatroomPayloadTests}.cs)
subject='refactor: 隔离吧群帧流与消息内容构造'
```

**Interfaces:** `ChatroomFrames.WriteAsync(Stream stream, byte[] rpcBody, byte[] lcmBody, CancellationToken cancellationToken)` 返回 `Task`。`ChatroomFrames.ReadAsync(Stream stream, CancellationToken cancellationToken)` 返回 `Task<(RpcMeta RpcMeta, byte[] LcmBody)>`。`ChatroomPayload.Build(ChatroomSendRequest request, long triggerId, long uk, TimeProvider clock)` 返回 `JObject`。沿用第二阶段任务 3 的请求类型。

- [x] **1. 写内存样例。** 使用 `RpcMeta { CorrelationId = 7 }` 的现有序列化输出和 `new byte[] { 1, 2 }`。内存流每次最多返回一字节。单独验证错误前缀、非法长度、截断流、读取取消及当前压缩分支。

```csharp
// PartialReadsRoundTrip()
var frame = await ChatroomFrames.ReadAsync(fragmented, default);
Assert.AreEqual(7L, frame.RpcMeta.CorrelationId);
CollectionAssert.AreEqual(new byte[] { 1, 2 }, frame.LcmBody);
// TruncationPreservesException()
await Assert.ThrowsExactlyAsync<EndOfStreamException>(
    () => ChatroomFrames.ReadAsync(truncated, default));
```

- [x] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~Chatroom'` 应因缺新类失败。固定测试时钟为 Unix 秒 1700000000，用合成账号、空提及与重复提及、`robotCode=-1` 和有值分支记录原 JSON 的字段、嵌套内容、顺序及类型。
- [x] **3. 提取消息和流操作。** 生产调用传 `TimeProvider.System`，保留取时位置。`LoginPayload` 仍是发送器私有类型，只传两个已有值。将消息字段及其纯构造辅助移入 `ChatroomPayload`，流方法从 `SslStream` 放宽到 `Stream`，传输继续使用原连接。避免复制协议算法或写入正文日志。
- [x] **4. 验证。** 对 JSON 使用 `JToken.DeepEquals` 和明确的字段顺序断言。`dotnet test "$G" -c Release --filter 'FullyQualifiedName~Chatroom'` 通过，断言不依赖系统时间。
- [x] **5. 提交。** 按本阶段命令提交，保持现有传输格式。

### Task 5: 分阶段恢复分析器与可空检查

**Files:** 统一生成文件排除，保留手写测试的命名及发现检查。仅处理可在本任务独立验证的配置，历史诊断逐条分派到责任项目。

```bash
files=(.editorconfig Directory.Build.props
       $G/Contracts/{OnlineStyleContractTests,OnlineProjectLayoutContractTests}.cs)
subject='build: 统一生成代码识别并提供可复核的分析器检查'
```

**Interfaces:** 新增本地 MSBuild 属性 `RunMaintenanceAnalysis=true`。读取已有 `AnalysisLevel=latest-recommended`、`AnalysisMode=Recommended`，保留 `net10.0` 的 `LangVersion=14.0` 和 `net11.0` 的 `15.0`。不改 Actions。

- [x] **1. 锁定生成目录。** 在 `OnlineProjectLayoutContractTests` 用仓库实际跟踪的生成文件头与大小写不敏感的目录集合互证。`paths` 以正斜杠规范化。另查 `.github/codeql/config.yml` 已同时包含两种大小写。

```csharp
// BothGeneratedDirectorySpellingsAreExcluded()
Assert.Contains("[AioTieba4DotNet/**/Protobuf/**/*.cs]", config);
Assert.Contains("[AioTieba4DotNet/**/protobuf/**/*.cs]", config);
CollectionAssert.AreEquivalent(generatedByHeader, generatedByDirectory);
```

- [x] **2. 确认失败与基线。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~OnlineProjectLayout'` 当前应缺小写规则。在生效前按下列命令生成对照结果，按项目、TFM、诊断号和源位置汇总，剔除 MSBuild 重复摘要，保留原始日志。

```bash
mkdir -p artifacts/analysis
dotnet build "$S" -c Release --no-restore --no-incremental -p:RunAnalyzersDuringBuild=true -p:EnforceCodeStyleInBuild=true > artifacts/analysis/before.log 2>&1
```

- [x] **3. 渐进收敛。** 在 `.editorconfig` 为小写路径添加同样的 `generated_code = true`。在 `Directory.Build.props` 按显式属性启用分析与代码风格。优先处理生命周期、可空性和 MSTest 行为诊断。检查每个测试项目全部手写文件的可空上下文后，再按项目启用 `Nullable=enable`。分析器已有等价约束且负例可验证时，才删除对应文本扫描。不能删除只由仓库约束的工具规则。保留 C# 14 的共享显式状态、集合表达式和模式匹配，仅在 `net11.0` 使用带比较器的集合构造参数。
- [x] **4. 核验。** `dotnet build "$S" -c Release --no-restore --no-incremental -p:RunMaintenanceAnalysis=true > artifacts/analysis/after.log 2>&1`，检查退出码与新增诊断。单项目已清零或逐项处置后才在该项目恢复普通构建分析，跨项目遗留问题列出归属，不能全局降级。
- [x] **5. 提交。** 按本阶段命令提交经验证的配置，确保旧项目没有新增警告。

### Task 6: 全面重写 AGENTS.md 和维护入口

**Files:** 改写既有根、库和生成器指南，缩短 Junie 入口，新建三个测试相关项目和 docs 的局部指南。规范示例回到实际维护它的 README。

```bash
files=(AGENTS.md .junie/guidelines.md "$L/AGENTS.md" ProtoGenerator/AGENTS.md
       "$G/AGENTS.md" "$P/AGENTS.md" "$O/AGENTS.md" docs/AGENTS.md
       README.md ProtoGenerator/README.md "$G/README.md" "$P/README.md" "$O/README.md"
       "$G/Contracts/Baselines/README.md" docs/.vitepress/config.mts)
subject='docs: 按任务重写根指引与库、生成器、测试和文档维护指南'
```

**Interfaces:** 根文件的任务索引链接所有局部指南。每份局部指南按“适用工作、先读文件、修改边界、最小验证、禁止事项”组织。用户操作命令链接到对应 README。`docs/AGENTS.md` 与 `superpowers/{plans,specs}/` 都排除在站点之外。

- [x] **1. 先检查现行入口。** 从仓库根目录执行以下只读检查。预期首次缺失四份局部指南或根索引对应链接。每次修改后重跑，直至成功。

```bash
python3 - <<'PY'
from pathlib import Path
import re
root = Path("AGENTS.md").read_text(encoding="utf-8-sig")
areas = ["AioTieba4DotNet", "ProtoGenerator", "docs"] + [
    "AioTieba4DotNet.Tests." + name for name in ("Governance", "Platform", "Online")]
paths = [Path(x) / "AGENTS.md" for x in areas]
assert not [str(p) for p in paths if not p.is_file() or str(p) not in root]
for p in [Path("AGENTS.md"), Path(".junie/guidelines.md"), *paths]:
    body = p.read_text(encoding="utf-8-sig")
    for link in re.findall(r"\]\(([^)#]+)", body):
        if not link.startswith(("https://", "http://")):
            assert (p.parent / link).exists(), (p, link)
    assert not re.search(r"(?<![\w.])Client\.cs\b|Attributes/|docs/todo\.md", body), p
print("guide paths and links OK")
PY
```

- [x] **2. 先写局部文件。** 采用下表的内容与验收动作，开头用一句话说明该目录做什么。技术标识符按源码大小写，正文用简体中文。

| 文件 | 需要写清的本地决定 | 走读证据 |
| --- | --- | --- |
| `AioTieba4DotNet/AGENTS.md` | 从六个 `Contracts` 和 `Modules` 到协议业务目录、请求族、映射与状态的查找顺序。组合入口、窄查询、认证/取消/回退、支持的语法、禁止手改生成文件 | 从 `IMessagesModule` 找到 `PrivateMessageFlow` 及 `MessageCursorTests`。分清 `client.Client` 与旧文件名 |
| `ProtoGenerator/AGENTS.md` | 唯一真源为 `.proto`，根目录发现、排序、工具版本与 PATH 回退、参数、退出码和重复生成 | 由 `GetForumDetail/protobuf` 定位源文件、派生物及生成器测试 |
| `AioTieba4DotNet.Tests.Governance/AGENTS.md` | `Behavior`、`Contracts`、`Support` 区别，本地替身、双目标只读快照、场景发现、覆盖口径和负例 | 干净检出直接运行 Governance，明确缺目标文件会失败 |
| `AioTieba4DotNet.Tests.Platform/AGENTS.md` | 开关在配置前，环境覆盖顺序、合成输入、能力检查、审计、脱敏、共享路径 | 用空字典和临时模板复核跳过、失败、取消及补偿 |
| `AioTieba4DotNet.Tests.Online/AGENTS.md` | 显式开关、选择 Tier 与 Api、独立资源、串行、清理顺序、权限、不可撤回私信与推荐配额 | 仅列举 Safe 和 Restricted，检查筛选与覆盖矩阵一致 |
| `docs/AGENTS.md` | README、用户教程、ADR、对齐台账、覆盖矩阵、发布迁移、历史记录、内部设计各自用途，导航与站点本地验证 | 上游版本只改台账，公开用法核对模块参考及技能示例，不把历史记录作为当前规则 |

- [x] **3. 写根索引和兼容入口。** 根文件按“先选任务、产品与上游边界、验证和真实写入、提交与发布”排列。保留主会话本地提交授权、中文 Conventional Commit、子代理只回报、禁止无授权推送/改历史/跳过检查。保留实际存在的工具管理区，勿将会话注入的搜索说明手工复制到仓库。按当前 Junie 指南 11 节逐项核对归属，包括旧入口删除评估和 SemVer，再将 `.junie/guidelines.md` 缩减为相对链接与写入风险提示。根入口提醒 Codex 从根启动时主动读局部指引。
- [x] **4. 同步使用入口。** 测试 README 分别持有环境、场景、离线与覆盖命令。快照 README 分开历史出处和现行路径。在 `srcExclude` 追加 `AGENTS.md`，保留两项现有内部目录排除。
- [x] **5. 验证。** 重复步骤 1，运行 `pnpm --dir docs run build`，检查 `test ! -e docs/.vitepress/dist/AGENTS.html`。手工反查现行文档中所有 `dotnet test`、`Tier:Safe`、`ThreadWebSocketOnlineContractTests` 和 `Client.cs` 的命中，避免误删迁移历史。
- [x] **6. 提交。** 运行本阶段提交命令，核对 7 份 `AGENTS.md` 与 Junie 指引，保持源码与站点其他配置不变。

### Task 7: 从干净检出验收包、默认运行和覆盖结论

**Files:** 补强现有本地制品验证脚本，不增加工作流步骤。将覆盖结果登记在第一阶段的记录表。后者单独提交，不打包原始测试产物。

```bash
files=(.github/scripts/validate-package-artifacts.sh)
subject='build: 核验双目标库、XML 文档和符号包内容'
```

**Interfaces:** 保留 `bash .github/scripts/validate-package-artifacts.sh <artifact-dir> <expected-package-stem>`，成功返回 0，校验失败返回非零。使用现有发布环境可用的 ZIP 读取工具，脚本不还原依赖、不执行测试、不上传。当前打包作业在 `ubuntu-latest` 上运行。复用 Python 3 标准库 `zipfile` 与 `xml.etree.ElementTree`，先确认该环境可用 `python3`。

- [x] **1. 先生成本地验收产物。** 在独立、干净的已授权实施工作区执行。使用本地预发布版本，确保构建与打包一致。

```bash
mkdir -p artifacts
packages=$(mktemp -d "$PWD/artifacts/v3-pack.XXXXXXXX")
version=3.0.0-local
stem=AioTieba4DotNet.$version
dotnet restore "$S" --locked-mode
dotnet build "$S" -c Release --no-restore -p:Version="$version"
dotnet pack "$L/$L.csproj" -c Release --no-build --no-restore --output "$packages" -p:Version="$version"
bash .github/scripts/validate-package-artifacts.sh "$packages" "$stem"
```

- [x] **2. 验证原脚本的漏检。** 使用以下负例。对照包不动，两个名称和数量不变，只在临时目录删除压缩包中的一项。旧脚本会误通过，新脚本应返回非零并点名缺失条目。

```bash
bad=$(mktemp -d "$PWD/artifacts/v3-negative.XXXXXXXX")
python3 - "$packages" "$bad" <<'PY'
from pathlib import Path
from zipfile import ZipFile
import sys
dst = Path(sys.argv[2])
for src in Path(sys.argv[1]).iterdir():
    if src.suffix not in {".nupkg", ".snupkg"}:
        continue
    with ZipFile(src) as z, ZipFile(dst/src.name, "w") as out:
        for item in z.infolist():
            if item.filename != "lib/net10.0/AioTieba4DotNet.dll":
                out.writestr(item, z.read(item))
PY
bash .github/scripts/validate-package-artifacts.sh "$bad" "$stem"
```

- [x] **3. 收紧校验。** 校验主包精确含两目标各自的 `lib/<tfm>/AioTieba4DotNet.dll`、同名 XML、README、icon、正确包 ID 与版本和两个依赖组。核对符号包 ID、版本与两个同路径 PDB。拒绝测试、生成器和 Python 文件混入。
- [x] **4. 复验。** 以缺少 XML、错版符号包和仅大小写不同的路径重复负例，均应失败。对照包必须通过，`bash -n .github/scripts/validate-package-artifacts.sh` 返回 0。
- [x] **5. 提交。** 按本阶段命令提交脚本。
- [x] **6. 最终回归。** 重新确认 `TIEBA_ONLINE_ENABLED` 未设置。以第一阶段任务 2 的验证顺序运行发现、离线和默认测试，逐件核对 TRX，执行任务 4 的生成一致性和任务 6 的独立覆盖率命令。核验第二阶段新增分支、第三阶段分析器差异、双目标元数据、包内容和文档构建。`git diff --check` 与 `git status --short --untracked-files=all` 排除无关变动，确认 `.github/workflows/` 中没有新增测试。不得将本地包发布。
- [x] **7. 分开报告。** 将最终提交号、测试执行与跳过数、两模块行和分支计数、全仓实测门槛结果、历史缺口、未验证环境写到[第一阶段的覆盖记录](./2026-12-27-v3-maintainability.md#覆盖记录的唯一位置)。有任一新缺口、未决生命周期问题、缺失报告或意外写入时，标出失败项。历史缺口获准另排也不能让全仓检查虚报成功。
- [x] **8. 提交验收记录。** 核对真实服务仍未执行，文档构建后按路径提交。

```bash
record=docs/superpowers/plans/2026-12-27-v3-maintainability.md
git add -- "$record" &&
git diff --cached --check -- "$record" &&
git commit -m 'docs: 记录重构验收证据与历史覆盖缺口' -- "$record"
git status --short --untracked-files=all
```
