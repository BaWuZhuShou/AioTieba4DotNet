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

主会话核对变更、测试结果和文件归属后，将本项实际变更的路径存入 Bash 数组 `files`，使用每项末尾的 `subject` 创建本地提交。独立审查按提交区间进行，修正另作提交并复审。审查通过后才完成该项，阶段末统一更新计划勾选和实测记录。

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

- [x] **1. HandshakePrecedesBusinessSend 与 UnknownResponseBecomesPush 分别断言命令顺序和未知 ID**

```csharp
Assert.AreEqual(1001, commands[0]);
Assert.AreEqual(42, commands[1]);
Assert.AreEqual(92, push.ReqId);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~WebSocket"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 覆盖有无账号、握手前后、连接复用与过期、原始和跟踪发送、响应错序和迟到、心跳、分片上层帧、服务器关闭、取消及各异常映射。核对压缩与既有协议编解码往返、短帧和损坏输入。不得因合并异常处理改变捕获集。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 补齐连接握手收发及帧处理的离线验证'`

### Task 2: 具体 WebSocket 适配器

**Files:**
- 核对或修改 `AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketConnection.cs`、`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketOptions.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Transport/ClientWebSocketConnectionTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/LoopbackWebSocketPeer.cs`。

**Interfaces:**
- Consumes: `ITiebaWebSocketConnection CreateConnection()`、`Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken)`。
- Produces: 局部夹具 `LoopbackWebSocketPeer` 仅绑定回环动态端口并提供 `Uri Endpoint`。

- [x] **1. FragmentedMessageThenClose 接收超过 4096 字节的多段消息并确认关闭**

```csharp
Assert.AreEqual("chat", negotiatedProtocol);
CollectionAssert.AreEqual(expected, await connection.ReceiveAsync(deadline));
Assert.IsNull(await connection.ReceiveAsync(deadline));
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~ClientWebSocketConnectionTests"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 实测请求头、原始发送、异步关闭双方、重复关闭、发送锁串行和取消后释放。禁用外部代理影响，终止监听器，保证测试异常也清理。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 在本机回环验证 WebSocket 适配器'`

### Task 3: 吧群连接与令牌生命周期

**Files:**
- 核对或修改 `AioTieba4DotNet/Transport/Chatrooms/BlcpChatroomSender.cs`、`AioTieba4DotNet/Transport/Chatrooms/ChatroomSendRequest.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Transport/ChatroomConnectionTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/ChatroomPayloadTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/LoopbackChatroomPeer.cs`。

**Interfaces:**
- Consumes: `Task<bool> SendMessageAsync(ChatroomSendRequest request, CancellationToken cancellationToken)` 和 `Task<bool> SendConnectedAsync(Stream stream, ChatroomSendRequest request, string token, CancellationToken cancellationToken)`。
- Produces: 保留默认构造，内部传入端点、局部 TLS 选项及 `Func<HttpClient>`，或等价的按实例连接依赖。

- [x] **1. TokenFailureStopsBeforeHandshake 和 TlsFailureDoesNotFetchToken 固定失败顺序**

```csharp
Assert.AreEqual(1, tokenHandler.SendCount);
Assert.AreEqual(0, peer.BusinessFrames);
Assert.AreEqual(1, tokenHandler.DisposeCount);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Chatroom"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 回环 TLS 使用仅在该测试有效的信任链，验证真实默认配置未放宽。成功、缺字段、空令牌、HTTP 错误、取消和失败均观察顺序及资源释放。覆盖协议参数和空、整组、尾组数据的现有转换行为。先验证再消除重复判断。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 离线验证吧群连接和令牌请求的资源边界'`

### Task 4: HTTP 请求元数据与头部规范化

**Files:**
- 核对或修改 `AioTieba4DotNet/Transport/Http/TiebaHttpParityHandler.cs`、`AioTieba4DotNet/Transport/Http/TiebaHttpRequestFactory.cs`、`AioTieba4DotNet/Transport/Http/TiebaHttpRequestMetadata.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Transport/HttpParityHandlerTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/HttpRequestFactoryTests.cs`。

**Interfaces:**
- Consumes: `void Apply(HttpRequestMessage request, TiebaHttpRequestKind requestKind, Account? account)` 与 `TiebaHttpParityHandler(HttpMessageHandler innerHandler)`。
- Produces: 用 `HttpMessageInvoker` 和 `ControlledHttpHandler` 捕获最终请求，无新增公开接口。

- [x] **1. ExplicitCookieWinsAndImageRefererIsNormalized 固定已有头与图片域的差异**

```csharp
Assert.AreEqual("preset=1", cookie);
Assert.AreEqual("tieba.baidu.com", imageReferer);
Assert.AreEqual(1, handler.SendCount);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Http"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 按显式及推断类型验证表单、proto、网页、图片及自定义主机、缺 URI 和空账户。分别校验两个合成字段有无、手写头优先级及外域不携带。经证明重复的 URI 判空改为传递已验证的 URI。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 锁定 HTTP 请求分类和头部归一化行为'`

### Task 5: 重试边界与调度路径

**Files:**
- 核对或修改 `AioTieba4DotNet/Transport/Http/HttpCore.cs`、`AioTieba4DotNet/Transport/Http/TiebaHttpErrorNormalizer.cs`、`AioTieba4DotNet/Transport/Http/TiebaHttpExecutionPolicy.cs`、`AioTieba4DotNet/Transport/TiebaOperationDispatcher.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Transport/HttpExecutionPolicyTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/TransportRoutingTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/HttpBoundaryTests.cs`。

**Interfaces:**
- Consumes: `Task<HttpResponseMessage> SendAsync(HttpClient httpClient, Func<CancellationToken, Task<HttpRequestMessage>> requestFactory, bool allowRetry, TiebaHttpRequestKind requestKind, CancellationToken cancellationToken = default)`。
- Produces: 保留 `TiebaHttpExecutionPolicy`、`TiebaOperationDispatcher` 的异常和回退契约。

- [x] **1. InvalidOperationIsNeverRetried 与 UnsupportedPathDoesNotExecute 验证失败次数**

```csharp
Assert.AreEqual(1, attempts);
Assert.AreEqual(0, fallbackCalls);
Assert.AreSame(original, normalizedTiebaError);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Http|FullyQualifiedName~TransportRoutingTests"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 覆盖未支持枚举和空委托、原异常直通、工厂失败、超时、预取消、一次写入。验证 int.MaxValue 配置在 Debug 和 Release 的旧异常及零次构造和发送。不可达重试条件只允许在等价证据后化简。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 补齐重试终止和传输选择边界'`

### Task 6: 客户端和会话状态

**Files:**
- 核对或修改 `AioTieba4DotNet/Session/Account.cs`、`AioTieba4DotNet/Session/TiebaClientSession.cs`、`AioTieba4DotNet/Session/TiebaSessionState.cs`、`AioTieba4DotNet/Clients/TiebaClient.cs`、`AioTieba4DotNet/Contracts/TiebaOptions.cs`、`AioTieba4DotNet/Exceptions/TiebaUnsupportedOperationException.cs`、`AioTieba4DotNet/TiebaLogging.cs`、`AioTieba4DotNet/VersionInfo.cs`、`AioTieba4DotNet/Internal/Mapping/TiebaOptionsValidationService.cs`、`AioTieba4DotNet/Internal/Mapping/TiebaOptionsValidator.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Session/AccountInitializationTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Session/SessionTransitionTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Client/ClientBoundaryTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Client/OptionsAndDiagnosticsTests.cs`。

**Interfaces:**
- Consumes: `TiebaSessionState FromAccount(Account? account)`、`ValidateOptionsResult Validate(string? name, TiebaOptions options)`。
- Produces: 测试异常类型、选项、版本、日志、懒加载和状态发布，不新增公开类型。

- [x] **1. ConcurrentReadersShareInitialization 和 InvalidTbsDoesNotPublishReady 覆盖首次与再次访问**

```csharp
Assert.AreSame(first, second);
Assert.IsTrue(failedValidation.Failed);
Assert.IsFalse(string.IsNullOrWhiteSpace(version));
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Session|FullyQualifiedName~Behavior.Client"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 用可控屏障驱动首次竞争与缓存命中，检查各会话独立、更新失败不发布 ready。禁用对节奏或随机碰撞的依赖，必要时等价提取共享的延迟初始化。验证 null 入口、配置、异常构造及日志恢复。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 覆盖会话初始化和客户端配置边界'`

### Task 7: 内部基础组件

**Files:**
- 核对或修改 `AioTieba4DotNet/Internal/AsyncInit.cs`、`AioTieba4DotNet/Internal/Const.cs`、`AioTieba4DotNet/Internal/Rc4.cs`、`AioTieba4DotNet/Internal/TbCrypto.cs`、`AioTieba4DotNet/Internal/Utils.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Client/InternalUtilityTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Client/AsyncInitTests.cs`。

**Interfaces:**
- Consumes: `Task<T> AsyncInit<T>.GetAsync()`、`void SetValue(T value)`、`int Utils.TbNumToInt(string tbNum)`。
- Produces: 固定正常、空值、格式异常、异步失败恢复及现有合法编解码结果。

- [x] **1. RetryAfterFactoryFailurePublishesOnlySuccess 使用两次加载和一次缓存读取**

```csharp
Assert.IsFalse(beforeRetry);
Assert.AreSame(value, await state.GetAsync());
Assert.AreEqual(2, loads);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~InternalUtilityTests|FullyQualifiedName~AsyncInitTests"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 覆盖预载、并发、错误后重试、计数与格式转换、空输入和合法长度分组。协议辅助仅用合成数据做既有功能和互操作验证，不修改协议或算法。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 覆盖内部辅助方法的正常和失败路径'`

### Task 8: 生成器入口与进程

**Files:**
- 核对或修改 `ProtoGenerator/Program.cs`、`ProtoGenerator/ProtoGenerationPlanner.cs`、`ProtoGenerator/ProtoGenerationTarget.cs`、`ProtoGenerator/ProtoGeneratorApp.cs`、`ProtoGenerator/ProtocExecutor.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Generator/ProtoGenerationTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Generator/ProtocProcessTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Generator/GeneratorEntryTests.cs`。

**Interfaces:**
- Consumes: `Task<int> ProtoGeneratorApp.RunAsync(string baseDirectory, TextWriter output, CancellationToken cancellationToken)` 与 `IProtocExecutor.GenerateAsync`。
- Produces: 保留 `ProtocExecutor()` 和工具优先次序，必要时增加按实例的 `ProtocExecutor(Func<Process, bool> start)`。

- [x] **1. RealToolWritesOnlyTemporaryOutput 与 ProcessStartFailureIsReported 核验错误及输出**

```csharp
Assert.IsFalse(failure.Succeeded);
Assert.IsFalse(string.IsNullOrWhiteSpace(failure.FailureReason));
Assert.AreEqual(1, exitCode);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~Behavior.Generator"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 隔离运行实际入口与已锁定的本地 protoc，仅写临时工程。验证空输入、缺目录、顺序、无工具、启动返回 false、不同异常、输出与取消。进程全局设置如需临时变更应串行并恢复。以同一轮 JSON 核对入口命中，确认生成快照不变。

- [x] **4. 复验。** 同一筛选全通过，核查新报告中本项的命中与分母变化，对剩余位置追到源码，交给明确的后续任务或在本项补齐。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 覆盖协议生成器入口与进程退出语义'`

## 阶段实测

下表记录各项实施与独立审查后的源码版本。主会话按已核验的源码提交，再以提交差异做独立审查。通过后才进入下一项，计划勾选和实测记录统一在阶段末归档。每行来自单次 Release 离线采集，报告另行复核。

| 任务 | 提交 | Governance 通过数 | 行命中 | 分支命中 | 全仓门槛 |
| --- | --- | ---: | ---: | ---: | --- |
| 1 · 引擎、路由和帧 | `6b3cf68` | 529 | 5357/8363 | 1260/2582 | 失败，退出 1 |
| 2 · 具体 WebSocket 适配器 | `d1f4178` | 532 | 5375/8364 | 1268/2582 | 失败，退出 1 |
| 3 · 吧群连接与令牌生命周期 | `42922a5` | 552 | 5459/8375 | 1279/2572 | 失败，退出 1 |
| 4 · HTTP 请求元数据与头部规范化 | `7973173` | 572 | 5529/8367 | 1326/2561 | 失败，退出 1 |
| 5 · 重试边界与调度路径 | `ed455dd` | 582 | 5539/8361 | 1329/2555 | 失败，退出 1 |
| 6a · 会话预热与同步关闭竞争 | `29f5147` | 590 | 5554/8376 | 1341/2567 | 失败，退出 1 |
| 6 · 客户端和会话状态 | `132741d` | 610 | 5530/8337 | 1348/2549 | 失败，退出 1 |
| 7 · 内部基础组件 | `ef4cb5b` | 633 | 5561/8337 | 1362/2549 | 失败，退出 1 |
| 8 · 生成器入口与进程 | `39774ca` | 646 | 5593/8338 | 1367/2545 | 失败，退出 1 |

本阶段对照第一阶段整审通过的源码 `44d2b66`。逐项先在可构造的输入上固定结果和错误，再改实现。使用合成账号、内存处理器和本机回环，未连接真实服务。可使用各任务的筛选命令与 [Governance 采集说明](../../../AioTieba4DotNet.Tests.Governance/README.md#采集和复核覆盖率) 分别复验。

### 预热与同步释放

第一阶段整审发现的会话预热排队问题在任务 6 中单独处理。旧代码在 Debug 和 Release 各有三项失败。客户端同步释放时提前回收信号量，排队者超时，正在连接的调用在归还信号量时丢失原始错误或取消令牌。`12f8635` 让持有者和排队者都退出后再回收。普通建立和当前失败均按原规则发布或还原会话状态。已开始的底层操作仍须按约退出。1 和 8 个逻辑处理器交替跑六轮关闭测试，每轮 72/72。

独立审查追问外借 HTTP 客户端的回退行为。同一受控连接在会话释放完成后才报告 `IOException`，在 .NET 10 和 11 上分别复验三个版本。使用内存处理器计数，均没有发送 WebSocket 业务帧，连接各释放一次。

| 版本 | 释放后新发的 HTTP POST | 调用者观察到的结果 |
| --- | ---: | --- |
| `ed455dd` | 0 | 信号量的 `ObjectDisposedException` 盖住连接错误 |
| `12f8635` | 1 | 原错误恢复后意外触发 `Auto` 回退，收到内存 HTTP 成功结果 |
| `29f5147` | 0 | 决定回退时会话已停止预热，传播 `TiebaWebSocketUnavailableException`，保留同一个内部错误 |

修正后，活跃会话在业务帧发送前遇到同样的建立失败仍回退一次。两组随后均能通过外借客户端独立读取内存响应。已选定或进行中的请求不因此撤销。详见[关闭与在途请求](../../related/parity.md#websocket-关闭与在途请求)。

### 手写代码分母变化

下表使用同一配置的原始计数。正数表示增加，负数表示减少。覆盖率门槛、公开快照、测试发现范围和排除规则均未变化。

| 位置 | 行变化 | 分支变化 | 依据 |
| --- | ---: | ---: | --- |
| WebSocket 引擎 | 0 | −7 | 保留可空父载荷，去掉非空生成字段回退。精简异步重抛分派、互斥的异常判断及同锁内的摘除判断。反例能检出旧连接摘除新连接、取消对象被替换和缺载荷时出错 |
| WebSocket 连接选项 | +1 | 0 | 增加可选消息调用器供回环直连，默认调用与两个目标框架的原重载一致。临时端口单次绑定，实际收发跨越 4,096 字节边界 |
| 吧群连接选项和发送器 | +11 | −10 | 连接选项增加 14 行。发送器减少 3 行，保留可空登录字段，收拢 RPC 响应检查，移除通过入口校验后的重复空判断和固定不用的私有分支。真实回环 TLS、失败前后顺序和帧内容均已复核 |
| HTTP 归一化和请求工厂 | −8 | −11 | 传递已检查的 URI，通过空白检查后至少有一项可用。四个受限工厂覆盖全部可构造描述符，`Custom` 由委托直接创建，与元数据分类分开 |
| HTTP 重试 | −6 | −6 | `InvalidOperationException` 不属于允许重试的三个捕获类型。保留极限配置的原行为，`int.MaxValue` 在 Debug 和 Release 分别产生传输异常和溢出异常，均无请求构造或发送 |
| 会话和调度器 | +11 | +10 | 预热登记和调度保护合计增加 15 行、12 分支。TBS 的缓存、加载和更新入口均拒绝空白，去除外层重复判断减少 4 行、2 分支。错误顺序、重试、回滚和令牌均有样例 |
| 账号延迟初始化 | −35 | −16 | 九项属性保留各自的快速读取，共享账号内可重入锁及锁内复查。隔离反例确认去掉复查会失败，另测了初始化失败后可重试 |
| 协议生成器 | +1 | −4 | 枚举的完整文件路径包含文件名，保留直接构造目标时的根路径检查。原候选路径的委托缓存在新闭包内只查一次，改为按相同次序直接循环。启动委托默认仍调用进程的 `Start()` |
| 合计 | −25 | −44 | 8,363 行、2,589 分支变为 8,338 行、2,545 分支。净增加一份手写源文件，来自吧群连接选项 |

配置名仍按默认名判断。日志提供器和普通 Base32 编码方法仅调整程序集内可见性，后者改用只读输入。日志测试单独验证底层过滤不会调用格式化器，且恢复默认工厂。编码测试使用七个固定样例覆盖空输入、完整分组和不同尾长。上述改动均未减少覆盖率分母。

### 生成与阶段验收

生成器入口在临时解决方案上实际执行，同轮 JSON 记录了 2 次调用，源码、PDB 和执行程序集身份一致。生成器 134/134 行、34/34 分支。Linux x64 上，内置 `libprotoc 37.1` 与锁定包一致。独立干净副本连续生成两轮，每轮 66 个文件的路径和 SHA-256 均与基线一致。进程跟踪确认四个实际子进程都退出，无效输入返回 1，其余三个返回 0。临时项目不残留源文件。

初版生成测试按默认目录找工具。在干净副本上用 `--artifacts-path "$PWD/redirect"` 还原和测试后，4 项失败、642 项通过。改为让 Governance 构建将当次解析的生成器程序集路径写入 `generator-target.txt`。在新副本使用带空格的 `--artifacts-path "$PWD/redirect builds"`，默认生成目录不存在，全部 646 项通过。单独保留默认位置旧工具并移走当前工具时，测试拒绝继续，恢复后 21/21 通过。

在 `39774ca`，Debug 和 Release 解决方案各通过 646 项离线用例，89 项在线用例均因开关关闭而跳过。与初始回执核对，两项旧关闭断言已替换。缺失本人资料的测试改用禁止连接的受控发送器，预取消测试扩为两种策略，非法操作不重试的用例更名。旧缺参测试由此不再经过消息协议默认转发，`MessagesProtocol.cs` 的该行交第三阶段任务 1 补验。维护分析为 406 条历史诊断，较初始 411 条减少 5 条，未增加或压制。文档构建 19 页，820 个内部链接、310 个锚点均有效。

在 `5d32f9f` 的干净副本中另以独立 .NET 10 测试宿主验证了 470 项库行为，不计入覆盖率。此后仅修改生成器测试及定位工具所需的构建清单。正式 Release 报告由 .NET 11 离线宿主生成。报告复核 40/40，PDB 和覆盖报告均有 361 个源文件，唯一未单列的起点仍为编译器生成的记录复制构造器。XML 逐行明细未单列的 22 个分支已与同轮 JSON 对账。**全仓双门槛仍失败，退出 1**。业务模块尚缺 1,626 行、307 个分支，映射与模型尚缺 1,119 行、871 个分支，分别由第三、四阶段继续追踪。

## 阶段整审修正

整审复现了取消回调晚于关闭结算的情况。令牌已显示取消，等待者的回调还没运行。用后注册的回调暂停通知，先让持有者归还信号量或关闭方结算。旧版 12 个定向用例中，6 个对照通过，6 个失败。预热和建连队列各误报一次对象已释放，正常关闭和同步释放各误报一次连接丢失，关闭过程中两种迟到的发送异常又各覆盖一次取消。

`17315a6` 在因关闭拒绝排队者前检查调用方令牌，路由器保留每个请求的令牌，在关闭需要发布失败时优先结算已发出的个人取消。已经发布的结果、正常回复与取消回调的竞争规则、未关闭时的独立异常均保持原样。未取消请求仍按关闭者观察到的错误顺序结算。用同一套独立探针对照修正前后，在 .NET 10 和 .NET 11 上分别验证会话排队、引擎排队、已发请求遇释放、另一方关闭期间发送失败。八次复验均在暂停尚未解除时返回 `Canceled`，保留原令牌且无重发。

一并补验底层关闭和回环应答不能提前结束、TCP 客户端相互独立、表单原值不变、初始化等待有界、生成器在进程等待期间响应取消。1 和 8 个逻辑处理器交替验证四轮，每轮 165/165。Debug 和 Release 解决方案各通过 656 项，在线 89 项均因开关关闭而跳过。独立 .NET 10 宿主的 480 项库行为通过。连接跟踪只见本机回环，四个工具子进程都退出。维护分析仍为 406 条历史诊断，文档构建与链接检查通过。

会话和引擎各增加 2 行、2 分支，路由器增加 6 行、8 分支，三个文件共 570/570 行、203/203 分支。全仓 5,603/8,348 行、1,379/2,557 分支，报告复核 40/40，**门槛仍失败，退出 1**。剩余 2,745 行、1,178 分支与整审前的逐文件缺口一致。
