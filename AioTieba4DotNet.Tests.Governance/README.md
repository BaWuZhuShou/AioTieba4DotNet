# AioTieba4DotNet.Tests.Governance

本项目检查项目结构、场景发现、环境配置、操作清理、公开 API 基线和[覆盖矩阵](../docs/related/public-api-coverage-matrix.md)。测试项目使用 `net11.0`。

## 运行离线契约测试

在仓库根目录运行以下命令。构建 Governance 时会一并构建同一配置的 [Online](../AioTieba4DotNet.Tests.Online/README.md)。Governance 从构建生成的 `online-target.txt` 读取程序集路径，只检查场景元数据，不执行在线用例。

```bash
dotnet test AioTieba4DotNet.Tests.Governance --configuration Release
```

加上 `--no-build` 会复用已有产物。切换配置或更改场景后，请先用上面的命令重新构建并验证。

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
dotnet --version > "$report_dir/sdk" &&
(
  gate=0
  dotnet test "$G" -c Release --no-build -p:CollectCoverage=true \
    -p:CoverletOutputFormat=cobertura%2cjson -p:CoverletOutput="$report_dir/" \
    > "$report_dir/gate.log" 2>&1 || gate=$?
  printf '%s\n' "$gate" > "$report_dir/gate.exit"
  cat "$report_dir/gate.log"
  exit "$gate"
)
```

即使命令因门槛失败也要复核原始报告。在同一终端单独执行以下命令，详细日志会列出两个程序集各自的命中数和分母。

```bash
TIEBA_COVERAGE_REPORT="$report_dir/coverage.cobertura.xml" \
  dotnet test "$G" -c Release --no-build --filter 'FullyQualifiedName~CoverageReportTests' \
  --logger 'console;verbosity=detailed'
```

- 硬门槛要求 `AioTieba4DotNet` 和 `ProtoGenerator` 的手写代码合计行、分支各达 100%。使用各自的命中数与总数求和。测试通过、报告有效和门槛通过要分别记录。门槛退出非零时保留日志和失败结论。
- Coverlet 10.1.1 可能把属性初始化分支记在构造器中，却把同一行记在 getter 中。Cobertura 顶层包含这些分支，逐行明细会漏掉它们。校验器按源路径、类和完整方法签名核对同目录的 `coverage.json`，仅补计同类其他方法持有该行的分支，并与 XML 顶层四项计数核对。缺文件、模块零命中、重复或矛盾的统计均需排查。
- 本次运行只覆盖 `net11.0` 的离线行为。还需对照相同构建的 PDB 核查手写源、异步状态机与迭代器，确认两种大小写的 protobuf 目录、`obj` 和编译器生成文件已排除。涉及 `net10.0` 独有逻辑时单独验证。实网结果另行记录。
- 若 Linux 日志出现 `No coverage hits`，先用 `-v:diag` 检查退出时的写入错误。若命名互斥锁的运行目录只读，可在采集子 shell 内用 `export XDG_RUNTIME_DIR=$(mktemp -d "$report_dir/runtime.XXXXXXXX")` 指定私有目录，换新报告目录重跑。

## 在线场景

常规和受限场景直接在 [Online 项目](../AioTieba4DotNet.Tests.Online/README.md) 中运行。用 `--list-tests` 可先查看筛选结果。
