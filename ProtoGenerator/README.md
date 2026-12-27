# ProtoGenerator

生成器将 `AioTieba4DotNet/Api` 下的所有 `.proto` 文件编译成同目录的 C# 文件。请先检查工作区。命令会重新写入生成文件。

## 生成和复核

在仓库根目录使用 `global.json` 支持的 .NET 11 SDK。先改协议源，再运行生成器。

```bash
dotnet restore AioTieba4DotNet.sln --locked-mode &&
dotnet run --project ProtoGenerator/ProtoGenerator.csproj -c Release --no-restore
```

确认日志中的根目录、工具路径、处理文件和成功数。构建会复制 `Google.Protobuf.Tools` 提供的 Windows、Linux 或 macOS x64 工具。若日志提示改用 PATH，请先核对实际 `protoc --version` 和仓库随附的工具版本。若本机构建无法复制或启动工具，请检查平台和架构。

- 全部生成成功或没有输入时返回 `0`。发现文件数为零时先核对检出目录。
- 找不到解决方案或 API 目录时返回 `1`。单项生成失败时会继续处理余下文件，最终返回 `1`。按日志中的相对路径和错误修复源文件或生成器。

确认首次差异只包含预期的源文件与派生文件。再次运行相同命令，核对生成文件清单和内容与第一次相同，包括新文件。若仅检查现有仓库的一致性，下面两条命令应分别无差异、无输出。

```bash
git diff --exit-code HEAD -- AioTieba4DotNet/Api
git ls-files --others --exclude-standard -- AioTieba4DotNet/Api
```

最后按[开发说明](../README.md#开发与贡献)构建双目标并运行[离线测试](../AioTieba4DotNet.Tests.Governance/README.md)。发现和参数规则见[生成器指南](AGENTS.md)。
