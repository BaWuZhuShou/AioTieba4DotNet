# SonarCloud 新代码质量门槛修复 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal** 消除影响新增代码可靠性和安全性评级的 74 条诊断，保留手写库与生成器的行、分支覆盖率各 100%。

**Architecture** 以 GitHub 检查、SonarCloud 分析版本和逐条位置为基线，按规则与职责分项验证。测试工程同样按产品规则检查，以覆盖云端已标记的测试代码。协议例外仅限经核对的具体方法。

**Tech Stack** .NET SDK 11.0.101、MSTest、Coverlet 10.1.1、[SonarAnalyzer.CSharp 10.38.0.16364](https://www.nuget.org/packages/SonarAnalyzer.CSharp/10.38.0.16364)。

**Spec** 本页的[门槛基线](#门槛基线)、[库协议台账](../../related/parity.md)与[覆盖率复核步骤](../../../AioTieba4DotNet.Tests.Governance/README.md#采集和复核覆盖率)。

## Global Constraints

- 仅修复本项列出的诊断及直接相关的回归测试。保留 v3 公开 API、上游协议、生成代码、双目标、覆盖率范围与阈值。不得修改云端状态、全局抑制规则、跳过测试、运行 Online 或推送。
- 每项由新的实施子代理先复现再修改，检查自身差异，主会话验证并按项本地提交，再由独立子代理审查规格与质量，最后整分支审查。子代理不得提交或继续委派。
- 下文 G 表示 `AioTieba4DotNet.Tests.Governance`。每项先在本次分析中确认对应规则与位置，修改后再分析并要求本项零命中。先用 `dotnet test "$G" -c Release --no-restore --filter 'FullyQualifiedName~类名'` 验证目标，再去掉筛选运行完整 Governance。清除 `TIEBA_ONLINE_ENABLED` 和 `TIEBA_COVERAGE_REPORT`。
- 生产变更优先补失败行为测试。纯静态诊断用分析器的修复前失败和修复后通过作回归证据。保持断言强度，保留异常、取消来源和清理顺序。每项复核同轮 XML 与 JSON，行和分支均需全部命中。

## Review Focus

1. 取消测试可能被等待者自身的取消抢先结束。任务 5 检查异常令牌与真实任务状态。
2. 生成器遇到取消、空输入和失败输出时，任务 6 检查令牌、退出码、输出顺序和后续目标。
3. 公开基线负例可能误用真实清单，任务 1 验证缺依赖、错版本及临时文件回收。
4. 共享测试清单可能被修改，任务 2、3 复核解析及类别、顺序和不可变性。
5. HTTP 与兼容散列的协议断言可能变弱，任务 7 至 9 保留错协议负例、精确地址、独立签名预期与回环握手。

## 门槛基线

[GitHub 检查 161704218215](https://github.com/BaWuZhuShou/AioTieba4DotNet/runs/161704218215) 与 [SonarCloud master](https://sonarcloud.io/dashboard?id=BaWuZhuShou_AioTieba4DotNet&branch=master) 对应 `dfa230d3f829ba4cfddcb986d109e7bd0f315896`，分析 ID 为 `3220ed28-0611-4452-a091-55cace6eb5bb`，时间为 2026-12-28 11:44:03 UTC。新增代码可靠性 C、安全性 D，均要求 A。维护性 A、重复率 1.2%、热点审查率 100%，均通过。另 410 个代码异味不属于失败条件。

| 规则 | 云端数量 | 本地额外数量 | 归属 |
| --- | ---: | ---: | --- |
| S5445 | 1 | 0 | 临时清单 |
| S6444 | 5 | 1 | 正则超时 |
| S3887 | 5 | 0 | 共享数组 |
| S1764 | 1 | 0 | 对象自比较 |
| S8949 | 40 | 4 | 取消与观察 |
| S5332 | 20 | 0 | HTTP 断言 16 处、库 4 处 |
| S4790 | 2 | 0 | 离线协议兼容 |

[未解决的可靠性和安全性问题](https://sonarcloud.io/api/issues/search?componentKeys=BaWuZhuShou_AioTieba4DotNet&branch=master&resolved=false&types=BUG,VULNERABILITY&ps=500) 和新增代码结果的 74 个问题标识一致。本地分析仅通过临时 MSBuild 目标加载已验签的分析器，使用 `SonarProjectConfig.xml` 的 `Product` 分类并启用表中规则。按文件、行、列和规则消除重复，云端 74 处全部复现，另见 5 处同类诊断。基线离线 1,189 项通过，报告复核 40 项通过，8,341/8,341 行、2,495/2,495 分支。

---

### Task 1: S5445 隔离公开基线的临时依赖清单

**Files** `G/Contracts/PublicApiBaselineContractTests.cs`。

**Interfaces** `AssertInvalidNet10Dependency` 向 `TargetApiSnapshot.Read` 提供一次性路径。

- [x] 复现第 73 行的临时文件诊断，用 `Directory.CreateTempSubdirectory` 创建独占目录，在其中写清单，用 finally 仅清理本次目录。
- [x] 运行 PublicApiBaselineContractTests，确认缺依赖与替换为 net11 依赖均拒绝，错误包含文件和清单路径，两目标只读快照未变。执行公共检查。
- [x] 主会话提交 `test: 隔离公开基线负例的临时依赖清单`，独立审查。

### Task 2: S6444 限制契约与报告正则执行时间

**Files** `G/Contracts/{CoverageReportTests,OnlineStyleContractTests,PublicApiCoverageMatrixContract}.cs`、`G/Support/CoverageReport.cs`、`AioTieba4DotNet.Tests.Platform/Contracts/OnlineTestMetadata.cs`。

**Interfaces** 保留正则模式、选项、捕获组和替换语义。

- [x] 复现 Governance 5 处与 Platform 第 123 行的本地额外 1 处，为六处匹配或替换设置显式 1 秒超时，保留失败可见性。
- [x] 运行 CoverageReportTests、OnlineStyleContractTests、OnlineArchitectureContractTests，检查零命中报告、错误格式、类别与矩阵解析仍按预期判定。执行公共检查。
- [x] 主会话提交 `test: 为契约和覆盖率解析设置正则超时`，独立审查。

### Task 3: S3887 固定发现结果与覆盖矩阵集合

**Files** `G/Contracts/{DiscoverableOnlineTestApiCategoryContract,PublicApiCoverageMatrixContract,OnlineArchitectureContractTests}.cs`，如消费者类型有要求，限直接调用点适配。

**Interfaces** 保留 DiscoverableTests、DiscoverableFirstClassApiCategories、Rows、AllowedFirstClassApiCategories、ClaimedFirstClassApiCategories 的名称、元素顺序和去重语义。

- [x] 复现 5 个可变数组字段，改为实际不可变的集合。确保初始化顺序和消费者的集合比较仍有效，不将原数组简单换成可写属性或暴露可强转回原数组的接口。
- [x] 运行 OnlineDiscoverySafetyTests、OnlineArchitectureContractTests 和 RestrictedIsolationContractTests，核对不能修改共享集合、直验与暂缓类别仍获区分。执行公共检查。
- [x] 主会话提交 `test: 固定场景发现与覆盖矩阵的共享集合`，独立审查。

### Task 4: S1764 验证同一用户实例的相等语义

**Files** `G/Behavior/Mapping/SharedModelTests.cs`。

**Interfaces** `UserInfo.Equals(object?)` 的同引用、同类型同 ID、空值、不同 ID、不同类型均须实际调用。

- [x] 复现第 137 行自比较，利用已有去重集合按改名后的等值用户查回原实例，断言引用身份并验证实例相等。不得删除同引用分支或只为改名增加别名。
- [x] 运行 SharedModelTests 并确认 UserInfo 的相等判断仍全覆盖。执行公共检查。
- [x] 主会话提交 `test: 用集合查回的实例验证用户相等语义`，独立审查。

### Task 5: S8949 分离取消操作和测试观察

**Files** `G/Behavior/Session/WebSocketWarmupShutdownTests.cs`、`G/Behavior/Transport/{WebSocketFailureTests,WebSocketPendingRequestTests,WebSocketShutdownRaceTests,WebSocketShutdownTests}.cs`、`G/Support/PausedCancellation.cs`。

**Interfaces** 保持被测取消源、独立观察时限与清理顺序。

- [x] 复现 17 处云端及 4 处本地额外诊断。对有独立时限的观察、暂停与回收显式传入 `CancellationToken.None`，保留原时限。对测试本就传递的令牌保持来源，避免被测操作的取消替代观察结果。
- [x] 运行上述 WebSocket 测试，复核异常令牌、挂起与关闭状态、一次性清理，重复跑竞争用例。执行公共检查。
- [x] 主会话提交 `test: 明确 WebSocket 取消与清理的观察边界`，独立审查。

### Task 6: S8949 传递生成器的取消令牌

**Files** `ProtoGenerator/{ProtoGeneratorApp,ProtocExecutor}.cs`、`G/Behavior/Generator/{ProtoGenerationTests,ProtocProcessTests}.cs`。

**Interfaces** 保留 RunAsync、GenerateAsync 签名、标准流并发读取、输出格式与退出码，取消保持原始令牌。

- [x] 复现 21 处输出及 2 处读取诊断。先写并运行一个能在旧实现失败的离线测试，验证取消能到达输出阶段，不继续生成。
- [x] 为 `WriteLineAsync` 使用带令牌的文本内存重载，保留空行。标准输出与错误读取带调用方令牌，等待退出时仍传播取消，避免两管道互相等待。
- [x] 运行 Generator 行为组，复核中途取消、真实工具进程的离线用例、成功与失败输出。主会话在独立副本连续生成两次并比对清单和哈希，执行公共检查。
- [x] 主会话提交 `fix: 将取消令牌传递到生成器输出和进程读取`，独立审查。

### Task 7: S5332 精确验证离线 HTTP 协议

**Files** `G/Behavior/Admins/AdminReadRequestTests.cs`、`G/Behavior/Forums/{ForumAccountRequestTests,ForumDiscoveryRequestTests,ForumListingRequestTests,ForumMediaTests}.cs`、`G/Behavior/Messages/MessageRequestTests.cs`、`G/Behavior/Threads/ThreadManagementRequestTests.cs`、`G/Behavior/Transport/HttpParityHandlerTests.cs`、`G/Contracts/WireParityContractTests.cs`，可在 `G/Support` 增加复用的地址断言。

**Interfaces** 断言依据独立预期值，不从生产常量推导。保留明文协议与显式 HTTPS 输入两种分支。

- [x] 复现 16 条测试诊断。以标准 URI 组件构造合成输入，明确检查协议、完整主机、端口、路径、查询顺序、片段和用户信息，保持原有完整地址的约束。无效 Referer 仅需保持非法和透传，使用非法 HTTPS 样例。
- [x] 不用字符串拆分躲避诊断，不抑制这 16 条。复核错误的 scheme、主机或查询被拒绝，保留 WireParityContractTests 的协议漂移负例。运行上述测试及公共检查。
- [x] 主会话提交 `test: 按协议组件核对离线 HTTP 地址`，独立审查。

### Task 8: S5332 限定图片协议的兼容例外

**Files** `AioTieba4DotNet/Protocols/Forums/ForumMedia.cs`，复用 ForumMediaTests、WireParityContractTests。

**Interfaces** 保留 `get_images` 台账的主机、HTTP、尺寸路径和 Referer，显式输入仍接受 HTTP 和 HTTPS。

- [x] 核对上游 client.py 的 hash 三档与 portrait 地址。按用户决定，保留 HTTP，只在 GetImageByHashAsync 和 GetPortraitAsync 两个方法为 4 处标注具体协议依据并局部抑制 S5332。禁止扩大作用域。
- [x] 明文传输仍有被观察与篡改的风险，此例外不提供传输加密。运行两组契约测试与公共检查，确保行为及公开快照不变。
- [x] 主会话提交 `fix: 限定图片与头像 HTTP 协议的兼容例外`，独立审查。

### Task 9: S4790 限定离线协议校验的兼容例外

**Files** `G/Behavior/Transport/{ChatroomConnectionTests,LoopbackWebSocketPeer}.cs`。

**Interfaces** 保留合成请求独立计算的 MD5 预期值与 RFC 6455 第 4.2.2 节回环握手 SHA-1 计算。

- [x] 复现 2 处诊断，按库中现有局部兼容做法，在仅包含相应协议校验的最小方法上注明用途与缘由并局部抑制 S4790。不得替换算法、复用被测签名结果或变更线上实现。
- [x] 运行 ChatroomConnectionTests 和使用 LoopbackWebSocketPeer 的连接测试，确认请求字段精确比较、回环握手与错误行为保持。执行公共检查。
- [x] 主会话提交 `test: 限定吧群与 WebSocket 协议散列的兼容例外`，独立审查。

## 终验

- [x] 复核规则、位置与同版本本地分析结果。分别披露实际修复、兼容例外、云端尚未重扫的状态。
- [x] 从工作树及同一提交的干净归档各做一次锁定还原、双目标 Release 构建、完整 Governance、原门槛采集与同次报告核验。比较分母与基线并说明差异。
- [x] 复核生成一致性、只读公开基线、文档构建与内部计划排除、所有任务审查及整分支独立审查。

## 本地验收记录

九项代码修复截至 `d986594`。每项由独立实施者和审查者分别完成，规格与质量审查均通过。整分支独立审查通过。下表按云端问题标识计数，本地额外位置单列。目标测试按项筛选，存在交集。

| 任务 | 提交 | 处理 | 云端位置 | 本地额外 | 目标测试通过 |
| ---: | --- | --- | ---: | ---: | ---: |
| 1 | `cba986a` | 隔离并清理临时依赖清单 | 1 | 0 | 8/8 |
| 2 | `8b29b23` | 为 6 处正则设置超时 | 5 | 1 | 53/53 |
| 3 | `e439747` | 固定共享集合与嵌套类别 | 5 | 0 | 17/17 |
| 4 | `40bbcef` | 查回实际实例并验证引用与相等语义 | 1 | 0 | 15/15 |
| 5 | `6a98e44` | 分离 WebSocket 操作取消与超时观察 | 17 | 4 | 97/97 |
| 6 | `d134e94` | 向生成器输出及进程读取传递取消令牌 | 23 | 0 | 24/24 |
| 7 | `235a10f` | 通过独立 URI 组件断言完整地址 | 16 | 0 | 132/132 |
| 8 | `f048b92` | 保留图片与头像的 HTTP，仅在对应方法抑制 S5332 | 4 | 0 | 22/22 |
| 9 | `d986594` | 仅在两个离线协议计算方法抑制 S4790 | 2 | 0 | 15/15 |

**分析范围**　46 个可靠性问题和 28 个安全性问题均已逐项复现。其中 68 处修改实现或测试，6 处按协议保留并注明例外。另处理 5 处本地诊断。7 条目标规则本地剩余 0 处。默认项目分类未复现 25 个云端位置，因此仅在本地核对时对测试项目使用 `Product`。扩大核对范围至基线全部 43 条规则（含上述 7 条目标规则及另 36 条），按文件、行列和规则匹配到 410 个代码异味中的 301 个。另 109 个未取得相同定位。两组本地对比均未发现新增诊断。

**兼容风险**　遵循[图片协议台账](../../related/parity.md)保留 4 处 HTTP。图片和头像的明文传输仍可能被观察或篡改。S4790 的两处例外仅覆盖离线夹具中独立计算的 MD5 签名预期和 [RFC 6455 第 4.2.2 节](https://datatracker.ietf.org/doc/html/rfc6455#section-4.2.2)要求的回环握手 SHA-1。生产算法、全局质量规则和传输行为未改。

**两轮验证**　工作树及同一提交的干净归档逐一比对 769 个文件，均完成锁定还原、双目标 Release 构建与打包。公开 API 快照未改。普通测试及采集各通过 1,193/1,193，均无跳过。同次 Cobertura 与 JSON 复核均通过 40/40，原门槛退出码均为 0。仅运行 `net11.0` 离线测试，未执行 Online。

| 手写代码 | 行命中 | 分支命中 |
| --- | ---: | ---: |
| AioTieba4DotNet | 8,207/8,207 | 2,461/2,461 |
| ProtoGenerator | 135/135 | 34/34 |
| 合计 | 8,342/8,342（100%） | 2,495/2,495（100%） |

覆盖分母比基线增加 1 行，来自生成器的 `WriteLineAsync` 局部函数。两轮的行号与分支位置一致。PDB 与报告核对覆盖了 361 个有可执行代码的手写文件、309 个状态机，含 2 个异步迭代器。唯一未列入行统计的额外序列点位于 `TiebaHttpRequestDescriptor` 声明行，属于编译器生成的复制构造器，与基线一致。没有改动覆盖范围、阈值或排除项。

**补充验证**　关闭竞争 29 项、生成器取消 5 项分别重复三轮，全部通过。协议地址正例及 7 类错误输入在变更前后结论一致。独立副本连续生成两次，每次处理 66/66 个协议文件，API 目录 229 个文件的哈希与基线一致。主包及符号包均为 3.0.0，核对了两个目标的 DLL 和 PDB。文档构建通过，19 个页面共 820 个内部链接无失效，内部计划和维护指南未发布。

**云端状态**　截至本地验收，[SonarCloud 的 master 分析](https://sonarcloud.io/dashboard?id=BaWuZhuShou_AioTieba4DotNet&branch=master)仍对应 `dfa230d`，本地结论不代表新提交已通过云端门槛。
