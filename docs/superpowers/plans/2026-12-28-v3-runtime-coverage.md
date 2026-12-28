# v3 第二阶段 · 传输、会话与生成器 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 补齐运行时和生成器的可执行路径，基线缺 479 行、212 分支。

**Architecture:** 从合成输入或本机对端进入真实实现。操作边界使用现有工厂、受控任务和可注入的最小内部依赖。

**Tech Stack:** .NET SDK 11.0.101、C# 14/15、MSTest 4.5.3、Coverlet MSBuild 10.1.1、Bash。

**Spec:** [关闭契约与覆盖率设计](../specs/2026-12-28-v3-websocket-and-coverage-design.md)（已确认，提交 `a347bf8`）。

## Global Constraints

- 保留六个公开模块、双目标、签名、默认值和既有语义，仅修复设计指定的关闭故障。库共享源兼容 C# 14，测试及生成器使用 net11.0 和 C# 15。禁止预览、改快照、改生成文件、发布和推送。
- 只用合成输入、内存替身及有界本机回环，禁用外部请求与真实账号。不得关闭生产证书验证、引入只供测试命中的生产分支或用睡眠决定时序。
- 保持两个程序集全仓行、分支各 100% 的门槛和现有排除。每项以最新报告为准，记录实际分母与遗漏。未达标的全仓报告必须标失败。每项由新实施者和不同的审查者执行，主会话负责核验和按路径本地提交。

## Review Focus

1. 握手、发送和服务端关闭失败必须区分发送前后，任务 1。
2. 跨帧消息及远端关闭，任务 2。
3. TLS 或取令牌失败不能发送业务数据，任务 3。
4. 重试、认证和取消状态不能泄漏给下次调用，任务 5、6。
5. 进程失败、取消和路径含空格时不能改真实仓库，任务 8。

---

[一 · 关闭](./2026-12-28-v3-websocket-shutdown.md) · [二 · 运行时](./2026-12-28-v3-runtime-coverage.md) · [三 · 业务](./2026-12-28-v3-business-coverage.md) · [四 · 映射与终验](./2026-12-28-v3-mapping-coverage.md)

## 文件分工与验证

任务 1–3 管 WebSocket 与吧群，4–5 管 HTTP 及调度，6–7 管会话、配置及内部组件，8 管独立生成器。每项仅承担列出的责任。对运行时的生产改动保留前后对照。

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

### Task 1: 引擎、路由和帧

**Files:**
- 核对或修改 `AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketDelayStrategy.cs`、`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketEngine.cs`、`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketFrameCodec.cs`、`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketMessageRouter.cs`、`AioTieba4DotNet/Transport/WebSockets/WebsocketCore.cs`、`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketConnectionContext.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Transport/WebSocketEngineTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/WebSocketFrameTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/ControlledWebSocketConnection.cs`。

**Interfaces:**
- Consumes: `Task ConnectAsync(CancellationToken cancellationToken = default)`、`Task SendAsync(WSReq req, CancellationToken cancellationToken = default)` 和第一阶段的跟踪发送。
- Produces: `WebSocketEngineTests`、`WebSocketFrameTests` 覆盖路由与引擎全部余项。

- [ ] **1. HandshakePrecedesBusinessSend 与 UnknownResponseBecomesPush 分别断言命令顺序和未知 ID**

```csharp
Assert.AreEqual(1001, commands[0]);
Assert.AreEqual(42, commands[1]);
Assert.AreEqual(92, push.ReqId);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~WebSocket"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 覆盖有无账号、握手前后、连接复用与过期、原始和跟踪发送、响应错序和迟到、心跳、分片上层帧、服务器关闭、取消及各异常映射。核对压缩与既有协议编解码往返、短帧和损坏输入。不得因合并异常处理改变捕获集。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 补齐连接握手收发及帧处理的离线验证'`

### Task 2: 具体 WebSocket 适配器

**Files:**
- 核对或修改 `AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketConnection.cs`、`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketOptions.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Transport/ClientWebSocketConnectionTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/LoopbackWebSocketPeer.cs`。

**Interfaces:**
- Consumes: `ITiebaWebSocketConnection CreateConnection()`、`Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken)`。
- Produces: 局部夹具 `LoopbackWebSocketPeer` 仅绑定回环动态端口并提供 `Uri Endpoint`。

- [ ] **1. FragmentedMessageThenClose 接收超过 4096 字节的多段消息并确认关闭**

```csharp
Assert.AreEqual("chat", negotiatedProtocol);
CollectionAssert.AreEqual(expected, await connection.ReceiveAsync(deadline));
Assert.IsNull(await connection.ReceiveAsync(deadline));
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~ClientWebSocketConnectionTests"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 实测请求头、原始发送、异步关闭双方、重复关闭、发送锁串行和取消后释放。禁用外部代理影响，终止监听器，保证测试异常也清理。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 在本机回环验证 WebSocket 适配器'`

### Task 3: 吧群连接与令牌生命周期

**Files:**
- 核对或修改 `AioTieba4DotNet/Transport/Chatrooms/BlcpChatroomSender.cs`、`AioTieba4DotNet/Transport/Chatrooms/ChatroomSendRequest.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Transport/ChatroomConnectionTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/ChatroomPayloadTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/LoopbackChatroomPeer.cs`。

**Interfaces:**
- Consumes: `Task<bool> SendMessageAsync(ChatroomSendRequest request, CancellationToken cancellationToken)` 和 `Task<bool> SendConnectedAsync(Stream stream, ChatroomSendRequest request, string token, CancellationToken cancellationToken)`。
- Produces: 保留默认构造，内部传入端点、局部 TLS 选项及 `Func<HttpClient>`，或等价的按实例连接依赖。

- [ ] **1. TokenFailureStopsBeforeHandshake 和 TlsFailureDoesNotFetchToken 固定失败顺序**

```csharp
Assert.AreEqual(1, tokenHandler.SendCount);
Assert.AreEqual(0, peer.BusinessFrames);
Assert.AreEqual(1, tokenHandler.DisposeCount);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Chatroom"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 回环 TLS 使用仅在该测试有效的信任链，验证真实默认配置未放宽。成功、缺字段、空令牌、HTTP 错误、取消和失败均观察顺序及资源释放。覆盖协议参数和空、整组、尾组数据的现有转换行为。先验证再消除重复判断。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 离线验证吧群连接和令牌请求的资源边界'`

### Task 4: HTTP 请求元数据与头部规范化

**Files:**
- 核对或修改 `AioTieba4DotNet/Transport/Http/TiebaHttpParityHandler.cs`、`AioTieba4DotNet/Transport/Http/TiebaHttpRequestFactory.cs`、`AioTieba4DotNet/Transport/Http/TiebaHttpRequestMetadata.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Transport/HttpParityHandlerTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/HttpRequestFactoryTests.cs`。

**Interfaces:**
- Consumes: `void Apply(HttpRequestMessage request, TiebaHttpRequestKind requestKind, Account? account)` 与 `TiebaHttpParityHandler(HttpMessageHandler innerHandler)`。
- Produces: 用 `HttpMessageInvoker` 和 `ControlledHttpHandler` 捕获最终请求，无新增公开接口。

- [ ] **1. ExplicitCookieWinsAndImageRefererIsNormalized 固定已有头与图片域的差异**

```csharp
Assert.AreEqual("preset=1", cookie);
Assert.AreEqual("tieba.baidu.com", imageReferer);
Assert.AreEqual(1, handler.SendCount);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Http"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 按显式及推断类型验证表单、proto、网页、图片及自定义主机、缺 URI 和空账户。分别校验两个合成字段有无、手写头优先级及外域不携带。经证明重复的 URI 判空改为传递已验证的 URI。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 锁定 HTTP 请求分类和头部归一化行为'`

### Task 5: 重试边界与调度路径

**Files:**
- 核对或修改 `AioTieba4DotNet/Transport/Http/HttpCore.cs`、`AioTieba4DotNet/Transport/Http/TiebaHttpErrorNormalizer.cs`、`AioTieba4DotNet/Transport/Http/TiebaHttpExecutionPolicy.cs`、`AioTieba4DotNet/Transport/TiebaOperationDispatcher.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Transport/HttpExecutionPolicyTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/TransportRoutingTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/HttpBoundaryTests.cs`。

**Interfaces:**
- Consumes: `Task<HttpResponseMessage> SendAsync(HttpClient httpClient, Func<CancellationToken, Task<HttpRequestMessage>> requestFactory, bool allowRetry, TiebaHttpRequestKind requestKind, CancellationToken cancellationToken = default)`。
- Produces: 保留 `TiebaHttpExecutionPolicy`、`TiebaOperationDispatcher` 的异常和回退契约。

- [ ] **1. InvalidOperationIsNeverRetried 与 UnsupportedPathDoesNotExecute 验证失败次数**

```csharp
Assert.AreEqual(1, attempts);
Assert.AreEqual(0, fallbackCalls);
Assert.AreSame(original, normalizedTiebaError);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Http|FullyQualifiedName~TransportRoutingTests"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 覆盖未支持枚举和空委托、原异常直通、工厂失败、超时、预取消、一次写入。验证 int.MaxValue 配置在 Debug 和 Release 的旧异常及零次构造和发送。不可达重试条件只允许在等价证据后化简。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 补齐重试终止和传输选择边界'`

### Task 6: 客户端和会话状态

**Files:**
- 核对或修改 `AioTieba4DotNet/Session/Account.cs`、`AioTieba4DotNet/Session/TiebaClientSession.cs`、`AioTieba4DotNet/Session/TiebaSessionState.cs`、`AioTieba4DotNet/Clients/TiebaClient.cs`、`AioTieba4DotNet/Contracts/TiebaOptions.cs`、`AioTieba4DotNet/Exceptions/TiebaUnsupportedOperationException.cs`、`AioTieba4DotNet/TiebaLogging.cs`、`AioTieba4DotNet/VersionInfo.cs`、`AioTieba4DotNet/Internal/Mapping/TiebaOptionsValidationService.cs`、`AioTieba4DotNet/Internal/Mapping/TiebaOptionsValidator.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Session/AccountInitializationTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Session/SessionTransitionTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Client/ClientBoundaryTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Client/OptionsAndDiagnosticsTests.cs`。

**Interfaces:**
- Consumes: `TiebaSessionState FromAccount(Account? account)`、`ValidateOptionsResult Validate(string? name, TiebaOptions options)`。
- Produces: 测试异常类型、选项、版本、日志、懒加载和状态发布，不新增公开类型。

- [ ] **1. ConcurrentReadersShareInitialization 和 InvalidTbsDoesNotPublishReady 覆盖首次与再次访问**

```csharp
Assert.AreSame(first, second);
Assert.IsTrue(failedValidation.Failed);
Assert.IsFalse(string.IsNullOrWhiteSpace(version));
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Session|FullyQualifiedName~Behavior.Client"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 用可控屏障驱动首次竞争与缓存命中，检查各会话独立、更新失败不发布 ready。禁用对节奏或随机碰撞的依赖，必要时等价提取共享的延迟初始化。验证 null 入口、配置、异常构造及日志恢复。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 覆盖会话初始化和客户端配置边界'`

### Task 7: 内部基础组件

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/AsyncInit.cs`、`AioTieba4DotNet/Internal/Const.cs`、`AioTieba4DotNet/Internal/Rc4.cs`、`AioTieba4DotNet/Internal/TbCrypto.cs`、`AioTieba4DotNet/Internal/Utils.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Client/InternalUtilityTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Client/AsyncInitTests.cs`。

**Interfaces:**
- Consumes: `Task<T> AsyncInit<T>.GetAsync()`、`void SetValue(T value)`、`int Utils.TbNumToInt(string tbNum)`。
- Produces: 固定正常、空值、格式异常、异步失败恢复及现有合法编解码结果。

- [ ] **1. RetryAfterFactoryFailurePublishesOnlySuccess 使用两次加载和一次缓存读取**

```csharp
Assert.IsFalse(beforeRetry);
Assert.AreSame(value, await state.GetAsync());
Assert.AreEqual(2, loads);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~InternalUtilityTests|FullyQualifiedName~AsyncInitTests"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 覆盖预载、并发、错误后重试、计数与格式转换、空输入和合法长度分组。协议辅助仅用合成数据做既有功能和互操作验证，不修改协议或算法。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 覆盖内部辅助方法的正常和失败路径'`

### Task 8: 生成器入口与进程

**Files:**
- 核对或修改 `ProtoGenerator/Program.cs`、`ProtoGenerator/ProtoGenerationPlanner.cs`、`ProtoGenerator/ProtoGenerationTarget.cs`、`ProtoGenerator/ProtoGeneratorApp.cs`、`ProtoGenerator/ProtocExecutor.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Generator/ProtoGenerationTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Generator/ProtocProcessTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Generator/GeneratorEntryTests.cs`。

**Interfaces:**
- Consumes: `Task<int> ProtoGeneratorApp.RunAsync(string baseDirectory, TextWriter output, CancellationToken cancellationToken)` 与 `IProtocExecutor.GenerateAsync`。
- Produces: 保留 `ProtocExecutor()` 和工具优先次序，必要时增加按实例的 `ProtocExecutor(Func<Process, bool> start)`。

- [ ] **1. RealToolWritesOnlyTemporaryOutput 与 ProcessStartFailureIsReported 核验错误及输出**

```csharp
Assert.IsFalse(failure.Succeeded);
Assert.IsFalse(string.IsNullOrWhiteSpace(failure.FailureReason));
Assert.AreEqual(1, exitCode);
```

- [ ] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Generator"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [ ] **3. 完成本项行为验证。** 隔离运行实际入口与已锁定的本地 protoc，仅写临时工程。验证空输入、缺目录、顺序、无工具、启动返回 false、不同异常、输出与取消。进程全局设置如需临时变更应串行并恢复。以同一轮 JSON 核对入口命中，确认生成快照不变。

- [ ] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [ ] **5. 独立审查通过后由主会话提交。** `subject='test: 覆盖协议生成器入口与进程退出语义'`
