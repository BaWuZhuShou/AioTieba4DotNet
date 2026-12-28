# AioTieba4DotNet v3 发布说明

v3 是一次“公开边界更清楚，文档入口更清楚，发布治理更清楚”的发布线。它没有把客户端根故事推倒重来，但把长期混杂的模块职责和用户文档路径重新整理成了稳定形态。公开 C# surface 现在也统一使用规范化名字，同时保留 upstream family identity 的可检索性。

## 用户可见变化

### 1. 同时支持 .NET 10 和 .NET 11

v3 的 NuGet 包包含 `net10.0` 与 `net11.0` 两套程序集，公开 API 一致。现有 .NET 10 项目可以保留目标框架和调用方式。从源码构建仓库需使用 `global.json` 指定的 .NET 11 SDK。

### 2. 六个公开模块成为主叙事

v3 的根客户端稳定为:

- `Forums`
- `Threads`
- `Users`
- `Admins`
- `Messages`
- `Client`

其中最值得升级方注意的是:

- `Messages` 成为消息业务 canonical 入口
- `Admins` 成为吧务和后台管理 canonical 入口
- `Client` 只保留生命周期和初始化职责

### 3. 公开命名规范化按模块落地

发布后的公开 surface 只保留当前规范化名字。旧 alias、旧 bridge、旧 DTO 名只会出现在 migration 和 parity 的 mapping section 里，用来帮助搜索和升级。

#### Forums family

`follow_forum` / `unfollow_forum` 现在只保留 `FollowAsync(...)` / `UnfollowAsync(...)`。`get_self_follow_forums` 和 `get_self_follow_forums_v1` 继续作为两个并列支持的 peer families，对外名字分别是默认 family 和 paged family。

| Old public name | Current public name | Category |
| --- | --- | --- |
| `IForumModule.LikeAsync(string fname, ...)` | `IForumModule.FollowAsync(string fname, ...)` | `true-alias` |
| `IForumModule.UnlikeAsync(string fname, ...)` | `IForumModule.UnfollowAsync(string fname, ...)` | `true-alias` |
| `IForumModule.GetSelfFollowForumsPagedAsync(int pn = 1, int rn = 20, ...)` | `IForumModule.GetSelfFollowForumsV1Async(int pn = 1, int rn = 20, ...)` | `peer-family` |
| `SelfFollowForumsPaged` | `SelfFollowForumsV1` | `shape-variant` |
| `SelfFollowForumV1Item` | `SelfFollowForumV1` | `shape-variant` |

#### Users family

用户侧最明显的变化是 blacklist family、`user_info` family、nickname family 和 user-content DTO family 都用了更接近 upstream root 的公开名字。需要注意的是，`get_blacklist` family 与 `_old` sibling family 仍然是 parallel supported APIs，不是兼容残留；同时，App/Web/JSON/panel/Tieba UID 这些用户基础信息读取入口现在统一返回共享 `UserInfo`，不再把 endpoint-specific 用户 DTO 暴露为公开类型。这不仅是名字收敛，也是行为上的 breaking change：如果调用方过去依赖 `UserInfoGuInfoApp`、`UserInfoGuInfoWeb`、`UserInfoJson`、`UserInfoPanel`、`UserInfoTUid` 这些运行时类型来区分来源，现在需要改成根据调用的方法本身来区分。

| Old public name | Current public name | Category |
| --- | --- | --- |
| `IUserModule.GetBlacklistPermissionsAsync(...)` | `IUserModule.GetBlacklistAsync(...)` | `peer-family` |
| `IUserModule.SetBlacklistPermissionsAsync(long userId, BlacklistType type = BlacklistType.All, ...)` | `IUserModule.SetBlacklistAsync(long userId, BlacklistType type = BlacklistType.All, ...)` | `peer-family` |
| `IUserModule.GetBlacklistMutedAsync(int pn = 1, int rn = 20, ...)` | `IUserModule.GetBlacklistOldAsync(int pn = 1, int rn = 20, ...)` | `peer-family` |
| `IUserModule.AddBlacklistMutedAsync(long userId, ...)` | `IUserModule.AddBlacklistOldAsync(long userId, ...)` | `peer-family` |
| `IUserModule.RemoveBlacklistMutedAsync(long userId, ...)` | `IUserModule.RemoveBlacklistOldAsync(long userId, ...)` | `peer-family` |
| `BlacklistPermissions` | `BlacklistUsers` | `shape-variant` |
| `BlacklistPermission` | `BlacklistUser` | `shape-variant` |
| `BlacklistMutedUsers` | `BlacklistOldUsers` | `shape-variant` |
| `BlacklistMutedUser` | `BlacklistOldUser` | `shape-variant` |
| `IUserModule.GetBasicInfoAppAsync(int userId, ...)` | `IUserModule.GetUserInfoAppAsync(int userId, ...)` | `peer-family` |
| `IUserModule.GetUserInfoWebAsync(int userId, ...) : UserInfoGuInfoWeb` | `IUserModule.GetUserInfoWebAsync(int userId, ...) : UserInfo` | `shape-variant` |
| `IUserModule.GetPanelInfoAsync(string nameOrPortrait, ...) : UserInfoPanel` | `IUserModule.GetPanelInfoAsync(string nameOrPortrait, ...) : UserInfo` | `shape-variant` |
| `IUserModule.GetUserInfoJsonAsync(string username, ...) : UserInfoJson` | `IUserModule.GetUserInfoJsonAsync(string username, ...) : UserInfo` | `shape-variant` |
| `IUserModule.GetUserByTiebaUidAsync(long tiebaUid, ...) : UserInfoTUid` | `IUserModule.GetUserByTiebaUidAsync(long tiebaUid, ...) : UserInfo` | `shape-variant` |
| `UserInfoGuInfoApp` | `UserInfo` | `shape-variant` |
| `UserInfoGuInfoWeb` | `UserInfo` | `shape-variant` |
| `UserInfoJson` | `UserInfo` | `shape-variant` |
| `UserInfoPanel` | `UserInfo` | `shape-variant` |
| `UserInfoTUid` | `UserInfo` | `shape-variant` |
| `UserInfoApp` | `UserInfo` | `shape-variant` |
| `UserInfoWeb` | `UserInfo` | `shape-variant` |
| `IUserModule.SetNicknameLegacyAsync(string nickName, ...)` | `IUserModule.SetNicknameAsync(string nickName, ...)` | `peer-family` |
| `UserPostss` | `UserPostGroups` | `shape-variant` |

另外，原先为了兼容旧公开面而保留的少量 public field 也已经收敛为 public property：`Thread.TabId`、`VirtualImagePf.Enabled`、`VirtualImagePf.State` 不再以字段形式公开。如果调用方做了字段级反射或依赖字段元数据，需要改为属性访问。

#### Messages ownership

消息读取不再挂在 `Users` 下。`Messages` 是 inbox、private-message、chatroom-message 和 push parsing 的唯一公开 home。

| Old public name | Current public name | Category |
| --- | --- | --- |
| `IUserModule.GetAtsAsync(int pn = 1, ...)` | `IMessagesModule.GetAtsAsync(int pn = 1, ...)` | `relocation-bridge` |
| `IUserModule.GetRepliesAsync(int pn = 1, ...)` | `IMessagesModule.GetRepliesAsync(int pn = 1, ...)` | `relocation-bridge` |

#### Admins ownership and Bawu normalization

后台管理写操作也不再分散。`Admins` 现在拥有 block、bawu 和相关后台 family。公开 casing 统一为 `Bawu`，删除动词直接跟 upstream `del_bawu` 对齐。

| Old public name | Current public name | Category |
| --- | --- | --- |
| `IUserModule.BlockAsync(ulong fid, string portrait, int day = 1, string reason = "", ...)` | `IAdminModule.BlockAsync(string fname, string portrait, int day = 1, string reason = "", ...)` | `relocation-bridge` |
| `IUserModule.BlockAsync(string fname, string portrait, int day = 1, string reason = "", ...)` | `IAdminModule.BlockAsync(string fname, string portrait, int day = 1, string reason = "", ...)` | `relocation-bridge` |
| `IForumModule.DelBaWuAsync(string fname, string portrait, string baWuType, ...)` | `IAdminModule.DelBawuAsync(string fname, string portrait, BawuType bawuType, ...)` | `relocation-bridge` |
| `IAdminModule.AddBaWuAsync(string fname, string userName, BawuType bawuType, ...)` | `IAdminModule.AddBawuAsync(string fname, string userName, BawuType bawuType, ...)` | `canonical-operation` |
| `IAdminModule.DelBaWuAsync(string fname, string portrait, BawuType bawuType, ...)` | `IAdminModule.DelBawuAsync(string fname, string portrait, BawuType bawuType, ...)` | `canonical-operation` |

### 4. 用户文档 IA 改成“从旅程出发”

主文档链路现在是:

1. `README.md`
2. `docs/index.md`
3. `docs/guide/getting-started.md`
4. 五份位于 `docs/how-to/` 的按任务组织页面
5. `docs/reference/modules.md` 参考索引
6. `docs/guide/advanced.md` / `docs/guide/troubleshooting.md`
7. `docs/related/migration-v2-to-v3.md` / `docs/related/release-notes-v3.md` / `docs/related/parity.md`

`docs/archive/todo.md` 继续保留为历史 archive，只用于旧 backlog 参考，不再属于主用户旅程。

### 5. WebSocket 关闭后结束在途请求

修复了连接正常关闭后请求一直等待，以及底层响应关闭取消后连接未释放、请求和推送仍在等待的问题。在没有其他故障时，仍待回复的请求会收到连接丢失异常，推送流读完已有数据后结束，连接释放一次。`Auto` 和 `WebSocketOnly` 均不会把已发送的请求改走 HTTP 再发一次。关闭顺序及其与上游的差异见[对齐台账](./parity.md#websocket-关闭与在途请求)。

修复了释放客户端时排队的 `InitWebSocketAsync()` 可能一直等待的问题。正在建立连接的调用也能保留原有的连接错误或取消结果。如果 `Auto` 决定是否回退时客户端已停止接受预热，双传输操作会保留连接错误，避免在释放后另发 HTTP 请求。

## 发布治理

v3 发布线继续采用 **build/codegen/packaging only** 的 GitHub Actions 治理模型。

- GitHub Actions **不运行 `dotnet test`**
- 本地在线测试只在 `net11.0` 下运行，避免重复写入。MSTest 串行执行各用例，每个用例独立清理。一个用例失败后，其他满足前提的用例继续执行。
- Online 项目仅在测试进程设置 `TIEBA_ONLINE_ENABLED=1` 时加载在线环境并执行用例。命令行未指定筛选条件时默认选择 `Tier:Safe`，其中包含真实写入。使用 `--list-tests` 预览匹配项无须开启开关。
- GitHub Actions release gate 在 pack / publish 之前检查 restore、build、codegen 和 packaging

## 发布前最小检查清单

1. `dotnet restore --nologo`
2. `dotnet build AioTieba4DotNet.sln --configuration Release --no-restore --nologo`
3. `dotnet run --project ProtoGenerator/ProtoGenerator.csproj`
4. `pnpm --dir docs install`
5. `pnpm --dir docs run build`
6. 构建 Release 解决方案后，运行 `dotnet test AioTieba4DotNet.Tests.Governance --configuration Release --no-build` 完成离线验证。两条真实 WebSocket 读取用例已移入 Online 的常规场景
7. 在线验证须单独授权。按[公开 API 覆盖矩阵](./public-api-coverage-matrix.md)选择 Tier 和 Api，先用 `--list-tests` 预览，再沿用相同的组合筛选执行获准用例。受限场景还须开启 `restricted.optIn` 并配置专用账号、权限和资源。
8. 完整检查 README 和 docs 导航链路

## 相关文档

- [Getting Started](../guide/getting-started.md)
- [Migration v2 to v3](./migration-v2-to-v3.md)
- [Parity](./parity.md)
