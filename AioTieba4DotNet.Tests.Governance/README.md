# AioTieba4DotNet.Tests.Governance

本项目在 `net11.0` 下离线验证库与生成器的行为、项目结构、场景发现、环境配置、清理、[公开 API 基线](Contracts/Baselines/README.md)和[覆盖矩阵](../docs/related/public-api-coverage-matrix.md)。

## 运行离线契约测试

在干净检出的仓库根目录使用 .NET 11 SDK 和 Bash。直接运行本项目即可，无须预先构建解决方案或排除 WebSocket 用例。

进程测试通过 `generator-target.txt` 定位同配置的生成器输出目录。主机需要能运行构建时复制到该目录的 x64 `protoc`。若工具缺失或无法启动，请按[生成器说明](../ProtoGenerator/README.md#生成和复核)核对平台和架构。

```bash
unset TIEBA_ONLINE_ENABLED TIEBA_COVERAGE_REPORT
dotnet test AioTieba4DotNet.Tests.Governance --configuration Release
```

构建会准备同配置的 Online、两个目标的库和各自的依赖清单。Governance 通过 `online-target.txt` 查找 Online 程序集，仅检查场景元数据。通过 `library-targets.txt` 查找两份库程序集，分别与固定快照比较。缺少目标或清单时检查会失败。移动目录、切换配置或修改源码后先重新构建，勿复用旧产物。

已有同配置产物时可按测试类筛选。下面以消息游标为例，请检查实际执行数。完成修改后再运行完整离线测试。

```bash
dotnet test AioTieba4DotNet.Tests.Governance -c Release --no-build \
  --filter 'FullyQualifiedName~MessageCursorTests'
```

## 采集和复核覆盖率

普通测试默认不采集。在仓库根目录用 Bash 串行运行，采集完成前不要同时构建或测试同一份产物。先确认常规离线测试通过，再将同一次 Coverlet 运行的 Cobertura 和 JSON 写入新目录。

```bash
unset TIEBA_ONLINE_ENABLED TIEBA_COVERAGE_REPORT
G=AioTieba4DotNet.Tests.Governance
dotnet restore AioTieba4DotNet.sln --locked-mode &&
dotnet test "$G" -c Release --no-restore &&
mkdir -p artifacts &&
report_dir=$(mktemp -d "$PWD/artifacts/coverage.XXXXXXXX") &&
git rev-parse HEAD > "$report_dir/revision" &&
git status --short --untracked-files=all > "$report_dir/status" &&
dotnet --version > "$report_dir/sdk" &&
(
  export XDG_RUNTIME_DIR="$report_dir/runtime"
  mkdir -m 700 "$XDG_RUNTIME_DIR" || exit 1
  gate=0
  dotnet test "$G" -c Release --no-build -p:CollectCoverage=true \
    -p:CoverletOutputFormat=cobertura%2cjson -p:CoverletOutput="$report_dir/" \
    > "$report_dir/gate.log" 2>&1 || gate=$?
  printf '%s\n' "$gate" > "$report_dir/gate.exit"
  cat "$report_dir/gate.log"
  exit "$gate"
)
```

即使命令因门槛失败也要复核原始报告。在同一终端单独执行以下命令，详细日志会列出两个程序集各自的命中数和分母。若缺少任一报告，先排查采集错误。

```bash
test -s "$report_dir/coverage.cobertura.xml" && test -s "$report_dir/coverage.json" &&
TIEBA_COVERAGE_REPORT="$report_dir/coverage.cobertura.xml" \
  dotnet test "$G" -c Release --no-build --filter 'FullyQualifiedName~CoverageReportTests' \
  --logger 'console;verbosity=detailed'
```

- [硬门槛](../Directory.Build.targets)要求 `AioTieba4DotNet` 和 `ProtoGenerator` 的手写代码合计行、分支各达 100%。使用各自的命中数与总数求和。测试通过、报告有效和门槛通过要分别记录。门槛退出非零时保留日志和失败结论。分支命中按 Coverlet 的原始定义统计，不能据此推断每个布尔条件的两侧都有独立业务样例。
- Coverlet 10.1.1 可能把属性初始化分支记在构造器中，却把同一行记在 getter 中。Cobertura 顶层包含这些分支，逐行明细会漏掉它们。校验器按源路径、类和完整方法签名核对同目录的 `coverage.json`，仅补计同类其他方法持有该行的分支，并与 XML 顶层四项计数核对。缺文件、模块零命中、重复或矛盾的统计均需排查。
- 本次运行只覆盖 `net11.0` 的离线行为。还需对照相同构建的 PDB 核查手写源、异步状态机与迭代器，确认两种大小写的 protobuf 目录、`obj` 和编译器生成文件已排除。涉及 `net10.0` 独有逻辑时单独验证。实网结果另行记录。
- 若 Linux 日志出现 `No coverage hits`，先用 `-v:diag` 检查退出时的写入错误。确认采集子进程能写入上面为命名互斥锁创建的私有目录，换新报告目录重跑。

## 在线场景

两条真实 WebSocket 读取场景归 [Online 项目](../AioTieba4DotNet.Tests.Online/README.md)。关闭在线开关并加 `--list-tests` 可查看筛选结果。
