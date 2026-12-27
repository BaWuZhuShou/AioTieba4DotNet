# 消除 .NET 10 和 11 的 110 条 Release 编译警告实施计划

> **For agentic workers**　逐项执行时使用 `superpowers:subagent-driven-development` 或 `superpowers:executing-plans`，用复选框记录进度。

**Goal**　让 `AioTieba4DotNet.sln` 双目标 Release 全量构建达到 0 警告、0 错误，保留 NuGet 的 XML 文档、公开 API 和请求行为。

**Architecture**　先补全两处主构造函数参数说明，再补齐公开成员文档。最后在六个吧务请求类中复用 `JsonApiBase.HttpCore`，以离线请求测试确认行为一致。每步独立验证、提交。

**Tech Stack**　.NET SDK 11.0.101、`net10.0` / C# 14、`net11.0` / C# 15、MSTest 4.5.3。测试项目仅使用 `net11.0`。

**Spec**　用户要求消除现有 110 条警告。执行依据为仓库根目录的 `.junie/guidelines.md`、`AioTieba4DotNet/AGENTS.md` 和 `AioTieba4DotNet.Tests.Governance/Contracts/Baselines/public-api.txt`。基线提交为 `d2e2901`。

## 全局约束

- 只改下列 20 个库源文件和 1 个新离线测试文件。保留现有警告级别、分析器配置、XML 生成、目标框架和依赖。禁用警告、添加空注释或降低可见性均不算修复。
- 保持公开签名、默认值、枚举值、可空性和行为不变。禁止更新公开快照、手改生成文件、增加校验脚本或更改 CI。
- 从仓库根目录使用 Bash 执行。只运行指定的离线测试，排除真实 WebSocket 测试。不要执行整套在线用例或发送真实吧务请求。

## 评审重点

1. 泛型主构造函数仍有 `T` 文档，两个构造函数的 `httpCore`、`wsCore` 均有说明。
2. 同一份包内两个目标都有完整 XML 文档，公开成员名称与签名一致。
3. 文档准确描述超时默认值、未知消息值和登录后的会话变化。
4. 吧务类在构造后仍从注入的 HTTP 核心读取当前 TBS，权限设置请求不额外携带 TBS。
5. 申诉处理保留索引顺序和两个状态值，服务端错误仍抛出原异常。

## 基线与通用命令

2026-12-27 在 `d2e2901` 复现。两个目标的文件、行列号、诊断编号和消息逐条一致，合计 **20 个文件、55 个源位置**。各步的剩余警告数按下表顺序计算。

| 任务 | 编号 | 单目标 | 双目标 | 完成后剩余 |
| --- | --- | ---: | ---: | ---: |
| 1. 补全主构造函数参数注释 | CS1573 | 2 | 4 | 106 |
| 2. 补齐公开成员注释 | CS1591 | 47 | 94 | 12 |
| 3. 消除重复捕获 | CS9107 | 6 | 12 | 0 |

以下函数只在当前 Bash 会话使用。切换终端时重新定义函数，令 `checkdir` 指向原临时目录，保留任务 1 的 XML 快照。若 `dotnet --version` 已选中仓库 SDK，可将 `repo_dotnet` 的函数体换成 `dotnet "$@"`。

```bash
repo_dotnet() { mise exec dotnet@11.0.101 -- dotnet "$@"; }
checkdir=$(mktemp -d)
echo "$checkdir"
check_warning() {
  repo_dotnet build AioTieba4DotNet/AioTieba4DotNet.csproj -c Release \
    --no-restore --no-incremental --tl:off "-warnaserror:$1"
}
release_build() {
  repo_dotnet build AioTieba4DotNet.sln -c Release --no-restore --no-incremental \
    --nologo --tl:off -fl "-flp:WarningsOnly;LogFile=$checkdir/warnings.log" "$@"
}
offline_contracts() {
  repo_dotnet test AioTieba4DotNet.Tests.Governance -c Release --no-build \
    --filter 'FullyQualifiedName~.Contracts.&FullyQualifiedName!~ThreadWebSocketOnlineContractTests'
}
repo_dotnet restore AioTieba4DotNet.sln --locked-mode
release_build
grep -oE 'warning CS[0-9]+' "$checkdir/warnings.log" | sort | uniq -c
offline_contracts
```

预期基线为 110 条警告、0 个错误和 120 个离线测试通过。只统计文件日志，控制台摘要会重复展示诊断。若基线变化，先核对新增或已修复的位置，再调整剩余数量。

## 任务 1　补全两个 WebSocket 构造参数

**文件**　`AioTieba4DotNet/Api/GetUInfoGetUserInfoApp/GetUInfoGetUserInfoApp.cs`、`AioTieba4DotNet/Api/Profile/GetUInfoProfile/GetUInfoProfile.cs`。

**接口**　两个主构造函数均接收 `ITiebaHttpCore httpCore, ITiebaWsCore wsCore`。只增补 XML 注释。

- [ ] 运行 `check_warning CS1573`，确认两处 `wsCore` 在两个目标共触发 4 个错误。
- [ ] 在两处 `httpCore` 参数注释后添加 `/// <param name="wsCore">用于发送 WebSocket 请求的核心组件。</param>`，保留泛型类型参数 `T` 的说明。
- [ ] 再运行 `check_warning CS1573`，预期成功且剩余 106 条警告。
- [ ] 核对两份 XML 的构造函数节点，并保存供任务 2 比对的文档。

```bash
python3 - "$checkdir" <<'PY'
from pathlib import Path
from xml.etree import ElementTree as ET
import sys
for tfm in ("net10.0", "net11.0"):
    xml = Path("AioTieba4DotNet/bin/Release") / tfm / "AioTieba4DotNet.xml"
    nodes = [m for m in ET.parse(xml).iter("member") if any(
        name in m.attrib["name"] for name in (".GetUInfoGetUserInfoApp.#ctor(", ".GetUInfoProfile`1.#ctor("))]
    assert len(nodes) == 2
    for m in nodes:
        assert [p.get("name") for p in m.findall("param") if (p.text or "").strip()] == ["httpCore", "wsCore"]
        if "GetUInfoProfile" in m.get("name"):
            assert m.find("typeparam[@name='T']") is not None
    (Path(sys.argv[1]) / (tfm + ".xml")).write_bytes(xml.read_bytes())
PY
```

- [ ] 检查差异仅有两行注释，暂存上述两个文件，运行 `git diff --cached --check` 后提交 `docs: 补全用户信息接口的 WebSocket 参数说明`。

## 任务 2　补齐 47 个公开声明的 XML 文档

**文件与接口**　下表路径均相对于 `AioTieba4DotNet/`。保持全部声明和实现原样。

| 文件 | 数量 | 必须说明的内容 |
| --- | ---: | --- |
| `Contracts/Account.cs` | 5 | 类型、构造函数、`Bduss`、`Stoken`、`ToTiebaOptions()`。参数默认空串，转换返回新配置。 |
| `Contracts/TimeoutConfig.cs`、`Contracts/TiebaOptions.cs` | 3 + 1 | 类型、`RequestTimeout` 默认 30 秒、`MaxReadRetryAttempts` 默认 0 且仅用于只读 HTTP 请求、`Timeout` 与平铺属性共用配置。 |
| `Contracts/IUserModule.cs` | 4 | `UserContentCmd`、`GetSelfInfoInitNicknameAsync`、`GetSelfInfoMoIndexAsync`、`LoginAsync`。按 `Protocols/UserProtocol.cs` 区分两种当前用户信息来源及登录成功后更新会话 TBS 的行为。 |
| `Models/Users/LoginResult.cs`、`Models/Users/UserContent.cs` | 3 + 2 | 登录结果、`User`、`Tbs`，以及用户内容命令类和常量 `Cmd = 303002`。 |
| `Models/Contents/FragUnknown.cs` | 6 | 类型、原始 `Type`、`Text`、`GetFragType()`、`ToDict()`、`ToString()`。区分原始类型值与类名，说明字典键 `type` 和 `text`。 |
| `Models/Messages/MessageEnums.cs` | 12 | `WsStatus`、`GroupType`、`MsgType` 和各自 3 个枚举值。保留现有数值。 |
| `Models/Messages/WsMessage.cs`、`Models/Messages/WsMsgGroup.cs` | 2 + 1 | 两个 `GroupTypeValue` 和一个 `MsgTypeValue`。未定义值映射到对应的 `Unknown`，原始整数仍可读取。 |
| `TiebaLogging.cs` | 6 | 静态类、`Factory`、两个 `GetLogger` 重载、`EnableFileLog`、`Reset`。说明默认级别 `Information`、替换工厂和重置为空日志工厂的行为。 |
| `VersionInfo.cs` | 2 | 类型和 `Version`。按 `Internal/Const.cs` 说明值来自程序集信息版本并去掉 `+` 后缀。 |

- [ ] 运行 `check_warning CS1591`，确认两个目标共 94 个错误。
- [ ] 按表补充中文 `<summary>`，按签名为构造函数和方法补齐 `<param>`、`<typeparam>` 和 `<returns>`，属性需要单独说明取值时使用 `<value>`。检查 `git diff -U0 -- AioTieba4DotNet` 只有注释增量。
- [ ] 运行 `check_warning CS1591`，预期成功，仅剩 12 条 CS9107。
- [ ] 比对任务 1 留存的 XML。每个目标新增 47 个有正文的成员，两边新增的文档 ID 完全相同。

```bash
python3 - "$checkdir" <<'PY'
from pathlib import Path
from xml.etree import ElementTree as ET
import sys
def members(path):
    return {m.get("name"): m for m in ET.parse(path).iter("member")}
added = []
for tfm in ("net10.0", "net11.0"):
    before = members(Path(sys.argv[1]) / (tfm + ".xml"))
    after = members(Path("AioTieba4DotNet/bin/Release") / tfm / "AioTieba4DotNet.xml")
    ids = after.keys() - before.keys()
    assert before.keys() <= after.keys() and len(ids) == 47
    assert all((after[key].findtext("summary") or "").strip() for key in ids)
    added.append(ids)
assert added[0] == added[1]
PY
```

- [ ] 运行 `release_build && offline_contracts`，确认 120 项通过，包括 `ProductPublicMetadataMatchesReviewedBaseline` 和 `UserContentCmdUsersModuleExposesCanonicalPublicConstant`。人工交叉核对表中的默认值、未知枚举回退和会话更新说明。
- [ ] 仅暂存表中 12 个文件，运行 `git diff --cached --check` 后提交 `docs: 补齐公开契约和模型的 XML 文档`。

## 任务 3　六个吧务请求类复用基类的 HTTP 核心

**接口**　`AioTieba4DotNet/Api/JsonApiBase.cs` 已保存 `protected readonly ITiebaHttpCore HttpCore`。保持派生类的 `(ITiebaHttpCore httpCore) : JsonApiBase(httpCore)`、所有 `RequestAsync` 签名和取消令牌传递不变。

**文件与离线请求断言**　路径相对于 `AioTieba4DotNet/Api/`。统一使用 `fid = 42`，请求路径前缀为 `/mo/q/`。

| 文件 | 请求 | 解码后的字段和响应断言 |
| --- | --- | --- |
| `GetBawuPerm/GetBawuPerm.cs` | GET `getAuthToolPerm` | `forum_id=42`、`portrait=p`，空数据返回 `BawuPermType.None` |
| `GetBlocks/GetBlocks.cs` | GET `bawublock` | `fn=-`、`fid=42`、`word=u`、`is_ajax=1`、`pn=2`，返回空列表 |
| `GetUnblockAppeals/GetUnblockAppeals.cs` | POST `getBawuAppealList` | `fn=-`、`fid=42`、`pn=2`、`rn=10`、`tbs=fixture-tbs`，返回空列表 |
| `HandleUnblockAppeals/HandleUnblockAppeals.cs` | POST `multiAppealhandle` | `fn=-`、`fid=42`、`appeal_list[0]=7`、`appeal_list[1]=11`、`refuse_reason=_`、`tbs=fixture-tbs`。接受时 `status=1`，拒绝时 `status=2` |
| `SetBawuPerm/SetBawuPerm.cs` | POST `setAuthToolPerm` | `forum_id=42`、`auth_user_portrait=p`，仅设置 `BawuPermType.Unblock` 时 `perm_setting` 中权限依次为 4、5、3、2，开关依次为 1、0、0、0。无 `tbs` |
| `Unblock/Unblock.cs` | POST `bawublockclear` | `fn=-`、`fid=42`、`block_un=-`、`block_uid=7`、`tbs=fixture-tbs` |

- [ ] 运行 `check_warning CS9107`，确认六个主构造函数共触发 12 个错误。
- [ ] 新建 `AioTieba4DotNet.Tests.Governance/Contracts/AdminHttpCoreContractTests.cs`，声明 `[TestClass] public sealed class AdminHttpCoreContractTests`。复用同目录 `RetainedTransportParitySupport.cs` 的内存捕获器，每个请求独立创建，按下例核对调用次数、方法、路径和字段。先构造 API，再设置模拟账号，确保请求读取当前 TBS。

```csharp
using var handler = new TransportParityCapturingHttpMessageHandler(
    _ => ForumLookupTestTransport.JsonResponse("""{"no":0,"data":{}}"""));
using var client = new HttpClient(handler);
using var core = new AioTieba4DotNet.Transport.Http.HttpCore(client);
var api = new AioTieba4DotNet.Api.Unblock.Unblock(core);
core.SetAccount(new AioTieba4DotNet.Session.Account { Tbs = "fixture-tbs" });
Assert.IsTrue(await api.RequestAsync(42, 7));
var request = handler.SingleCapture();
Assert.AreEqual("POST", request.Method);
Assert.AreEqual("/mo/q/bawublockclear", request.Uri.AbsolutePath);
Assert.AreEqual("fn=-&fid=42&block_un=-&block_uid=7&tbs=fixture-tbs", request.BodyText);
```

- [ ] 写入下列测试。每个测试方法返回 `Task`，三个写接口成功时均断言返回 `true`。

  | 测试方法 | 断言范围 |
  | --- | --- |
  | `ReadRequestsUseInjectedCore()` | 上表前三行的请求字段与返回值 |
  | `PermissionAndUnblockWritesKeepTheirFields()` | 上表最后两行，检查权限顺序和 TBS 差异 |
  | `AppealStatusPreservesOrder(bool refuse, string status)` | 用 `[DataRow(false, "1")]`、`[DataRow(true, "2")]` 验证第四行 |
  | `ServerErrorIsPreserved()` | 对 `GetBlocks` 返回 `{"no":42,"error":"fixture-error"}`，断言 `TieBaServerException.Code == 42` 且消息含 `fixture-error` |

- [ ] 在改动产品代码前运行 `repo_dotnet test AioTieba4DotNet.Tests.Governance -c Release --no-restore --filter 'FullyQualifiedName~AdminHttpCoreContractTests'`，确认新加的 5 个行为用例全部通过。编译警告是本次修复的失败信号。
- [ ] 只把表中六个 `RequestAsync` 方法体里的 9 处 `httpCore.` 换成 `HttpCore.`，包括 6 处发送和 3 处 `Account!.Tbs!` 读取。检查差异，保留基类初始化参数，不引入新字段。
- [ ] 运行 `check_warning CS9107`，预期 0 警告、0 错误。再执行下列最终验收。

```bash
release_build -warnaserror && offline_contracts
repo_dotnet pack AioTieba4DotNet/AioTieba4DotNet.csproj -c Release --no-build -o "$checkdir/pkg"
bash .github/scripts/validate-package-artifacts.sh "$checkdir/pkg" AioTieba4DotNet.3.0.0
unzip -Z1 "$checkdir/pkg/AioTieba4DotNet.3.0.0.nupkg" | grep -E '^lib/net(10|11)\.0/AioTieba4DotNet\.(dll|xml)$'
```

- [ ] 确认解决方案全量构建 0 警告、0 错误，离线 125 项通过，SDK 包兼容性检查与主包、符号包校验通过。最后一条命令应列出两个目标各自的 DLL 和 XML，共 4 项。
- [ ] 仅暂存表中 6 个请求文件和新测试，运行 `git diff --cached --check` 后提交 `fix: 吧务请求复用基类持有的 HTTP 核心`。核对 `git status --short`，报告三个提交及最终验证结果。
