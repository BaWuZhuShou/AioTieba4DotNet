# AioTieba4DotNet v3 持续迭代与测试设计

调研基线为 2026-12-27 的 `d0c25b7fd828535904a6c58c7a8aae3b2376247b`。本文记录设计和验收边界。正文中“现状”描述该提交，“建议”描述待实施的改动。执行进度只记在后续实施计划中。

仓库内链接指向现行维护位置。要核对实施前的原文或旧路径，先用 `git ls-tree -r --name-only d9cc112` 查找文件，再用 `git show d9cc112:旧路径` 读取。例如 `git show d9cc112:AioTieba4DotNet/Protocols/MessagesProtocol.cs`。调研基线可将提交号换为 `d0c25b7`。

## 决策摘要

目标是让维护者能够从一个业务入口找到修改点，在没有账号和真实网络的环境下验证正常、失败与取消路径，再按需要选择在线场景。用户选择了 **A，按业务逐步收拢职责和测试**，优先考虑长期持续迭代。下文的目录名、内部类型名和工具选择均为设计建议。

用户选定 **方向 1，本轮保持返回结果**。现有公开签名、默认值、结果分类、异常、取消以及可观察的调用顺序是本轮预期。已知差异单列，后续修正需独立决策、验证和发布评估。本轮不变更产品支持矩阵、发布方式，不操作真实账号。

用户同时确定了三个边界。**同步最新 Python 源码与台账，新增能力另开批次**。**默认跳过真实在线执行**，显式开启后继续保留现有筛选与权限检查。这一变化仅作用于测试入口。**建立可信覆盖报告并补齐改动范围的测试，历史缺口单列**。保留全仓行与分支各 100% 的硬门槛，未达标时如实报告失败。

保留一个 NuGet 包、两个目标框架、六个模块，以及直接构造、依赖注入和工厂三种用法。以 [v3 契约](../../adr-v3-contract.md)、[对齐台账](../../related/parity.md)和[公开 API 覆盖矩阵](../../related/public-api-coverage-matrix.md)分别管理产品边界、上游映射和验证声明。业务代码使用 .NET 习惯，接口语义以上游冻结版本为参照。

### 比较过的路径

| 路线 | 改消息发送时从哪里入手 | 长期收益 | 成本与适用条件 |
| --- | --- | --- | --- |
| A · 按职责分批迁移，已选 | 在消息目录找发送流程，用三个用户查询替身验证，再通过原请求族做集成验证 | 每个业务能力可以单独评审和回退，共用传输与生成规则继续复用 | 迁移期新旧组织会共存。每一批都要收掉该能力的旧实现和重复测试辅助代码 |
| B · 维持现有技术分层 | 在 `Modules`、`Protocols`、`Api` 原地精简接口，主要通过现有契约用例验证 | 移动少，短期合并成本低 | 仍需跨目录理解同一个用例，测试替身和长协议类的负担容易重新增长。适合临近发版的小改 |
| C · 全面按六个业务模块重排 | 一次把模块专属协议、请求和映射放到业务目录 | 固定团队长期负责单一模块时，定位和分工很直观 | 需要重定位共享模型、对齐路径和生成器搜索范围，大量文件移动也会增加并行分支冲突 |

选择 A 的依据是仓库已经有可用的统一组合入口和查询接口。当前最需要改变的是一次修改牵涉的职责数和验证难度。可以先把业务编排与测试按领域对应起来，避免同时搬迁底层请求、生成文件和对齐台账。

## 1. 调研证据

### 1.1 规模与验证基线

统计范围为该提交中 Git 跟踪的 C# 文件。行数按文本行计，含注释和空行。生成文件按文件头识别，并以忽略大小写的 `/protobuf/` 路径复核，两者集合相同。

| 对象 | 基线 | 对重构的影响 |
| --- | --- | --- |
| 库 | 374 个手写文件，23,478 行。另有 66 个生成文件 | 保持生成代码与手写代码分开审查，避免批量格式化 |
| 生成器 | 5 个手写文件，284 行。66 份 `.proto` | 计划、执行和命令行职责已有划分，优先补测试 |
| 测试 | Governance 30 个、Online 10 个、Platform 12 个文件，合计 12,706 行 | 将产品行为、仓库契约和真实场景分开定位 |
| 公开基线 | [固定快照](../../../AioTieba4DotNet.Tests.Governance/Contracts/Baselines/public-api.txt) 含 163 个类型、1,318 条记录 | 禁止在测试中自动接受新的预期。除元数据外还需要验证异常、默认值和副作用 |
| 上游与覆盖 | 94 条内部实现映射。145 条公开入口或成员，其中 20 条离线、87 条常规在线、23 条受限在线、15 条暂缓 | 这是矩阵的目标分类。重载可能共用筛选标签，矩阵行数、发现的用例数、代码覆盖率分开统计 |

使用已安装的 SDK 11.0.101 查询 MSBuild 实际属性。现有 Release 库与测试 DLL 含上述提交号，Governance 目录的库文件与库项目的 `net11.0` 文件哈希一致。两个目标的 XML 文档各有 2,526 个成员标识，集合相同。XML 包含非公开成员，这项核对只能说明文档标识一致。

沿用 [Governance 的原离线筛选](../../../AioTieba4DotNet.Tests.Governance/README.md)，以 `--no-build` 验证现有产物，125 项通过、0 失败、0 跳过。Online 只做 `--list-tests`，默认和显式 Safe 均发现 87 项，Restricted 发现 24 项。未连接贴吧，未提交真实写入。上述结果不代表已完成重构后的验收、实网验证或覆盖率测量。

### 1.2 优先处理的证据

| 证据与复核入口 | 设计影响 |
| --- | --- |
| [客户端组装](../../../AioTieba4DotNet/Clients/TiebaClientComposition.cs#L32) 按客户端创建会话、调度器、吧缓存和六个模块。[Thread 与 User 的架构测试](../../../AioTieba4DotNet.Tests.Governance/Contracts/ForumLookupArchitectureContractTests.cs) 已保护窄查询接口 | 保留组合入口，把可复用的依赖约束推广至消息与吧务 |
| [MessagesProtocol](../../../AioTieba4DotNet/Protocols/Messages/MessagesProtocol.cs) 接收包含 30 个方法的 [IUserProtocol](../../../AioTieba4DotNet/Protocols/IUserProtocol.cs)，只调用其中 3 个不同签名。还持有游标并编排私信和吧群发送 | 先拆出用户查询和发送流程，以真实需求决定接口大小 |
| [ForumProtocol](../../../AioTieba4DotNet/Protocols/Forums/ForumProtocol.cs) 的 686 行同时处理身份、签到、图片、搜索、统计和关注，长文件之中有不同的前置条件 | 按用例归属拆解。保留依赖查询与认证的先后顺序，避免单纯按行数拆文件 |
| [ContentMapper](../../../AioTieba4DotNet/Internal/Mapping/Models/Contents/ContentMapper.cs) 的 5 个重载共 724 行。前 3 个重载每次构造数组键字典和闭包，逐片段查找处理函数 | 分离输入差异与公共收集过程，用清楚的分支表达片段分类。性能收益需要测量 |
| [WebSocket 关闭流程](../../../AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketEngine.cs#L385) 在异步方法中同步等待后台任务。[HTTP 超时样例](../../../AioTieba4DotNet.Tests.Governance/Contracts/RetainedTransportParitySupport.cs#L236) 使用 1 ms 超时和 50 ms 延迟 | 用可控任务和时间验证取消、退出和失败聚合，不宣称已复现死锁或不稳定失败 |
| [场景发现](../../../AioTieba4DotNet.Tests.Governance/Contracts/DiscoverableOnlineTestApiCategoryContract.cs#L35) 按路径加载 Online DLL。[结构检查](../../../AioTieba4DotNet.Tests.Governance/Contracts/OnlineProjectLayoutContractTests.cs) 依赖具体 XML 拼写，[风格检查](../../../AioTieba4DotNet.Tests.Governance/Contracts/OnlineStyleContractTests.cs) 按文本扫描，部分目录排除只识别反斜杠 | 建立实际构建依赖，尽量验证求值结果和可发现行为，补 Linux 与 Windows 路径用例 |
| [在线论坛扩展场景](../../../AioTieba4DotNet.Tests.Online/Tiers/Safe/Features/ForumExtensions/Scenarios/ForumExtensionsScenarioTests.cs) 的 1,204 行混合查询、图片、关系写入、资源准备与清理 | 分开只读和变更场景。共享验证和资源助手，单个测试独立持有恢复操作 |
| [覆盖阈值](../../../Directory.Build.targets) 声明行和分支总计 100%，[集中版本](../../../Directory.Packages.props) 列有 Coverlet。两个测试项目求值后的包引用与还原资产均没有 Coverlet，且没有项目引用生成器进行测试 | 目标尚无可核验的仓库总计报告。避免把用例通过解释成满足覆盖阈值 |
| [库指南](../../../AioTieba4DotNet/AGENTS.md)与[Junie 指南](../../../.junie/guidelines.md)仍指向不存在的 `Client.cs`。4 个生成文件实际位于 `GetForumDetail/protobuf` 和 `Profile/protobuf` | 以真实文件和任务命令重写指南，覆盖两种目录大小写。区分公开 `client.Client` 与历史文件名 |

### 1.3 最新 Python 源码与已有 C# 行为

按用户要求，已将本地独立的 `aiotieba/` 参考仓库同步到 [`master@02a503f2`](https://github.com/lumina37/aiotieba/commit/02a503f205ab8b982efe4786e13e670cd97e7677)。GitHub 与 PyPI 的正式版均为 [4.9.0](https://pypi.org/project/aiotieba/4.9.0/)。分支比发布标签多 10 个提交。具体版本、包路径、签名、模型、协议差异与修复条件集中维护在[对齐台账](../../related/parity.md)。独立仓库不参与编译、打包、覆盖或提交。

对比 v4.6.4 至新快照，按 Python 语法树核对公开方法，新增 20 个、移除 4 个、同名签名变化 18 个。这些数字描述上游变化，不能用来估算需要新增的 C# 接口数。例如 `get_recover_info` 在当前 C# 有两个重载，`add_post` 虽从上游移除仍受 v3 支持。对齐新基线不自动引入全局搜索、批量恢复、吧群管理或传输策略变化，不能据此删除现有入口。

对照新基线的 [Python 主题实现](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/api/get_threads/_classdef.py#L105-L124)、[楼层实现](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/api/get_posts/_classdef.py#L180-L204)与 [C# 主题转换](../../../AioTieba4DotNet/Internal/Mapping/Models/Contents/ContentMapper.cs#L22)，可以静态确认以下情况。旧版 v4.6.4 已存在这一分类差异。这里抽查代表路径，未逐一重验全部上游请求。

| 主题首帖输入 | 当前 C# 主分类 | 固定上游主分类 | 需要核对的使用者结果 |
| --- | --- | --- | --- |
| 类型 `2` | `FragAt` | 表情 | `Ats`、`Emojis`、`Frags` 和拼接正文 |
| 类型 `4` | `FragText` | 提及用户，同时参与上游文本集合 | 用户 ID、`Ats`、`Texts` 和片段顺序 |
| 类型 `11` | 表情 | 表情 | 作为对照，避免修正其他类型时破坏已有行为 |

例如只有一个类型 `2` 的主题片段时，当前静态分支产生一个提及项和零个表情项。上游分类相反。C# 的 [FragAt](../../../AioTieba4DotNet/Models/Contents/FragAt.cs#L31) 与 [FragEmoji](../../../AioTieba4DotNet/Models/Contents/FragEmoji.cs#L31) 在导出字典时也分别使用 `4` 和 `2`。公开的 [Content.Texts](../../../AioTieba4DotNet/Models/Contents/Content.cs) 是 `List<FragText>`，`FragAt` 和 `FragText` 是不同模型。对齐前要单独决定如何保持文本含义，不能改变公开集合类型或向 `Frags` 重复加入同一片段。

同样的类型值在转发、主题、楼层、楼中楼和用户历史摘要中需要分别复核。给每种来源保留最小本地样例，记录输入、当前输出、固定上游、预期差异和受影响字段。对其他类型、未知片段和视频语音来源，不能由一个样例推断统一规则。

**后续修复条件**包括复核固定上游导出及对应来源的分类逻辑，提供能重放的离线输入，证明当前值与目标值的差异，确认 `Texts` 与 `Frags` 的兼容表达，评估提醒计数、序列化及旧调用方影响。单独确定版本策略并补齐台账、发布说明和必要迁移示例后，才能在获准的修复批次调整预期。本轮的测试名称与说明应注明它记录的是当前行为，不能把已知偏差标成对齐成功。

## 2. 目标代码布局与依赖方向

将目录按“从业务入口能定位行为”的原则组织。下图列举设计完成后的主要位置。保留已有公开命名空间、手写请求族及其相邻的协议源文件。内部文件移动可以先保持原命名空间，按实际收益决定是否同时调整内部名称。

```text
AioTieba4DotNet/
├─ Clients/                     客户端构造、组合与生命周期入口
├─ Contracts/  Modules/  Models/ 公开签名、薄门面、业务模型
├─ Protocols/
│  ├─ Messages/                 私信、吧群、游标及所需用户查询
│  ├─ Forums/                   身份、分类、查询、关系、媒体
│  ├─ Threads/                  帖子读取、互动、管理
│  ├─ Users/                    用户资料、关系、本人信息
│  ├─ Admins/                   吧务、权限、日志、申诉
│  └─ Client/                   仅连接预热、标识初始化与同步
├─ Api/<上游请求族>/            组包、请求、解包和服务错误
├─ Internal/Mapping/            协议模型到业务模型的转换
├─ Session/                     每个客户端的会话状态与同步
└─ Transport/                   调度、HTTP、WebSocket、吧群传输
```

| 责任方 | 拥有的决定 | 边界与验证 |
| --- | --- | --- |
| `Clients` 与 `DependencyInjection.cs` | 直接构造、DI、工厂统一创建运行时。客户端拥有会话、吧缓存和消息游标 | DI 的客户端按作用域、工厂为单例。每个客户端的可变状态隔离，保留命名 `TiebaClient` 的 HTTP 扩展点 |
| `Contracts`、`Modules`、`Models`、`Exceptions` | 公开参数与默认值、别名展开、领域结果、异常契约 | 保留公开可见性、构造方式和继承能力。示例为 [ThreadModule](../../../AioTieba4DotNet/Modules/ThreadModule.cs#L99) 将不同互动动作映射到同一请求的不同标志 |
| `Protocols/<业务>/` | 取消检查、业务校验、前置查询、操作能力声明、多步调用顺序 | 跨业务仅依赖实际使用的查询签名。一个操作的认证、传输和失败后动作有明确归属，避免通用中介层或每个方法一个类 |
| `Api` 与 `Internal/Mapping` | 请求族拥有协议字段和响应校验。映射器只接收给定数据并构造结果 | 共享 [ApiResponseValidator](../../../AioTieba4DotNet/Api/ApiResponseValidator.cs)。保留各族错误字段和可选字段差异。转换期间不发请求 |
| `Session` 与 `Transport` | 会话前置条件、状态写入和回滚、连接、路由、重试和释放 | [调度器](../../../AioTieba4DotNet/Transport/TiebaOperationDispatcher.cs) 决定传输及成功后的状态提交。每个业务模块只声明可用路径 |

**收拢完成的标志**是同一行为只剩一个生效实现，对应测试可独立运行，调用点和文档能沿同一条路径定位到它。没有独立状态、判断或替身需求的单行转发保留在原有门面。只有职责能独立描述与验证时才新增类型。避免只用 `partial` 把同一大类切成多份，或把所有校验堆进共享工具类。

### 2.1 消息作为第一条业务样例

1. [用户协议](../../../AioTieba4DotNet/Protocols/Users/UserProtocol.cs) 由同一个实例实现内部消息查询接口。该接口仅包含 `GetPanelInfoAsync(string, …)`、`GetSelfInfoAsync(…)` 和 `GetProfileAsync(int, …)`。用窄接口接收这个实例，保留用户模块自身的完整协议。
2. 私信按 ID 与按名称两条入口保持原顺序。名称先解析，随后复用 ID 发送流程。群消息读取、私信发送、已读使用**同一客户端的同一游标**。保留初始化失败后可重试、发送成功后更新、无群时返回空集合及回执类型限制。用屏障验证并发初始化和取消。没有充分证据前不改变重复发送或游标推进规则。
3. 吧群发送拆出独立的编排单元。保留本人资料、吧等级、提及用户、必要的标识同步、发送的先后关系。资料缺失时现有第二次查询属于可观察行为。将长委托中的业务参数聚合为内部请求值，取消令牌独立传递，含账户或正文的类型不自动输出字段。发送失败按原异常传播，不做隐式补发。
4. [吧群发送器](../../../AioTieba4DotNet/Transport/Chatrooms/BlcpChatroomSender.cs) 只分离可独立验证的消息构造、帧读写和连接流程。时间和非确定输入从边界提供，测试用固定样例，不建立真实连接。协议算法、字段及传输模式不随目录调整变化。

### 2.2 其余业务按变化原因拆分

| 业务 | 保留的差异和主要验收 |
| --- | --- |
| Forums | 保留同一客户端共享的身份解析与双向缓存。将媒体 URL 规则、查询和关系写入分开。覆盖命中、冷启动、空名、输入与响应 ID 不同、失败不回填 |
| Threads | 读取与写入分组。HTTP 与 WebSocket 复用同一打包逻辑，验证分页、回复选项、空载荷、服务错误及点赞撤销的标志组合 |
| Users | 资料读取、本人信息合并、社交关系分开。保留不同资料来源的字段优先级、缺省行为和名称与 ID 重载 |
| Admins | 只依赖带操作上下文的吧 ID 解析能力。保留 [管理路径](../../../AioTieba4DotNet/Protocols/Forums/ForumIdentityResolver.cs#L57) 的缓存未命中、认证准备、查询、执行顺序，不借普通查询绕过前置条件 |
| Client | 只处理连接预热、ZId 初始化和同步。消息解析和游标仍由 Messages 负责，不另建重复服务 |

共用参数校验只合并异常类型、参数名、实际值、信息和调用时机均等价的分支。保留分页上限、批量 ID、时间区间、鉴权先后等领域差异。尤其要验证调用时同步抛出与等待任务时抛出的区别，不能机械删除所有 `async` 和 `await`。

### 2.3 映射、会话、传输与诊断

**内容映射。** 保留按来源区分的输入适配，公共部分只做片段收集、分类列表维护、媒体追加和最终索引。用 `switch` 与 `or` 模式替代每次创建的处理字典。以主题、转发、普通楼层、楼中楼、用户历史为测试行，逐项断言空输入与空集合的差别、片段次序、`Index`、`Text`、分类列表、媒体来源和未知类型。相同源片段进入明细列表与分类列表时应保持引用关系。原有三处 `Console.WriteLine` 属于可观察输出，结构迁移时先保留，若切换到库日志须单列行为评估。

**会话与资源。** 保存直连、DI 和工厂各自的资源所有权。由 [HttpCore](../../../AioTieba4DotNet/Transport/Http/HttpCore.cs) 区分外部借入与自行创建的客户端。验证重复释放、同作用域与跨作用域、多客户端缓存和游标隔离。对 [命名客户端](../../../AioTieba4DotNet/DependencyInjection.cs) 单独核对处理器池与 Cookie 容器的生命周期，使用无敏感数据的本地替身验证隔离。[微软关于处理器复用的说明](https://learn.microsoft.com/en-us/dotnet/core/extensions/httpclient-factory) 指出容器可能随处理器共享。这是需要验证的风险，未据此认定发生过跨用户数据混用。不能仅为通过结构检查修改 `UseCookies` 或移除宿主配置入口。

**状态与并发。** 按 [会话实现](../../../AioTieba4DotNet/Session/TiebaClientSession.cs) 分别验证 TBS、ZId、客户端标识和连接预热的互斥、失败回滚、取消与再次尝试。多个请求同时等待时用 `TaskCompletionSource` 屏障精确控制顺序。记录消息游标初始化与更新的不同临界区、吧名与数字 ID 的缓存键边界。若发现竞态或碰撞，保留最小复现并独立评估行为影响，不能凭静态审阅宣称发生了线上故障。

**HTTP 与 WebSocket。** 保留 [请求重试策略](../../../AioTieba4DotNet/Transport/Http/TiebaHttpExecutionPolicy.cs) 的单次操作总超时、逐次创建请求、明确允许重试的读取与写入不补发。使用可控时间或已有延迟接口，区分调用方取消、内部超时、连接不可用、发送后连接中断、服务业务错误。允许回退的操作在 `Auto` 下按现有异常条件回退，`WebSocketOnly` 禁止回退，调用方取消、已发送后连接丢失和服务业务错误均不得触发二次发送。只支持 WebSocket 的操作另测，不把 `Http` 对双路径操作的分支外推到所有操作。

关闭连接时按已有 `TryBeginShutdown` 的唯一所有者处理。将后台任务观察改为真正的异步等待，保留监听与心跳发起关闭时跳过自身的规则。验证待处理请求最终完成、失败或取消，推送通道正确结束，预期取消由观察层归一化，其他错误仍能聚合并对外报告。保留同步 `Dispose()` 的公开形状，不引入新的公开生命周期方法。

**日志与诊断。** 公共异常、消息和内部记录分离。新增日志只记录操作名、传输、阶段和错误类别，避免记录凭据、Cookie、请求正文、完整查询串和消息内容。对 [TiebaLogging](../../../AioTieba4DotNet/TiebaLogging.cs) 的全局状态测试需独立恢复，避免污染其他测试。对热路径只报告可复测的耗时与分配数据，功能测试不设机器相关的毫秒阈值。

## 3. C# 和构建约定

[语言版本支持表](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-versioning)与[语言版本配置](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/configure-language-version)和当前 [Directory.Build.props](../../../Directory.Build.props) 一致。保留 [global.json](../../../global.json) 的稳定 SDK 基线、`latestFeature` 滚动规则与禁止预览版设置。SDK 的滚动规则和 C# 语言版本是不同设置。

| 位置 | 可以采用 | 保留边界 |
| --- | --- | --- |
| 两个目标共享的库代码 | [C# 14](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-14) 及更早的稳定语法。使用模式匹配、目标明确的集合表达式、只读内部值对象、已有的文件范围命名空间 | 不设 `LangVersion=latest` 或 `preview`。不为使用新语法复制两套业务代码 |
| 属性和构造 | 仅供单一属性使用的普通校验字段可改 `field`。轻量内部依赖可用主构造函数，基类保存的依赖由派生类复用 | [TiebaOptions](../../../AioTieba4DotNet/Contracts/TiebaOptions.cs) 的三个入口共用同一份超时状态，保留显式字段。锁、`volatile`、跨成员共享状态及公开构造可见性不能机械改写 |
| 集合、扩展与异步 | 纯转换可用 `ReadOnlySpan<T>`，检查新重载绑定与异步跨越。短同步临界区可使用专用 [System.Threading.Lock](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/statements/lock) | 异步互斥仍用 `SemaphoreSlim.WaitAsync`。不改公开扩展入口、DTO 可变性、序列化契约或 `Task` 返回值来追求形式统一 |
| 生成器、测试和确需专用实现的 `net11.0` 代码 | [C# 15](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-15) 的集合构造参数适合显式指定比较器。[场景发现代码](../../../AioTieba4DotNet.Tests.Governance/Contracts/DiscoverableOnlineTestApiCategoryContract.cs#L108) 已使用 `[with(StringComparer.Ordinal)]` | 只在确需穷举不同结果且有实际简化时考虑 `union` 或 `closed`。常规生成成功与退出码保留简单结果类型。无新收益时不加条件编译 |
| Protobuf 派生文件 | 仅由生成器输出 | 不手改，不统一格式，不作为代码风格或手写代码覆盖目标 |

现有 [编辑器规则](../../../.editorconfig) 适用于手写代码。小写 `protobuf/` 也应显式按生成文件处理，统一生成器、格式化、分析器、覆盖与 CodeQL 的范围。保留根级 NuGet 集中版本、锁文件和 Release 溢出检查、XML 输出。测试项目的可空上下文逐项目核对后再统一，避免一轮全库改换行符和编码。

[构建期分析器](https://learn.microsoft.com/en-us/visualstudio/code-quality/disable-code-analysis?view=visualstudio) 当前由 `RunAnalyzersDuringBuild=false` 关闭，普通编译零警告不能替代分析结果。建议先单独跑全量分析并按规则与目录量化，优先处理语义、生命周期和 [MSTest 规则](https://learn.microsoft.com/en-us/dotnet/core/testing/mstest-analyzers/overview)。每批清理后恢复对应范围的构建分析，检查零新增诊断。只有清理完基线或明确逐条处置后才提升严重级别。协议兼容所需的例外限定到具体方法并写明理由。

## 4. 测试入口与证据

### 4.1 一条本地命令，不产生业务流量

建议用一次性进程环境变量 `TIEBA_ONLINE_ENABLED=1` 作为唯一开启值。缺失、空串、`0`、`true` 或其他文本都保持关闭。专用账号配置、已有配置文件、筛选表达式、IDE 运行按钮都不能代替开关。示例只给出单次进程赋值，不建议写入用户环境或仓库配置。保留 MSTest、VSTest、三个测试相关项目、单一 `net11.0` 目标和现有测试类别。

| 操作 | 设计完成后的预期 |
| --- | --- |
| 无开关，在根目录 `dotnet test -c Release` | 运行全部 Governance，Online 按现有默认选择 Safe 并报告跳过。即使机器上有配置文件，也不会加载在线账号或连接真实服务。首次还原依赖可能需要 NuGet 网络 |
| `dotnet test AioTieba4DotNet.Tests.Governance -c Release` | 无需排除任何用例。即使外部设置了开关，也只用本地替身和合成配置。通过 `--no-restore` 使用已还原依赖可在断网时验证 |
| Online 加 `--list-tests` | 只发现测试。默认 Safe，显式选择 Restricted 仍可列出。不开启开关，不读取在线配置 |
| 显式筛选某个 `Api:*` 或 `Tier:*`，开关关闭 | 匹配场景逐个显示跳过原因，真实执行次数为零。没有匹配用例与已跳过必须分开报告 |
| 显式开启并在 Online 项目选择 Safe | 才允许加载原有环境。保持账号、数据和能力检查，满足条件的场景可产生真实写入 |
| 显式开启并选择 Restricted | 仍需 `restricted.optIn`、专用账号、权限与资源。不能通过总开关替代已有受限检查 |

**开关的作用域。** 用户选择显式开启后保留现有筛选与权限检查，设计因此不增加第二层启动器限制。测试进程只知道自己接收到的环境值，无法分辨它来自单次赋值还是长期继承。开关为 `1` 时，根目录、直接运行项目与 IDE 都可能执行真实写入。命令行未提供筛选时当前项目的默认选择是 Safe，自定义筛选会覆盖该默认值。只用 `Api:*` 或运行器自行选择全部用例时，可能匹配受限场景，受限检查仍然生效。操作示例必须同时给出 `Tier:*` 和 `Api:*`，只在专用进程设置变量。不能把默认筛选当作授权机制。

**执行顺序。** 按 [MSTest 生命周期](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-mstest-writing-tests-lifecycle) 设计。将 [OnlineExecutionTestBase](../../../AioTieba4DotNet.Tests.Platform/Execution/OnlineExecutionTestBase.cs) 构造函数中的 `LoadCurrent()` 延后。真实测试在基类 `TestInitialize` 阶段检查开关，关闭时通过 `Assert.Inconclusive` 说明跳过原因。通过后才按需加载环境，再经 [OnlineExecutionGate](../../../AioTieba4DotNet.Tests.Platform/Execution/OnlineExecutionGate.cs) 进入对应能力检查。构造、字段初始化、测试发现、跳过后的释放都不得触发配置加载或访问服务。禁止在业务用例中自行读取环境、创建第二条执行路径或通过全局开关跳过 Governance。

**离线复用。** [清理成功与隔离探针](../../../AioTieba4DotNet.Tests.Governance/Contracts/OnlineCleanupContractTests.cs)及[清理失败探针](../../../AioTieba4DotNet.Tests.Governance/Contracts/OnlineCleanupFailureContractTests.cs)均由 Governance 主动创建，两处都应注入合成环境。其他配置测试也使用显式字典和隔离临时文件。把开关值解析和加载时机拆成可独立验证的小函数，使用计数替身证明未开启时读取、创建连接、执行动作均为零。对 Online 的反射检查覆盖每个可发现类，确保新用例使用相应执行基类，不允许合成环境构造入口成为真实场景绕行路径。

**验收。** 用进程隔离的测试环境运行关闭开关、错误值、无配置、无效配置和仅发现测试几种情况。用测试结果文件核验每个被发现的 Online 用例的跳过状态及原因，不能只看命令退出码。开启分支用合成对象和无副作用委托验证 Safe、Restricted、权限不足、清理及失败隔离。未经授权不启用真实场景。迁移完成之前仍须遵守当前 [Governance README](../../../AioTieba4DotNet.Tests.Governance/README.md) 中的排除规则，禁止直接运行未保护的全量命令。

### 4.2 三个项目各自负责什么

```text
AioTieba4DotNet.Tests.Governance/
├─ Behavior/<业务或子系统>/       离线行为、输入与结果、失败和并发
├─ Contracts/                   公开快照、结构、场景发现、覆盖矩阵
└─ Support/                     少量共用的可控传输、时间和样例
AioTieba4DotNet.Tests.Platform/
├─ Configuration/               显式配置解析与来源
├─ Contracts/                   标签及类别约定
├─ Execution/                   真实执行开关、能力检查、补偿与审计
└─ Support/                     仓库路径和项目文件读取
AioTieba4DotNet.Tests.Online/
└─ Tiers/<Safe 或 Restricted>/Features/<场景>/Scenarios/
```

- **Governance 完全离线。** 先移走两条真实 WebSocket 测试，后解除 `.Contracts.` 命名空间筛选依赖，再迁移行为用例。保留 Governance 中验证 Safe 规则的离线用例。不能简单排除 `Tier:Safe`。同一业务的样例与替身优先和用例放在一起，只有多处复用且含义相同才上移。
- **Platform 提供测试能力。** 不承载产品断言。保留同一套环境和补偿机制，不在库中增加测试开关。将仓库寻址、配置解析、场景标签、权限和补偿分开验证。生产项目不依赖测试程序集。
- **Online 只做真实场景。** 将 [两条现有用例](../../../AioTieba4DotNet.Tests.Online/Tiers/Safe/Features/ThreadRead/Scenarios/ThreadWebSocketScenarioTests.cs) 移到 `Tiers/Safe/Features/ThreadRead/Scenarios/`，保留专用资源要求、原有跳过条件和零 HTTP 回退断言。由公开的 [TiebaClientFactory](../../../AioTieba4DotNet/Clients/TiebaClientFactory.cs) 注入带计数阻断处理器的命名 HTTP 客户端，以 `WebSocketOnly` 调用 `Threads`，只要命中 `get_threads` 或 `get_posts` 对应的 HTTP 请求就计数并使验证失败，包括发现主题和异常路径。保留其他必要的前置请求，分别验证两个目标端点，避免误伤连接初始化。无需向 Online 公开产品内部类型。
- **发现数量与覆盖分类分开。** 两条用例分别标注 `Api:Threads.GetThreadsAsync`、`Api:Threads.GetPostsAsync`，保持原有 `Tier:Safe` 和功能分类。若没有其他增删，发现数量应从 Safe 87、Restricted 24 变成 89、24。已有同名标签的重载不重复增加矩阵行。发现检查允许同一接口有多个独立场景，但每个稳定标签都能查到用例。受限、暂缓和仅离线行不得混入宣传示例。
- **场景相互独立。** 继续使用 [MSTest 串行控制](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-mstest-writing-tests-controlling-execution)。把混合读取、关系变更和媒体的类按资源与权限拆分。测试自己核验初始状态、申请资源、登记逆向操作、在客户端释放前清理，并输出脱敏审计。清理失败或遗留未处理资源必须使该用例失败，不影响其他独立用例。明确私信补偿通知不会删除原消息，推荐配额不能返还。

### 4.3 从文件检查转向可观察行为

| 测试层 | 输入和断言 | 适合保留的约束 |
| --- | --- | --- |
| 纯转换 | 给定最小协议对象或脱敏样例，验证完整结果、次序、缺省、引用、错误 | 按来源写表驱动样例。优先 [MSTest 的 DataRow 与强类型 DynamicData](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-mstest-writing-tests-data-driven)，只对输入结构相同的用例参数化 |
| 业务编排 | 窄查询替身、记录调用顺序的发送器和可控任务，检查此前置条件失败后没有后续动作 | 验证异常类型及参数、取消令牌、调用次数、成功提交和失败不写入，能区分重复发送和重试 |
| 请求与传输 | 本地处理器、预构造帧和 [可控时间](https://learn.microsoft.com/en-us/dotnet/core/extensions/timeprovider-testing)，验证请求字段、顺序、回退条件、连接释放 | 优先使用已有延迟抽象。确需时间测试包时只引入测试项目，按仓库集中版本与锁文件维护 |
| 公共契约 | 公开入口、调用方行为样例、元数据快照、包内两个目标 | [快照生成逻辑](../../../AioTieba4DotNet.Tests.Governance/Contracts/PublicApiSnapshot.cs) 与手工维护的批准基线分开。保留默认值、可空性、构造器、枚举和泛型约束的反例 |
| 仓库与文档 | MSBuild 求值、真实编译产物、测试类别、矩阵与可执行文档示例 | 仅对必须存在的路径和禁止的依赖保留结构断言。格式交给分析器。覆盖两种目录分隔符与生成目录大小写 |

[WireParityContractTests](../../../AioTieba4DotNet.Tests.Governance/Contracts/WireParityContractTests.cs) 当前部分断言只要求存在差异。改为按用例逐项列出允许变化的字段、原因和预期值，对多一个差异和少一个约定差异都要失败。配合签名与状态测试，避免快照自动重录。已知的上游差异标为当前行为样例，用单独的台账条件说明目标。不能把当前偏差编码成“已对齐”的断言。

### 4.4 可复现的构建和测试依赖

建议 Governance 增加指向 Online 的[仅构建引用](https://learn.microsoft.com/en-us/visualstudio/msbuild/common-msbuild-project-items?view=visualstudio)（`ReferenceOutputAssembly="false"`）。由构建传递实际 `TargetPath`，把测试程序集定位与反射读取分开。不能扫描任意 `bin`、默默使用旧 DLL 或执行 Online 中的测试方法。验收覆盖全新目录、切换 Debug 与 Release、修改场景后只运行 Governance、引用文件缺失时的清晰诊断。现有 `--no-build` 命令依然要求先构建对应配置。

生成器为不可打包的可执行项目。建议 Governance 直接引用它，并由生成器仅对 Governance 开放内部可见性。改动 [拓扑检查](../../../AioTieba4DotNet.Tests.Governance/Contracts/OnlineTestProjectTopology.cs)、[布局检查](../../../AioTieba4DotNet.Tests.Governance/Contracts/OnlineProjectLayoutContractTests.cs) 和场景发现测试时，明确允许的依赖方向和不可打包边界。不得让产品引用生成器或测试，不让 Online 获取产品内部可见性。

以已有 `net11.0` 测试读取当前程序集。另从已构建的 `net10.0` 产物按同一快照格式只读比较，受控加载时明确校验目标标识与依赖来源，避免默认上下文返回已加载的 `net11.0` DLL。没有目标文件不能宣称已验证。保留[包验证](https://learn.microsoft.com/en-us/dotnet/fundamentals/apicompat/package-validation/overview)，用包内目标一致性补充快照证据。两个目标的元数据检查和包验证不代表在两个运行时都执行过行为测试。

### 4.5 覆盖率与质量报告

目前只能证明配置了目标。设计保留 **仓库合计行覆盖率 100%、分支覆盖率 100%**。把“测试是否通过”“测到多少覆盖率”“是否达到门槛”分开报告。建议把当前无条件的 `CollectCoverage=true` 改为显式启用，由 Governance 引用[集中管理](https://learn.microsoft.com/en-us/nuget/consume-packages/central-package-management)的 `coverlet.msbuild`，设 `PrivateAssets=all`，更新必要的锁文件。默认开发路径不执行插桩。

- 依照 [Coverlet MSBuild 文档](https://github.com/coverlet-coverage/coverlet/blob/master/Documentation/MSBuildIntegration.md) 输出可追溯的本地报告。记录源码提交、SDK、目标、配置、命令与工具版本。覆盖模式独立验证并串行完成，避免多个运行同时修改同一产物。
- 合计只含 `AioTieba4DotNet` 和 `ProtoGenerator` 的手写代码。报告必须同时包含两者且有有效分母。使用仓库手写源文件清单抽查未加载的程序集、可执行行和分支，防止整块缺失。分别列出两个程序集和合计的命中数与总数，不能把百分比简单平均。
- 严格排除派生 protobuf、编译器生成文件和 `obj`。同时验证大小写路径、异步状态机与迭代器的实际映射，避免 `CompilerGeneratedAttribute` 或 `MissingAny` 宽泛排除手写逻辑。不要为了过线省略错误处理、低覆盖文件或整个生成器。
- 以 `net11.0` 离线运行作为首个可复测报告，说明它与特定目标独有分支、实网验证的差别。若存在手写 `net10.0` 专属逻辑，需独立证明覆盖后才能声明全仓达标。显式门槛检查未达标时应失败并保留报告。不能把引入工具等同于已经达到 100/100。

**本轮退出条件由用户确认。** 先在尚未迁移的业务实现上取得同一工具及相同统计范围的初始报告，再逐批核对。所有新增或行为迁移涉及的可执行逻辑都要有直接测试，逐项检查新增和变化的行与分支，包含正常、异常、取消和副作用。纯移动用原方法与行为样例追溯，不能通过改名掩盖丢失的测试。若改动引入新缺口、报告漏算、无法核验或改变统计口径，相关批次不能通过。

初始报告中与本次改动无关的既有缺口逐项记录程序集、路径、方法、未命中的行或分支、所需样例及后续责任模块。将清单保留在实施计划对应的覆盖记录中，原始报告留在本地产物目录。允许这部分补测排入后续批次。只要总计未达标，硬门槛命令仍返回非零并明确标记“全仓覆盖率检查失败”。重构范围的验收结论与全仓门槛分别出具，不声称全部检查通过，不改变发布条件。

## 5. 生成器、发布物与验证环境

保留 [ProtoGenerationPlanner](../../../ProtoGenerator/ProtoGenerationPlanner.cs) 发现与排序、[ProtocExecutor](../../../ProtoGenerator/ProtocExecutor.cs) 组装进程、[ProtoGeneratorApp](../../../ProtoGenerator/ProtoGeneratorApp.cs) 管理退出码的分工。测试用临时目录模拟空树、共享依赖、多个请求族、两种目录大小写、带空格的路径以及缺失文件。通过替身验证调用顺序、取消、非零退出和失败诊断，保留缺少解决方案或 API 目录时返回 1、空树返回 0、单项失败后继续处理其余目标并最终返回非零、取消时停止的行为。真实生成验证使用当前项目随包提供的 `protoc`，报告版本、操作系统和架构，记录是否使用了 PATH 回退，不能把 x64 证据扩推到其他架构。

`.proto` 是维护源。真实生成只在产物可对照且不会覆盖他人修改的环境进行。没有协议变化时，重新生成后已跟踪文件无差异且没有新文件或遗留文件。确有协议变化时，单列源文件、派生输出和离线协议样例，重复生成后结果稳定。对生成文件的排除同时覆盖 `Api/Protobuf`、各请求族的 `Protobuf` 和实际存在的 `protobuf`。

[库项目](../../../AioTieba4DotNet/AioTieba4DotNet.csproj) 已开启包验证、兼容框架严格检查、符号包和 Release XML。保留 [制品脚本](../../../.github/scripts/validate-package-artifacts.sh) 对名称与数量的检查，补充主包内两个目标各自 DLL、XML、依赖、README 和图标的检查，以及 `.snupkg` 的符号匹配。确认使用者不会获得测试组件、生成器或 Python 源码。保留标签驱动发布和 SemVer 判断，本轮不发包、不打标签、不推送。

维持 GitHub Actions 既有构建边界。还原、编译、再生成与打包验证随现有流程运行，保持既有 CodeQL 安排，不将 `dotnet test`、线上配置、账号操作或文档构建接入 Actions。所有行为测试、覆盖率和文档站验证在本地或受控代理环境完成。

## 6. 完整改写维护指南

[Codex 项目指引的读取规则](https://developers.openai.com/codex/guides/agents-md/) 按仓库根目录到当前工作目录加载。维护者在根目录启动会话时，不能假定某个子目录的规则已经自动加载。因此根指引必须显式列出需要主动读取的局部指引，并保留在线执行与提交边界。[Junie 的配置说明](https://junie.jetbrains.com/docs/environment-variables.html) 说明了项目指引的加载方式。考虑已有使用习惯，建议保留 `.junie/guidelines.md` 为简短兼容入口。

下表是目标职责分配。仅前三份 `AGENTS.md` 和 Junie 文件现已存在。设计和计划阶段不会把尚未实现的命令写成当前有效的指南。

| 路径 | 独有内容 | 如何检查 |
| --- | --- | --- |
| [根 AGENTS.md](../../../AGENTS.md) | 一屏可读的任务索引、v3 范围、既有搜索指引、双目标和单包、公开边界、台账与矩阵、真实写入风险、Actions 限制和提交权限 | 从根目录能按任务找到下一级文件与验证命令。保留工具托管的 `jbcontext` 指引，不把会话注入文本复制进仓库 |
| [AioTieba4DotNet/AGENTS.md](../../../AioTieba4DotNet/AGENTS.md) | 从入口到协议和映射的维护路径、状态拥有者、认证与取消、重试与回退、跨业务窄接口、兼容要求、生成代码边界 | 用“新增一个查询”和“改消息发送”走读公开入口、实现、台账和离线测试 |
| [ProtoGenerator/AGENTS.md](../../../ProtoGenerator/AGENTS.md) | 输入、发现、排序、工具来源、退出码、可重复生成和两种目录大小写 | 走读修改一份协议需要哪些手写、派生和验证文件 |
| `AioTieba4DotNet.Tests.Governance/AGENTS.md` | 行为与结构各放何处、合成环境、无联网约束、快照独立审阅与矩阵一致性 | 新检出只运行 Governance 即可，查验场景发现不发请求 |
| `AioTieba4DotNet.Tests.Platform/AGENTS.md` | 开关与配置的优先级、权限、合成替身、脱敏和补偿失败传播 | 不读取真实账号即可验证开关、失败与清理 |
| `AioTieba4DotNet.Tests.Online/AGENTS.md` | 真实副作用、专用资源、Tier 与 Api 选择、测试独立性、清理和无法撤销的动作 | 仅列举用例就可验证标签。明确总开关不会授权真实操作 |
| `docs/AGENTS.md` | 用户文档导航、对齐台账与矩阵职责、迁移与发布说明、内部设计和计划的站点排除、本地构建 | 新增或移动页面后检查导航和渲染链接，内部文档不进入对外站点 |
| [.junie/guidelines.md](../../../.junie/guidelines.md) | 定位根指引和任务索引的兼容入口，保留必要安全提示 | 原 11 节规范逐条确认去向。删除重复前验证下游入口仍可达 |

**写法示例。** 以下是建议的导航内容。正式指引采用简体中文，保留技术标识符和已有工具维护区。

```text
改消息发送
  先读库指引和 Governance 指引
  从 IMessagesModule → MessagesModule → Protocols/Messages 找到动作
  改动涉及协议字段时检查请求族、对齐台账和固定输入
  先跑本地消息行为测试，再核对公开快照
  真实私信会留下记录，常规验收只做在线用例发现
```

**各类文档的职责。** 操作命令在对应 README 维护一次，局部指引给出适用条件与入口。对齐台账负责上游版本、导出、实现路径、认证和差异。覆盖矩阵负责公开接口与筛选标签。ADR 记录长期契约，发布说明与迁移文档只谈使用者需要知道的变化。设计与计划留在 `docs/superpowers/`，不进入 VitePress 公开页面。`skills/aiotieba4dotnet` 供库使用者参考，只在使用方式受影响时同步，保持原有用途。

**清理冲突。** 清除对已不存在的 `Client.cs`、`Attributes/` 和历史目录的现行指导，保留 `client.Client` 生命周期模块。分清[快照来源](../../../AioTieba4DotNet.Tests.Governance/Contracts/Baselines/README.md)中的历史 SDK、提交和路径与现行复核命令，不重写历史证据。全仓检索活动 README、指南和示例，凡涉及 Safe、治理测试排除、覆盖阈值与新的上游根路径均需对应核实。保留既有子代理只回报、主会话验证后按任务路径创建中文 Conventional Commit 本地提交的规则。该授权不含推送、历史改写、提交凭据或跳过检查。

## 7. 交付范围与验收

### 7.1 本次交付

用户明确选择先交付完整调研、中文设计和分阶段实施计划，确认后再决定是否实施。本次同步 Python 参考代码与对齐台账，提供这份设计并在审阅通过后编制计划。除了同步台账、内部文档和必要的站点排除配置，**不修改产品、测试、生成器、工作流、依赖和正式维护指引**。完整改写各指引及落地代码属于后续执行范围。

### 7.2 获准实施后的验收条件

| 方面 | 必须提供的证据 | 不接受的结果 |
| --- | --- | --- |
| 兼容性 | 两个目标编译、公开快照逐条一致、行为表征与失败路径一致、包内容正确 | 为使测试通过重录快照、替换预期返回、移除旧接口或更改默认值 |
| 开发定位 | 各模块有可追踪的入口、职责和离线用例。消息流程只接收三个用户查询。关键状态按客户端持有 | 只换目录、增加无行为的通用层、同一逻辑留两份或每个方法一套抽象 |
| 测试安全 | 干净检出可直接运行 Governance。关闭开关时根测试只运行离线行为，在线场景可发现但不执行。开关与权限组合有负例 | 通过隐藏测试、读取本机账号或跳过整个测试项目换取绿色结果 |
| 并发与资源 | 有重复释放、并发初始化、等待取消、失败回滚、关闭期间新请求和任务完成的可复现样例 | 依赖调度碰运气、超短计时、吞取消、隐藏聚合失败或让请求永久悬挂 |
| 生成与质量 | 真实生成可重复、生成器离线测试可独立跑、两模块覆盖报告可核对、改动范围补测完成、历史缺口逐项另排、未达标明确报告失败、分析器结果可比较 | 把配置当实测，降低门槛、扩大排除或将未执行的门槛报告为通过 |
| 维护与发布 | 指引与实际命令一致，文档站通过，包和标签策略保持，工作流无新增测试执行 | 活动指南互相矛盾、内部设计公开发布、把发现数量或离线样例当真实服务成功 |

**建议的依赖顺序。** 先让默认测试安全、可独立运行，再固定双目标和业务行为基线。消息作为小范围验证。验证架构收益后按业务批次迁移，最后合并跨领域映射与传输验证。每个批次同步相应指南，保留独立回退点。发现真实行为差异时先记录最小复现并隔离该项，其他不依赖它的工作继续。

**留给实施者的选择。** 内部类型名、文件拆分粒度、测试替身的形状、构建输出定位的具体 MSBuild 写法以及报告目录可由实施者选定。优先使用现有工具与依赖。若重新选择需要改变公开表面、生成协议、权限、目标框架、真实写入或发布策略，则独立提交设计决策。涉及真实服务的验证应明确说明授权范围、不可逆影响与此后可确认的证据。
