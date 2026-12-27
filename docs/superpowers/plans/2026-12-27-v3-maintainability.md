# v3 第一阶段 · 安全测试入口与可信基线 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 让默认测试可离线执行，并在业务迁移前取得可复核的契约与覆盖率基线。

**Architecture:** 保留 Platform、Online、Governance 三个测试相关项目。Platform 管执行条件，Online 放真实用例，Governance 只运行本地断言并读取实际编译产物。

**Tech Stack:** MSBuild、MSTest 4.5.3、VSTest、Coverlet MSBuild 10.1.1、Google.Protobuf.Tools 3.37.1、Bash。

**Spec:** [v3 持续迭代与测试设计](../specs/2026-12-27-v3-maintainability-design.md)

## Global Constraints

- 用户已批准按任务实施和独立审查。授权限本地开发与验证。保留一个 NuGet 包、`net10.0` 与 `net11.0`、六个公开模块、构造与 DI 和工厂入口。共享部分以 C# 14 为限，测试和生成器仅用 `net11.0` 与 C# 15，无预览语法。
- 保持公开签名、默认值、返回分类、异常、取消、调用顺序和状态所有权。按[台账](../../related/parity.md)核对 `aiotieba@02a503f2`。不新增上游能力、不删除旧入口、不改生成文件、不自动更新快照。
- 未获单独授权不得执行真实场景。GitHub Actions 保持原构建边界，不加 `dotnet test`、凭据或文档构建。全仓行与分支各 100% 的门槛不下调，未达标如实报告失败。
- 任务 1 和 2 完成前禁止直接运行整套测试或整个 Governance，Online 仅允许 `--list-tests`。根目录存在已忽略的 Python 参考仓库，不参与还原、测试、覆盖或打包。

## Review Focus

- 1. 开关为 `true`、含空白或配置无效时不得读取在线账号，也不得发出请求。对应任务 1。
- 2. 环境缺失造成跳过时，已经尝试过的 HTTP 回退仍必须令验证失败。对应任务 2。
- 3. 全新检出或切换构建配置后不能加载旧场景 DLL。对应任务 3。
- 4. 生成路径含空格、单项失败或处理中取消时，结果与退出状态仍可判断。对应任务 4。
- 5. 误用同一 DLL 比较两个目标或报告漏掉生成器时不能给出通过结论。对应任务 5、6。

---

[一 · 测试与基线](./2026-12-27-v3-maintainability.md) · [二 · 业务职责](./2026-12-27-v3-business-boundaries.md) · [三 · 运行时、指南与终验](./2026-12-27-v3-runtime-and-guides.md)

## 使用顺序与文件分工

本组计划对应本地设计提交 `d218e97`。三阶段分别建立验证基线、按领域迁移、核对运行时与交付边界。每个任务都以独立可验证的提交结束。以下表格只列依赖，执行进度记在各任务复选框中。

| 顺序 | 工作位置 | 可交付结果 |
| --- | --- | --- |
| 一 · 1–2 | Platform 的 Execution、Online 的 ThreadRead、Governance 的 Contracts | 默认零真实执行，两条 WebSocket 场景可发现 |
| 一 · 3–4 | 三项目引用、场景程序集、ProtoGenerator | 独立运行 Governance，验证生成器及构建顺序 |
| 一 · 5–6 | Governance 快照、Directory.Build.targets、覆盖报告 | 双目标固定快照和变更前覆盖证据 |
| 二 | 库的 Protocols、Internal/Mapping、对应 Behavior 和 Online 场景 | 先用消息验证窄接口，再逐业务迁移，保持结果 |
| 三 | Session、Transport、构建与维护文档 | 并发、清理、分析器、指南、包内容与覆盖结论 |

在仓库根目录的同一 Bash 会话执行。项目使用 SDK 11.0.101 或 `global.json` 允许的稳定 11.0 特性带。本机若未激活 SDK，可先用 `mise exec dotnet@11.0.101 -- bash`。以下变量也用于准确列出文件路径。

```bash
L=AioTieba4DotNet
G=AioTieba4DotNet.Tests.Governance
P=AioTieba4DotNet.Tests.Platform
O=AioTieba4DotNet.Tests.Online
S=AioTieba4DotNet.sln
unset TIEBA_ONLINE_ENABLED TIEBA_COVERAGE_REPORT
dotnet --version
git status --short --untracked-files=all
```

每项的 `files` 数组只列本项允许改动的文件，移动时包含两端。开始前记录基线，遇到同文件已有改动先隔离，不能把他人修改一起提交。每项验证通过后，用下列命令和该项提供的 `subject` 提交。只由主会话执行，在本地按任务提交，不推送。

```bash
git add -- "${files[@]}" &&
git diff --cached --check -- "${files[@]}" &&
git commit -m "$subject" -- "${files[@]}" &&
git status --short --untracked-files=all
```

用例片段给出测试名和核心断言。每个断言使用对应步骤说明的输入、替身和实际调用结果。在现有行为上做重构时，先确认表征测试在原代码通过，局部反转一个预期验证测试会失败，再恢复正确预期。新边界先运行预期失败的测试。只接受预定原因导致的失败，不把依赖缺失或未知异常算作证据。

### 迁移前核验

```bash
dotnet restore "$S" --locked-mode
dotnet build "$S" -c Release --no-restore
dotnet test "$G" -c Release --no-build --filter 'FullyQualifiedName~.Contracts.&FullyQualifiedName!~ThreadWebSocketOnlineContractTests'
dotnet test "$O" -c Release --no-build --filter 'TestCategory=Tier:Safe' --list-tests
dotnet test "$O" -c Release --no-build --filter 'TestCategory=Tier:Restricted' --list-tests
```

原设计基线为 125 个离线用例通过，Safe 发现 87 项、Restricted 发现 24 项。先保存实际名单并解释执行时的差异。仅列举用例不代表线上通过。现有 Release 产物在本地验证时提示未设置 `VSTEST_ARTIFACTS_DIRECTORY`，VSTest 转用用户私有临时目录。收集 TRX 时应检查实际落盘位置，不能根据这条提示直接断定需要升级测试包。

### Task 1: 在加载在线环境前检查总开关

**Files:** 新建 `OnlineRunPolicy.cs` 和 `OnlineRunPolicyTests.cs`。其余文件负责当前基类、两组离线探针和真实操作说明。

```bash
files=($P/Execution/{OnlineRunPolicy,OnlineExecutionTestBase}.cs
       $G/Contracts/{OnlineRunPolicyTests,OnlineCleanupContractTests,OnlineCleanupFailureContractTests}.cs
       $P/README.md $O/README.md README.md docs/related/release-notes-v3.md
       docs/related/public-api-coverage-matrix.md .junie/guidelines.md)
subject='test: 在加载在线配置前要求进程显式开启执行'
```

**Interfaces:** 消费 `OnlineTestEnvironment.LoadCurrent()`、`OnlineTestEnvironment.LoadFromRepository(string, IReadOnlyDictionary<string,string?>?)` 和原有 `OnlineExecutionGate`。提供 Platform 的 `public static OnlineTestEnvironment OnlineRunPolicy.Load(string? enabled, Func<OnlineTestEnvironment> load)` 与 `public void OnlineExecutionTestBase.InitializeOnlineExecution()`。

- [x] **1. 写失败用例。** 在 `OnlineRunPolicyTests` 使用 `[TestMethod]` 和 `[DataRow]`。`fixture` 来自临时目录中的 `{"safe":{}}`、`{"restricted":{}}` 模板和空环境字典。覆盖未设置、空、`0`、`true`、` 1 ` 与 `1`。关闭时委托模拟损坏的配置，必须没有调用。

```csharp
// DisabledNeverLoadsConfiguration(string? value)
Assert.ThrowsExactly<AssertInconclusiveException>(() =>
    OnlineRunPolicy.Load(value, () => { reads++; throw new InvalidDataException(); }));
Assert.AreEqual(0, reads);
// EnabledLoadsOnce()
Assert.AreSame(fixture, OnlineRunPolicy.Load("1", () => { reads++; return fixture; }));
Assert.AreEqual(1, reads);
```

- [x] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~OnlineRunPolicyTests'` 应因尚无 `OnlineRunPolicy` 失败。不能用真实账号试错。
- [x] **3. 接入执行入口。** 仅逐字符等于 `1` 才调用委托，其他值调用 `Assert.Inconclusive` 并在原因中写明 `TIEBA_ONLINE_ENABLED=1`，不输出原值。构造函数保持无外部读取，基类的 `[TestInitialize]` 读取 `System.Environment.GetEnvironmentVariable("TIEBA_ONLINE_ENABLED")` 并传入 `OnlineTestEnvironment.LoadCurrent` 方法组。未初始化访问 `Environment` 直接失败。保留两层的无参构造，并为 `OnlineExecutionTestBase`、`OnlineSafeExecutionTestBase` 各加接收 `OnlineTestEnvironment` 的受保护构造，供两个 `CompensationAuditProbe` 显式注入合成环境。真正在线用例的初始化不能因注入跳过开关。
- [x] **4. 验证调用边界。** 更新所列说明，强调单进程、已有 Safe 写入、Restricted 的独立检查、IDE 继承值和 `--list-tests`。保留 Governance 当前的排除命令至任务 2。运行 `dotnet test "$G" -c Release --filter 'FullyQualifiedName~OnlineRunPolicyTests|FullyQualifiedName~OnlineCleanup|FullyQualifiedName~OnlineGating'`。新用例、账号与权限负例、清理失败和重复释放全部通过。确认 [MSTest 初始化方法签名](https://learn.microsoft.com/en-us/dotnet/core/testing/mstest-analyzers/mstest0008)符合要求。`pnpm --dir docs run build` 成功。
- [x] **5. 提交。** 按本阶段开头的提交命令执行。尚不能直接运行全量测试。

### Task 2: 把两条真实读取迁入 Online

**Files:** 将 `ThreadWebSocketOnlineContractTests.cs` 移入 ThreadRead，改名为 `ThreadWebSocketScenarioTests.cs`。新增发现断言，更新现行运行指引。

```bash
files=($G/Contracts/{ThreadWebSocketOnlineContractTests,OnlineDiscoverySafetyTests}.cs
       $O/Tiers/Safe/Features/ThreadRead/Scenarios/ThreadWebSocketScenarioTests.cs
       $G/README.md $O/README.md README.md .junie/guidelines.md docs/related/release-notes-v3.md)
subject='test: 将真实主题读取移入显式开启的场景项目'
```

**Interfaces:** 消费任务 1 的生命周期、`DiscoverableOnlineTestApiCategoryContract.DiscoverableTests`、`TiebaClientFactory(IHttpClientFactory)`、`ITiebaClient CreateClient(TiebaOptions options)`。提供 `ThreadWebSocketScenarioTests : OnlineSafeExecutionTestBase`，保留原有两个无参 `Task` 测试方法名。

- [x] **1. 固定发现与继承约束。** 在 `OnlineDiscoverySafetyTests` 中令 `rows` 为已发现用例，`ws` 为方法名以 `WebSocketOnlyModeUsesLiveWebSocketWithoutHttpFallback` 结尾的行。逐行匹配方法名前缀与 `Api:Threads.GetThreadsAsync` 或 `Api:Threads.GetPostsAsync`。另外断言类别中有且仅有一档 Tier，且与基类一致。

```csharp
// WebSocketProofsAreGuardedOnlineScenarios()
Assert.HasCount(2, ws);
Assert.IsTrue(ws.All(x => x.Categories.Contains("Tier:Safe")));
Assert.IsTrue(rows.All(x => typeof(OnlineExecutionTestBase).IsAssignableFrom(x.TestClass)));
Assert.IsNull(typeof(OnlineDiscoverySafetyTests).Assembly.GetType(
    "AioTieba4DotNet.Tests.Governance.Contracts.ThreadWebSocketOnlineContractTests"));
```

- [x] **2. 确认失败。** `dotnet build "$S" -c Release` 后执行 `dotnet test "$G" -c Release --no-build --filter 'FullyQualifiedName~OnlineDiscoverySafetyTests'`，应发现 0 条目标场景而期望 2 条。
- [x] **3. 迁移。** 替换直接加载环境与手工组装内部协议的代码，继承 Safe 基类，经 `ExecuteSafeAsync` 使用同一专用资源与跳过条件。以命名 HTTP 客户端工厂注入现有 `BlockThreadReadHttpHandler`，使用 `WebSocketOnly`。保留选择主题、空页、帖子与贴吧身份断言。两种目标端点的计数断言放入涵盖主题发现及读取的 `finally`，即使中途 `Inconclusive` 也不能遗漏回退。保留其他前置请求。不得给 Online 新增产品内部可见性。
- [x] **4. 验证零真实执行。** 先人工检查两条方法都已迁出、所有在线类继承基类、开关测试通过，再运行下列命令。核对结果中 Governance 无跳过且全部通过，Online 的 89 个 Safe、24 个 Restricted 用例分别因开关关闭而未执行。对比原名单，除迁移的两条外不丢失场景。无筛选的默认选择仍为 Safe。分别检查 `$G/TestResults/offline-default.trx` 和 `$O/TestResults/offline-default.trx`，避免同目标的两个项目把 [TRX](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test-vstest) 写到同一文件。核对 `restricted.trx` 的跳过原因，另以 `TIEBA_ONLINE_ENABLED=true` 执行一次仅匹配 `Api:Threads.GetPostsAsync` 的负例，预期同样全部跳过。

```bash
dotnet build "$S" -c Release
dotnet test "$G" -c Release --no-build --filter 'FullyQualifiedName~OnlineDiscoverySafetyTests'
dotnet test "$O" -c Release --no-build --list-tests
dotnet test "$O" -c Release --no-build --filter 'TestCategory=Tier:Restricted' --list-tests
dotnet test "$S" -c Release --no-build --logger 'trx;LogFileName=offline-default.trx'
TIEBA_ONLINE_ENABLED=0 dotnet test "$O" -c Release --no-build --filter 'TestCategory=Tier:Restricted' --logger 'trx;LogFileName=restricted.trx' --results-directory "$PWD/artifacts/test-default"
```

- [x] **5. 更新用户说明。** 移除活动说明中的旧排除命令。验证 `dotnet test "$G" -c Release --no-build` 和 `pnpm --dir docs run build` 均成功。在任务 3 之前仍须先构建整个解决方案。
- [x] **6. 提交。** 使用本阶段开头的提交命令，核对两个迁移端点都在本次差异中。

### Task 3: 让 Governance 自己构建并定位 Online

**Files:** 修改治理项目与项目结构检查，新增 `ScenarioAssembly.cs` 读取本次构建的目标路径。在 Platform 的 Support 统一处理项目路径与求值。

```bash
files=($G/$G.csproj $G/packages.lock.json $G/README.md
       $G/Contracts/{DiscoverableOnlineTestApiCategoryContract,ScenarioAssembly,OnlineArchitectureContractTests,OnlineProjectLayoutContractTests,OnlineStyleContractTests,OnlineTestProjectTopology}.cs
       $P/Support/{ProjectFileSnapshot,RepositoryPaths}.cs)
subject='test: 由构建依赖确定实际场景程序集和项目边界'
```

**Interfaces:** 使用 `ProjectFileSnapshot.Load(string projectName)` 和任务 2 的发现入口。新增 `internal static string ScenarioAssembly.Resolve(string targetPath, string projectName, string configuration)`、`public static bool RepositoryPaths.IsBuildArtifact(string path)` 与 `public static JsonElement ProjectFileSnapshot.Evaluate(string projectName, string configuration)`。

- [x] **1. 写契约反例。** `OnlineArchitectureContractTests` 断言 `bin`、`obj`、`TestResults` 是完整路径段时才排除。`OnlineProjectLayoutContractTests` 用求值结果核对测试项目、目标框架、默认筛选、编译项和引用元数据。仅构建引用与编译引用分开断言。

```csharp
// BuildDirectoriesAreWholeSegments()
Assert.IsTrue(RepositoryPaths.IsBuildArtifact("a/obj/X.cs"));
Assert.IsTrue(RepositoryPaths.IsBuildArtifact(@"a\bin\X.cs"));
Assert.IsFalse(RepositoryPaths.IsBuildArtifact("a/object/X.cs"));
// MissingOrWrongScenarioAssemblyCannotFallBack()
Assert.ThrowsExactly<FileNotFoundException>(() => ScenarioAssembly.Resolve(
    missingPath, OnlineTestProjectTopology.Online, "Release"));
Assert.ThrowsExactly<InvalidDataException>(() => ScenarioAssembly.Resolve(
    typeof(OnlineArchitectureContractTests).Assembly.Location, OnlineTestProjectTopology.Online, "Release"));
```

- [x] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~OnlineArchitecture|FullyQualifiedName~OnlineProjectLayout'` 应报新成员未定义。补最小签名后，应因缺少仅构建引用或旧路径规则失败。
- [x] **3. 改构建与加载。** Governance 对 Online 增加 `ProjectReference`，设置 `ReferenceOutputAssembly="false"`。在 Governance 的 `AfterTargets="Build"` 目标调用 Online 的 `GetTargetPath`，传当前配置与 `net11.0`，将唯一绝对路径写入 `$(TargetDir)online-target.txt`。`Resolve` 校验文件、程序集名称及 `AssemblyConfigurationAttribute`，错误包含期望路径和配置。场景发现从 `AppContext.BaseDirectory` 读此清单，禁止搜索旧 DLL。不要将 Online 加入 Governance 的测试发现源。
- [x] **4. 使检查跨平台。** `Evaluate` 以 `ProcessStartInfo.ArgumentList` 调用 `dotnet msbuild "$projectFile" -nologo -p:Configuration="$configuration" -getProperty:TargetFramework,IsTestProject,IsPackable,VSTestTestCaseFilter -getItem:ProjectReference,PackageReference,Compile`，读取退出码和标准输出 JSON，返回克隆的根元素。使用 `RepositoryPaths` 获取实际路径。编译项和引用按规范化路径集合比对，保留统一声明所有权测试。两个目录扫描调用点复用 `IsBuildArtifact`。测试项目集仍为 Governance、Online，Platform 仍为支持库。
- [x] **5. 独立验证。** `dotnet restore "$G"` 后核对锁文件，再运行 `dotnet restore "$S" --locked-mode`。在干净工作区分别执行 `dotnet test "$G" -c Debug --no-restore` 和 `dotnet test "$G" -c Release --no-restore`，删除 README 中整套构建的先决条件。两个 `online-target.txt` 各指向正确配置。临时改动一条测试类别并只运行 Governance，观察矩阵校验失败，撤销该处试验后恢复通过。
- [x] **6. 提交。** 使用本阶段提交命令，确认 Online 只有构建依赖。

### Task 4: 让生成器的计划和失败可离线验证

**Files:** 修改生成器友元与 Governance 引用，新增生成器测试和记录调用的执行器。保持库的引用图与 `.proto` 不变。

```bash
files=(ProtoGenerator/ProtoGenerator.csproj ProtoGenerator/README.md
       $G/$G.csproj $G/packages.lock.json
       $G/Contracts/{OnlineArchitectureContractTests,OnlineProjectLayoutContractTests}.cs
       $G/Behavior/Generator/{ProtoGenerationTests,RecordingProtocExecutor}.cs)
subject='test: 覆盖协议生成器的排序、参数、部分失败和取消'
```

**Interfaces:** 使用 `ProtoGenerationPlanner.DiscoverTargets(string projectRoot, string apiDirectory)`、`ProtocExecutor.CreateStartInfo(string protocPath, string baseProtobufDirectory, ProtoGenerationTarget target)` 与 `Task<int> ProtoGeneratorApp.RunAsync(string baseDirectory, TextWriter output, IProtocExecutor executor, CancellationToken cancellationToken)`。测试替身实现 `Task<ProtoExecutionResult> GenerateAsync(string protocPath, string baseProtobufDirectory, ProtoGenerationTarget target, CancellationToken cancellationToken)`，公开已调用的 `List<string> Paths`。

- [x] **1. 写样例。** 临时根目录带空格，放 `AioTieba4DotNet.sln`、`AioTieba4DotNet/Api/Protobuf/A.proto` 和 `AioTieba4DotNet/Api/Z/protobuf/B.proto`。替身第一次返回 `new ProtoExecutionResult(false, "", "bad input", null)`，第二次成功。另测无根、缺 Api、空树、已有本地工具和找不到时的 PATH 选择。

```csharp
// ContinuesAfterFailureAndReturnsOne()
Assert.AreEqual(1, exitCode);
CollectionAssert.AreEqual(new[] { "AioTieba4DotNet/Api/Protobuf/A.proto",
    "AioTieba4DotNet/Api/Z/protobuf/B.proto" }, executor.Paths);
Assert.Contains("bad input", output.ToString());
// ArgumentsPreserveWhitespace()
Assert.AreEqual("--csharp_opt=serializable,internal_access", start.ArgumentList[0]);
Assert.AreEqual(target.ProtoFilePath, start.ArgumentList[^1]);
// CancelsBetweenTargets()
await Assert.ThrowsAsync<OperationCanceledException>(() => RunWithCancellationAsync());
Assert.HasCount(1, executor.Paths);
```

- [x] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~ProtoGenerationTests'` 应因缺少生成器引用或内部可见性失败。
- [x] **3. 接入。** Governance 增加对 `ProtoGenerator/ProtoGenerator.csproj` 的普通项目引用，生成器加 `InternalsVisibleTo Include="AioTieba4DotNet.Tests.Governance"`。只调整 Governance 的预期，确认业务包和 Online 没有这条引用。测试本地函数 `Task<int> RunWithCancellationAsync()` 在第一次调用返回成功时取消传入的令牌，验证不会再执行第二个目标。每例结束释放临时目录。无根和无 Api 为 1，空树为 0。
- [x] **4. 验证。** `dotnet restore "$G"` 后检查锁文件，运行 `dotnet restore "$S" --locked-mode` 和 `dotnet test "$G" -c Release --no-restore`。只在确认库目录干净的隔离环境运行两次 `dotnet run --project ProtoGenerator/ProtoGenerator.csproj -c Release --no-restore`。两次均用项目自带工具，记录版本与架构，预期成功 66 份、失败 0 份，`git status --short --untracked-files=all -- "$L/Api"` 每次均为空。若工具回退至 PATH，单独说明来源，不声称已验证随包工具。更新生成器 README，注明批量失败的非零退出。
- [x] **5. 提交。** 使用本阶段提交命令，排除生成产物。

### Task 5: 用两份实际的库程序集验证同一公开快照

**Files:** 新增 `TargetApiSnapshot.cs`，更新测试与现行复核命令。保留原始 SDK 记录及已批准的 `public-api.txt`。

```bash
files=($G/$G.csproj $G/Contracts/{TargetApiSnapshot,PublicApiBaselineContractTests}.cs
       $G/Contracts/Baselines/README.md)
subject='test: 按目标框架核验两份程序集与 v3 公开快照'
```

**Interfaces:** 复用 `PublicApiSnapshot.Create(Assembly)`、`PublicApiSnapshot.Difference(string, string)`。新增 `internal static string TargetApiSnapshot.Read(string assemblyPath, string expectedFramework)`。

- [x] **1. 写入两条测试。** `expected` 从已有嵌入资源读取。错误框架、错误程序集和文件缺失必须失败，包含诊断信息。

```csharp
// BothLibraryTargetsMatchApprovedApi()
Assert.IsNull(PublicApiSnapshot.Difference(expected, TargetApiSnapshot.Read(path10, "net10.0")));
Assert.IsNull(PublicApiSnapshot.Difference(expected, TargetApiSnapshot.Read(path11, "net11.0")));
// ReusingNet11AsNet10IsRejected()
Assert.ThrowsExactly<InvalidDataException>(() => TargetApiSnapshot.Read(path11, "net10.0"));
Assert.ThrowsExactly<FileNotFoundException>(() => TargetApiSnapshot.Read(missing, "net10.0"));
```

- [x] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~PublicApiBaselineContractTests'` 因缺少新读取器失败。不能复制当前程序集冒充第二个目标。
- [x] **3. 实现双目标输入。** 在任务 3 的构建目标内按当前配置补建库的 `net10.0` 目标，用两个内层构建的 `GetTargetPath` 输出 `$(TargetDir)library-targets.txt`，逐行写目标与绝对路径。验证两路径不同、文件名和程序集名匹配。独立可卸载的 `AssemblyLoadContext` 从指定绝对路径读取，核实 `Location` 和 `TargetFrameworkAttribute` 分别为 `.NETCoreApp,Version=v10.0`、`.NETCoreApp,Version=v11.0`。依赖按构建产物定位，禁止从默认上下文取同名产品替代目标，读完卸载。不把版本、机器路径写入快照。
- [x] **4. 验证。** 在新输出目录运行 `dotnet test "$G" -c Release`，预期两个目标均匹配 1,318 条批准记录。`git diff --exit-code -- "$G/Contracts/Baselines/public-api.txt"` 无输出。README 说明这是元数据核验，测试仍只在 `net11.0` 运行。
- [x] **5. 提交。** 使用本阶段提交命令，不包含快照文件。

### Task 6: 取得业务迁移前的覆盖报告

**Files:** 沿用 `Directory.Packages.props` 的固定版本。只在 Governance 引用覆盖工具。新建本地报告校验器和人工缺口记录，原始产物归入已忽略的 `artifacts/`。

```bash
files=($G/$G.csproj $G/packages.lock.json Directory.Build.targets $G/README.md
       $G/Contracts/{OnlineProjectLayoutContractTests,CoverageReportTests}.cs
       $G/Support/CoverageReport.cs)
subject='test: 显式采集库与生成器的仓库总覆盖率'
```

**Interfaces:** 新增 `internal static (long Lines, long HitLines, long Branches, long HitBranches) CoverageReport.Read(Stream cobertura)`。用 `XDocument` 读取 Cobertura，按模块和源文件核实分母。测试传合成 XML，真实报告根据 `TIEBA_COVERAGE_REPORT` 指定的文件做第二次离线校验。

- [x] **1. 写报告测试。** 合成两个各有两行、两个分支的包，第一包命中 2 行 1 分支，第二包命中 1 行 0 分支。对空分母、缺包、重复包、误纳生成文件和混入测试组件各写反例。

```csharp
// CountsOnlyBothProductModules()
Assert.AreEqual((4L, 3L, 4L, 1L), CoverageReport.Read(bothModules));
Assert.ThrowsExactly<InvalidDataException>(() => CoverageReport.Read(libraryOnly));
Assert.ThrowsExactly<InvalidDataException>(() => CoverageReport.Read(emptyBranches));
Assert.ThrowsExactly<InvalidDataException>(() => CoverageReport.Read(generatedSource));
```

- [x] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~CoverageReportTests'` 因校验器缺失失败。用 `dotnet msbuild "$G/$G.csproj" -getItem:PackageReference` 确认基线无实际采集包。
- [x] **3. 接入。** Governance 使用 `coverlet.msbuild` 和 `PrivateAssets="all"`。移除无条件采集，普通运行默认关闭，显式 `-p:CollectCoverage=true` 保留 `Threshold=100`、`ThresholdType=line,branch`、`ThresholdStat=total`、`IncludeTestAssembly=false`。限定 `[AioTieba4DotNet]*,[ProtoGenerator]*`，避免把平台程序集算入。排除两种大小写的 protobuf、`obj`、`*.g.cs`、`*.g.i.cs` 和 `*.generated.cs`。审查属性及无源文件排除，不能整体删除异步与迭代器对应的手写行。布局测试允许这一个本地私有包，检查其他集中引用不变。
- [x] **4. 校验分母。** 读取 `packages/package/classes/class/lines/line`，按模块、规范化文件路径、行号去重命中行，忽略同一条记录的重复展示。分支读取 `condition-coverage` 的命中和总数，核对 XML 顶层的四个总计，重复或矛盾的统计应报错。检查两个产品组件都有有效计数并输出各自命中情况。未指定真实文件时仍运行所有合成测试。指定后追加读取，不允许文件不存在时跳过。
- [x] **5. 生成首份记录。** 先运行 `dotnet restore "$G"`，审查锁文件。再运行下列命令，最后一条是独立的硬门槛检查。目录应为本次新建，不能复用旧报告。

```bash
dotnet restore "$S" --locked-mode
dotnet test "$G" -c Release --no-restore
mkdir -p artifacts
report_dir=$(mktemp -d "$PWD/artifacts/coverage-before.XXXXXXXX")
dotnet test "$G" -c Release --no-build -p:CollectCoverage=true -p:CoverletOutputFormat=cobertura%2cjson -p:CoverletOutput="$report_dir/"
```

- [x] **6. 验证报告。** 单独记录门槛的真实退出码和日志。用 `TIEBA_COVERAGE_REPORT="$report_dir/coverage.cobertura.xml" dotnet test "$G" -c Release --no-build --filter 'FullyQualifiedName~CoverageReportTests'` 校验实际文件。核对 PDB 可执行源、异步方法和两个程序集，防止遗漏整类。只有报告有效、普通测试通过且门槛失败可归因于已登记的历史缺口，才可将工具接入本身判为完成。仍按实际值报告全仓失败，禁止软化命令或忽略其他错误。
- [x] **7. 提交。** 使用本阶段提交命令提交采集工具与说明。用已通过独立复审的提交在未改动业务代码的工作区生成可追溯报告，下表单独记录命令和源码版本，确认工具接入前后的产品源码相同。仅在实测后按路径提交本计划的记录。

### 覆盖记录的唯一位置

#### 三阶段实施验收

2026-12-27，Linux x64，SDK 11.0.101。实施起点为 `d9cc112`，覆盖基线为 `c571326`，本次实测提交为 `d15b9a834dc5151cd61da4c228dcb9fbedb3d978`。在干净工作树采集，验收记录单独提交。三份计划中的勾选表示步骤已执行，验收结果以本节为准。

**离线回归通过，报告有效。全仓覆盖率检查失败，WebSocket 关闭完整性有两项失败。** 分支审查提出的握手顺序和在线示例两处问题已修正并复验。

**覆盖与变更范围**

使用与下方基线相同的 [Governance 采集命令](../../../AioTieba4DotNet.Tests.Governance/README.md#采集和复核覆盖率)和新建输出目录。Release，`net11.0`，MSTest 4.5.3，Coverlet MSBuild 10.1.1。441 项通过且无跳过。行与分支合计各要求 100%，两项均失败，采集命令退出 **1**。另一次指定本次报告的 `CoverageReportTests` 通过 40/40。百分比按整数四舍五入。

| 组件 | 行命中 / 总数 | 行覆盖率 | 分支命中 / 总数 | 分支覆盖率 |
| --- | ---: | ---: | ---: | ---: |
| AioTieba4DotNet | 4,932 / 8,127 | 60.69% | 1,118 / 2,505 | 44.63% |
| ProtoGenerator | 102 / 133 | 76.69% | 29 / 38 | 76.32% |
| **全仓合计** | **5,034 / 8,260** | **60.94%** | **1,147 / 2,543** | **45.10%** |

- PDB 与报告逐文件相符，库 355 个可执行源，生成器 5 个。2,106 个方法、两层各 1,213 个条件偏移。XML 逐行明细遗漏的 22 条分支用同轮 JSON 核对，能重建顶层计数。PDB 唯一未映射起点仍为 `TiebaHttpRequestDescriptor.cs` 第 3 行的编译器生成复制构造函数。没有排除异步方法。
- 对照基线的文件、成员和可执行行，改写位置命中 836/838 行、219/219 分支。相同源码移入其他成员的另 49 行、10 个分支均命中。已匹配的旧位置未发现从命中变为未命中。两处例外在 [BlcpChatroomSender.cs](../../../AioTieba4DotNet/Transport/Chatrooms/BlcpChatroomSender.cs#L55) 第 55–56 行，是真实 TCP/TLS 之后的转交和方法结束。原 `c571326` 第 59–65 行及 `c1453af` 第 64–70 行也未走通。内存流入口 `SendConnectedAsync` 命中 4/4 行。没有执行真实连接交接。
- `ContentCollector` 命中 21/21 行、18/18 分支，`ContentMapper` 命中 56/56 行、81/81 分支。`ChatroomFrames` 命中 44/44 行、18/18 分支，`ChatroomPayload` 命中 159/159 行、20/20 分支。行与分支命中不代表已验证交互顺序。隔离复测中，旧版 `ForumIdentityResolver.cs` 第 69 行仅判断一次，Coverlet 却为同一偏移的两条路径均计一次。保留原始计数，业务语义另看断言和反例。
- 下方 1,494 项清单保留基线提交的行号。当前按相同口径，仍有 42 组、1,035 个成员需复核。原始 XML、JSON 与逐成员清单 `remaining.md` 保存在本地同一个 `artifacts/coverage-*/` 目录，不提交生成报告。按职责分批补测，优先覆盖下表中的请求、业务编排和映射。迁移会改变分母和成员边界，成员数量的净减少不等于补齐用例数。

| 补测责任范围 | 成员 | 未命中行 | 未命中分支 |
| --- | ---: | ---: | ---: |
| 请求与响应 | 187 | 796 | 229 |
| 业务编排 | 185 | 768 | 78 |
| 映射 | 116 | 658 | 744 |
| 模型 | 372 | 464 | 133 |
| 传输 | 66 | 359 | 160 |
| 公开模块 | 61 | 61 | 0 |
| 内部基础组件 | 14 | 54 | 17 |
| 协议生成器 | 7 | 31 | 9 |
| 客户端会话 | 19 | 25 | 21 |
| 客户端入口、配置与诊断 | 8 | 10 | 5 |
| **合计** | **1,035** | **3,226** | **1,396** |

**默认运行与兼容性**

- 解决方案锁定还原通过。Debug、Release 分别非增量构建，常规构建均 0 警告、0 错误，Governance 各 441/441。另在没有 `bin` 和 `obj` 的源码归档中用本机缓存锁定还原，直接测 Governance 两种配置也各 441/441。只修改归档内的 Online 源码后重新测试，Online 自动重建，发现检查 3/3 通过。 用 `DOTNET_PROCESSOR_COUNT` 分别模拟 1、2、4、8 个逻辑处理器，交替运行 Debug、Release 共 6 轮，每轮 441 个测试的名称和结果均一致。
- 清空在线变量。独立干净目录根命令 `dotnet test --no-restore` 及工作树的 Release 解决方案回归分别核对 TRX，441 项通过、89 项 Safe 跳过，逐项同名同结果。另筛选的 24 项 Restricted 用 `0` 全部跳过，`true` 下两项帖子读取也跳过。缺失或损坏配置时两条 WebSocket 场景均在读取配置前跳过。对根测试与单独 Governance 的 `connect` 跟踪分别仅见 2、1 次 IP 回环连接。
- 双目标各自对照原 1,318 行公开元数据。逐一移除 .NET 10 的 18 项和 .NET 11 的 11 项依赖，另做 4 个破坏目标清单的负例。33 次均检出，修改前、恢复后的正常对照均通过。公开快照、请求目录、66 个生成文件与工作流无差异。内置 protoc 37.1 连续两轮生成，路径、数量、哈希一致。
- 矩阵 145 行。113 个 Online 场景的方法和标签集合保持一致，移动的 10 个用例仅改变所属类。原贴吧扩展的 32 个测试、34 个辅助方法、4 个字段和 2 个记录经 Roslyn 比对，扣除可见性和新工具类限定名后词法标记相同。真实场景未运行。 两个整层筛选仅用来列举。执行示例各自组合 Tier 与 Api。关闭在线开关后以 `--list-tests` 核对，Safe 的 `Forums.GetForumAsync` 与 Restricted 的 `Admins.GetUnblockAppealsAsync` 各只匹配 1 个查询场景。
- 与实施起点逐项比较，.NET 11 的 1,866 个映射样本、每种构建各 512 个溢出及区域性样本、288 个归一化吧群负载、349 个帧样本均一致。传输契约保留 9 行的 14 个有序差异三元组，只有图片行应用 `cursor`、`timestamp` 两项掩码。校验历史差异不表示已与上游一致，见[对齐台账](../../related/parity.md)。
- 在 .NET 11 Release 关闭分层编译，分别用旧版和当前版处理预建的相同 10 个片段，预热 1,000 次，取 5 组各 2,000 次的线程分配中位数。每次调用 `ThreadInfo` 6,264 → 1,536 B，`OriginThreadInfo` 6,400 → 1,576 B，`PostInfoContent` 5,944 → 1,416 B，`PostInfoList` 2,136 → 1,816 B，枚举入口 1,664 → 1,464 B。结果限这个输入，未测端到端时延。

**整审修正与隔离复验**

- 修正前，在隔离的 `a5ed8f6` 中仅将握手改为先读后写，16 项仍通过。[测试流](../../../AioTieba4DotNet.Tests.Governance/Behavior/Transport/ChatroomPayloadTests.cs#L236)在完整请求刷新后仅放行一帧回复，在当前归档内分别反转握手和 JSON 的请求与读取次序，分别检出 12、10 项失败。正文写完前刷新、重复刷新和漏刷新三种变异各检出 12 项失败。两组恢复生产源码后均为 16/16，生产发送顺序未改。
- 对缺本人资料和缺 `SampleId` 两项，在独立进程禁止创建套接字和连接，直接运行 Debug 和 Release 测试方法。对照程序创建 TCP 套接字时被拒绝，两项均在发起连接前返回预期异常。普通测试进程未强制断网，若将来调整发送前置校验顺序，须在隔离环境复核。

**未通过与后续条件**

1. [WebSocket 关闭与在途请求](../../related/parity.md#websocket-关闭与在途请求)中的两项仍失败。底层正常关闭后在途请求需要调用方取消。底层关闭过程中取消，重新关闭并释放后连接释放计数仍为零，请求及推送读取均需取消。直接释放仍持有的连接有不同结果。对 `d9cc112`、`d0ae810` 与本次库加载同一组 9 个关闭样例，结果相同。修复要先约定异常、通知顺序和释放责任，再验证所有等待方结束、只释放一次且不重发。
2. 同一 DI 根容器内，两个作用域在处理器池有效期间能读到同一合成 Cookie，另一根容器隔离。客户端会话分离。修复设计需要另行核实宿主隔离与兼容性，此处未验证真实账号的出站行为。
3. `allowRetry=true` 且 `MaxReadRetryAttempts=int.MaxValue` 时，Release 抛 `OverflowException`，Debug 抛 `TiebaTransportException`，均为零次创建请求、零次发送。两个配置各 10 个内存样本均与旧版一致。调整前需明确最大合法值与异常契约。

**交付物与验证环境**

- 维护分析用 `dotnet build AioTieba4DotNet.sln -c Release --no-restore --no-incremental -p:RunMaintenanceAnalysis=true`。结合项目、目标、规则、消息、源码和经核实的成员迁移比对，415 → 411 条，涉及 241 个诊断位置。两个库目标各 170，生成器 24，Governance 30，Online 17，Platform 0。消除 CA1861 两条、CA1507 和 CA2263 各一条，未发现新诊断。双目标共 12 个无生成文件头的对照中，四种协议路径按预期排除，手写对照仍报 CA1305。
- 本地按三种标签格式模拟 `3.0.0`、`3.0.0-preview.1`、`3.0.0-rc.2`，并按本阶段步骤重新构建 `3.0.0-local`。主包与符号包的 DLL、XML、PDB 逐字节匹配对应构建，核对版本、仓库提交、README 与图标。两目标锁文件各含 8 个直接依赖，实际包依赖为 8、6。按本次 SDK 清单核实 .NET 11 裁剪 Logging.Abstractions 和 Options。脚本的 6 个有效样本、71 个无效样本结果均符合预期。升级 SDK 或依赖时复核容器、裁剪与调试格式。
- 仅通过本地包引用的独立程序在 .NET 10.0.12 和 11.0.1 核对程序集与符号、构造与工厂、六模块、DI 作用域、缓存和预取消。.NET 10 额外比对 1,866 个映射、512 个边界、288 个归一化负载、344 个帧样本。完整 Governance 仅在 .NET 11 运行。
- 七份指南与 Junie 入口交叉核对。VitePress 构建 19 页，816 个站内链接含 306 个锚点全部可达，内部指南及设计计划未发布。前次在 `613e142` 并行构建时出现 MSB4166，原临时诊断目录未保留，原因未确认。独立重跑、两种常规非增量构建及干净归档均通过。MSBuild 进程内与 VSTest 临时目录回落提示仍存在。没有验证 Windows、远程 Actions、CodeQL、真实服务或发布流程。

#### 迁移前基线

采样提交 `c571326`。Linux x64，SDK 11.0.101，Release，测试宿主 `net11.0`，MSTest 4.5.3 与 Coverlet MSBuild 10.1.1。与实施起点 `d9cc112` 比对，库和生成器的 C# 源码均未变。该提交的两个项目有 379 个手写 C# 文件，其中 346 个有可执行位置。测试支持项目、独立 Python 仓库、66 个生成文件和构建中间文件不计入分母。

**全仓覆盖率检查失败。** 普通离线测试 192 项全过。独立采集也有 192 项通过，但行与分支合计均低于 100%，命令退出码为 1。报告校验套件 40 项通过，其中包括对本次实际文件的复核。下表百分比由整数相除后四舍五入至两位小数，工具控制台的截断值可能相差 0.01 个百分点。

| 组件 | 行命中 / 总数 | 行覆盖率 | 分支命中 / 总数 | 分支覆盖率 |
| --- | ---: | ---: | ---: | ---: |
| AioTieba4DotNet | 2,495 / 8,381 | 29.77% | 513 / 2,500 | 20.52% |
| ProtoGenerator | 102 / 133 | 76.69% | 29 / 38 | 76.32% |
| **全仓合计** | **2,597 / 8,514** | **30.50%** | **542 / 2,538** | **21.36%** |

**复测方法**见 [Governance 指南](../../../AioTieba4DotNet.Tests.Governance/README.md#采集和复核覆盖率)。本次在原计划命令上补充同一轮的 JSON 输出。实际采集命令单独运行，外部保存其退出码与日志。每次使用新的输出目录，避免把前一次报告当成本次结果。Linux 的用户共享内存目录只读时，用权限为 0700 的临时目录承载本次进程的命名互斥锁。

```bash
unset TIEBA_ONLINE_ENABLED TIEBA_COVERAGE_REPORT
G=AioTieba4DotNet.Tests.Governance
dotnet restore AioTieba4DotNet.sln --locked-mode
dotnet build AioTieba4DotNet.sln -c Release --no-restore
dotnet test "$G" -c Release --no-build --no-restore
mkdir -p artifacts
report_dir=$(mktemp -d "$PWD/artifacts/coverage-before.XXXXXXXX")
mkdir -m 700 "$report_dir/runtime"
XDG_RUNTIME_DIR="$report_dir/runtime" dotnet test "$G" -c Release --no-restore --no-build \
  -p:CollectCoverage=true -p:CoverletOutputFormat=cobertura%2cjson -p:CoverletOutput="$report_dir/"
```

保存门槛检查结果后，再独立核对报告。不能用复核命令的退出码替换覆盖率检查的退出码。

```bash
TIEBA_COVERAGE_REPORT="$report_dir/coverage.cobertura.xml" dotnet test "$G" -c Release \
  --no-build --no-restore --filter 'FullyQualifiedName~CoverageReportTests'
```

**分母核对**

- 库有 341 个可执行源文件，生成器有 5 个。按 PE 与 PDB 的调试标识验证对应关系，逐文件与报告交叉核对。所有 1,963 个 `MoveNext` 可见起点均有覆盖行映射，包括迭代器。唯一未映射的 PDB 起点是 `TiebaHttpRequestDescriptor.cs` 第 3 行，对应带 `CompilerGeneratedAttribute` 的记录复制构造函数。第 5、10–15 行的手写构造路径已计入。
- 对照两个模块的 2,050 个方法，XML 顶层计入了 2,538 个分支，逐行明细只列出 2,516 个。11 处属性的行号归于 getter，构造函数在相同行号上另有 22 个分支，命中 5 个。在类和方法两层各核对 1,216 个条件偏移量，再按路径、类型、方法签名和行号复核同次 JSON 的分支，可重建顶层数值。原始文件保持不变。采集异常的零命中报告不作基线。
- 只核验两个目标的公开元数据，未在 .NET 10 或 Windows 上运行行为测试。未连接真实服务。以上实测不代表线上通过。

下一阶段以经验证的双目标快照、完整的离线命令和真实报告为输入。默认测试仍可能还原 NuGet 依赖。无网络环境应预先还原后使用 `--no-restore`。

#### 迁移前按成员登记的历史缺口

下列 1,494 项按源文件与方法分别登记。路径和行号均指 `c571326`，移动后的文件可用 `git show c571326:文件路径` 定位原文。后续补测按下表各责任范围分批进行。涉及本轮变更的逻辑随本轮复验，表中保留原始读数供追溯。

每行列出未命中的源代码行、未覆盖分支和补测建议。分支栏按源代码行分组，括号内为该方法的 Coverlet 分支序号（Ordinal）。同一行可有多个分支，短横线表示该栏无缺口。异步方法保留 MoveNext 标识，CT 表示 CancellationToken。建议场景需要结合该行实际逻辑设计断言。

| 后续补测批次与责任范围 | 成员数 | 未命中行 | 未命中分支 |
| --- | ---: | ---: | ---: |
| 业务编排 · AdminProtocol | 41 | 227 | 34 |
| 业务编排 · ClientProtocol | 8 | 33 | 0 |
| 业务编排 · ForumIdentityResolver | 1 | 0 | 1 |
| 业务编排 · ForumProtocol | 76 | 384 | 38 |
| 业务编排 · IForumProtocol | 22 | 22 | 0 |
| 业务编排 · MessageCursorStore | 12 | 34 | 20 |
| 业务编排 · MessagesProtocol | 31 | 174 | 47 |
| 业务编排 · ThreadProtocol | 55 | 287 | 38 |
| 业务编排 · UserProtocol | 71 | 289 | 16 |
| 传输 · Chatrooms | 27 | 435 | 102 |
| 传输 · Http | 20 | 130 | 85 |
| 传输 · WebSockets | 65 | 459 | 134 |
| 传输 · 调度与回退 | 8 | 17 | 12 |
| 公开模块 · AdminModule | 14 | 14 | 0 |
| 公开模块 · ClientModule | 3 | 3 | 0 |
| 公开模块 · ForumModule | 35 | 35 | 0 |
| 公开模块 · MessagesModule | 8 | 8 | 0 |
| 公开模块 · ThreadModule | 26 | 27 | 0 |
| 公开模块 · UserModule | 29 | 29 | 0 |
| 内部基础组件 | 23 | 163 | 48 |
| 协议生成器 | 7 | 31 | 9 |
| 客户端会话 | 31 | 98 | 52 |
| 客户端入口、配置与诊断 | 23 | 62 | 7 |
| 映射 · Admins | 21 | 186 | 145 |
| 映射 · Contents | 19 | 262 | 55 |
| 映射 · Forums | 34 | 259 | 229 |
| 映射 · Login | 1 | 0 | 3 |
| 映射 · Messages | 5 | 24 | 1 |
| 映射 · Shared | 9 | 24 | 32 |
| 映射 · Threads | 21 | 178 | 206 |
| 映射 · Users | 27 | 130 | 200 |
| 映射 · 配置与共享输入 | 3 | 3 | 6 |
| 模型 · Admins | 92 | 92 | 26 |
| 模型 · Contents | 61 | 95 | 24 |
| 模型 · Forums | 128 | 140 | 34 |
| 模型 · Messages | 17 | 23 | 6 |
| 模型 · Shared | 26 | 44 | 28 |
| 模型 · Threads | 68 | 87 | 20 |
| 模型 · Users | 61 | 79 | 2 |
| 请求与响应 · Admins | 27 | 128 | 22 |
| 请求与响应 · Client | 12 | 92 | 2 |
| 请求与响应 · Forums | 56 | 269 | 76 |
| 请求与响应 · Messages | 21 | 95 | 16 |
| 请求与响应 · Threads | 61 | 335 | 89 |
| 请求与响应 · Users | 86 | 411 | 129 |
| 请求与响应 · 公共校验 | 2 | 0 | 2 |
| **合计** | **1494** | **5917** | **1996** |

<details>
<summary>业务编排 · AdminProtocol（41 项）</summary>

`AioTieba4DotNet/Protocols/AdminProtocol.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AdminProtocol(TiebaOperationDispatcher,ForumIdentityResolver)` | — | 24（0） | 传入 null 的 identityResolver，核对 ArgumentNullException 与参数名 |
| `AddBawuAsync · MoveNext` | 30–33, 35–37, 39–42, 45–46 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<AddBawuAsync>b__0` | 43–44 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DelBawuAsync · MoveNext` | 51–54, 56–58, 60–63, 66–67 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<DelBawuAsync>b__0` | 64–65 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `AddBawuBlacklistAsync · MoveNext` | 72–74, 76–79, 81–82 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<AddBawuBlacklistAsync>b__0` | 80 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DelBawuBlacklistAsync · MoveNext` | 87–89, 91–94, 96–97 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<DelBawuBlacklistAsync>b__0` | 95 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetBawuBlacklistAsync · MoveNext` | 102–104, 106–109, 111–112 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetBawuBlacklistAsync>b__0` | 110 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetBawuInfoAsync · MoveNext` | 116–117, 119–120, 122–125, 128–129 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetBawuInfoAsync>b__0` | 126 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetBawuInfoAsync>b__1` | 127 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `GetBawuPermAsync · MoveNext` | 134–136, 138–140, 142–145, 147–148 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetBawuPermAsync>b__0` | 146 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SetBawuPermAsync · MoveNext` | 153–155, 157–159, 161–164, 166–167 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<SetBawuPermAsync>b__0` | 165 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetBawuPostLogsAsync · MoveNext` | 172–173, 175–179, 181–184, 187–188 | 175（0–1） | 省略选项与指定分页和日期范围，核对查询参数的默认值与覆盖值 |
| `<GetBawuPostLogsAsync>b__0` | 185–186 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetBawuUserLogsAsync · MoveNext` | 193–194, 196–200, 202–205, 208–209 | 196（0–1） | 省略选项与指定分页和日期范围，核对查询参数的默认值与覆盖值 |
| `<GetBawuUserLogsAsync>b__0` | 206–207 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetUnblockAppealsAsync · MoveNext` | 214–217, 219–221, 223–226, 228–229 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetUnblockAppealsAsync>b__0` | 227 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `HandleUnblockAppealsAsync · MoveNext` | 234–236, 238–240, 242–245, 247–248 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<HandleUnblockAppealsAsync>b__0` | 246 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetBlocksAsync · MoveNext` | 253–255, 257–259, 261–264, 266–267 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetBlocksAsync>b__0` | 265 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UnblockAsync · MoveNext` | 299–301, 303–306, 308–309 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<UnblockAsync>b__0` | 307 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UnblockAsync · MoveNext` | 313–314, 316–320 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `AdminProtocol.ValidateForumId(UInt64)` | 325 | 324（0） | 传入零和正数吧标识，核对零值触发的越界异常与参数名 |
| `AdminProtocol.ValidateUserId(Int64)` | 342–344 | 342（0–1） | 传入零和正数用户标识，核对零值触发的越界异常与参数名 |
| `AdminProtocol.ValidatePageNumber(Int32)` | 354–356 | 354（0–1） | 传入 0 和 1 作为页码，核对零值触发的越界异常与参数名 |
| `AdminProtocol.ValidatePageSize(Int32)` | 360–362 | 360（0–1） | 传入 0 和 1 作为每页数量，核对零值触发的越界异常与参数名 |
| `AdminProtocol.ValidateOperationType(Int32,String)` | 366–368 | 366（0–1） | 传入负数和零，核对仅负数引发越界异常 |
| `AdminProtocol.ValidateDateRange(Nullable<DateTimeOffset>,Nullable<DateTimeOffset>)` | 372–375 | 372（0–5） | 提供早于起始时间的结束时间和相等时间，核对越界条件及参数名 |
| `AdminProtocol.ValidateAppealIds(IReadOnlyList<Int64>)` | 379–381, 383–386 | 380（0–1），383（2–3） | 传入 null、空列表与含非正数的申诉编号列表，区分参数异常 |
| `AdminProtocol.ValidateEnum(TEnum,String)` | 390–392 | 390（0–1） | 传入已定义和未定义枚举值，核对越界异常与参数名 |
| `BawuTypeWireMapper.ToWireValue(BawuType)` | 399–405 | 399（0–3） | 分别传入三个已定义角色和未知值，核对协议字符串及越界异常 |
| `BawuTypeWireMapper.TryFromWireValue(String,BawuType&)` | 413–414, 416–417, 419–420, 422–423 | 413（0–3） | 分别传入 assist、picadmin、voiceadmin 及未知值，核对返回标志与角色 |

</details>

<details>
<summary>业务编排 · ClientProtocol（8 项）</summary>

`AioTieba4DotNet/Protocols/ClientProtocol.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `InitWebSocketAsync · MoveNext` | 11, 13–16, 18–19 | — | 用本地调度替身核对 WebSocket 初始化路径及预取消时的短路 |
| `<InitWebSocketAsync>b__2_0` | 17 | — | 执行 WebSocket 初始化委托，核对成功结果及未发起额外请求 |
| `InitZIdAsync · MoveNext` | 23, 25–28, 34–35 | — | 用合成响应完成初始化，核对返回值与会话中的 ZId |
| `<InitZIdAsync>b__3_0` | 29–32 | — | 由本地 HTTP 替身返回合成结果，核对初始化请求和取消传递 |
| `<InitZIdAsync>b__3_1` | 33 | — | 返回指定 ZId，核对会话写入值 |
| `SyncAsync · MoveNext` | 39, 41–44, 49, 51–52 | — | 本地模拟同步成功，核对客户端和样本标识 |
| `<SyncAsync>b__4_0` | 45–48 | — | 记录同步 HTTP 请求，核对取消传递与双标识返回值 |
| `<SyncAsync>b__4_1` | 50 | — | 返回两种不同标识，核对会话的 ClientId 与 SampleId 对应值 |

</details>

<details>
<summary>业务编排 · ForumIdentityResolver（1 项）</summary>

`AioTieba4DotNet/Protocols/ForumIdentityResolver.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumIdentityResolver(TiebaOperationDispatcher,ForumInfoCache)` | — | 12（0） | 传入 null 的 cache，核对 ArgumentNullException 与参数名 |

</details>

<details>
<summary>业务编排 · ForumProtocol（76 项）</summary>

`AioTieba4DotNet/Protocols/ForumProtocol.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumProtocol(TiebaOperationDispatcher,ForumIdentityResolver)` | — | 35（0） | 传入 null 的 identityResolver，核对 ArgumentNullException 与参数名 |
| `FollowAsync · MoveNext` | 62–63, 65–68, 70–71 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<FollowAsync>b__0` | 69 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `FollowAsync · MoveNext` | 75, 77–78, 80–82 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `UnfollowAsync · MoveNext` | 86–87, 89–92, 94–95 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<UnfollowAsync>b__0` | 93 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UnfollowAsync · MoveNext` | 99, 101–102, 104–106 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `SignAsync · MoveNext` | 110–111, 113–114, 116–119, 121–122 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<SignAsync>b__0` | 120 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SignForumsAsync · MoveNext` | 126, 128–131, 133–134 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<SignForumsAsync>b__12_0` | 132 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SignGrowthAsync · MoveNext` | 138, 140–143, 145–146 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<SignGrowthAsync>b__13_0` | 144 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetFollowForumsAsync · MoveNext` | 166–169, 171–174, 176–177 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetFollowForumsAsync>b__0` | 175 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetSelfFollowForumsAsync · MoveNext` | 182–184, 186–189, 191–192 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetSelfFollowForumsAsync>b__0` | 190 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetSelfFollowForumsV1Async · MoveNext` | 197–199, 201–204, 206–207 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetSelfFollowForumsV1Async>b__0` | 205 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetCidAsync · MoveNext` | 233–234, 236–237 | 230（1） | 分类名为空白时核对零返回值，非空时核对吧名解析与分类查询 |
| `GetImageBytesAsync · MoveNext` | 243–244, 246–249, 251–252 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetImageBytesAsync>b__0` | 250 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetImageAsync · MoveNext` | 256–257, 259–262, 264–265 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetImageAsync>b__0` | 263 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetImageByHashAsync · MoveNext` | 270–273, 275–281, 283–286, 288–289 | 272（0–1），275（2–5） | 输入有效和未定义的尺寸枚举，核对图片地址与空图片返回值 |
| `<GetImageByHashAsync>b__0` | 287 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetPortraitAsync · MoveNext` | 294–297, 299–305, 307–311, 313–314 | 296（0–1），299（2–5） | 输入有效和未定义的尺寸枚举，核对图片地址与空图片返回值 |
| `<GetPortraitAsync>b__0` | 312 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SearchExactAsync · MoveNext` | 320–325, 327–330, 333–334 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<SearchExactAsync>b__0` | 331–332 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SearchExactAsync · MoveNext` | 340–343 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `GetLastReplyersAsync · MoveNext` | 348–352, 354–357, 362–363 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetLastReplyersAsync>b__0` | 358–359 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetLastReplyersAsync>b__1` | 360–361 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `GetLastReplyersAsync · MoveNext` | 368–371 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `GetMemberUsersAsync · MoveNext` | 376–381, 383–386, 388–389 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetMemberUsersAsync>b__0` | 387 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetMemberUsersAsync · MoveNext` | 394–398, 400–402 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `GetRankForumsAsync · MoveNext` | 407–410, 412–415, 417–418 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetRankForumsAsync>b__0` | 416 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetRankForumsAsync · MoveNext` | 423–426 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `GetRecomStatusAsync · MoveNext` | 430–433, 435–437 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `GetRecomStatusAsync · MoveNext` | 441–442, 444–447, 449–450 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetRecomStatusAsync>b__0` | 448 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetSquareForumsAsync · MoveNext` | 455–458, 460–463, 468–469 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetSquareForumsAsync>b__0` | 464–465 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetSquareForumsAsync>b__1` | 466–467 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `GetStatisticsAsync · MoveNext` | 473–476, 478–480 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `GetStatisticsAsync · MoveNext` | 484–485, 487–490, 492–493 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetStatisticsAsync>b__0` | 491 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetForumLevelAsync · MoveNext` | 497–500, 502–504 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `GetForumLevelAsync · MoveNext` | 508–510, 512–515, 517–518 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetForumLevelAsync>b__0` | 516 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetRoomListByFidAsync · MoveNext` | 522–523, 525–528, 530–531 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetRoomListByFidAsync>b__0` | 529 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DislikeAsync · MoveNext` | 535–536, 538–541, 543–544 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<DislikeAsync>b__0` | 542 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DislikeAsync · MoveNext` | 548, 550–551, 553–555 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `UndislikeAsync · MoveNext` | 559–560, 562–565, 567–568 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<UndislikeAsync>b__0` | 566 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UndislikeAsync · MoveNext` | 572, 574–575, 577–579 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `GetDislikeForumsAsync · MoveNext` | 584–586, 588–591, 594–595 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetDislikeForumsAsync>b__0` | 592 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetDislikeForumsAsync>b__1` | 593 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `ForumProtocol.ValidateForumId(UInt64)` | 599–601 | 599（0–1） | 传入零和正数吧标识，核对零值触发的越界异常与参数名 |
| `ForumProtocol.ValidateUserId(Int64)` | 611–613 | 611（0–1） | 传入零和正数用户标识，核对零值触发的越界异常与参数名 |
| `ForumProtocol.ValidatePageNumber(Int32)` | 617–619 | 617（0–1） | 传入 0 和 1 作为页码，核对零值触发的越界异常与参数名 |
| `ForumProtocol.ValidatePageSize(Int32)` | 623–625 | 623（0–1） | 传入 0 和 1 作为每页数量，核对零值触发的越界异常与参数名 |
| `ForumProtocol.ValidatePageSize(Int32,Int32)` | 629–631 | 629（0–3） | 分别输入零、上限和超过上限的数量，核对可接受范围和越界异常 |
| `ForumProtocol.ValidateRequiredText(String,String)` | 635–637 | 635（0–1） | 传入空白和有效文本，核对空白文本的 ArgumentException 及参数名 |
| `ForumProtocol.ValidateEnum(TEnum,String)` | 641–643 | 641（0–1） | 传入已定义和未定义枚举值，核对越界异常与参数名 |
| `ForumProtocol.ValidateImageUri(String)` | 647–649, 651 | 647（0–5） | 比较 HTTP、HTTPS、相对地址和其他协议，核对 URI 选择与拒绝条件 |
| `ForumProtocol.EnsureStokenAvailable(String)` | 656–660 | 657（0–1） | 对比合成账号有无 Stoken 时的调用结果和认证异常 |
| `EnsureSelfInfoBootstrapAsync · MoveNext` | 664–669, 673, 675–680, 684–685 | — | 用 HTTP 替身依次返回昵称和主页资料，核对两次调用顺序及后续等级查询 |
| `<EnsureSelfInfoBootstrapAsync>b__55_0 · MoveNext` | 670–672 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<EnsureSelfInfoBootstrapAsync>b__55_1 · MoveNext` | 681–683 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |

</details>

<details>
<summary>业务编排 · IForumProtocol（22 项）</summary>

`AioTieba4DotNet/Protocols/IForumProtocol.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `IForumProtocol.GetCidAsync(String,String,CT)` | 41 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetCidAsync(UInt64,String,CT)` | 46 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetImageBytesAsync(String,CT)` | 51 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetImageAsync(String,CT)` | 56 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetImageByHashAsync(String,ForumImageSize,CT)` | 62 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetPortraitAsync(String,ForumImageSize,CT)` | 68 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.SearchExactAsync(String,String,Int32,Int32,ForumSearchType,Boolean,CT)` | 75 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.SearchExactAsync(UInt64,String,Int32,Int32,ForumSearchType,Boolean,CT)` | 82 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetLastReplyersAsync(String,Int32,Int32,ThreadSortType,Boolean,CT)` | 88 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetLastReplyersAsync(UInt64,Int32,Int32,ThreadSortType,Boolean,CT)` | 94 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetMemberUsersAsync(String,Int32,CT)` | 99 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetMemberUsersAsync(UInt64,Int32,CT)` | 104 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetRankForumsAsync(String,Int32,ForumRankType,CT)` | 110 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetRankForumsAsync(UInt64,Int32,ForumRankType,CT)` | 116 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetRoomListByFidAsync(UInt64,CT)` | 121 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetRecomStatusAsync(String,CT)` | 126 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetRecomStatusAsync(UInt64,CT)` | 131 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetSquareForumsAsync(String,Int32,Int32,CT)` | 137 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetStatisticsAsync(String,CT)` | 142 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetStatisticsAsync(UInt64,CT)` | 147 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetForumLevelAsync(String,CT)` | 152 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |
| `IForumProtocol.GetForumLevelAsync(UInt64,CT)` | 157 | — | 通过未覆写此重载的接口实现调用，断言同步抛出 NotSupportedException |

</details>

<details>
<summary>业务编排 · MessageCursorStore（12 项）</summary>

`AioTieba4DotNet/Protocols/MessageCursorStore.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `MessageCursorStore.PrivateGroupId (get)` | 11 | — | 以类型 6 的群组初始化，核对私信群组标识 |
| `EnsureInitializedAsync · MoveNext` | 17, 20–22, 25, 27 | 20（0–1） | 并发初始化与首次加载失败后重试，核对加载次数和最终游标 |
| `MessageCursorStore.Initialize(IReadOnlyList<WsMsgGroupInfo>)` | 31, 33–34, 37–38 | 31（2–3），34（0–1） | 用不同类型的群组初始化，核对私信群组标识和各组消息游标 |
| `MessageCursorStore.GetKnownGroupIds()` | 42 | — | 同时提供正数和非正群组标识，核对仅返回正数 |
| `MessageCursorStore.GetLastMessageId(Int64)` | 47 | 47（0–1） | 对比已知与未知群组，核对上次消息标识和零回退值 |
| `MessageCursorStore.GetRecordId()` | 52–54, 56 | 52（0–1） | 用有效与缺失的私信群组核对记录号计算和协议异常 |
| `MessageCursorStore.Update(Int64,Int64)` | 61, 63, 65–66, 69–70 | 61（0–3），63（4–5） | 依次写入无效、新增及已有群组的消息，核对上次消息标识 |
| `MessageCursorStore.Update(WsMsgGroups)` | 74, 76–77, 79 | 74（2–3），76（0–1） | 提供空消息组与乱序消息组，重复更新后核对最大消息标识的保留 |
| `MessageCursorStore(Int64,Int64)` | 81 | — | 新增群组时核对首次记录与下一次更新后的上次消息标识 |
| `MessageCursorStore.LastMessageId (get)` | 83 | — | 连续两次更新同组，核对上次消息标识 |
| `MessageCursorStore.CurrentMessageId (get)` | 85 | — | 连续更新同组，核对当前标识在下次更新后成为上次标识 |
| `MessageCursorStore.Update(Int64)` | 89–91 | — | 连续更新同组的不同消息，核对上次标识随更新推进 |

</details>

<details>
<summary>业务编排 · MessagesProtocol（31 项）</summary>

`AioTieba4DotNet/Protocols/MessagesProtocol.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `MessagesProtocol(TiebaOperationDispatcher,IUserProtocol,SendChatroomMessageHandler)` | — | 34（1） | 分别提供和省略聊天室发送委托，核对选择的处理器，禁止实际连接 |
| `GetAtsAsync · MoveNext` | 39–40, 42–45, 47–48 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetAtsAsync>b__0` | 46 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetRepliesAsync · MoveNext` | 52–53, 55–58, 61–62 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetRepliesAsync>b__0` | 59 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetRepliesAsync>b__1` | 60 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `GetGroupMessagesAsync · MoveNext` | 66–67, 69–72, 74–75 | 71（0–1） | 用空群组与已知群组初始化，核对空结果和后续查询次数 |
| `GetGroupMessagesAsync · MoveNext` | 80–82, 84–86 | — | 传入指定群组及读取类型，核对游标准备与查询参数 |
| `SendMessageAsync · MoveNext` | 90–92, 94, 96–100, 102, 104–105, 107–108 | 104（0–1） | 用合成私信群组及发送回执核对记录号与消息标识 |
| `<SendMessageAsync>b__0` | 101 | — | 通过 WebSocket 替身核对用户、内容、记录号和取消令牌 |
| `SendMessageAsync · MoveNext` | 113–115, 117–120, 122–123 | 118（0–1） | 模拟用户解析成功及无效标识，核对消息发送次数与协议异常 |
| `SendChatroomMessageAsync · MoveNext` | 128–132, 134–139, 145, 151–152, 156–157 | — | 传入有效及空白正文，核对发送替身调用与参数异常 |
| `<SendChatroomMessageAsync>b__0 · MoveNext` | 140–144, 146–150, 153–155 | 144（0–3） | 对比有无客户端标识时的资料、等级和同步调用，核对发送参数 |
| `SetMessageReadAsync · MoveNext` | 161–164, 166–167, 169, 171–174, 176–180, 182–183 | 163（0–1），172（2–3） | 分别提供私信和其他消息，核对回执参数与拒绝路径 |
| `<SetMessageReadAsync>b__0` | 181 | — | 通过 WebSocket 替身核对用户、群组、消息标识及取消令牌 |
| `MessagesProtocol.DefaultSendChatroomMessageAsync(Account,UserInfo,ForumLevelInfo,Int64,UInt64,String,IReadOnlyList<ChatroomMention>,Int32,CT)` | 198–199 | — | 用缺失会话标识的合成账号调用默认处理器，核对联网前的配置异常 |
| `EnsureCursorStoreInitializedAsync · MoveNext` | 204, 212–213 | — | 连续读取两次，核对初始化加载次数和取得的群组 |
| `<EnsureCursorStoreInitializedAsync>b__15_0 · MoveNext` | 205–211 | — | 用 WebSocket 替身返回群组，核对初始化操作和返回结果 |
| `GetGroupMessagesCoreAsync · MoveNext` | 218–223, 225, 227–229 | — | 提供多组不同游标，核对查询参数顺序及返回后游标更新 |
| `<GetGroupMessagesCoreAsync>b__0` | 224 | — | 通过 WebSocket 替身核对群组与上次消息标识的逐项对应 |
| `ResolveChatroomMentionsAsync · MoveNext` | 234–235, 237–238, 240–242, 245–246 | 234（0–3），238（4–5） | 分别传入空列表与多位用户，核对空返回和提及位置 |
| `LoadMentionProfileAsync · MoveNext` | 250–252, 254–255 | 251（0–3） | 模拟资料齐全或缺头像昵称，核对资料查询次数与最终结果 |
| `MessagesProtocol.ValidateUserId(Int64)` | 259–261 | 259（0–1） | 传入零和正数用户标识，核对零值触发的越界异常与参数名 |
| `MessagesProtocol.ValidatePageNumber(Int32)` | 265–267 | 265（0–1） | 传入 0 和 1 作为页码，核对零值触发的越界异常与参数名 |
| `MessagesProtocol.ValidateGroupIds(IReadOnlyList<Int64>)` | 271–273, 275–277 | 272（0–1），275（2–3） | 传入 null、空列表和含非正标识的集合，核对异常类型与参数名 |
| `MessagesProtocol.ValidateAtUserIds(IReadOnlyList<Int64>)` | 281–285 | 281（0–1），282（2–3） | 对比省略列表与包含非正用户标识的列表，核对后者触发越界异常 |
| `MessagesProtocol.ValidateForumId(UInt64)` | 289–291 | 289（0–1） | 传入零和正数吧标识，核对零值触发的越界异常与参数名 |
| `MessagesProtocol.ValidateChatroomId(Int64)` | 295–297 | 295（0–1） | 分别传入 0 和 1，核对零值触发的越界异常及参数名 |
| `MessagesProtocol.ValidateGetType(Int32)` | 301–303 | 301（0–1） | 分别传入 0 和 1，核对零值触发的越界异常及参数名 |
| `MessagesProtocol.ValidateMessageId(Int64)` | 307–309 | 307（0–1） | 分别传入 0 和 1，核对零值触发的越界异常及参数名 |
| `MessagesProtocol.ValidateRequiredText(String,String,String)` | 313–315 | 313（0–1） | 传入空白和有效文本，核对空白文本的 ArgumentException 及参数名 |

</details>

<details>
<summary>业务编排 · ThreadProtocol（55 项）</summary>

`AioTieba4DotNet/Protocols/ThreadProtocol.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetThreadsAsync · MoveNext` | 31, 33–36, 41–42 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetThreadsAsync>b__0` | 37–38 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetThreadsAsync>b__1` | 39–40 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `GetThreadsAsync · MoveNext` | 47–50 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `GetPostsAsync · MoveNext` | 55, 57–60, 67–68 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetPostsAsync>b__0` | 61–63 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetPostsAsync>b__1` | 64–66 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `GetCommentsAsync · MoveNext` | 73, 75–78, 83–84 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetCommentsAsync>b__0` | 79–80 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetCommentsAsync>b__1` | 81–82 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `GetRecoversAsync · MoveNext` | 89–93, 95–96, 98–100 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `GetRecoversAsync · MoveNext` | 105–109, 111–114, 116–117 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetRecoversAsync>b__0` | 115 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetRecoverInfoAsync · MoveNext` | 122–124, 126–127, 129–131 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `GetRecoverInfoAsync · MoveNext` | 136–138, 140–143, 145–146 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetRecoverInfoAsync>b__0` | 144 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetTabMapAsync · MoveNext` | 150–151, 153–156, 159–160 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetTabMapAsync>b__0` | 157 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetTabMapAsync>b__1` | 158 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `GetTabMapAsync · MoveNext` | 164–165, 167–168, 170–172 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `AgreeAsync · MoveNext` | 177, 179–182, 185–186 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<AgreeAsync>b__0` | 183–184 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `AddPostAsync · MoveNext` | 191, 193–195, 197–201, 206–207 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<AddPostAsync>b__0` | 202–203 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<AddPostAsync>b__1` | 204–205 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `DelThreadAsync · MoveNext` | 211, 213–214, 216–220, 222–223 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<DelThreadAsync>b__0` | 221 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DelPostAsync · MoveNext` | 228, 230–231, 233–237, 239–240 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<DelPostAsync>b__0` | 238 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DelThreadsAsync · MoveNext` | 245–246, 248–249, 251–255, 257–258 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<DelThreadsAsync>b__0` | 256 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DelPostsAsync · MoveNext` | 263–264, 266–267, 269–273, 275–276 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<DelPostsAsync>b__0` | 274 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UngoodAsync · MoveNext` | 299, 301–302, 304–308, 310–311 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<UngoodAsync>b__0` | 309 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `TopAsync · MoveNext` | 315, 317–318, 320–324, 326–327 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<TopAsync>b__0` | 325 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UntopAsync · MoveNext` | 332, 334–335, 337–341, 343–344 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<UntopAsync>b__0` | 342 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `MoveAsync · MoveNext` | 349, 351–352, 354–355, 357–361, 363–364 | 351（0–1） | 指定非正目标标签及有效标签，核对越界异常和移动请求中的目标标识 |
| `<MoveAsync>b__0` | 362 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `RecommendAsync · MoveNext` | 368, 370–371, 373–377, 379–380 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<RecommendAsync>b__0` | 378 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `RecoverAsync · MoveNext` | 385–386, 388–389, 391–395, 397–398 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<RecoverAsync>b__0` | 396 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SetThreadPrivacyAsync · MoveNext` | 403, 405–406, 408–409, 411–412, 414–418, 420–421 | 405（0–1），408（2–3） | 分别将 tid 或 pid 设为零，核对越界异常参数名及未发送请求 |
| `<SetThreadPrivacyAsync>b__0` | 419 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `ThreadProtocol.ValidateBatchIds(String,IReadOnlyList<Int64>)` | 425–427, 429–431, 433–435 | 426（0–1），429（2–3），433（4–5） | 传入 null、空列表和含非正标识的集合，核对异常类型与参数名 |
| `ThreadProtocol.ValidateRecoverTarget(Int64,Int64)` | 439–440, 442–444 | 439（0–3），442（4–7） | 分别缺少、同时指定及仅指定一个目标，核对恢复请求或 ArgumentException |
| `ThreadProtocol.ValidateRecoverInfoTarget(Int64,Int64)` | 448–449, 451–453 | 448（0–1），451（2–3） | 分别传入零主题标识与负楼层标识，核对越界异常及对应参数名 |
| `ThreadProtocol.ValidateForumId(UInt64)` | 457–459 | 457（0–1） | 传入零和正数吧标识，核对零值触发的越界异常与参数名 |
| `ThreadProtocol.ValidateRequiredText(String,String)` | 463–465 | 463（0–1） | 传入空白和有效文本，核对空白文本的 ArgumentException 及参数名 |
| `ThreadProtocol.ValidatePageNumber(Int32,String)` | 469–471 | 469（0–1） | 传入 0 和 1 作为页码，核对零值触发的越界异常与参数名 |
| `ThreadProtocol.ValidatePageSize(Int32,String,Int32)` | 475–476, 478–481 | 475（0–1），478（2–3） | 分别输入零、上限和超过上限的数量，核对可接受范围和越界异常 |
| `ThreadProtocol.ValidateOptionalUserId(Nullable<Int64>)` | 485–487 | 485（0–3） | 对比省略、零值和正数用户标识，核对仅零值触发越界异常 |

</details>

<details>
<summary>业务编排 · UserProtocol（71 项）</summary>

`AioTieba4DotNet/Protocols/UserProtocol.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetTbsAsync · MoveNext` | 38, 40–43, 45–46 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetTbsAsync>b__3_0` | 44 | — | 用合成会话返回指定 Tbs，核对值与取消传递 |
| `GetUserInfoAppAsync · MoveNext` | 50, 52–55, 58–59 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetUserInfoAppAsync>b__0` | 56 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetUserInfoAppAsync>b__1` | 57 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `GetProfileAsync · MoveNext` | 63, 65–68, 71–72 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetProfileAsync>b__0` | 69 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetProfileAsync>b__1` | 70 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `GetProfileAsync · MoveNext` | 77, 79–82, 85–86 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetProfileAsync>b__0` | 83 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetProfileAsync>b__1` | 84 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `FollowAsync · MoveNext` | 90, 92–95, 97–98 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<FollowAsync>b__0` | 96 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UnfollowAsync · MoveNext` | 102, 104–107, 109–110 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<UnfollowAsync>b__0` | 108 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetFollowsAsync · MoveNext` | 114–116, 118–121, 123–124 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetFollowsAsync>b__0` | 122 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetFansAsync · MoveNext` | 128–130, 132–135, 137–138 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetFansAsync>b__0` | 136 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetPanelInfoAsync · MoveNext` | 143, 145–148, 150–151 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetPanelInfoAsync>b__0` | 149 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetUserInfoJsonAsync · MoveNext` | 156, 158–161, 163–164 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetUserInfoJsonAsync>b__0` | 162 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetSelfInfoAsync · MoveNext` | 168, 170–171, 173–174 | — | 模拟两次本人资料查询，核对先后顺序和合并后的用户信息 |
| `GetSelfInfoInitNicknameAsync · MoveNext` | 178, 180–183, 185–186 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetSelfInfoInitNicknameAsync>b__14_0` | 184 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetSelfInfoMoIndexAsync · MoveNext` | 190, 192–195, 197–198 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetSelfInfoMoIndexAsync>b__15_0` | 196 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `LoginAsync · MoveNext` | 202, 204–209, 214–215 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<LoginAsync>b__16_0 · MoveNext` | 210–212 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<LoginAsync>b__16_1` | 213 | — | 用合成登录结果核对会话中 Tbs 的更新 |
| `GetBlacklistAsync · MoveNext` | 219, 221–224, 226–227 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetBlacklistAsync>b__17_0` | 225 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetBlacklistOldAsync · MoveNext` | 232–234, 236–239, 242–243 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetBlacklistOldAsync>b__0` | 240 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetBlacklistOldAsync>b__1` | 241 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `SetBlacklistAsync · MoveNext` | 248–249, 251–254, 256–257 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<SetBlacklistAsync>b__0` | 255 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `AddBlacklistOldAsync · MoveNext` | 261–262, 264–267, 269–270 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<AddBlacklistOldAsync>b__0` | 268 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `RemoveBlacklistOldAsync · MoveNext` | 274–275, 277–280, 282–283 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<RemoveBlacklistOldAsync>b__0` | 281 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `RemoveFanAsync · MoveNext` | 287–288, 290–293, 295–296 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<RemoveFanAsync>b__0` | 294 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetUserInfoWebAsync · MoveNext` | 301–302, 304–307, 309–310 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetUserInfoWebAsync>b__0` | 308 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetRankUsersAsync · MoveNext` | 344–346, 348–351, 353–354 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetRankUsersAsync>b__0` | 352 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetHomepageAsync · MoveNext` | 358–360, 362–365, 368–369 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetHomepageAsync>b__0` | 366 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetHomepageAsync>b__1` | 367 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `SetNicknameAsync · MoveNext` | 373–374, 376–379, 381–382 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<SetNicknameAsync>b__0` | 380 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SetProfileAsync · MoveNext` | 387–389, 391–394, 396–397 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<SetProfileAsync>b__0` | 395 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetUserByTiebaUidAsync · MoveNext` | 402–403, 405–408, 411–412 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetUserByTiebaUidAsync>b__0` | 409 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetUserByTiebaUidAsync>b__1` | 410 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `GetPostsAsync · MoveNext` | 417, 419–422, 425–426 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetPostsAsync>b__0` | 423–424 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetThreadsAsync · MoveNext` | 431, 433–436, 441–442 | — | 预取消时断言未发送请求，用有效参数和本地替身核对调用结果 |
| `<GetThreadsAsync>b__0` | 437–438 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<GetThreadsAsync>b__1` | 439–440 | — | 触发 WebSocket 委托，核对调用参数和取消令牌 |
| `UserProtocol.ValidateUserId(Int64)` | 446–448 | 446（0–1） | 传入零和正数用户标识，核对零值触发的越界异常与参数名 |
| `UserProtocol.ValidatePageNumber(Int32)` | 452–454 | 452（0–1） | 传入 0 和 1 作为页码，核对零值触发的越界异常与参数名 |
| `UserProtocol.ValidatePageSize(Int32)` | 458–460 | 458（0–1） | 传入 0 和 1 作为每页数量，核对零值触发的越界异常与参数名 |
| `UserProtocol.ValidateForumId(UInt64)` | 465 | 464（0） | 传入零和正数吧标识，核对零值触发的越界异常与参数名 |
| `UserProtocol.ValidateTiebaUid(Int64)` | 470–472 | 470（0–1） | 分别传入 0 和 1，核对零值触发的越界异常及参数名 |
| `UserProtocol.ValidateGender(Gender)` | 476–479 | 476（0–3） | 比较 Male、Female 和不支持的值，核对越界异常与参数名 |
| `UserProtocol.ValidateRequiredText(String,String,String)` | 484 | 483（0） | 传入空白和有效文本，核对空白文本的 ArgumentException 及参数名 |
| `UserProtocol.MergeSelfInfo(UserInfo,UserInfo)` | 489–504 | 489（0–1） | 为两份资料设置不同用户名，核对空用户名回退与用户标识来源 |

</details>

<details>
<summary>传输 · Chatrooms（27 项）</summary>

`AioTieba4DotNet/Transport/Chatrooms/BlcpChatroomSender.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlcpChatroomSender 静态初始化` | 32, 34–35 | — | 在隔离进程初始化发送器，核对 UTF-8 编码和令牌端点配置 |
| `SendMessageAsync · MoveNext` | 44–46, 48–50, 52–57, 59–65 | 48（0–1），52（2–3） | 传入空参数或缺失 SampleId 的合成账号，核对联网前的异常 |
| `GenerateLcmTokenAsync · MoveNext` | 69–73, 75–91, 93–99 | 98（0–3） | 先为内部创建的 HTTP 客户端提供可替换的本地发送边界，再核对 POST 请求与合成响应中的令牌 |
| `PerformHandshakeAsync · MoveNext` | 104–125, 127–134 | 131（0–3） | 通过本地回环 SslStream 回送握手帧，核对服务号、方法号和响应处理 |
| `PerformLoginAsync · MoveNext` | 139–157, 159, 161–189, 191–192, 194–198 | 139（0–1），195（2–7） | 通过本地回环 SslStream 回放两次合成登录响应，核对请求次序与登录结果 |
| `SendChatroomPayloadAsync · MoveNext` | 207–211 | 210（0–1） | 通过本地回环 SslStream 返回合成 RPC 回执，核对聊天室请求字段和发送结果 |
| `BlcpChatroomSender.BuildChatroomRequestData(Account,UserInfo,ForumLevelInfo,BlcpChatroomSender/LoginPayload,Int64,UInt64,String,IReadOnlyList<ChatroomMention>,Int32)` | 217–219, 221–238, 240–242, 244–257, 259–260, 262, 264–287 | 218（0–1），240（2–3），244（4–5），259（6–9），264（10–13） | 对比有无昵称和提及列表的输入，核对名称回退和请求体字段 |
| `SendJsonRpcAsync · MoveNext` | 297–301, 303–307, 309–313, 315–316 | 299（0–1），300（2–3），301（4–5），305（6–13），307（14–15），311（16–21） | 通过本地回环 SslStream 回送正常与带错误码的响应帧，核对关联标识与协议异常 |
| `WriteFrameAsync · MoveNext` | 321–332 | — | 通过本地回环 SslStream 写入两段已知数据，核对帧前缀、长度和正文顺序 |
| `ReadFrameAsync · MoveNext` | 337–340, 342–347, 349–353, 355–356, 358–359 | 339（0–7），346（8–11），355（12–13） | 从本地回环 SslStream 读取完整、错误前缀及无效长度的帧，核对拆包和协议异常 |
| `ReadExactAsync · MoveNext` | 363–364, 366–369, 371 | 364（2–3），367（0–1） | 分段返回数据并模拟提前结束，核对缓冲区内容与 EndOfStreamException |
| `BlcpChatroomSender.BuildRpcBody(Int64,Int64,Int64,Int32)` | 375–382, 384–387, 389 | — | 传入固定服务号、方法号与关联标识，解析并核对 RPC 元数据 |
| `BlcpChatroomSender.BuildAtData(IReadOnlyList<ChatroomMention>)` | 394–403, 405 | 395（0–1） | 给定多位合成用户，核对提及数组的名称和位置 |
| `BlcpChatroomSender.BuildMainData(Int32,Boolean,Int32,UInt64,String,String)` | 410–425, 427–440, 442, 444–445, 448–476, 478 | 411（0–1），442（2–3） | 对比普通与会员输入，核对正文与图标条目 |
| `BlcpChatroomSender.GetBdukFromUserId(String)` | 483–491 | — | 给定合成用户标识，核对编码结果与已知兼容样例 |
| `BlcpChatroomSender.GetMsgKey(String)` | 495–498 | — | 给定固定前缀，核对消息键的前缀与数字后缀格式 |
| `BlcpChatroomSender.CreateCorrelationId()` | 503 | — | 用调用前后的时间界定关联标识范围，核对毫秒值放大倍数 |
| `BlcpChatroomSender.ComputeMd5Hex(String)` | 511–512 | — | 对已知文本核对小写十六进制摘要 |
| `BlcpChatroomSender.DecompressGzip(Byte[])` | 517–522 | — | 用已知 gzip 内容核对解压后的字节 |
| `BlcpChatroomSender.TriggerId (get)` | 524 | — | 用合成登录回执核对 TriggerId 的传递 |
| `ChatroomMention.UserId (get)` | 527 | — | 生成提及列表，核对合成用户标识在提及数据中的对应关系 |
| `EnuidCodec 静态初始化` | 531, 533–534 | — | 用长度覆盖三种余数的合成设备标识，核对编码结果与兼容样例 |
| `EnuidCodec.Encode(String)` | 538–543 | — | 用长度覆盖三种余数的合成设备标识，核对编码结果与兼容样例 |
| `EnuidCodec.EncodeInPlace(Byte[],Int32,Int32)` | 548, 550–554, 556–557, 559–560, 563–564, 566–568, 571–573 | 548（0–1），557（2–3），563（4–5），564（6–7） | 用长度覆盖三种余数的合成设备标识，核对编码结果与兼容样例 |
| `EnuidCodec.BuildTable(Int32,Boolean)` | 578–585, 587, 589–590, 592–593, 596 | 587（0–1），589（2–3），592（4–5） | 用长度覆盖三种余数的合成设备标识，核对编码结果与兼容样例 |
| `EnuidCodec.XorWords(Int32[],Byte[],Int32)` | 601–603, 605–608, 611, 613–616, 618 | 603（0–1），611（2–3），615（4–5） | 用长度覆盖三种余数的合成设备标识，核对编码结果与兼容样例 |
| `EnuidCodec.EncodeTriplet(Byte[],ReadOnlySpan<Byte>,Byte[],Int32)` | 622–629 | — | 用长度覆盖三种余数的合成设备标识，核对编码结果与兼容样例 |

</details>

<details>
<summary>传输 · Http（20 项）</summary>

`AioTieba4DotNet/Transport/Http/HttpCore.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `HttpCore.Dispose()` | — | 32（0） | 重复释放同一实例，核对已释放状态及底层资源释放次数 |
| `HttpCore.Sign(List<KeyValuePair<String,String>>)` | 99 | — | 对固定键值对核对签名结果与已知样例 |

`AioTieba4DotNet/Transport/Http/TiebaHttpErrorNormalizer.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaHttpErrorNormalizer.Normalize(Exception,TiebaHttpRequestKind,Uri,Boolean,CT)` | — | 11（4） | 传入已有 TiebaException，核对返回同一异常实例 |

`AioTieba4DotNet/Transport/Http/TiebaHttpExecutionPolicy.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaHttpExecutionPolicy.Default (get)` | 7 | — | 令默认策略处理本地瞬时故障，核对未启用读取重试且只发送一次 |
| `SendAsync · MoveNext` | 59–61, 67, 71, 73–75, 78–79, 81, 85, 87–89, 92–93, 101–103, 111–112 | 39（1），43（16），57（4），71（6–7），85（8–9），97（13），99（14） | 以本地处理器模拟可重试故障和超时，核对总尝试次数与最终异常 |
| `TiebaHttpExecutionPolicy.ShouldRetry(Exception,Int32,Int32,Boolean,CT)` | 119–120 | 118（0, 3），119（4–7） | 组合末次尝试、取消和超时，核对是否继续重试 |

`AioTieba4DotNet/Transport/Http/TiebaHttpParityHandler.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaHttpParityHandler.SendAsync(HttpRequestMessage,CT)` | 23–24 | — | 经处理器发送合成请求，核对下游看到的规范化请求 |
| `TiebaHttpParityHandler.Normalize(HttpRequestMessage)` | 29, 31–33, 35–36, 41–42, 44–46, 49–52, 54, 57 | 32（0–1），35（2–3），36（4–8） | 组合显式类型与不同主机，核对请求头和空参数检查 |
| `TiebaHttpParityHandler.InferRequestKind(HttpRequestMessage)` | 61–63, 65, 67–69, 72, 74–76, 79 | 62（0–1），65（2–3），67（4–5），72（6–7），74（8–9） | 对比不同主机和无 URI 请求，核对推断类型 |
| `TiebaHttpParityHandler.NormalizeCustomRequest(HttpRequestMessage,Account)` | 84–86, 88, 90–91, 94–95, 97–100 | 85（0–1），88（2–3），94（4–5） | 传入不同 URI 的自定义请求，核对修改和保留的头字段 |
| `TiebaHttpParityHandler.ApplyAppHeaders(HttpRequestMessage)` | 104–105, 107–108, 110–112 | — | 用应用请求核对 Host、User-Agent 和压缩头 |
| `TiebaHttpParityHandler.ApplyWebHeaders(HttpRequestMessage)` | 116, 118–120, 122, 124–126 | — | 用网页请求核对 User-Agent 和压缩头 |
| `TiebaHttpParityHandler.ApplyWebCookies(HttpRequestMessage,Account)` | 130–131, 133–134, 136–137, 139–140, 142–144, 146–147, 149–151 | 130（0–3），133（4–5），136（6–9），139（10–11），143（12–13），146（14–15），149（16–17） | 对比不同主机及有无合成账号，核对 Cookie 的添加范围 |
| `TiebaHttpParityHandler.NormalizeImageReferer(HttpRequestMessage)` | 155–157, 159–161, 163–164, 166–167, 169–171, 173 | 156（0–3），159（4–5），160（6–9），163（10–11），166（12–15） | 对比图片域名与其他主机，核对 Referer 的处理 |
| `TiebaHttpParityHandler.ApplyUserAgent(HttpRequestMessage)` | 177–179 | — | 预置旧 User-Agent，核对新值及旧值移除 |
| `TiebaHttpParityHandler.IsImageHost(String)` | 183–184 | 183（0–1） | 比较匹配和非匹配的图片域名，核对大小写处理 |
| `TiebaHttpParityHandler.IsWebHost(String)` | 189–190 | 189（0–1） | 比较网页、图片与无关主机，核对分类结果 |

`AioTieba4DotNet/Transport/Http/TiebaHttpRequestFactory.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `CreateMessageAsync · MoveNext` | 18 | 12（0） | 按描述符的请求类型构造消息，核对方法、地址、内容和未支持类型异常 |

`AioTieba4DotNet/Transport/Http/TiebaHttpRequestMetadata.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaHttpRequestMetadata.TryGetRequestKind(HttpRequestMessage)` | 21, 23–25 | 23（0–1） | 对比有无请求类型元数据，核对查找标志和输出值 |
| `TiebaHttpRequestMetadata.TryGetAccount(HttpRequestMessage)` | 30, 32–34 | 32（0–1） | 对比有无合成账号元数据，核对查找标志和返回对象 |

</details>

<details>
<summary>传输 · WebSockets（65 项）</summary>

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketConnection.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ClientWebSocketConnectionFactory.CreateConnection()` | 27 | — | 创建两条连接，核对实例独立和初始状态 |
| `ClientWebSocketConnection(TiebaWebSocketOptions)` | 31, 33–34 | — | 通过工厂构造连接，核对初始状态及释放后的状态 |
| `ClientWebSocketConnection.State (get)` | 36 | — | 对比本地回环连接前后的套接字状态 |
| `ConnectAsync · MoveNext` | 40–44, 46–47 | — | 使用本地回环端点核对子协议协商及连接状态 |
| `SendAsync · MoveNext` | 51, 54–55, 58, 60 | — | 向回环端点并发发送不同消息，核对二进制帧完整性 |
| `ReceiveAsync · MoveNext` | 64, 68–70, 72–73, 76–77, 79–80 | 70（0–1），77（2–3） | 回环端点发送分片和关闭帧，核对组装结果与关闭处理 |
| `CloseAsync · MoveNext` | 85–87 | 85（0–3） | 分别关闭未连接和已连接的回环套接字，核对关闭状态 |
| `ClientWebSocketConnection.Dispose()` | 91–93 | — | 释放本地连接后核对发送操作的失败 |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketConnectionContext.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaWebSocketConnectionContext(ITiebaWebSocketConnection,CTSource)` | 5–7 | — | 用替身连接和独立生命周期源构造上下文，核对对象归属 |
| `TiebaWebSocketConnectionContext.Connection (get)` | 12 | — | 核对上下文返回传入的连接实例 |
| `TiebaWebSocketConnectionContext.LifetimeSource (get)` | 14 | — | 核对上下文返回传入的生命周期源 |
| `TiebaWebSocketConnectionContext.CancellationToken (get)` | 16 | — | 取消生命周期源，核对上下文令牌也已取消 |
| `TiebaWebSocketConnectionContext.Router (get)` | 18 | — | 构造两个上下文，核对路由器互相独立 |
| `TiebaWebSocketConnectionContext.ListenTask (get)` | 20 | — | 赋予可控监听任务，核对上下文保存的任务 |
| `TiebaWebSocketConnectionContext.HeartbeatTask (get)` | 22 | — | 赋予可控心跳任务，核对上下文保存的任务 |
| `TiebaWebSocketConnectionContext.IsOpen (get)` | 24 | — | 切换替身连接的 Open 与关闭状态，核对布尔结果 |
| `TiebaWebSocketConnectionContext.Dispose()` | 28–30 | — | 释放上下文，核对连接和生命周期源均被释放 |
| `TiebaWebSocketConnectionContext.TryBeginShutdown()` | 34 | — | 并发启动关闭流程，核对仅一个调用返回真 |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketDelayStrategy.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SystemTiebaWebSocketDelayStrategy.DelayAsync(TimeSpan,CT)` | 14 | — | 提供预取消令牌，核对延迟任务进入已取消状态 |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketEngine.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaWebSocketEngine.Dispose()` | 38, 40–41, 43–47 | 29（0），36（2），40（4–5） | 重复释放引擎并尝试连接，核对已释放异常 |
| `ConnectAsync · MoveNext` | 53–54, 56, 59–60, 62–64, 66–68, 71, 73 | 53（0–1），54（2–3），60（4–5），62（6–7） | 并发连接和复用已打开连接，核对工厂调用次数 |
| `SendAsync · MoveNext` | 77–79, 83–85, 87, 89, 91–93, 95, 97–99, 101, 103–105, 107, 109–111, 113 | 78（0–5），107（6–10） | 提供有无载荷的请求，核对发出帧中的命令和请求标识 |
| `SendAsync · MoveNext` | 118–120 | — | 使用本地连接回送带匹配标识的响应，核对返回值 |
| `ListenAsync · MoveNext` | 125–128 | 126（0–1） | 连续推送两条消息，核对异步枚举顺序和取消 |
| `CloseAsync · MoveNext` | 132–133, 135–136 | 133（0–1） | 对比无连接与有连接的关闭请求，核对关闭次数 |
| `EnsureConnectedAsync · MoveNext` | 140–142, 144–146 | 140（0–1），142（2–3） | 对比冷启动和已打开连接，核对建连次数和连接复用 |
| `OpenConnectionAsync · MoveNext` | 150–152, 156, 159, 161–162, 166, 168, 170–173, 175–176, 178, 180–181, 183, 185–186, 188, 190–191, 193, 195–196, 198, 200–201, 203, 205–206, 208, 210–211, 213 | 159（0–1），208（2–11） | 模拟连接成功与失败，核对后台任务启动或资源释放 |
| `<OpenConnectionAsync>b__0` | 157 | — | 本地连接提供推送帧，核对监听任务交付消息 |
| `<OpenConnectionAsync>b__1` | 165 | — | 推进可控延迟，核对后台心跳发送 |
| `SendTrackedAsync · MoveNext` | 218, 220–223, 228–229, 231, 233–234, 236, 238–240, 242, 244–246, 248, 250–252, 254, 256–258, 260 | 254（0–4） | 回送匹配和不匹配的请求标识，核对等待任务完成状态 |
| `<SendTrackedAsync>b__0` | 224 | — | 发送后取消未完成请求，核对任务取消且不再接收迟到回复 |
| `ListenLoopAsync · MoveNext` | 266, 268–269, 271–275, 278–284, 286–287, 289–290, 292, 294, 296–300, 302–306, 308–312, 314–318, 320–324, 326–330, 332–336, 338–340, 342 | 266（4–5），269（0–1），286（2–3），336（6–14） | 回放请求响应和推送帧，核对分派与异常关闭 |
| `HeartbeatLoopAsync · MoveNext` | 348, 350–352, 354–355, 357, 359, 361–365, 367–371, 373–377, 379–381, 383 | 348（0–1），377（2–6） | 控制延迟与发送失败，核对心跳次数和连接关闭 |
| `ShutdownConnectionAsync · MoveNext` | 389, 391–392, 394, 398–402, 404, 406, 408–410, 412–414, 416–418, 420–421, 423–428, 430, 432, 436–437, 440, 442–443 | 389（0–1），398（2–3），399（4–5），430（6–7），442（8–9） | 重复请求关闭，核对后台任务结束和资源只释放一次 |
| `TiebaWebSocketEngine.ObserveBackgroundTaskAsync(Task,CT,Boolean)` | 448, 452–453, 455, 457, 459, 461, 463, 465, 467, 469, 471, 473, 475, 477, 479, 481, 483, 485, 487, 489, 491, 493, 495, 497, 499 | 448（0–3） | 传入已完成、取消及失败任务，核对返回的故障 |
| `HandleConnectionFailureAsync · MoveNext` | 508–512 | — | 模拟连接故障，核对关闭与连接丢失异常 |
| `HandleUnavailableConnectionAsync · MoveNext` | 519–521 | — | 模拟不可用连接，核对关闭与不可用异常 |
| `TiebaWebSocketEngine.CombineFailures(Exception,Exception)` | 525–530 | 525（0–1），528（2–3） | 提供单个和两个故障，核对原始异常及聚合内容 |
| `TiebaWebSocketEngine.CreateConnectionLostException(String,Exception)` | 536–537 | 536（0–1） | 对比已有连接丢失异常和普通异常，核对复用与包装 |
| `TiebaWebSocketEngine.TryGetOpenConnection(TiebaWebSocketConnectionContext&)` | 542, 544–545, 547 | 545（0–1） | 切换连接状态，核对是否复用已打开的连接 |
| `TiebaWebSocketEngine.SetCurrentConnection(TiebaWebSocketConnectionContext)` | 560, 562–564 | — | 建立连接后再次发送，核对当前连接被复用 |
| `TiebaWebSocketEngine.ClearCurrentConnection(TiebaWebSocketConnectionContext)` | 568, 570–572 | 570（0–1） | 替换连接后清理旧连接，核对新连接仍被保留 |
| `TiebaWebSocketEngine.ThrowIfDisposed()` | 576–577 | — | 释放后再次连接，断言 ObjectDisposedException |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketExceptions.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaWebSocketConnectionLostException(String,Exception)` | 7 | — | 用指定消息与内部异常构造故障，核对消息和内部异常引用 |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketFrameCodec.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaWebSocketFrameCodec.Pack(Byte[],Int32,Int32,Account,Boolean)` | 16–18, 20–21, 24–29 | 18（0–3） | 用合成账号和固定载荷核对加密选项对应的帧标志、命令与编号 |
| `TiebaWebSocketFrameCodec.Parse(Byte[],Account)` | 38–39, 41–43, 45–47, 49, 51–55, 58 | 38（0–1），46（2–5），49（6–7） | 对比完整帧和不足九字节的帧，核对解析结果与协议异常 |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketHandshakeBuilder.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaWebSocketHandshakeBuilder.Pack(Account)` | 21–29, 31–33, 35–36, 38–49, 51–55, 57–58 | — | 给定合成设备标识，解析握手数据并核对设备字段 |
| `TiebaWebSocketHandshakeBuilder.EncryptTiebaHandshakeSecret(RSA,Byte[])` | 65 | — | 用合成设备数据执行握手打包，核对握手密文字段的存在与长度 |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketMessageRouter.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaWebSocketMessageRouter()` | 9–10 | — | 构造两个路由器，核对待处理请求和推送队列相互独立 |
| `TiebaWebSocketMessageRouter.RegisterPending(Int32)` | 14–16, 18 | 15（0–1） | 重复注册同一编号，核对 InvalidOperationException 且原任务仍可被完成 |
| `TiebaWebSocketMessageRouter.CancelPending(Int32,CT)` | 23–24 | 23（0–1） | 取消已注册及未知请求，核对匹配任务的取消状态 |
| `TiebaWebSocketMessageRouter.TryRemovePending(Int32,TaskCompletionSource<WSRes>&)` | 28 | — | 连续两次移除同一请求，核对返回标志与首次输出 |
| `TiebaWebSocketMessageRouter.TryCompletePending(WSRes)` | 33–34, 36–37 | 33（0–1），34（2–3） | 提供零、未知和已注册编号，核对完成标志与任务结果 |
| `TiebaWebSocketMessageRouter.PublishAsync(WSRes,CT)` | 42 | — | 发布合成推送，核对监听端接收的消息 |
| `TiebaWebSocketMessageRouter.FailPending(Exception)` | 47–50 | 47（2–3），48（0–1） | 注册多个请求后注入故障，核对各等待任务的异常 |
| `TiebaWebSocketMessageRouter.Complete(Exception)` | 54–55 | — | 分别正常和带异常结束推送，核对枚举终止方式 |
| `ListenAsync · MoveNext` | 60, 62, 64, 68–69 | 60（2–3），62（0–1） | 依次发布多条推送并结束，核对枚举顺序 |

`AioTieba4DotNet/Transport/WebSockets/WebsocketCore.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WebsocketCore.EnsureRuntimeAccount()` | 57–58, 60, 62–63, 65 | 57（0–1），62（2–3） | 对比预置账号和空账号，核对重复调用复用的实例 |
| `WebsocketCore.ConnectAsync(CT)` | 72–73 | — | 通过本地连接工厂核对连接操作前的运行时账号初始化 |
| `WebsocketCore.SendAsync(WSReq,CT)` | 81–82 | — | 用合成请求与本地连接核对发出帧的命令及请求标识 |
| `WebsocketCore.SendAsync(Int32,Byte[],Boolean,CT)` | 91–92 | — | 使用指定命令和载荷，核对本地回送的响应 |
| `WebsocketCore.ListenAsync(CT)` | 100–101 | — | 本地发布合成推送，核对监听结果和取消 |
| `WebsocketCore.CloseAsync(CT)` | 109 | — | 关闭本地连接，核对底层关闭次数 |
| `WebsocketCore.PackWsBytes(Byte[],Int32,Int32,Boolean)` | 117 | — | 给定命令、编号和载荷，核对生成帧的对应字段 |
| `WebsocketCore.ParseWsBytes(Byte[])` | 125–126 | — | 输入预构造帧，核对返回的载荷、命令和请求标识 |

</details>

<details>
<summary>传输 · 调度与回退（8 项）</summary>

`AioTieba4DotNet/Transport/TiebaOperationCapabilities.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaOperationCapabilities.WebSocketOnly(Boolean)` | 23 | — | 分别启用和关闭认证要求，核对 WebSocketOnly 类型及认证标志 |

`AioTieba4DotNet/Transport/TiebaOperationDispatcher.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaOperationDispatcher.RequireAuthenticatedAccount(String)` | 11 | — | 用有无合成认证账号的会话，核对返回对象与认证异常 |
| `ExecuteAsync · MoveNext` | 36–37 | 29（0, 3） | 分别构造各传输类型的描述符，核对选中路径与返回值 |
| `ExecuteHttpAsync · MoveNext` | — | 54（0） | 省略 HTTP 委托，核对不支持该操作的异常 |
| `ExecuteWebSocketPreferredAsync · MoveNext` | 65, 68, 73, 78–79 | 63（1–2），67（4），77（6） | 切换传输模式及 WebSocket 可用性，核对 HTTP 回退次数 |
| `ExecuteWebSocketOnlyAsync · MoveNext` | 88–89, 91–93 | 88（0–1） | 对比提供与缺失 WebSocket 委托的情形，核对结果且无 HTTP 回退 |
| `TiebaOperationDispatcher.ShouldFallbackToHttp(Exception,CT)` | 107 | 106（1–2），109（4） | 对比取消、不可用与其他异常，核对是否允许回退 |
| `TiebaOperationDispatcher.CreateUnsupportedPathException(TiebaOperationDescriptor<TResult>,String,Exception)` | 117–118 | — | 指定操作名与内部故障，核对不支持路径异常的消息和原因 |

</details>

<details>
<summary>公开模块 · AdminModule（14 项）</summary>

`AioTieba4DotNet/Modules/AdminModule.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AdminModule.AddBawuAsync(String,String,BawuType,CT)` | 22 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `AdminModule.DelBawuAsync(String,String,BawuType,CT)` | 29 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `AdminModule.AddBawuBlacklistAsync(String,Int64,CT)` | 35 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `AdminModule.DelBawuBlacklistAsync(String,Int64,CT)` | 41 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `AdminModule.GetBawuBlacklistAsync(String,Int32,CT)` | 48 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `AdminModule.GetBawuInfoAsync(String,CT)` | 54 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `AdminModule.GetBawuPermAsync(String,String,CT)` | 61 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `AdminModule.SetBawuPermAsync(String,String,BawuPermType,CT)` | 68 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `AdminModule.GetBawuPostLogsAsync(String,BawuPostLogQueryOptions,CT)` | 75 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `AdminModule.GetBawuUserLogsAsync(String,BawuUserLogQueryOptions,CT)` | 82 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `AdminModule.GetUnblockAppealsAsync(String,Int32,Int32,CT)` | 89 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `AdminModule.HandleUnblockAppealsAsync(String,IReadOnlyList<Int64>,Boolean,CT)` | 96 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `AdminModule.GetBlocksAsync(String,String,Int32,CT)` | 103 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `AdminModule.UnblockAsync(String,Int64,CT)` | 116 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |

</details>

<details>
<summary>公开模块 · ClientModule（3 项）</summary>

`AioTieba4DotNet/Modules/ClientModule.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ClientModule.InitWebSocketAsync(CT)` | 20 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ClientModule.InitZIdAsync(CT)` | 26 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ClientModule.SyncAsync(CT)` | 32 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |

</details>

<details>
<summary>公开模块 · ForumModule（35 项）</summary>

`AioTieba4DotNet/Modules/ForumModule.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumModule.FollowAsync(UInt64,CT)` | 46 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.FollowAsync(String,CT)` | 52 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.UnfollowAsync(UInt64,CT)` | 58 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.UnfollowAsync(String,CT)` | 64 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.SignAsync(String,CT)` | 70 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.SignForumsAsync(CT)` | 76 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.SignGrowthAsync(CT)` | 82 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetFollowForumsAsync(Int64,Int32,Int32,CT)` | 95 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetSelfFollowForumsAsync(Int32,Int32,CT)` | 102 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetSelfFollowForumsV1Async(Int32,Int32,CT)` | 109 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetImageBytesAsync(String,CT)` | 127 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetImageAsync(String,CT)` | 133 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetImageByHashAsync(String,ForumImageSize,CT)` | 140 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetPortraitAsync(String,ForumImageSize,CT)` | 147 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.SearchExactAsync(String,String,Int32,Int32,ForumSearchType,Boolean,CT)` | 155 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.SearchExactAsync(UInt64,String,Int32,Int32,ForumSearchType,Boolean,CT)` | 163 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetLastReplyersAsync(String,Int32,Int32,ThreadSortType,Boolean,CT)` | 171 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetLastReplyersAsync(UInt64,Int32,Int32,ThreadSortType,Boolean,CT)` | 179 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetMemberUsersAsync(String,Int32,CT)` | 186 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetMemberUsersAsync(UInt64,Int32,CT)` | 193 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetRankForumsAsync(String,Int32,ForumRankType,CT)` | 200 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetRankForumsAsync(UInt64,Int32,ForumRankType,CT)` | 207 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetRecomStatusAsync(String,CT)` | 213 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetRecomStatusAsync(UInt64,CT)` | 219 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetSquareForumsAsync(String,Int32,Int32,CT)` | 226 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetStatisticsAsync(String,CT)` | 232 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetStatisticsAsync(UInt64,CT)` | 238 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetForumLevelAsync(String,CT)` | 244 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetForumLevelAsync(UInt64,CT)` | 250 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetRoomListByFidAsync(UInt64,CT)` | 256 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.DislikeAsync(UInt64,CT)` | 262 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.DislikeAsync(String,CT)` | 268 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.UndislikeAsync(UInt64,CT)` | 274 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.UndislikeAsync(String,CT)` | 280 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ForumModule.GetDislikeForumsAsync(Int32,Int32,CT)` | 287 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |

</details>

<details>
<summary>公开模块 · MessagesModule（8 项）</summary>

`AioTieba4DotNet/Modules/MessagesModule.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `MessagesModule.GetAtsAsync(Int32,CT)` | 22 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `MessagesModule.GetRepliesAsync(Int32,CT)` | 28 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `MessagesModule.GetGroupMessagesAsync(Int32,CT)` | 34 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `MessagesModule.GetGroupMessagesAsync(IReadOnlyList<Int64>,Int32,CT)` | 41 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `MessagesModule.SendMessageAsync(Int64,String,CT)` | 47 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `MessagesModule.SendMessageAsync(String,String,CT)` | 54 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `MessagesModule.SendChatroomMessageAsync(Int64,UInt64,String,IReadOnlyList<Int64>,Int32,CT)` | 61 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `MessagesModule.SetMessageReadAsync(WsMessage,CT)` | 67 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |

</details>

<details>
<summary>公开模块 · ThreadModule（26 项）</summary>

`AioTieba4DotNet/Modules/ThreadModule.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ThreadModule.GetThreadsAsync(String,Int32,Int32,ThreadSortType,Boolean,CT)` | 24 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.GetThreadsAsync(UInt64,Int32,Int32,ThreadSortType,Boolean,CT)` | 32 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.GetPostsAsync(Int64,Int32,Int32,PostSortType,Boolean,Boolean,Int32,Boolean,CT)` | 40–41 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.GetCommentsAsync(Int64,Int64,Int32,Boolean,CT)` | 48 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.GetRecoversAsync(String,Int32,Int32,Nullable<Int64>,CT)` | 55 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.GetRecoversAsync(UInt64,Int32,Int32,Nullable<Int64>,CT)` | 62 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.GetRecoverInfoAsync(String,Int64,Int64,CT)` | 69 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.GetRecoverInfoAsync(UInt64,Int64,Int64,CT)` | 76 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.GetTabMapAsync(String,CT)` | 82 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.GetTabMapAsync(UInt64,CT)` | 88 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.AgreeAsync(Int64,Int64,Boolean,Boolean,Boolean,CT)` | 95 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.DisagreeAsync(Int64,Int64,Boolean,Boolean,CT)` | 102 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.UnagreeAsync(Int64,Int64,Boolean,CT)` | 109 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.UndisagreeAsync(Int64,Int64,Boolean,CT)` | 116 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.AddPostAsync(String,Int64,String,String,CT)` | 123 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.DelThreadAsync(String,Int64,CT)` | 129 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.DelPostAsync(String,Int64,Int64,CT)` | 135 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.DelThreadsAsync(String,IReadOnlyList<Int64>,Boolean,CT)` | 142 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.DelPostsAsync(String,Int64,IReadOnlyList<Int64>,Boolean,CT)` | 149 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.UngoodAsync(String,Int64,CT)` | 162 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.TopAsync(String,Int64,Boolean,CT)` | 169 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.UntopAsync(String,Int64,Boolean,CT)` | 176 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.MoveAsync(String,Int64,Int32,Int32,CT)` | 183 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.RecommendAsync(String,Int64,CT)` | 189 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.RecoverAsync(String,Int64,Int64,Boolean,CT)` | 196 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `ThreadModule.SetThreadPrivacyAsync(String,Int64,Int64,Boolean,CT)` | 203 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |

</details>

<details>
<summary>公开模块 · UserModule（29 项）</summary>

`AioTieba4DotNet/Modules/UserModule.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserModule.GetTbsAsync(CT)` | 23 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetUserInfoAppAsync(Int32,CT)` | 29 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetProfileAsync(Int32,CT)` | 35 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetProfileAsync(String,CT)` | 41 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.FollowAsync(String,CT)` | 47 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.UnfollowAsync(String,CT)` | 53 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetFollowsAsync(Int64,Int32,CT)` | 59 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetFansAsync(Int64,Int32,CT)` | 65 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetPanelInfoAsync(String,CT)` | 71 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetUserInfoJsonAsync(String,CT)` | 77 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetSelfInfoAsync(CT)` | 83 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetSelfInfoInitNicknameAsync(CT)` | 89 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetSelfInfoMoIndexAsync(CT)` | 95 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.LoginAsync(CT)` | 101 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetBlacklistAsync(CT)` | 107 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetBlacklistOldAsync(Int32,Int32,CT)` | 114 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.SetBlacklistAsync(Int64,BlacklistType,CT)` | 121 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.AddBlacklistOldAsync(Int64,CT)` | 127 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.RemoveBlacklistOldAsync(Int64,CT)` | 133 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.RemoveFanAsync(Int64,CT)` | 139 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetUserInfoWebAsync(Int32,CT)` | 145 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetUserForumInfoAsync(UInt64,String,CT)` | 152 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetRankUsersAsync(String,Int32,CT)` | 165 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetHomepageAsync(Int32,Int32,CT)` | 171 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.SetNicknameAsync(String,CT)` | 177 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.SetProfileAsync(String,String,Gender,CT)` | 184 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetUserByTiebaUidAsync(Int64,CT)` | 190 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetPostsAsync(Int32,UInt32,UInt32,String,CT)` | 197 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |
| `UserModule.GetThreadsAsync(Int32,UInt32,Boolean,CT)` | 204 | — | 记录协议调用，核对所选重载、参数、取消令牌与返回结果 |

</details>

<details>
<summary>内部基础组件（23 项）</summary>

`AioTieba4DotNet/Internal/AsyncInit.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AsyncInit·1(Func<Task<T>>)` | 8, 10 | — | 传入计数工厂，核对构造时尚未调用且首次读取才执行 |
| `AsyncInit·1.IsValueCreated (get)` | 16 | — | 核对首次成功获取值前后的 IsValueCreated |
| `GetAsync · MoveNext` | 24, 27, 29–31, 35, 37 | 27（0–1） | 并发调用与工厂失败后重试，核对结果复用和工厂执行次数 |
| `AsyncInit·1.SetValue(T)` | 45–47 | — | 直接指定值后调用 GetAsync，核对返回值和工厂未执行 |

`AioTieba4DotNet/Internal/Const.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Const.BASE32_LEN(Int32)` | — | 89（1） | 输入 0、1、5、6，核对长度分别为 0、8、8、16 |

`AioTieba4DotNet/Internal/Rc4.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Rc4(Byte[])` | 9, 19, 21–26 | 21（0–1），23（2–3） | 传入 null 和空数组，区分 ArgumentNullException 与 ArgumentException 并核对参数名 |
| `Rc4.Crypt(Byte[])` | 37–40, 42–44, 46, 48, 51 | 37（0–1），40（2–3） | 传入 null 和有效字节数组，核对参数异常与输出内容 |
| `Rc4.KeySetup(Byte[])` | 61–62, 64–65, 67–68, 70 | 62（0–1），65（2–3） | 用固定合成字节和独立兼容样例，核对公开入口的输出字节 |
| `Rc4.Swap(Int32,Int32)` | 79–80 | — | 用固定合成字节和独立兼容样例，核对公开入口的输出字节 |

`AioTieba4DotNet/Internal/TbCrypto.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TbCrypto 静态初始化` | 17–19 | — | 使用固定合成设备标识与 UUID，核对设备标识生成结果与兼容样例 |
| `TbCrypto.TbcUpdate(UInt64,UInt64,UInt64,Boolean)` | 24–27, 29–30, 32, 34, 36–38, 40, 43 | 29（0–1），34（4–5），37（2–3） | 使用固定合成设备标识与 UUID，核对设备标识生成结果与兼容样例 |
| `TbCrypto.TbcWriteBuffer(UInt64)` | 50–52, 54–55, 58 | 52（0–1） | 使用固定合成设备标识与 UUID，核对设备标识生成结果与兼容样例 |
| `TbCrypto.TbcHeliosHash(ReadOnlySpan<Byte>,Int32)` | 65–67, 70–74, 77, 80–83, 85–86, 89–90, 92–93, 96–98, 101 | — | 使用固定合成设备标识与 UUID，核对设备标识生成结果与兼容样例 |
| `TbCrypto.TbcCuidGalaxy2(Byte[])` | 112–114, 117–119, 121–122, 126, 129, 132, 134 | 119（0–1） | 使用固定合成设备标识与 UUID，核对设备标识生成结果与兼容样例 |
| `TbCrypto.TbcC3Aid(ReadOnlySpan<Byte>,ReadOnlySpan<Byte>)` | 143–144, 147, 150–152, 155–156, 159–162, 165–167, 170, 172 | — | 使用固定合成设备标识与 UUID，核对设备标识生成结果与兼容样例 |
| `TbCrypto.Base32Encode(Span<Byte>)` | 179–181, 183, 185–186, 188, 190–192, 196, 198–199, 201 | 183（2–3），188（0–1），196（4–5） | 以不同长度的已知字节验证 Base32 输出和末段处理 |
| `TbCrypto.CuidGalaxy2(String)` | 211–213, 215 | 212（0–1） | 以 UTF-8 编码后为 16 字节和不足 16 字节的设备标识核对结果及参数异常 |
| `TbCrypto.C3Aid(String,String)` | 226–229, 231–232, 234 | 228（0–1），231（2–3） | 用有效设备标识与 UUID 及长度错误的输入，核对输出和参数异常 |

`AioTieba4DotNet/Internal/Utils.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Utils.GenerateAndroidId()` | 17, 20, 22–23, 26, 28 | — | 核对生成标识由 16 位小写十六进制字符组成 |
| `Utils.ApplyPkcs7Padding(Byte[],Int32)` | 39–41, 43, 45 | 43（0–1） | 分别传入整块与非整块数据，核对填充长度和末尾字节 |
| `Utils.RemovePkcs7Padding(Byte[],Int32)` | 57–58, 61, 64–65, 68–69, 72–74, 76 | 57（0–1），64（2–5），68（6–7） | 分别传入有效填充、空数据及损坏填充，核对还原结果与参数异常 |
| `Utils.IsPortrait(String)` | 86 | — | 输入包含与不包含 tb. 的字符串，核对判定结果 |
| `Utils.TbNumToInt(String)` | 98 | 96（2） | 比较普通整数文本和带万后缀的文本，核对转换值 |

</details>

<details>
<summary>协议生成器（7 项）</summary>

`ProtoGenerator/Program.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `<Main>$ · MoveNext` | 3 | — | 在隔离临时目录运行生成入口，核对标准输出和退出码 |

`ProtoGenerator/ProtoGenerationPlanner.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ProtoGenerationPlanner.DiscoverTargets(String,String)` | — | 28（0） | 在临时树中布置多级 proto 文件，核对目标路径与排列顺序 |

`ProtoGenerator/ProtoGenerationTarget.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ProtoGenerationTarget(String,String,String)` | — | 5（0） | 构造带目录的文件路径与根路径，核对目录值或 InvalidOperationException |

`ProtoGenerator/ProtoGeneratorApp.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ProtoGeneratorApp.RunAsync(String,TextWriter,CT)` | 10–11 | — | 传入 null 输出器，核对 ArgumentNullException 与参数名 |
| `RunAsync · MoveNext` | 86, 92 | 85（8），91（12） | 提供含标准输出和错误输出的执行结果，核对诊断文本与退出码 |

`ProtoGenerator/ProtocExecutor.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ProtocExecutor.FindBundledProtocPath(String)` | — | 29（1） | 在临时目录分别布置和省略随附的 protoc 文件，核对查找结果 |
| `GenerateAsync · MoveNext` | 72, 76–77, 79–80, 82, 84–85, 87–89, 91, 93, 95, 97, 99, 101, 103, 105, 107, 109, 111, 113, 115, 117, 119 | 77（0–1），87（2–3） | 在临时目录运行本地替身程序，核对退出、取消与输出流 |

</details>

<details>
<summary>客户端会话（31 项）</summary>

`AioTieba4DotNet/Session/Account.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Account.Bduss (set)` | 48 | 47（2） | 构造账号时用空串、192 位和 191 位合成值，核对 Bduss 与 ArgumentException |
| `Account.Stoken (set)` | 62 | 61（2） | 构造账号时用空串、64 位和 63 位合成值，核对 Stoken 与 ArgumentException |
| `Account.AndroidId (get)` | 74–75, 77–80, 82 | 74（0–1），77（2–3） | 首次和重复读取，核对 16 位小写十六进制格式与缓存复用 |
| `Account.AndroidId (set)` | 83 | — | 指定合成 AndroidId，再读取并核对原值 |
| `Account.Uuid (get)` | 93–94, 96–99, 101 | 93（0–1），96（2–3） | 首次和重复读取，核对 GUID 格式与缓存复用 |
| `Account.Uuid (set)` | 102 | — | 指定合成 UUID，再读取并核对原值 |
| `Account.Cuid (get)` | 127–128, 130–133, 135 | 127（0–1），130（2–3） | 预置 UUID，核对 baidutiebaapp 前缀、UUID 拼接与重复读取结果 |
| `Account.Cuid (set)` | 136 | — | 指定合成 Cuid，再读取并核对原值 |
| `Account.CuidGalaxy2 (get)` | 146–147, 149–152, 154 | 146（0–1），149（2–3） | 预置 AndroidId，核对派生的设备标识与重复读取结果 |
| `Account.CuidGalaxy2 (set)` | 155 | — | 指定合成 CuidGalaxy2，再读取并核对原值 |
| `Account.C3Aid (get)` | 165–166, 168–171, 173 | 165（0–1），168（2–3） | 预置 AndroidId 和 UUID，核对派生的设备标识与重复读取结果 |
| `Account.C3Aid (set)` | 174 | — | 指定合成 C3Aid，再读取并核对原值 |
| `Account.AesEcbSecKey (get)` | 189–190, 192–195, 197 | 189（0–1），192（2–3） | 首次和重复读取，核对长度为 31 字节并复用同一数组 |
| `Account.AesEcbCipher (get)` | 207–208, 210–213, 215, 217, 219 | 207（0–1），210（2–3） | 首次和重复读取，核对 PKCS7 填充与加密器实例复用 |
| `Account.AesCbcSecKey (get)` | 229–230, 232–235, 237 | 229（0–1），232（2–3） | 首次和重复读取，核对长度为 16 字节并复用同一数组 |
| `Account.AesCbcSecKey (set)` | 238 | — | 指定合成字节数组，核对首次构造加密器前的读取结果 |
| `Account.AesCbcCipher (get)` | 248–249, 251–258, 260 | 248（0–1），251（2–3） | 预置 16 字节合成值，核对 CBC 模式、无填充、初始向量与实例复用 |
| `Account.DeriveTiebaWebSocketKey(Byte[])` | 268–270 | — | 从 AesEcbCipher 首次读取触发派生，核对输出密钥长度为 32 字节 |

`AioTieba4DotNet/Session/TiebaClientSession.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaClientSession.Dispose()` | — | 58（1） | 注入实现 IDisposable 的 HTTP 替身，核对释放调用 |
| `TiebaClientSession.GetTbsAsync(CT)` | 72 | — | 为合成账号预置 Tbs，核对公开重载读取到的值 |
| `EnsureTbsAsync · MoveNext` | 89 | 88（0） | 让本地加载器返回空白 Tbs，核对缺失状态异常 |
| `ExecuteZIdInitializationAsync · MoveNext` | 134 | 133（0） | 让初始化委托返回空白 ZId，核对缺失状态异常 |
| `ExecuteClientSyncAsync · MoveNext` | 165–166, 169–170 | 164（0），168（2） | 分别缺少 ClientId 和 SampleId，核对异常指出的标识 |
| `TiebaClientSession.UpdateTbs(String)` | 189 | 188（0） | 对比空白与合成 Tbs，核对配置异常和更新后的状态 |
| `TiebaClientSession.UpdateClientIdentifiers(String,String)` | 199–200, 203–204 | 198（0），202（2） | 分别传入不完整和完整的标识对，核对配置异常和会话状态 |
| `TiebaClientSession.UpdateZId(String)` | 215 | 214（0） | 对比空白与合成 ZId，核对配置异常和更新后的状态 |

`AioTieba4DotNet/Session/TiebaSessionAuthPolicy.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaSessionAuthPolicy.CreateMissingSessionStateException(String,String)` | 14–15 | — | 给定操作名和缺失字段，核对 TiebaConfigurationException 的消息内容 |

`AioTieba4DotNet/Session/TiebaSessionState.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaSessionState.ToValueState(String)` | — | 58（0） | 用空白与非空状态值构建会话，核对 Pending 与 Ready |
| `TiebaSessionState.ToClientState(String,String)` | — | 65（0, 2） | 组合完整和缺失的两种客户端标识，核对 Pending 与 Ready |

`AioTieba4DotNet/Session/TiebaSessionTbsService.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetAsync · MoveNext` | 33–34 | 31（2） | 为合成账号预置 Tbs，核对直接返回和状态同步 |
| `LoadAndStoreAsync · MoveNext` | 71 | 70（0） | 让本地加载器返回空白 Tbs，核对缺失状态异常 |

</details>

<details>
<summary>客户端入口、配置与诊断（23 项）</summary>

`AioTieba4DotNet/Clients/TiebaClient.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaClient(Account)` | — | 25（0） | 向账号重载传入 null，核对 ArgumentNullException 及参数名 |

`AioTieba4DotNet/Contracts/TiebaOptions.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaOptions.Timeout (get)` | 50 | — | 设置自定义超时配置，核对读取的实例 |
| `TiebaOptions.Timeout (set)` | 51 | 51（0–1） | 分别设置自定义配置与 null，核对实例保留和默认配置重建 |

`AioTieba4DotNet/Exceptions/TiebaProtocolException.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaProtocolException(String,Exception)` | 14, 16 | — | 传入合成错误消息与内部异常，核对消息和内部异常引用 |

`AioTieba4DotNet/Exceptions/TiebaTransportException.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaTransportException(String)` | 12, 14 | — | 用合成错误消息构造异常，核对 Message |

`AioTieba4DotNet/Exceptions/TiebaUnsupportedOperationException.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaUnsupportedOperationException(String,Exception)` | 14, 16 | — | 传入合成错误消息与内部异常，核对消息和内部异常引用 |

`AioTieba4DotNet/TiebaLogging.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaLogging 静态初始化` | 13–14 | — | 在隔离进程首次读取工厂，核对默认空日志行为 |
| `TiebaLogging.Factory (get)` | 24, 26, 28 | — | 切换日志工厂后核对读取的实例，结束时复位 |
| `TiebaLogging.GetLogger(String)` | 38–39 | — | 对比空白与指定类别名称，核对参数异常和记录类别 |
| `TiebaLogging.GetLogger()` | 49 | — | 使用已知泛型类别写入临时日志，核对类别名称 |
| `TiebaLogging.EnableFileLog(String,LogLevel)` | 60, 62, 64–70, 72, 74 | — | 启用临时文件日志并写入合成文本，核对目标文件与级别过滤后复位 |
| `TiebaLogging.Reset()` | 81, 83–86 | — | 启用临时文件日志再复位，核对新建记录器不再写入旧文件 |
| `TiebaLogging(String,LogLevel)` | 88, 90 | — | 通过临时文件日志核对提供器采用的路径与最低级别 |
| `TiebaLogging.CreateLogger(String)` | 94 | — | 以相同和不同类别请求记录器，核对实例复用范围 |
| `TiebaLogging.Dispose()` | 99 | — | 重复释放文件提供器，核对临时文件中已有记录保持不变 |
| `TiebaLogging(String,String,LogLevel)` | 102 | — | 通过合成记录核对文件路径、类别与最低级别 |
| `TiebaLogging 静态初始化` | 104 | — | 并发写入不同合成文本，核对临时日志中每条记录完整 |
| `TiebaLogging.BeginScope(TState)` | 108 | — | 连续创建两个日志作用域，核对返回同一空作用域 |
| `TiebaLogging.IsEnabled(LogLevel)` | 113 | — | 输入低于、等于和高于最低级别的值，核对启用标志 |
| `TiebaLogging.Log(LogLevel,EventId,TState,Exception,Func<TState,Exception,String>)` | 119–121, 123–131, 133–134, 136, 138–141 | 120（0–1），133（2–3） | 对比有无异常及不同级别的合成日志，核对写入内容和过滤结果 |
| `TiebaLogging 静态初始化` | 146 | — | 重复创建日志作用域，核对空作用域实例复用 |
| `TiebaLogging.Dispose()` | 150 | — | 释放空作用域后继续写日志，核对后续记录可见 |

`AioTieba4DotNet/VersionInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VersionInfo.Version (get)` | 14 | — | 将读取的公开版本与库的版本常量对照 |

</details>

<details>
<summary>映射 · Admins（21 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Admins/AdminHtmlParsing.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AdminHtmlParsing.GetAttributeValue(String,String)` | — | 46（0） | 提供带编码实体和缺少目标属性的 HTML，核对解码与缺省值 |
| `AdminHtmlParsing.ExtractPortraitFromHomeHref(String)` | 52, 56, 65 | 51（0），55（2），60（5），64（6） | 给出有效主页链接、空白及缺少标记的链接，核对头像提取 |
| `AdminHtmlParsing.ParseCommonPage(String)` | 80, 85 | 74（0），79（2），80（4–5），84（6），85（8–9），89（10） | 构造有无总数节点的 HTML，核对分页字段 |
| `AdminHtmlParsing.ParseYearlessDateTime(String)` | 101 | 99（0） | 提供有效无年份日期和错误文本，核对日期解析及 FormatException |
| `AdminHtmlParsing.ParseFullDateTime(String)` | 113 | 109（1） | 提供合法带年份时间和非法格式，核对结果与 FormatException |
| `AdminHtmlParsing.ExtractImageHash(String)` | 118–119 | 119（0–1） | 对比匹配与不匹配的图片地址，核对哈希提取与回退 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/AppealsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AppealsMapper.FromTbData(JObject)` | 19–20 | 12（0），13（3），17（5–6, 8–10） | 输入有无 data 的申诉响应，核对列表和分页映射 |
| `AppealsMapper.MapAppeal(JObject)` | 29–33, 35–52 | 29（0–1），30（2–5），32（6–7），35（8–43） | 对比含用户和缺用户的申诉项，核对用户字段回退 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuBlacklistUsersMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuBlacklistUsersMapper.FromTbData(String)` | 10, 12–15, 17–26 | — | 用含多行及空表的 HTML 核对黑名单条目 |
| `BawuBlacklistUsersMapper.MapRow(String)` | 31–36, 38–43 | 34（0–5） | 构造含用户名和头像的表格行，核对用户字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuInfoMapper.FromTbData(GetBawuInfoResIdl/Types/DataRes)` | 9, 11–22, 33–46 | 12（0–3） | 提供包含不同角色的吧务数据，核对各角色列表与汇总列表 |
| `<FromTbData>g__Extract∣0_2` | 26–27, 29–30 | 26（0–1） | 对比存在和缺失的角色，核对空列表及汇总条目 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuPermMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuPermMapper.FromTbData(JObject)` | 19–21, 23, 25–32 | 18（0），19（13–14），23（11–12），25（2–10） | 组合存在和缺失的权限设置，核对各权限标志 |
| `BawuPermMapper.IsEnabled(JToken)` | 41–47 | 41（0–8），45（9–10） | 传入布尔、数值与缺失的字段，核对布尔转换和缺省值 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuPostLogsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuPostLogsMapper.FromTbData(String)` | 11, 13–16, 18–27 | — | 提供含日志行和空表的 HTML，核对条目与分页 |
| `BawuPostLogsMapper.MapRow(String)` | 32–34, 36–40, 42–43, 45–47, 49–51, 53–54, 58, 61–70, 72–86 | 33（0–1），39（2–5），46（6–7），51（8–11），54（12–13） | 对比完整和缺少单元格的记录，核对映射或跳过结果 |
| `BawuPostLogsMapper.ParseThreadId(String)` | 91–93, 95–98, 100 | 92（0–1），97（2–3），100（4–5） | 输入带帖子路径和缺少标记的链接，核对主题标识 |
| `BawuPostLogsMapper.ParsePostId(String)` | 105–107, 109–110 | 106（0–1），110（2–3） | 输入有无数字锚点的链接，核对楼层标识和零回退值 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuUserLogsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuUserLogsMapper.MapRow(String)` | 32 | 31（0），36（3–4） | 提供完整和少于五格的用户日志行，核对映射或空返回 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/BlocksMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlocksMapper.FromTbData(JObject)` | — | 13（0），14（3, 5），23（7），24（9），25（11, 13, 15） | 提供含记录和缺少 data 的响应，核对封禁列表及分页 |
| `BlocksMapper.ToBoolean(JToken)` | 41–42 | 39（1–2, 4–6） | 传入布尔、数值与缺失的字段，核对布尔转换和缺省值 |

</details>

<details>
<summary>映射 · Contents（19 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Contents/ContentMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ContentMapper.FromTbData(ThreadInfo/Types/OriginThreadInfo)` | 34, 36, 38–39, 45, 47, 49–50, 56, 58, 60–61, 67, 69, 71–72, 78, 80, 82–83, 89, 91–92, 98, 100, 102–103, 110, 114–123, 126, 148, 158, 160, 167, 169 | 91（0–1），107（9），126（0, 2, 4, 6），155（10），164（13–14） | 按该重载构造文本和其他可用片段，核对分类及正文片段顺序 |
| `ContentMapper.FromTbData(ThreadInfo)` | 196–207, 234, 236, 238–239, 245, 247, 249–250, 256, 258, 260–261, 267, 269, 271–272, 278, 280, 282–283, 289, 291, 293–294, 301, 305–314, 317, 339, 350, 352, 359, 361 | 194（0），298（11），317（2, 4, 6, 8），347（12），356（15–16） | 按该重载构造文本和其他可用片段，核对分类及正文片段顺序 |
| `ContentMapper.FromTbData(PostInfoList/Types/PostInfoContent)` | 412, 414, 416–417, 423, 425, 427–428, 434, 436, 438–439, 445–449, 451–452, 459, 463–472, 475, 477 | 445（0–1），456（3），475（0） | 按该重载构造文本和其他可用片段，核对分类及正文片段顺序 |
| `ContentMapper.FromTbData(PostInfoList)` | 502, 505, 507, 510, 512, 516, 519, 521, 523, 527, 530, 532, 534, 538, 541 | 505（0–3），507（4–5），516（6–9），527（10–13） | 对比含图片媒体与空媒体的首帖，核对图片列表和片段追加顺序 |
| `ContentMapper.FromTbData(IEnumerable<PbContent>)` | 550–561, 616, 618, 620, 622, 628, 630, 632, 634, 642, 644, 646, 648, 658, 660, 662, 664, 670, 672, 674, 676, 682, 684, 686, 692, 694 | 548（0），586（3–4, 6–8, 10, 15–16, 25, 28–29），684（32），694（34） | 按该重载构造文本和其他可用片段，核对分类及正文片段顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragAtMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragAtMapper.FromTbData(PbContent)` | 10, 12, 14 | — | 指定文本与用户标识，核对提及片段中的对应字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragEmojiMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragEmojiMapper.FromTbData(PbContent)` | 10, 12, 14 | — | 指定表情文本和描述，核对 Id 与 Desc |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragImageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragImageMapper 静态初始化` | 8–9 | — | 用图片链接触发正则初始化，核对哈希提取结果 |
| `FragImageMapper.FromTbData(PbContent)` | 14, 16, 18, 20, 23, 25, 27, 29, 32, 34, 38, 41–50 | 29（0–1） | 给定不同 CDN 地址与尺寸，核对图片来源和尺寸 |
| `FragImageMapper.FromTbData(Media)` | 57, 59, 61, 63, 66, 68, 71, 74–83 | — | 给定不同大小的图片地址，核对各链接的对应关系 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragItemMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragItemMapper.FromTbData(PbContent)` | 10, 12 | — | 指定 ItemName，核对片段文本 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragLinkMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragLinkMapper.CreateRawUrl(String)` | — | 34（1） | 传入有效绝对地址和无效文本，核对 URI 选择及回退 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragTextMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragTextMapper.FromTbData(PostInfoList/Types/PostInfoContent/Types/Abstract)` | 19, 21 | — | 用空串和非空文本核对文本片段的内容 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragTiebaPlusMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragTiebaPlusMapper.FromTbData(PbContent)` | 10, 12, 14 | — | 传入描述和有效绝对链接，核对推广片段文本与地址 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragVideoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragVideoMapper.FromTbData(VideoInfo)` | 10, 12, 14, 16, 18, 20, 22–30 | — | 为视频和封面指定不同地址，核对两个地址的映射 |
| `FragVideoMapper.FromTbData(PbContent)` | 37–45 | — | 为视频和封面指定不同地址，核对两个地址的映射 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragVoiceMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragVoiceMapper.FromTbData(Voice)` | 10, 12, 14 | — | 传入 1500 毫秒和合成标识，核对秒数截断与标识 |
| `FragVoiceMapper.FromTbData(PostInfoList/Types/PostInfoContent/Types/Abstract)` | — | 23（1） | 传入数字和无效时长文本，核对秒数转换与零回退值 |
| `FragVoiceMapper.FromTbData(PbContent)` | 32 | — | 传入 1500 毫秒和合成标识，核对秒数截断与标识 |

</details>

<details>
<summary>映射 · Forums（34 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Forums/DislikeForumsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DislikeForumsMapper.FromTbData(GetDislikeListResIdl/Types/DataRes)` | 9, 11–19, 21–24, 26 | — | 使用两个不同的贴吧条目，核对列表顺序与分页字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/ExactSearchesMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ExactSearchesMapper.FromTbData(JObject)` | 10, 12–14, 16–25, 27 | 12（0–1），16（2–3），17（4–15） | 构造含多条记录和空结果的搜索响应，核对列表与分页 |
| `ExactSearchesMapper.FromSearchItemTbData(JObject)` | 32–43 | 33（0–25） | 对比有无 author 的搜索条目，核对作者字段回退 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/FollowForumsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FollowForumsMapper.FromTbData(JObject)` | 10, 12–13, 15–16, 19–20 | 13（0–1），19（2–3） | 提供含不同关注贴吧的响应，核对列表组合和顺序 |
| `FollowForumsMapper.ReadForums(JArray)` | 25–31 | 25（0–9） | 提供空数组与有效贴吧对象，核对条目字段与缺省值 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumDetailMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumDetailMapper.FromTbData(GetForumDetailResIdl/Types/DataRes)` | — | 12（0） | 对比有无“已有吧主”提示的贴吧详情，核对 HasBaWu 与贴吧标识 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumImageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumImageMapper.ToImage(Byte[],String)` | 17, 19–21, 23 | 20（0–5） | 输入有效图片与截断数据，核对返回格式、尺寸及空图片判定 |
| `ForumImageMapper.ParseFormat(String)` | 33–34, 36–37, 39 | 28（0, 2），29（4, 7），33（8–9），36（10–11），39（12–13） | 比较带空白或大小写差异的已知内容类型与未知类型，核对格式和协议异常 |
| `ForumImageMapper.TryGetSize(Byte[],ForumImageFormat,Int32&,Int32&)` | 44–50 | 44（0–3） | 按各图片格式提供合成文件头，核对尺寸解析结果 |
| `ForumImageMapper.TryGetPngSize(Byte[],Int32&,Int32&)` | 55–58, 60–62 | 57（0–1），62（2–3） | 提供足长 PNG 头和不足 24 字节的数据，核对宽高与失败结果 |
| `ForumImageMapper.TryGetBmpSize(Byte[],Int32&,Int32&)` | 67–70, 72–74 | 69（0–1），74（2–3） | 提供足长 BMP 头和不足 26 字节的数据，核对宽高与失败结果 |
| `ForumImageMapper.TryGetJpegSize(Byte[],Int32&,Int32&)` | 82–85, 87–88, 90–91, 93–94, 96–98, 101–102, 104–106, 108–109, 111–112, 114–116, 119, 122 | 84（0–5），88（45–46），90（6–9），93（10–11），98（12–15），101（16–17），105（18–21），108（22–40），111（41–42），116（43–44） | 对比有效 JPEG 尺寸段和损坏标记，核对宽高与失败结果 |
| `ForumImageMapper.ReadInt32BigEndian(Byte[],Int32)` | 127 | — | 在 PNG 尺寸字段设置不同高低字节，核对大端读取值 |
| `ForumImageMapper.Fail(Int32&,Int32&)` | 132–134 | — | 经尺寸解析分派传入未知格式，核对返回失败且宽高为零 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumLevelInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumLevelInfoMapper.FromTbData(GetLevelInfoResIdl/Types/DataRes)` | 9, 11 | — | 对比 IsLike 为零与非零，核对关注标志、等级名称与数值 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumMapper.FromTbData(IDictionary<String,Object>)` | — | 14（2），16（4），18（6），20（8） | 为分类和子分类提供不同值及空值，核对映射与缺省文本 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumStatisticsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumStatisticsMapper.FromTbData(JArray)` | 10, 12–22 | — | 为各位置提供不同统计值，核对浏览、发帖等统计项的对应关系 |
| `ForumStatisticsMapper.Extract(JArray,Int32)` | 27–28, 30–32, 34 | 27（0–3），31（4–9），34（0–3, 10–13） | 提供缺项和非对象分组，核对提取回退 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/LastReplyersMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `LastReplyersMapper.FromTbData(FrsPageResIdl4lp/Types/DataRes)` | 16 | 11（0, 2, 4），13（7），14（9），15（11–12），18（15, 17, 19, 21），30（0），31（3） | 对比有无贴吧信息的响应，核对吧标识及回复条目 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/MemberUsersMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `MemberUsersMapper 静态初始化` | 9–12 | — | 用匹配的 HTML 行触发正则初始化，核对提取的记录 |
| `MemberUsersMapper.FromHtml(String)` | 16, 18–25, 27–28 | — | 输入多条记录与空表 HTML，核对记录和分页结果 |
| `MemberUsersMapper.ParsePage(String)` | 33–35, 37–39, 41–44 | 34（0–1） | 对比含分页区域及缺失分页区域的 HTML，核对页码和回退 |
| `MemberUsersMapper.HtmlDecode(String)` | 49 | — | 用包含实体和空白的文本，核对解码后的内容 |
| `MemberUsersMapper.ParseInt(String,Int32)` | 54 | 54（0–1） | 对比数字和无效文本，核对整数及指定默认值 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/RankForumsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RankForumsMapper 静态初始化` | 9–14 | — | 用匹配的 HTML 行触发正则初始化，核对提取的记录 |
| `RankForumsMapper.FromHtml(String)` | 18, 20–24, 26 | — | 输入多条记录与空表 HTML，核对记录和分页结果 |
| `RankForumsMapper.ParseRow(String)` | 31–36, 38–39, 41–48 | 38（0–1），41（2–3） | 对比完整表格行与缺少预期单元格的行，核对解析结果 |
| `RankForumsMapper.ParsePage(String)` | 53–55, 57–59, 61–64 | 54（0–1） | 对比含分页区域及缺失分页区域的 HTML，核对页码和回退 |
| `RankForumsMapper.StripTags(String)` | 69 | — | 用包含实体和空白的文本，核对解码后的内容 |
| `RankForumsMapper.ParseInt(String,Int32)` | 74 | 74（0–1） | 对比数字和无效文本，核对整数及指定默认值 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/RecomStatusMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecomStatusMapper.FromTbData(JObject)` | 10, 12–16 | 12（0–3） | 提供不同的总推荐次数和已用次数，核对字段映射与缺失时的零值 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/SelfFollowForumsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForumsMapper.FromTbData(JObject)` | 13–19 | 12（1），13（0–9），22（3） | 提供多条贴吧记录与空列表，核对映射后的标识和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/SelfFollowForumsV1Mapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForumsV1Mapper.FromTbData(JObject)` | 10, 12–19, 21–30, 32 | 12（0–1），13（0–7），21（2–13） | 提供多条贴吧记录与空列表，核对映射后的标识和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/SquareForumsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SquareForumsMapper.FromTbData(GetForumSquareResIdl/Types/DataRes)` | 9, 11–18, 20–28, 30 | 20（0–11） | 提供多条贴吧记录与空列表，核对映射后的标识和顺序 |

</details>

<details>
<summary>映射 · Login（1 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Api/Login/UserInfoLoginMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoLoginMapper.FromTbData(JObject)` | — | 10（1, 7, 9） | 使用完整和精简的合成登录资料，核对用户字段回退 |

</details>

<details>
<summary>映射 · Messages（5 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Messages/WsMessageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMessageMapper.FromTbData(Int64,Int32,GetGroupMsgResIdl/Types/DataRes/Types/GroupMsg/Types/MsgInfo)` | 10–19 | — | 为消息与群组提供不同标识，核对消息归属和类型 |

`AioTieba4DotNet/Internal/Mapping/Models/Messages/WsMsgGroupInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMsgGroupInfoMapper.FromTbData(UpdateClientInfoResIdl/Types/DataRes/Types/GroupInfo)` | 9–12 | — | 指定群组标识、类型与末条消息标识，核对三个字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Messages/WsMsgGroupMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMsgGroupMapper.FromTbData(GetGroupMsgResIdl/Types/DataRes/Types/GroupMsg)` | 9–17 | — | 为同一群组提供多条消息，核对群组字段传递与消息顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Messages/WsMsgGroupsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMsgGroupsMapper.FromTbData(GetGroupMsgResIdl/Types/DataRes)` | 9 | — | 提供多个群组和空群组列表，核对条目顺序和数量 |

`AioTieba4DotNet/Internal/Mapping/Models/Messages/WsNotifyMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsNotifyMapper.FromTbData(PushNotifyResIdl/Types/PusherMsg)` | — | 9（0） | 输入数字与无效时间文本，核对创建时间和零回退值 |

</details>

<details>
<summary>映射 · Shared（9 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Shared/UserInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoMapper.FromTbData(PostInfoList)` | — | 11（0） | 传入 null，核对用户映射返回 null |
| `UserInfoMapper.FromTbData(JObject)` | 24–30 | 24（0–13） | 提供含 id 和缺 id 的对象，核对用户标识与零回退值 |
| `UserInfoMapper.FromTbData(User)` | — | 35（0），37（2, 4, 6, 8, 10） | 传入 null 和有效用户资料，核对空返回及用户字段 |
| `UserInfoMapper.FromTbData(GetGroupMsgResIdl/Types/DataRes/Types/GroupMsg/Types/MsgInfo/Types/UserInfo)` | 64, 66–71 | 64（0–1），66（2–3） | 传入 null 和有效用户资料，核对空用户对象及显式字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Shared/UserProtoMapping.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserProtoMapping.NormalizePortrait(String)` | — | 10（0） | 对比空值、带查询串及普通头像文本，核对规范化结果 |
| `UserProtoMapping.MapPrivLike(User/Types/PrivSets)` | — | 48（2） | 对比缺失、零值和非零 Like，核对隐私枚举选择 |
| `UserProtoMapping.MapPrivReply(User/Types/PrivSets)` | — | 53（2） | 对比缺失、零值和非零 Reply，核对隐私枚举选择 |

`AioTieba4DotNet/Internal/Mapping/Models/Shared/VoteInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VoteInfoMapper.FromTbData(PollInfo)` | 10, 13–20 | 10（0–3） | 对比空标题和含选项的投票，核对空返回、多选标志及选项顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Shared/VoteOptionMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VoteOptionMapper.FromTbData(PollInfo/Types/PollOption)` | 10 | — | 为选项指定文本和票数，核对对应字段 |

</details>

<details>
<summary>映射 · Threads（21 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Threads/CommentMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `CommentMapper.FromTbData(SubPostList)` | 15, 18, 21, 23–25, 28, 30, 32, 34, 36, 38, 40, 43–44, 47, 49, 52, 54, 60, 62, 64, 66, 72–82 | 15（0–1），23（2–9），34（10–11），36（12–13），38（14–15），43（16–21），49（22–23），66（24–25），72（26–29） | 传入 null 和字段齐全的合成对象，比较缺省模型与显式字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/CommentsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `CommentsMapper.FromTbData(PbFloorResIdl/Types/DataRes)` | 12–19, 45, 47, 49, 51, 53, 55 | 10（0），42（3） | 传入 null 和字段齐全的合成对象，比较缺省模型与显式字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/ForumTMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumTMapper.FromTbData(SimpleForum)` | — | 30（0） | 传入 null 和字段齐全的合成对象，比较缺省模型与显式字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/PageTMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `PageTMapper.FromTbData(Page)` | — | 11（0） | 传入 null 和字段齐全的合成对象，比较缺省模型与显式字段 |
| `PageTMapper.FromTbData(JObject)` | 27, 29–37 | 27（0–1），29（2–13） | 传入 null 和字段齐全的合成对象，比较缺省模型与显式字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/PostMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `PostMapper.FromTbData(Post)` | 12–16, 20 | 10（0），19（3），23（5, 7, 9, 11） | 传入 null 和字段齐全的合成对象，比较缺省模型与显式字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/PostsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `PostsMapper.FromTbData(PbPageResIdl/Types/DataRes)` | 43, 45, 47, 49, 51, 53, 55 | 21（0），37（2），40（7），55（4） | 提供能匹配及无法匹配主题作者的用户表，核对作者信息关联 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverContentMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverContentMapper.FromTbData(JObject)` | 11–12, 14–16, 18–20, 22–24, 27–28, 30–39, 42–43, 45 | 11（0–1），18（2–3），19（8–9），20（0–1），22（4–7），27（10–11），28（20–21），30（12–15），31（16–19），42（22–23） | 传入 null 和字段齐全的合成对象，比较缺省模型与显式字段 |
| `RecoverContentMapper.ExtractHash(String)` | 50–51 | 51（0–1） | 提供带有和缺少有效哈希的图片地址，核对提取结果 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverInfoMapper.FromTbData(JObject)` | 11–12, 14–22 | 11（0–1），15（2–15） | 传入 null 和字段齐全的合成对象，比较缺省模型与显式字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverMapper.FromTbData(JObject)` | 10–11, 13–15, 17–27 | 10（0–1），15（2–5），17（6–25） | 传入 null 和字段齐全的合成对象，比较缺省模型与显式字段 |
| `RecoverMapper.ReadBoolean(JToken)` | 32–44 | 32（0–8），35（9–10），40（11–12） | 传入布尔、数值与缺失的字段，核对布尔转换和缺省值 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverPageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverPageMapper.FromTbData(JObject)` | 10–11, 13–20 | 10（0–1），13（2–3），14（4–7） | 传入 null 和字段齐全的合成对象，比较缺省模型与显式字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverUserMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverUserMapper.FromTbData(JObject,String)` | 10–11, 13–18 | 10（0–1），13（2–13） | 传入 null 和字段齐全的合成对象，比较缺省模型与显式字段 |
| `RecoverUserMapper.NormalizePortrait(String)` | 23–24 | 24（0–1） | 对比有无查询串的头像文本，核对问号后的内容被去除 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoversMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoversMapper.FromTbData(JObject)` | 10–11, 13–16, 18–19 | 10（0–1），14（2–5），18（6–7） | 传入 null 和字段齐全的合成对象，比较缺省模型与显式字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/ShareThreadMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ShareThreadMapper.FromTbData(ThreadInfo/Types/OriginThreadInfo)` | — | 10（1, 3, 5） | 传入空内容和带首个片段的分享主题，核对作者标识与主题编号转换 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/TabMapMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TabMapMapper.FromTbData(SearchPostForumResIdl/Types/DataRes)` | 9–10, 12 | 9（0–7） | 提供多项和缺失的标签信息，核对名称到标识的映射 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/ThreadMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ThreadMapper.FromTbData(ThreadInfo)` | 13–16 | 11（0），19（2, 4, 6–7, 9, 11–12, 14–17, 19, 21） | 传入 null 和字段齐全的合成对象，比较缺省模型与显式字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/ThreadsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ThreadsMapper.FromTbData(FrsPageResIdl/Types/DataRes)` | 19, 21, 23, 31 | 16（3），23（0–1） | 提供多条主题记录，核对所属贴吧名称与关联字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/UserInfoTMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoTMapper.FromTbData(User)` | — | 14（2, 4, 6, 8, 10） | 对比有无成长等级的用户资料，核对等级回退和头像规范化 |

</details>

<details>
<summary>映射 · Users（27 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Users/AtMessageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AtMessageMapper.FromTbData(JObject)` | 10–20 | 10（0–19） | 对比有无 content 字段的提及记录，核对正文及缺失时的回退 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/AtMessagesMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AtMessagesMapper.FromTbData(JObject)` | 10–13, 15 | 10（0–1） | 提供多项和空列表响应，核对条目内容、数量与排列顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/BlacklistOldUsersMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlacklistOldUsersMapper.FromTbData(UserMuteQueryResIdl/Types/DataRes)` | 10–16, 18 | 11（0–5） | 提供多项和空列表响应，核对条目内容、数量与排列顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/BlacklistUserMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlacklistUserMapper.FromTbData(JObject)` | 10–11, 13–22 | 13（0–11） | 组合用户信息与不同权限列表，核对权限映射 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/BlacklistUsersMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlacklistUsersMapper.FromTbData(JObject)` | 10–12, 14 | 10（0–1） | 提供多项和空列表响应，核对条目内容、数量与排列顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/HomepageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `HomepageMapper.FromTbData(ProfileResIdl/Types/DataRes)` | 9–12, 14 | 11（0–1） | 提供多项和空列表响应，核对条目内容、数量与排列顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/RankUsersMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RankUsersMapper 静态初始化` | 11–15 | — | 用匹配的 HTML 行触发正则初始化，核对提取的记录 |
| `RankUsersMapper.FromHtml(String)` | 19, 21–25, 27 | — | 输入多条记录与空表 HTML，核对记录和分页结果 |
| `RankUsersMapper.ParseRow(String)` | 32–34, 36–37, 39–46 | 36（0–1） | 对比完整表格行与缺少预期单元格的行，核对解析结果 |
| `RankUsersMapper.ParsePage(String)` | 51–53, 55–57, 59–65 | 52（0–1），56（2–3），57（4–5） | 对比含分页区域及缺失分页区域的 HTML，核对页码和回退 |
| `RankUsersMapper.StripTags(String)` | 70 | — | 用包含实体和空白的文本，核对解码后的内容 |
| `RankUsersMapper.ParseInt(String,Int32)` | 75 | 75（0–1） | 对比数字和无效文本，核对整数及指定默认值 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/ReplyMessageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ReplyMessageMapper.FromTbData(ReplyMeResIdl/Types/DataRes/Types/ReplyList)` | 9–21 | — | 传入不同正文和吧名，核对回复记录字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/ReplyMessagesMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ReplyMessagesMapper.FromTbData(ReplyMeResIdl/Types/DataRes)` | 9–10 | — | 提供多项和空列表响应，核对条目内容、数量与排列顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserForumInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserForumInfoMapper.FromTbData(JObject)` | — | 13（1–3, 5–7, 9–11, 13–15, 17–19, 21–23, 25–27, 29–31, 33–35, 37, 39–41, 43–45, 47–49, 51, 53–55, 57, 59–62, 64, 66, 68, 71, 73） | 对比有无贴吧用户资料的响应，核对关注标志与签到天数 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoGuInfoAppMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoGuInfoAppMapper.FromTbData(User)` | — | 10（0, 2, 4, 6, 8） | 对比有无成长等级的用户资料，核对等级回退和头像规范化 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoGuInfoWebMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoGuInfoWebMapper.FromTbData(JObject)` | 14 | 11（0），12（2, 4），13（6），16（8），18（11, 13） | 提供含用户标识与缺少标识的网页资料，核对标识及用户名 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoJsonMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoJsonMapper.FromTbData(JObject)` | — | 10（0），12（3, 5, 7, 9, 11） | 提供有无查询串的头像地址，核对规范化后的用户资料 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoPanelMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoPanelMapper.FromTbData(JObject)` | — | 11（0），15（2, 4–5），17（7–9），18（11），19（13, 15），21（17, 19, 21, 23, 25, 27, 29, 31, 33, 35, 37, 39, 41） | 提供有无查询串的头像地址，核对规范化后的用户资料 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoPfMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoPfMapper.FromTbData(ProfileResIdl/Types/DataRes)` | — | 13（0），18（2, 4, 6, 8, 10, 12, 15, 17, 19） | 对比有无用户对象的资料响应，核对用户字段及 InvalidOperationException |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoSelfInitMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoSelfInitMapper.FromTbData(JObject)` | 10–15 | 10（0–9） | 输入含 user_name 和缺失字段的对象，核对用户名回退 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoSelfMoIndexMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoSelfMoIndexMapper.FromTbData(JObject)` | — | 11（1），13（3–4, 7, 9, 11, 13, 15, 17, 19, 21, 23） | 组合存在与缺失的会员状态，核对会员字段回退 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoTUidMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoTUidMapper.FromTbData(User)` | — | 10（0, 2, 5–6, 8） | 对比有无成长等级的用户资料，核对等级回退和头像规范化 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoUfMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoUfMapper.FromTbData(JObject)` | — | 13（2），15（5, 7, 9, 11） | 提供有无查询串的头像地址，核对规范化后的用户资料 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserThreadMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserThreadMapper.FromTbData(PostInfoList)` | 10–26 | 10（0–3） | 提供含正文片段的主题记录，核对内容及关联字段 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserThreadsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserThreadsMapper.FromTbData(UserPostResIdl/Types/DataRes)` | 10, 12, 14, 17, 19, 22 | 14（0–1），19（2–3） | 提供多项和空列表响应，核对条目内容、数量与排列顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/VirtualImagePfMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VirtualImagePfMapper.FromTbData(User/Types/VirtualImageInfo)` | — | 21（0, 2, 4, 6） | 对比虚拟形象开关与缺失的个人状态，核对启用标志和状态文本 |

</details>

<details>
<summary>映射 · 配置与共享输入（3 项）</summary>

`AioTieba4DotNet/Internal/Mapping/TiebaOptionsValidationService.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaOptionsValidationService.Validate(String,TiebaOptions)` | — | 9（0, 2） | 分别使用默认和自定义选项名，核对验证或跳过结果 |

`AioTieba4DotNet/Internal/Mapping/TiebaOptionsValidator.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaOptionsValidator.Validate(TiebaOptions)` | 9 | 8（0） | 传入含配置错误的选项，核对 TiebaConfigurationException 中的诊断 |
| `TiebaOptionsValidator.GetValidationErrors(TiebaOptions)` | 22, 25 | 14（0），21（6），24（10） | 传入 null 及无效配置，核对返回的错误集合 |

</details>

<details>
<summary>模型 · Admins（92 项）</summary>

`AioTieba4DotNet/Models/Admins/Appeals.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Appeal.UserId (get)` | 13 | — | 构造模型并为 UserId 指定样例值，核对读取结果 |
| `Appeal.Portrait (get)` | 18 | — | 分别省略和显式指定 Portrait，核对空字符串与指定值 |
| `Appeal.UserName (get)` | 23 | — | 分别省略和显式指定 UserName，核对空字符串与指定值 |
| `Appeal.NickName (get)` | 28 | — | 分别省略和显式指定 NickName，核对空字符串与指定值 |
| `Appeal.AppealId (get)` | 33 | — | 构造模型并为 AppealId 指定样例值，核对读取结果 |
| `Appeal.AppealReason (get)` | 38 | — | 分别省略和显式指定 AppealReason，核对空字符串与指定值 |
| `Appeal.AppealTime (get)` | 43 | — | 构造模型并为 AppealTime 指定样例值，核对读取结果 |
| `Appeal.PunishReason (get)` | 48 | — | 分别省略和显式指定 PunishReason，核对空字符串与指定值 |
| `Appeal.PunishTime (get)` | 53 | — | 构造模型并为 PunishTime 指定样例值，核对读取结果 |
| `Appeal.PunishDay (get)` | 58 | — | 构造模型并为 PunishDay 指定样例值，核对读取结果 |
| `Appeal.OperatorName (get)` | 63 | — | 分别省略和显式指定 OperatorName，核对空字符串与指定值 |
| `Appeal.ShowName (get)` | 68 | 68（0–1） | 对比昵称为空和非空的模型，核对昵称优先与用户名回退 |

`AioTieba4DotNet/Models/Admins/BawuBlacklistUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuBlacklistUser.UserId (get)` | 13 | — | 构造模型并为 UserId 指定样例值，核对读取结果 |
| `BawuBlacklistUser.Portrait (get)` | 18 | — | 分别省略和显式指定 Portrait，核对空字符串与指定值 |
| `BawuBlacklistUser.UserName (get)` | 23 | — | 分别省略和显式指定 UserName，核对空字符串与指定值 |
| `BawuBlacklistUser.LogName (get)` | 32–33 | 32（0–1），33（2–3） | 依次缺省用户名和头像，核对日志名称选择及用户标识回退 |
| `BawuBlacklistUser.Equals(Object)` | 40 | 40（0–1） | 比较 UserId 相同、不同及空对象，核对相等性 |
| `BawuBlacklistUser.GetHashCode()` | 46 | — | 构造 UserId 相同而其他字段不同的对象，核对哈希码一致 |
| `BawuBlacklistPage.CurrentPage (get)` | 58 | — | 构造模型并为 CurrentPage 指定样例值，核对读取结果 |
| `BawuBlacklistPage.TotalPage (get)` | 63 | — | 构造模型并为 TotalPage 指定样例值，核对读取结果 |
| `BawuBlacklistPage.TotalCount (get)` | 68 | — | 构造模型并为 TotalCount 指定样例值，核对读取结果 |
| `BawuBlacklistPage.HasMore (get)` | 73 | — | 分别传入真和假，核对 HasMore 的读取值 |
| `BawuBlacklistPage.HasPrevious (get)` | 78 | — | 分别传入真和假，核对 HasPrevious 的读取值 |
| `BawuBlacklistUsers(List<BawuBlacklistUser>,BawuBlacklistPage)` | 85 | 90（0–1） | 传入有效分页对象与 null，核对分页信息和 ArgumentNullException |
| `BawuBlacklistUsers.Page (get)` | 90 | — | 传入独立分页实例，核对 Page 返回同一实例 |
| `BawuBlacklistUsers.HasMore (get)` | 95 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

`AioTieba4DotNet/Models/Admins/BawuInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuUser.UserId (get)` | 11 | — | 构造模型并为 UserId 指定样例值，核对读取结果 |
| `BawuUser.Portrait (get)` | 16 | — | 分别省略和显式指定 Portrait，核对空字符串与指定值 |
| `BawuUser.UserName (get)` | 21 | — | 分别省略和显式指定 UserName，核对空字符串与指定值 |
| `BawuUser.NickNameNew (get)` | 26 | — | 分别省略和显式指定 NickNameNew，核对空字符串与指定值 |
| `BawuUser.Level (get)` | 31 | — | 构造模型并为 Level 指定样例值，核对读取结果 |
| `BawuUser.NickName (get)` | 36 | — | 为昵称字段赋值，核对 NickName 返回 NickNameNew |
| `BawuUser.ShowName (get)` | 41 | 41（0–1） | 对比昵称为空和非空的模型，核对昵称优先与用户名回退 |
| `BawuUser.LogName (get)` | 50–51 | 50（0–1），51（2–3） | 依次缺省用户名和头像，核对日志名称选择及用户标识回退 |
| `BawuUser.Equals(Object)` | 58 | 58（0–1） | 比较 UserId 相同、不同及空对象，核对相等性 |
| `BawuUser.GetHashCode()` | 64 | — | 构造 UserId 相同而其他字段不同的对象，核对哈希码一致 |
| `BawuInfo.All (get)` | 76 | — | 构造模型并为 All 指定样例值，核对读取结果 |
| `BawuInfo.Admins (get)` | 81 | — | 构造模型并为 Admins 指定样例值，核对读取结果 |
| `BawuInfo.Managers (get)` | 86 | — | 构造模型并为 Managers 指定样例值，核对读取结果 |
| `BawuInfo.VoiceEditors (get)` | 91 | — | 构造模型并为 VoiceEditors 指定样例值，核对读取结果 |
| `BawuInfo.ImageEditors (get)` | 96 | — | 构造模型并为 ImageEditors 指定样例值，核对读取结果 |
| `BawuInfo.VideoEditors (get)` | 101 | — | 构造模型并为 VideoEditors 指定样例值，核对读取结果 |
| `BawuInfo.BroadcastEditors (get)` | 106 | — | 构造模型并为 BroadcastEditors 指定样例值，核对读取结果 |
| `BawuInfo.JournalChiefEditors (get)` | 111 | — | 构造模型并为 JournalChiefEditors 指定样例值，核对读取结果 |
| `BawuInfo.JournalEditors (get)` | 116 | — | 构造模型并为 JournalEditors 指定样例值，核对读取结果 |
| `BawuInfo.ProfessAdmins (get)` | 121 | — | 构造模型并为 ProfessAdmins 指定样例值，核对读取结果 |
| `BawuInfo.FourthAdmins (get)` | 126 | — | 构造模型并为 FourthAdmins 指定样例值，核对读取结果 |

`AioTieba4DotNet/Models/Admins/BawuPostLogs.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuPostLogQueryOptions.PageNumber (get)` | 13 | — | 构造模型并为 PageNumber 指定样例值，核对读取结果 |
| `BawuPostLogQueryOptions.SearchValue (get)` | 18 | — | 分别省略和显式指定 SearchValue，核对空字符串与指定值 |
| `BawuPostLogQueryOptions.SearchType (get)` | 23 | — | 构造模型并为 SearchType 指定样例值，核对读取结果 |
| `BawuPostLogQueryOptions.StartTime (get)` | 28 | — | 构造模型并为 StartTime 指定样例值，核对读取结果 |
| `BawuPostLogQueryOptions.EndTime (get)` | 33 | — | 构造模型并为 EndTime 指定样例值，核对读取结果 |
| `BawuPostLogQueryOptions.OperationType (get)` | 38 | — | 构造模型并为 OperationType 指定样例值，核对读取结果 |
| `BawuPostLogMedia.Src (get)` | 49 | — | 分别省略和显式指定 Src，核对空字符串与指定值 |
| `BawuPostLogMedia.OriginSrc (get)` | 54 | — | 分别省略和显式指定 OriginSrc，核对空字符串与指定值 |
| `BawuPostLogMedia.Hash (get)` | 59 | — | 分别省略和显式指定 Hash，核对空字符串与指定值 |
| `BawuPostLog.Text (get)` | 70 | — | 分别省略和显式指定 Text，核对空字符串与指定值 |
| `BawuPostLog.Title (get)` | 75 | — | 分别省略和显式指定 Title，核对空字符串与指定值 |
| `BawuPostLog.Medias (get)` | 80 | — | 构造模型并为 Medias 指定样例值，核对读取结果 |
| `BawuPostLog.Tid (get)` | 85 | — | 构造模型并为 Tid 指定样例值，核对读取结果 |
| `BawuPostLog.Pid (get)` | 90 | — | 构造模型并为 Pid 指定样例值，核对读取结果 |
| `BawuPostLog.OperationType (get)` | 95 | — | 分别省略和显式指定 OperationType，核对空字符串与指定值 |
| `BawuPostLog.PostPortrait (get)` | 100 | — | 分别省略和显式指定 PostPortrait，核对空字符串与指定值 |
| `BawuPostLog.PostTime (get)` | 105 | — | 构造模型并为 PostTime 指定样例值，核对读取结果 |
| `BawuPostLog.OperatorUserName (get)` | 110 | — | 分别省略和显式指定 OperatorUserName，核对空字符串与指定值 |
| `BawuPostLog.OperationTime (get)` | 115 | — | 构造模型并为 OperationTime 指定样例值，核对读取结果 |
| `BawuPostLogPage.CurrentPage (get)` | 126 | — | 构造模型并为 CurrentPage 指定样例值，核对读取结果 |
| `BawuPostLogPage.TotalPage (get)` | 131 | — | 构造模型并为 TotalPage 指定样例值，核对读取结果 |
| `BawuPostLogPage.TotalCount (get)` | 136 | — | 构造模型并为 TotalCount 指定样例值，核对读取结果 |
| `BawuPostLogPage.HasMore (get)` | 141 | — | 分别传入真和假，核对 HasMore 的读取值 |
| `BawuPostLogPage.HasPrevious (get)` | 146 | — | 分别传入真和假，核对 HasPrevious 的读取值 |
| `BawuPostLogs(List<BawuPostLog>,BawuPostLogPage)` | 153 | 158（0–1） | 传入有效分页对象与 null，核对分页信息和 ArgumentNullException |
| `BawuPostLogs.Page (get)` | 158 | — | 传入独立分页实例，核对 Page 返回同一实例 |
| `BawuPostLogs.HasMore (get)` | 163 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

`AioTieba4DotNet/Models/Admins/BawuUserLogs.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuUserLogQueryOptions.PageNumber (get)` | 13 | — | 构造模型并为 PageNumber 指定样例值，核对读取结果 |
| `BawuUserLogQueryOptions.SearchValue (get)` | 18 | — | 分别省略和显式指定 SearchValue，核对空字符串与指定值 |
| `BawuUserLogQueryOptions.SearchType (get)` | 23 | — | 构造模型并为 SearchType 指定样例值，核对读取结果 |
| `BawuUserLogQueryOptions.StartTime (get)` | 28 | — | 构造模型并为 StartTime 指定样例值，核对读取结果 |
| `BawuUserLogQueryOptions.EndTime (get)` | 33 | — | 构造模型并为 EndTime 指定样例值，核对读取结果 |
| `BawuUserLogQueryOptions.OperationType (get)` | 38 | — | 构造模型并为 OperationType 指定样例值，核对读取结果 |
| `BawuUserLogs(List<BawuUserLog>,BawuUserLogPage)` | — | 112（0） | 传入有效分页对象与 null，核对分页信息和 ArgumentNullException |
| `BawuUserLogs.HasMore (get)` | 117 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

`AioTieba4DotNet/Models/Admins/Blocks.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Block.UserId (get)` | 13 | — | 构造模型并为 UserId 指定样例值，核对读取结果 |
| `Block.UserName (get)` | 18 | — | 分别省略和显式指定 UserName，核对空字符串与指定值 |
| `Block.NickNameOld (get)` | 23 | — | 分别省略和显式指定 NickNameOld，核对空字符串与指定值 |
| `Block.Day (get)` | 28 | — | 构造模型并为 Day 指定样例值，核对读取结果 |
| `Block.NickName (get)` | 33 | — | 为昵称字段赋值，核对 NickName 返回 NickNameOld |
| `Block.ShowName (get)` | 38 | 38（0–1） | 对比昵称为空和非空的模型，核对昵称优先与用户名回退 |
| `Block.Equals(Object)` | 43 | 43（0–1） | 比较 UserId 相同、不同及空对象，核对相等性 |
| `Block.GetHashCode()` | 49 | — | 构造 UserId 相同而其他字段不同的对象，核对哈希码一致 |
| `Blocks(List<Block>,BlocksPage)` | — | 97（0） | 传入有效分页对象与 null，核对分页信息和 ArgumentNullException |
| `Blocks.HasMore (get)` | 102 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

</details>

<details>
<summary>模型 · Contents（61 项）</summary>

`AioTieba4DotNet/Models/Contents/Content.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Content.Text (get)` | 13 | — | 传入空片段列表与多个文本片段，核对按顺序拼接的正文 |
| `Content.ToString()` | 66–67, 69–82, 84 | 69（0–1），71（2–3），73（4–5），74（6–7），76（8–9），79（10–11），80（12–13），81（14–15） | 组合空内容和含表情等片段的内容，核对格式化文本与可选字段 |
| `Content.SetFragsIndex(List<IFrag>)` | 89–90 | 89（0–1） | 传入多个片段，核对索引从零依次递增 |

`AioTieba4DotNet/Models/Contents/FragAt.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragAt.UserId (get)` | 11 | — | 构造模型并为 UserId 指定样例值，核对读取结果 |
| `FragAt.Text (get)` | 16 | — | 分别省略和显式指定 Text，核对空字符串与指定值 |
| `FragAt.GetFragType()` | 24 | — | 构造 FragAt 片段，核对返回类型名为 FragAt |
| `FragAt.ToDict()` | 33 | — | 指定片段字段，核对导出字典中的类型和业务字段 |
| `FragAt.ToString()` | 42 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Contents/FragEmoji.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragEmoji.Id (get)` | 11 | — | 分别省略和显式指定 Id，核对空字符串与指定值 |
| `FragEmoji.Desc (get)` | 16 | — | 分别省略和显式指定 Desc，核对空字符串与指定值 |
| `FragEmoji.GetFragType()` | 24 | — | 构造 FragEmoji 片段，核对返回类型名为 FragEmoji |
| `FragEmoji.ToDict()` | 33 | — | 指定片段字段，核对导出字典中的类型和业务字段 |
| `FragEmoji.ToString()` | 42 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Contents/FragImage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragImage 静态初始化` | 10 | — | 在隔离进程读取静态正则，核对图片路径能捕获 32 位小写字母和数字组成的哈希，短串不匹配 |
| `FragImage.Src (get)` | 15 | — | 分别省略和显式指定 Src，核对空字符串与指定值 |
| `FragImage.BigSrc (get)` | 20 | — | 分别省略和显式指定 BigSrc，核对空字符串与指定值 |
| `FragImage.OriginSrc (get)` | 25 | — | 分别省略和显式指定 OriginSrc，核对空字符串与指定值 |
| `FragImage.OriginSize (get)` | 30 | — | 构造模型并为 OriginSize 指定样例值，核对读取结果 |
| `FragImage.ShowWidth (get)` | 35 | — | 构造模型并为 ShowWidth 指定样例值，核对读取结果 |
| `FragImage.ShowHeight (get)` | 40 | — | 构造模型并为 ShowHeight 指定样例值，核对读取结果 |
| `FragImage.Hash (get)` | 45 | — | 分别省略和显式指定 Hash，核对空字符串与指定值 |
| `FragImage.GetFragType()` | 53 | — | 构造 FragImage 片段，核对返回类型名为 FragImage |
| `FragImage.ToDict()` | 62–69 | — | 指定片段字段，核对导出字典中的类型和业务字段 |
| `FragImage.ToString()` | 81–82 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Contents/FragItem.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragItem.Text (get)` | 11 | — | 分别省略和显式指定 Text，核对空字符串与指定值 |
| `FragItem.GetFragType()` | 19 | — | 构造 FragItem 片段，核对返回类型名为 FragItem |
| `FragItem.ToDict()` | 28 | — | 设置非空文本并调用 ToDict，核对返回空字典 |
| `FragItem.ToString()` | 37 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Contents/FragLink.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragLink.Url (get)` | 27–29 | 27（0–1），29（2–3） | 对比普通地址和带有效或缺失 url 参数的跳转地址，核对目标 URI 与原地址回退 |
| `FragLink.IsExternal (get)` | 36 | — | 提供路径为 /mo/q/checkurl 和普通路径的地址，核对外链标志 |
| `FragLink.GetFragType()` | 49 | — | 构造 FragLink 片段，核对返回类型名为 FragLink |
| `FragLink.ToDict()` | 58 | — | 指定片段字段，核对导出字典中的类型和业务字段 |
| `FragLink.GetQueryParam(String)` | 63–65 | 65（0–1） | 提供含编码 url 参数及缺失该参数的跳转链接，经 Url 核对解码结果与原地址回退 |
| `FragLink.ToString()` | 74–75 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Contents/FragText.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragText.GetFragType()` | 20 | — | 构造 FragText 片段，核对返回类型名为 FragText |
| `FragText.ToDict()` | 29 | — | 指定片段字段，核对导出字典中的类型和业务字段 |
| `FragText.ToString()` | 38 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Contents/FragTiebaPlus.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragTiebaPlus.Url (get)` | 11 | — | 构造模型并为 Url 指定样例值，核对读取结果 |
| `FragTiebaPlus.Text (get)` | 16 | — | 分别省略和显式指定 Text，核对空字符串与指定值 |
| `FragTiebaPlus.GetFragType()` | 24 | — | 构造 FragTiebaPlus 片段，核对返回类型名为 FragTiebaPlus |
| `FragTiebaPlus.ToDict()` | 33 | — | 设置非空文本并调用 ToDict，核对返回空字典 |
| `FragTiebaPlus.ToString()` | 42 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Contents/FragUnknown.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragUnknown.Type (get)` | 11 | — | 分别省略和显式指定 Type，核对空字符串与指定值 |
| `FragUnknown.Text (get)` | 16 | — | 分别省略和显式指定 Text，核对空字符串与指定值 |
| `FragUnknown.GetFragType()` | 24 | — | 构造 FragUnknown 片段，核对返回类型名为 FragUnknown |
| `FragUnknown.ToDict()` | 33 | — | 指定片段字段，核对导出字典中的类型和业务字段 |
| `FragUnknown.ToString()` | 42 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Contents/FragVideo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragVideo.Src (get)` | 11 | — | 分别省略和显式指定 Src，核对空字符串与指定值 |
| `FragVideo.CoverSrc (get)` | 16 | — | 分别省略和显式指定 CoverSrc，核对空字符串与指定值 |
| `FragVideo.Duration (get)` | 21 | — | 构造模型并为 Duration 指定样例值，核对读取结果 |
| `FragVideo.Width (get)` | 26 | — | 构造模型并为 Width 指定样例值，核对读取结果 |
| `FragVideo.Height (get)` | 31 | — | 构造模型并为 Height 指定样例值，核对读取结果 |
| `FragVideo.ViewNum (get)` | 36 | — | 构造模型并为 ViewNum 指定样例值，核对读取结果 |
| `FragVideo.GetFragType()` | 44 | — | 构造 FragVideo 片段，核对返回类型名为 FragVideo |
| `FragVideo.ToDict()` | 53 | — | 指定片段字段，核对导出字典中的类型和业务字段 |
| `FragVideo.IsValid()` | 62 | — | 分别设置 Width 为 0 和正数，核对仅 Width 大于零时返回真 |
| `FragVideo.ToString()` | 71–72 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Contents/FragVoice.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragVoice.GetFragType()` | 24 | — | 构造 FragVoice 片段，核对返回类型名为 FragVoice |
| `FragVoice.ToDict()` | 33–36 | — | 设置语音标识与秒数，核对 voice_md5 和毫秒字段 during_time |
| `FragVoice.IsValid()` | 45 | — | 分别设置 Md5 为 null、空串、空白串和非空文本，核对仅前两者返回假 |
| `FragVoice.ToString()` | 54 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

</details>

<details>
<summary>模型 · Forums（128 项）</summary>

`AioTieba4DotNet/Models/Forums/DislikeForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DislikeForum.Fid (get)` | 11 | — | 构造模型并为 Fid 指定样例值，核对读取结果 |
| `DislikeForum.Fname (get)` | 16 | — | 分别省略和显式指定 Fname，核对空字符串与指定值 |
| `DislikeForum.MemberNum (get)` | 21 | — | 构造模型并为 MemberNum 指定样例值，核对读取结果 |
| `DislikeForum.PostNum (get)` | 26 | — | 构造模型并为 PostNum 指定样例值，核对读取结果 |
| `DislikeForum.ThreadNum (get)` | 31 | — | 构造模型并为 ThreadNum 指定样例值，核对读取结果 |
| `DislikeForum.IsFollowed (get)` | 36 | — | 分别传入真和假，核对 IsFollowed 的读取值 |

`AioTieba4DotNet/Models/Forums/DislikeForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DislikeForums(List<DislikeForum>,DislikeForumsPage)` | 15, 17–19 | — | 传入有效分页对象与 null，核对分页信息和 ArgumentNullException |
| `DislikeForums.Page (get)` | 24 | — | 传入独立分页实例，核对 Page 返回同一实例 |
| `DislikeForums.HasMore (get)` | 29 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

`AioTieba4DotNet/Models/Forums/DislikeForumsPage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DislikeForumsPage.CurrentPage (get)` | 11 | — | 构造模型并为 CurrentPage 指定样例值，核对读取结果 |
| `DislikeForumsPage.HasMore (get)` | 16 | — | 分别传入真和假，核对 HasMore 的读取值 |
| `DislikeForumsPage.HasPrevious (get)` | 21 | — | 分别传入真和假，核对 HasPrevious 的读取值 |

`AioTieba4DotNet/Models/Forums/ExactSearches.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ExactSearch.Text (get)` | 13 | — | 分别省略和显式指定 Text，核对空字符串与指定值 |
| `ExactSearch.Title (get)` | 18 | — | 分别省略和显式指定 Title，核对空字符串与指定值 |
| `ExactSearch.Fname (get)` | 23 | — | 分别省略和显式指定 Fname，核对空字符串与指定值 |
| `ExactSearch.Tid (get)` | 28 | — | 构造模型并为 Tid 指定样例值，核对读取结果 |
| `ExactSearch.Pid (get)` | 33 | — | 构造模型并为 Pid 指定样例值，核对读取结果 |
| `ExactSearch.ShowName (get)` | 38 | — | 分别省略和显式指定 ShowName，核对空字符串与指定值 |
| `ExactSearch.IsComment (get)` | 43 | — | 分别传入真和假，核对 IsComment 的读取值 |
| `ExactSearch.CreateTime (get)` | 48 | — | 构造模型并为 CreateTime 指定样例值，核对读取结果 |
| `ExactSearch.Equals(Object)` | 53 | 53（0–1） | 比较 Pid 相同、不同及空对象，核对相等性 |
| `ExactSearch.GetHashCode()` | 59 | — | 构造 Pid 相同而其他字段不同的对象，核对哈希码一致 |
| `ExactSearchesPage.PageSize (get)` | 71 | — | 构造模型并为 PageSize 指定样例值，核对读取结果 |
| `ExactSearchesPage.CurrentPage (get)` | 76 | — | 构造模型并为 CurrentPage 指定样例值，核对读取结果 |
| `ExactSearchesPage.TotalPage (get)` | 81 | — | 构造模型并为 TotalPage 指定样例值，核对读取结果 |
| `ExactSearchesPage.TotalCount (get)` | 86 | — | 构造模型并为 TotalCount 指定样例值，核对读取结果 |
| `ExactSearchesPage.HasMore (get)` | 91 | — | 分别传入真和假，核对 HasMore 的读取值 |
| `ExactSearchesPage.HasPrevious (get)` | 96 | — | 分别传入真和假，核对 HasPrevious 的读取值 |
| `ExactSearches(List<ExactSearch>,ExactSearchesPage)` | 102 | 107（0–1） | 传入有效分页对象与 null，核对分页信息和 ArgumentNullException |
| `ExactSearches.Page (get)` | 107 | — | 传入独立分页实例，核对 Page 返回同一实例 |
| `ExactSearches.HasMore (get)` | 112 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

`AioTieba4DotNet/Models/Forums/FollowForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FollowForum.Fid (get)` | 11 | — | 构造模型并为 Fid 指定样例值，核对读取结果 |
| `FollowForum.Fname (get)` | 16 | — | 分别省略和显式指定 Fname，核对空字符串与指定值 |
| `FollowForum.Level (get)` | 21 | — | 构造模型并为 Level 指定样例值，核对读取结果 |
| `FollowForum.Exp (get)` | 26 | — | 构造模型并为 Exp 指定样例值，核对读取结果 |

`AioTieba4DotNet/Models/Forums/FollowForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FollowForums(List<FollowForum>,Boolean)` | 15, 17–18 | — | 给定条目和翻页标志，核对内容及 HasMore 透传 |
| `FollowForums.HasMore (get)` | 23 | — | 分别传入真和假，核对 HasMore 的读取值 |

`AioTieba4DotNet/Models/Forums/Forum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Forum.ToString()` | 64–65 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Forums/ForumDetail.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumDetail.ToString()` | 59–60 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Forums/ForumImage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumImageBytes.IsEmpty (get)` | 16 | — | 对比空字节数组和非空数组，核对 IsEmpty |
| `ForumImage.Data (get)` | 27 | — | 构造模型并为 Data 指定样例值，核对读取结果 |
| `ForumImage.Format (get)` | 32 | — | 构造模型并为 Format 指定样例值，核对读取结果 |
| `ForumImage.Width (get)` | 37 | — | 构造模型并为 Width 指定样例值，核对读取结果 |
| `ForumImage.Height (get)` | 42 | — | 构造模型并为 Height 指定样例值，核对读取结果 |
| `ForumImage.IsEmpty (get)` | 47 | 47（0–3） | 组合空数据、非正宽高及有效图片，核对 IsEmpty |

`AioTieba4DotNet/Models/Forums/ForumLevelInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumLevelInfo.LevelName (get)` | 11 | — | 分别省略和显式指定 LevelName，核对空字符串与指定值 |
| `ForumLevelInfo.UserLevel (get)` | 16 | — | 构造模型并为 UserLevel 指定样例值，核对读取结果 |
| `ForumLevelInfo.IsLike (get)` | 21 | — | 分别传入真和假，核对 IsLike 的读取值 |

`AioTieba4DotNet/Models/Forums/ForumStatistics.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumStatistics.View (get)` | 11 | — | 构造模型并为 View 指定样例值，核对读取结果 |
| `ForumStatistics.Thread (get)` | 16 | — | 构造模型并为 Thread 指定样例值，核对读取结果 |
| `ForumStatistics.NewMember (get)` | 21 | — | 构造模型并为 NewMember 指定样例值，核对读取结果 |
| `ForumStatistics.Post (get)` | 26 | — | 构造模型并为 Post 指定样例值，核对读取结果 |
| `ForumStatistics.SignRatio (get)` | 31 | — | 构造模型并为 SignRatio 指定样例值，核对读取结果 |
| `ForumStatistics.AvgTime (get)` | 36 | — | 构造模型并为 AvgTime 指定样例值，核对读取结果 |
| `ForumStatistics.AvgTimes (get)` | 41 | — | 构造模型并为 AvgTimes 指定样例值，核对读取结果 |
| `ForumStatistics.Recommend (get)` | 46 | — | 构造模型并为 Recommend 指定样例值，核对读取结果 |

`AioTieba4DotNet/Models/Forums/LastReplyers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `LastReplyerUser.NickName (get)` | 33 | — | 为昵称字段赋值，核对 NickName 返回 NickNameOld |
| `LastReplyerUser.ShowName (get)` | 38 | 38（0–1） | 对比昵称为空和非空的模型，核对昵称优先与用户名回退 |
| `LastReplyerUser.LogName (get)` | 47–48 | 47（0–1），48（2–3） | 依次缺省用户名和头像，核对日志名称选择及用户标识回退 |
| `LastReplyerUser.Equals(Object)` | 55 | 55（0–1） | 比较 UserId 相同、不同及空对象，核对相等性 |
| `LastReplyerUser.GetHashCode()` | 61 | — | 构造 UserId 相同而其他字段不同的对象，核对哈希码一致 |
| `LastReplyer.NickName (get)` | 88 | — | 为昵称字段赋值，核对 NickName 返回 NickNameOld |
| `LastReplyer.ShowName (get)` | 93 | 93（0–1） | 对比昵称为空和非空的模型，核对昵称优先与用户名回退 |
| `LastReplyer.LogName (get)` | 98 | 98（0–1） | 对比有无用户名，核对用户名及用户标识回退 |
| `LastReplyer.Equals(Object)` | 103 | 103（0–1） | 比较 UserId 相同、不同及空对象，核对相等性 |
| `LastReplyer.GetHashCode()` | 109 | — | 构造 UserId 相同而其他字段不同的对象，核对哈希码一致 |
| `LastReplyerThread.Text (get)` | 212 | — | 设置不同标题，核对 Text 直接返回 Title |
| `LastReplyerThread.AuthorId (get)` | 217 | — | 指定关联用户标识，核对 AuthorId 返回 User.UserId |
| `LastReplyerThread.Equals(Object)` | 222 | 222（0–1） | 比较 Pid 相同、不同及空对象，核对相等性 |
| `LastReplyerThread.GetHashCode()` | 228 | — | 构造 Pid 相同而其他字段不同的对象，核对哈希码一致 |
| `LastReplyers(List<LastReplyerThread>,LastReplyersPage,Forum)` | — | 241（0），246（2） | 分别给 page 和 forum 传入 null，核对 ArgumentNullException 及参数名 |
| `LastReplyers.HasMore (get)` | 251 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

`AioTieba4DotNet/Models/Forums/MemberUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `MemberUser.UserName (get)` | 13 | — | 分别省略和显式指定 UserName，核对空字符串与指定值 |
| `MemberUser.Portrait (get)` | 18 | — | 分别省略和显式指定 Portrait，核对空字符串与指定值 |
| `MemberUser.Level (get)` | 23 | — | 构造模型并为 Level 指定样例值，核对读取结果 |
| `MemberUsersPage.CurrentPage (get)` | 34 | — | 构造模型并为 CurrentPage 指定样例值，核对读取结果 |
| `MemberUsersPage.TotalPage (get)` | 39 | — | 构造模型并为 TotalPage 指定样例值，核对读取结果 |
| `MemberUsersPage.HasMore (get)` | 44 | — | 分别传入真和假，核对 HasMore 的读取值 |
| `MemberUsersPage.HasPrevious (get)` | 49 | — | 分别传入真和假，核对 HasPrevious 的读取值 |
| `MemberUsers(List<MemberUser>,MemberUsersPage)` | 55 | 60（0–1） | 传入有效分页对象与 null，核对分页信息和 ArgumentNullException |
| `MemberUsers.Page (get)` | 60 | — | 传入独立分页实例，核对 Page 返回同一实例 |
| `MemberUsers.HasMore (get)` | 65 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

`AioTieba4DotNet/Models/Forums/RankForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RankForum.Fname (get)` | 13 | — | 分别省略和显式指定 Fname，核对空字符串与指定值 |
| `RankForum.SignNum (get)` | 18 | — | 构造模型并为 SignNum 指定样例值，核对读取结果 |
| `RankForum.MemberNum (get)` | 23 | — | 构造模型并为 MemberNum 指定样例值，核对读取结果 |
| `RankForum.HasBaWu (get)` | 28 | — | 分别传入真和假，核对 HasBaWu 的读取值 |
| `RankForumsPage.CurrentPage (get)` | 39 | — | 构造模型并为 CurrentPage 指定样例值，核对读取结果 |
| `RankForumsPage.TotalPage (get)` | 44 | — | 构造模型并为 TotalPage 指定样例值，核对读取结果 |
| `RankForumsPage.HasMore (get)` | 49 | — | 分别传入真和假，核对 HasMore 的读取值 |
| `RankForumsPage.HasPrevious (get)` | 54 | — | 分别传入真和假，核对 HasPrevious 的读取值 |
| `RankForums(List<RankForum>,RankForumsPage)` | 60 | 65（0–1） | 传入有效分页对象与 null，核对分页信息和 ArgumentNullException |
| `RankForums.Page (get)` | 65 | — | 传入独立分页实例，核对 Page 返回同一实例 |
| `RankForums.HasMore (get)` | 70 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

`AioTieba4DotNet/Models/Forums/RecomStatus.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecomStatus.TotalRecommendNum (get)` | 11 | — | 构造模型并为 TotalRecommendNum 指定样例值，核对读取结果 |
| `RecomStatus.UsedRecommendNum (get)` | 16 | — | 构造模型并为 UsedRecommendNum 指定样例值，核对读取结果 |

`AioTieba4DotNet/Models/Forums/RoomList.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RoomList(List<Dictionary<String,Object>>)` | 14, 16 | — | 以空列表和多项列表构造容器，核对条目数量与内容 |
| `RoomList(IEnumerable<Dictionary<String,Object>>)` | 22, 24 | — | 传入 null 和多项可枚举对象，核对容器数量及内容 |

`AioTieba4DotNet/Models/Forums/SelfFollowForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForum.Fid (get)` | 11 | — | 构造模型并为 Fid 指定样例值，核对读取结果 |
| `SelfFollowForum.Fname (get)` | 16 | — | 分别省略和显式指定 Fname，核对空字符串与指定值 |
| `SelfFollowForum.Level (get)` | 21 | — | 构造模型并为 Level 指定样例值，核对读取结果 |
| `SelfFollowForum.IsSigned (get)` | 26 | — | 分别传入真和假，核对 IsSigned 的读取值 |

`AioTieba4DotNet/Models/Forums/SelfFollowForumV1.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForumV1.Fid (get)` | 11 | — | 构造模型并为 Fid 指定样例值，核对读取结果 |
| `SelfFollowForumV1.Fname (get)` | 16 | — | 分别省略和显式指定 Fname，核对空字符串与指定值 |
| `SelfFollowForumV1.Level (get)` | 21 | — | 构造模型并为 Level 指定样例值，核对读取结果 |

`AioTieba4DotNet/Models/Forums/SelfFollowForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForums.HasMore (get)` | 23 | — | 分别传入真和假，核对 HasMore 的读取值 |

`AioTieba4DotNet/Models/Forums/SelfFollowForumsV1.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForumsV1(List<SelfFollowForumV1>,SelfFollowForumsV1Page)` | 15, 17–19 | — | 传入有效分页对象与 null，核对分页信息和 ArgumentNullException |
| `SelfFollowForumsV1.Page (get)` | 24 | — | 传入独立分页实例，核对 Page 返回同一实例 |
| `SelfFollowForumsV1.HasMore (get)` | 29 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

`AioTieba4DotNet/Models/Forums/SelfFollowForumsV1Page.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForumsV1Page.CurrentPage (get)` | 11 | — | 构造模型并为 CurrentPage 指定样例值，核对读取结果 |
| `SelfFollowForumsV1Page.TotalPage (get)` | 16 | — | 构造模型并为 TotalPage 指定样例值，核对读取结果 |
| `SelfFollowForumsV1Page.HasMore (get)` | 21 | — | 分别传入真和假，核对 HasMore 的读取值 |
| `SelfFollowForumsV1Page.HasPrevious (get)` | 26 | — | 分别传入真和假，核对 HasPrevious 的读取值 |

`AioTieba4DotNet/Models/Forums/SquareForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SquareForum.Fid (get)` | 13 | — | 构造模型并为 Fid 指定样例值，核对读取结果 |
| `SquareForum.Fname (get)` | 18 | — | 分别省略和显式指定 Fname，核对空字符串与指定值 |
| `SquareForum.MemberNum (get)` | 23 | — | 构造模型并为 MemberNum 指定样例值，核对读取结果 |
| `SquareForum.PostNum (get)` | 28 | — | 构造模型并为 PostNum 指定样例值，核对读取结果 |
| `SquareForum.IsFollowed (get)` | 33 | — | 分别传入真和假，核对 IsFollowed 的读取值 |
| `SquareForum.Equals(Object)` | 38 | 38（0–1） | 比较 Fid 相同、不同及空对象，核对相等性 |
| `SquareForum.GetHashCode()` | 44 | — | 构造 Fid 相同而其他字段不同的对象，核对哈希码一致 |
| `SquareForumsPage.PageSize (get)` | 56 | — | 构造模型并为 PageSize 指定样例值，核对读取结果 |
| `SquareForumsPage.CurrentPage (get)` | 61 | — | 构造模型并为 CurrentPage 指定样例值，核对读取结果 |
| `SquareForumsPage.TotalPage (get)` | 66 | — | 构造模型并为 TotalPage 指定样例值，核对读取结果 |
| `SquareForumsPage.TotalCount (get)` | 71 | — | 构造模型并为 TotalCount 指定样例值，核对读取结果 |
| `SquareForumsPage.HasMore (get)` | 76 | — | 分别传入真和假，核对 HasMore 的读取值 |
| `SquareForumsPage.HasPrevious (get)` | 81 | — | 分别传入真和假，核对 HasPrevious 的读取值 |
| `SquareForums(List<SquareForum>,SquareForumsPage)` | 87 | 92（0–1） | 传入有效分页对象与 null，核对分页信息和 ArgumentNullException |
| `SquareForums.Page (get)` | 92 | — | 传入独立分页实例，核对 Page 返回同一实例 |
| `SquareForums.HasMore (get)` | 97 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

</details>

<details>
<summary>模型 · Messages（17 项）</summary>

`AioTieba4DotNet/Models/Messages/WsMessage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMessage.GroupId (get)` | 14 | — | 构造模型并为 GroupId 指定样例值，核对读取结果 |
| `WsMessage.GroupType (get)` | 20 | — | 构造模型并为 GroupType 指定样例值，核对读取结果 |
| `WsMessage.GroupTypeValue (get)` | 26–28 | 26（0–1） | 分别传入已定义和未定义的数值，核对枚举转换与未知值回退 |
| `WsMessage.MsgId (get)` | 34 | — | 构造模型并为 MsgId 指定样例值，核对读取结果 |
| `WsMessage.MsgType (get)` | 40 | — | 构造模型并为 MsgType 指定样例值，核对读取结果 |
| `WsMessage.MsgTypeValue (get)` | 46–48 | 46（0–1） | 分别传入已定义和未定义的数值，核对枚举转换与未知值回退 |
| `WsMessage.Text (get)` | 54 | — | 分别省略和显式指定 Text，核对空字符串与指定值 |
| `WsMessage.User (get)` | 60 | — | 构造模型并为 User 指定样例值，核对读取结果 |
| `WsMessage.CreateTime (get)` | 66 | — | 构造模型并为 CreateTime 指定样例值，核对读取结果 |

`AioTieba4DotNet/Models/Messages/WsMsgGroup.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMsgGroup.GroupId (get)` | 12 | — | 构造模型并为 GroupId 指定样例值，核对读取结果 |
| `WsMsgGroup.GroupType (get)` | 18 | — | 构造模型并为 GroupType 指定样例值，核对读取结果 |
| `WsMsgGroup.GroupTypeValue (get)` | 24–26 | 24（0–1） | 分别传入已定义和未定义的数值，核对枚举转换与未知值回退 |
| `WsMsgGroup.Messages (get)` | 32 | — | 构造模型并为 Messages 指定样例值，核对读取结果 |

`AioTieba4DotNet/Models/Messages/WsMsgGroupInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMsgGroupInfo.GroupId (get)` | 12 | — | 构造模型并为 GroupId 指定样例值，核对读取结果 |
| `WsMsgGroupInfo.GroupType (get)` | 18 | — | 构造模型并为 GroupType 指定样例值，核对读取结果 |
| `WsMsgGroupInfo.LastMessageId (get)` | 24 | — | 构造模型并为 LastMessageId 指定样例值，核对读取结果 |

`AioTieba4DotNet/Models/Messages/WsMsgGroups.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMsgGroups(List<WsMsgGroup>)` | 8 | — | 以空列表和多项列表构造容器，核对条目数量与内容 |

</details>

<details>
<summary>模型 · Shared（26 项）</summary>

`AioTieba4DotNet/Models/Shared/Containers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Containers·1(IEnumerable<T>)` | 28, 30–32 | 30（0–1） | 传入 null 和多项可枚举对象，核对数量及顺序 |
| `Containers·1.GetEnumerator()` | 50 | — | 经非泛型 IEnumerable 枚举多项，核对元素顺序 |
| `Containers·1.Add(T)` | 70–71 | — | 由派生夹具追加元素，核对末项和计数 |
| `Containers·1.SetItem(Int32,T)` | 81 | — | 对已有索引尝试设置新值，断言 NotImplementedException 且原内容不变 |
| `Containers·1.RemoveAt(Int32)` | 91 | — | 对已有索引尝试删除，断言 NotImplementedException 且原内容不变 |
| `Containers·1.Any()` | 100 | — | 对比空容器与非空容器，核对 Any 的布尔结果 |

`AioTieba4DotNet/Models/Shared/UserInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfo.Uk (get)` | 121 | — | 构造模型并为 Uk 指定样例值，核对读取结果 |
| `UserInfo.NickName (get)` | 131 | 131（0–1） | 分别设置新旧昵称，核对新昵称优先及旧昵称回退 |
| `UserInfo.ShowName (get)` | 140–142 | 140（0–1），141（2–3） | 逐次省略新旧昵称，核对新昵称、旧昵称和用户名的选择顺序 |
| `UserInfo.LogName (get)` | 153–155 | 153（0–1），154（2–3） | 逐次省略用户名和头像，核对昵称与头像组合以及用户标识回退 |
| `UserInfo.UserIdComparer (get)` | 162 | — | 使用该比较器将同标识的两个实例加入集合，核对去重结果 |
| `UserInfo.ToString()` | 170–172 | 170（0–1），171（2–3） | 逐次省略用户名和头像，核对用户名、头像与用户标识的选择顺序 |
| `UserInfo.Equals(Object)` | 182–183 | 182（0–5） | 比较相同引用、空引用和相同或不同标识的用户，核对相等性 |
| `UserInfo.GetHashCode()` | 192 | — | 构造 UserId 相同而其他字段不同的对象，核对哈希码一致 |
| `UserInfo.Equals(UserInfo,UserInfo)` | 199–202 | 199（0–1），200（2–3），201（4–5） | 比较 UserId 相同、不同及空对象，核对相等性 |
| `UserInfo.GetHashCode(UserInfo)` | 207 | — | 构造 UserId 相同而其他字段不同的对象，核对哈希码一致 |

`AioTieba4DotNet/Models/Shared/UserList.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserList(List<UserInfo>,PageT)` | 15, 17–18 | — | 传入条目列表与分页实例，核对容器内容和分页对象 |
| `UserList.Page (get)` | 23 | — | 传入独立分页实例，核对 Page 返回同一实例 |

`AioTieba4DotNet/Models/Shared/VoteInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VoteInfo.Title (get)` | 11 | — | 分别省略和显式指定 Title，核对空字符串与指定值 |
| `VoteInfo.IsMulti (get)` | 16 | — | 分别传入真和假，核对 IsMulti 的读取值 |
| `VoteInfo.Options (get)` | 21 | — | 构造模型并为 Options 指定样例值，核对读取结果 |
| `VoteInfo.TotalVotes (get)` | 26 | — | 构造模型并为 TotalVotes 指定样例值，核对读取结果 |
| `VoteInfo.TotalUsers (get)` | 31 | — | 构造模型并为 TotalUsers 指定样例值，核对读取结果 |
| `VoteInfo.ToString()` | 39–41 | — | 对比空选项与多个选项，核对标题及选项文本的排列 |

`AioTieba4DotNet/Models/Shared/VoteOption.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VoteOption.VoteNum (get)` | 11 | — | 构造模型并为 VoteNum 指定样例值，核对读取结果 |
| `VoteOption.Text (get)` | 16 | — | 分别省略和显式指定 Text，核对空字符串与指定值 |

</details>

<details>
<summary>模型 · Threads（68 项）</summary>

`AioTieba4DotNet/Models/Threads/Comment.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Comment.Content (get)` | 13 | — | 构造模型并为 Content 指定样例值，核对读取结果 |
| `Comment.Text (get)` | 18 | — | 传入正文内容，核对 Text 直接返回 Content.Text |
| `Comment.Fid (get)` | 23 | — | 构造模型并为 Fid 指定样例值，核对读取结果 |
| `Comment.Fname (get)` | 28 | — | 分别省略和显式指定 Fname，核对空字符串与指定值 |
| `Comment.Tid (get)` | 33 | — | 构造模型并为 Tid 指定样例值，核对读取结果 |
| `Comment.Ppid (get)` | 38 | — | 构造模型并为 Ppid 指定样例值，核对读取结果 |
| `Comment.Pid (get)` | 43 | — | 构造模型并为 Pid 指定样例值，核对读取结果 |
| `Comment.User (get)` | 48 | — | 构造模型并为 User 指定样例值，核对读取结果 |
| `Comment.AuthorId (get)` | 53 | — | 构造模型并为 AuthorId 指定样例值，核对读取结果 |
| `Comment.ReplyToId (get)` | 58 | — | 构造模型并为 ReplyToId 指定样例值，核对读取结果 |
| `Comment.Floor (get)` | 63 | — | 构造模型并为 Floor 指定样例值，核对读取结果 |
| `Comment.Agree (get)` | 68 | — | 构造模型并为 Agree 指定样例值，核对读取结果 |
| `Comment.Disagree (get)` | 73 | — | 构造模型并为 Disagree 指定样例值，核对读取结果 |
| `Comment.CreateTime (get)` | 78 | — | 构造模型并为 CreateTime 指定样例值，核对读取结果 |
| `Comment.IsThreadAuthor (get)` | 83 | — | 分别传入真和假，核对 IsThreadAuthor 的读取值 |

`AioTieba4DotNet/Models/Threads/Comments.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Comments.HasMore (get)` | 36 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

`AioTieba4DotNet/Models/Threads/ForumT.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumT.ToString()` | 59–60 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Threads/PageT.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `PageT.ToString()` | 44–45 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Threads/Post.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Post.Text (get)` | 18 | 18（0–1） | 分别提供空签名与非空签名，核对正文末尾的换行和签名 |

`AioTieba4DotNet/Models/Threads/Posts.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Posts.HasMore (get)` | 31 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

`AioTieba4DotNet/Models/Threads/Recover.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Recover.Text (get)` | 12 | — | 分别省略和显式指定 Text，核对空字符串与指定值 |
| `Recover.Tid (get)` | 18 | — | 构造模型并为 Tid 指定样例值，核对读取结果 |
| `Recover.Pid (get)` | 24 | — | 构造模型并为 Pid 指定样例值，核对读取结果 |
| `Recover.User (get)` | 30 | — | 构造模型并为 User 指定样例值，核对读取结果 |
| `Recover.OperatorShowName (get)` | 36 | — | 分别省略和显式指定 OperatorShowName，核对空字符串与指定值 |
| `Recover.OperatorTime (get)` | 42 | — | 构造模型并为 OperatorTime 指定样例值，核对读取结果 |
| `Recover.IsFloor (get)` | 48 | — | 分别传入真和假，核对 IsFloor 的读取值 |
| `Recover.IsHide (get)` | 54 | — | 分别传入真和假，核对 IsHide 的读取值 |

`AioTieba4DotNet/Models/Threads/RecoverInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverInfo.Content (get)` | 14 | — | 构造模型并为 Content 指定样例值，核对读取结果 |
| `RecoverInfo.Title (get)` | 20 | — | 分别省略和显式指定 Title，核对空字符串与指定值 |
| `RecoverInfo.Tid (get)` | 26 | — | 构造模型并为 Tid 指定样例值，核对读取结果 |
| `RecoverInfo.Pid (get)` | 32 | — | 构造模型并为 Pid 指定样例值，核对读取结果 |
| `RecoverInfo.User (get)` | 38 | — | 构造模型并为 User 指定样例值，核对读取结果 |
| `RecoverInfo.Text (get)` | 44 | 44（0–1） | 分别设置空标题和非空标题，核对正文前的标题与换行 |

`AioTieba4DotNet/Models/Threads/RecoverPage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverPage.PageSize (get)` | 12 | — | 构造模型并为 PageSize 指定样例值，核对读取结果 |
| `RecoverPage.CurrentPage (get)` | 18 | — | 构造模型并为 CurrentPage 指定样例值，核对读取结果 |
| `RecoverPage.HasMore (get)` | 24 | — | 分别传入真和假，核对 HasMore 的读取值 |
| `RecoverPage.HasPrevious (get)` | 30 | — | 分别传入真和假，核对 HasPrevious 的读取值 |

`AioTieba4DotNet/Models/Threads/RecoverUser.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverUser.UserName (get)` | 12 | — | 分别省略和显式指定 UserName，核对空字符串与指定值 |
| `RecoverUser.Portrait (get)` | 18 | — | 分别省略和显式指定 Portrait，核对空字符串与指定值 |
| `RecoverUser.NickNameNew (get)` | 24 | — | 分别省略和显式指定 NickNameNew，核对空字符串与指定值 |
| `RecoverUser.NickName (get)` | 30 | — | 为昵称字段赋值，核对 NickName 返回 NickNameNew |
| `RecoverUser.ShowName (get)` | 36 | 36（0–1） | 对比昵称为空和非空的模型，核对昵称优先与用户名回退 |
| `RecoverUser.LogName (get)` | 46–47 | 46（0–1），47（2–3） | 依次缺省用户名和头像，核对日志名称选择及用户标识回退 |
| `RecoverUser.ToString()` | 54 | 54（0–1） | 对比有无用户名，核对格式化结果回退到头像标识 |
| `RecoverUser.Equals(Object)` | 60–61 | 60（0–1） | 比较 Portrait 相同、不同及空对象，核对相等性 |
| `RecoverUser.GetHashCode()` | 67 | — | 构造 Portrait 相同而其他字段不同的对象，核对哈希码一致 |

`AioTieba4DotNet/Models/Threads/Recovers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Recovers(List<Recover>,RecoverPage)` | 15, 17–19 | — | 传入有效分页对象与 null，核对分页信息和 ArgumentNullException |
| `Recovers.Page (get)` | 25 | — | 传入独立分页实例，核对 Page 返回同一实例 |
| `Recovers.HasMore (get)` | 31 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |

`AioTieba4DotNet/Models/Threads/ShareThread.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ShareThread.Text (get)` | 14 | 14（0–1） | 分别设置空标题和非空标题，核对正文前的标题与换行 |
| `ShareThread.ToString()` | 62–63 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Threads/TabMap.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TabMap()` | 15, 17 | — | 默认构造后核对空映射与零计数 |
| `TabMap(IEnumerable<KeyValuePair<String,Int32>>)` | 23, 25–27 | — | 分别传入 null 和不同键值对，核对参数异常与字典内容 |
| `TabMap.Map (get)` | 33 | — | 用两项构造映射，核对 Map 中的键与对应值 |
| `TabMap.Item (get)` | 36 | — | 读取已知键与缺失键，核对返回值及 KeyNotFoundException |
| `TabMap.Keys (get)` | 39 | — | 输入不同键值对，核对所有键的集合 |
| `TabMap.Values (get)` | 42 | — | 输入不同键值对，核对所有值的集合 |
| `TabMap.Count (get)` | 45 | — | 对比空映射和多项映射，核对 Count |
| `TabMap.ContainsKey(String)` | 50 | — | 分别查询存在和缺失的键，核对布尔结果 |
| `TabMap.TryGetValue(String,Int32&)` | 56 | — | 分别查询存在和缺失的键，核对返回标志及输出值 |
| `TabMap.GetEnumerator()` | 62 | — | 经泛型枚举器读取，核对所有键值对 |
| `TabMap.GetEnumerator()` | 68 | — | 经非泛型枚举器读取，核对所有键值对 |

`AioTieba4DotNet/Models/Threads/Thread.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Thread.Text (get)` | 20 | 20（0–1） | 分别设置空标题和非空标题，核对正文前的标题与换行 |
| `Thread.IsHelp (get)` | 95 | — | 分别设置 Type 为 71 和其他值，核对仅 71 返回真 |
| `Thread.ToString()` | 153–154 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Threads/Threads.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Threads.HasMore (get)` | 33 | — | 分别提供 HasMore 为真和假的分页对象，核对容器透传对应值 |
| `Threads.ToString()` | 41–46, 48 | 46（0–1） | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

</details>

<details>
<summary>模型 · Users（61 项）</summary>

`AioTieba4DotNet/Models/Users/AtMessage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AtMessage.Content (get)` | 13 | — | 分别省略和显式指定 Content，核对空字符串与指定值 |
| `AtMessage.Fname (get)` | 18 | — | 分别省略和显式指定 Fname，核对空字符串与指定值 |
| `AtMessage.ThreadId (get)` | 23 | — | 构造模型并为 ThreadId 指定样例值，核对读取结果 |
| `AtMessage.PostId (get)` | 28 | — | 构造模型并为 PostId 指定样例值，核对读取结果 |
| `AtMessage.Replyer (get)` | 33 | — | 构造模型并为 Replyer 指定样例值，核对读取结果 |
| `AtMessage.IsFloor (get)` | 38 | — | 分别传入真和假，核对 IsFloor 的读取值 |
| `AtMessage.IsFirstPost (get)` | 43 | — | 分别传入真和假，核对 IsFirstPost 的读取值 |
| `AtMessage.Time (get)` | 48 | — | 构造模型并为 Time 指定样例值，核对读取结果 |

`AioTieba4DotNet/Models/Users/AtMessages.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AtMessages(List<AtMessage>,PageT)` | 16, 18–19 | — | 传入条目列表与分页实例，核对容器内容和分页对象 |
| `AtMessages.Page (get)` | 24 | — | 传入独立分页实例，核对 Page 返回同一实例 |

`AioTieba4DotNet/Models/Users/BlacklistOldUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlacklistOldUsers(List<BlacklistOldUser>,PageT)` | 16, 18–19 | — | 传入条目列表与分页实例，核对容器内容和分页对象 |
| `BlacklistOldUsers.Page (get)` | 25 | — | 传入独立分页实例，核对 Page 返回同一实例 |

`AioTieba4DotNet/Models/Users/BlacklistUser.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlacklistUser.BlockFollow (get)` | 13 | — | 分别传入真和假，核对 BlockFollow 的读取值 |
| `BlacklistUser.BlockInteract (get)` | 18 | — | 分别传入真和假，核对 BlockInteract 的读取值 |
| `BlacklistUser.BlockChat (get)` | 23 | — | 分别传入真和假，核对 BlockChat 的读取值 |

`AioTieba4DotNet/Models/Users/BlacklistUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlacklistUsers(List<BlacklistUser>)` | 14, 16 | — | 以空列表和多项列表构造容器，核对条目数量与内容 |

`AioTieba4DotNet/Models/Users/Homepage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Homepage(List<UserThread>,UserInfoPf)` | 15, 17–18 | — | 传入主题列表和用户实例，核对条目与关联用户 |
| `Homepage.User (get)` | 24 | — | 构造模型并为 User 指定样例值，核对读取结果 |

`AioTieba4DotNet/Models/Users/LoginResult.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `LoginResult.User (get)` | 13 | — | 构造模型并为 User 指定样例值，核对读取结果 |
| `LoginResult.Tbs (get)` | 18 | — | 分别省略和显式指定 Tbs，核对空字符串与指定值 |

`AioTieba4DotNet/Models/Users/RankUser.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RankUser.UserName (get)` | 12 | — | 分别省略和显式指定 UserName，核对空字符串与指定值 |
| `RankUser.Level (get)` | 18 | — | 构造模型并为 Level 指定样例值，核对读取结果 |
| `RankUser.Exp (get)` | 24 | — | 构造模型并为 Exp 指定样例值，核对读取结果 |
| `RankUser.IsVip (get)` | 30 | — | 分别传入真和假，核对 IsVip 的读取值 |

`AioTieba4DotNet/Models/Users/RankUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RankUsers(List<RankUser>,PageT)` | 16, 18–19 | — | 传入条目列表与分页实例，核对容器内容和分页对象 |
| `RankUsers.Page (get)` | 25 | — | 传入独立分页实例，核对 Page 返回同一实例 |

`AioTieba4DotNet/Models/Users/ReplyMessage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ReplyMessage.Content (get)` | 13 | — | 分别省略和显式指定 Content，核对空字符串与指定值 |
| `ReplyMessage.Fname (get)` | 18 | — | 分别省略和显式指定 Fname，核对空字符串与指定值 |
| `ReplyMessage.ThreadId (get)` | 23 | — | 构造模型并为 ThreadId 指定样例值，核对读取结果 |
| `ReplyMessage.QuotePostId (get)` | 28 | — | 构造模型并为 QuotePostId 指定样例值，核对读取结果 |
| `ReplyMessage.PostId (get)` | 33 | — | 构造模型并为 PostId 指定样例值，核对读取结果 |
| `ReplyMessage.Replyer (get)` | 38 | — | 构造模型并为 Replyer 指定样例值，核对读取结果 |
| `ReplyMessage.QuoteUser (get)` | 43 | — | 构造模型并为 QuoteUser 指定样例值，核对读取结果 |
| `ReplyMessage.ThreadAuthorUser (get)` | 48 | — | 构造模型并为 ThreadAuthorUser 指定样例值，核对读取结果 |
| `ReplyMessage.IsFloor (get)` | 53 | — | 分别传入真和假，核对 IsFloor 的读取值 |
| `ReplyMessage.Time (get)` | 58 | — | 构造模型并为 Time 指定样例值，核对读取结果 |

`AioTieba4DotNet/Models/Users/ReplyMessages.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ReplyMessages(List<ReplyMessage>,PageT)` | 16, 18–19 | — | 传入条目列表与分页实例，核对容器内容和分页对象 |
| `ReplyMessages.Page (get)` | 24 | — | 传入独立分页实例，核对 Page 返回同一实例 |

`AioTieba4DotNet/Models/Users/UserPost.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserPost.ToString()` | 52–53 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

`AioTieba4DotNet/Models/Users/UserPostGroups.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserPostGroups(IEnumerable<UserPosts>)` | 22, 24 | — | 传入 null 和多项可枚举对象，核对容器数量及内容 |

`AioTieba4DotNet/Models/Users/UserPosts.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserPosts(IEnumerable<UserPost>,Int64,Int64)` | 28, 30–32 | — | 传入多项集合及不同的吧和主题标识，核对条目、Fid 和 Tid |

`AioTieba4DotNet/Models/Users/UserThread.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserThread.Contents (get)` | 14 | — | 构造模型并为 Contents 指定样例值，核对读取结果 |
| `UserThread.Title (get)` | 19 | — | 分别省略和显式指定 Title，核对空字符串与指定值 |
| `UserThread.Fid (get)` | 24 | — | 构造模型并为 Fid 指定样例值，核对读取结果 |
| `UserThread.Fname (get)` | 29 | — | 分别省略和显式指定 Fname，核对空字符串与指定值 |
| `UserThread.Tid (get)` | 34 | — | 构造模型并为 Tid 指定样例值，核对读取结果 |
| `UserThread.Pid (get)` | 39 | — | 构造模型并为 Pid 指定样例值，核对读取结果 |
| `UserThread.User (get)` | 44 | — | 构造模型并为 User 指定样例值，核对读取结果 |
| `UserThread.Type (get)` | 49 | — | 构造模型并为 Type 指定样例值，核对读取结果 |
| `UserThread.VoteInfo (get)` | 54 | — | 构造模型并为 VoteInfo 指定样例值，核对读取结果 |
| `UserThread.ViewNum (get)` | 59 | — | 构造模型并为 ViewNum 指定样例值，核对读取结果 |
| `UserThread.ReplyNum (get)` | 64 | — | 构造模型并为 ReplyNum 指定样例值，核对读取结果 |
| `UserThread.ShareNum (get)` | 69 | — | 构造模型并为 ShareNum 指定样例值，核对读取结果 |
| `UserThread.Agree (get)` | 74 | — | 构造模型并为 Agree 指定样例值，核对读取结果 |
| `UserThread.Disagree (get)` | 79 | — | 构造模型并为 Disagree 指定样例值，核对读取结果 |
| `UserThread.CreateTime (get)` | 84 | — | 构造模型并为 CreateTime 指定样例值，核对读取结果 |
| `UserThread.Text (get)` | 89 | 89（0–1） | 分别设置空标题和非空标题，核对正文前的标题与换行 |
| `UserThread.IsHelp (get)` | 94 | — | 分别设置 Type 为 71 和其他值，核对仅 71 返回真 |

`AioTieba4DotNet/Models/Users/UserThreads.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserThreads(List<UserThread>)` | 14, 16 | — | 以空列表和多项列表构造容器，核对条目数量与内容 |
| `UserThreads(IEnumerable<UserThread>)` | 22, 24 | — | 传入 null 和多项可枚举对象，核对容器数量及内容 |

`AioTieba4DotNet/Models/Users/VirtualImagePf.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VirtualImagePf.ToString()` | 24 | — | 为各字段指定可区分的值，核对格式化文本中的字段和值 |

</details>

<details>
<summary>请求与响应 · Admins（27 项）</summary>

`AioTieba4DotNet/Api/AddBaWu/AddBaWu.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AddBaWu(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `AddBaWu.ParseResponse(String)` | 10–11 | — | 提供成功和带错误码的 JSON，核对成功标志与服务端异常 |
| `RequestAsync · MoveNext` | 17–24, 26–29 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/AddBawuBlacklist/AddBawuBlacklist.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AddBawuBlacklist(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `AddBawuBlacklist.ParseResponse(String)` | 10–11 | — | 提供成功和带错误码的 JSON，核对成功标志与服务端异常 |
| `RequestAsync · MoveNext` | 16–22, 24–27 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/Block/Block.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RequestAsync · MoveNext` | — | 31（0） | 输入 1 天和 2 天，核对 HTTP 表单中 is_loop_ban 分别为 0 和 1 |

`AioTieba4DotNet/Api/DelBaWu/DelBaWu.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelBaWu(ITiebaHttpCore)` | 10 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `DelBaWu.ParseBody(String)` | 14–15 | — | 提供成功和带错误码的 JSON，核对成功标志与服务端异常 |
| `RequestAsync · MoveNext` | 29–36, 38–39, 41–42 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/DelBawuBlacklist/DelBawuBlacklist.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelBawuBlacklist(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `DelBawuBlacklist.ParseResponse(String)` | 10–11 | — | 提供成功和带错误码的 JSON，核对成功标志与服务端异常 |
| `RequestAsync · MoveNext` | 16–22, 24–27 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetBawuBlacklist/GetBawuBlacklist.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBawuBlacklist(ITiebaHttpCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 13, 15–18 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetBawuInfo/GetBawuInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBawuInfo(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetBawuInfo.PackProto(UInt64)` | 15–21, 23 | — | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `GetBawuInfo.ParseResponse(Byte[])` | 28–30 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |
| `RequestHttpAsync · MoveNext` | 35–37, 39–41 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 45–48 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |

`AioTieba4DotNet/Api/GetBawuPerm/GetBawuPerm.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBawuPerm.ParseResponse(String)` | — | 14（0） | 提供含权限设置和缺失 data 的对象，核对权限字段回退 |

`AioTieba4DotNet/Api/GetBawuPostlogs/GetBawuPostlogs.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBawuPostlogs(ITiebaHttpCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 18–22 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `GetBawuPostlogs.BuildParameters(String,Int32,String,BawuSearchType,Nullable<DateTimeOffset>,Nullable<DateTimeOffset>,Int32)` | 27–30, 32–33, 35, 37–39, 42, 44–46, 49 | 32（0–1），35（2–3），38（4–5），42（6–7），44（8–9） | 组合可选搜索条件与日期范围，核对分页、筛选参数及省略规则 |

`AioTieba4DotNet/Api/GetBawuUserlogs/GetBawuUserlogs.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBawuUserlogs(ITiebaHttpCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 18–22 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `GetBawuUserlogs.BuildParameters(String,Int32,String,BawuSearchType,Nullable<DateTimeOffset>,Nullable<DateTimeOffset>,Int32)` | 27–30, 32–33, 35, 37–39, 42, 44–46, 49 | 32（0–1），35（2–3），38（4–5），42（6–7），44（8–9） | 组合可选搜索条件与日期范围，核对分页、筛选参数及省略规则 |

</details>

<details>
<summary>请求与响应 · Client（12 项）</summary>

`AioTieba4DotNet/Api/InitWebSocket/InitWebSocket.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `InitWebSocket(ITiebaWsCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 14–16, 18–21 | 14（0–1） | 对比缺少账号与提供合成账号，核对初始化异常或 WebSocket 命令及握手数据 |
| `InitWebSocket.ParseResponse(Byte[])` | 25–27 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |

`AioTieba4DotNet/Api/InitZId/InitZId.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `InitZId(ITiebaHttpCore)` | 17 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 32–54, 63–66 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `<RequestAsync>b__0` | 55–62 | — | 以合成设备数据触发请求委托，核对 POST 方法及设备头字段 |
| `InitZId.ParseBody(String)` | 70–88, 90–91 | — | 用合成账号和配套响应样例，核对解码后的 ZId |
| `InitZId.GetMd5Hash(String)` | 104, 106 | — | 使用固定文本和已知摘要，核对十六进制输出格式 |
| `InitZId.Compress(Byte[])` | 116–122 | — | 压缩后用独立 gzip 读取器还原，核对原始字节 |

`AioTieba4DotNet/Api/Sync/Sync.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Sync(ITiebaHttpCore)` | 11 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `Sync.ParseBody(String)` | 15, 17–18, 20 | — | 使用含不同客户端与样本标识的响应，核对两个返回值的次序 |
| `RequestAsync · MoveNext` | 29–38 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

</details>

<details>
<summary>请求与响应 · Forums（56 项）</summary>

`AioTieba4DotNet/Api/DislikeForum/DislikeForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DislikeForum(ITiebaHttpCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 12–18, 20–24 | 12（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `DislikeForum.CreateDislikePayload(UInt64)` | 28–37, 39 | — | 指定贴吧标识，解析生成的 JSON 并核对 fid 和操作字段 |

`AioTieba4DotNet/Api/GetCid/GetCid.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RequestAsync · MoveNext` | 12, 21, 30 | 11（0），20（2），23（10），25（4），27（8） | 对比空白分类名、缺少 cates 和匹配分类，核对 HTTP 发送次数与分类标识 |

`AioTieba4DotNet/Api/GetDislikeForums/GetDislikeForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetDislikeForums(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetDislikeForums.PackProto(Account,Int32,Int32)` | 15–23, 25 | — | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `GetDislikeForums.ParseResponse(Byte[])` | 30–32 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |
| `RequestHttpAsync · MoveNext` | 37–39, 41–43 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 47–50 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |

`AioTieba4DotNet/Api/GetFollowForums/GetFollowForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetFollowForums(ITiebaHttpCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetFollowForums.ParseResponse(String)` | 12–13 | — | 提供字段可区分的合成响应，核对解析结果与目标字段的对应关系 |
| `RequestAsync · MoveNext` | 19–26, 28–31 | 19（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetForum/GetForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetForum.ParseBody(String)` | — | 18（0），19（2） | 对比含 forum 与缺少该字段的响应，核对贴吧信息和缺失处理 |

`AioTieba4DotNet/Api/GetForumLevel/GetForumLevel.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetForumLevel(ITiebaHttpCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetForumLevel.PackProto(Account,UInt64)` | 15–22, 24 | — | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `GetForumLevel.ParseResponse(Byte[])` | 29–31 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |
| `RequestAsync · MoveNext` | 36–38, 40–42 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetImages/GetImages.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RequestAsync · MoveNext` | 19–21 | — | 由 HTTP 替身提供图片头和内容类型，核对返回格式及尺寸 |
| `RequestCoreAsync · MoveNext` | 36 | 35（0），38（2） | 由 HTTP 替身返回非成功状态码，核对 TiebaTransportException 与状态码 |

`AioTieba4DotNet/Api/GetLastReplyers/GetLastReplyers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetLastReplyers.PackProto(String,Int32,Int32,ThreadSortType,Boolean)` | — | 17（0） | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `GetLastReplyers.ParseResponse(Byte[])` | 36–38 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |
| `RequestHttpAsync · MoveNext` | 48–49 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 54–57 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |

`AioTieba4DotNet/Api/GetMemberUsers/GetMemberUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetMemberUsers(ITiebaHttpCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 12–15, 17–20 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetRankForums/GetRankForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetRankForums(ITiebaHttpCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 13–16, 18–21 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetRecomStatus/GetRecomStatus.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetRecomStatus(ITiebaHttpCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 12–19, 21–24 | 12（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetRoomListByFid/GetRoomListByFid.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetRoomListByFid(ITiebaHttpCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetRoomListByFid.ParseRoomList(String)` | 14–18, 20, 22–23, 26–27, 30 | 16（0–1），17（2–3），20（8–9），23（4–5），26（6–7） | 提供含多个房间和空列表的响应，核对返回房间条目 |
| `RequestAsync · MoveNext` | 35–41, 43–47 | 35（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetSelfFollowForums/GetSelfFollowForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RequestAsync · MoveNext` | — | 18（0, 2） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetSelfFollowForumsV1/GetSelfFollowForumsV1.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetSelfFollowForumsV1(ITiebaHttpCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetSelfFollowForumsV1.ParseResponse(String)` | 13–15, 17 | 14（0–3） | 分别提供和省略 data.like_forum，核对映射与服务端异常 |
| `RequestAsync · MoveNext` | 22, 24–27 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetSquareForums/GetSquareForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetSquareForums.ParseResponse(Byte[])` | 31–33 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |
| `RequestHttpAsync · MoveNext` | 44–45 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 50–53 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |

`AioTieba4DotNet/Api/GetStatistics/GetStatistics.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetStatistics(ITiebaHttpCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 13–18, 20–24 | 13（0–3），23（4–5） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/LikeForum/LikeForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `LikeForum(ITiebaHttpCore)` | 10 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `LikeForum.ParseBody(String)` | 14, 16–17, 19–20, 23 | 17（0–1），20（2–5） | 对比包含和缺少 error 的合成响应，核对关注结果及错误处理 |
| `RequestAsync · MoveNext` | 34–37, 39–42 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/SearchExact/SearchExact.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SearchExact(ITiebaHttpCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 14–23, 25–28 | 14（0–1） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/Sign/Sign.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Sign(ITiebaHttpCore)` | 10 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `Sign.ValidateSignedBonus(String)` | 14–18 | 15（0–1），16（2–3） | 对比有效、为零及缺失的 sign_bonus_point，核对成功结果或 TiebaProtocolException |
| `RequestAsync · MoveNext` | 28–34, 36–40 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/SignForums/SignForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SignForums.ValidateNestedError(JObject)` | 32, 36 | 31（0），35（2），36（4–5） | 分别提供缺失、零值和非零的嵌套错误码，核对错误处理 |

`AioTieba4DotNet/Api/SignGrowth/SignGrowth.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SignGrowth(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 10, 12–15, 17–21 | 12（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/UndislikeForum/UndislikeForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UndislikeForum(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 10–15, 17–21 | 10（0–7） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/UnlikeForum/UnlikeForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UnlikeForum(ITiebaHttpCore)` | 10 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 20–25, 27–31 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

</details>

<details>
<summary>请求与响应 · Messages（21 项）</summary>

`AioTieba4DotNet/Api/GetAts/GetAts.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetAts(ITiebaHttpCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetAts.ParseBody(String)` | 12–13 | — | 提供字段可区分的合成响应，核对解析结果与目标字段的对应关系 |
| `RequestAsync · MoveNext` | 18–23, 25–28 | 18（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetGroupMsg/GetGroupMsg.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetGroupMsg(ITiebaWsCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 16–18, 20–23 | 16（0–1） | 分别省略和提供合成账号，核对初始化异常或 WebSocket 群组查询 |
| `GetGroupMsg.PackProto(Account,IReadOnlyList<Int64>,IReadOnlyList<Int64>,Int32)` | 28–32, 34–38, 40 | 34（2–3），35（0–1） | 使游标列表短于群组列表，解包核对逐组对应与缺失游标补零 |
| `GetGroupMsg.ParseResponse(Byte[])` | 45–47 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |

`AioTieba4DotNet/Api/GetReplys/GetReplys.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetReplys(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetReplys.PackProto(Account,Int32)` | 15–22, 24 | — | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `GetReplys.ParseBody(Byte[])` | 29–31 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |
| `RequestAsync · MoveNext` | 36–37 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestHttpAsync · MoveNext` | 41–46 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 50–53 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |

`AioTieba4DotNet/Api/SendMsg/SendMsg.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SendMsg(ITiebaWsCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 13–16 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |
| `SendMsg.PackProto(Int64,String,Int64)` | 20–26, 28 | — | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `SendMsg.ParseResponse(Byte[])` | 33–37 | 35（0–5） | 分别提供外层失败、BlockInfo 失败及正常回执，核对服务端异常或消息标识 |

`AioTieba4DotNet/Api/SetMsgReaded/SetMsgReaded.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SetMsgReaded(ITiebaWsCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 14–18 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |
| `SetMsgReaded.PackProto(Int64,Int64,Int64)` | 22–28, 30 | — | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `SetMsgReaded.ParseResponse(Byte[])` | 35–37 | — | 由请求入口接收成功和非零错误码的 Protobuf 回执，核对成功标志或服务端异常 |

</details>

<details>
<summary>请求与响应 · Threads（61 项）</summary>

`AioTieba4DotNet/Api/AddPost/AddPost.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AddPost(ITiebaHttpCore,ITiebaWsCore)` | 12 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `AddPost.PackProto(Account,String,UInt64,Int64,String,String)` | 19–20, 22–94 | 22（0–7） | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `AddPost.ParseBody(Byte[])` | 99–100, 102–104 | 102（0–5） | 对比成功、非零错误码和 NeedVcode 为 1 的响应，核对结果及对应异常 |
| `RequestHttpAsync · MoveNext` | 120–122, 124, 126–128 | 121（0–1） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 143–145, 147–149 | 144（0–1） | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |

`AioTieba4DotNet/Api/Agree/Agree.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Agree(ITiebaHttpCore)` | 10 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 25, 27–38, 40–44 | 25（0–3），27（4–19） | 组合 pid 为零、普通回复和楼中楼回复，核对 HTTP 表单的 obj_type 分别为 3、1、2 |

`AioTieba4DotNet/Api/DelPost/DelPost.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelPost(ITiebaHttpCore)` | 10 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `DelPost.ParseBody(String)` | 14–15 | — | 提供成功和带错误码的 JSON，核对成功标志与服务端异常 |
| `RequestAsync · MoveNext` | 28–35, 37–40 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/DelPosts/DelPosts.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelPosts(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `DelPosts.ParseResult(String)` | 10–11 | — | 提供成功和带错误码的 JSON，核对成功标志与服务端异常 |
| `RequestAsync · MoveNext` | 17–20, 22–25, 27–30 | 17（0–1） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `<RequestAsync>b__2_0` | 21 | — | 传入多个不同楼层标识，核对 post_ids 按原顺序以逗号连接 |

`AioTieba4DotNet/Api/DelThread/DelThread.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelThread(ITiebaHttpCore)` | 10 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `DelThread.ParseBody(String)` | 14–15 | — | 提供成功和带错误码的 JSON，核对成功标志与服务端异常 |
| `RequestAsync · MoveNext` | 29–36, 38–41 | 29（0–1） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/DelThreads/DelThreads.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelThreads(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `DelThreads.ParseResult(String)` | 10–11 | — | 提供成功和带错误码的 JSON，核对成功标志与服务端异常 |
| `RequestAsync · MoveNext` | 17–21, 23–24, 26–29 | 17（0–1） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `<RequestAsync>b__2_0` | 22 | — | 传入多个不同主题标识，核对 thread_ids 按原顺序以逗号连接 |

`AioTieba4DotNet/Api/GetComments/GetComments.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetComments.PackProto(Int64,Int64,Int32,Boolean,String)` | 34 | 21（1），33（2） | 切换 isComment，解包核对楼层标识写入 Pid 或 Spid |
| `GetComments.ParseBody(Byte[])` | — | 44（1, 3） | 提供成功与带错误码的评论响应，核对映射和服务端异常 |
| `GetComments.ExtractWsBody(WSRes)` | 53–54 | 51（0），52（3–4） | 分别传入有效与空载荷，核对正文和不可用异常 |
| `GetComments.ParseWsBody(Byte[])` | 65, 67–68 | — | 提供无法解析的 Protobuf 字节，核对 WebSocket 不可用异常及原始原因 |
| `RequestHttpAsync · MoveNext` | 84–85, 87–89 | 84（0–1） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | — | 103（1） | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |

`AioTieba4DotNet/Api/GetRecoverInfo/GetRecoverInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetRecoverInfo(ITiebaHttpCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetRecoverInfo.ParseResponse(String)` | 13–14 | — | 提供字段可区分的合成响应，核对解析结果与目标字段的对应关系 |
| `RequestAsync · MoveNext` | 20–27, 29–32 | 20（0–1） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetRecovers/GetRecovers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetRecovers(ITiebaHttpCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetRecovers.ParseResponse(String)` | 12–13 | — | 提供字段可区分的合成响应，核对解析结果与目标字段的对应关系 |
| `RequestAsync · MoveNext` | 19–26, 28–29, 31–34 | 28（0–3） | 对比省略用户标识和指定正数标识，核对 HTTP 查询中 uid 的省略或取值 |

`AioTieba4DotNet/Api/GetTabMap/GetTabMap.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetTabMap(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetTabMap.PackProto(Account,String)` | 15–22, 24 | — | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `GetTabMap.ParseResponse(Byte[])` | 29–31 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |
| `RequestHttpAsync · MoveNext` | 36–38, 40–42 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 46–49 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |

`AioTieba4DotNet/Api/GetThreadPosts/GetThreadPosts.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetThreadPosts.PackProto(Int64,Int32,Int32,Int32,Boolean,Boolean,Int32,Boolean,String)` | — | 28（2） | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `GetThreadPosts.ExtractWsBody(WSRes)` | — | 61（0），62（3） | 对比正常与缺失或为空的 WebSocket 载荷，核对正文与不可用异常 |
| `RequestHttpAsync · MoveNext` | — | 101（0） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetThreads/GetThreads.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetThreads.PackProto(String,Int32,Int32,Int32,Int32)` | — | 21（0） | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `GetThreads.ExtractWsBody(WSRes)` | — | 50（0），51（3） | 对比正常与缺失或为空的 WebSocket 载荷，核对正文与不可用异常 |

`AioTieba4DotNet/Api/Move/Move.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Move(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `Move.ParseResult(String)` | 10–11 | — | 提供成功和带错误码的 JSON，核对成功标志与服务端异常 |
| `RequestAsync · MoveNext` | 17–18, 20–27, 29–32 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/Recommend/Recommend.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Recommend(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `Recommend.ParseResult(String)` | 10–12, 14 | 11（0–5），12（6–11） | 让 data.is_push_success 分别表示成功和失败，核对推荐结果与异常 |
| `RequestAsync · MoveNext` | 19–22, 24–28 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/Recover/Recover.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Recover(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `Recover.ParseResult(String)` | 10–11 | — | 提供成功和带错误码的 JSON，核对成功标志与服务端异常 |
| `RequestAsync · MoveNext` | 17–26, 28–31 | 17（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/SetThreadPrivacy/SetThreadPrivacy.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SetThreadPrivacy(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `SetThreadPrivacy.ParseResult(String)` | 10–11 | — | 提供成功和带错误码的 JSON，核对成功标志与服务端异常 |
| `RequestAsync · MoveNext` | 17–24, 26–29 | 17（0–1） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/Top/Top.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Top(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `Top.ParseResult(String)` | 10–11 | — | 提供成功和带错误码的 JSON，核对成功标志与服务端异常 |
| `RequestAsync · MoveNext` | 17–26, 28–31 | 17（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/Ungood/Ungood.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Ungood(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `Ungood.ParseResult(String)` | 10–11 | — | 提供成功和带错误码的 JSON，核对成功标志与服务端异常 |
| `RequestAsync · MoveNext` | 17–24, 26–29 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

</details>

<details>
<summary>请求与响应 · Users（86 项）</summary>

`AioTieba4DotNet/Api/AddBlacklistOld/AddBlacklistOld.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AddBlacklistOld(ITiebaHttpCore)` | 7 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 11–14, 16–20 | 11（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `AddBlacklistOld.ParseResponse(String)` | 24–29 | 25（0–3），27（4–7） | 分别提供非零 error_code 和非零 errorno，核对服务端异常与对应消息 |

`AioTieba4DotNet/Api/DelBlacklistOld/DelBlacklistOld.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelBlacklistOld(ITiebaHttpCore)` | 7 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 11–14, 16–20 | 11（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `DelBlacklistOld.ParseResponse(String)` | 24–29 | 25（0–3），27（4–7） | 分别提供非零 error_code 和非零 errorno，核对服务端异常与对应消息 |

`AioTieba4DotNet/Api/FollowUser/FollowUser.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FollowUser(ITiebaHttpCore)` | 10 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 20–25, 27–31 | 20（0–7） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetBlacklist/GetBlacklist.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBlacklist(ITiebaHttpCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetBlacklist.ParseBody(String)` | 12–13 | — | 提供字段可区分的合成响应，核对解析结果与目标字段的对应关系 |
| `RequestAsync · MoveNext` | 18–21, 23–26 | 18（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetBlacklistOld/GetBlacklistOld.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBlacklistOld(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestHttpAsync · MoveNext` | 15–17, 19–21 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 25–28 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |
| `GetBlacklistOld.PackProto(Account,Int32,Int32)` | 32–40, 42 | — | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `GetBlacklistOld.ParseResponse(Byte[])` | 47–49 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |

`AioTieba4DotNet/Api/GetFans/GetFans.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetFans(ITiebaHttpCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetFans.ParseBody(String)` | 13–16, 18 | 14（0–1） | 对比有无 user_list 的合成响应，核对粉丝列表 |
| `RequestAsync · MoveNext` | 23–29, 31–34 | 23（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetFollows/GetFollows.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetFollows(ITiebaHttpCore)` | 14 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetFollows.ParseBody(String)` | 18, 20–21, 23–25, 27, 29 | 20（0–3），23（4–5），24（6–7），25（8–9） | 对比有无 follow_list 与分页字段的响应，核对关注列表与分页回退 |
| `RequestAsync · MoveNext` | 41–47, 49–52 | 41（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetRankUsers/GetRankUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetRankUsers(ITiebaHttpCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 12–15, 17–20 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetSelfInfoInitNickname/GetSelfInfoInitNickname.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetSelfInfoInitNickname(ITiebaHttpCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetSelfInfoInitNickname.ParseBody(String)` | 13–15 | 14（0–1） | 提供含 user_info 及缺失该对象的合成响应，核对用户资料的缺失处理 |
| `RequestAsync · MoveNext` | 20–23, 25–28 | 20（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetSelfInfoMoIndex/GetSelfInfoMoIndex.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetSelfInfoMoIndex(ITiebaHttpCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetSelfInfoMoIndex.ParseBody(String)` | 13–15 | 14（0–1） | 对比包含和缺少 data 的响应，核对主页资料字段及回退 |
| `RequestAsync · MoveNext` | 20, 22–25 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetUInfoGetUserInfoApp/GetUInfoGetUserInfoApp.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetUInfoGetUserInfoApp(ITiebaHttpCore,ITiebaWsCore)` | 14 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetUInfoGetUserInfoApp.PackProto(Int32)` | 20–21 | — | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `GetUInfoGetUserInfoApp.ParseBody(Byte[])` | 26–27, 29–30 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |
| `GetUInfoGetUserInfoApp.RequestAsync(Int32,CT)` | 41 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestHttpAsync · MoveNext` | 46–51 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 55–58 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |

`AioTieba4DotNet/Api/GetUInfoGetUserInfoWeb/GetUInfoGetUserInfoWeb.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetUInfoGetUserInfoWeb(ITiebaHttpCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 13–17 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `GetUInfoGetUserInfoWeb.ParseResponse(String)` | 21–24 | 22（0–1） | 提供包含和缺少 chatUser 的响应，核对用户资料的缺失处理 |

`AioTieba4DotNet/Api/GetUInfoPanel/GetUInfoPanel.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetUInfoPanel(ITiebaHttpCore)` | 13 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetUInfoPanel.ParseBody(String)` | 17, 19–20, 22 | 19（0–1），20（2–3） | 提供含用户资料与缺少 data 的响应，核对用户信息及 TieBaServerException |
| `RequestAsync · MoveNext` | 34–43 | 34（0–1） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/GetUInfoUserJson/GetUInfoUserJson.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetUInfoUserJson(ITiebaHttpCore)` | 13 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetUInfoUserJson.ParseBody(String)` | 17–19 | 18（0–1），19（2–3） | 提供含 creator 的对象，核对用户字段来源 |
| `RequestAsync · MoveNext` | 30–33, 35–36 | 33（0–1） | 由 HTTP 替身返回空正文与有效用户 JSON，核对服务端异常和用户资料 |

`AioTieba4DotNet/Api/GetUserContents/GetPosts.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetPosts(ITiebaHttpCore,ITiebaWsCore)` | 14–16 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetPosts.PackProto(Account,Int32,UInt32,UInt32,String)` | 22–33 | — | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `GetPosts.ParseBody(Byte[])` | 38–39, 41–42 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |
| `RequestHttpAsync · MoveNext` | 57–59, 61–63 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 77–80 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |

`AioTieba4DotNet/Api/GetUserContents/GetUserThreads.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetUserThreads(ITiebaHttpCore,ITiebaWsCore)` | 14–16 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetUserThreads.PackProto(Account,Int32,UInt32,Boolean)` | 22–37 | 22（0–1） | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `GetUserThreads.ParseBody(Byte[])` | 42–43, 45 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |
| `RequestHttpAsync · MoveNext` | 59–61, 63–65 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 78–81 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |

`AioTieba4DotNet/Api/GetUserForumInfo/GetUserForumInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RequestAsync · MoveNext` | — | 14（0, 2） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `GetUserForumInfo.ParseResponse(String)` | — | 30（0），31（3, 5, 7, 9, 11），36（12） | 令 error_code 非零并依次省略错误文本字段，核对异常消息回退顺序 |

`AioTieba4DotNet/Api/Login/Login.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Login.ParseBody(String)` | — | 19（0），21（2） | 分别设置用户资料与 anti 中的合成 Tbs，核对登录结果中两者的来源 |

`AioTieba4DotNet/Api/Profile/GetHomepage/GetHomepage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetHomepage(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestHttpAsync · MoveNext` | 15–17, 19–21 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 25–28 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |
| `GetHomepage.PackProto(Int32,Int32)` | 32–41, 43 | — | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `GetHomepage.ParseResponse(Byte[])` | 48–50 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |

`AioTieba4DotNet/Api/Profile/GetUInfoProfile/GetUInfoProfile.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetUInfoProfile·1(ITiebaHttpCore,ITiebaWsCore)` | 15 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `GetUInfoProfile·1.PackProto(TP)` | 21–23, 25–33, 35, 37, 39 | 21（0–5），35（6–9），37（10–11） | 分别传入整数标识与字符串标识，解包核对用户查询字段选择 |
| `GetUInfoProfile·1.ParseBody(Byte[])` | 45–46, 48–49 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |
| `GetUInfoProfile·1.RequestAsync(T,CT)` | 60 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestHttpAsync · MoveNext` | 65–70 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 74–77 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |

`AioTieba4DotNet/Api/RemoveFan/RemoveFan.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RemoveFan(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 10–15, 17–21 | 10（0–7） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/SetBlacklist/SetBlacklist.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SetBlacklist(ITiebaHttpCore)` | 8 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `SetBlacklist.PackProto(Account,Int64,BlacklistType)` | 14–28, 30 | 14（0–5） | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `SetBlacklist.ParseBody(Byte[])` | 35–37 | — | 由请求入口接收成功和非零错误码的 Protobuf 回执，核对成功标志或服务端异常 |
| `RequestAsync · MoveNext` | 41–47 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/SetNicknameOld/SetNicknameOld.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SetNicknameOld(ITiebaHttpCore)` | 6 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 10–13, 15–18 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/SetProfile/SetProfile.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SetProfile(ITiebaHttpCore)` | 7 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 12–18, 20–24 | 12（0–3） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

`AioTieba4DotNet/Api/TiebaUid2UserInfo/TiebaUid2UserInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaUid2UserInfo(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestHttpAsync · MoveNext` | 15–17, 19–21 | — | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |
| `RequestWsAsync · MoveNext` | 25–28 | — | 由 WebSocket 替身回送合成响应，核对命令、请求字段及响应处理 |
| `TiebaUid2UserInfo.PackProto(Int64)` | 32–38, 40 | — | 以有效业务参数打包，反序列化 Protobuf 后核对请求字段 |
| `TiebaUid2UserInfo.ParseResponse(Byte[])` | 45–47 | — | 构造成功与非零错误码的 Protobuf 响应，核对结果或服务端异常 |

`AioTieba4DotNet/Api/UnfollowUser/UnfollowUser.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UnfollowUser(ITiebaHttpCore)` | 10 | — | 注入传输替身后调用请求入口，核对替身收到的请求与返回结果 |
| `RequestAsync · MoveNext` | 20–25, 27–31 | 20（0–7） | 用 HTTP 替身回送合成响应，核对请求字段与返回结果 |

</details>

<details>
<summary>请求与响应 · 公共校验（2 项）</summary>

`AioTieba4DotNet/Api/ApiResponseValidator.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ApiResponseValidator.CheckError(Int32,String)` | — | 10（2） | 提供非零错误码和 null 消息，核对 TieBaServerException 及空消息回退 |
| `ApiResponseValidator.ParseJsonBody(String,String,String)` | — | 16（0） | 提供缺少错误码字段的 JSON，核对按零处理并返回原有业务字段 |

</details>
