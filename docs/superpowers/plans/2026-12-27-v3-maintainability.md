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
| `AdminProtocol(TiebaOperationDispatcher,ForumIdentityResolver)` | — | 24（0） | identityResolver 的边界或空值，核对异常类型与参数名 |
| `AddBawuAsync · MoveNext` | 30–33, 35–37, 39–42, 45–46 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<AddBawuAsync>b__0` | 43–44 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DelBawuAsync · MoveNext` | 51–54, 56–58, 60–63, 66–67 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<DelBawuAsync>b__0` | 64–65 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `AddBawuBlacklistAsync · MoveNext` | 72–74, 76–79, 81–82 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<AddBawuBlacklistAsync>b__0` | 80 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DelBawuBlacklistAsync · MoveNext` | 87–89, 91–94, 96–97 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<DelBawuBlacklistAsync>b__0` | 95 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetBawuBlacklistAsync · MoveNext` | 102–104, 106–109, 111–112 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetBawuBlacklistAsync>b__0` | 110 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetBawuInfoAsync · MoveNext` | 116–117, 119–120, 122–125, 128–129 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetBawuInfoAsync>b__0` | 126 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetBawuInfoAsync>b__1` | 127 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `GetBawuPermAsync · MoveNext` | 134–136, 138–140, 142–145, 147–148 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetBawuPermAsync>b__0` | 146 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SetBawuPermAsync · MoveNext` | 153–155, 157–159, 161–164, 166–167 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<SetBawuPermAsync>b__0` | 165 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetBawuPostLogsAsync · MoveNext` | 172–173, 175–179, 181–184, 187–188 | 175（0–1） | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetBawuPostLogsAsync>b__0` | 185–186 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetBawuUserLogsAsync · MoveNext` | 193–194, 196–200, 202–205, 208–209 | 196（0–1） | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetBawuUserLogsAsync>b__0` | 206–207 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetUnblockAppealsAsync · MoveNext` | 214–217, 219–221, 223–226, 228–229 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetUnblockAppealsAsync>b__0` | 227 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `HandleUnblockAppealsAsync · MoveNext` | 234–236, 238–240, 242–245, 247–248 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<HandleUnblockAppealsAsync>b__0` | 246 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetBlocksAsync · MoveNext` | 253–255, 257–259, 261–264, 266–267 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetBlocksAsync>b__0` | 265 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UnblockAsync · MoveNext` | 299–301, 303–306, 308–309 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<UnblockAsync>b__0` | 307 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UnblockAsync · MoveNext` | 313–314, 316–320 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `AdminProtocol.ValidateForumId(UInt64)` | 325 | 324（0） | fid 的边界或空值，核对异常类型与参数名 |
| `AdminProtocol.ValidateUserId(Int64)` | 342–344 | 342（0–1） | userId 的边界或空值，核对异常类型与参数名 |
| `AdminProtocol.ValidatePageNumber(Int32)` | 354–356 | 354（0–1） | pn 的边界或空值，核对异常类型与参数名 |
| `AdminProtocol.ValidatePageSize(Int32)` | 360–362 | 360（0–1） | rn 的边界或空值，核对异常类型与参数名 |
| `AdminProtocol.ValidateOperationType(Int32,String)` | 366–368 | 366（0–1） | 合法边界及越界输入，核对异常与参数名 |
| `AdminProtocol.ValidateDateRange(Nullable<DateTimeOffset>,Nullable<DateTimeOffset>)` | 372–375 | 372（0–5） | endTime 的边界或空值，核对异常类型与参数名 |
| `AdminProtocol.ValidateAppealIds(IReadOnlyList<Int64>)` | 379–381, 383–386 | 380（0–1），383（2–3） | appealIds 的边界或空值，核对异常类型与参数名 |
| `AdminProtocol.ValidateEnum(TEnum,String)` | 390–392 | 390（0–1） | 合法边界及越界输入，核对异常与参数名 |
| `BawuTypeWireMapper.ToWireValue(BawuType)` | 399–405 | 399（0–3） | bawuType 的边界或空值，核对异常类型与参数名 |
| `BawuTypeWireMapper.TryFromWireValue(String,BawuType&)` | 413–414, 416–417, 419–420, 422–423 | 413（0–3） | 最小业务输入、前置失败与取消，核对调用次序及结果 |

</details>

<details>
<summary>业务编排 · ClientProtocol（8 项）</summary>

`AioTieba4DotNet/Protocols/ClientProtocol.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `InitWebSocketAsync · MoveNext` | 11, 13–16, 18–19 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<InitWebSocketAsync>b__2_0` | 17 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `InitZIdAsync · MoveNext` | 23, 25–28, 34–35 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<InitZIdAsync>b__3_0` | 29–32 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<InitZIdAsync>b__3_1` | 33 | — | 执行回调路径，核对入参、次数和返回结果 |
| `SyncAsync · MoveNext` | 39, 41–44, 49, 51–52 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<SyncAsync>b__4_0` | 45–48 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `<SyncAsync>b__4_1` | 50 | — | 执行回调路径，核对入参、次数和返回结果 |

</details>

<details>
<summary>业务编排 · ForumIdentityResolver（1 项）</summary>

`AioTieba4DotNet/Protocols/ForumIdentityResolver.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumIdentityResolver(TiebaOperationDispatcher,ForumInfoCache)` | — | 12（0） | cache 的边界或空值，核对异常类型与参数名 |

</details>

<details>
<summary>业务编排 · ForumProtocol（76 项）</summary>

`AioTieba4DotNet/Protocols/ForumProtocol.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumProtocol(TiebaOperationDispatcher,ForumIdentityResolver)` | — | 35（0） | identityResolver 的边界或空值，核对异常类型与参数名 |
| `FollowAsync · MoveNext` | 62–63, 65–68, 70–71 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<FollowAsync>b__0` | 69 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `FollowAsync · MoveNext` | 75, 77–78, 80–82 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `UnfollowAsync · MoveNext` | 86–87, 89–92, 94–95 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<UnfollowAsync>b__0` | 93 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UnfollowAsync · MoveNext` | 99, 101–102, 104–106 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `SignAsync · MoveNext` | 110–111, 113–114, 116–119, 121–122 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<SignAsync>b__0` | 120 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SignForumsAsync · MoveNext` | 126, 128–131, 133–134 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<SignForumsAsync>b__12_0` | 132 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SignGrowthAsync · MoveNext` | 138, 140–143, 145–146 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<SignGrowthAsync>b__13_0` | 144 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetFollowForumsAsync · MoveNext` | 166–169, 171–174, 176–177 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetFollowForumsAsync>b__0` | 175 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetSelfFollowForumsAsync · MoveNext` | 182–184, 186–189, 191–192 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetSelfFollowForumsAsync>b__0` | 190 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetSelfFollowForumsV1Async · MoveNext` | 197–199, 201–204, 206–207 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetSelfFollowForumsV1Async>b__0` | 205 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetCidAsync · MoveNext` | 233–234, 236–237 | 230（1） | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `GetImageBytesAsync · MoveNext` | 243–244, 246–249, 251–252 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetImageBytesAsync>b__0` | 250 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetImageAsync · MoveNext` | 256–257, 259–262, 264–265 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetImageAsync>b__0` | 263 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetImageByHashAsync · MoveNext` | 270–273, 275–281, 283–286, 288–289 | 272（0–1），275（2–5） | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetImageByHashAsync>b__0` | 287 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetPortraitAsync · MoveNext` | 294–297, 299–305, 307–311, 313–314 | 296（0–1），299（2–5） | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetPortraitAsync>b__0` | 312 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SearchExactAsync · MoveNext` | 320–325, 327–330, 333–334 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<SearchExactAsync>b__0` | 331–332 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SearchExactAsync · MoveNext` | 340–343 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `GetLastReplyersAsync · MoveNext` | 348–352, 354–357, 362–363 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetLastReplyersAsync>b__0` | 358–359 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetLastReplyersAsync>b__1` | 360–361 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `GetLastReplyersAsync · MoveNext` | 368–371 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `GetMemberUsersAsync · MoveNext` | 376–381, 383–386, 388–389 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetMemberUsersAsync>b__0` | 387 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetMemberUsersAsync · MoveNext` | 394–398, 400–402 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `GetRankForumsAsync · MoveNext` | 407–410, 412–415, 417–418 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetRankForumsAsync>b__0` | 416 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetRankForumsAsync · MoveNext` | 423–426 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `GetRecomStatusAsync · MoveNext` | 430–433, 435–437 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `GetRecomStatusAsync · MoveNext` | 441–442, 444–447, 449–450 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetRecomStatusAsync>b__0` | 448 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetSquareForumsAsync · MoveNext` | 455–458, 460–463, 468–469 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetSquareForumsAsync>b__0` | 464–465 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetSquareForumsAsync>b__1` | 466–467 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `GetStatisticsAsync · MoveNext` | 473–476, 478–480 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `GetStatisticsAsync · MoveNext` | 484–485, 487–490, 492–493 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetStatisticsAsync>b__0` | 491 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetForumLevelAsync · MoveNext` | 497–500, 502–504 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `GetForumLevelAsync · MoveNext` | 508–510, 512–515, 517–518 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetForumLevelAsync>b__0` | 516 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetRoomListByFidAsync · MoveNext` | 522–523, 525–528, 530–531 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetRoomListByFidAsync>b__0` | 529 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DislikeAsync · MoveNext` | 535–536, 538–541, 543–544 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<DislikeAsync>b__0` | 542 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DislikeAsync · MoveNext` | 548, 550–551, 553–555 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `UndislikeAsync · MoveNext` | 559–560, 562–565, 567–568 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<UndislikeAsync>b__0` | 566 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UndislikeAsync · MoveNext` | 572, 574–575, 577–579 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `GetDislikeForumsAsync · MoveNext` | 584–586, 588–591, 594–595 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetDislikeForumsAsync>b__0` | 592 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetDislikeForumsAsync>b__1` | 593 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `ForumProtocol.ValidateForumId(UInt64)` | 599–601 | 599（0–1） | fid 的边界或空值，核对异常类型与参数名 |
| `ForumProtocol.ValidateUserId(Int64)` | 611–613 | 611（0–1） | userId 的边界或空值，核对异常类型与参数名 |
| `ForumProtocol.ValidatePageNumber(Int32)` | 617–619 | 617（0–1） | pn 的边界或空值，核对异常类型与参数名 |
| `ForumProtocol.ValidatePageSize(Int32)` | 623–625 | 623（0–1） | rn 的边界或空值，核对异常类型与参数名 |
| `ForumProtocol.ValidatePageSize(Int32,Int32)` | 629–631 | 629（0–3） | rn 的边界或空值，核对异常类型与参数名 |
| `ForumProtocol.ValidateRequiredText(String,String)` | 635–637 | 635（0–1） | 合法边界及越界输入，核对异常与参数名 |
| `ForumProtocol.ValidateEnum(TEnum,String)` | 641–643 | 641（0–1） | 合法边界及越界输入，核对异常与参数名 |
| `ForumProtocol.ValidateImageUri(String)` | 647–649, 651 | 647（0–5） | 合法边界及越界输入，核对异常与参数名 |
| `ForumProtocol.EnsureStokenAvailable(String)` | 656–660 | 657（0–1） | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `EnsureSelfInfoBootstrapAsync · MoveNext` | 664–669, 673, 675–680, 684–685 | — | 本地调度成功、失败和取消，核对回传与副作用 |
| `<EnsureSelfInfoBootstrapAsync>b__55_0 · MoveNext` | 670–672 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `<EnsureSelfInfoBootstrapAsync>b__55_1 · MoveNext` | 681–683 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |

</details>

<details>
<summary>业务编排 · IForumProtocol（22 项）</summary>

`AioTieba4DotNet/Protocols/IForumProtocol.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `IForumProtocol.GetCidAsync(String,String,CT)` | 41 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetCidAsync(UInt64,String,CT)` | 46 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetImageBytesAsync(String,CT)` | 51 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetImageAsync(String,CT)` | 56 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetImageByHashAsync(String,ForumImageSize,CT)` | 62 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetPortraitAsync(String,ForumImageSize,CT)` | 68 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.SearchExactAsync(String,String,Int32,Int32,ForumSearchType,Boolean,CT)` | 75 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.SearchExactAsync(UInt64,String,Int32,Int32,ForumSearchType,Boolean,CT)` | 82 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetLastReplyersAsync(String,Int32,Int32,ThreadSortType,Boolean,CT)` | 88 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetLastReplyersAsync(UInt64,Int32,Int32,ThreadSortType,Boolean,CT)` | 94 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetMemberUsersAsync(String,Int32,CT)` | 99 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetMemberUsersAsync(UInt64,Int32,CT)` | 104 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetRankForumsAsync(String,Int32,ForumRankType,CT)` | 110 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetRankForumsAsync(UInt64,Int32,ForumRankType,CT)` | 116 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetRoomListByFidAsync(UInt64,CT)` | 121 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetRecomStatusAsync(String,CT)` | 126 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetRecomStatusAsync(UInt64,CT)` | 131 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetSquareForumsAsync(String,Int32,Int32,CT)` | 137 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetStatisticsAsync(String,CT)` | 142 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetStatisticsAsync(UInt64,CT)` | 147 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetForumLevelAsync(String,CT)` | 152 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `IForumProtocol.GetForumLevelAsync(UInt64,CT)` | 157 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |

</details>

<details>
<summary>业务编排 · MessageCursorStore（12 项）</summary>

`AioTieba4DotNet/Protocols/MessageCursorStore.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `MessageCursorStore.PrivateGroupId (get)` | 11 | — | 缺省与非零标识，核对来源和转换 |
| `EnsureInitializedAsync · MoveNext` | 17, 20–22, 25, 27 | 20（0–1） | 同客户端重复读取和失败重试，核对游标推进 |
| `MessageCursorStore.Initialize(IReadOnlyList<WsMsgGroupInfo>)` | 31, 33–34, 37–38 | 31（2–3），34（0–1） | 同客户端重复读取和失败重试，核对游标推进 |
| `MessageCursorStore.GetKnownGroupIds()` | 42 | — | 同客户端重复读取和失败重试，核对游标推进 |
| `MessageCursorStore.GetLastMessageId(Int64)` | 47 | 47（0–1） | 同客户端重复读取和失败重试，核对游标推进 |
| `MessageCursorStore.GetRecordId()` | 52–54, 56 | 52（0–1） | 同客户端重复读取和失败重试，核对游标推进 |
| `MessageCursorStore.Update(Int64,Int64)` | 61, 63, 65–66, 69–70 | 61（0–3），63（4–5） | 同客户端重复读取和失败重试，核对游标推进 |
| `MessageCursorStore.Update(WsMsgGroups)` | 74, 76–77, 79 | 74（2–3），76（0–1） | 同客户端重复读取和失败重试，核对游标推进 |
| `MessageCursorStore(Int64,Int64)` | 81 | — | 同客户端重复读取和失败重试，核对游标推进 |
| `MessageCursorStore.LastMessageId (get)` | 83 | — | 缺省与非零标识，核对来源和转换 |
| `MessageCursorStore.CurrentMessageId (get)` | 85 | — | 缺省与非零标识，核对来源和转换 |
| `MessageCursorStore.Update(Int64)` | 89–91 | — | 同客户端重复读取和失败重试，核对游标推进 |

</details>

<details>
<summary>业务编排 · MessagesProtocol（31 项）</summary>

`AioTieba4DotNet/Protocols/MessagesProtocol.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `MessagesProtocol(TiebaOperationDispatcher,IUserProtocol,SendChatroomMessageHandler)` | — | 34（1） | 分别提供缺失值与显式值，核对默认行为或异常 |
| `GetAtsAsync · MoveNext` | 39–40, 42–45, 47–48 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetAtsAsync>b__0` | 46 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetRepliesAsync · MoveNext` | 52–53, 55–58, 61–62 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetRepliesAsync>b__0` | 59 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetRepliesAsync>b__1` | 60 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `GetGroupMessagesAsync · MoveNext` | 66–67, 69–72, 74–75 | 71（0–1） | 预取消及有效输入，对比前置查询和发送次数 |
| `GetGroupMessagesAsync · MoveNext` | 80–82, 84–86 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `SendMessageAsync · MoveNext` | 90–92, 94, 96–100, 102, 104–105, 107–108 | 104（0–1） | 预取消及有效输入，对比前置查询和发送次数 |
| `<SendMessageAsync>b__0` | 101 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `SendMessageAsync · MoveNext` | 113–115, 117–120, 122–123 | 118（0–1） | 预取消及有效输入，对比前置查询和发送次数 |
| `SendChatroomMessageAsync · MoveNext` | 128–132, 134–139, 145, 151–152, 156–157 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<SendChatroomMessageAsync>b__0 · MoveNext` | 140–144, 146–150, 153–155 | 144（0–3） | 本人资料缺失与已就绪，核对后续调用和状态 |
| `SetMessageReadAsync · MoveNext` | 161–164, 166–167, 169, 171–174, 176–180, 182–183 | 163（0–1），172（2–3） | 预取消及有效输入，对比前置查询和发送次数 |
| `<SetMessageReadAsync>b__0` | 181 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `MessagesProtocol.DefaultSendChatroomMessageAsync(Account,UserInfo,ForumLevelInfo,Int64,UInt64,String,IReadOnlyList<ChatroomMention>,Int32,CT)` | 198–199 | — | 合成消息和查询替身，核对前置顺序、失败及游标 |
| `EnsureCursorStoreInitializedAsync · MoveNext` | 204, 212–213 | — | 合成消息和查询替身，核对前置顺序、失败及游标 |
| `<EnsureCursorStoreInitializedAsync>b__15_0 · MoveNext` | 205–211 | — | 本地调度成功、失败和取消，核对回传与副作用 |
| `GetGroupMessagesCoreAsync · MoveNext` | 218–223, 225, 227–229 | — | 本地调度成功、失败和取消，核对回传与副作用 |
| `<GetGroupMessagesCoreAsync>b__0` | 224 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `ResolveChatroomMentionsAsync · MoveNext` | 234–235, 237–238, 240–242, 245–246 | 234（0–3），238（4–5） | 合成消息和查询替身，核对前置顺序、失败及游标 |
| `LoadMentionProfileAsync · MoveNext` | 250–252, 254–255 | 251（0–3） | 合成消息和查询替身，核对前置顺序、失败及游标 |
| `MessagesProtocol.ValidateUserId(Int64)` | 259–261 | 259（0–1） | userId 的边界或空值，核对异常类型与参数名 |
| `MessagesProtocol.ValidatePageNumber(Int32)` | 265–267 | 265（0–1） | pn 的边界或空值，核对异常类型与参数名 |
| `MessagesProtocol.ValidateGroupIds(IReadOnlyList<Int64>)` | 271–273, 275–277 | 272（0–1），275（2–3） | groupIds 的边界或空值，核对异常类型与参数名 |
| `MessagesProtocol.ValidateAtUserIds(IReadOnlyList<Int64>)` | 281–285 | 281（0–1），282（2–3） | atUserIds 的边界或空值，核对异常类型与参数名 |
| `MessagesProtocol.ValidateForumId(UInt64)` | 289–291 | 289（0–1） | forumId 的边界或空值，核对异常类型与参数名 |
| `MessagesProtocol.ValidateChatroomId(Int64)` | 295–297 | 295（0–1） | chatroomId 的边界或空值，核对异常类型与参数名 |
| `MessagesProtocol.ValidateGetType(Int32)` | 301–303 | 301（0–1） | getType 的边界或空值，核对异常类型与参数名 |
| `MessagesProtocol.ValidateMessageId(Int64)` | 307–309 | 307（0–1） | messageId 的边界或空值，核对异常类型与参数名 |
| `MessagesProtocol.ValidateRequiredText(String,String,String)` | 313–315 | 313（0–1） | 合法边界及越界输入，核对异常与参数名 |

</details>

<details>
<summary>业务编排 · ThreadProtocol（55 项）</summary>

`AioTieba4DotNet/Protocols/ThreadProtocol.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetThreadsAsync · MoveNext` | 31, 33–36, 41–42 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetThreadsAsync>b__0` | 37–38 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetThreadsAsync>b__1` | 39–40 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `GetThreadsAsync · MoveNext` | 47–50 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `GetPostsAsync · MoveNext` | 55, 57–60, 67–68 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetPostsAsync>b__0` | 61–63 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetPostsAsync>b__1` | 64–66 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `GetCommentsAsync · MoveNext` | 73, 75–78, 83–84 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetCommentsAsync>b__0` | 79–80 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetCommentsAsync>b__1` | 81–82 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `GetRecoversAsync · MoveNext` | 89–93, 95–96, 98–100 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `GetRecoversAsync · MoveNext` | 105–109, 111–114, 116–117 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetRecoversAsync>b__0` | 115 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetRecoverInfoAsync · MoveNext` | 122–124, 126–127, 129–131 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `GetRecoverInfoAsync · MoveNext` | 136–138, 140–143, 145–146 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetRecoverInfoAsync>b__0` | 144 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetTabMapAsync · MoveNext` | 150–151, 153–156, 159–160 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetTabMapAsync>b__0` | 157 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetTabMapAsync>b__1` | 158 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `GetTabMapAsync · MoveNext` | 164–165, 167–168, 170–172 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `AgreeAsync · MoveNext` | 177, 179–182, 185–186 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<AgreeAsync>b__0` | 183–184 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `AddPostAsync · MoveNext` | 191, 193–195, 197–201, 206–207 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `<AddPostAsync>b__0` | 202–203 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<AddPostAsync>b__1` | 204–205 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `DelThreadAsync · MoveNext` | 211, 213–214, 216–220, 222–223 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `<DelThreadAsync>b__0` | 221 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DelPostAsync · MoveNext` | 228, 230–231, 233–237, 239–240 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `<DelPostAsync>b__0` | 238 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DelThreadsAsync · MoveNext` | 245–246, 248–249, 251–255, 257–258 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `<DelThreadsAsync>b__0` | 256 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `DelPostsAsync · MoveNext` | 263–264, 266–267, 269–273, 275–276 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `<DelPostsAsync>b__0` | 274 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UngoodAsync · MoveNext` | 299, 301–302, 304–308, 310–311 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `<UngoodAsync>b__0` | 309 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `TopAsync · MoveNext` | 315, 317–318, 320–324, 326–327 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `<TopAsync>b__0` | 325 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UntopAsync · MoveNext` | 332, 334–335, 337–341, 343–344 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `<UntopAsync>b__0` | 342 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `MoveAsync · MoveNext` | 349, 351–352, 354–355, 357–361, 363–364 | 351（0–1） | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `<MoveAsync>b__0` | 362 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `RecommendAsync · MoveNext` | 368, 370–371, 373–377, 379–380 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `<RecommendAsync>b__0` | 378 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `RecoverAsync · MoveNext` | 385–386, 388–389, 391–395, 397–398 | — | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `<RecoverAsync>b__0` | 396 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SetThreadPrivacyAsync · MoveNext` | 403, 405–406, 408–409, 411–412, 414–418, 420–421 | 405（0–1），408（2–3） | 按名称和标识分别调用，核对资源解析、短路与顺序 |
| `<SetThreadPrivacyAsync>b__0` | 419 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `ThreadProtocol.ValidateBatchIds(String,IReadOnlyList<Int64>)` | 425–427, 429–431, 433–435 | 426（0–1），429（2–3），433（4–5） | ids 的边界或空值，核对异常类型与参数名 |
| `ThreadProtocol.ValidateRecoverTarget(Int64,Int64)` | 439–440, 442–444 | 439（0–3），442（4–7） | 合法边界及越界输入，核对异常与参数名 |
| `ThreadProtocol.ValidateRecoverInfoTarget(Int64,Int64)` | 448–449, 451–453 | 448（0–1），451（2–3） | tid、pid 的边界或空值，核对异常类型与参数名 |
| `ThreadProtocol.ValidateForumId(UInt64)` | 457–459 | 457（0–1） | fid 的边界或空值，核对异常类型与参数名 |
| `ThreadProtocol.ValidateRequiredText(String,String)` | 463–465 | 463（0–1） | 合法边界及越界输入，核对异常与参数名 |
| `ThreadProtocol.ValidatePageNumber(Int32,String)` | 469–471 | 469（0–1） | 合法边界及越界输入，核对异常与参数名 |
| `ThreadProtocol.ValidatePageSize(Int32,String,Int32)` | 475–476, 478–481 | 475（0–1），478（2–3） | 合法边界及越界输入，核对异常与参数名 |
| `ThreadProtocol.ValidateOptionalUserId(Nullable<Int64>)` | 485–487 | 485（0–3） | userId 的边界或空值，核对异常类型与参数名 |

</details>

<details>
<summary>业务编排 · UserProtocol（71 项）</summary>

`AioTieba4DotNet/Protocols/UserProtocol.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetTbsAsync · MoveNext` | 38, 40–43, 45–46 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetTbsAsync>b__3_0` | 44 | — | 执行回调路径，核对入参、次数和返回结果 |
| `GetUserInfoAppAsync · MoveNext` | 50, 52–55, 58–59 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetUserInfoAppAsync>b__0` | 56 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetUserInfoAppAsync>b__1` | 57 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `GetProfileAsync · MoveNext` | 63, 65–68, 71–72 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetProfileAsync>b__0` | 69 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetProfileAsync>b__1` | 70 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `GetProfileAsync · MoveNext` | 77, 79–82, 85–86 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetProfileAsync>b__0` | 83 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetProfileAsync>b__1` | 84 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `FollowAsync · MoveNext` | 90, 92–95, 97–98 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<FollowAsync>b__0` | 96 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `UnfollowAsync · MoveNext` | 102, 104–107, 109–110 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<UnfollowAsync>b__0` | 108 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetFollowsAsync · MoveNext` | 114–116, 118–121, 123–124 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetFollowsAsync>b__0` | 122 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetFansAsync · MoveNext` | 128–130, 132–135, 137–138 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetFansAsync>b__0` | 136 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetPanelInfoAsync · MoveNext` | 143, 145–148, 150–151 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetPanelInfoAsync>b__0` | 149 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetUserInfoJsonAsync · MoveNext` | 156, 158–161, 163–164 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetUserInfoJsonAsync>b__0` | 162 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetSelfInfoAsync · MoveNext` | 168, 170–171, 173–174 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `GetSelfInfoInitNicknameAsync · MoveNext` | 178, 180–183, 185–186 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetSelfInfoInitNicknameAsync>b__14_0` | 184 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetSelfInfoMoIndexAsync · MoveNext` | 190, 192–195, 197–198 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetSelfInfoMoIndexAsync>b__15_0` | 196 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `LoginAsync · MoveNext` | 202, 204–209, 214–215 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<LoginAsync>b__16_0 · MoveNext` | 210–212 | — | 最小业务输入、前置失败与取消，核对调用次序及结果 |
| `<LoginAsync>b__16_1` | 213 | — | 执行回调路径，核对入参、次数和返回结果 |
| `GetBlacklistAsync · MoveNext` | 219, 221–224, 226–227 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetBlacklistAsync>b__17_0` | 225 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetBlacklistOldAsync · MoveNext` | 232–234, 236–239, 242–243 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetBlacklistOldAsync>b__0` | 240 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetBlacklistOldAsync>b__1` | 241 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `SetBlacklistAsync · MoveNext` | 248–249, 251–254, 256–257 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<SetBlacklistAsync>b__0` | 255 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `AddBlacklistOldAsync · MoveNext` | 261–262, 264–267, 269–270 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<AddBlacklistOldAsync>b__0` | 268 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `RemoveBlacklistOldAsync · MoveNext` | 274–275, 277–280, 282–283 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<RemoveBlacklistOldAsync>b__0` | 281 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `RemoveFanAsync · MoveNext` | 287–288, 290–293, 295–296 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<RemoveFanAsync>b__0` | 294 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetUserInfoWebAsync · MoveNext` | 301–302, 304–307, 309–310 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetUserInfoWebAsync>b__0` | 308 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetRankUsersAsync · MoveNext` | 344–346, 348–351, 353–354 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetRankUsersAsync>b__0` | 352 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetHomepageAsync · MoveNext` | 358–360, 362–365, 368–369 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetHomepageAsync>b__0` | 366 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetHomepageAsync>b__1` | 367 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `SetNicknameAsync · MoveNext` | 373–374, 376–379, 381–382 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<SetNicknameAsync>b__0` | 380 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `SetProfileAsync · MoveNext` | 387–389, 391–394, 396–397 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<SetProfileAsync>b__0` | 395 | — | 触发 HTTP 委托，核对调用参数和取消令牌 |
| `GetUserByTiebaUidAsync · MoveNext` | 402–403, 405–408, 411–412 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetUserByTiebaUidAsync>b__0` | 409 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetUserByTiebaUidAsync>b__1` | 410 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `GetPostsAsync · MoveNext` | 417, 419–422, 425–426 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetPostsAsync>b__0` | 423–424 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `GetThreadsAsync · MoveNext` | 431, 433–436, 441–442 | — | 预取消及有效输入，对比前置查询和发送次数 |
| `<GetThreadsAsync>b__0` | 437–438 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `<GetThreadsAsync>b__1` | 439–440 | — | 触发 WebSocket 委托，核对传入参数和令牌 |
| `UserProtocol.ValidateUserId(Int64)` | 446–448 | 446（0–1） | userId 的边界或空值，核对异常类型与参数名 |
| `UserProtocol.ValidatePageNumber(Int32)` | 452–454 | 452（0–1） | pn 的边界或空值，核对异常类型与参数名 |
| `UserProtocol.ValidatePageSize(Int32)` | 458–460 | 458（0–1） | rn 的边界或空值，核对异常类型与参数名 |
| `UserProtocol.ValidateForumId(UInt64)` | 465 | 464（0） | fid 的边界或空值，核对异常类型与参数名 |
| `UserProtocol.ValidateTiebaUid(Int64)` | 470–472 | 470（0–1） | tiebaUid 的边界或空值，核对异常类型与参数名 |
| `UserProtocol.ValidateGender(Gender)` | 476–479 | 476（0–3） | gender 的边界或空值，核对异常类型与参数名 |
| `UserProtocol.ValidateRequiredText(String,String,String)` | 484 | 483（0） | 合法边界及越界输入，核对异常与参数名 |
| `UserProtocol.MergeSelfInfo(UserInfo,UserInfo)` | 489–504 | 489（0–1） | 最小业务输入、前置失败与取消，核对调用次序及结果 |

</details>

<details>
<summary>传输 · Chatrooms（27 项）</summary>

`AioTieba4DotNet/Transport/Chatrooms/BlcpChatroomSender.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlcpChatroomSender 静态初始化` | 32, 34–35 | — | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `SendMessageAsync · MoveNext` | 44–46, 48–50, 52–57, 59–65 | 48（0–1），52（2–3） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `GenerateLcmTokenAsync · MoveNext` | 69–73, 75–91, 93–99 | 98（0–3） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `PerformHandshakeAsync · MoveNext` | 104–125, 127–134 | 131（0–3） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `PerformLoginAsync · MoveNext` | 139–157, 159, 161–189, 191–192, 194–198 | 139（0–1），195（2–7） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `SendChatroomPayloadAsync · MoveNext` | 207–211 | 210（0–1） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `BlcpChatroomSender.BuildChatroomRequestData(Account,UserInfo,ForumLevelInfo,BlcpChatroomSender/LoginPayload,Int64,UInt64,String,IReadOnlyList<ChatroomMention>,Int32)` | 217–219, 221–238, 240–242, 244–257, 259–260, 262, 264–287 | 218（0–1），240（2–3），244（4–5），259（6–9），264（10–13） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `SendJsonRpcAsync · MoveNext` | 297–301, 303–307, 309–313, 315–316 | 299（0–1），300（2–3），301（4–5），305（6–13），307（14–15），311（16–21） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `WriteFrameAsync · MoveNext` | 321–332 | — | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `ReadFrameAsync · MoveNext` | 337–340, 342–347, 349–353, 355–356, 358–359 | 339（0–7），346（8–11），355（12–13） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `ReadExactAsync · MoveNext` | 363–364, 366–369, 371 | 364（2–3），367（0–1） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `BlcpChatroomSender.BuildRpcBody(Int64,Int64,Int64,Int32)` | 375–382, 384–387, 389 | — | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `BlcpChatroomSender.BuildAtData(IReadOnlyList<ChatroomMention>)` | 394–403, 405 | 395（0–1） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `BlcpChatroomSender.BuildMainData(Int32,Boolean,Int32,UInt64,String,String)` | 410–425, 427–440, 442, 444–445, 448–476, 478 | 411（0–1），442（2–3） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `BlcpChatroomSender.GetBdukFromUserId(String)` | 483–491 | — | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `BlcpChatroomSender.GetMsgKey(String)` | 495–498 | — | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `BlcpChatroomSender.CreateCorrelationId()` | 503 | — | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `BlcpChatroomSender.ComputeMd5Hex(String)` | 511–512 | — | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `BlcpChatroomSender.DecompressGzip(Byte[])` | 517–522 | — | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `BlcpChatroomSender.TriggerId (get)` | 524 | — | 缺省与非零标识，核对来源和转换 |
| `ChatroomMention.UserId (get)` | 527 | — | 缺省与非零标识，核对来源和转换 |
| `EnuidCodec 静态初始化` | 531, 533–534 | — | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `EnuidCodec.Encode(String)` | 538–543 | — | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `EnuidCodec.EncodeInPlace(Byte[],Int32,Int32)` | 548, 550–554, 556–557, 559–560, 563–564, 566–568, 571–573 | 548（0–1），557（2–3），563（4–5），564（6–7） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `EnuidCodec.BuildTable(Int32,Boolean)` | 578–585, 587, 589–590, 592–593, 596 | 587（0–1），589（2–3），592（4–5） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `EnuidCodec.XorWords(Int32[],Byte[],Int32)` | 601–603, 605–608, 611, 613–616, 618 | 603（0–1），611（2–3），615（4–5） | 固定样例与分段内存流，核对内容、读写边界及异常 |
| `EnuidCodec.EncodeTriplet(Byte[],ReadOnlySpan<Byte>,Byte[],Int32)` | 622–629 | — | 固定样例与分段内存流，核对内容、读写边界及异常 |

</details>

<details>
<summary>传输 · Http（20 项）</summary>

`AioTieba4DotNet/Transport/Http/HttpCore.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `HttpCore.Dispose()` | — | 32（0） | 正常结束、失败与重复释放，核对资源归属 |
| `HttpCore.Sign(List<KeyValuePair<String,String>>)` | 99 | — | 本地处理器与可控取消，核对请求、错误映射与资源释放 |

`AioTieba4DotNet/Transport/Http/TiebaHttpErrorNormalizer.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaHttpErrorNormalizer.Normalize(Exception,TiebaHttpRequestKind,Uri,Boolean,CT)` | — | 11（4） | 本地处理器与可控取消，核对请求、错误映射与资源释放 |

`AioTieba4DotNet/Transport/Http/TiebaHttpExecutionPolicy.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaHttpExecutionPolicy.Default (get)` | 7 | — | 本地处理器与可控取消，核对请求、错误映射与资源释放 |
| `SendAsync · MoveNext` | 59–61, 67, 71, 73–75, 78–79, 81, 85, 87–89, 92–93, 101–103, 111–112 | 39（1），43（16），57（4），71（6–7），85（8–9），97（13），99（14） | 本地处理器与可控取消，核对请求、错误映射与资源释放 |
| `TiebaHttpExecutionPolicy.ShouldRetry(Exception,Int32,Int32,Boolean,CT)` | 119–120 | 118（0, 3），119（4–7） | 本地处理器与可控取消，核对请求、错误映射与资源释放 |

`AioTieba4DotNet/Transport/Http/TiebaHttpParityHandler.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaHttpParityHandler.SendAsync(HttpRequestMessage,CT)` | 23–24 | — | 本地处理器与可控取消，核对请求、错误映射与资源释放 |
| `TiebaHttpParityHandler.Normalize(HttpRequestMessage)` | 29, 31–33, 35–36, 41–42, 44–46, 49–52, 54, 57 | 32（0–1），35（2–3），36（4–8） | 本地处理器与可控取消，核对请求、错误映射与资源释放 |
| `TiebaHttpParityHandler.InferRequestKind(HttpRequestMessage)` | 61–63, 65, 67–69, 72, 74–76, 79 | 62（0–1），65（2–3），67（4–5），72（6–7），74（8–9） | 本地处理器与可控取消，核对请求、错误映射与资源释放 |
| `TiebaHttpParityHandler.NormalizeCustomRequest(HttpRequestMessage,Account)` | 84–86, 88, 90–91, 94–95, 97–100 | 85（0–1），88（2–3），94（4–5） | 本地处理器与可控取消，核对请求、错误映射与资源释放 |
| `TiebaHttpParityHandler.ApplyAppHeaders(HttpRequestMessage)` | 104–105, 107–108, 110–112 | — | 本地处理器与可控取消，核对请求、错误映射与资源释放 |
| `TiebaHttpParityHandler.ApplyWebHeaders(HttpRequestMessage)` | 116, 118–120, 122, 124–126 | — | 本地处理器与可控取消，核对请求、错误映射与资源释放 |
| `TiebaHttpParityHandler.ApplyWebCookies(HttpRequestMessage,Account)` | 130–131, 133–134, 136–137, 139–140, 142–144, 146–147, 149–151 | 130（0–3），133（4–5），136（6–9），139（10–11），143（12–13），146（14–15），149（16–17） | 本地处理器与可控取消，核对请求、错误映射与资源释放 |
| `TiebaHttpParityHandler.NormalizeImageReferer(HttpRequestMessage)` | 155–157, 159–161, 163–164, 166–167, 169–171, 173 | 156（0–3），159（4–5），160（6–9），163（10–11），166（12–15） | 本地处理器与可控取消，核对请求、错误映射与资源释放 |
| `TiebaHttpParityHandler.ApplyUserAgent(HttpRequestMessage)` | 177–179 | — | 本地处理器与可控取消，核对请求、错误映射与资源释放 |
| `TiebaHttpParityHandler.IsImageHost(String)` | 183–184 | 183（0–1） | 本地处理器与可控取消，核对请求、错误映射与资源释放 |
| `TiebaHttpParityHandler.IsWebHost(String)` | 189–190 | 189（0–1） | 本地处理器与可控取消，核对请求、错误映射与资源释放 |

`AioTieba4DotNet/Transport/Http/TiebaHttpRequestFactory.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `CreateMessageAsync · MoveNext` | 18 | 12（0） | 本地处理器与可控取消，核对请求、错误映射与资源释放 |

`AioTieba4DotNet/Transport/Http/TiebaHttpRequestMetadata.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaHttpRequestMetadata.TryGetRequestKind(HttpRequestMessage)` | 21, 23–25 | 23（0–1） | request 的边界或空值，核对异常类型与参数名 |
| `TiebaHttpRequestMetadata.TryGetAccount(HttpRequestMessage)` | 30, 32–34 | 32（0–1） | request 的边界或空值，核对异常类型与参数名 |

</details>

<details>
<summary>传输 · WebSockets（65 项）</summary>

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketConnection.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ClientWebSocketConnectionFactory.CreateConnection()` | 27 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `ClientWebSocketConnection(TiebaWebSocketOptions)` | 31, 33–34 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `ClientWebSocketConnection.State (get)` | 36 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `ConnectAsync · MoveNext` | 40–44, 46–47 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `SendAsync · MoveNext` | 51, 54–55, 58, 60 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `ReceiveAsync · MoveNext` | 64, 68–70, 72–73, 76–77, 79–80 | 70（0–1），77（2–3） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `CloseAsync · MoveNext` | 85–87 | 85（0–3） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `ClientWebSocketConnection.Dispose()` | 91–93 | — | 正常结束、失败与重复释放，核对资源归属 |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketConnectionContext.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaWebSocketConnectionContext(ITiebaWebSocketConnection,CTSource)` | 5–7 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketConnectionContext.Connection (get)` | 12 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketConnectionContext.LifetimeSource (get)` | 14 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketConnectionContext.CancellationToken (get)` | 16 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketConnectionContext.Router (get)` | 18 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketConnectionContext.ListenTask (get)` | 20 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketConnectionContext.HeartbeatTask (get)` | 22 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketConnectionContext.IsOpen (get)` | 24 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketConnectionContext.Dispose()` | 28–30 | — | 正常结束、失败与重复释放，核对资源归属 |
| `TiebaWebSocketConnectionContext.TryBeginShutdown()` | 34 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketDelayStrategy.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SystemTiebaWebSocketDelayStrategy.DelayAsync(TimeSpan,CT)` | 14 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketEngine.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaWebSocketEngine.Dispose()` | 38, 40–41, 43–47 | 29（0），36（2），40（4–5） | 正常结束、失败与重复释放，核对资源归属 |
| `ConnectAsync · MoveNext` | 53–54, 56, 59–60, 62–64, 66–68, 71, 73 | 53（0–1），54（2–3），60（4–5），62（6–7） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `SendAsync · MoveNext` | 77–79, 83–85, 87, 89, 91–93, 95, 97–99, 101, 103–105, 107, 109–111, 113 | 78（0–5），107（6–10） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `SendAsync · MoveNext` | 118–120 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `ListenAsync · MoveNext` | 125–128 | 126（0–1） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `CloseAsync · MoveNext` | 132–133, 135–136 | 133（0–1） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `EnsureConnectedAsync · MoveNext` | 140–142, 144–146 | 140（0–1），142（2–3） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `OpenConnectionAsync · MoveNext` | 150–152, 156, 159, 161–162, 166, 168, 170–173, 175–176, 178, 180–181, 183, 185–186, 188, 190–191, 193, 195–196, 198, 200–201, 203, 205–206, 208, 210–211, 213 | 159（0–1），208（2–11） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `<OpenConnectionAsync>b__0` | 157 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `<OpenConnectionAsync>b__1` | 165 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `SendTrackedAsync · MoveNext` | 218, 220–223, 228–229, 231, 233–234, 236, 238–240, 242, 244–246, 248, 250–252, 254, 256–258, 260 | 254（0–4） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `<SendTrackedAsync>b__0` | 224 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `ListenLoopAsync · MoveNext` | 266, 268–269, 271–275, 278–284, 286–287, 289–290, 292, 294, 296–300, 302–306, 308–312, 314–318, 320–324, 326–330, 332–336, 338–340, 342 | 266（4–5），269（0–1），286（2–3），336（6–14） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `HeartbeatLoopAsync · MoveNext` | 348, 350–352, 354–355, 357, 359, 361–365, 367–371, 373–377, 379–381, 383 | 348（0–1），377（2–6） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `ShutdownConnectionAsync · MoveNext` | 389, 391–392, 394, 398–402, 404, 406, 408–410, 412–414, 416–418, 420–421, 423–428, 430, 432, 436–437, 440, 442–443 | 389（0–1），398（2–3），399（4–5），430（6–7），442（8–9） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketEngine.ObserveBackgroundTaskAsync(Task,CT,Boolean)` | 448, 452–453, 455, 457, 459, 461, 463, 465, 467, 469, 471, 473, 475, 477, 479, 481, 483, 485, 487, 489, 491, 493, 495, 497, 499 | 448（0–3） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `HandleConnectionFailureAsync · MoveNext` | 508–512 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `HandleUnavailableConnectionAsync · MoveNext` | 519–521 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketEngine.CombineFailures(Exception,Exception)` | 525–530 | 525（0–1），528（2–3） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketEngine.CreateConnectionLostException(String,Exception)` | 536–537 | 536（0–1） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketEngine.TryGetOpenConnection(TiebaWebSocketConnectionContext&)` | 542, 544–545, 547 | 545（0–1） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketEngine.SetCurrentConnection(TiebaWebSocketConnectionContext)` | 560, 562–564 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketEngine.ClearCurrentConnection(TiebaWebSocketConnectionContext)` | 568, 570–572 | 570（0–1） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketEngine.ThrowIfDisposed()` | 576–577 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketExceptions.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaWebSocketConnectionLostException(String,Exception)` | 7 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketFrameCodec.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaWebSocketFrameCodec.Pack(Byte[],Int32,Int32,Account,Boolean)` | 16–18, 20–21, 24–29 | 18（0–3） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketFrameCodec.Parse(Byte[],Account)` | 38–39, 41–43, 45–47, 49, 51–55, 58 | 38（0–1），46（2–5），49（6–7） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketHandshakeBuilder.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaWebSocketHandshakeBuilder.Pack(Account)` | 21–29, 31–33, 35–36, 38–49, 51–55, 57–58 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketHandshakeBuilder.EncryptTiebaHandshakeSecret(RSA,Byte[])` | 65 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |

`AioTieba4DotNet/Transport/WebSockets/TiebaWebSocketMessageRouter.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaWebSocketMessageRouter()` | 9–10 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketMessageRouter.RegisterPending(Int32)` | 14–16, 18 | 15（0–1） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketMessageRouter.CancelPending(Int32,CT)` | 23–24 | 23（0–1） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketMessageRouter.TryRemovePending(Int32,TaskCompletionSource<WSRes>&)` | 28 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketMessageRouter.TryCompletePending(WSRes)` | 33–34, 36–37 | 33（0–1），34（2–3） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketMessageRouter.PublishAsync(WSRes,CT)` | 42 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketMessageRouter.FailPending(Exception)` | 47–50 | 47（2–3），48（0–1） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `TiebaWebSocketMessageRouter.Complete(Exception)` | 54–55 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `ListenAsync · MoveNext` | 60, 62, 64, 68–69 | 60（2–3），62（0–1） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |

`AioTieba4DotNet/Transport/WebSockets/WebsocketCore.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WebsocketCore.EnsureRuntimeAccount()` | 57–58, 60, 62–63, 65 | 57（0–1），62（2–3） | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `WebsocketCore.ConnectAsync(CT)` | 72–73 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `WebsocketCore.SendAsync(WSReq,CT)` | 81–82 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `WebsocketCore.SendAsync(Int32,Byte[],Boolean,CT)` | 91–92 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `WebsocketCore.ListenAsync(CT)` | 100–101 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `WebsocketCore.CloseAsync(CT)` | 109 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `WebsocketCore.PackWsBytes(Byte[],Int32,Int32,Boolean)` | 117 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |
| `WebsocketCore.ParseWsBytes(Byte[])` | 125–126 | — | 内存连接提供正常、异常及关闭序列，核对顺序与释放 |

</details>

<details>
<summary>传输 · 调度与回退（8 项）</summary>

`AioTieba4DotNet/Transport/TiebaOperationCapabilities.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaOperationCapabilities.WebSocketOnly(Boolean)` | 23 | — | 替身返回成功、不可用及取消，核对路由与回退次数 |

`AioTieba4DotNet/Transport/TiebaOperationDispatcher.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaOperationDispatcher.RequireAuthenticatedAccount(String)` | 11 | — | 替身返回成功、不可用及取消，核对路由与回退次数 |
| `ExecuteAsync · MoveNext` | 36–37 | 29（0, 3） | 替身返回成功、不可用及取消，核对路由与回退次数 |
| `ExecuteHttpAsync · MoveNext` | — | 54（0） | 替身返回成功、不可用及取消，核对路由与回退次数 |
| `ExecuteWebSocketPreferredAsync · MoveNext` | 65, 68, 73, 78–79 | 63（1–2），67（4），77（6） | 替身返回成功、不可用及取消，核对路由与回退次数 |
| `ExecuteWebSocketOnlyAsync · MoveNext` | 88–89, 91–93 | 88（0–1） | 替身返回成功、不可用及取消，核对路由与回退次数 |
| `TiebaOperationDispatcher.ShouldFallbackToHttp(Exception,CT)` | 107 | 106（1–2），109（4） | 替身返回成功、不可用及取消，核对路由与回退次数 |
| `TiebaOperationDispatcher.CreateUnsupportedPathException(TiebaOperationDescriptor<TResult>,String,Exception)` | 117–118 | — | 替身返回成功、不可用及取消，核对路由与回退次数 |

</details>

<details>
<summary>公开模块 · AdminModule（14 项）</summary>

`AioTieba4DotNet/Modules/AdminModule.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AdminModule.AddBawuAsync(String,String,BawuType,CT)` | 22 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `AdminModule.DelBawuAsync(String,String,BawuType,CT)` | 29 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `AdminModule.AddBawuBlacklistAsync(String,Int64,CT)` | 35 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `AdminModule.DelBawuBlacklistAsync(String,Int64,CT)` | 41 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `AdminModule.GetBawuBlacklistAsync(String,Int32,CT)` | 48 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `AdminModule.GetBawuInfoAsync(String,CT)` | 54 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `AdminModule.GetBawuPermAsync(String,String,CT)` | 61 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `AdminModule.SetBawuPermAsync(String,String,BawuPermType,CT)` | 68 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `AdminModule.GetBawuPostLogsAsync(String,BawuPostLogQueryOptions,CT)` | 75 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `AdminModule.GetBawuUserLogsAsync(String,BawuUserLogQueryOptions,CT)` | 82 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `AdminModule.GetUnblockAppealsAsync(String,Int32,Int32,CT)` | 89 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `AdminModule.HandleUnblockAppealsAsync(String,IReadOnlyList<Int64>,Boolean,CT)` | 96 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `AdminModule.GetBlocksAsync(String,String,Int32,CT)` | 103 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `AdminModule.UnblockAsync(String,Int64,CT)` | 116 | — | 记录协议调用，核对重载、默认值与令牌传递 |

</details>

<details>
<summary>公开模块 · ClientModule（3 项）</summary>

`AioTieba4DotNet/Modules/ClientModule.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ClientModule.InitWebSocketAsync(CT)` | 20 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ClientModule.InitZIdAsync(CT)` | 26 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ClientModule.SyncAsync(CT)` | 32 | — | 记录协议调用，核对重载、默认值与令牌传递 |

</details>

<details>
<summary>公开模块 · ForumModule（35 项）</summary>

`AioTieba4DotNet/Modules/ForumModule.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumModule.FollowAsync(UInt64,CT)` | 46 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.FollowAsync(String,CT)` | 52 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.UnfollowAsync(UInt64,CT)` | 58 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.UnfollowAsync(String,CT)` | 64 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.SignAsync(String,CT)` | 70 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.SignForumsAsync(CT)` | 76 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.SignGrowthAsync(CT)` | 82 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetFollowForumsAsync(Int64,Int32,Int32,CT)` | 95 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetSelfFollowForumsAsync(Int32,Int32,CT)` | 102 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetSelfFollowForumsV1Async(Int32,Int32,CT)` | 109 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetImageBytesAsync(String,CT)` | 127 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetImageAsync(String,CT)` | 133 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetImageByHashAsync(String,ForumImageSize,CT)` | 140 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetPortraitAsync(String,ForumImageSize,CT)` | 147 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.SearchExactAsync(String,String,Int32,Int32,ForumSearchType,Boolean,CT)` | 155 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.SearchExactAsync(UInt64,String,Int32,Int32,ForumSearchType,Boolean,CT)` | 163 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetLastReplyersAsync(String,Int32,Int32,ThreadSortType,Boolean,CT)` | 171 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetLastReplyersAsync(UInt64,Int32,Int32,ThreadSortType,Boolean,CT)` | 179 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetMemberUsersAsync(String,Int32,CT)` | 186 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetMemberUsersAsync(UInt64,Int32,CT)` | 193 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetRankForumsAsync(String,Int32,ForumRankType,CT)` | 200 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetRankForumsAsync(UInt64,Int32,ForumRankType,CT)` | 207 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetRecomStatusAsync(String,CT)` | 213 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetRecomStatusAsync(UInt64,CT)` | 219 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetSquareForumsAsync(String,Int32,Int32,CT)` | 226 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetStatisticsAsync(String,CT)` | 232 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetStatisticsAsync(UInt64,CT)` | 238 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetForumLevelAsync(String,CT)` | 244 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetForumLevelAsync(UInt64,CT)` | 250 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetRoomListByFidAsync(UInt64,CT)` | 256 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.DislikeAsync(UInt64,CT)` | 262 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.DislikeAsync(String,CT)` | 268 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.UndislikeAsync(UInt64,CT)` | 274 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.UndislikeAsync(String,CT)` | 280 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ForumModule.GetDislikeForumsAsync(Int32,Int32,CT)` | 287 | — | 记录协议调用，核对重载、默认值与令牌传递 |

</details>

<details>
<summary>公开模块 · MessagesModule（8 项）</summary>

`AioTieba4DotNet/Modules/MessagesModule.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `MessagesModule.GetAtsAsync(Int32,CT)` | 22 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `MessagesModule.GetRepliesAsync(Int32,CT)` | 28 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `MessagesModule.GetGroupMessagesAsync(Int32,CT)` | 34 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `MessagesModule.GetGroupMessagesAsync(IReadOnlyList<Int64>,Int32,CT)` | 41 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `MessagesModule.SendMessageAsync(Int64,String,CT)` | 47 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `MessagesModule.SendMessageAsync(String,String,CT)` | 54 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `MessagesModule.SendChatroomMessageAsync(Int64,UInt64,String,IReadOnlyList<Int64>,Int32,CT)` | 61 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `MessagesModule.SetMessageReadAsync(WsMessage,CT)` | 67 | — | 记录协议调用，核对重载、默认值与令牌传递 |

</details>

<details>
<summary>公开模块 · ThreadModule（26 项）</summary>

`AioTieba4DotNet/Modules/ThreadModule.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ThreadModule.GetThreadsAsync(String,Int32,Int32,ThreadSortType,Boolean,CT)` | 24 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.GetThreadsAsync(UInt64,Int32,Int32,ThreadSortType,Boolean,CT)` | 32 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.GetPostsAsync(Int64,Int32,Int32,PostSortType,Boolean,Boolean,Int32,Boolean,CT)` | 40–41 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.GetCommentsAsync(Int64,Int64,Int32,Boolean,CT)` | 48 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.GetRecoversAsync(String,Int32,Int32,Nullable<Int64>,CT)` | 55 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.GetRecoversAsync(UInt64,Int32,Int32,Nullable<Int64>,CT)` | 62 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.GetRecoverInfoAsync(String,Int64,Int64,CT)` | 69 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.GetRecoverInfoAsync(UInt64,Int64,Int64,CT)` | 76 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.GetTabMapAsync(String,CT)` | 82 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.GetTabMapAsync(UInt64,CT)` | 88 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.AgreeAsync(Int64,Int64,Boolean,Boolean,Boolean,CT)` | 95 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.DisagreeAsync(Int64,Int64,Boolean,Boolean,CT)` | 102 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.UnagreeAsync(Int64,Int64,Boolean,CT)` | 109 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.UndisagreeAsync(Int64,Int64,Boolean,CT)` | 116 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.AddPostAsync(String,Int64,String,String,CT)` | 123 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.DelThreadAsync(String,Int64,CT)` | 129 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.DelPostAsync(String,Int64,Int64,CT)` | 135 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.DelThreadsAsync(String,IReadOnlyList<Int64>,Boolean,CT)` | 142 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.DelPostsAsync(String,Int64,IReadOnlyList<Int64>,Boolean,CT)` | 149 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.UngoodAsync(String,Int64,CT)` | 162 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.TopAsync(String,Int64,Boolean,CT)` | 169 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.UntopAsync(String,Int64,Boolean,CT)` | 176 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.MoveAsync(String,Int64,Int32,Int32,CT)` | 183 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.RecommendAsync(String,Int64,CT)` | 189 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.RecoverAsync(String,Int64,Int64,Boolean,CT)` | 196 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `ThreadModule.SetThreadPrivacyAsync(String,Int64,Int64,Boolean,CT)` | 203 | — | 记录协议调用，核对重载、默认值与令牌传递 |

</details>

<details>
<summary>公开模块 · UserModule（29 项）</summary>

`AioTieba4DotNet/Modules/UserModule.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserModule.GetTbsAsync(CT)` | 23 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetUserInfoAppAsync(Int32,CT)` | 29 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetProfileAsync(Int32,CT)` | 35 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetProfileAsync(String,CT)` | 41 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.FollowAsync(String,CT)` | 47 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.UnfollowAsync(String,CT)` | 53 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetFollowsAsync(Int64,Int32,CT)` | 59 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetFansAsync(Int64,Int32,CT)` | 65 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetPanelInfoAsync(String,CT)` | 71 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetUserInfoJsonAsync(String,CT)` | 77 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetSelfInfoAsync(CT)` | 83 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetSelfInfoInitNicknameAsync(CT)` | 89 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetSelfInfoMoIndexAsync(CT)` | 95 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.LoginAsync(CT)` | 101 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetBlacklistAsync(CT)` | 107 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetBlacklistOldAsync(Int32,Int32,CT)` | 114 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.SetBlacklistAsync(Int64,BlacklistType,CT)` | 121 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.AddBlacklistOldAsync(Int64,CT)` | 127 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.RemoveBlacklistOldAsync(Int64,CT)` | 133 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.RemoveFanAsync(Int64,CT)` | 139 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetUserInfoWebAsync(Int32,CT)` | 145 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetUserForumInfoAsync(UInt64,String,CT)` | 152 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetRankUsersAsync(String,Int32,CT)` | 165 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetHomepageAsync(Int32,Int32,CT)` | 171 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.SetNicknameAsync(String,CT)` | 177 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.SetProfileAsync(String,String,Gender,CT)` | 184 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetUserByTiebaUidAsync(Int64,CT)` | 190 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetPostsAsync(Int32,UInt32,UInt32,String,CT)` | 197 | — | 记录协议调用，核对重载、默认值与令牌传递 |
| `UserModule.GetThreadsAsync(Int32,UInt32,Boolean,CT)` | 204 | — | 记录协议调用，核对重载、默认值与令牌传递 |

</details>

<details>
<summary>内部基础组件（23 项）</summary>

`AioTieba4DotNet/Internal/AsyncInit.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AsyncInit·1(Func<Task<T>>)` | 8, 10 | — | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `AsyncInit·1.IsValueCreated (get)` | 16 | — | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `GetAsync · MoveNext` | 24, 27, 29–31, 35, 37 | 27（0–1） | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `AsyncInit·1.SetValue(T)` | 45–47 | — | 固定合成输入，核对公开调用链的既有结果及错误处理 |

`AioTieba4DotNet/Internal/Const.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Const.BASE32_LEN(Int32)` | — | 89（1） | 固定合成输入，核对公开调用链的既有结果及错误处理 |

`AioTieba4DotNet/Internal/Rc4.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Rc4(Byte[])` | 9, 19, 21–26 | 21（0–1），23（2–3） | key 的边界或空值，核对异常类型与参数名 |
| `Rc4.Crypt(Byte[])` | 37–40, 42–44, 46, 48, 51 | 37（0–1），40（2–3） | data 的边界或空值，核对异常类型与参数名 |
| `Rc4.KeySetup(Byte[])` | 61–62, 64–65, 67–68, 70 | 62（0–1），65（2–3） | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `Rc4.Swap(Int32,Int32)` | 79–80 | — | 固定合成输入，核对公开调用链的既有结果及错误处理 |

`AioTieba4DotNet/Internal/TbCrypto.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TbCrypto 静态初始化` | 17–19 | — | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `TbCrypto.TbcUpdate(UInt64,UInt64,UInt64,Boolean)` | 24–27, 29–30, 32, 34, 36–38, 40, 43 | 29（0–1），34（4–5），37（2–3） | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `TbCrypto.TbcWriteBuffer(UInt64)` | 50–52, 54–55, 58 | 52（0–1） | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `TbCrypto.TbcHeliosHash(ReadOnlySpan<Byte>,Int32)` | 65–67, 70–74, 77, 80–83, 85–86, 89–90, 92–93, 96–98, 101 | — | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `TbCrypto.TbcCuidGalaxy2(Byte[])` | 112–114, 117–119, 121–122, 126, 129, 132, 134 | 119（0–1） | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `TbCrypto.TbcC3Aid(ReadOnlySpan<Byte>,ReadOnlySpan<Byte>)` | 143–144, 147, 150–152, 155–156, 159–162, 165–167, 170, 172 | — | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `TbCrypto.Base32Encode(Span<Byte>)` | 179–181, 183, 185–186, 188, 190–192, 196, 198–199, 201 | 183（2–3），188（0–1），196（4–5） | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `TbCrypto.CuidGalaxy2(String)` | 211–213, 215 | 212（0–1） | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `TbCrypto.C3Aid(String,String)` | 226–229, 231–232, 234 | 228（0–1），231（2–3） | 固定合成输入，核对公开调用链的既有结果及错误处理 |

`AioTieba4DotNet/Internal/Utils.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Utils.GenerateAndroidId()` | 17, 20, 22–23, 26, 28 | — | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `Utils.ApplyPkcs7Padding(Byte[],Int32)` | 39–41, 43, 45 | 43（0–1） | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `Utils.RemovePkcs7Padding(Byte[],Int32)` | 57–58, 61, 64–65, 68–69, 72–74, 76 | 57（0–1），64（2–5），68（6–7） | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `Utils.IsPortrait(String)` | 86 | — | 固定合成输入，核对公开调用链的既有结果及错误处理 |
| `Utils.TbNumToInt(String)` | 98 | 96（2） | 固定合成输入，核对公开调用链的既有结果及错误处理 |

</details>

<details>
<summary>协议生成器（7 项）</summary>

`ProtoGenerator/Program.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `<Main>$ · MoveNext` | 3 | — | 隔离命令行，核对退出码与诊断 |

`ProtoGenerator/ProtoGenerationPlanner.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ProtoGenerationPlanner.DiscoverTargets(String,String)` | — | 28（0） | 空树与多级目录，核对目标路径和排序 |

`ProtoGenerator/ProtoGenerationTarget.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ProtoGenerationTarget(String,String,String)` | — | 5（0） | 缺少可用目录的输入，核对构造结果 |

`ProtoGenerator/ProtoGeneratorApp.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ProtoGeneratorApp.RunAsync(String,TextWriter,CT)` | 10–11 | — | output 的边界或空值，核对异常类型与参数名 |
| `RunAsync · MoveNext` | 86, 92 | 85（8），91（12） | 缺工具、部分失败与中途取消，核对文本和退出码 |

`ProtoGenerator/ProtocExecutor.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ProtocExecutor.FindBundledProtocPath(String)` | — | 29（1） | 临时可执行替身，核对退出、取消与输出流 |
| `GenerateAsync · MoveNext` | 72, 76–77, 79–80, 82, 84–85, 87–89, 91, 93, 95, 97, 99, 101, 103, 105, 107, 109, 111, 113, 115, 117, 119 | 77（0–1），87（2–3） | 临时可执行替身，核对退出、取消与输出流 |

</details>

<details>
<summary>客户端会话（31 项）</summary>

`AioTieba4DotNet/Session/Account.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Account.Bduss (set)` | 48 | 47（2） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.Stoken (set)` | 62 | 61（2） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.AndroidId (get)` | 74–75, 77–80, 82 | 74（0–1），77（2–3） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.AndroidId (set)` | 83 | — | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.Uuid (get)` | 93–94, 96–99, 101 | 93（0–1），96（2–3） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.Uuid (set)` | 102 | — | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.Cuid (get)` | 127–128, 130–133, 135 | 127（0–1），130（2–3） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.Cuid (set)` | 136 | — | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.CuidGalaxy2 (get)` | 146–147, 149–152, 154 | 146（0–1），149（2–3） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.CuidGalaxy2 (set)` | 155 | — | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.C3Aid (get)` | 165–166, 168–171, 173 | 165（0–1），168（2–3） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.C3Aid (set)` | 174 | — | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.AesEcbSecKey (get)` | 189–190, 192–195, 197 | 189（0–1），192（2–3） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.AesEcbCipher (get)` | 207–208, 210–213, 215, 217, 219 | 207（0–1），210（2–3） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.AesCbcSecKey (get)` | 229–230, 232–235, 237 | 229（0–1），232（2–3） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.AesCbcSecKey (set)` | 238 | — | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.AesCbcCipher (get)` | 248–249, 251–258, 260 | 248（0–1），251（2–3） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `Account.DeriveTiebaWebSocketKey(Byte[])` | 268–270 | — | 预置状态，模拟成功、失败和取消，核对提交或回滚 |

`AioTieba4DotNet/Session/TiebaClientSession.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaClientSession.Dispose()` | — | 58（1） | 正常结束、失败与重复释放，核对资源归属 |
| `TiebaClientSession.GetTbsAsync(CT)` | 72 | — | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `EnsureTbsAsync · MoveNext` | 89 | 88（0） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `ExecuteZIdInitializationAsync · MoveNext` | 134 | 133（0） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `ExecuteClientSyncAsync · MoveNext` | 165–166, 169–170 | 164（0），168（2） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `TiebaClientSession.UpdateTbs(String)` | 189 | 188（0） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `TiebaClientSession.UpdateClientIdentifiers(String,String)` | 199–200, 203–204 | 198（0），202（2） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `TiebaClientSession.UpdateZId(String)` | 215 | 214（0） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |

`AioTieba4DotNet/Session/TiebaSessionAuthPolicy.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaSessionAuthPolicy.CreateMissingSessionStateException(String,String)` | 14–15 | — | 预置状态，模拟成功、失败和取消，核对提交或回滚 |

`AioTieba4DotNet/Session/TiebaSessionState.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaSessionState.ToValueState(String)` | — | 58（0） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `TiebaSessionState.ToClientState(String,String)` | — | 65（0, 2） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |

`AioTieba4DotNet/Session/TiebaSessionTbsService.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetAsync · MoveNext` | 33–34 | 31（2） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |
| `LoadAndStoreAsync · MoveNext` | 71 | 70（0） | 预置状态，模拟成功、失败和取消，核对提交或回滚 |

</details>

<details>
<summary>客户端入口、配置与诊断（23 项）</summary>

`AioTieba4DotNet/Clients/TiebaClient.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaClient(Account)` | — | 25（0） | account 的边界或空值，核对异常类型与参数名 |

`AioTieba4DotNet/Contracts/TiebaOptions.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaOptions.Timeout (get)` | 50 | — | 缺省与显式时间，核对返回值 |
| `TiebaOptions.Timeout (set)` | 51 | 51（0–1） | 从不同配置入口赋值，核对共享状态 |

`AioTieba4DotNet/Exceptions/TiebaProtocolException.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaProtocolException(String,Exception)` | 14, 16 | — | 合成错误与内层异常，核对公开错误信息 |

`AioTieba4DotNet/Exceptions/TiebaTransportException.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaTransportException(String)` | 12, 14 | — | 合成错误与内层异常，核对公开错误信息 |

`AioTieba4DotNet/Exceptions/TiebaUnsupportedOperationException.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaUnsupportedOperationException(String,Exception)` | 14, 16 | — | 合成错误与内层异常，核对公开错误信息 |

`AioTieba4DotNet/TiebaLogging.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaLogging 静态初始化` | 13–14 | — | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging.Factory (get)` | 24, 26, 28 | — | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging.GetLogger(String)` | 38–39 | — | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging.GetLogger()` | 49 | — | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging.EnableFileLog(String,LogLevel)` | 60, 62, 64–70, 72, 74 | — | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging.Reset()` | 81, 83–86 | — | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging(String,LogLevel)` | 88, 90 | — | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging.CreateLogger(String)` | 94 | — | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging.Dispose()` | 99 | — | 正常结束、失败与重复释放，核对资源归属 |
| `TiebaLogging(String,String,LogLevel)` | 102 | — | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging 静态初始化` | 104 | — | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging.BeginScope(TState)` | 108 | — | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging.IsEnabled(LogLevel)` | 113 | — | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging.Log(LogLevel,EventId,TState,Exception,Func<TState,Exception,String>)` | 119–121, 123–131, 133–134, 136, 138–141 | 120（0–1），133（2–3） | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging 静态初始化` | 146 | — | 受控日志接收器，核对级别、脱敏及状态复原 |
| `TiebaLogging.Dispose()` | 150 | — | 正常结束、失败与重复释放，核对资源归属 |

`AioTieba4DotNet/VersionInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VersionInfo.Version (get)` | 14 | — | 核对程序集与公开版本标识 |

</details>

<details>
<summary>映射 · Admins（21 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Admins/AdminHtmlParsing.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AdminHtmlParsing.GetAttributeValue(String,String)` | — | 46（0） | 完整、缺节点与格式异常的本地片段，核对解析与回退 |
| `AdminHtmlParsing.ExtractPortraitFromHomeHref(String)` | 52, 56, 65 | 51（0），55（2），60（5），64（6） | 完整、缺节点与格式异常的本地片段，核对解析与回退 |
| `AdminHtmlParsing.ParseCommonPage(String)` | 80, 85 | 74（0），79（2），80（4–5），84（6），85（8–9），89（10） | 完整、缺节点与格式异常的本地片段，核对解析与回退 |
| `AdminHtmlParsing.ParseYearlessDateTime(String)` | 101 | 99（0） | 完整、缺节点与格式异常的本地片段，核对解析与回退 |
| `AdminHtmlParsing.ParseFullDateTime(String)` | 113 | 109（1） | 完整、缺节点与格式异常的本地片段，核对解析与回退 |
| `AdminHtmlParsing.ExtractImageHash(String)` | 118–119 | 119（0–1） | 完整、缺节点与格式异常的本地片段，核对解析与回退 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/AppealsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AppealsMapper.FromTbData(JObject)` | 19–20 | 12（0），13（3），17（5–6, 8–10） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `AppealsMapper.MapAppeal(JObject)` | 29–33, 35–52 | 29（0–1），30（2–5），32（6–7），35（8–43） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuBlacklistUsersMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuBlacklistUsersMapper.FromTbData(String)` | 10, 12–15, 17–26 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `BawuBlacklistUsersMapper.MapRow(String)` | 31–36, 38–43 | 34（0–5） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuInfoMapper.FromTbData(GetBawuInfoResIdl/Types/DataRes)` | 9, 11–22, 33–46 | 12（0–3） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `<FromTbData>g__Extract∣0_2` | 26–27, 29–30 | 26（0–1） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuPermMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuPermMapper.FromTbData(JObject)` | 19–21, 23, 25–32 | 18（0），19（13–14），23（11–12），25（2–10） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `BawuPermMapper.IsEnabled(JToken)` | 41–47 | 41（0–8），45（9–10） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuPostLogsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuPostLogsMapper.FromTbData(String)` | 11, 13–16, 18–27 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `BawuPostLogsMapper.MapRow(String)` | 32–34, 36–40, 42–43, 45–47, 49–51, 53–54, 58, 61–70, 72–86 | 33（0–1），39（2–5），46（6–7），51（8–11），54（12–13） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `BawuPostLogsMapper.ParseThreadId(String)` | 91–93, 95–98, 100 | 92（0–1），97（2–3），100（4–5） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `BawuPostLogsMapper.ParsePostId(String)` | 105–107, 109–110 | 106（0–1），110（2–3） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/BawuUserLogsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuUserLogsMapper.MapRow(String)` | 32 | 31（0），36（3–4） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Admins/BlocksMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlocksMapper.FromTbData(JObject)` | — | 13（0），14（3, 5），23（7），24（9），25（11, 13, 15） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `BlocksMapper.ToBoolean(JToken)` | 41–42 | 39（1–2, 4–6） | 完整、缺字段与空列表输入，核对默认值和顺序 |

</details>

<details>
<summary>映射 · Contents（19 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Contents/ContentMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ContentMapper.FromTbData(ThreadInfo/Types/OriginThreadInfo)` | 34, 36, 38–39, 45, 47, 49–50, 56, 58, 60–61, 67, 69, 71–72, 78, 80, 82–83, 89, 91–92, 98, 100, 102–103, 110, 114–123, 126, 148, 158, 160, 167, 169 | 91（0–1），107（9），126（0, 2, 4, 6），155（10），164（13–14） | 分来源构造已知、未知与空片段，核对索引、分类和引用 |
| `ContentMapper.FromTbData(ThreadInfo)` | 196–207, 234, 236, 238–239, 245, 247, 249–250, 256, 258, 260–261, 267, 269, 271–272, 278, 280, 282–283, 289, 291, 293–294, 301, 305–314, 317, 339, 350, 352, 359, 361 | 194（0），298（11），317（2, 4, 6, 8），347（12），356（15–16） | 分来源构造已知、未知与空片段，核对索引、分类和引用 |
| `ContentMapper.FromTbData(PostInfoList/Types/PostInfoContent)` | 412, 414, 416–417, 423, 425, 427–428, 434, 436, 438–439, 445–449, 451–452, 459, 463–472, 475, 477 | 445（0–1），456（3），475（0） | 分来源构造已知、未知与空片段，核对索引、分类和引用 |
| `ContentMapper.FromTbData(PostInfoList)` | 502, 505, 507, 510, 512, 516, 519, 521, 523, 527, 530, 532, 534, 538, 541 | 505（0–3），507（4–5），516（6–9），527（10–13） | 分来源构造已知、未知与空片段，核对索引、分类和引用 |
| `ContentMapper.FromTbData(IEnumerable<PbContent>)` | 550–561, 616, 618, 620, 622, 628, 630, 632, 634, 642, 644, 646, 648, 658, 660, 662, 664, 670, 672, 674, 676, 682, 684, 686, 692, 694 | 548（0），586（3–4, 6–8, 10, 15–16, 25, 28–29），684（32），694（34） | 分来源构造已知、未知与空片段，核对索引、分类和引用 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragAtMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragAtMapper.FromTbData(PbContent)` | 10, 12, 14 | — | 分来源构造已知、未知与空片段，核对索引、分类和引用 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragEmojiMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragEmojiMapper.FromTbData(PbContent)` | 10, 12, 14 | — | 分来源构造已知、未知与空片段，核对索引、分类和引用 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragImageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragImageMapper 静态初始化` | 8–9 | — | 分来源构造已知、未知与空片段，核对索引、分类和引用 |
| `FragImageMapper.FromTbData(PbContent)` | 14, 16, 18, 20, 23, 25, 27, 29, 32, 34, 38, 41–50 | 29（0–1） | 分来源构造已知、未知与空片段，核对索引、分类和引用 |
| `FragImageMapper.FromTbData(Media)` | 57, 59, 61, 63, 66, 68, 71, 74–83 | — | 分来源构造已知、未知与空片段，核对索引、分类和引用 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragItemMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragItemMapper.FromTbData(PbContent)` | 10, 12 | — | 分来源构造已知、未知与空片段，核对索引、分类和引用 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragLinkMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragLinkMapper.CreateRawUrl(String)` | — | 34（1） | 分来源构造已知、未知与空片段，核对索引、分类和引用 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragTextMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragTextMapper.FromTbData(PostInfoList/Types/PostInfoContent/Types/Abstract)` | 19, 21 | — | 分来源构造已知、未知与空片段，核对索引、分类和引用 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragTiebaPlusMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragTiebaPlusMapper.FromTbData(PbContent)` | 10, 12, 14 | — | 分来源构造已知、未知与空片段，核对索引、分类和引用 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragVideoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragVideoMapper.FromTbData(VideoInfo)` | 10, 12, 14, 16, 18, 20, 22–30 | — | 分来源构造已知、未知与空片段，核对索引、分类和引用 |
| `FragVideoMapper.FromTbData(PbContent)` | 37–45 | — | 分来源构造已知、未知与空片段，核对索引、分类和引用 |

`AioTieba4DotNet/Internal/Mapping/Models/Contents/FragVoiceMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragVoiceMapper.FromTbData(Voice)` | 10, 12, 14 | — | 分来源构造已知、未知与空片段，核对索引、分类和引用 |
| `FragVoiceMapper.FromTbData(PostInfoList/Types/PostInfoContent/Types/Abstract)` | — | 23（1） | 分来源构造已知、未知与空片段，核对索引、分类和引用 |
| `FragVoiceMapper.FromTbData(PbContent)` | 32 | — | 分来源构造已知、未知与空片段，核对索引、分类和引用 |

</details>

<details>
<summary>映射 · Forums（34 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Forums/DislikeForumsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DislikeForumsMapper.FromTbData(GetDislikeListResIdl/Types/DataRes)` | 9, 11–19, 21–24, 26 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/ExactSearchesMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ExactSearchesMapper.FromTbData(JObject)` | 10, 12–14, 16–25, 27 | 12（0–1），16（2–3），17（4–15） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `ExactSearchesMapper.FromSearchItemTbData(JObject)` | 32–43 | 33（0–25） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/FollowForumsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FollowForumsMapper.FromTbData(JObject)` | 10, 12–13, 15–16, 19–20 | 13（0–1），19（2–3） | data 的边界或空值，核对异常类型与参数名 |
| `FollowForumsMapper.ReadForums(JArray)` | 25–31 | 25（0–9） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumDetailMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumDetailMapper.FromTbData(GetForumDetailResIdl/Types/DataRes)` | — | 12（0） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumImageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumImageMapper.ToImage(Byte[],String)` | 17, 19–21, 23 | 20（0–5） | data 的边界或空值，核对异常类型与参数名 |
| `ForumImageMapper.ParseFormat(String)` | 33–34, 36–37, 39 | 28（0, 2），29（4, 7），33（8–9），36（10–11），39（12–13） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `ForumImageMapper.TryGetSize(Byte[],ForumImageFormat,Int32&,Int32&)` | 44–50 | 44（0–3） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `ForumImageMapper.TryGetPngSize(Byte[],Int32&,Int32&)` | 55–58, 60–62 | 57（0–1），62（2–3） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `ForumImageMapper.TryGetBmpSize(Byte[],Int32&,Int32&)` | 67–70, 72–74 | 69（0–1），74（2–3） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `ForumImageMapper.TryGetJpegSize(Byte[],Int32&,Int32&)` | 82–85, 87–88, 90–91, 93–94, 96–98, 101–102, 104–106, 108–109, 111–112, 114–116, 119, 122 | 84（0–5），88（45–46），90（6–9），93（10–11），98（12–15），101（16–17），105（18–21），108（22–40），111（41–42），116（43–44） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `ForumImageMapper.ReadInt32BigEndian(Byte[],Int32)` | 127 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `ForumImageMapper.Fail(Int32&,Int32&)` | 132–134 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumLevelInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumLevelInfoMapper.FromTbData(GetLevelInfoResIdl/Types/DataRes)` | 9, 11 | — | data 的边界或空值，核对异常类型与参数名 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumMapper.FromTbData(IDictionary<String,Object>)` | — | 14（2），16（4），18（6），20（8） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/ForumStatisticsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumStatisticsMapper.FromTbData(JArray)` | 10, 12–22 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `ForumStatisticsMapper.Extract(JArray,Int32)` | 27–28, 30–32, 34 | 27（0–3），31（4–9），34（0–3, 10–13） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/LastReplyersMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `LastReplyersMapper.FromTbData(FrsPageResIdl4lp/Types/DataRes)` | 16 | 11（0, 2, 4），13（7），14（9），15（11–12），18（15, 17, 19, 21），30（0），31（3） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/MemberUsersMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `MemberUsersMapper 静态初始化` | 9–12 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `MemberUsersMapper.FromHtml(String)` | 16, 18–25, 27–28 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `MemberUsersMapper.ParsePage(String)` | 33–35, 37–39, 41–44 | 34（0–1） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `MemberUsersMapper.HtmlDecode(String)` | 49 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `MemberUsersMapper.ParseInt(String,Int32)` | 54 | 54（0–1） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/RankForumsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RankForumsMapper 静态初始化` | 9–14 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `RankForumsMapper.FromHtml(String)` | 18, 20–24, 26 | — | body 的边界或空值，核对异常类型与参数名 |
| `RankForumsMapper.ParseRow(String)` | 31–36, 38–39, 41–48 | 38（0–1），41（2–3） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `RankForumsMapper.ParsePage(String)` | 53–55, 57–59, 61–64 | 54（0–1） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `RankForumsMapper.StripTags(String)` | 69 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `RankForumsMapper.ParseInt(String,Int32)` | 74 | 74（0–1） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/RecomStatusMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecomStatusMapper.FromTbData(JObject)` | 10, 12–16 | 12（0–3） | data 的边界或空值，核对异常类型与参数名 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/SelfFollowForumsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForumsMapper.FromTbData(JObject)` | 13–19 | 12（1），13（0–9），22（3） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/SelfFollowForumsV1Mapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForumsV1Mapper.FromTbData(JObject)` | 10, 12–19, 21–30, 32 | 12（0–1），13（0–7），21（2–13） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Forums/SquareForumsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SquareForumsMapper.FromTbData(GetForumSquareResIdl/Types/DataRes)` | 9, 11–18, 20–28, 30 | 20（0–11） | 完整、缺字段与空列表输入，核对默认值和顺序 |

</details>

<details>
<summary>映射 · Login（1 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Api/Login/UserInfoLoginMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoLoginMapper.FromTbData(JObject)` | — | 10（1, 7, 9） | 完整、缺字段与空列表输入，核对默认值和顺序 |

</details>

<details>
<summary>映射 · Messages（5 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Messages/WsMessageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMessageMapper.FromTbData(Int64,Int32,GetGroupMsgResIdl/Types/DataRes/Types/GroupMsg/Types/MsgInfo)` | 10–19 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Messages/WsMsgGroupInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMsgGroupInfoMapper.FromTbData(UpdateClientInfoResIdl/Types/DataRes/Types/GroupInfo)` | 9–12 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Messages/WsMsgGroupMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMsgGroupMapper.FromTbData(GetGroupMsgResIdl/Types/DataRes/Types/GroupMsg)` | 9–17 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Messages/WsMsgGroupsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMsgGroupsMapper.FromTbData(GetGroupMsgResIdl/Types/DataRes)` | 9 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Messages/WsNotifyMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsNotifyMapper.FromTbData(PushNotifyResIdl/Types/PusherMsg)` | — | 9（0） | 完整、缺字段与空列表输入，核对默认值和顺序 |

</details>

<details>
<summary>映射 · Shared（9 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Shared/UserInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoMapper.FromTbData(PostInfoList)` | — | 11（0） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `UserInfoMapper.FromTbData(JObject)` | 24–30 | 24（0–13） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `UserInfoMapper.FromTbData(User)` | — | 35（0），37（2, 4, 6, 8, 10） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `UserInfoMapper.FromTbData(GetGroupMsgResIdl/Types/DataRes/Types/GroupMsg/Types/MsgInfo/Types/UserInfo)` | 64, 66–71 | 64（0–1），66（2–3） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Shared/UserProtoMapping.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserProtoMapping.NormalizePortrait(String)` | — | 10（0） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `UserProtoMapping.MapPrivLike(User/Types/PrivSets)` | — | 48（2） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `UserProtoMapping.MapPrivReply(User/Types/PrivSets)` | — | 53（2） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Shared/VoteInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VoteInfoMapper.FromTbData(PollInfo)` | 10, 13–20 | 10（0–3） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Shared/VoteOptionMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VoteOptionMapper.FromTbData(PollInfo/Types/PollOption)` | 10 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |

</details>

<details>
<summary>映射 · Threads（21 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Threads/CommentMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `CommentMapper.FromTbData(SubPostList)` | 15, 18, 21, 23–25, 28, 30, 32, 34, 36, 38, 40, 43–44, 47, 49, 52, 54, 60, 62, 64, 66, 72–82 | 15（0–1），23（2–9），34（10–11），36（12–13），38（14–15），43（16–21），49（22–23），66（24–25），72（26–29） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/CommentsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `CommentsMapper.FromTbData(PbFloorResIdl/Types/DataRes)` | 12–19, 45, 47, 49, 51, 53, 55 | 10（0），42（3） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/ForumTMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumTMapper.FromTbData(SimpleForum)` | — | 30（0） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/PageTMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `PageTMapper.FromTbData(Page)` | — | 11（0） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `PageTMapper.FromTbData(JObject)` | 27, 29–37 | 27（0–1），29（2–13） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/PostMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `PostMapper.FromTbData(Post)` | 12–16, 20 | 10（0），19（3），23（5, 7, 9, 11） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/PostsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `PostsMapper.FromTbData(PbPageResIdl/Types/DataRes)` | 43, 45, 47, 49, 51, 53, 55 | 21（0），37（2），40（7），55（4） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverContentMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverContentMapper.FromTbData(JObject)` | 11–12, 14–16, 18–20, 22–24, 27–28, 30–39, 42–43, 45 | 11（0–1），18（2–3），19（8–9），20（0–1），22（4–7），27（10–11），28（20–21），30（12–15），31（16–19），42（22–23） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `RecoverContentMapper.ExtractHash(String)` | 50–51 | 51（0–1） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverInfoMapper.FromTbData(JObject)` | 11–12, 14–22 | 11（0–1），15（2–15） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverMapper.FromTbData(JObject)` | 10–11, 13–15, 17–27 | 10（0–1），15（2–5），17（6–25） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `RecoverMapper.ReadBoolean(JToken)` | 32–44 | 32（0–8），35（9–10），40（11–12） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverPageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverPageMapper.FromTbData(JObject)` | 10–11, 13–20 | 10（0–1），13（2–3），14（4–7） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoverUserMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverUserMapper.FromTbData(JObject,String)` | 10–11, 13–18 | 10（0–1），13（2–13） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `RecoverUserMapper.NormalizePortrait(String)` | 23–24 | 24（0–1） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/RecoversMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoversMapper.FromTbData(JObject)` | 10–11, 13–16, 18–19 | 10（0–1），14（2–5），18（6–7） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/ShareThreadMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ShareThreadMapper.FromTbData(ThreadInfo/Types/OriginThreadInfo)` | — | 10（1, 3, 5） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/TabMapMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TabMapMapper.FromTbData(SearchPostForumResIdl/Types/DataRes)` | 9–10, 12 | 9（0–7） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/ThreadMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ThreadMapper.FromTbData(ThreadInfo)` | 13–16 | 11（0），19（2, 4, 6–7, 9, 11–12, 14–17, 19, 21） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/ThreadsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ThreadsMapper.FromTbData(FrsPageResIdl/Types/DataRes)` | 19, 21, 23, 31 | 16（3），23（0–1） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Threads/UserInfoTMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoTMapper.FromTbData(User)` | — | 14（2, 4, 6, 8, 10） | 完整、缺字段与空列表输入，核对默认值和顺序 |

</details>

<details>
<summary>映射 · Users（27 项）</summary>

`AioTieba4DotNet/Internal/Mapping/Models/Users/AtMessageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AtMessageMapper.FromTbData(JObject)` | 10–20 | 10（0–19） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/AtMessagesMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AtMessagesMapper.FromTbData(JObject)` | 10–13, 15 | 10（0–1） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/BlacklistOldUsersMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlacklistOldUsersMapper.FromTbData(UserMuteQueryResIdl/Types/DataRes)` | 10–16, 18 | 11（0–5） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/BlacklistUserMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlacklistUserMapper.FromTbData(JObject)` | 10–11, 13–22 | 13（0–11） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/BlacklistUsersMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlacklistUsersMapper.FromTbData(JObject)` | 10–12, 14 | 10（0–1） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/HomepageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `HomepageMapper.FromTbData(ProfileResIdl/Types/DataRes)` | 9–12, 14 | 11（0–1） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/RankUsersMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RankUsersMapper 静态初始化` | 11–15 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `RankUsersMapper.FromHtml(String)` | 19, 21–25, 27 | — | body 的边界或空值，核对异常类型与参数名 |
| `RankUsersMapper.ParseRow(String)` | 32–34, 36–37, 39–46 | 36（0–1） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `RankUsersMapper.ParsePage(String)` | 51–53, 55–57, 59–65 | 52（0–1），56（2–3），57（4–5） | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `RankUsersMapper.StripTags(String)` | 70 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |
| `RankUsersMapper.ParseInt(String,Int32)` | 75 | 75（0–1） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/ReplyMessageMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ReplyMessageMapper.FromTbData(ReplyMeResIdl/Types/DataRes/Types/ReplyList)` | 9–21 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/ReplyMessagesMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ReplyMessagesMapper.FromTbData(ReplyMeResIdl/Types/DataRes)` | 9–10 | — | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserForumInfoMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserForumInfoMapper.FromTbData(JObject)` | — | 13（1–3, 5–7, 9–11, 13–15, 17–19, 21–23, 25–27, 29–31, 33–35, 37, 39–41, 43–45, 47–49, 51, 53–55, 57, 59–62, 64, 66, 68, 71, 73） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoGuInfoAppMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoGuInfoAppMapper.FromTbData(User)` | — | 10（0, 2, 4, 6, 8） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoGuInfoWebMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoGuInfoWebMapper.FromTbData(JObject)` | 14 | 11（0），12（2, 4），13（6），16（8），18（11, 13） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoJsonMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoJsonMapper.FromTbData(JObject)` | — | 10（0），12（3, 5, 7, 9, 11） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoPanelMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoPanelMapper.FromTbData(JObject)` | — | 11（0），15（2, 4–5），17（7–9），18（11），19（13, 15），21（17, 19, 21, 23, 25, 27, 29, 31, 33, 35, 37, 39, 41） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoPfMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoPfMapper.FromTbData(ProfileResIdl/Types/DataRes)` | — | 13（0），18（2, 4, 6, 8, 10, 12, 15, 17, 19） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoSelfInitMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoSelfInitMapper.FromTbData(JObject)` | 10–15 | 10（0–9） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoSelfMoIndexMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoSelfMoIndexMapper.FromTbData(JObject)` | — | 11（1），13（3–4, 7, 9, 11, 13, 15, 17, 19, 21, 23） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoTUidMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoTUidMapper.FromTbData(User)` | — | 10（0, 2, 5–6, 8） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserInfoUfMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfoUfMapper.FromTbData(JObject)` | — | 13（2），15（5, 7, 9, 11） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserThreadMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserThreadMapper.FromTbData(PostInfoList)` | 10–26 | 10（0–3） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/UserThreadsMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserThreadsMapper.FromTbData(UserPostResIdl/Types/DataRes)` | 10, 12, 14, 17, 19, 22 | 14（0–1），19（2–3） | 完整、缺字段与空列表输入，核对默认值和顺序 |

`AioTieba4DotNet/Internal/Mapping/Models/Users/VirtualImagePfMapper.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VirtualImagePfMapper.FromTbData(User/Types/VirtualImageInfo)` | — | 21（0, 2, 4, 6） | 完整、缺字段与空列表输入，核对默认值和顺序 |

</details>

<details>
<summary>映射 · 配置与共享输入（3 项）</summary>

`AioTieba4DotNet/Internal/Mapping/TiebaOptionsValidationService.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaOptionsValidationService.Validate(String,TiebaOptions)` | — | 9（0, 2） | 合法边界及越界输入，核对异常与参数名 |

`AioTieba4DotNet/Internal/Mapping/TiebaOptionsValidator.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaOptionsValidator.Validate(TiebaOptions)` | 9 | 8（0） | 合法边界及越界输入，核对异常与参数名 |
| `TiebaOptionsValidator.GetValidationErrors(TiebaOptions)` | 22, 25 | 14（0），21（6），24（10） | 缺省、合法边界及非法组合，核对校验结果 |

</details>

<details>
<summary>模型 · Admins（92 项）</summary>

`AioTieba4DotNet/Models/Admins/Appeals.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Appeal.UserId (get)` | 13 | — | 缺省与非零标识，核对来源和转换 |
| `Appeal.Portrait (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Appeal.UserName (get)` | 23 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Appeal.NickName (get)` | 28 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Appeal.AppealId (get)` | 33 | — | 缺省与非零标识，核对来源和转换 |
| `Appeal.AppealReason (get)` | 38 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Appeal.AppealTime (get)` | 43 | — | 缺省与显式时间，核对返回值 |
| `Appeal.PunishReason (get)` | 48 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Appeal.PunishTime (get)` | 53 | — | 缺省与显式时间，核对返回值 |
| `Appeal.PunishDay (get)` | 58 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Appeal.OperatorName (get)` | 63 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Appeal.ShowName (get)` | 68 | 68（0–1） | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Admins/BawuBlacklistUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuBlacklistUser.UserId (get)` | 13 | — | 缺省与非零标识，核对来源和转换 |
| `BawuBlacklistUser.Portrait (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuBlacklistUser.UserName (get)` | 23 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuBlacklistUser.LogName (get)` | 32–33 | 32（0–1），33（2–3） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuBlacklistUser.Equals(Object)` | 40 | 40（0–1） | 相同值、不同值与空值，核对相等性和集合行为 |
| `BawuBlacklistUser.GetHashCode()` | 46 | — | 相同值、不同值与空值，核对相等性和集合行为 |
| `BawuBlacklistPage.CurrentPage (get)` | 58 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuBlacklistPage.TotalPage (get)` | 63 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuBlacklistPage.TotalCount (get)` | 68 | — | 空集合和多条记录，核对计数 |
| `BawuBlacklistPage.HasMore (get)` | 73 | — | 有无下一页的分页数据，核对翻页标志 |
| `BawuBlacklistPage.HasPrevious (get)` | 78 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuBlacklistUsers(List<BawuBlacklistUser>,BawuBlacklistPage)` | 85 | 90（0–1） | page 的边界或空值，核对异常类型与参数名 |
| `BawuBlacklistUsers.Page (get)` | 90 | — | page 的边界或空值，核对异常类型与参数名 |
| `BawuBlacklistUsers.HasMore (get)` | 95 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Admins/BawuInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuUser.UserId (get)` | 11 | — | 缺省与非零标识，核对来源和转换 |
| `BawuUser.Portrait (get)` | 16 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuUser.UserName (get)` | 21 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuUser.NickNameNew (get)` | 26 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuUser.Level (get)` | 31 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuUser.NickName (get)` | 36 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuUser.ShowName (get)` | 41 | 41（0–1） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuUser.LogName (get)` | 50–51 | 50（0–1），51（2–3） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuUser.Equals(Object)` | 58 | 58（0–1） | 相同值、不同值与空值，核对相等性和集合行为 |
| `BawuUser.GetHashCode()` | 64 | — | 相同值、不同值与空值，核对相等性和集合行为 |
| `BawuInfo.All (get)` | 76 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuInfo.Admins (get)` | 81 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuInfo.Managers (get)` | 86 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuInfo.VoiceEditors (get)` | 91 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuInfo.ImageEditors (get)` | 96 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuInfo.VideoEditors (get)` | 101 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuInfo.BroadcastEditors (get)` | 106 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuInfo.JournalChiefEditors (get)` | 111 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuInfo.JournalEditors (get)` | 116 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuInfo.ProfessAdmins (get)` | 121 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuInfo.FourthAdmins (get)` | 126 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Admins/BawuPostLogs.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuPostLogQueryOptions.PageNumber (get)` | 13 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLogQueryOptions.SearchValue (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLogQueryOptions.SearchType (get)` | 23 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLogQueryOptions.StartTime (get)` | 28 | — | 缺省与显式时间，核对返回值 |
| `BawuPostLogQueryOptions.EndTime (get)` | 33 | — | 缺省与显式时间，核对返回值 |
| `BawuPostLogQueryOptions.OperationType (get)` | 38 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLogMedia.Src (get)` | 49 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLogMedia.OriginSrc (get)` | 54 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLogMedia.Hash (get)` | 59 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLog.Text (get)` | 70 | — | 空正文与多片段，核对拼接结果 |
| `BawuPostLog.Title (get)` | 75 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLog.Medias (get)` | 80 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLog.Tid (get)` | 85 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLog.Pid (get)` | 90 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLog.OperationType (get)` | 95 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLog.PostPortrait (get)` | 100 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLog.PostTime (get)` | 105 | — | 缺省与显式时间，核对返回值 |
| `BawuPostLog.OperatorUserName (get)` | 110 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLog.OperationTime (get)` | 115 | — | 缺省与显式时间，核对返回值 |
| `BawuPostLogPage.CurrentPage (get)` | 126 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLogPage.TotalPage (get)` | 131 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLogPage.TotalCount (get)` | 136 | — | 空集合和多条记录，核对计数 |
| `BawuPostLogPage.HasMore (get)` | 141 | — | 有无下一页的分页数据，核对翻页标志 |
| `BawuPostLogPage.HasPrevious (get)` | 146 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuPostLogs(List<BawuPostLog>,BawuPostLogPage)` | 153 | 158（0–1） | page 的边界或空值，核对异常类型与参数名 |
| `BawuPostLogs.Page (get)` | 158 | — | page 的边界或空值，核对异常类型与参数名 |
| `BawuPostLogs.HasMore (get)` | 163 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Admins/BawuUserLogs.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BawuUserLogQueryOptions.PageNumber (get)` | 13 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuUserLogQueryOptions.SearchValue (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuUserLogQueryOptions.SearchType (get)` | 23 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuUserLogQueryOptions.StartTime (get)` | 28 | — | 缺省与显式时间，核对返回值 |
| `BawuUserLogQueryOptions.EndTime (get)` | 33 | — | 缺省与显式时间，核对返回值 |
| `BawuUserLogQueryOptions.OperationType (get)` | 38 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BawuUserLogs(List<BawuUserLog>,BawuUserLogPage)` | — | 112（0） | page 的边界或空值，核对异常类型与参数名 |
| `BawuUserLogs.HasMore (get)` | 117 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Admins/Blocks.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Block.UserId (get)` | 13 | — | 缺省与非零标识，核对来源和转换 |
| `Block.UserName (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Block.NickNameOld (get)` | 23 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Block.Day (get)` | 28 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Block.NickName (get)` | 33 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Block.ShowName (get)` | 38 | 38（0–1） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Block.Equals(Object)` | 43 | 43（0–1） | 相同值、不同值与空值，核对相等性和集合行为 |
| `Block.GetHashCode()` | 49 | — | 相同值、不同值与空值，核对相等性和集合行为 |
| `Blocks(List<Block>,BlocksPage)` | — | 97（0） | page 的边界或空值，核对异常类型与参数名 |
| `Blocks.HasMore (get)` | 102 | — | 有无下一页的分页数据，核对翻页标志 |

</details>

<details>
<summary>模型 · Contents（61 项）</summary>

`AioTieba4DotNet/Models/Contents/Content.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Content.Text (get)` | 13 | — | 空正文与多片段，核对拼接结果 |
| `Content.ToString()` | 66–67, 69–82, 84 | 69（0–1），71（2–3），73（4–5），74（6–7），76（8–9），79（10–11），80（12–13），81（14–15） | 缺省与已填样例，核对文本及敏感字段边界 |
| `Content.SetFragsIndex(List<IFrag>)` | 89–90 | 89（0–1） | 空集合、单项和多项输入，核对返回值及可见顺序 |

`AioTieba4DotNet/Models/Contents/FragAt.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragAt.UserId (get)` | 11 | — | 缺省与非零标识，核对来源和转换 |
| `FragAt.Text (get)` | 16 | — | 空正文与多片段，核对拼接结果 |
| `FragAt.GetFragType()` | 24 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragAt.ToDict()` | 33 | — | 最小对象与完整对象，核对导出键和值 |
| `FragAt.ToString()` | 42 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Contents/FragEmoji.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragEmoji.Id (get)` | 11 | — | 缺省与非零标识，核对来源和转换 |
| `FragEmoji.Desc (get)` | 16 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragEmoji.GetFragType()` | 24 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragEmoji.ToDict()` | 33 | — | 最小对象与完整对象，核对导出键和值 |
| `FragEmoji.ToString()` | 42 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Contents/FragImage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragImage 静态初始化` | 10 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragImage.Src (get)` | 15 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragImage.BigSrc (get)` | 20 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragImage.OriginSrc (get)` | 25 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragImage.OriginSize (get)` | 30 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragImage.ShowWidth (get)` | 35 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragImage.ShowHeight (get)` | 40 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragImage.Hash (get)` | 45 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragImage.GetFragType()` | 53 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragImage.ToDict()` | 62–69 | — | 最小对象与完整对象，核对导出键和值 |
| `FragImage.ToString()` | 81–82 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Contents/FragItem.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragItem.Text (get)` | 11 | — | 空正文与多片段，核对拼接结果 |
| `FragItem.GetFragType()` | 19 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragItem.ToDict()` | 28 | — | 最小对象与完整对象，核对导出键和值 |
| `FragItem.ToString()` | 37 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Contents/FragLink.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragLink.Url (get)` | 27–29 | 27（0–1），29（2–3） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragLink.IsExternal (get)` | 36 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragLink.GetFragType()` | 49 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragLink.ToDict()` | 58 | — | 最小对象与完整对象，核对导出键和值 |
| `FragLink.GetQueryParam(String)` | 63–65 | 65（0–1） | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragLink.ToString()` | 74–75 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Contents/FragText.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragText.GetFragType()` | 20 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragText.ToDict()` | 29 | — | 最小对象与完整对象，核对导出键和值 |
| `FragText.ToString()` | 38 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Contents/FragTiebaPlus.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragTiebaPlus.Url (get)` | 11 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragTiebaPlus.Text (get)` | 16 | — | 空正文与多片段，核对拼接结果 |
| `FragTiebaPlus.GetFragType()` | 24 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragTiebaPlus.ToDict()` | 33 | — | 最小对象与完整对象，核对导出键和值 |
| `FragTiebaPlus.ToString()` | 42 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Contents/FragUnknown.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragUnknown.Type (get)` | 11 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragUnknown.Text (get)` | 16 | — | 空正文与多片段，核对拼接结果 |
| `FragUnknown.GetFragType()` | 24 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragUnknown.ToDict()` | 33 | — | 最小对象与完整对象，核对导出键和值 |
| `FragUnknown.ToString()` | 42 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Contents/FragVideo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragVideo.Src (get)` | 11 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragVideo.CoverSrc (get)` | 16 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragVideo.Duration (get)` | 21 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragVideo.Width (get)` | 26 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragVideo.Height (get)` | 31 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragVideo.ViewNum (get)` | 36 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FragVideo.GetFragType()` | 44 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragVideo.ToDict()` | 53 | — | 最小对象与完整对象，核对导出键和值 |
| `FragVideo.IsValid()` | 62 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragVideo.ToString()` | 71–72 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Contents/FragVoice.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FragVoice.GetFragType()` | 24 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragVoice.ToDict()` | 33–36 | — | 最小对象与完整对象，核对导出键和值 |
| `FragVoice.IsValid()` | 45 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `FragVoice.ToString()` | 54 | — | 缺省与已填样例，核对文本及敏感字段边界 |

</details>

<details>
<summary>模型 · Forums（128 项）</summary>

`AioTieba4DotNet/Models/Forums/DislikeForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DislikeForum.Fid (get)` | 11 | — | 缺省与非零标识，核对来源和转换 |
| `DislikeForum.Fname (get)` | 16 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `DislikeForum.MemberNum (get)` | 21 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `DislikeForum.PostNum (get)` | 26 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `DislikeForum.ThreadNum (get)` | 31 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `DislikeForum.IsFollowed (get)` | 36 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Forums/DislikeForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DislikeForums(List<DislikeForum>,DislikeForumsPage)` | 15, 17–19 | — | page 的边界或空值，核对异常类型与参数名 |
| `DislikeForums.Page (get)` | 24 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `DislikeForums.HasMore (get)` | 29 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Forums/DislikeForumsPage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DislikeForumsPage.CurrentPage (get)` | 11 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `DislikeForumsPage.HasMore (get)` | 16 | — | 有无下一页的分页数据，核对翻页标志 |
| `DislikeForumsPage.HasPrevious (get)` | 21 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Forums/ExactSearches.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ExactSearch.Text (get)` | 13 | — | 空正文与多片段，核对拼接结果 |
| `ExactSearch.Title (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ExactSearch.Fname (get)` | 23 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ExactSearch.Tid (get)` | 28 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ExactSearch.Pid (get)` | 33 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ExactSearch.ShowName (get)` | 38 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ExactSearch.IsComment (get)` | 43 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ExactSearch.CreateTime (get)` | 48 | — | 缺省与显式时间，核对返回值 |
| `ExactSearch.Equals(Object)` | 53 | 53（0–1） | 相同值、不同值与空值，核对相等性和集合行为 |
| `ExactSearch.GetHashCode()` | 59 | — | 相同值、不同值与空值，核对相等性和集合行为 |
| `ExactSearchesPage.PageSize (get)` | 71 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ExactSearchesPage.CurrentPage (get)` | 76 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ExactSearchesPage.TotalPage (get)` | 81 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ExactSearchesPage.TotalCount (get)` | 86 | — | 空集合和多条记录，核对计数 |
| `ExactSearchesPage.HasMore (get)` | 91 | — | 有无下一页的分页数据，核对翻页标志 |
| `ExactSearchesPage.HasPrevious (get)` | 96 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ExactSearches(List<ExactSearch>,ExactSearchesPage)` | 102 | 107（0–1） | page 的边界或空值，核对异常类型与参数名 |
| `ExactSearches.Page (get)` | 107 | — | page 的边界或空值，核对异常类型与参数名 |
| `ExactSearches.HasMore (get)` | 112 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Forums/FollowForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FollowForum.Fid (get)` | 11 | — | 缺省与非零标识，核对来源和转换 |
| `FollowForum.Fname (get)` | 16 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FollowForum.Level (get)` | 21 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `FollowForum.Exp (get)` | 26 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Forums/FollowForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FollowForums(List<FollowForum>,Boolean)` | 15, 17–18 | — | 完整与最小构造，核对属性、空值及集合归属 |
| `FollowForums.HasMore (get)` | 23 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Forums/Forum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Forum.ToString()` | 64–65 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Forums/ForumDetail.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumDetail.ToString()` | 59–60 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Forums/ForumImage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumImageBytes.IsEmpty (get)` | 16 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ForumImage.Data (get)` | 27 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ForumImage.Format (get)` | 32 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ForumImage.Width (get)` | 37 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ForumImage.Height (get)` | 42 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ForumImage.IsEmpty (get)` | 47 | 47（0–3） | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Forums/ForumLevelInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumLevelInfo.LevelName (get)` | 11 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ForumLevelInfo.UserLevel (get)` | 16 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ForumLevelInfo.IsLike (get)` | 21 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Forums/ForumStatistics.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumStatistics.View (get)` | 11 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ForumStatistics.Thread (get)` | 16 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ForumStatistics.NewMember (get)` | 21 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ForumStatistics.Post (get)` | 26 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ForumStatistics.SignRatio (get)` | 31 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ForumStatistics.AvgTime (get)` | 36 | — | 缺省与显式时间，核对返回值 |
| `ForumStatistics.AvgTimes (get)` | 41 | — | 缺省与显式时间，核对返回值 |
| `ForumStatistics.Recommend (get)` | 46 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Forums/LastReplyers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `LastReplyerUser.NickName (get)` | 33 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `LastReplyerUser.ShowName (get)` | 38 | 38（0–1） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `LastReplyerUser.LogName (get)` | 47–48 | 47（0–1），48（2–3） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `LastReplyerUser.Equals(Object)` | 55 | 55（0–1） | 相同值、不同值与空值，核对相等性和集合行为 |
| `LastReplyerUser.GetHashCode()` | 61 | — | 相同值、不同值与空值，核对相等性和集合行为 |
| `LastReplyer.NickName (get)` | 88 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `LastReplyer.ShowName (get)` | 93 | 93（0–1） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `LastReplyer.LogName (get)` | 98 | 98（0–1） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `LastReplyer.Equals(Object)` | 103 | 103（0–1） | 相同值、不同值与空值，核对相等性和集合行为 |
| `LastReplyer.GetHashCode()` | 109 | — | 相同值、不同值与空值，核对相等性和集合行为 |
| `LastReplyerThread.Text (get)` | 212 | — | 空正文与多片段，核对拼接结果 |
| `LastReplyerThread.AuthorId (get)` | 217 | — | 缺省与非零标识，核对来源和转换 |
| `LastReplyerThread.Equals(Object)` | 222 | 222（0–1） | 相同值、不同值与空值，核对相等性和集合行为 |
| `LastReplyerThread.GetHashCode()` | 228 | — | 相同值、不同值与空值，核对相等性和集合行为 |
| `LastReplyers(List<LastReplyerThread>,LastReplyersPage,Forum)` | — | 241（0），246（2） | page、forum 的边界或空值，核对异常类型与参数名 |
| `LastReplyers.HasMore (get)` | 251 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Forums/MemberUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `MemberUser.UserName (get)` | 13 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `MemberUser.Portrait (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `MemberUser.Level (get)` | 23 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `MemberUsersPage.CurrentPage (get)` | 34 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `MemberUsersPage.TotalPage (get)` | 39 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `MemberUsersPage.HasMore (get)` | 44 | — | 有无下一页的分页数据，核对翻页标志 |
| `MemberUsersPage.HasPrevious (get)` | 49 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `MemberUsers(List<MemberUser>,MemberUsersPage)` | 55 | 60（0–1） | page 的边界或空值，核对异常类型与参数名 |
| `MemberUsers.Page (get)` | 60 | — | page 的边界或空值，核对异常类型与参数名 |
| `MemberUsers.HasMore (get)` | 65 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Forums/RankForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RankForum.Fname (get)` | 13 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RankForum.SignNum (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RankForum.MemberNum (get)` | 23 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RankForum.HasBaWu (get)` | 28 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RankForumsPage.CurrentPage (get)` | 39 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RankForumsPage.TotalPage (get)` | 44 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RankForumsPage.HasMore (get)` | 49 | — | 有无下一页的分页数据，核对翻页标志 |
| `RankForumsPage.HasPrevious (get)` | 54 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RankForums(List<RankForum>,RankForumsPage)` | 60 | 65（0–1） | page 的边界或空值，核对异常类型与参数名 |
| `RankForums.Page (get)` | 65 | — | page 的边界或空值，核对异常类型与参数名 |
| `RankForums.HasMore (get)` | 70 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Forums/RecomStatus.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecomStatus.TotalRecommendNum (get)` | 11 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecomStatus.UsedRecommendNum (get)` | 16 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Forums/RoomList.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RoomList(List<Dictionary<String,Object>>)` | 14, 16 | — | 完整与最小构造，核对属性、空值及集合归属 |
| `RoomList(IEnumerable<Dictionary<String,Object>>)` | 22, 24 | — | 完整与最小构造，核对属性、空值及集合归属 |

`AioTieba4DotNet/Models/Forums/SelfFollowForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForum.Fid (get)` | 11 | — | 缺省与非零标识，核对来源和转换 |
| `SelfFollowForum.Fname (get)` | 16 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SelfFollowForum.Level (get)` | 21 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SelfFollowForum.IsSigned (get)` | 26 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Forums/SelfFollowForumV1.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForumV1.Fid (get)` | 11 | — | 缺省与非零标识，核对来源和转换 |
| `SelfFollowForumV1.Fname (get)` | 16 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SelfFollowForumV1.Level (get)` | 21 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Forums/SelfFollowForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForums.HasMore (get)` | 23 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Forums/SelfFollowForumsV1.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForumsV1(List<SelfFollowForumV1>,SelfFollowForumsV1Page)` | 15, 17–19 | — | page 的边界或空值，核对异常类型与参数名 |
| `SelfFollowForumsV1.Page (get)` | 24 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SelfFollowForumsV1.HasMore (get)` | 29 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Forums/SelfFollowForumsV1Page.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SelfFollowForumsV1Page.CurrentPage (get)` | 11 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SelfFollowForumsV1Page.TotalPage (get)` | 16 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SelfFollowForumsV1Page.HasMore (get)` | 21 | — | 有无下一页的分页数据，核对翻页标志 |
| `SelfFollowForumsV1Page.HasPrevious (get)` | 26 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Forums/SquareForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SquareForum.Fid (get)` | 13 | — | 缺省与非零标识，核对来源和转换 |
| `SquareForum.Fname (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SquareForum.MemberNum (get)` | 23 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SquareForum.PostNum (get)` | 28 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SquareForum.IsFollowed (get)` | 33 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SquareForum.Equals(Object)` | 38 | 38（0–1） | 相同值、不同值与空值，核对相等性和集合行为 |
| `SquareForum.GetHashCode()` | 44 | — | 相同值、不同值与空值，核对相等性和集合行为 |
| `SquareForumsPage.PageSize (get)` | 56 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SquareForumsPage.CurrentPage (get)` | 61 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SquareForumsPage.TotalPage (get)` | 66 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SquareForumsPage.TotalCount (get)` | 71 | — | 空集合和多条记录，核对计数 |
| `SquareForumsPage.HasMore (get)` | 76 | — | 有无下一页的分页数据，核对翻页标志 |
| `SquareForumsPage.HasPrevious (get)` | 81 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `SquareForums(List<SquareForum>,SquareForumsPage)` | 87 | 92（0–1） | page 的边界或空值，核对异常类型与参数名 |
| `SquareForums.Page (get)` | 92 | — | page 的边界或空值，核对异常类型与参数名 |
| `SquareForums.HasMore (get)` | 97 | — | 有无下一页的分页数据，核对翻页标志 |

</details>

<details>
<summary>模型 · Messages（17 项）</summary>

`AioTieba4DotNet/Models/Messages/WsMessage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMessage.GroupId (get)` | 14 | — | 缺省与非零标识，核对来源和转换 |
| `WsMessage.GroupType (get)` | 20 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `WsMessage.GroupTypeValue (get)` | 26–28 | 26（0–1） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `WsMessage.MsgId (get)` | 34 | — | 缺省与非零标识，核对来源和转换 |
| `WsMessage.MsgType (get)` | 40 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `WsMessage.MsgTypeValue (get)` | 46–48 | 46（0–1） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `WsMessage.Text (get)` | 54 | — | 空正文与多片段，核对拼接结果 |
| `WsMessage.User (get)` | 60 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `WsMessage.CreateTime (get)` | 66 | — | 缺省与显式时间，核对返回值 |

`AioTieba4DotNet/Models/Messages/WsMsgGroup.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMsgGroup.GroupId (get)` | 12 | — | 缺省与非零标识，核对来源和转换 |
| `WsMsgGroup.GroupType (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `WsMsgGroup.GroupTypeValue (get)` | 24–26 | 24（0–1） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `WsMsgGroup.Messages (get)` | 32 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Messages/WsMsgGroupInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMsgGroupInfo.GroupId (get)` | 12 | — | 缺省与非零标识，核对来源和转换 |
| `WsMsgGroupInfo.GroupType (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `WsMsgGroupInfo.LastMessageId (get)` | 24 | — | 缺省与非零标识，核对来源和转换 |

`AioTieba4DotNet/Models/Messages/WsMsgGroups.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `WsMsgGroups(List<WsMsgGroup>)` | 8 | — | 完整与最小构造，核对属性、空值及集合归属 |

</details>

<details>
<summary>模型 · Shared（26 项）</summary>

`AioTieba4DotNet/Models/Shared/Containers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Containers·1(IEnumerable<T>)` | 28, 30–32 | 30（0–1） | 完整与最小构造，核对属性、空值及集合归属 |
| `Containers·1.GetEnumerator()` | 50 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `Containers·1.Add(T)` | 70–71 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `Containers·1.SetItem(Int32,T)` | 81 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `Containers·1.RemoveAt(Int32)` | 91 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `Containers·1.Any()` | 100 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |

`AioTieba4DotNet/Models/Shared/UserInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserInfo.Uk (get)` | 121 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserInfo.NickName (get)` | 131 | 131（0–1） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserInfo.ShowName (get)` | 140–142 | 140（0–1），141（2–3） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserInfo.LogName (get)` | 153–155 | 153（0–1），154（2–3） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserInfo.UserIdComparer (get)` | 162 | — | 缺省与非零标识，核对来源和转换 |
| `UserInfo.ToString()` | 170–172 | 170（0–1），171（2–3） | 缺省与已填样例，核对文本及敏感字段边界 |
| `UserInfo.Equals(Object)` | 182–183 | 182（0–5） | 相同值、不同值与空值，核对相等性和集合行为 |
| `UserInfo.GetHashCode()` | 192 | — | 相同值、不同值与空值，核对相等性和集合行为 |
| `UserInfo.Equals(UserInfo,UserInfo)` | 199–202 | 199（0–1），200（2–3），201（4–5） | 相同值、不同值与空值，核对相等性和集合行为 |
| `UserInfo.GetHashCode(UserInfo)` | 207 | — | 相同值、不同值与空值，核对相等性和集合行为 |

`AioTieba4DotNet/Models/Shared/UserList.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserList(List<UserInfo>,PageT)` | 15, 17–18 | — | 完整与最小构造，核对属性、空值及集合归属 |
| `UserList.Page (get)` | 23 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Shared/VoteInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VoteInfo.Title (get)` | 11 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `VoteInfo.IsMulti (get)` | 16 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `VoteInfo.Options (get)` | 21 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `VoteInfo.TotalVotes (get)` | 26 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `VoteInfo.TotalUsers (get)` | 31 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `VoteInfo.ToString()` | 39–41 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Shared/VoteOption.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VoteOption.VoteNum (get)` | 11 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `VoteOption.Text (get)` | 16 | — | 空正文与多片段，核对拼接结果 |

</details>

<details>
<summary>模型 · Threads（68 项）</summary>

`AioTieba4DotNet/Models/Threads/Comment.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Comment.Content (get)` | 13 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Comment.Text (get)` | 18 | — | 空正文与多片段，核对拼接结果 |
| `Comment.Fid (get)` | 23 | — | 缺省与非零标识，核对来源和转换 |
| `Comment.Fname (get)` | 28 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Comment.Tid (get)` | 33 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Comment.Ppid (get)` | 38 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Comment.Pid (get)` | 43 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Comment.User (get)` | 48 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Comment.AuthorId (get)` | 53 | — | 缺省与非零标识，核对来源和转换 |
| `Comment.ReplyToId (get)` | 58 | — | 缺省与非零标识，核对来源和转换 |
| `Comment.Floor (get)` | 63 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Comment.Agree (get)` | 68 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Comment.Disagree (get)` | 73 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Comment.CreateTime (get)` | 78 | — | 缺省与显式时间，核对返回值 |
| `Comment.IsThreadAuthor (get)` | 83 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Threads/Comments.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Comments.HasMore (get)` | 36 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Threads/ForumT.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ForumT.ToString()` | 59–60 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Threads/PageT.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `PageT.ToString()` | 44–45 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Threads/Post.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Post.Text (get)` | 18 | 18（0–1） | 空正文与多片段，核对拼接结果 |

`AioTieba4DotNet/Models/Threads/Posts.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Posts.HasMore (get)` | 31 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Threads/Recover.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Recover.Text (get)` | 12 | — | 空正文与多片段，核对拼接结果 |
| `Recover.Tid (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Recover.Pid (get)` | 24 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Recover.User (get)` | 30 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Recover.OperatorShowName (get)` | 36 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Recover.OperatorTime (get)` | 42 | — | 缺省与显式时间，核对返回值 |
| `Recover.IsFloor (get)` | 48 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Recover.IsHide (get)` | 54 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Threads/RecoverInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverInfo.Content (get)` | 14 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecoverInfo.Title (get)` | 20 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecoverInfo.Tid (get)` | 26 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecoverInfo.Pid (get)` | 32 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecoverInfo.User (get)` | 38 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecoverInfo.Text (get)` | 44 | 44（0–1） | 空正文与多片段，核对拼接结果 |

`AioTieba4DotNet/Models/Threads/RecoverPage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverPage.PageSize (get)` | 12 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecoverPage.CurrentPage (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecoverPage.HasMore (get)` | 24 | — | 有无下一页的分页数据，核对翻页标志 |
| `RecoverPage.HasPrevious (get)` | 30 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Threads/RecoverUser.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RecoverUser.UserName (get)` | 12 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecoverUser.Portrait (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecoverUser.NickNameNew (get)` | 24 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecoverUser.NickName (get)` | 30 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecoverUser.ShowName (get)` | 36 | 36（0–1） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecoverUser.LogName (get)` | 46–47 | 46（0–1），47（2–3） | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RecoverUser.ToString()` | 54 | 54（0–1） | 缺省与已填样例，核对文本及敏感字段边界 |
| `RecoverUser.Equals(Object)` | 60–61 | 60（0–1） | 相同值、不同值与空值，核对相等性和集合行为 |
| `RecoverUser.GetHashCode()` | 67 | — | 相同值、不同值与空值，核对相等性和集合行为 |

`AioTieba4DotNet/Models/Threads/Recovers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Recovers(List<Recover>,RecoverPage)` | 15, 17–19 | — | page 的边界或空值，核对异常类型与参数名 |
| `Recovers.Page (get)` | 25 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Recovers.HasMore (get)` | 31 | — | 有无下一页的分页数据，核对翻页标志 |

`AioTieba4DotNet/Models/Threads/ShareThread.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ShareThread.Text (get)` | 14 | 14（0–1） | 空正文与多片段，核对拼接结果 |
| `ShareThread.ToString()` | 62–63 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Threads/TabMap.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TabMap()` | 15, 17 | — | 完整与最小构造，核对属性、空值及集合归属 |
| `TabMap(IEnumerable<KeyValuePair<String,Int32>>)` | 23, 25–27 | — | map 的边界或空值，核对异常类型与参数名 |
| `TabMap.Map (get)` | 33 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `TabMap.Item (get)` | 36 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `TabMap.Keys (get)` | 39 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `TabMap.Values (get)` | 42 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `TabMap.Count (get)` | 45 | — | 空集合和多条记录，核对计数 |
| `TabMap.ContainsKey(String)` | 50 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `TabMap.TryGetValue(String,Int32&)` | 56 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `TabMap.GetEnumerator()` | 62 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |
| `TabMap.GetEnumerator()` | 68 | — | 空集合、单项和多项输入，核对返回值及可见顺序 |

`AioTieba4DotNet/Models/Threads/Thread.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Thread.Text (get)` | 20 | 20（0–1） | 空正文与多片段，核对拼接结果 |
| `Thread.IsHelp (get)` | 95 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `Thread.ToString()` | 153–154 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Threads/Threads.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Threads.HasMore (get)` | 33 | — | 有无下一页的分页数据，核对翻页标志 |
| `Threads.ToString()` | 41–46, 48 | 46（0–1） | 缺省与已填样例，核对文本及敏感字段边界 |

</details>

<details>
<summary>模型 · Users（61 项）</summary>

`AioTieba4DotNet/Models/Users/AtMessage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AtMessage.Content (get)` | 13 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `AtMessage.Fname (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `AtMessage.ThreadId (get)` | 23 | — | 缺省与非零标识，核对来源和转换 |
| `AtMessage.PostId (get)` | 28 | — | 缺省与非零标识，核对来源和转换 |
| `AtMessage.Replyer (get)` | 33 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `AtMessage.IsFloor (get)` | 38 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `AtMessage.IsFirstPost (get)` | 43 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `AtMessage.Time (get)` | 48 | — | 缺省与显式时间，核对返回值 |

`AioTieba4DotNet/Models/Users/AtMessages.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AtMessages(List<AtMessage>,PageT)` | 16, 18–19 | — | 完整与最小构造，核对属性、空值及集合归属 |
| `AtMessages.Page (get)` | 24 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Users/BlacklistOldUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlacklistOldUsers(List<BlacklistOldUser>,PageT)` | 16, 18–19 | — | 完整与最小构造，核对属性、空值及集合归属 |
| `BlacklistOldUsers.Page (get)` | 25 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Users/BlacklistUser.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlacklistUser.BlockFollow (get)` | 13 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BlacklistUser.BlockInteract (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `BlacklistUser.BlockChat (get)` | 23 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Users/BlacklistUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `BlacklistUsers(List<BlacklistUser>)` | 14, 16 | — | 完整与最小构造，核对属性、空值及集合归属 |

`AioTieba4DotNet/Models/Users/Homepage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Homepage(List<UserThread>,UserInfoPf)` | 15, 17–18 | — | 完整与最小构造，核对属性、空值及集合归属 |
| `Homepage.User (get)` | 24 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Users/LoginResult.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `LoginResult.User (get)` | 13 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `LoginResult.Tbs (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Users/RankUser.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RankUser.UserName (get)` | 12 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RankUser.Level (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RankUser.Exp (get)` | 24 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `RankUser.IsVip (get)` | 30 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Users/RankUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RankUsers(List<RankUser>,PageT)` | 16, 18–19 | — | 完整与最小构造，核对属性、空值及集合归属 |
| `RankUsers.Page (get)` | 25 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Users/ReplyMessage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ReplyMessage.Content (get)` | 13 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ReplyMessage.Fname (get)` | 18 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ReplyMessage.ThreadId (get)` | 23 | — | 缺省与非零标识，核对来源和转换 |
| `ReplyMessage.QuotePostId (get)` | 28 | — | 缺省与非零标识，核对来源和转换 |
| `ReplyMessage.PostId (get)` | 33 | — | 缺省与非零标识，核对来源和转换 |
| `ReplyMessage.Replyer (get)` | 38 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ReplyMessage.QuoteUser (get)` | 43 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ReplyMessage.ThreadAuthorUser (get)` | 48 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ReplyMessage.IsFloor (get)` | 53 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `ReplyMessage.Time (get)` | 58 | — | 缺省与显式时间，核对返回值 |

`AioTieba4DotNet/Models/Users/ReplyMessages.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ReplyMessages(List<ReplyMessage>,PageT)` | 16, 18–19 | — | 完整与最小构造，核对属性、空值及集合归属 |
| `ReplyMessages.Page (get)` | 24 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Users/UserPost.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserPost.ToString()` | 52–53 | — | 缺省与已填样例，核对文本及敏感字段边界 |

`AioTieba4DotNet/Models/Users/UserPostGroups.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserPostGroups(IEnumerable<UserPosts>)` | 22, 24 | — | 完整与最小构造，核对属性、空值及集合归属 |

`AioTieba4DotNet/Models/Users/UserPosts.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserPosts(IEnumerable<UserPost>,Int64,Int64)` | 28, 30–32 | — | 完整与最小构造，核对属性、空值及集合归属 |

`AioTieba4DotNet/Models/Users/UserThread.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserThread.Contents (get)` | 14 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserThread.Title (get)` | 19 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserThread.Fid (get)` | 24 | — | 缺省与非零标识，核对来源和转换 |
| `UserThread.Fname (get)` | 29 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserThread.Tid (get)` | 34 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserThread.Pid (get)` | 39 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserThread.User (get)` | 44 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserThread.Type (get)` | 49 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserThread.VoteInfo (get)` | 54 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserThread.ViewNum (get)` | 59 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserThread.ReplyNum (get)` | 64 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserThread.ShareNum (get)` | 69 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserThread.Agree (get)` | 74 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserThread.Disagree (get)` | 79 | — | 通过真实模型构造与读取，核对缺省值和显式值 |
| `UserThread.CreateTime (get)` | 84 | — | 缺省与显式时间，核对返回值 |
| `UserThread.Text (get)` | 89 | 89（0–1） | 空正文与多片段，核对拼接结果 |
| `UserThread.IsHelp (get)` | 94 | — | 通过真实模型构造与读取，核对缺省值和显式值 |

`AioTieba4DotNet/Models/Users/UserThreads.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UserThreads(List<UserThread>)` | 14, 16 | — | 完整与最小构造，核对属性、空值及集合归属 |
| `UserThreads(IEnumerable<UserThread>)` | 22, 24 | — | 完整与最小构造，核对属性、空值及集合归属 |

`AioTieba4DotNet/Models/Users/VirtualImagePf.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `VirtualImagePf.ToString()` | 24 | — | 缺省与已填样例，核对文本及敏感字段边界 |

</details>

<details>
<summary>请求与响应 · Admins（27 项）</summary>

`AioTieba4DotNet/Api/AddBaWu/AddBaWu.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AddBaWu(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `AddBaWu.ParseResponse(String)` | 10–11 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 17–24, 26–29 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/AddBawuBlacklist/AddBawuBlacklist.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AddBawuBlacklist(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `AddBawuBlacklist.ParseResponse(String)` | 10–11 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 16–22, 24–27 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/Block/Block.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RequestAsync · MoveNext` | — | 31（0） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/DelBaWu/DelBaWu.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelBaWu(ITiebaHttpCore)` | 10 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `DelBaWu.ParseBody(String)` | 14–15 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 29–36, 38–39, 41–42 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/DelBawuBlacklist/DelBawuBlacklist.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelBawuBlacklist(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `DelBawuBlacklist.ParseResponse(String)` | 10–11 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 16–22, 24–27 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetBawuBlacklist/GetBawuBlacklist.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBawuBlacklist(ITiebaHttpCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 13, 15–18 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetBawuInfo/GetBawuInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBawuInfo(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetBawuInfo.PackProto(UInt64)` | 15–21, 23 | — | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetBawuInfo.ParseResponse(Byte[])` | 28–30 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestHttpAsync · MoveNext` | 35–37, 39–41 | — | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 45–48 | — | 预构造帧与失败响应，核对 WebSocket 请求和回传 |

`AioTieba4DotNet/Api/GetBawuPerm/GetBawuPerm.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBawuPerm.ParseResponse(String)` | — | 14（0） | 脱敏成功、缺字段与错误响应，核对映射和异常 |

`AioTieba4DotNet/Api/GetBawuPostlogs/GetBawuPostlogs.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBawuPostlogs(ITiebaHttpCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 18–22 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `GetBawuPostlogs.BuildParameters(String,Int32,String,BawuSearchType,Nullable<DateTimeOffset>,Nullable<DateTimeOffset>,Int32)` | 27–30, 32–33, 35, 37–39, 42, 44–46, 49 | 32（0–1），35（2–3），38（4–5），42（6–7），44（8–9） | 最小与可选参数组合，核对请求字段及省略规则 |

`AioTieba4DotNet/Api/GetBawuUserlogs/GetBawuUserlogs.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBawuUserlogs(ITiebaHttpCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 18–22 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `GetBawuUserlogs.BuildParameters(String,Int32,String,BawuSearchType,Nullable<DateTimeOffset>,Nullable<DateTimeOffset>,Int32)` | 27–30, 32–33, 35, 37–39, 42, 44–46, 49 | 32（0–1），35（2–3），38（4–5），42（6–7），44（8–9） | 最小与可选参数组合，核对请求字段及省略规则 |

</details>

<details>
<summary>请求与响应 · Client（12 项）</summary>

`AioTieba4DotNet/Api/InitWebSocket/InitWebSocket.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `InitWebSocket(ITiebaWsCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 14–16, 18–21 | 14（0–1） | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `InitWebSocket.ParseResponse(Byte[])` | 25–27 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |

`AioTieba4DotNet/Api/InitZId/InitZId.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `InitZId(ITiebaHttpCore)` | 17 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 32–54, 63–66 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `<RequestAsync>b__0` | 55–62 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `InitZId.ParseBody(String)` | 70–88, 90–91 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `InitZId.GetMd5Hash(String)` | 104, 106 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `InitZId.Compress(Byte[])` | 116–122 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/Sync/Sync.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Sync(ITiebaHttpCore)` | 11 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `Sync.ParseBody(String)` | 15, 17–18, 20 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 29–38 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

</details>

<details>
<summary>请求与响应 · Forums（56 项）</summary>

`AioTieba4DotNet/Api/DislikeForum/DislikeForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DislikeForum(ITiebaHttpCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 12–18, 20–24 | 12（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `DislikeForum.CreateDislikePayload(UInt64)` | 28–37, 39 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetCid/GetCid.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RequestAsync · MoveNext` | 12, 21, 30 | 11（0），20（2），23（10），25（4），27（8） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetDislikeForums/GetDislikeForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetDislikeForums(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetDislikeForums.PackProto(Account,Int32,Int32)` | 15–23, 25 | — | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetDislikeForums.ParseResponse(Byte[])` | 30–32 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestHttpAsync · MoveNext` | 37–39, 41–43 | — | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 47–50 | — | 预构造帧与失败响应，核对 WebSocket 请求和回传 |

`AioTieba4DotNet/Api/GetFollowForums/GetFollowForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetFollowForums(ITiebaHttpCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetFollowForums.ParseResponse(String)` | 12–13 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 19–26, 28–31 | 19（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetForum/GetForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetForum.ParseBody(String)` | — | 18（0），19（2） | 脱敏成功、缺字段与错误响应，核对映射和异常 |

`AioTieba4DotNet/Api/GetForumLevel/GetForumLevel.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetForumLevel(ITiebaHttpCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetForumLevel.PackProto(Account,UInt64)` | 15–22, 24 | — | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetForumLevel.ParseResponse(Byte[])` | 29–31 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 36–38, 40–42 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetImages/GetImages.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RequestAsync · MoveNext` | 19–21 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `RequestCoreAsync · MoveNext` | 36 | 35（0），38（2） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetLastReplyers/GetLastReplyers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetLastReplyers.PackProto(String,Int32,Int32,ThreadSortType,Boolean)` | — | 17（0） | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetLastReplyers.ParseResponse(Byte[])` | 36–38 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestHttpAsync · MoveNext` | 48–49 | — | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 54–57 | — | 预构造帧与失败响应，核对 WebSocket 请求和回传 |

`AioTieba4DotNet/Api/GetMemberUsers/GetMemberUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetMemberUsers(ITiebaHttpCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 12–15, 17–20 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetRankForums/GetRankForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetRankForums(ITiebaHttpCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 13–16, 18–21 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetRecomStatus/GetRecomStatus.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetRecomStatus(ITiebaHttpCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 12–19, 21–24 | 12（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetRoomListByFid/GetRoomListByFid.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetRoomListByFid(ITiebaHttpCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetRoomListByFid.ParseRoomList(String)` | 14–18, 20, 22–23, 26–27, 30 | 16（0–1），17（2–3），20（8–9），23（4–5），26（6–7） | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 35–41, 43–47 | 35（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetSelfFollowForums/GetSelfFollowForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RequestAsync · MoveNext` | — | 18（0, 2） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetSelfFollowForumsV1/GetSelfFollowForumsV1.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetSelfFollowForumsV1(ITiebaHttpCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetSelfFollowForumsV1.ParseResponse(String)` | 13–15, 17 | 14（0–3） | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 22, 24–27 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetSquareForums/GetSquareForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetSquareForums.ParseResponse(Byte[])` | 31–33 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestHttpAsync · MoveNext` | 44–45 | — | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 50–53 | — | 预构造帧与失败响应，核对 WebSocket 请求和回传 |

`AioTieba4DotNet/Api/GetStatistics/GetStatistics.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetStatistics(ITiebaHttpCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 13–18, 20–24 | 13（0–3），23（4–5） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/LikeForum/LikeForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `LikeForum(ITiebaHttpCore)` | 10 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `LikeForum.ParseBody(String)` | 14, 16–17, 19–20, 23 | 17（0–1），20（2–5） | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 34–37, 39–42 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/SearchExact/SearchExact.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SearchExact(ITiebaHttpCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 14–23, 25–28 | 14（0–1） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/Sign/Sign.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Sign(ITiebaHttpCore)` | 10 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `Sign.ValidateSignedBonus(String)` | 14–18 | 15（0–1），16（2–3） | 合法边界及越界输入，核对异常与参数名 |
| `RequestAsync · MoveNext` | 28–34, 36–40 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/SignForums/SignForums.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SignForums.ValidateNestedError(JObject)` | 32, 36 | 31（0），35（2），36（4–5） | 合法边界及越界输入，核对异常与参数名 |

`AioTieba4DotNet/Api/SignGrowth/SignGrowth.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SignGrowth(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 10, 12–15, 17–21 | 12（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/UndislikeForum/UndislikeForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UndislikeForum(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 10–15, 17–21 | 10（0–7） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/UnlikeForum/UnlikeForum.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UnlikeForum(ITiebaHttpCore)` | 10 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 20–25, 27–31 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

</details>

<details>
<summary>请求与响应 · Messages（21 项）</summary>

`AioTieba4DotNet/Api/GetAts/GetAts.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetAts(ITiebaHttpCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetAts.ParseBody(String)` | 12–13 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 18–23, 25–28 | 18（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetGroupMsg/GetGroupMsg.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetGroupMsg(ITiebaWsCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 16–18, 20–23 | 16（0–1） | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `GetGroupMsg.PackProto(Account,IReadOnlyList<Int64>,IReadOnlyList<Int64>,Int32)` | 28–32, 34–38, 40 | 34（2–3），35（0–1） | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetGroupMsg.ParseResponse(Byte[])` | 45–47 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |

`AioTieba4DotNet/Api/GetReplys/GetReplys.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetReplys(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetReplys.PackProto(Account,Int32)` | 15–22, 24 | — | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetReplys.ParseBody(Byte[])` | 29–31 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 36–37 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `RequestHttpAsync · MoveNext` | 41–46 | — | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 50–53 | — | 预构造帧与失败响应，核对 WebSocket 请求和回传 |

`AioTieba4DotNet/Api/SendMsg/SendMsg.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SendMsg(ITiebaWsCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 13–16 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `SendMsg.PackProto(Int64,String,Int64)` | 20–26, 28 | — | 最小与可选参数组合，核对请求字段及省略规则 |
| `SendMsg.ParseResponse(Byte[])` | 33–37 | 35（0–5） | 脱敏成功、缺字段与错误响应，核对映射和异常 |

`AioTieba4DotNet/Api/SetMsgReaded/SetMsgReaded.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SetMsgReaded(ITiebaWsCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 14–18 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `SetMsgReaded.PackProto(Int64,Int64,Int64)` | 22–28, 30 | — | 最小与可选参数组合，核对请求字段及省略规则 |
| `SetMsgReaded.ParseResponse(Byte[])` | 35–37 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |

</details>

<details>
<summary>请求与响应 · Threads（61 项）</summary>

`AioTieba4DotNet/Api/AddPost/AddPost.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AddPost(ITiebaHttpCore,ITiebaWsCore)` | 12 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `AddPost.PackProto(Account,String,UInt64,Int64,String,String)` | 19–20, 22–94 | 22（0–7） | 最小与可选参数组合，核对请求字段及省略规则 |
| `AddPost.ParseBody(Byte[])` | 99–100, 102–104 | 102（0–5） | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestHttpAsync · MoveNext` | 120–122, 124, 126–128 | 121（0–1） | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 143–145, 147–149 | 144（0–1） | 预构造帧与失败响应，核对 WebSocket 请求和回传 |

`AioTieba4DotNet/Api/Agree/Agree.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Agree(ITiebaHttpCore)` | 10 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 25, 27–38, 40–44 | 25（0–3），27（4–19） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/DelPost/DelPost.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelPost(ITiebaHttpCore)` | 10 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `DelPost.ParseBody(String)` | 14–15 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 28–35, 37–40 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/DelPosts/DelPosts.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelPosts(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `DelPosts.ParseResult(String)` | 10–11 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 17–20, 22–25, 27–30 | 17（0–1） | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `<RequestAsync>b__2_0` | 21 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/DelThread/DelThread.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelThread(ITiebaHttpCore)` | 10 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `DelThread.ParseBody(String)` | 14–15 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 29–36, 38–41 | 29（0–1） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/DelThreads/DelThreads.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelThreads(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `DelThreads.ParseResult(String)` | 10–11 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 17–21, 23–24, 26–29 | 17（0–1） | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `<RequestAsync>b__2_0` | 22 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetComments/GetComments.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetComments.PackProto(Int64,Int64,Int32,Boolean,String)` | 34 | 21（1），33（2） | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetComments.ParseBody(Byte[])` | — | 44（1, 3） | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `GetComments.ExtractWsBody(WSRes)` | 53–54 | 51（0），52（3–4） | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `GetComments.ParseWsBody(Byte[])` | 65, 67–68 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestHttpAsync · MoveNext` | 84–85, 87–89 | 84（0–1） | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | — | 103（1） | 预构造帧与失败响应，核对 WebSocket 请求和回传 |

`AioTieba4DotNet/Api/GetRecoverInfo/GetRecoverInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetRecoverInfo(ITiebaHttpCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetRecoverInfo.ParseResponse(String)` | 13–14 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 20–27, 29–32 | 20（0–1） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetRecovers/GetRecovers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetRecovers(ITiebaHttpCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetRecovers.ParseResponse(String)` | 12–13 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 19–26, 28–29, 31–34 | 28（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetTabMap/GetTabMap.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetTabMap(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetTabMap.PackProto(Account,String)` | 15–22, 24 | — | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetTabMap.ParseResponse(Byte[])` | 29–31 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestHttpAsync · MoveNext` | 36–38, 40–42 | — | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 46–49 | — | 预构造帧与失败响应，核对 WebSocket 请求和回传 |

`AioTieba4DotNet/Api/GetThreadPosts/GetThreadPosts.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetThreadPosts.PackProto(Int64,Int32,Int32,Int32,Boolean,Boolean,Int32,Boolean,String)` | — | 28（2） | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetThreadPosts.ExtractWsBody(WSRes)` | — | 61（0），62（3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `RequestHttpAsync · MoveNext` | — | 101（0） | 记录 HTTP 请求，核对字段及错误响应 |

`AioTieba4DotNet/Api/GetThreads/GetThreads.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetThreads.PackProto(String,Int32,Int32,Int32,Int32)` | — | 21（0） | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetThreads.ExtractWsBody(WSRes)` | — | 50（0），51（3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/Move/Move.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Move(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `Move.ParseResult(String)` | 10–11 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 17–18, 20–27, 29–32 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/Recommend/Recommend.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Recommend(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `Recommend.ParseResult(String)` | 10–12, 14 | 11（0–5），12（6–11） | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 19–22, 24–28 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/Recover/Recover.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Recover(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `Recover.ParseResult(String)` | 10–11 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 17–26, 28–31 | 17（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/SetThreadPrivacy/SetThreadPrivacy.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SetThreadPrivacy(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `SetThreadPrivacy.ParseResult(String)` | 10–11 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 17–24, 26–29 | 17（0–1） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/Top/Top.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Top(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `Top.ParseResult(String)` | 10–11 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 17–26, 28–31 | 17（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/Ungood/Ungood.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Ungood(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `Ungood.ParseResult(String)` | 10–11 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 17–24, 26–29 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

</details>

<details>
<summary>请求与响应 · Users（86 项）</summary>

`AioTieba4DotNet/Api/AddBlacklistOld/AddBlacklistOld.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `AddBlacklistOld(ITiebaHttpCore)` | 7 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 11–14, 16–20 | 11（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `AddBlacklistOld.ParseResponse(String)` | 24–29 | 25（0–3），27（4–7） | 脱敏成功、缺字段与错误响应，核对映射和异常 |

`AioTieba4DotNet/Api/DelBlacklistOld/DelBlacklistOld.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `DelBlacklistOld(ITiebaHttpCore)` | 7 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 11–14, 16–20 | 11（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `DelBlacklistOld.ParseResponse(String)` | 24–29 | 25（0–3），27（4–7） | 脱敏成功、缺字段与错误响应，核对映射和异常 |

`AioTieba4DotNet/Api/FollowUser/FollowUser.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `FollowUser(ITiebaHttpCore)` | 10 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 20–25, 27–31 | 20（0–7） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetBlacklist/GetBlacklist.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBlacklist(ITiebaHttpCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetBlacklist.ParseBody(String)` | 12–13 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 18–21, 23–26 | 18（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetBlacklistOld/GetBlacklistOld.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetBlacklistOld(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestHttpAsync · MoveNext` | 15–17, 19–21 | — | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 25–28 | — | 预构造帧与失败响应，核对 WebSocket 请求和回传 |
| `GetBlacklistOld.PackProto(Account,Int32,Int32)` | 32–40, 42 | — | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetBlacklistOld.ParseResponse(Byte[])` | 47–49 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |

`AioTieba4DotNet/Api/GetFans/GetFans.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetFans(ITiebaHttpCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetFans.ParseBody(String)` | 13–16, 18 | 14（0–1） | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 23–29, 31–34 | 23（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetFollows/GetFollows.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetFollows(ITiebaHttpCore)` | 14 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetFollows.ParseBody(String)` | 18, 20–21, 23–25, 27, 29 | 20（0–3），23（4–5），24（6–7），25（8–9） | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 41–47, 49–52 | 41（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetRankUsers/GetRankUsers.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetRankUsers(ITiebaHttpCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 12–15, 17–20 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetSelfInfoInitNickname/GetSelfInfoInitNickname.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetSelfInfoInitNickname(ITiebaHttpCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetSelfInfoInitNickname.ParseBody(String)` | 13–15 | 14（0–1） | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 20–23, 25–28 | 20（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetSelfInfoMoIndex/GetSelfInfoMoIndex.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetSelfInfoMoIndex(ITiebaHttpCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetSelfInfoMoIndex.ParseBody(String)` | 13–15 | 14（0–1） | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 20, 22–25 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetUInfoGetUserInfoApp/GetUInfoGetUserInfoApp.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetUInfoGetUserInfoApp(ITiebaHttpCore,ITiebaWsCore)` | 14 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetUInfoGetUserInfoApp.PackProto(Int32)` | 20–21 | — | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetUInfoGetUserInfoApp.ParseBody(Byte[])` | 26–27, 29–30 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `GetUInfoGetUserInfoApp.RequestAsync(Int32,CT)` | 41 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `RequestHttpAsync · MoveNext` | 46–51 | — | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 55–58 | — | 预构造帧与失败响应，核对 WebSocket 请求和回传 |

`AioTieba4DotNet/Api/GetUInfoGetUserInfoWeb/GetUInfoGetUserInfoWeb.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetUInfoGetUserInfoWeb(ITiebaHttpCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 13–17 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `GetUInfoGetUserInfoWeb.ParseResponse(String)` | 21–24 | 22（0–1） | 脱敏成功、缺字段与错误响应，核对映射和异常 |

`AioTieba4DotNet/Api/GetUInfoPanel/GetUInfoPanel.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetUInfoPanel(ITiebaHttpCore)` | 13 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetUInfoPanel.ParseBody(String)` | 17, 19–20, 22 | 19（0–1），20（2–3） | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 34–43 | 34（0–1） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetUInfoUserJson/GetUInfoUserJson.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetUInfoUserJson(ITiebaHttpCore)` | 13 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetUInfoUserJson.ParseBody(String)` | 17–19 | 18（0–1），19（2–3） | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 30–33, 35–36 | 33（0–1） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/GetUserContents/GetPosts.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetPosts(ITiebaHttpCore,ITiebaWsCore)` | 14–16 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetPosts.PackProto(Account,Int32,UInt32,UInt32,String)` | 22–33 | — | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetPosts.ParseBody(Byte[])` | 38–39, 41–42 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestHttpAsync · MoveNext` | 57–59, 61–63 | — | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 77–80 | — | 预构造帧与失败响应，核对 WebSocket 请求和回传 |

`AioTieba4DotNet/Api/GetUserContents/GetUserThreads.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetUserThreads(ITiebaHttpCore,ITiebaWsCore)` | 14–16 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetUserThreads.PackProto(Account,Int32,UInt32,Boolean)` | 22–37 | 22（0–1） | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetUserThreads.ParseBody(Byte[])` | 42–43, 45 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestHttpAsync · MoveNext` | 59–61, 63–65 | — | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 78–81 | — | 预构造帧与失败响应，核对 WebSocket 请求和回传 |

`AioTieba4DotNet/Api/GetUserForumInfo/GetUserForumInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RequestAsync · MoveNext` | — | 14（0, 2） | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `GetUserForumInfo.ParseResponse(String)` | — | 30（0），31（3, 5, 7, 9, 11），36（12） | 脱敏成功、缺字段与错误响应，核对映射和异常 |

`AioTieba4DotNet/Api/Login/Login.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `Login.ParseBody(String)` | — | 19（0），21（2） | 脱敏成功、缺字段与错误响应，核对映射和异常 |

`AioTieba4DotNet/Api/Profile/GetHomepage/GetHomepage.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetHomepage(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestHttpAsync · MoveNext` | 15–17, 19–21 | — | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 25–28 | — | 预构造帧与失败响应，核对 WebSocket 请求和回传 |
| `GetHomepage.PackProto(Int32,Int32)` | 32–41, 43 | — | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetHomepage.ParseResponse(Byte[])` | 48–50 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |

`AioTieba4DotNet/Api/Profile/GetUInfoProfile/GetUInfoProfile.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `GetUInfoProfile·1(ITiebaHttpCore,ITiebaWsCore)` | 15 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `GetUInfoProfile·1.PackProto(TP)` | 21–23, 25–33, 35, 37, 39 | 21（0–5），35（6–9），37（10–11） | 最小与可选参数组合，核对请求字段及省略规则 |
| `GetUInfoProfile·1.ParseBody(Byte[])` | 45–46, 48–49 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `GetUInfoProfile·1.RequestAsync(T,CT)` | 60 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `RequestHttpAsync · MoveNext` | 65–70 | — | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 74–77 | — | 预构造帧与失败响应，核对 WebSocket 请求和回传 |

`AioTieba4DotNet/Api/RemoveFan/RemoveFan.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `RemoveFan(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 10–15, 17–21 | 10（0–7） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/SetBlacklist/SetBlacklist.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SetBlacklist(ITiebaHttpCore)` | 8 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `SetBlacklist.PackProto(Account,Int64,BlacklistType)` | 14–28, 30 | 14（0–5） | 最小与可选参数组合，核对请求字段及省略规则 |
| `SetBlacklist.ParseBody(Byte[])` | 35–37 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |
| `RequestAsync · MoveNext` | 41–47 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/SetNicknameOld/SetNicknameOld.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SetNicknameOld(ITiebaHttpCore)` | 6 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 10–13, 15–18 | — | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/SetProfile/SetProfile.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `SetProfile(ITiebaHttpCore)` | 7 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 12–18, 20–24 | 12（0–3） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

`AioTieba4DotNet/Api/TiebaUid2UserInfo/TiebaUid2UserInfo.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `TiebaUid2UserInfo(ITiebaHttpCore,ITiebaWsCore)` | 9 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestHttpAsync · MoveNext` | 15–17, 19–21 | — | 记录 HTTP 请求，核对字段及错误响应 |
| `RequestWsAsync · MoveNext` | 25–28 | — | 预构造帧与失败响应，核对 WebSocket 请求和回传 |
| `TiebaUid2UserInfo.PackProto(Int64)` | 32–38, 40 | — | 最小与可选参数组合，核对请求字段及省略规则 |
| `TiebaUid2UserInfo.ParseResponse(Byte[])` | 45–47 | — | 脱敏成功、缺字段与错误响应，核对映射和异常 |

`AioTieba4DotNet/Api/UnfollowUser/UnfollowUser.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `UnfollowUser(ITiebaHttpCore)` | 10 | — | 通过请求入口构造最小样例，核对实际请求字段 |
| `RequestAsync · MoveNext` | 20–25, 27–31 | 20（0–7） | 本地处理器模拟成功、失败和取消，核对输入与结果 |

</details>

<details>
<summary>请求与响应 · 公共校验（2 项）</summary>

`AioTieba4DotNet/Api/ApiResponseValidator.cs`

| 成员 | 未命中行 | 未命中分支（序号） | 建议样例 |
| --- | --- | --- | --- |
| `ApiResponseValidator.CheckError(Int32,String)` | — | 10（2） | 本地处理器模拟成功、失败和取消，核对输入与结果 |
| `ApiResponseValidator.ParseJsonBody(String,String,String)` | — | 16（0） | 脱敏成功、缺字段与错误响应，核对映射和异常 |

</details>
