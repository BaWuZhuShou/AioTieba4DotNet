# v3 第一阶段 · 安全测试入口与可信基线 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 让默认测试可离线执行，并在业务迁移前取得可复核的契约与覆盖率基线。

**Architecture:** 保留 Platform、Online、Governance 三个测试相关项目。Platform 管执行条件，Online 放真实用例，Governance 只运行本地断言并读取实际编译产物。

**Tech Stack:** MSBuild、MSTest 4.5.3、VSTest、Coverlet MSBuild 10.1.1、Google.Protobuf.Tools 3.37.1、Bash。

**Spec:** [v3 持续迭代与测试设计](../specs/2026-12-27-v3-maintainability-design.md)

## Global Constraints

- 只在用户另行批准实施后执行。当前仅交付调研、设计和计划。保留一个 NuGet 包、`net10.0` 与 `net11.0`、六个公开模块、构造与 DI 和工厂入口。共享部分以 C# 14 为限，测试和生成器仅用 `net11.0` 与 C# 15，无预览语法。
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

- [ ] **1. 写失败用例。** 在 `OnlineRunPolicyTests` 使用 `[TestMethod]` 和 `[DataRow]`。`fixture` 来自临时目录中的 `{"safe":{}}`、`{"restricted":{}}` 模板和空环境字典。覆盖未设置、空、`0`、`true`、` 1 ` 与 `1`。关闭时委托模拟损坏的配置，必须没有调用。

```csharp
// DisabledNeverLoadsConfiguration(string? value)
Assert.ThrowsExactly<AssertInconclusiveException>(() =>
    OnlineRunPolicy.Load(value, () => { reads++; throw new InvalidDataException(); }));
Assert.AreEqual(0, reads);
// EnabledLoadsOnce()
Assert.AreSame(fixture, OnlineRunPolicy.Load("1", () => { reads++; return fixture; }));
Assert.AreEqual(1, reads);
```

- [ ] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~OnlineRunPolicyTests'` 应因尚无 `OnlineRunPolicy` 失败。不能用真实账号试错。
- [ ] **3. 接入执行入口。** 仅逐字符等于 `1` 才调用委托，其他值调用 `Assert.Inconclusive` 并在原因中写明 `TIEBA_ONLINE_ENABLED=1`，不输出原值。构造函数保持无外部读取，基类的 `[TestInitialize]` 读取 `System.Environment.GetEnvironmentVariable("TIEBA_ONLINE_ENABLED")` 并传入 `OnlineTestEnvironment.LoadCurrent` 方法组。未初始化访问 `Environment` 直接失败。保留两层的无参构造，并为 `OnlineExecutionTestBase`、`OnlineSafeExecutionTestBase` 各加接收 `OnlineTestEnvironment` 的受保护构造，供两个 `CompensationAuditProbe` 显式注入合成环境。真正在线用例的初始化不能因注入跳过开关。
- [ ] **4. 验证调用边界。** 更新所列说明，强调单进程、已有 Safe 写入、Restricted 的独立检查、IDE 继承值和 `--list-tests`。保留 Governance 当前的排除命令至任务 2。运行 `dotnet test "$G" -c Release --filter 'FullyQualifiedName~OnlineRunPolicyTests|FullyQualifiedName~OnlineCleanup|FullyQualifiedName~OnlineGating'`。新用例、账号与权限负例、清理失败和重复释放全部通过。确认 [MSTest 初始化方法签名](https://learn.microsoft.com/en-us/dotnet/core/testing/mstest-analyzers/mstest0008)符合要求。`pnpm --dir docs run build` 成功。
- [ ] **5. 提交。** 按本阶段开头的提交命令执行。尚不能直接运行全量测试。

### Task 2: 把两条真实读取迁入 Online

**Files:** 将 `ThreadWebSocketOnlineContractTests.cs` 移入 ThreadRead，改名为 `ThreadWebSocketScenarioTests.cs`。新增发现断言，更新现行运行指引。

```bash
files=($G/Contracts/{ThreadWebSocketOnlineContractTests,OnlineDiscoverySafetyTests}.cs
       $O/Tiers/Safe/Features/ThreadRead/Scenarios/ThreadWebSocketScenarioTests.cs
       $G/README.md $O/README.md README.md .junie/guidelines.md docs/related/release-notes-v3.md)
subject='test: 将真实主题读取移入显式开启的场景项目'
```

**Interfaces:** 消费任务 1 的生命周期、`DiscoverableOnlineTestApiCategoryContract.DiscoverableTests`、`TiebaClientFactory(IHttpClientFactory)`、`ITiebaClient CreateClient(TiebaOptions options)`。提供 `ThreadWebSocketScenarioTests : OnlineSafeExecutionTestBase`，保留原有两个无参 `Task` 测试方法名。

- [ ] **1. 固定发现与继承约束。** 在 `OnlineDiscoverySafetyTests` 中令 `rows` 为已发现用例，`ws` 为方法名以 `WebSocketOnlyModeUsesLiveWebSocketWithoutHttpFallback` 结尾的行。逐行匹配方法名前缀与 `Api:Threads.GetThreadsAsync` 或 `Api:Threads.GetPostsAsync`。另外断言类别中有且仅有一档 Tier，且与基类一致。

```csharp
// WebSocketProofsAreGuardedOnlineScenarios()
Assert.HasCount(2, ws);
Assert.IsTrue(ws.All(x => x.Categories.Contains("Tier:Safe")));
Assert.IsTrue(rows.All(x => typeof(OnlineExecutionTestBase).IsAssignableFrom(x.TestClass)));
Assert.IsNull(typeof(OnlineDiscoverySafetyTests).Assembly.GetType(
    "AioTieba4DotNet.Tests.Governance.Contracts.ThreadWebSocketOnlineContractTests"));
```

- [ ] **2. 确认失败。** `dotnet build "$S" -c Release` 后执行 `dotnet test "$G" -c Release --no-build --filter 'FullyQualifiedName~OnlineDiscoverySafetyTests'`，应发现 0 条目标场景而期望 2 条。
- [ ] **3. 迁移。** 替换直接加载环境与手工组装内部协议的代码，继承 Safe 基类，经 `ExecuteSafeAsync` 使用同一专用资源与跳过条件。以命名 HTTP 客户端工厂注入现有 `BlockThreadReadHttpHandler`，使用 `WebSocketOnly`。保留选择主题、空页、帖子与贴吧身份断言。两种目标端点的计数断言放入涵盖主题发现及读取的 `finally`，即使中途 `Inconclusive` 也不能遗漏回退。保留其他前置请求。不得给 Online 新增产品内部可见性。
- [ ] **4. 验证零真实执行。** 先人工检查两条方法都已迁出、所有在线类继承基类、开关测试通过，再运行下列命令。核对结果中 Governance 无跳过且全部通过，Online 的 89 个 Safe、24 个 Restricted 用例分别因开关关闭而未执行。对比原名单，除迁移的两条外不丢失场景。无筛选的默认选择仍为 Safe。分别检查 `$G/TestResults/offline-default.trx` 和 `$O/TestResults/offline-default.trx`，避免同目标的两个项目把 [TRX](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test-vstest) 写到同一文件。核对 `restricted.trx` 的跳过原因，另以 `TIEBA_ONLINE_ENABLED=true` 执行一次仅匹配 `Api:Threads.GetPostsAsync` 的负例，预期同样全部跳过。

```bash
dotnet build "$S" -c Release
dotnet test "$G" -c Release --no-build --filter 'FullyQualifiedName~OnlineDiscoverySafetyTests'
dotnet test "$O" -c Release --no-build --list-tests
dotnet test "$O" -c Release --no-build --filter 'TestCategory=Tier:Restricted' --list-tests
dotnet test "$S" -c Release --no-build --logger 'trx;LogFileName=offline-default.trx'
TIEBA_ONLINE_ENABLED=0 dotnet test "$O" -c Release --no-build --filter 'TestCategory=Tier:Restricted' --logger 'trx;LogFileName=restricted.trx' --results-directory "$PWD/artifacts/test-default"
```

- [ ] **5. 更新用户说明。** 移除活动说明中的旧排除命令。验证 `dotnet test "$G" -c Release --no-build` 和 `pnpm --dir docs run build` 均成功。在任务 3 之前仍须先构建整个解决方案。
- [ ] **6. 提交。** 使用本阶段开头的提交命令，核对两个迁移端点都在本次差异中。

### Task 3: 让 Governance 自己构建并定位 Online

**Files:** 修改治理项目与项目结构检查，新增 `ScenarioAssembly.cs` 读取本次构建的目标路径。在 Platform 的 Support 统一处理项目路径与求值。

```bash
files=($G/$G.csproj $G/packages.lock.json $G/README.md
       $G/Contracts/{DiscoverableOnlineTestApiCategoryContract,ScenarioAssembly,OnlineArchitectureContractTests,OnlineProjectLayoutContractTests,OnlineStyleContractTests,OnlineTestProjectTopology}.cs
       $P/Support/{ProjectFileSnapshot,RepositoryPaths}.cs)
subject='test: 由构建依赖确定实际场景程序集和项目边界'
```

**Interfaces:** 使用 `ProjectFileSnapshot.Load(string projectName)` 和任务 2 的发现入口。新增 `internal static string ScenarioAssembly.Resolve(string targetPath, string projectName, string configuration)`、`public static bool RepositoryPaths.IsBuildArtifact(string path)` 与 `public static JsonElement ProjectFileSnapshot.Evaluate(string projectName, string configuration)`。

- [ ] **1. 写契约反例。** `OnlineArchitectureContractTests` 断言 `bin`、`obj`、`TestResults` 是完整路径段时才排除。`OnlineProjectLayoutContractTests` 用求值结果核对测试项目、目标框架、默认筛选、编译项和引用元数据。仅构建引用与编译引用分开断言。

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

- [ ] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~OnlineArchitecture|FullyQualifiedName~OnlineProjectLayout'` 应报新成员未定义。补最小签名后，应因缺少仅构建引用或旧路径规则失败。
- [ ] **3. 改构建与加载。** Governance 对 Online 增加 `ProjectReference`，设置 `ReferenceOutputAssembly="false"`。在 Governance 的 `AfterTargets="Build"` 目标调用 Online 的 `GetTargetPath`，传当前配置与 `net11.0`，将唯一绝对路径写入 `$(TargetDir)online-target.txt`。`Resolve` 校验文件、程序集名称及 `AssemblyConfigurationAttribute`，错误包含期望路径和配置。场景发现从 `AppContext.BaseDirectory` 读此清单，禁止搜索旧 DLL。不要将 Online 加入 Governance 的测试发现源。
- [ ] **4. 使检查跨平台。** `Evaluate` 以 `ProcessStartInfo.ArgumentList` 调用 `dotnet msbuild "$projectFile" -nologo -p:Configuration="$configuration" -getProperty:TargetFramework,IsTestProject,IsPackable,VSTestTestCaseFilter -getItem:ProjectReference,PackageReference,Compile`，读取退出码和标准输出 JSON，返回克隆的根元素。使用 `RepositoryPaths` 获取实际路径。编译项和引用按规范化路径集合比对，保留统一声明所有权测试。两个目录扫描调用点复用 `IsBuildArtifact`。测试项目集仍为 Governance、Online，Platform 仍为支持库。
- [ ] **5. 独立验证。** `dotnet restore "$G"` 后核对锁文件，再运行 `dotnet restore "$S" --locked-mode`。在干净工作区分别执行 `dotnet test "$G" -c Debug --no-restore` 和 `dotnet test "$G" -c Release --no-restore`，删除 README 中整套构建的先决条件。两个 `online-target.txt` 各指向正确配置。临时改动一条测试类别并只运行 Governance，观察矩阵校验失败，撤销该处试验后恢复通过。
- [ ] **6. 提交。** 使用本阶段提交命令，确认 Online 只有构建依赖。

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

- [ ] **1. 写样例。** 临时根目录带空格，放 `AioTieba4DotNet.sln`、`AioTieba4DotNet/Api/Protobuf/A.proto` 和 `AioTieba4DotNet/Api/Z/protobuf/B.proto`。替身第一次返回 `new ProtoExecutionResult(false, "", "bad input", null)`，第二次成功。另测无根、缺 Api、空树、已有本地工具和找不到时的 PATH 选择。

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

- [ ] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~ProtoGenerationTests'` 应因缺少生成器引用或内部可见性失败。
- [ ] **3. 接入。** Governance 增加对 `ProtoGenerator/ProtoGenerator.csproj` 的普通项目引用，生成器加 `InternalsVisibleTo Include="AioTieba4DotNet.Tests.Governance"`。只调整 Governance 的预期，确认业务包和 Online 没有这条引用。测试本地函数 `Task<int> RunWithCancellationAsync()` 在第一次调用返回成功时取消传入的令牌，验证不会再执行第二个目标。每例结束释放临时目录。无根和无 Api 为 1，空树为 0。
- [ ] **4. 验证。** `dotnet restore "$G"` 后检查锁文件，运行 `dotnet restore "$S" --locked-mode` 和 `dotnet test "$G" -c Release --no-restore`。只在确认库目录干净的隔离环境运行两次 `dotnet run --project ProtoGenerator/ProtoGenerator.csproj -c Release --no-restore`。两次均用项目自带工具，记录版本与架构，预期成功 66 份、失败 0 份，`git status --short --untracked-files=all -- "$L/Api"` 每次均为空。若工具回退至 PATH，单独说明来源，不声称已验证随包工具。更新生成器 README，注明批量失败的非零退出。
- [ ] **5. 提交。** 使用本阶段提交命令，排除生成产物。

### Task 5: 用两份实际的库程序集验证同一公开快照

**Files:** 新增 `TargetApiSnapshot.cs`，更新测试与现行复核命令。保留原始 SDK 记录及已批准的 `public-api.txt`。

```bash
files=($G/$G.csproj $G/Contracts/{TargetApiSnapshot,PublicApiBaselineContractTests}.cs
       $G/Contracts/Baselines/README.md)
subject='test: 按目标框架核验两份程序集与 v3 公开快照'
```

**Interfaces:** 复用 `PublicApiSnapshot.Create(Assembly)`、`PublicApiSnapshot.Difference(string, string)`。新增 `internal static string TargetApiSnapshot.Read(string assemblyPath, string expectedFramework)`。

- [ ] **1. 写入两条测试。** `expected` 从已有嵌入资源读取。错误框架、错误程序集和文件缺失必须失败，包含诊断信息。

```csharp
// BothLibraryTargetsMatchApprovedApi()
Assert.IsNull(PublicApiSnapshot.Difference(expected, TargetApiSnapshot.Read(path10, "net10.0")));
Assert.IsNull(PublicApiSnapshot.Difference(expected, TargetApiSnapshot.Read(path11, "net11.0")));
// ReusingNet11AsNet10IsRejected()
Assert.ThrowsExactly<InvalidDataException>(() => TargetApiSnapshot.Read(path11, "net10.0"));
Assert.ThrowsExactly<FileNotFoundException>(() => TargetApiSnapshot.Read(missing, "net10.0"));
```

- [ ] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~PublicApiBaselineContractTests'` 因缺少新读取器失败。不能复制当前程序集冒充第二个目标。
- [ ] **3. 实现双目标输入。** 在任务 3 的构建目标内按当前配置补建库的 `net10.0` 目标，用两个内层构建的 `GetTargetPath` 输出 `$(TargetDir)library-targets.txt`，逐行写目标与绝对路径。验证两路径不同、文件名和程序集名匹配。独立可卸载的 `AssemblyLoadContext` 从指定绝对路径读取，核实 `Location` 和 `TargetFrameworkAttribute` 分别为 `.NETCoreApp,Version=v10.0`、`.NETCoreApp,Version=v11.0`。依赖按构建产物定位，禁止从默认上下文取同名产品替代目标，读完卸载。不把版本、机器路径写入快照。
- [ ] **4. 验证。** 在新输出目录运行 `dotnet test "$G" -c Release`，预期两个目标均匹配 1,318 条批准记录。`git diff --exit-code -- "$G/Contracts/Baselines/public-api.txt"` 无输出。README 说明这是元数据核验，测试仍只在 `net11.0` 运行。
- [ ] **5. 提交。** 使用本阶段提交命令，不包含快照文件。

### Task 6: 取得业务迁移前的覆盖报告

**Files:** 沿用 `Directory.Packages.props` 的固定版本。只在 Governance 引用覆盖工具。新建本地报告校验器和人工缺口记录，原始产物归入已忽略的 `artifacts/`。

```bash
files=($G/$G.csproj $G/packages.lock.json Directory.Build.targets $G/README.md
       $G/Contracts/{OnlineProjectLayoutContractTests,CoverageReportTests}.cs
       $G/Support/CoverageReport.cs)
subject='test: 显式采集库与生成器的仓库总覆盖率'
```

**Interfaces:** 新增 `internal static (long Lines, long HitLines, long Branches, long HitBranches) CoverageReport.Read(Stream cobertura)`。用 `XDocument` 读取 Cobertura，按模块和源文件核实分母。测试传合成 XML，真实报告根据 `TIEBA_COVERAGE_REPORT` 指定的文件做第二次离线校验。

- [ ] **1. 写报告测试。** 合成两个各有两行、两个分支的包，第一包命中 2 行 1 分支，第二包命中 1 行 0 分支。对空分母、缺包、重复包、误纳生成文件和混入测试组件各写反例。

```csharp
// CountsOnlyBothProductModules()
Assert.AreEqual((4L, 3L, 4L, 1L), CoverageReport.Read(bothModules));
Assert.ThrowsExactly<InvalidDataException>(() => CoverageReport.Read(libraryOnly));
Assert.ThrowsExactly<InvalidDataException>(() => CoverageReport.Read(emptyBranches));
Assert.ThrowsExactly<InvalidDataException>(() => CoverageReport.Read(generatedSource));
```

- [ ] **2. 确认失败。** `dotnet test "$G" -c Release --filter 'FullyQualifiedName~CoverageReportTests'` 因校验器缺失失败。用 `dotnet msbuild "$G/$G.csproj" -getItem:PackageReference` 确认基线无实际采集包。
- [ ] **3. 接入。** Governance 使用 `coverlet.msbuild` 和 `PrivateAssets="all"`。移除无条件采集，普通运行默认关闭，显式 `-p:CollectCoverage=true` 保留 `Threshold=100`、`ThresholdType=line,branch`、`ThresholdStat=total`、`IncludeTestAssembly=false`。限定 `[AioTieba4DotNet]*,[ProtoGenerator]*`，避免把平台程序集算入。排除两种大小写的 protobuf、`obj`、`*.g.cs`、`*.g.i.cs` 和 `*.generated.cs`。审查属性及无源文件排除，不能整体删除异步与迭代器对应的手写行。布局测试允许这一个本地私有包，检查其他集中引用不变。
- [ ] **4. 校验分母。** 读取 `packages/package/classes/class/lines/line`，按模块、规范化文件路径、行号去重命中行，忽略同一条记录的重复展示。分支读取 `condition-coverage` 的命中和总数，核对 XML 顶层的四个总计，重复或矛盾的统计应报错。检查两个产品组件都有有效计数并输出各自命中情况。未指定真实文件时仍运行所有合成测试。指定后追加读取，不允许文件不存在时跳过。
- [ ] **5. 生成首份记录。** 先运行 `dotnet restore "$G"`，审查锁文件。再运行下列命令，最后一条是独立的硬门槛检查。目录应为本次新建，不能复用旧报告。

```bash
dotnet restore "$S" --locked-mode
dotnet test "$G" -c Release --no-restore
mkdir -p artifacts
report_dir=$(mktemp -d "$PWD/artifacts/coverage-before.XXXXXXXX")
dotnet test "$G" -c Release --no-build -p:CollectCoverage=true -p:CoverletOutputFormat=cobertura -p:CoverletOutput="$report_dir/"
```

- [ ] **6. 验证报告。** 单独记录门槛的真实退出码和日志。用 `TIEBA_COVERAGE_REPORT="$report_dir/coverage.cobertura.xml" dotnet test "$G" -c Release --no-build --filter 'FullyQualifiedName~CoverageReportTests'` 校验实际文件。核对 PDB 可执行源、异步方法和两个程序集，防止遗漏整类。只有报告有效、普通测试通过且门槛失败可归因于已登记的历史缺口，才可将工具接入本身判为完成。仍按实际值报告全仓失败，禁止软化命令或忽略其他错误。
- [ ] **7. 提交。** 使用本阶段提交命令提交采集工具与说明。用该提交在未改动业务代码的工作区生成可追溯报告，下表单独记录命令和源码版本，确认工具接入前后的产品源码相同。仅在实测后按路径提交本计划的记录。

### 覆盖记录的唯一位置

此表留给获准实施后的实测数据。每个历史缺口单列一行，按业务归属安排后续补测。提交报告摘要时仅暂存本计划的记录更新，不提交原始产物。变更批次不得新增未解释的缺口。

| 提交、SDK、配置、工具版本 | 批次及命令 | 程序集、路径、方法 | 未命中行与分支、所需样例 | 责任模块、后续批次 | 行命中/总数、分支命中/总数、门槛结果 |
| --- | --- | --- | --- | --- | --- |

下一阶段以经验证的双目标快照、完整的离线命令和真实报告为输入。默认测试仍可能还原 NuGet 依赖。无网络环境应预先还原后使用 `--no-restore`。
