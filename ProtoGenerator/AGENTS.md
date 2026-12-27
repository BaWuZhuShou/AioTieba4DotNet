# 生成器维护指南

这里发现库中的协议源文件，按固定顺序逐个调用 `protoc` 生成同目录 C# 文件。

## 适用工作

修改协议定义、文件发现、工具选择、参数或失败处理时，按[生成说明](README.md)复核产物。生成器使用 `net11.0` 与 C# 15，产物必须能编译到库的两个目标。

## 先读文件

1. [Program](Program.cs) 从 `AppContext.BaseDirectory` 启动。[规划器](ProtoGenerationPlanner.cs)向上查找 `AioTieba4DotNet.sln`，递归扫描 `AioTieba4DotNet/Api/**/*.proto`，相对路径统一为 `/` 后按 `StringComparer.Ordinal` 排序。
2. [项目文件](ProtoGenerator.csproj)的 `CopyProtoc` 从 [Google.Protobuf.Tools 3.37.1](../Directory.Packages.props) 复制当前系统的 x64 工具（本地 Linux x64 的版本输出为 `libprotoc 37.1`）。[执行器](ProtocExecutor.cs)先找输出目录的 `protoc.exe` 和 `protoc`，都不存在时才尝试 PATH。
3. [运行入口](ProtoGeneratorApp.cs)负责汇总。缺根目录或 API 目录返回 1。单个文件生成失败时继续处理，最终有失败返回 1，全部成功或无输入返回 0。取消向上传播。

## 修改边界

- 协议的唯一真源是 `.proto`。例如 [GetForumDetail/protobuf](../AioTieba4DotNet/Api/GetForumDetail/protobuf/) 中的 `GetForumDetailReqIdl.proto` 和 `GetForumDetailResIdl.proto` 分别派生同名 `.cs`。同时保留 `Protobuf` 与 `protobuf` 的真实大小写。
- 使用独立参数传入 `--csharp_opt=serializable,internal_access`、指向源目录的 `--csharp_out`、先源目录后[公共目录](../AioTieba4DotNet/Api/Protobuf/)的两个 `--proto_path`，最后传源文件路径。

## 最小验证

用 [ProtoGenerationTests](../AioTieba4DotNet.Tests.Governance/Behavior/Generator/ProtoGenerationTests.cs) 复核空输入、顺序、空格路径、单项失败和取消。按 README 连续生成两次，检查第二次无新增差异，再做[双目标构建](../README.md#开发与贡献)与[完整离线测试](../AioTieba4DotNet.Tests.Governance/README.md)。

## 禁止事项

不手改派生 C#，不凭退出码推断所有预期文件均已生成。若退回 PATH，先核实工具来源和版本，避免混入无关生成差异。
