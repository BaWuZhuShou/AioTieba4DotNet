# v3 第一阶段 · 关闭与在途请求 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 让正常关闭和被取消的关闭都结束等待者，恰好释放一次且不重放。

**Architecture:** 关闭方按连接实例取得所有权。引擎负责汇总错误和清理，路由器负责登记、结算与推送终态。

**Tech Stack:** .NET SDK 11.0.101、C# 14/15、MSTest 4.5.3、Coverlet MSBuild 10.1.1、Bash。

**Spec:** [关闭契约与覆盖率设计](../specs/2026-12-28-v3-websocket-and-coverage-design.md)（已确认，提交 `a347bf8`）。

## Global Constraints

- 保留六个公开模块、双目标、签名、默认值和既有语义，仅修复设计指定的关闭故障。库共享源兼容 C# 14，测试及生成器使用 net11.0 和 C# 15。禁止预览、改快照、改生成文件、发布和推送。
- 只用合成输入、内存替身及有界本机回环，禁用外部请求与真实账号。不得关闭生产证书验证、引入只供测试命中的生产分支或用睡眠决定时序。
- 保持两个程序集全仓行、分支各 100% 的门槛和现有排除。每项以最新报告为准，记录实际分母与遗漏。未达标的全仓报告必须标失败。每项由新实施者和不同的审查者执行，主会话负责核验和按路径本地提交。

## Review Focus

1. 多个请求和缓冲推送不能互相覆盖，任务 1。
2. 关闭者取消不能污染已取消的独立请求，任务 2。
3. 释放也失败时仍可读出取消令牌和错误，任务 2。
4. 旧连接延迟关闭不能摘除新连接，任务 3。
5. 已发请求不可触发 Auto 回退，任务 4。

---

[一 · 关闭](./2026-12-28-v3-websocket-shutdown.md) · [二 · 运行时](./2026-12-28-v3-runtime-coverage.md) · [三 · 业务](./2026-12-28-v3-business-coverage.md) · [四 · 映射与终验](./2026-12-28-v3-mapping-coverage.md)

## 文件分工与验证

依次完成正常路径、取消路径、竞争保护和端到端调度。旧测试的兜底清理不算成功。同步释放与后台错误优先级按设计表执行。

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

### Task 1: 正常关闭结算所有已发请求

**Files:**
- 核对或修改 `AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketEngine.cs`、`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketMessageRouter.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Transport/WebSocketShutdownTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/ControlledWebSocketConnection.cs`。

**Interfaces:**
- Consumes: `Task CloseAsync(CancellationToken cancellationToken = default)`，`void FailPending(Exception exception)` 与 `void Complete(Exception? exception = null)`。
- Produces: 保留 `Task<WSRes> SendAsync(int cmd, byte[] data, bool encrypt = true, CancellationToken cancellationToken = default)`。无独立故障时以现有连接丢失类型结束所有未决请求。

- [x] **1. 用 GracefulCloseEndsPendingRequestsAndDrainsPush 替代正常关闭的旧断言，保留重复关闭和后续重连检查**

```csharp
await closing.WaitAsync(exchange.Deadline);
await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() => exchange.Request.WaitAsync(exchange.Deadline));
Assert.IsFalse(await exchange.Push.WaitAsync(exchange.Deadline));
Assert.AreEqual(1, connection.DisposeCount);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~WebSocketShutdownTests"`。旧版应因请求仍在等待而失败，用完成状态或有上限的等待来定位，不能由兜底取消制造通过。

- [x] **3. 完成本项行为验证。** 先断言关闭期间请求仍在等待。无故障路径先使未决请求失败，再正常完成推送。更新等待后台退出用例，覆盖多个请求、已取消者及缓冲推送耗尽。保持原故障聚合路径。

- [x] **4. 复验。** 同一筛选全通过，核查各任务终态与调用次数，完整 Governance 保持通过。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='fix: 正常关闭 WebSocket 时结束所有未决请求'`

### Task 2: 关闭被取消时仍完成终结

**Files:**
- 核对或修改 `AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketEngine.cs`、`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketConnectionContext.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Transport/WebSocketShutdownTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/ControlledWebSocketConnection.cs`。

**Interfaces:**
- Consumes: `Task CloseAsync(WebSocketCloseStatus closeStatus, string statusDescription, CancellationToken cancellationToken)` 和 `Task<Exception?> ObserveBackgroundTaskAsync(Task? task, CancellationToken cancellationToken, bool shouldAwait)`。
- Produces: 引擎 `CloseAsync` 保留调用方令牌，后台观察仍按关闭、监听、心跳顺序。释放异常按设计追加。

- [x] **1. 用 CanceledCloseCleansUpBeforeReturning 替换第二条旧断言，并补独立取消及多故障组合**

```csharp
var error = await Assert.ThrowsAsync<OperationCanceledException>(() => closing.WaitAsync(exchange.Deadline));
Assert.AreEqual(caller.Token, error.CancellationToken);
Assert.IsTrue(closing.IsCanceled);
Assert.AreEqual(1, connection.DisposeCount);
Assert.IsFalse(await exchange.Push.WaitAsync(exchange.Deadline));
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~WebSocketShutdownTests"`。原实现的释放次数仍为 0，请求和推送未结束。不得通过测试清理弥补生产释放。

- [x] **3. 完成本项行为验证。** 把关闭取消作为待传播结果。先完成适用的后台观察、请求失败、推送完成、释放，再传播。分别固定预取消有无连接、晚取消、意外错误、释放失败、独立请求先取消和取消叠加后台故障的终态，检查异常对象及顺序。

- [x] **4. 复验。** 同一筛选全通过，核查各任务终态与调用次数，完整 Governance 保持通过。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='fix: WebSocket 关闭被取消时完成清理并保留原令牌'`

### Task 3: 关闭竞争和新旧连接隔离

**Files:**
- 核对或修改 `AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketEngine.cs`、`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketMessageRouter.cs`、`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketConnectionContext.cs`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Transport/WebSocketShutdownTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/ControlledWebSocketConnection.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/WebSocketShutdownRaceTests.cs`。

**Interfaces:**
- Consumes: `bool TryBeginShutdown()`、`TaskCompletionSource<WSRes> RegisterPending(int reqId)`、`void Dispose()`。
- Produces: 建立旧路由登记与停止登记的线性顺序，可用 `void StopAccepting()` 或等价的上下文内操作。新连接保持独立。

- [x] **1. 用 LateRegistrationCannotOutliveShutdown 和 OldCloseCannotDetachReplacement 验证竞争**

```csharp
Assert.ThrowsExactly<TiebaWebSocketConnectionLostException>(() => oldRouter.RegisterPending(92));
Assert.AreEqual(1, oldConnection.DisposeCount);
Assert.AreEqual(0, replacement.DisposeCount);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~WebSocketShutdown"`。在修改前用现有路由器复现关闭后仍能登记的行为。先验证业务失败，再引入新成员。

- [x] **3. 完成本项行为验证。** 同步释放、关闭与后台故障共享所有权。通过信号暂停登记、关闭及新的连接建立，覆盖旧连接后到、先回复、取消竞争、监听与心跳争抢、重复释放和后台自等待。分离同步锁与异步等待，禁止丢失成功结果或复活旧连接。

- [x] **4. 复验。** 同一筛选全通过，核查各任务终态与调用次数，完整 Governance 保持通过。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='fix: 统一 WebSocket 关闭所有权并隔离新旧连接'`

### Task 4: 验证调度不重放并更新关闭台账

**Files:**
- 核对或修改 `AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketEngine.cs`、`AioTieba4DotNet/Transport/TiebaOperationDispatcher.cs`、`docs/related/parity.md`、`docs/related/release-notes-v3.md`、`docs/guide/troubleshooting.md`。
- 新增或修改 `AioTieba4DotNet.Tests.Governance/Behavior/Transport/TransportRoutingTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/WebSocketShutdownRoutingTests.cs`、`AioTieba4DotNet.Tests.Governance/Behavior/Transport/ControlledWebSocketConnection.cs`。

**Interfaces:**
- Consumes: `Task<TResult> ExecuteAsync<TResult>(TiebaOperationDescriptor<TResult> descriptor, CancellationToken cancellationToken = default)` 和前述受控连接。
- Produces: `WebSocketShutdownRoutingTests` 在真实引擎边界驱动调度，台账保留与 Python 的差异。

- [x] **1. 在 Auto 与 WebSocketOnly 下执行 ShutdownAfterSendDoesNotReplay**

```csharp
await Assert.ThrowsExactlyAsync<TiebaWebSocketConnectionLostException>(() => result.WaitAsync(deadline));
Assert.AreEqual(1, connection.SendCount);
Assert.AreEqual(0, http.SendCount);
```

- [x] **2. 核实起点。** 运行 `dotnet test "$G" -c Release --no-restore --filter "FullyQualifiedName~WebSocketShutdownTests|FullyQualifiedName~TransportRoutingTests|FullyQualifiedName~WebSocketShutdown"`。对照现存缺口和反例，确认断言能识别对应分支的错误。

- [x] **3. 完成本项行为验证。** 通过调度器实际发送一次后关闭，覆盖正常与取消，不可仅在委托里手动抛异常。验证建立前不可用仍按原条件回退。隔离副本分别撤去正常请求通知、取消清理并确认断言失败，恢复对照后跑 Debug、Release。更新台账和相关用户说明，执行文档构建及链接校验。

- [x] **4. 复验。** 同一筛选全通过，核查各任务终态与调用次数，完整 Governance 保持通过。

- [x] **5. 主会话核验并提交，独立审查通过后完成本项。** `subject='test: 验证关闭后不重放并更新生命周期对齐记录'`

## 阶段实测

下表记录各项实施与独立审查后的源码版本。主会话按已核验的源码提交，再以提交差异做独立审查。通过后才进入下一项，计划勾选和实测记录统一在阶段末归档。每行来自单次 Release 离线采集，报告另行复核。

| 任务 | 提交 | Governance 通过数 | 行命中 | 分支命中 | 全仓门槛 |
| --- | --- | ---: | ---: | ---: | --- |
| 1 · 正常关闭结算所有已发请求 | `f77b8e4` | 442 | 5056/8259 | 1156/2543 | 失败，退出 1 |
| 2 · 关闭被取消时仍完成终结 | `4d2cd9c` | 455 | 5077/8280 | 1174/2561 | 失败，退出 1 |
| 3 · 关闭竞争和新旧连接隔离 | `d27c563` | 488 | 5222/8352 | 1221/2583 | 失败，退出 1 |
| 4 · 验证调度不重放并更新关闭台账 | `49da3e1` | 494 | 5237/8352 | 1225/2583 | 失败，退出 1 |

关闭测试先在旧实现上复现正常关闭后请求仍在等待、取消关闭后跳过清理两项故障，再验证多个请求、先到的回复、个人取消、缓冲推送和多种故障。关闭清理固定按底层关闭、监听、心跳收集错误。底层响应关闭者取消时，释放后仍向关闭者传播原令牌。连接、引擎和路由器的行分母较基线分别变化 +29、+48、+15，分支分母分别变化 +6、+32、+2，来源是发送排队退出、关闭所有权、错误收集和停止登记。PDB 复核发现局部清理函数曾有 7 个位置未采集，改用显式静态方法后均已计入。

第一轮审查在 `4d40502` 后发现已结算结果会被迟到的发送异常覆盖、排队发送可能悬挂，以及快速检查可能误用旧连接。通过 `3bc7ce6` 和 `d27c563` 两轮修正与独立复审，覆盖先收到回复、独立取消、异步发送延迟、关闭与释放叠加错误。实际适配器的发送锁竞争提前至本阶段，用本机回环验证。心跳循环退出的命中曾随调度变化，交给第二阶段任务 1 用明确信号验证。回环临时端口的预约与重绑问题交给第二阶段任务 2。

在 `49da3e1`，调度测试对 `Auto`、`WebSocketOnly` 分别验证两种关闭路径，实际握手一帧、业务一帧，HTTP 零次。建立失败的独立对照只在 `Auto` 下回退一次。两个隔离副本分别撤销正常通知和取消清理，各检出两项回归，恢复后各 4/4 通过。Debug 与 Release 解决方案分别通过 494 项离线测试，89 项在线用例均因未启用而跳过。维护分析维持 411 条原有诊断。文档 19 页，820 个站内链接，310 个锚点，零坏链。

审查后在 `eb9c6cf` 补充关闭取消并伴随独立故障时的异常类型，复验对应测试 2/2 通过并重建文档站。本阶段 Release 报告覆盖库和生成器 360 个手写源文件，报告校验 40/40。副本中仅把一个已命中分支改为未命中即可触发配对校验失败，原始报告哈希不变。全仓仍缺 3,115 行和 1,358 个分支，门槛失败。后续按第二至四阶段追踪，不合并各次报告。

## 阶段整审修正

在 `44d2b66`，先完成打包，再绑定个人取消并在登记时复核令牌。发送提前退出时，路由器按编号和任务实例共同撤销登记，避免误删同号新请求。其他等待者已经获得的回复、取消或故障仍按原顺序传播。旧实现的 7 项失败在修正后均通过。隔离进程中，未观察的发送故障从 1 项降到 0 项，同轮故障对照均记录 1 项。

WebSocket 定向 98/98，Debug 与 Release 解决方案各通过 501 项离线测试，89 项在线用例均因未启用跳过。维护分析保持 411 条。路由器增加 8 行、4 个分支，引擎增加 3 行、2 个分支。Release 原始行命中 5,252/8,363，分支命中 1,233/2,589。报告复核 40/40，PDB 未新增遗漏。全仓门槛仍失败，退出 1，剩余 3,111 行和 1,356 个分支交后续阶段。
