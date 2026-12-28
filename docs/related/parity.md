# 对齐台账

这份文档记录 AioTieba4DotNet 与 Python `aiotieba` 的对应关系，是本仓库唯一生效的对齐台账。

1. 区分最新上游源码、已发布版本、C# 已有能力与待处理差异。
2. 记录内部 `Api/**` 实现、原始 Python 包路径和认证要求。

首次接入请看 [README](https://github.com/BaWuZhuShou/AioTieba4DotNet/blob/master/README.md) 和[快速开始](../guide/getting-started.md)。查找公开调用方式请看[模块参考](../reference/modules.md)。维护现有能力时，先查[最新差异](#最新源码与-v3-的差异)，再查下方的实现映射与族系表。

## 上游基线

本次核对日期为 2026-12-27。**后续对标以最新源码快照为准，已有 C# 接口继续按 v3 契约验收**。下面的差异表记录待核对与待决策项。其余表格中的“已实现”仅表示现有 C# 能力有对应实现，不保证已与新版 Python 逐字段、逐请求一致。

| 用途 | 固定版本 | 如何使用 |
| --- | --- | --- |
| 当前源码基线 | [master 于 2026-12-10 的提交 `02a503f205ab8b982efe4786e13e670cd97e7677`](https://github.com/lumina37/aiotieba/tree/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba) | 新的行为核对、协议和模型差异均引用这个提交。源码根目录已改为 `src/aiotieba/` |
| 最新正式版 | [GitHub v4.9.0](https://github.com/lumina37/aiotieba/releases/tag/v4.9.0)、[PyPI 4.9.0](https://pypi.org/project/aiotieba/4.9.0/)，2026-11-21 的 [`29d2aa2573eead7a0803ef2aa1eda9cd68b713d7`](https://github.com/lumina37/aiotieba/tree/29d2aa2573eead7a0803ef2aa1eda9cd68b713d7) | 判断调用方实际可安装的版本。与源码基线间有 [10 个提交](https://github.com/lumina37/aiotieba/compare/29d2aa2573eead7a0803ef2aa1eda9cd68b713d7...02a503f205ab8b982efe4786e13e670cd97e7677)，涉及连接初始化和网络实现等。下述导出、公开方法签名和协议源文件未继续变化 |
| 原映射来源 | [v4.6.4 的 `04f8e431f87507a6228b42061c70d298b34317ff`](https://github.com/lumina37/aiotieba/tree/04f8e431f87507a6228b42061c70d298b34317ff/aiotieba) | 查找仍受支持的历史入口、原路径及原有语义。旧版源码根目录为 `aiotieba/` |

本地 `aiotieba/` 是忽略提交的独立参考仓库。复核时检查 `git -C aiotieba remote get-url origin`、`git -C aiotieba rev-parse HEAD` 和 `git -C aiotieba status --short`。没有副本时可读固定链接。下次同步同时核对官方发版、默认分支和提交关系，保留原始证据，避免用浮动分支名替代固定基线。

这份台账采用以下解释规则：

- `aiotieba.api` 和 `aiotieba.api._protobuf` 是空包标记，台账不为它们单独列行。
- 上游包路径加导出符号名是权威依据。像 `Replys` 和 `get_uinfo_getUserInfo_web` 这类不规则的上游名称，会继续保留在上游身份中，即使归一化后的 C# 公开表面使用了更整洁的公开名称。
- `docs/archive/todo.md` 仅提供历史背景。`docs/related/parity.md` 是唯一仍在生效的对齐台账，也是当前对齐范围唯一的权威来源。
- 内部 `Api/**` 实现映射和认证注记现在都放在这份文档里，而不是放在 C# 特性或单独的映射文件中。
- 当前 C# 公开基线是 `ITiebaClient` / `TiebaClient`，包含 `Forums`、`Threads`、`Users`、`Admins`、`Messages` 和 `Client`，以及 `TiebaOptions`、DI 注册和工厂入口。
- 上游名称里带有 `old`、`v1` 或其他旧式表述的行，描述的是有意保留的同级族系或同级族系数据形状。它们仍然可以按上游身份被搜索到，而当前生效的 C# 表面保持使用此处列出的归一化公开名称。

## 如何阅读这份文档

- **内部实现映射** 小节面向维护者。它说明内部哪个 `Api/**` 类型映射到哪个上游 Python 族系，以及当前实现是否要求认证上下文。
- **公开命名归一化映射** 记录被移除的别名、所有权迁移，以及形状改名，保证公开表面清理后仍然可检索。
- **族系对齐表** 是公开能力台账。它回答某个族系是否已实现、落在 C# 公开表面的哪里，以及由哪个维护责任域承接。
- **功能分组** 便于按业务场景查找接口。各组之间没有测试执行顺序或前置依赖。
- [公开 API 覆盖矩阵](./public-api-coverage-matrix.md) 列出各接口的测试覆盖情况和可用的 `Api:*` 筛选条件。标为 `Deferred with rationale` 的接口已实现，但尚未通过直接在线验证。暂缓原因和所需测试条件见对应行。

## 最新源码与 v3 的差异

对比 [旧版 Client](https://github.com/lumina37/aiotieba/blob/04f8e431f87507a6228b42061c70d298b34317ff/aiotieba/client.py)、[新版 Client](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/client.py)、[包入口](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/__init__.py)、[API 源码树](https://github.com/lumina37/aiotieba/tree/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/api)与 C# 六个模块、内部请求和模型，得到以下静态差异。

| 比对对象 | 原版 → 新版 | 统计口径 |
| --- | --- | --- |
| `Client` 公开方法 | 100 → 116，新增 20、移除 4、同名签名变化 18 | 解析类中直接定义的函数，排除下划线开头的成员与 `account` 属性。旧版重名的 `get_group_msg` 取最后一个定义。比较参数、注解、默认值与返回注解 |
| 非空 API 包 | 98 → 119，新增 26、移除 5，另有 8 个包的导出集合变化 | 遍历 `api/**/__init__.py`，按包路径和直接导入名含别名计数，保留嵌套包，去掉两个空标记。共 373 → 439 个包与符号组合，增加 89、移除 23 |
| C# 原有 94 条内部映射 | 89 条仍有同路径包，5 条仅适用于历史路径 | 只比较包路径。身份相同仍要核对参数、字段、返回与失败路径。支撑包、组合调用和公开方法不一一对应 |

本轮按现有行为构造离线测试，新增能力另开批次。每项转为“已对齐”前需给出固定上游依据、可复现输入、C# 当前与目标结果、异常和取消行为、兼容性决定及验证记录。公开契约有变化时另行评估版本、迁移说明与[覆盖矩阵](./public-api-coverage-matrix.md)。涉及写入的在线验证另需专用资源与明确授权。没有实网证据时只报告已完成的静态或离线验证。

### 新增的 20 个公开方法

| 上游方法 | C# 现状与责任模块 | 独立批次需要确认的条件 |
| --- | --- | --- |
| `add_poll` | Threads 有投票模型，缺投票操作 | 选项从 1 开始，核对重复项、无效选项、已投票和错误回执，禁止隐式重发 |
| `follow_forums` | Forums 有单吧关注 | 核对混合名称与 ID、批量上限、重复及部分失败。逐个关注不能当成等价实现 |
| `get_follow_forums_pc` | Forums 有 `GetFollowForumsAsync` | 复核 PC 数据源、用户标识、页码和独有字段，确定是否需要独立模型 |
| `search_in_forum` | Forums 有 `SearchExactAsync` | 核对吧内搜索的筛选、范围、默认条数、空页及返回模型，再决定能否复用 |
| `search_global` | Forums 缺全吧搜索 | 单独验证排序、分页、跨吧来源与结果类型 |
| `get_agrees` | Messages 有提及、回复和群消息，缺获赞列表 | 核对 `last_agree_id` 游标、空页和被赞对象的关联 |
| `get_bawu_memberlist` | Admins 缺吧务后台的会员列表查询 | 与 Forums 的普通会员列表分开，验证标识筛选、权限和分页 |
| `get_bawu_task` | Admins 缺吧主考核查询 | 核对权限拒绝、统计时段、空任务与返回字段 |
| `get_chatroom_blocks` | Messages 缺吧群禁言列表 | 核对群归属、分页、到期状态和权限错误 |
| `get_chatroom_detail` | Messages 缺吧群详情 | 验证最近消息 ID、时间、群资料和机器人字段 |
| `get_chatroom_msgs` | Messages 有私信群组读取 | 单独验证吧群历史消息的定位、顺序与去重，避免复用私信游标 |
| `block_chatroom_user` | 缺吧群禁言 | 明确吧群管理归属，核对时长、授权和不可重复写入的边界 |
| `unblock_chatroom_user` | 缺吧群解禁 | 核对目标与禁言状态，区分不存在、无权限和成功 |
| `withdraw_chatroom_msg` | 缺吧群撤回 | 核对消息身份、所有权、时效、失败和不可逆影响 |
| `get_self_posts` | Users 有按用户 ID 查询的 `GetPostsAsync` | 单独核对本人身份、分页与可见范围，不能用任意用户场景替代 |
| `get_self_threads` | Users 有 `GetThreadsAsync` | 单独验证本人及 `public_only=False` 的可见性，维持现有公开默认值 |
| `get_user_posts_pc` | Users 缺 PC 内容来源 | 比较分组、分页、内容片段和字段缺省 |
| `remove_invalid_fans` | Users 有单个粉丝移除能力 | 确认处理范围、权限、失败与实际影响，批量写入单独评估 |
| `get_recover_info` | Threads 已有按吧名或 ID 的 `GetRecoverInfoAsync` | 重放主题、楼层与缺省 `pid`，确认映射即可，不重复新增 |
| `close` | `TiebaClient.Dispose()` 已负责释放 | 比较异步收尾、在途操作、重复释放与外部资源所有权，再判断是否需要扩展 |

### 移除的 4 个方法与失效的 5 个包路径

这两组有交集。以下历史包路径均以 `aiotieba.api.` 为前缀。保留 C# 能力与历史来源。只有确认替代协议、调用方影响、迁移和发布策略后才评估替换或弃用。

| 原方法或包 | 源码基线 | C# 兼容边界与复核条件 |
| --- | --- | --- |
| `add_post` 方法和包 | 均移除 | 保留 `Threads.AddPostAsync`。`add_poll` 用于投票，与回复无关。需要单独证明回复请求、回执与清理路径 |
| `search_exact` 方法和包 | 均移除，出现 `search_in_forum` 和 `search_global` | 保留 `Forums.SearchExactAsync`，分别验证搜索范围、排序、分页和结果形状 |
| `get_forum_level` 方法 | 同名 API 包仍在 | 保留 `Forums.GetForumLevelAsync`。核对独立调用和吧群发送前置查询的差别 |
| `sign_growth_share` 方法 | `sign_growth` 仍在 | 保留 `Forums.SignGrowthAsync`。不得将分享动作和普通成长签到混为一项 |
| `get_self_follow_forums_v1` 包 | 包移除，本人关注列表入口也改变了分页 | 保留 `Forums.GetSelfFollowForumsV1Async` 和非 V1 入口。对照分页终止、返回明细及空列表 |
| `init_websocket` 包 | `Client.init_websocket` 仍在，初始化涉及 `upload_ws_sec` | 保留 `Client.InitWebSocketAsync`。分开核对连接预热与消息游标的初始化、失败回滚和并发 |
| `init_z_id` 包 | 新路径为 `init_zid` | 保留 `Client.InitZIdAsync`。确认来源、调用时机、返回和失败后可重试性，再调整内部映射 |

### 同名但签名变化的 18 个方法

| 上游方法 | 新版变化 | C# 保留项与修复条件 |
| --- | --- | --- |
| `del_posts`、`del_threads`、`handle_unblock_appeals`、`get_group_msg` | ID 参数从列表改为 `Iterable[int]` | 保留现有集合参数，核对枚举次数、顺序、空集、重复项、批量上限和操作标志 |
| `get_bawu_blacklist`、`get_unblock_appeals` | 增加 `id_` 筛选 | 保留未筛选查询。复核标识种类、权限、默认页大小和无结果 |
| `get_bawu_postlogs`、`get_bawu_userlogs` | `search_value` 改为 `id_`，时间注解改用别名，日志类型改名 | 保留查询选项对象，核对用户名、ID、搜索类型、时间边界和操作人字段 |
| `get_blocks` | `name` 改为可选的 `id_` | 保留 `GetBlocksAsync` 的 `userName` 语义。验证空值与各类标识转换 |
| `get_comments` | 新增排序参数，默认 `CommentSortType.ASC` | 保留 `GetCommentsAsync` 的定位与分页。对照缺省排序与明确指定时的请求及结果 |
| `get_roomlist_by_fid`、`join_chatroom` | `forum_id` 改 `fid`，`room_id` 改 `chatroom_id` | 复核 ID 映射。C# 查询房间列表和发送吧群消息不等于有独立的入群操作 |
| `get_self_follow_forums` | 不再接收 `pn`、`rn` | 保留 `GetSelfFollowForumsAsync` 的默认值，验证完整性、空结果和 `has_more` 来源 |
| `get_user_posts`、`get_user_threads` | 用户标识必填，后者移除 `public_only`，本人操作另列 | 保留 Users 的两个具名查询及 `publicOnly=true`。验证本人、他人、公开与不可见内容的边界 |
| `init_websocket` | 新增 `client_version`、`full` | 验证预热与完整初始化的条件、连接复用和资源释放，不擅改 C# 默认路径 |
| `recover` | [批量恢复](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/client.py#L2304-L2323) 接收一组 `RecoverReq`，说明限定至多 20 项 | 保留 `RecoverAsync` 的单项参数。扩展前验证 0、1、20、21 项，主题、楼层、隐藏、失败回执与部分成功 |
| `send_chatroom_msg` | `forum_id`、`atuser_ids`、`robotc` 改为 `fid`、`at_user_ids`、`robot`，提及列表接受可迭代对象 | 保留 `SendChatroomMessageAsync`。核对提及位置、去重、机器人选项与发送失败后的状态 |

### API 包与顶层导出

以下列出全部新增包路径，嵌套包用点分隔。包名大小写按源码保留。涉及新方法的验证条件见上表，内部支撑包需另外复核调用链。

| 分组 | 相对 `aiotieba.api` 的新增路径 | 额外核对 |
| --- | --- | --- |
| 互动、关注与搜索 | `add_poll`、`follow_forums`、`get_follow_forums_pc`、`search_global`、`search_in_forum` | 输入范围、批量语义和返回模型 |
| 用户与吧务 | `get_bawu_memberlist`、`get_bawu_task`、`get_uinfo_userCard`、`get_user_contents_pc`、`get_user_contents_pc.get_posts`、`remove_invalid_fans` | 用户卡、PC 历史、本人信息和管理视角的字段优先级 |
| 消息与吧群 | `get_agrees`、`join_chatroom`、`get_chatroom_blocks`、`get_chatroom_detail`、`get_chatroom_msgs`、`block_chatroom_user`、`unblock_chatroom_user`、`withdraw_chatroom_msg` | 区分私信、吧群读取、发送和管理，核对操作权限和回执 |
| 连接与状态 | `init_baidu_id`、`init_zid`、`upload_ws_sec`、`get_lcm_token`、`login_blcp_cloud_ctrl`、`login_blcp_im`、`login_blcp_lcm` | 对照初始化、状态所有权、取消、异常与释放。独立的支撑包不必逐一暴露给调用方 |

八个原有包的直接导出也发生变化。

| 包 | 导出差异 | 完成复核的条件 |
| --- | --- | --- |
| `_classdef` | 增加 `PrivSets`、`UserInfo_ws`，移除该路径的 `Account` | 区分隐私和消息用户模型。顶层 `Account` 仍从 `core` 导出，保留现有构造方式 |
| `get_bawu_perm` | 增加 `UserInfo_perm` | 验证成员资料与权限标志的关联及缺省值 |
| `get_bawu_postlogs`、`get_bawu_userlogs` | `Postlog`、`Postlogs`、`Userlog`、`Userlogs` 改为 `BawuPostLog`、`BawuPostLogs`、`BawuUserLog`、`BawuUserLogs` | 核对实际字段及分页，C# 已使用规范名称的部分无需再次改名 |
| `get_forum` | 增加 `BawuInfo_f` | 验证吧资料的管理成员列表、角色和缺省值 |
| `recover` | 增加 `RecoverReq`、`RecoverReqs` | 区分恢复对象与返回记录，按上表验证批量边界 |
| `send_msg`、`set_msg_readed` | 增加 `SendMsgResult`、`SetMsgReadedResult` | 比较服务回执与游标更新。保留 C# 私信返回的消息 ID 和已读返回的布尔值 |

[顶层入口](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/__init__.py) 新增 `PrivSets` 和 `ProxyConfig` 导出。前者需要核对隐私设置的组合、缺省与旧字段兼容，后者需要核对宿主配置和传输适用范围。不要据此增设第二套 C# 配置入口。旧入口的 `os` 等运行环境辅助导入不列为产品契约。

[enums.py](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/enums.py) 的枚举类从 15 个变为 23 个。新增 `BlcpStatus`、`ChatroomBlockDuration`、`CommentSortType`、`ContentType`、`PrivFollow`、`PrivPost`、`SearchGlobalType`、`SearchInForumType`、`ThreadType`，移除 `SearchType`。`BawuType`、`PrivLike`、`PrivReply`、`ReqUInfo` 的成员名称集合发生变化。对照时还要检查数值、组合标志、未知值与序列化，不能只看名称。

### 返回模型与内容分类

对 `api/**/_classdef.py` 和 `api/**/_classdef/*.py` 等模型文件，按相对文件路径和类名匹配，比较非下划线开头的类直接声明的公开注解字段。161 个同路径同名类中有 37 个字段名集合变化。以下按使用场景归纳，字段改成计算属性、继承或改名都可能改变统计，不能据此推断调用方已丢失数据。

| 场景 | 源码差异举例 | 调整 C# 前必须具备的证据 |
| --- | --- | --- |
| 主题与楼层内容 | [主题](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/api/get_threads/_classdef.py#L105-L124)和[楼层](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/api/get_posts/_classdef.py#L180-L204)的 `2`、`11` 属于表情，`4` 是提及并参与文本。C# 的 `ContentMapper` 主题分支把 `2` 归为 `FragAt`、`4` 归为 `FragText`。这个差异在旧上游已经存在 | 各来源的最小输入、当前与目标 `Ats`、`Emojis`、`Texts`、`Frags`、拼接正文和导出结果。先解决提及与文本的类型、顺序和去重兼容问题 |
| 用户与资料 | [UserInfo 与 PrivSets](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/api/_classdef/user.py) 使用组合隐私设置，部分来源新增主题数。昵称、会员、资料图和用户在吧内的属性均有变化 | 按来源分别重放字段缺失、零值、权限限制和资料合并优先级，明示旧字段如何保留 |
| 提及、回复与恢复 | [Reply](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/api/get_replys/_classdef.py)、`At`、`Recover` 的对象类型、关联主题和楼层表达变化 | 同一输入验证 ID、作者、文本、内容类型、空引用及兼容属性，分别覆盖 HTTP 与 WebSocket |
| 主题、评论与用户历史 | 转发状态、收藏数、楼中楼图片、赞踩数、分页总数、用户历史的关联主题与片段变化 | 重放空页、多媒体、已删转发、未知片段和多页边界，验证分页和现有结果集合 |
| 贴吧和吧务 | 本人关注列表的统计与分页、广场统计、管理角色、黑名单操作人和封禁时间等变化 | 核对统计单位、时间、昵称与身份回退，明确缺字段和确实为零的区别 |

::: details 另有 40 个签名未变、方法体有变化的入口

逐方法比较去掉文档字符串后的 Python 语法树，不计注释、缩进和行号。内部调用改名也会进入下表。以下是行为复核清单，不能据此判定已有 40 个行为错误。

| 领域 | 上游方法 | 复核重点 |
| --- | --- | --- |
| 读取与用户资料 | `get_bawu_info`、`get_blacklist_old`、`get_dislike_forums`、`get_follow_forums`、`get_forum_detail`、`get_homepage`、`get_last_replyers`、`get_posts`、`get_recovers`、`get_self_info`、`get_square_forums`、`get_tab_map`、`get_threads`、`get_user_info`、`tieba_uid2user_info` | 标识解析、字段来源、分页和默认值 |
| 消息与回执 | `get_replys`、`send_msg`、`set_msg_readed` | 响应解析、消息 ID、群组状态与游标推进 |
| 关系和签到 | `follow_forum`、`follow_user`、`remove_fan`、`set_blacklist`、`sign_forum`、`unfollow_forum`、`unfollow_user` | 身份查询、幂等边界、前置条件和回执 |
| 互动和管理 | `agree`、`block`、`del_post`、`del_thread`、`disagree`、`good`、`hide_thread`、`recover_post`、`recover_thread`、`top`、`unagree`、`undisagree`、`ungood`、`unhide_thread`、`untop` | 操作标志、认证与取消顺序、失败时禁止额外写入 |

:::

::: details 37 个模型的字段名变化与 14 处同名字段的注解变化

位置相对当前源码的 `src/aiotieba/api/`，省略末尾的 `/_classdef.py` 或 `.py`。表中的增减只针对直接声明的注解字段，未计算属性、运行时别名与继承。

| 位置 | 类型 | 增加的字段 | 不再直接声明的字段 |
| --- | --- | --- | --- |
| `_classdef/contents` | `FragUnknown` | `data` | `proto` |
| `_classdef/user` | `UserInfo` | `priv`、`thread_num` | `bduk`、`is_god`、`priv_like`、`priv_reply` |
| `get_ats` | `At` | `content_type`、`fid`、`post`、`thread` | `is_comment`、`is_thread` |
| `get_ats` | `UserInfo_at` | `priv` | `priv_like`、`priv_reply` |
| `get_bawu_blacklist` | `BawuBlacklistUser` | `nick_name_old`、`op_user_name` | `portrait` |
| `get_bawu_blacklist` | `Page_bwblacklist` | `page_size` | 无 |
| `get_bawu_perm` | `BawuPerm` | `user` | 无 |
| `get_blocks` | `Block` | `block_time`、`nick_name_new` | `nick_name_old` |
| `get_comments` | `Contents_c` | `imgs` | 无 |
| `get_comments` | `Post_c` | `agree`、`disagree` | 无 |
| `get_comments` | `Thread_c` | `floor_num` | 无 |
| `get_comments` | `UserInfo_c` | `priv` | `is_god`、`priv_like`、`priv_reply` |
| `get_comments` | `UserInfo_cp` | `priv` | `is_god`、`priv_like`、`priv_reply` |
| `get_comments` | `UserInfo_ct` | `is_vip` | `is_god` |
| `get_dislike_forums` | `DislikeForum` | 无 | `is_followed` |
| `get_forum` | `Forum` | `admins` | 无 |
| `get_posts` | `Comment_p` | 无 | `agree`、`disagree` |
| `get_posts` | `Page_p` | 无 | `total_count` |
| `get_posts` | `ShareThread_pt` | `agree`、`disagree`、`is_deleted`、`reply_num`、`share_num`、`type`、`user` | 无 |
| `get_posts` | `Thread_p` | `collect_num` | 无 |
| `get_posts` | `UserInfo_p` | `priv` | `is_god`、`priv_like`、`priv_reply` |
| `get_posts` | `UserInfo_pt` | `gender`、`priv` | `is_god`、`is_vip`、`priv_like`、`priv_reply` |
| `get_recovers` | `Recover` | `content_type`、`post`、`thread` | `is_floor` |
| `get_replys` | `Reply` | `content_type`、`contents`、`post`、`thread` | `is_comment`、`post_user`、`ppid`、`text`、`thread_user`、`tid` |
| `get_self_follow_forums` | `SelfFollowForum` | `hot_num`、`member_count`、`thread_num`、`today_thread_num` | 无 |
| `get_self_follow_forums` | `SelfFollowForums` | 无 | `has_more` |
| `get_square_forums` | `SquareForum` | `thread_num` | `post_num` |
| `get_threads` | `UserInfo_t` | `priv` | `is_god`、`priv_like`、`priv_reply` |
| `get_uinfo_getuserinfo_app` | `UserInfo_guinfo_app` | 无 | `is_god` |
| `get_user_contents` | `Contents_up` | `ats`、`imgs` | 无 |
| `get_user_contents` | `UserPost` | `content_type`、`thread` | `is_comment` |
| `get_user_contents` | `UserPosts` | `thread` | 无 |
| `get_user_forum_info` | `UserForumInfo` | `bawu_type`、`continuous_sign_days` | `high_light_sign_days`、`identify`、`member_rank`、`role_name` |
| `get_user_forum_info` | `UserInfo_uf` | 无 | `is_like` |
| `profile` | `FragImage_pf` | `origin_size` | `big_src` |
| `profile` | `UserInfo_pf` | `priv`、`thread_num` | `is_god`、`priv_like`、`priv_reply` |
| `tieba_uid2user_info` | `UserInfo_TUid` | 无 | `is_god` |

以下同名字段的类型注解发生变化，部分模型与前表重叠。公开字段的精度与可空性、未知枚举值、布尔值映射及类型别名需逐项复核。以语音时长为例，C# 的 `FragVoice.Duration` 为整数。评估新语义前，应覆盖非整秒输入，并核对导出单位与舍入行为。

| 位置 | 字段 | 旧注解 | 新注解 |
| --- | --- | --- | --- |
| `_classdef/contents` | `FragVoice.duration` | `int` | `float` |
| `_classdef/contents` | `TypeFragVoice.duration` | `int` | `float` |
| `get_ats` | `Page_at.has_prev` | `int` | `bool` |
| `get_comments` | `Thread_c.type` | `int` | `ThreadType` |
| `get_forum_level` | `LevelInfo.is_like` | `int` | `bool` |
| `get_member_users` | `Page_member.has_prev` | `int` | `bool` |
| `get_posts` | `Thread_p.type` | `int` | `ThreadType` |
| `get_rank_users` | `Page_rank.has_prev` | `int` | `bool` |
| `get_replys` | `Reply.user` | `UserInfo_reply` | `UserInfo_rep` |
| `get_replys` | `Replys.page` | `Page_reply` | `Page_rep` |
| `get_threads` | `Thread.type` | `int` | `ThreadType` |
| `get_uinfo_panel` | `UserInfo_panel.age` | `int` | `float` |
| `get_user_contents` | `FragVoice_up.duration` | `int` | `float` |
| `get_user_contents` | `UserThread.type` | `int` | `ThreadType` |

:::

### 协议源文件复核

按 `.proto` 文件名核对，当前 C# 有 66 份，新版上游 64 份，各自内部文件名均唯一。61 份同名文件中，去掉注释与空白后有 41 份文本相同，20 份有差异。文本检查只用于定位复核范围，不能证明网络互通。

| 需要复核的文件，省略 `.proto` | 观察与后续验证 |
| --- | --- |
| `ReplyMeReqIdl`、`ReplyMeResIdl` | [上游请求](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/api/get_replys/protobuf/ReplyMeReqIdl.proto) 的 `pn` 为 `int32`，`common` 编号为 3。C# 分别为 `string` 和 2。响应结构也有变化。优先用各自版本的样例复核请求字节、错误和解包结果 |
| `CommitPersonalMsgResIdl`、`CommitReceivedPmsgResIdl`、`UpdateClientInfoResIdl` | 上游返回更多回执和用户字段。验证缺失值、游标推进、重复回执及失败回滚 |
| `PbContent`、`PbFloorReqIdl`、`Post`、`PostInfoList`、`ThreadInfo`、`User`、`UserPostReqIdl` | 包含头像、排序、用户、主题统计、字段命名及 C# 独有内容。按嵌套类型、字段号、类型和重复性核实，再比较映射结果 |
| `FrsPageReqIdl`、`FrsPageResIdl`、`GetBawuInfoResIdl` | 核对当前请求分支使用的加载选项、布局数据和角色信息，保留已有解析能力 |
| `GetDislikeListResIdl`、`GetUserInfoResIdl`、`SetUserBlackReqIdl`、`Lcm`、`Rpc` | 初筛差异涉及声明或导入顺序、生成选项。用描述符确认字段语义，避免只为文本一致而重新生成 |
| 仅上游同名清单出现 `AddPollReqIdl`、`AddPollResIdl`、`UpdateClientInfoReqIdl` | 投票能力另立需求。连接初始化先查当前等效请求，不能仅凭文件名判断缺功能 |
| 仅 C# 同名清单出现 `AddPostReqIdl`、`AddPostResIdl`、`LayoutFactory`、`WsReq`、`WsRes` | 先查 C# 调用点、历史来源与兼容约束，保留使用中的文件 |

协议变更需单独审阅源文件和再生成差异，验证双目标构建、固定离线样例、公开快照与现有调用方。不得直接覆盖本仓库的协议或手改派生的 C# 文件。

### WebSocket 关闭与在途请求

[固定上游的 `close`](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/core/websocket/core.py#L224-L257) 在等待底层连接关闭前调用 `waiter.fail_all`。C# 内部引擎先停止旧连接登记新请求，再依次观察底层关闭、监听和心跳的结果，以保留多个故障的详情和顺序。随后引擎结算未决请求、结束推送并尝试释放连接。此流程依赖底层操作响应关闭或取消。

| 操作 | 连接与推送 | 已发送请求 |
| --- | --- | --- |
| 内部 `CloseAsync` 正常完成 | 连接释放一次，已缓冲的推送可读完，随后推送流正常结束 | 仍待响应的请求以 `TiebaWebSocketConnectionLostException` 结束 |
| 底层关闭响应关闭者的取消，且无其他故障 | 连接释放一次，推送正常结束。关闭任务携带原关闭令牌进入取消状态 | 仍待响应的请求以相同的连接丢失异常类型结束 |
| 同步 `Dispose()` 先取得关闭权且无其他故障 | 直接释放连接一次，推送正常结束 | 仍待响应的请求以连接丢失异常结束 |

先收到回复或已由自己的令牌取消的请求保留原结果。并发关闭按连接实例取得一次关闭权，较早连接的迟到故障不会摘除后来建立的连接。独立的后台故障仍会传给等待者。释放失败由关闭者观察，已经结算的请求和推送保留原结果。

客户端同步释放时，会话停止接受新的 WebSocket 预热。当前预热在底层操作结束后保留其结果，排队的预热随后以 `ObjectDisposedException` 结束，不再尝试连接。等待期间由调用方取消的预热保留原取消令牌。`WebSocketWarmupShutdownTests` 在离线环境验证这些结果和连接释放次数。

公开客户端提供同步 `Dispose()`。业务调用可通过公开基类 `TiebaTransportException` 处理上述连接丢失。`WebSocketShutdownTests`、`WebSocketShutdownRaceTests` 和 `WebSocketShutdownRoutingTests` 使用内存连接验证关闭、竞争及调度。最后一组在真实引擎收到握手响应并发送业务帧后关闭，两种关闭路径在 `Auto` 和 `WebSocketOnly` 下均只发送一次业务帧，HTTP 调用为零。

业务请求尚未派发且连接建立失败时，有 HTTP 路径的双传输操作仍可在 `Auto` 下回退一次。若调度器决定是否回退时会话已停止接受 WebSocket 预热，则保留原异常及其内部错误，即使外借的 `HttpClient` 仍可用也不启动回退。此检查不会撤回已选定或进行中的请求。

## 内部实现映射与认证注记

下表保留 C# 当前实现所依据的原始包标识。已从新版移除的五个路径在[历史入口表](#移除的-4-个方法与失效的-5-个包路径)中列明，查阅相应源码时使用 v4.6.4。

这一节取代了旧的独立 Python API 映射文件。只要你新增、删除、重命名或移动内部 `Api/**` 实现，就要同步更新这里。

- `内部 C# 类型` 是当前承载上游映射的具体内部请求族系或辅助类型。
- `实现文件` 是对齐工作发生变化时需要更新的规范代码锚点。
- `需要认证` 取代了旧的 `RequireBduss` 标记约定：`是` 表示内部 API 需要认证上下文；`否` 表示它不依赖那个旧标记。

| 上游 Python 族系 | 内部 C# 类型 | 实现文件 | 需要认证 |
| --- | --- | --- | --- |
| `aiotieba.api.add_bawu` | `AddBaWu` | `AioTieba4DotNet/Api/AddBaWu/AddBaWu.cs` | 是 |
| `aiotieba.api.add_bawu_blacklist` | `AddBawuBlacklist` | `AioTieba4DotNet/Api/AddBawuBlacklist/AddBawuBlacklist.cs` | 是 |
| `aiotieba.api.add_blacklist_old` | `AddBlacklistOld` | `AioTieba4DotNet/Api/AddBlacklistOld/AddBlacklistOld.cs` | 是 |
| `aiotieba.api.add_post` | `AddPost` | `AioTieba4DotNet/Api/AddPost/AddPost.cs` | 是 |
| `aiotieba.api.agree` | `Agree` | `AioTieba4DotNet/Api/Agree/Agree.cs` | 是 |
| `aiotieba.api.block` | `Block` | `AioTieba4DotNet/Api/Block/Block.cs` | 是 |
| `aiotieba.api.del_bawu` | `DelBaWu` | `AioTieba4DotNet/Api/DelBaWu/DelBaWu.cs` | 是 |
| `aiotieba.api.del_bawu_blacklist` | `DelBawuBlacklist` | `AioTieba4DotNet/Api/DelBawuBlacklist/DelBawuBlacklist.cs` | 是 |
| `aiotieba.api.del_blacklist_old` | `DelBlacklistOld` | `AioTieba4DotNet/Api/DelBlacklistOld/DelBlacklistOld.cs` | 是 |
| `aiotieba.api.del_post` | `DelPost` | `AioTieba4DotNet/Api/DelPost/DelPost.cs` | 是 |
| `aiotieba.api.del_posts` | `DelPosts` | `AioTieba4DotNet/Api/DelPosts/DelPosts.cs` | 是 |
| `aiotieba.api.del_thread` | `DelThread` | `AioTieba4DotNet/Api/DelThread/DelThread.cs` | 是 |
| `aiotieba.api.del_threads` | `DelThreads` | `AioTieba4DotNet/Api/DelThreads/DelThreads.cs` | 是 |
| `aiotieba.api.dislike_forum` | `DislikeForum` | `AioTieba4DotNet/Api/DislikeForum/DislikeForum.cs` | 是 |
| `aiotieba.api.follow_forum` | `LikeForum` | `AioTieba4DotNet/Api/LikeForum/LikeForum.cs` | 是 |
| `aiotieba.api.follow_user` | `FollowUser` | `AioTieba4DotNet/Api/FollowUser/FollowUser.cs` | 是 |
| `aiotieba.api.get_ats` | `GetAts` | `AioTieba4DotNet/Api/GetAts/GetAts.cs` | 是 |
| `aiotieba.api.get_bawu_blacklist` | `GetBawuBlacklist` | `AioTieba4DotNet/Api/GetBawuBlacklist/GetBawuBlacklist.cs` | 是 |
| `aiotieba.api.get_bawu_info` | `GetBawuInfo` | `AioTieba4DotNet/Api/GetBawuInfo/GetBawuInfo.cs` | 否 |
| `aiotieba.api.get_bawu_perm` | `GetBawuPerm` | `AioTieba4DotNet/Api/GetBawuPerm/GetBawuPerm.cs` | 是 |
| `aiotieba.api.get_bawu_postlogs` | `GetBawuPostlogs` | `AioTieba4DotNet/Api/GetBawuPostlogs/GetBawuPostlogs.cs` | 是 |
| `aiotieba.api.get_bawu_userlogs` | `GetBawuUserlogs` | `AioTieba4DotNet/Api/GetBawuUserlogs/GetBawuUserlogs.cs` | 是 |
| `aiotieba.api.get_blacklist` | `GetBlacklist` | `AioTieba4DotNet/Api/GetBlacklist/GetBlacklist.cs` | 是 |
| `aiotieba.api.get_blacklist_old` | `GetBlacklistOld` | `AioTieba4DotNet/Api/GetBlacklistOld/GetBlacklistOld.cs` | 是 |
| `aiotieba.api.get_blocks` | `GetBlocks` | `AioTieba4DotNet/Api/GetBlocks/GetBlocks.cs` | 是 |
| `aiotieba.api.get_cid` | `GetCid` | `AioTieba4DotNet/Api/GetCid/GetCid.cs` | 是 |
| `aiotieba.api.get_comments` | `GetComments` | `AioTieba4DotNet/Api/GetComments/GetComments.cs` | 否 |
| `aiotieba.api.get_dislike_forums` | `GetDislikeForums` | `AioTieba4DotNet/Api/GetDislikeForums/GetDislikeForums.cs` | 是 |
| `aiotieba.api.get_fans` | `GetFans` | `AioTieba4DotNet/Api/GetFans/GetFans.cs` | 是 |
| `aiotieba.api.get_fid` | `GetFid` | `AioTieba4DotNet/Api/GetFid/GetFid.cs` | 否 |
| `aiotieba.api.get_follow_forums` | `GetFollowForums` | `AioTieba4DotNet/Api/GetFollowForums/GetFollowForums.cs` | 否 |
| `aiotieba.api.get_follows` | `GetFollows` | `AioTieba4DotNet/Api/GetFollows/GetFollows.cs` | 否 |
| `aiotieba.api.get_forum` | `GetForum` | `AioTieba4DotNet/Api/GetForum/GetForum.cs` | 否 |
| `aiotieba.api.get_forum_detail` | `GetForumDetail` | `AioTieba4DotNet/Api/GetForumDetail/GetForumDetail.cs` | 否 |
| `aiotieba.api.get_forum_level` | `GetForumLevel` | `AioTieba4DotNet/Api/GetForumLevel/GetForumLevel.cs` | 是 |
| `aiotieba.api.get_group_msg` | `GetGroupMsg` | `AioTieba4DotNet/Api/GetGroupMsg/GetGroupMsg.cs` | 是 |
| `aiotieba.api.get_images` | `GetImages` | `AioTieba4DotNet/Api/GetImages/GetImages.cs` | 否 |
| `aiotieba.api.get_last_replyers` | `GetLastReplyers` | `AioTieba4DotNet/Api/GetLastReplyers/GetLastReplyers.cs` | 否 |
| `aiotieba.api.get_member_users` | `GetMemberUsers` | `AioTieba4DotNet/Api/GetMemberUsers/GetMemberUsers.cs` | 是 |
| `aiotieba.api.get_rank_forums` | `GetRankForums` | `AioTieba4DotNet/Api/GetRankForums/GetRankForums.cs` | 否 |
| `aiotieba.api.get_rank_users` | `GetRankUsers` | `AioTieba4DotNet/Api/GetRankUsers/GetRankUsers.cs` | 否 |
| `aiotieba.api.get_recom_status` | `GetRecomStatus` | `AioTieba4DotNet/Api/GetRecomStatus/GetRecomStatus.cs` | 是 |
| `aiotieba.api.get_recover_info` | `GetRecoverInfo` | `AioTieba4DotNet/Api/GetRecoverInfo/GetRecoverInfo.cs` | 是 |
| `aiotieba.api.get_recovers` | `GetRecovers` | `AioTieba4DotNet/Api/GetRecovers/GetRecovers.cs` | 是 |
| `aiotieba.api.get_replys` | `GetReplys` | `AioTieba4DotNet/Api/GetReplys/GetReplys.cs` | 是 |
| `aiotieba.api.get_roomlist_by_fid` | `GetRoomListByFid` | `AioTieba4DotNet/Api/GetRoomListByFid/GetRoomListByFid.cs` | 是 |
| `aiotieba.api.get_self_follow_forums` | `GetSelfFollowForums` | `AioTieba4DotNet/Api/GetSelfFollowForums/GetSelfFollowForums.cs` | 是 |
| `aiotieba.api.get_self_follow_forums_v1` | `GetSelfFollowForumsV1` | `AioTieba4DotNet/Api/GetSelfFollowForumsV1/GetSelfFollowForumsV1.cs` | 是 |
| `aiotieba.api.get_selfinfo_initNickname` | `GetSelfInfoInitNickname` | `AioTieba4DotNet/Api/GetSelfInfoInitNickname/GetSelfInfoInitNickname.cs` | 是 |
| `aiotieba.api.get_selfinfo_moindex` | `GetSelfInfoMoIndex` | `AioTieba4DotNet/Api/GetSelfInfoMoIndex/GetSelfInfoMoIndex.cs` | 否 |
| `aiotieba.api.get_square_forums` | `GetSquareForums` | `AioTieba4DotNet/Api/GetSquareForums/GetSquareForums.cs` | 是 |
| `aiotieba.api.get_statistics` | `GetStatistics` | `AioTieba4DotNet/Api/GetStatistics/GetStatistics.cs` | 是 |
| `aiotieba.api.get_tab_map` | `GetTabMap` | `AioTieba4DotNet/Api/GetTabMap/GetTabMap.cs` | 是 |
| `aiotieba.api.get_posts` | `GetThreadPosts` | `AioTieba4DotNet/Api/GetThreadPosts/GetThreadPosts.cs` | 否 |
| `aiotieba.api.get_threads` | `GetThreads` | `AioTieba4DotNet/Api/GetThreads/GetThreads.cs` | 否 |
| `aiotieba.api.get_uinfo_getuserinfo_app` | `GetUInfoGetUserInfoApp` | `AioTieba4DotNet/Api/GetUInfoGetUserInfoApp/GetUInfoGetUserInfoApp.cs` | 否 |
| `aiotieba.api.get_uinfo_getUserInfo_web` | `GetUInfoGetUserInfoWeb` | `AioTieba4DotNet/Api/GetUInfoGetUserInfoWeb/GetUInfoGetUserInfoWeb.cs` | 否 |
| `aiotieba.api.get_uinfo_panel` | `GetUInfoPanel` | `AioTieba4DotNet/Api/GetUInfoPanel/GetUInfoPanel.cs` | 否 |
| `aiotieba.api.get_uinfo_user_json` | `GetUInfoUserJson` | `AioTieba4DotNet/Api/GetUInfoUserJson/GetUInfoUserJson.cs` | 否 |
| `aiotieba.api.get_unblock_appeals` | `GetUnblockAppeals` | `AioTieba4DotNet/Api/GetUnblockAppeals/GetUnblockAppeals.cs` | 是 |
| `aiotieba.api.get_user_contents.get_posts` | `GetPosts` | `AioTieba4DotNet/Api/GetUserContents/GetPosts.cs` | 是 |
| `aiotieba.api.get_user_contents.get_threads` | `GetUserThreads` | `AioTieba4DotNet/Api/GetUserContents/GetUserThreads.cs` | 是 |
| `aiotieba.api.get_user_forum_info` | `GetUserForumInfo` | `AioTieba4DotNet/Api/GetUserForumInfo/GetUserForumInfo.cs` | 是 |
| `aiotieba.api.good` | `Good` | `AioTieba4DotNet/Api/Good/Good.cs` | 是 |
| `aiotieba.api.handle_unblock_appeals` | `HandleUnblockAppeals` | `AioTieba4DotNet/Api/HandleUnblockAppeals/HandleUnblockAppeals.cs` | 是 |
| `aiotieba.api.init_websocket` | `InitWebSocket` | `AioTieba4DotNet/Api/InitWebSocket/InitWebSocket.cs` | 是 |
| `aiotieba.api.init_z_id` | `InitZId` | `AioTieba4DotNet/Api/InitZId/InitZId.cs` | 否 |
| `aiotieba.api.login` | `Login` | `AioTieba4DotNet/Api/Login/Login.cs` | 是 |
| `aiotieba.api.move` | `Move` | `AioTieba4DotNet/Api/Move/Move.cs` | 是 |
| `aiotieba.api.profile` | `GetUInfoProfile` | `AioTieba4DotNet/Api/Profile/GetUInfoProfile/GetUInfoProfile.cs` | 否 |
| `aiotieba.api.profile.get_homepage` | `GetHomepage` | `AioTieba4DotNet/Api/Profile/GetHomepage/GetHomepage.cs` | 否 |
| `aiotieba.api.push_notify` | `PushNotify` | `AioTieba4DotNet/Api/PushNotify/PushNotify.cs` | 否 |
| `aiotieba.api.recommend` | `Recommend` | `AioTieba4DotNet/Api/Recommend/Recommend.cs` | 是 |
| `aiotieba.api.recover` | `Recover` | `AioTieba4DotNet/Api/Recover/Recover.cs` | 是 |
| `aiotieba.api.remove_fan` | `RemoveFan` | `AioTieba4DotNet/Api/RemoveFan/RemoveFan.cs` | 是 |
| `aiotieba.api.search_exact` | `SearchExact` | `AioTieba4DotNet/Api/SearchExact/SearchExact.cs` | 否 |
| `aiotieba.api.send_msg` | `SendMsg` | `AioTieba4DotNet/Api/SendMsg/SendMsg.cs` | 是 |
| `aiotieba.api.set_bawu_perm` | `SetBawuPerm` | `AioTieba4DotNet/Api/SetBawuPerm/SetBawuPerm.cs` | 是 |
| `aiotieba.api.set_blacklist` | `SetBlacklist` | `AioTieba4DotNet/Api/SetBlacklist/SetBlacklist.cs` | 是 |
| `aiotieba.api.set_msg_readed` | `SetMsgReaded` | `AioTieba4DotNet/Api/SetMsgReaded/SetMsgReaded.cs` | 是 |
| `aiotieba.api.set_nickname_old` | `SetNicknameOld` | `AioTieba4DotNet/Api/SetNicknameOld/SetNicknameOld.cs` | 是 |
| `aiotieba.api.set_profile` | `SetProfile` | `AioTieba4DotNet/Api/SetProfile/SetProfile.cs` | 是 |
| `aiotieba.api.set_thread_privacy` | `SetThreadPrivacy` | `AioTieba4DotNet/Api/SetThreadPrivacy/SetThreadPrivacy.cs` | 是 |
| `aiotieba.api.sign_forum` | `Sign` | `AioTieba4DotNet/Api/Sign/Sign.cs` | 是 |
| `aiotieba.api.sign_forums` | `SignForums` | `AioTieba4DotNet/Api/SignForums/SignForums.cs` | 是 |
| `aiotieba.api.sign_growth` | `SignGrowth` | `AioTieba4DotNet/Api/SignGrowth/SignGrowth.cs` | 是 |
| `aiotieba.api.sync` | `Sync` | `AioTieba4DotNet/Api/Sync/Sync.cs` | 是 |
| `aiotieba.api.tieba_uid2user_info` | `TiebaUid2UserInfo` | `AioTieba4DotNet/Api/TiebaUid2UserInfo/TiebaUid2UserInfo.cs` | 否 |
| `aiotieba.api.top` | `Top` | `AioTieba4DotNet/Api/Top/Top.cs` | 是 |
| `aiotieba.api.unblock` | `Unblock` | `AioTieba4DotNet/Api/Unblock/Unblock.cs` | 是 |
| `aiotieba.api.undislike_forum` | `UndislikeForum` | `AioTieba4DotNet/Api/UndislikeForum/UndislikeForum.cs` | 是 |
| `aiotieba.api.unfollow_forum` | `UnlikeForum` | `AioTieba4DotNet/Api/UnlikeForum/UnlikeForum.cs` | 是 |
| `aiotieba.api.unfollow_user` | `UnfollowUser` | `AioTieba4DotNet/Api/UnfollowUser/UnfollowUser.cs` | 是 |
| `aiotieba.api.ungood` | `Ungood` | `AioTieba4DotNet/Api/Ungood/Ungood.cs` | 是 |

## 公开命名归一化映射

对齐行始终锚定在上游族系标识符上。`C# 表面` 列只使用归一化后的当前公开名称。旧公开名称仍然保留在下面的映射表中，这样调用方仍然可以搜索到被移除的别名、被移除的桥接层，以及改名后的同级族系符号。

### 已移除的别名与已移除的所有权桥接

| 所属模块 | 上游族系锚点 | 已移除的公开名称 | 归一化后的当前 C# 名称 | 类别 | 映射说明 |
| --- | --- | --- | --- | --- | --- |
| `Forums` | `aiotieba.api.follow_forum` | `IForumModule.LikeAsync(string fname, ...)` | `IForumModule.FollowAsync(string fname, ...)` | `等价别名` | 同一个上游族系，旧别名已移除。 |
| `Forums` | `aiotieba.api.unfollow_forum` | `IForumModule.UnlikeAsync(string fname, ...)` | `IForumModule.UnfollowAsync(string fname, ...)` | `等价别名` | 同一个上游族系，旧别名已移除。 |
| `Messages` | `aiotieba.api.get_ats` | `IUserModule.GetAtsAsync(int pn = 1, ...)` | `IMessagesModule.GetAtsAsync(int pn = 1, ...)` | `迁移桥接` | 收件箱 `@` 读取属于 `Messages`。 |
| `Messages` | `aiotieba.api.get_replys` | `IUserModule.GetRepliesAsync(int pn = 1, ...)` | `IMessagesModule.GetRepliesAsync(int pn = 1, ...)` | `迁移桥接` | 回复收件箱读取属于 `Messages`。 |
| `Admins` | `aiotieba.api.block` | `IUserModule.BlockAsync(ulong fid, string portrait, int day = 1, string reason = "", ...)` | `IAdminModule.BlockAsync(string fname, string portrait, int day = 1, string reason = "", ...)` | `迁移桥接` | 吧务和封禁工作属于 `Admins`；已不存在保留的 `fid` 重载。 |
| `Admins` | `aiotieba.api.block` | `IUserModule.BlockAsync(string fname, string portrait, int day = 1, string reason = "", ...)` | `IAdminModule.BlockAsync(string fname, string portrait, int day = 1, string reason = "", ...)` | `迁移桥接` | 吧务和封禁工作属于 `Admins`。 |
| `Admins` | `aiotieba.api.del_bawu` | `IForumModule.DelBaWuAsync(string fname, string portrait, string baWuType, ...)` | `IAdminModule.DelBawuAsync(string fname, string portrait, BawuType bawuType, ...)` | `迁移桥接` | 吧务成员移除属于 `Admins`。 |

### 已改名的规范项、同级族系项与形状项

| 所属模块 | 上游族系锚点 | 旧公开名称 | 归一化后的当前 C# 名称 | 类别 | 映射说明 |
| --- | --- | --- | --- | --- | --- |
| `Forums` | `aiotieba.api.get_self_follow_forums_v1` | `IForumModule.GetSelfFollowForumsPagedAsync(int pn = 1, int rn = 20, ...)` | `IForumModule.GetSelfFollowForumsV1Async(int pn = 1, int rn = 20, ...)` | `同级族系` | 这是与 `GetSelfFollowForumsAsync(...)` 并行支持的上游版本同级族系 API。 |
| `Forums` | `aiotieba.api.get_self_follow_forums_v1` | `SelfFollowForumsPaged` | `SelfFollowForumsV1` | `形状变体` | 受支持的 V1 同级族系容器。 |
| `Forums` | `aiotieba.api.get_self_follow_forums_v1` | `SelfFollowForumV1Item` | `SelfFollowForumV1` | `形状变体` | 受支持的 V1 同级族系项形状，与上游 `SelfFollowForumV1` 对齐。 |
| `Users` | `aiotieba.api.get_blacklist` | `IUserModule.GetBlacklistPermissionsAsync(...)` | `IUserModule.GetBlacklistAsync(...)` | `同级族系` | 在共享的 `Blacklist` 根下支持 `get_blacklist` 族系。 |
| `Users` | `aiotieba.api.set_blacklist` | `IUserModule.SetBlacklistPermissionsAsync(long userId, BlacklistType type = BlacklistType.All, ...)` | `IUserModule.SetBlacklistAsync(long userId, BlacklistType type = BlacklistType.All, ...)` | `同级族系` | 在共享的 `Blacklist` 根下支持 `set_blacklist` 写入族系。 |
| `Users` | `aiotieba.api.get_blacklist_old` | `IUserModule.GetBlacklistMutedAsync(int pn = 1, int rn = 20, ...)` | `IUserModule.GetBlacklistOldAsync(int pn = 1, int rn = 20, ...)` | `同级族系` | 在共享的 `Blacklist` 根下支持 `_old` 同级族系。 |
| `Users` | `aiotieba.api.add_blacklist_old` | `IUserModule.AddBlacklistMutedAsync(long userId, ...)` | `IUserModule.AddBlacklistOldAsync(long userId, ...)` | `同级族系` | 受支持的 `_old` 同级变更族系。 |
| `Users` | `aiotieba.api.del_blacklist_old` | `IUserModule.RemoveBlacklistMutedAsync(long userId, ...)` | `IUserModule.RemoveBlacklistOldAsync(long userId, ...)` | `同级族系` | 受支持的 `_old` 同级变更族系。 |
| `Users` | `aiotieba.api.get_blacklist` | `BlacklistPermissions` | `BlacklistUsers` | `形状变体` | 当前族系的列表形状。 |
| `Users` | `aiotieba.api.get_blacklist` | `BlacklistPermission` | `BlacklistUser` | `形状变体` | 当前族系的单项形状。 |
| `Users` | `aiotieba.api.get_blacklist_old` | `BlacklistMutedUsers` | `BlacklistOldUsers` | `形状变体` | `_old` 列表形状。 |
| `Users` | `aiotieba.api.get_blacklist_old` | `BlacklistMutedUser` | `BlacklistOldUser` | `形状变体` | `_old` 单项形状。 |
| `Users` | `aiotieba.api.get_uinfo_getuserinfo_app` | `IUserModule.GetBasicInfoAppAsync(int userId, ...)` | `IUserModule.GetUserInfoAppAsync(int userId, ...)` | `同级族系` | 这是与 `GetUserInfoWebAsync(...)` 并行支持的 App `user_info` 同级族系。 |
| `Users` | `aiotieba.api.get_uinfo_getuserinfo_app` | `UserInfoApp` | `UserInfo` | `形状变体` | App `user_info` 同级项现在返回共享的公开 `UserInfo` 契约，而不是端点专属 DTO。 |
| `Users` | `aiotieba.api.get_uinfo_getUserInfo_web` | `UserInfoWeb` | `UserInfo` | `形状变体` | Web `user_info` 同级项同样返回共享的公开 `UserInfo` 契约，而不是单独的端点专属 DTO。 |
| `Users` | `aiotieba.api.set_nickname_old` | `IUserModule.SetNicknameLegacyAsync(string nickName, ...)` | `IUserModule.SetNicknameAsync(string nickName, ...)` | `同级族系` | 这是与 `SetProfileAsync(...)` 并列支持的单字段昵称写入族系。 |
| `Admins` | `aiotieba.api.add_bawu` | `IAdminModule.AddBaWuAsync(string fname, string userName, BawuType bawuType, ...)` | `IAdminModule.AddBawuAsync(string fname, string userName, BawuType bawuType, ...)` | `规范操作` | 规范公开大小写已统一为 `Bawu`。 |
| `Admins` | `aiotieba.api.del_bawu` | `IAdminModule.DelBaWuAsync(string fname, string portrait, BawuType bawuType, ...)` | `IAdminModule.DelBawuAsync(string fname, string portrait, BawuType bawuType, ...)` | `规范操作` | 规范公开拼写保留了上游 `del` 动词，同时继续保持 `Bawu` 根名称。 |
| `Users` | `aiotieba.api.get_user_contents.get_posts` | `UserPostss` | `UserPostGroups` | `形状变体` | 公开 DTO 中的异常命名已归一化，但不改变上游族系锚点。 |

## 贴吧核心 / 关注 / 反感族系

| 功能 | 上游模块 | C# 表面 | 状态 | 对齐范围 | 维护责任域 | 功能分组 | 说明 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `follow_forum` | `aiotieba.api.follow_forum` | `IForumModule.FollowAsync(ulong)` / `FollowAsync(string)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结并验证了关注写入族系的 app-form 路径、签名输入顺序与公开表面命名；`LikeAsync(...)` 旧别名仍然保持移除。 |
| `unfollow_forum` | `aiotieba.api.unfollow_forum` | `IForumModule.UnfollowAsync(ulong)` / `UnfollowAsync(string)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了 legacy `/c/c/forum/unfavolike` 路径，并验证未额外引入 `_client_version` 等漂移字段。 |
| `sign_forum` | `aiotieba.api.sign_forum` | `IForumModule.SignAsync(string)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧基础/读取` | 当前对齐冻结了按吧名打包的单吧签到请求，并验证它继续保持上游 HTTP app-form 形状。 |
| `get_fid` | `aiotieba.api.get_fid` | `IForumModule.GetFidAsync(string)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧基础/读取` | 当前对齐验证了贴吧标识读取仍然锚定在冻结的 web GET 端点与 `fname`/`ie` 查询形状上。 |
| `get_forum` (`Forum`) | `aiotieba.api.get_forum` | `IForumModule.GetForumAsync(string)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧基础/读取` | 当前对齐冻结了 `frsBottom` 的 app host 与 HTTP scheme，防止漂移回 web host 或 HTTPS 变体。 |
| `get_forum_detail` (`Forum_detail`) | `aiotieba.api.get_forum_detail` | `IForumModule.GetDetailAsync(ulong)` 与 `IForumModule.GetDetailAsync(string)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧基础/读取` | 当前对齐冻结了 forum-detail app-proto 路径、HTTP scheme，以及 `CommonReq` 中不携带额外 `client_type` 的上游语义。 |
| `dislike_forum` | `aiotieba.api.dislike_forum` | `IForumModule.DislikeAsync(ulong)` / `DislikeAsync(string)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了首页反感写入族系的 JSON 负载键、来源标志与签名输入顺序。 |
| `undislike_forum` | `aiotieba.api.undislike_forum` | `IForumModule.UndislikeAsync(ulong)` / `UndislikeAsync(string)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了反感回滚族系的 `BDUSS` / `cuid` / `forum_id` 打包顺序。 |
| `get_follow_forums` (`FollowForum` / `FollowForums`) | `aiotieba.api.get_follow_forums` | `IForumModule.GetFollowForumsAsync(long userId, ...)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐验证了他人关注列表族系的认证 app-form 打包顺序与分页字段。 |
| `get_self_follow_forums` (`SelfFollowForum` / `SelfFollowForums`) | `aiotieba.api.get_self_follow_forums` | `IForumModule.GetSelfFollowForumsAsync(int pn = 1, int rn = 200, ...)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了当前账号关注列表的 web form 字段、cookie 与 `Subapp-Type: hybrid` 头语义。 |
| `get_self_follow_forums_v1` (`SelfFollowForumsV1` / `SelfFollowForumV1`) | `aiotieba.api.get_self_follow_forums_v1` | `IForumModule.GetSelfFollowForumsV1Async(int pn = 1, int rn = 20, ...)` | 已实现（历史路径） | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 保留 v3 的 V1 请求与分页容器。新版已移除此包。 |
| `get_dislike_forums` (`DislikeForum` / `DislikeForums`) | `aiotieba.api.get_dislike_forums` | `IForumModule.GetDislikeForumsAsync(int pn = 1, int rn = 20, ...)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了反感列表的 websocket-preferred→HTTP fallback 家族与 protobuf 分页负载。 |

## 贴吧发现 / 搜索 / 统计族系

| 功能 | 上游模块 | C# 表面 | 状态 | 对齐范围 | 维护责任域 | 功能分组 | 说明 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `get_cid` | `aiotieba.api.get_cid` | `IForumModule.GetCidAsync(string, string)` 与 `GetCidAsync(ulong, string)`；内部 `Api/GetCid/GetCid.cs` 会被 forum protocol 和 `IThreadModule.GoodAsync(...)` 复用。 | 已实现 | `论坛发现能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前公开表面把现有内部移植提升到贴吧发现能力上，而不重复实现 API。 |
| `get_images` (`Image` / `ImageBytes`) | `aiotieba.api.get_images` | `IForumModule.GetImageBytesAsync(string)`、`GetImageAsync(string)`、`GetImageByHashAsync(string, ForumImageSize)` 与 `GetPortraitAsync(string, ForumImageSize)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了图片族系的 `Referer: tieba.baidu.com`、HTTP host/scheme 与 hash/portrait URL 家族，确保不偏离冻结上游。 |
| `search_exact` (`ExactSearches`) | `aiotieba.api.search_exact` | `IForumModule.SearchExactAsync(string, ...)` 与 `SearchExactAsync(ulong, ...)` | 已实现（历史路径） | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 保留精确搜索的字段顺序、排序与分页语义。新版吧内和全吧搜索分别核对。 |
| `get_last_replyers` (`Thread_lp` / `Threads_lp` / `UserInfo_lp`) | `aiotieba.api.get_last_replyers` | `IForumModule.GetLastReplyersAsync(string, ...)` 与 `GetLastReplyersAsync(ulong, ...)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了该族系优先 WS、回退 HTTP 的传输顺序，以及 app-proto `frs/page` 负载形状。 |
| `get_member_users` (`MemberUser` / `MemberUsers`) | `aiotieba.api.get_member_users` | `IForumModule.GetMemberUsersAsync(string, ...)` 与 `GetMemberUsersAsync(ulong, ...)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了成员列表读取的 bawu web GET 查询、header 与 cookie 门槛。 |
| `get_rank_forums` (`RankForum` / `RankForums`) | `aiotieba.api.get_rank_forums` | `IForumModule.GetRankForumsAsync(string, ...)` 与 `GetRankForumsAsync(ulong, ...)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了签到排行页的 `/sign/index` 路径、查询参数与 web header 语义。 |
| `get_recom_status` (`RecomStatus`) | `aiotieba.api.get_recom_status` | `IForumModule.GetRecomStatusAsync(string)` 与 `GetRecomStatusAsync(ulong)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了推荐状态读取的 app-form 路径和分页哨兵值。 |
| `get_square_forums` (`SquareForum` / `SquareForums`) | `aiotieba.api.get_square_forums` | `IForumModule.GetSquareForumsAsync(string cname, ...)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了该发现族系的 websocket-preferred→HTTP fallback 顺序与 class-name protobuf 负载。 |
| `get_statistics` (`Statistics`) | `aiotieba.api.get_statistics` | `IForumModule.GetStatisticsAsync(string)` 与 `GetStatisticsAsync(ulong)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了统计读取的 app-form 路径，以及从旧到新的时间序列顺序映射。 |
| `get_forum_level` (`LevelInfo`) | `aiotieba.api.get_forum_level` | `IForumModule.GetForumLevelAsync(string)` 与 `GetForumLevelAsync(ulong)` | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了 level-info app-proto 请求与发起前的 self-info bootstrap 前置链。 |
| `get_roomlist_by_fid` (`RoomList`) | `aiotieba.api.get_roomlist_by_fid` | `IForumModule.GetRoomListByFidAsync(ulong fid, ...)`，通过 `ForumProtocol.GetRoomListByFidAsync(...)`、`Api/GetRoomListByFid/GetRoomListByFid.cs` 与 `Models/Forums/RoomList.cs` 暴露 | 已实现 | `论坛能力对齐` | `Forums` | `贴吧关注/反感/搜索/统计` | 当前对齐冻结了 chat `12.68.1.0` 客户端版本与 `data.list[*].room_list[*]` 的扁平化公开语义。 |

## 吧务 / 管理 / 申诉 / 封禁管理族系

| 功能 | 上游模块 | C# 表面 | 状态 | 对齐范围 | 维护责任域 | 功能分组 | 说明 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `add_bawu` | `aiotieba.api.add_bawu` | `IAdminModule.AddBawuAsync(string fname, string userName, BawuType bawuType, ...)`，通过 `AdminProtocol.AddBawuAsync(...)` 与 `Api/AddBaWu/AddBaWu.cs` 暴露 | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认公开 `Bawu` 根继续直接对齐上游 `add_bawu`，同时保持内部可按上游搜索的 `Api/AddBaWu` 族系不变。 |
| `add_bawu_blacklist` | `aiotieba.api.add_bawu_blacklist` | `IAdminModule.AddBawuBlacklistAsync(string fname, long userId, ...)`，通过 `AdminProtocol.AddBawuBlacklistAsync(...)` 与 `Api/AddBawuBlacklist/AddBawuBlacklist.cs` 暴露 | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认 `Admins` 上的 bawu 黑名单添加继续保留上游 `errno` / `errmsg` 形状与 HTTP 表单端点。 |
| `del_bawu` | `aiotieba.api.del_bawu` | `IAdminModule.DelBawuAsync(string fname, string portrait, BawuType bawuType, ...)`，通过 `AdminProtocol.DelBawuAsync(...)` 与 `Api/DelBawu/DelBaWu.cs` 暴露 | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认 bawu 移除能力继续只留在 `Admins` 上，而公开 `Bawu` 根仍可直接追溯到上游 `del_bawu`。 |
| `del_bawu_blacklist` | `aiotieba.api.del_bawu_blacklist` | `IAdminModule.DelBawuBlacklistAsync(string fname, long userId, ...)`，通过 `AdminProtocol.DelBawuBlacklistAsync(...)` 与 `Api/DelBawuBlacklist/DelBawuBlacklist.cs` 暴露 | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认 bawu 黑名单移除继续保留上游 `list[]` 表单打包和 `errno` / `errmsg` 响应形状。 |
| `get_bawu_blacklist` (`BawuBlacklistUser` / `BawuBlacklistUsers`) | `aiotieba.api.get_bawu_blacklist` | `IAdminModule.GetBawuBlacklistAsync(string fname, int pn = 1, ...)`，通过 `AdminProtocol.GetBawuBlacklistAsync(...)` 与 `Api/GetBawuBlacklist/GetBawuBlacklist.cs` 暴露 | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认专用 `Admins` 公开模块继续承载 bawu 黑名单读取，包括 HTML 列表解析和页面元数据映射。 |
| `get_bawu_info` (`BawuInfo` / `UserInfo_bawu`) | `aiotieba.api.get_bawu_info` | `IAdminModule.GetBawuInfoAsync(string fname, ...)`，通过 `AdminProtocol.GetBawuInfoAsync(...)` 与 `Api/GetBawuInfo/GetBawuInfo.cs` 暴露 | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认 bawu 团队信息继续保留上游优先 WebSocket、回退 HTTP 的传输形状。 |
| `get_bawu_perm` (`BawuPerm`) | `aiotieba.api.get_bawu_perm` | `IAdminModule.GetBawuPermAsync(string fname, string portrait, ...)`，通过 `AdminProtocol.GetBawuPermAsync(...)` 与 `Api/GetBawuPerm/GetBawuPerm.cs` 暴露 | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认 bawu 权限读取继续保留上游 `no` / `error` JSON 形状和标志映射。 |
| `get_bawu_postlogs` (`Postlog` / `Postlogs`) | `aiotieba.api.get_bawu_postlogs` | `IAdminModule.GetBawuPostLogsAsync(string fname, BawuPostLogQueryOptions? options = null, ...)`，通过 `AdminProtocol.GetBawuPostLogsAsync(...)` 与 `Api/GetBawuPostlogs/GetBawuPostlogs.cs` 暴露 | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认 bawu 帖子日志读取继续保持与上游一致的过滤项打包（`op_type`、`svalue`、`stype`、`begin`、`end`）以及 HTML/媒体映射。 |
| `get_bawu_userlogs` (`Userlog` / `Userlogs`) | `aiotieba.api.get_bawu_userlogs` | `IAdminModule.GetBawuUserLogsAsync(string fname, BawuUserLogQueryOptions? options = null, ...)`，通过 `AdminProtocol.GetBawuUserLogsAsync(...)` 与 `Api/GetBawuUserlogs/GetBawuUserlogs.cs` 暴露 | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认 bawu 用户日志读取继续保持从上游 HTML 形状中进行搜索类型归一化以及时长/页码解析。 |
| `set_bawu_perm` | `aiotieba.api.set_bawu_perm` | `IAdminModule.SetBawuPermAsync(string fname, string portrait, BawuPermType permissions, ...)`，通过 `AdminProtocol.SetBawuPermAsync(...)` 与 `Api/SetBawuPerm/SetBawuPerm.cs` 暴露 | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认 bawu 权限写入继续保留上游权限顺序 JSON 负载（`4,5,3,2`）以及当前仅认证可用的传输门槛。 |
| `get_unblock_appeals` (`Appeal` / `Appeals`) | `aiotieba.api.get_unblock_appeals` | `IAdminModule.GetUnblockAppealsAsync(string fname, int pn = 1, int rn = 20, ...)`，通过 `AdminProtocol.GetUnblockAppealsAsync(...)` 与 `Api/GetUnblockAppeals/GetUnblockAppeals.cs` 暴露 | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认解封申诉读取继续保留上游表单负载和 JSON 申诉列表映射。 |
| `handle_unblock_appeals` | `aiotieba.api.handle_unblock_appeals` | `IAdminModule.HandleUnblockAppealsAsync(string fname, IReadOnlyList<long> appealIds, bool refuse = false, ...)`，通过 `AdminProtocol.HandleUnblockAppealsAsync(...)` 与 `Api/HandleUnblockAppeals/HandleUnblockAppeals.cs` | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认解封申诉处理继续保留带索引的 `appeal_list[i]` 表单打包和上游 `status` 映射（`1` 接受 / `2` 拒绝）。 |
| `get_blocks` (`Block` / `Blocks`) | `aiotieba.api.get_blocks` | `IAdminModule.GetBlocksAsync(string fname, string userName = "", int pn = 1, ...)`，通过 `AdminProtocol.GetBlocksAsync(...)` 与 `Api/GetBlocks/GetBlocks.cs` | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认封禁列表读取继续保留上游 JSON 加内嵌 HTML 的页面/内容形状。 |
| `block` | `aiotieba.api.block` | `IAdminModule.BlockAsync(string fname, string portrait, int day = 1, string reason = "", ...)`，通过 `AdminProtocol.BlockAsync(...)` 暴露 | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认封禁管理继续仅保留在 `Admins` 上，并把 `/c/c/bawu/commitprison` 的 app-form scheme 固定回上游 `http`。 |
| `unblock` | `aiotieba.api.unblock` | `IAdminModule.UnblockAsync(string fname, long userId, ...)`，通过 `AdminProtocol.UnblockAsync(...)` 与 `Api/Unblock/Unblock.cs` | 已实现 | `管理能力对齐` | `Admins` | `破坏性清理/回滚验证` | 当前对齐确认解封操作继续保留上游 `block_un=-` / `block_uid` 表单负载以及认证与 TBS 门槛。 |

## 主题读取 / 恢复 / tab-map / 媒体族系

两条真实 WebSocket 读取用例已从 Governance 移至 Online 的 `Tier:Safe`，见 `ThreadWebSocketScenarioTests`。场景使用专用贴吧和 `WebSocketOnly`，分别标记 `Api:Threads.GetThreadsAsync` 与 `Api:Threads.GetPostsAsync`，阻断并检查两个目标 HTTP 端点的调用次数均为零。当前已核对用例发现和关闭开关时的跳过行为，未执行实网。Governance 只做离线检查。

| 功能 | 上游模块 | C# 表面 | 状态 | 对齐范围 | 维护责任域 | 功能分组 | 说明 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `get_threads` (`ShareThread` / `Thread` / `Threads` / `UserInfo_t`) | `aiotieba.api.get_threads` | `IThreadModule.GetThreadsAsync(string, ...)` 与 `GetThreadsAsync(ulong, ...)` | 已实现 | `主题能力对齐` | `Threads` | `主题读取/评论/tab-map/恢复检查` | 保留匿名 WebSocket 初始化。`FrsPageReqIdl` 首页使用 `pn=0`，`rn_need=rn+5`。在线场景检查的 HTTP 路径为 `/c/f/frs/page?cmd=301001`。 |
| `get_posts` (`Comment_p` / `Post` / `Posts` / `Thread_p` / `UserInfo_p` / `UserInfo_pt`) | `aiotieba.api.get_posts` | `IThreadModule.GetPostsAsync(...)` | 已实现 | `主题能力对齐` | `Threads` | `主题读取/评论/tab-map/恢复检查` | 默认优先 WebSocket，链路不可用时可回退 HTTP。保留 `rn>=2` 和 `lz`，预览开关控制 `with_floor` 与 `BDUSS`。[上游](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/api/get_posts/_api.py#L37-L41) 仅在 `with_comments` 为真时设置 `floor_rn` 和 `floor_sort_type`。C# 两种传输关闭预览时仍赋值，非默认值会改变请求字节。调整前须分开复测开关、非默认值及两种传输的请求和返回。在线场景检查的 HTTP 路径为 `/c/f/pb/page?cmd=302001`。 |
| `get_comments` (`Comment` / `Comments` / `Post_c` / `Thread_c` / `UserInfo_c` / `UserInfo_cp` / `UserInfo_ct`) | `aiotieba.api.get_comments` | `IThreadModule.GetCommentsAsync(...)` | 已实现 | `主题能力对齐` | `Threads` | `主题读取/评论/tab-map/恢复检查` | 当前对齐冻结了楼中楼读取的 WS 优先、HTTP 回退顺序，以及仅通过 `is_comment` 在 `pid` / `spid` 之间切换的上游分支语义。 |
| `get_recovers` (`Recover` / `Recovers`) | `aiotieba.api.get_recovers` | `IThreadModule.GetRecoversAsync(string, ...)` 与 `GetRecoversAsync(ulong, ...)` | 已实现 | `主题能力对齐` | `Threads` | `主题读取/评论/tab-map/恢复检查` | 当前对齐冻结了恢复列表读取属于 restricted moderation lane，而不是 safe 近似路径；它继续保持上游分页和可选 `uid` 过滤语义。 |
| `get_recover_info` (`RecoverInfo`) | `aiotieba.api.get_recover_info` | `IThreadModule.GetRecoverInfoAsync(string, long tid, long pid = 0, ...)` 与 `GetRecoverInfoAsync(ulong, long tid, long pid = 0, ...)` | 已实现 | `主题能力对齐` | `Threads` | `主题读取/评论/tab-map/恢复检查` | 当前对齐冻结了恢复详情读取属于 restricted moderation lane，并验证 `sub_type=1/2` 仍然只由 `pid` 是否为零决定。 |
| `recover` | `aiotieba.api.recover` | `IThreadModule.RecoverAsync(string fname, long tid = 0, long pid = 0, bool isHide = false, ...)` | 已实现 | `主题能力对齐` | `Threads` | `主题读取/评论/tab-map/恢复检查` | 当前对齐冻结了恢复写入属于 restricted moderation lane，且继续保持 `type_list[]`、`is_frs_mask_list[]` 与线程/回复分支的 pid-first 顺序语义。 |
| `get_tab_map` (`TabMap`) | `aiotieba.api.get_tab_map` | `IThreadModule.GetTabMapAsync(string, ...)` 与 `GetTabMapAsync(ulong, ...)` | 已实现 | `主题能力对齐` | `Threads` | `主题读取/评论/tab-map/恢复检查` | 当前对齐冻结了 tab-map 读取的 WS 优先、HTTP 回退顺序，以及仅依赖 `BDUSS` / `client_version` 而不引入额外 `TBS` 门槛的上游请求语义。 |

## 主题写入 / 管理 / 签到族系

| 功能 | 上游模块 | C# 表面 | 状态 | 对齐范围 | 维护责任域 | 功能分组 | 说明 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `add_post` | `aiotieba.api.add_post` | `IThreadModule.AddPostAsync(string fname, long tid, string content, string? showName = null, ...)` | 已实现（历史路径） | `主题写入能力对齐` | `Threads` | `主题写入/管理/签到族系` | 保留历史回复写入与可选 `showName` 映射。新版已移除此包。 |
| `agree` | `aiotieba.api.agree` | `IThreadModule.AgreeAsync(...)`、`DisagreeAsync(...)`、`UnagreeAsync(...)` 与 `UndisagreeAsync(...)` 都经由同一个上游族系路由。 | 已实现 | `主题写入能力对齐` | `Threads` | `主题写入/管理/签到族系` | `agree_type` 区分赞和踩，`op_type` 控制撤销。目标分类值相同，主题为 3、楼层为 1、楼中楼为 2。[上游](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/api/agree/_api.py#L25-L32) 使用 `content_type`，C# 保留 `obj_type`。表单键不同，服务端兼容性待确认。另行评审后再调整，复测各目标的操作、撤销、回执与失败路径。 |
| `del_post` | `aiotieba.api.del_post` | `IThreadModule.DelPostAsync(...)` | 已实现 | `主题写入能力对齐` | `Threads` | `主题写入/管理/签到族系` | 保留单条删除操作及其上游来源。 |
| `del_posts` | `aiotieba.api.del_posts` | `IThreadModule.DelPostsAsync(...)` | 已实现 | `主题写入能力对齐` | `Threads` | `主题写入/管理/签到族系` | 当前对齐冻结了批量删楼层的 restricted moderation lane、逗号拼接 id 载荷，以及仅在 `block=true` 时把 `type` 切到 `2` 的上游语义。 |
| `del_thread` | `aiotieba.api.del_thread` | `IThreadModule.DelThreadAsync(...)` | 已实现 | `主题写入能力对齐` | `Threads` | `主题写入/管理/签到族系` | 当前对齐确认单删主题帖当前只有 restricted moderation lane 拥有完整的 recover-proof 路径，不再把它描述成 safe 可替代验证。 |
| `del_threads` | `aiotieba.api.del_threads` | `IThreadModule.DelThreadsAsync(...)` | 已实现 | `主题写入能力对齐` | `Threads` | `主题写入/管理/签到族系` | 当前对齐冻结了批量删主题帖的 restricted moderation lane、逗号拼接 id 载荷，以及仅在 `block=true` 时把 `type` 切到 `2` 的上游语义。 |
| `good` | `aiotieba.api.good` | `IThreadModule.GoodAsync(...)` | 已实现 | `主题写入能力对齐` | `Threads` | `主题写入/管理/签到族系` | 当前对齐冻结了加精写入的 restricted moderation lane，并验证它继续通过 `cid` 承载可选 `cname` 解析结果。 |
| `ungood` | `aiotieba.api.ungood` | `IThreadModule.UngoodAsync(...)` | 已实现 | `主题写入能力对齐` | `Threads` | `主题写入/管理/签到族系` | 当前对齐冻结了取消加精写入的 restricted moderation lane，并验证它继续复用上游 `commitgood` 端点而不携带 `cid` / `ntn=set`。 |
| `top` | `aiotieba.api.top` | `IThreadModule.TopAsync(...)` 与 `UntopAsync(...)` | 已实现 | `主题写入能力对齐` | `Threads` | `主题写入/管理/签到族系` | 当前对齐冻结了置顶/撤销置顶的 restricted moderation lane，并验证 `ntn=set` 仍然只属于正向置顶路径。 |
| `move` | `aiotieba.api.move` | `IThreadModule.MoveAsync(...)` | 已实现 | `主题写入能力对齐` | `Threads` | `主题写入/管理/签到族系` | 当前对齐冻结了移动分区写入的 restricted moderation lane，并验证它继续把 `from_tab_id` / `to_tab_id` 保存在同一个 JSON `threads` 字段里。 |
| `recommend` | `aiotieba.api.recommend` | `IThreadModule.RecommendAsync(...)` | 已实现 | `主题写入能力对齐` | `Threads` | `主题写入/管理/签到族系` | 当前对齐冻结了推荐写入的 restricted moderation lane，并验证它继续保持 BDUSS-only 语义而不额外引入 `TBS`。 |
| `set_thread_privacy` | `aiotieba.api.set_thread_privacy` | `IThreadModule.SetThreadPrivacyAsync(...)` | 已实现 | `主题写入能力对齐` | `Threads` | `主题写入/管理/签到族系` | 当前对齐冻结了楼层隐私写入的 restricted moderation lane，并验证它继续通过 `is_hide` 表达隐私开关而不额外引入 `TBS`。 |
| `sign_forums` | `aiotieba.api.sign_forums` | `IForumModule.SignForumsAsync(...)`，通过 `ForumProtocol.SignForumsAsync(...)` 与 `Api/SignForums/SignForums.cs` | 已实现 | `论坛能力对齐` | `Forums` | `主题写入/管理/签到族系` | 当前对齐冻结了批量签到族系的 web-form 字段顺序、cookie 形状与 `Subapp-Type: hybrid` 请求头。 |
| `sign_growth` | `aiotieba.api.sign_growth` | `IForumModule.SignGrowthAsync(...)`，通过 `ForumProtocol.SignGrowthAsync(...)` 与 `Api/SignGrowth/SignGrowth.cs` | 已实现 | `论坛能力对齐` | `Forums` | `主题写入/管理/签到族系` | 当前对齐冻结了成长签到族系的 HTTPS web-form 路径与 `act_type=page_sign` 打包语义。 |

## 用户 / 社交 / 资料 / 旧式族系

| 功能 | 上游模块 | C# 表面 | 状态 | 对齐范围 | 维护责任域 | 功能分组 | 说明 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `add_blacklist_old` | `aiotieba.api.add_blacklist_old` | `IUserModule.AddBlacklistOldAsync(long userId, ...)`，通过 `UserProtocol.AddBlacklistOldAsync(...)` 与 `Api/AddBlacklistOld/AddBlacklistOld.cs` 暴露 | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | `_old` 黑名单添加变更作为受支持的同级族系继续公开存在，而不是并入 `SetBlacklistAsync(...)` 表面。 |
| `del_blacklist_old` | `aiotieba.api.del_blacklist_old` | `IUserModule.RemoveBlacklistOldAsync(long userId, ...)`，通过 `UserProtocol.RemoveBlacklistOldAsync(...)` 与 `Api/DelBlacklistOld/DelBlacklistOld.cs` 暴露 | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | `_old` 黑名单流程中的删除半段仍然是一级同级族系，这样调用方就能把它与权限写入语义区分开来。 |
| `follow_user` | `aiotieba.api.follow_user` | `IUserModule.FollowAsync(string portrait, ...)` | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | `docs/archive/todo.md` 只跟踪了友好的动词 `follow`，所以那份历史积压过于粗糙，不能作为权威对齐台账。 |
| `unfollow_user` | `aiotieba.api.unfollow_user` | `IUserModule.UnfollowAsync(string portrait, ...)` | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | `docs/archive/todo.md` 只跟踪了友好的动词 `unfollow`，所以那份历史积压名称没有保留精确的上游包身份。 |
| `get_ats` (`At` / `Ats`) | `aiotieba.api.get_ats` | `IMessagesModule.GetAtsAsync(int pn = 1, ...)`，通过 `MessagesProtocol.GetAtsAsync(...)` 与 `Api/GetAts/GetAts.cs` 暴露 | 已实现 | `消息归属对齐` | `Messages` | `用户/社交/资料` | 收件箱 `@` 读取现在只保留在 `Messages` 上；旧的 `Users.GetAtsAsync(...)` 桥接已从公开表面移除。 |
| `get_blacklist` (`BlacklistUser` / `BlacklistUsers`) | `aiotieba.api.get_blacklist` | `IUserModule.GetBlacklistAsync(...)` | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | `get_blacklist` 族系保持独立，并使用共享的 `Blacklist` 根，这样在概念上不会和 `_old` 同级族系混在一起。 |
| `get_blacklist_old` (`BlacklistOldUser` / `BlacklistOldUsers`) | `aiotieba.api.get_blacklist_old` | `IUserModule.GetBlacklistOldAsync(int pn = 1, int rn = 20, ...)`，通过 `UserProtocol.GetBlacklistOldAsync(...)` 与 `Api/GetBlacklistOld/GetBlacklistOld.cs` 暴露 | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | `_old` 黑名单读取族系保留了自己的分页/模型形状，以及优先 WS、回退 HTTP 的传输行为，而不是被折叠进 `GetBlacklistAsync(...)`。 |
| `get_fans` (`Fan` / `Fans`) | `aiotieba.api.get_fans` | `IUserModule.GetFansAsync(long userId, int pn = 1, ...)` | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | `docs/archive/todo.md` 仍把它显示为未勾选，尽管 v2 早就暴露了 `GetFansAsync`，所以那份历史积压已经过时。 |
| `get_follows` (`Follow` / `Follows`) | `aiotieba.api.get_follows` | `IUserModule.GetFollowsAsync(long userId, int pn = 1, ...)` | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | `docs/archive/todo.md` 标成了已完成，但台账现在保留了精确的上游包身份。 |
| `get_rank_users` (`RankUser` / `RankUsers`) | `aiotieba.api.get_rank_users` | `IUserModule.GetRankUsersAsync(string fname, int pn = 1, ...)`，通过 `UserProtocol.GetRankUsersAsync(...)` 与 `Api/GetRankUsers/GetRankUsers.cs` 暴露 | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | v3 user module 现在直接暴露上游 HTML rank-users 族系，并提供专用公开模型 `RankUser` / `RankUsers` 与针对行/页解析的确定性覆盖。 |
| `get_replys` (`Reply` / `Replys`) | `aiotieba.api.get_replys` | `IMessagesModule.GetRepliesAsync(int pn = 1, ...)`，通过 `MessagesProtocol.GetRepliesAsync(...)` 与 `Api/GetReplys/GetReplys.cs` 暴露 | 已实现 | `消息归属对齐` | `Messages` | `用户/社交/资料` | 回复收件箱读取现在只保留在 `Messages` 上；旧的 `Users.GetRepliesAsync(...)` 桥接已经移除，即使上游族系仍然保留了不规则的 `Replys` 拼写。 |
| `get_selfinfo_initNickname` | `aiotieba.api.get_selfinfo_initNickname` | `IUserModule.GetSelfInfoInitNicknameAsync(...)`，通过 `UserProtocol.GetSelfInfoInitNicknameAsync(...)` 与 `Api/GetSelfInfoInitNickname/GetSelfInfoInitNickname.cs` | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | v3 用户表面现在让这个直接兼容族系与合并后的便捷入口 `GetSelfInfoAsync()` 并存可用。 |
| `get_selfinfo_moindex` (`UserInfo_moindex`) | `aiotieba.api.get_selfinfo_moindex` | `IUserModule.GetSelfInfoMoIndexAsync(...)`，通过 `UserProtocol.GetSelfInfoMoIndexAsync(...)` 与 `Api/GetSelfInfoMoIndex/GetSelfInfoMoIndex.cs` | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | 这个直接的 moindex 族系现在被单独暴露出来，而不再只作为内部合并输入存在。 |
| `get_uinfo_getuserinfo_app` (`UserInfo_guinfo_app`) | `aiotieba.api.get_uinfo_getuserinfo_app` | `IUserModule.GetUserInfoAppAsync(int userId, ...)`，通过 `UserProtocol.GetUserInfoAppAsync(...)`、`Api/GetUInfoGetUserInfoApp/GetUInfoGetUserInfoApp.cs` 与公开 `UserInfo` 暴露 | 已实现 | `用户能力对齐` | `Users` | `用户/社交/资料` | App `user_info` 族系在共享的 `GetUserInfo` 根下继续保持公开，而当前公开契约有意复用 `UserInfo`；当前对齐冻结了它优先 WS、回退 HTTP 的传输行为。 |
| `get_uinfo_getUserInfo_web` (`UserInfo_guinfo_web`) | `aiotieba.api.get_uinfo_getUserInfo_web` | `IUserModule.GetUserInfoWebAsync(int userId, ...)`，通过 `UserProtocol.GetUserInfoWebAsync(...)`、`Api/GetUInfoGetUserInfoWeb/GetUInfoGetUserInfoWeb.cs` 与公开 `UserInfo` 暴露 | 已实现 | `用户能力对齐` | `Users` | `用户/社交/资料` | Web `user_info` 同级项同样保留在共享公开 `UserInfo` 契约上，而不是单独的端点专属 DTO；当前对齐冻结了它必须带 BDUSS 的认证前置条件。 |
| `get_uinfo_panel` (`UserInfo_panel`) | `aiotieba.api.get_uinfo_panel` | `IUserModule.GetPanelInfoAsync(string nameOrPortrait, ...)` | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | `docs/archive/todo.md` 标成了已完成；台账保留了精确的上游族系。 |
| `get_uinfo_user_json` (`UserInfo_json`) | `aiotieba.api.get_uinfo_user_json` | `IUserModule.GetUserInfoJsonAsync(string username, ...)` | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | `docs/archive/todo.md` 标成了已完成；台账保留了精确的上游族系。 |
| `get_user_contents` (`get_posts` / `get_threads` / `UserPost` / `UserPosts` / `UserPostss` / `UserThread` / `UserThreads` / `CMD`) | `aiotieba.api.get_user_contents` | `IUserModule.GetPostsAsync(...)`、`IUserModule.GetThreadsAsync(...)`、公开模型 `UserPost` / `UserPosts` / `UserPostGroups` / `UserThread` / `UserThreads`，以及根辅助项 `UserContent.Cmd` 与 `IUserModule.UserContentCmd` | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | 公开 C# DTO 中的异常命名已归一化为 `UserPostGroups`，而底层上游族系和内部请求命名仍然可以追溯到 `UserPostss`。 |
| `get_user_contents.get_posts` | `aiotieba.api.get_user_contents.get_posts` | `IUserModule.GetPostsAsync(int userId, uint pn = 1, uint rn = 20, string version = "8.9.8.5", ...)` | 已实现 | `用户能力对齐` | `Users` | `用户/社交/资料` | 当前对齐冻结了显式 user `posts` 分支的独立语义：继续使用上游 `8.9.8.5` 版本字符串，并直接走 HTTP，而不是借用 self-session 的 WS 分支。 |
| `get_user_contents.get_threads` | `aiotieba.api.get_user_contents.get_threads` | `IUserModule.GetThreadsAsync(int userId, uint pn = 1, bool publicOnly = true, ...)` | 已实现 | `用户能力对齐` | `Users` | `用户/社交/资料` | 当前对齐冻结了 `threads` 分支与 `posts` 分离的公开语义，以及它优先 WS、回退 HTTP 的传输行为。 |
| `get_user_forum_info` (`UserForumInfo` / `UserInfo_uf`) | `aiotieba.api.get_user_forum_info` | `IUserModule.GetUserForumInfoAsync(ulong fid, string portrait, ...)` 与 `GetUserForumInfoAsync(string fname, string portrait, ...)`，通过 `UserProtocol.GetUserForumInfoAsync(...)` 与 `Api/GetUserForumInfo/GetUserForumInfo.cs` 暴露 | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | user module 现在暴露这个需要认证的吧内用户信息族系，并同时提供 fid 和贴吧名两个重载；确定性覆盖冻结了认证预检、fid 解析和 JSON 映射。 |
| `login` | `aiotieba.api.login` | `IUserModule.LoginAsync(...)`，通过 `UserProtocol.LoginAsync(...)`、`Api/Login/Login.cs` 与公开 `Models/Users/LoginResult.cs` 暴露 | 已实现 | `用户能力对齐` | `Users` | `用户/社交/资料` | 这个兼容登录族系现在在公开表面同时返回用户信息和 TBS；当前对齐冻结了 HTTP `/c/s/login` 请求和“仅成功后更新会话 TBS”的规则。 |
| `profile` (`get_homepage` / `get_uinfo_profile` / `Homepage` / `Thread_pf` / `UserInfo_pf` / `CMD`) | `aiotieba.api.profile` | `IUserModule.GetProfileAsync(int)` / `GetProfileAsync(string)` 覆盖 `profile.get_uinfo_profile`，而 `IUserModule.GetHomepageAsync(int userId, int pn = 1, ...)` 覆盖 `profile.get_homepage`。 | 已实现 | `用户能力对齐` | `Users` | `用户/社交/资料` | 这些嵌套 profile 族系在公开表面上明确保持分离：`GetProfileAsync(...)` 读取资料元数据，`GetHomepageAsync(...)` 读取主页内容和主页拥有者快照。 |
| `profile.get_homepage` | `aiotieba.api.profile.get_homepage` | `IUserModule.GetHomepageAsync(int userId, int pn = 1, ...)`，通过 `UserProtocol.GetHomepageAsync(...)` 与 `Api/Profile/GetHomepage/GetHomepage.cs` | 已实现 | `用户能力对齐` | `Users` | `用户/社交/资料` | 主页族系现在保留了上游优先 WS、回退 HTTP 的行为，并使用主页专属 `pn` 分页字段，把拥有者快照与返回的主题列表分开映射。 |
| `profile.get_uinfo_profile` | `aiotieba.api.profile.get_uinfo_profile` | `IUserModule.GetProfileAsync(int)` 与 `IUserModule.GetProfileAsync(string)`，通过 `AioTieba4DotNet.Api.Profile.GetUInfoProfile.GetUInfoProfile<T>` | 已实现 | `用户能力对齐` | `Users` | `用户/社交/资料` | `profile` 资料元数据分支继续使用它自己的 `page=1` 请求语义，并保留上游优先 WS、回退 HTTP 的行为，而不是被 `homepage` 分页合并。 |
| `remove_fan` | `aiotieba.api.remove_fan` | `IUserModule.RemoveFanAsync(long userId, ...)` | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | `docs/archive/todo.md` 仍把它显示为未勾选，尽管 v2 早就暴露了 `RemoveFanAsync`，所以那份历史积压已经过时。 |
| `set_blacklist` | `aiotieba.api.set_blacklist` | `IUserModule.SetBlacklistAsync(long userId, BlacklistType type = BlacklistType.All, ...)` | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | `set_blacklist` 写入族系继续与 `_old` 添加/删除同级族系分离，这样调用方就能显式选择正确的传输方式和语义。 |
| `set_nickname_old` | `aiotieba.api.set_nickname_old` | `IUserModule.SetNicknameAsync(string nickName, ...)`，通过 `UserProtocol.SetNicknameAsync(...)` 与 `Api/SetNicknameOld/SetNicknameOld.cs` | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | 这个单字段昵称变更仍然作为独立写入族系公开存在，使用归一化后的 `SetNicknameAsync(...)` 名称，而 `SetProfileAsync(...)` 继续负责更广泛的资料元数据更新路径。 |
| `set_profile` | `aiotieba.api.set_profile` | `IUserModule.SetProfileAsync(string nickName, string sign, Gender gender, ...)`，通过 `UserProtocol.SetProfileAsync(...)` 与 `Api/SetProfile/SetProfile.cs` 暴露 | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | 当前资料变更族系与 `set_nickname_old` 分开实现，保留推荐路径和旧式路径在资料写入上的区分，而不是把两者压平成一个方法。 |
| `tieba_uid2user_info` (`UserInfo_TUid`) | `aiotieba.api.tieba_uid2user_info` | `IUserModule.GetUserByTiebaUidAsync(long tiebaUid, ...)`，通过 `UserProtocol.GetUserByTiebaUidAsync(...)`、`Api/TiebaUid2UserInfo/TiebaUid2UserInfo.cs` 与公开 `UserInfo` 暴露 | 已实现 | `用户与社交能力对齐` | `Users` | `用户/社交/资料` | 这个 tieba-uid 查询族系保留了上游传输形状，同时复用共享的公开 `UserInfo` 契约，而不是使用端点专属 DTO。 |

## 消息 / 推送 / 客户端生命周期族系

Messages 族系继续保持当前活动语义：`get_replys` 走 websocket-preferred / HTTP fallback，group cursor bootstrap 保留初始化顺序，`send_chatroom_msg` 维持 richer mention 形状，`set_msg_readed` 只复用 websocket bootstrap 得到的 private group id，`push_notify` 继续保持纯 parser 语义。

| 功能 | 上游模块 | C# 表面 | 状态 | 对齐范围 | 维护责任域 | 功能分组 | 说明 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `get_group_msg` (`UserInfo_ws` / `WsMessage` / `WsMsgGroup` / `WsMsgGroups`) | `aiotieba.api.get_group_msg` | `IMessagesModule.GetGroupMessagesAsync(...)`，通过 `MessagesProtocol`、`Api/GetGroupMsg/GetGroupMsg.cs` 与 `Models/Messages/*` 暴露 | 已实现 | `消息与推送能力对齐` | `Messages` | `消息/推送/客户端生命周期` | 当前对齐补充冻结了 websocket bootstrap cursor 顺序语义：当前实现继续复用初始化出的 group 游标，并避免人为排序导致的上游顺序漂移。 |
| `init_websocket` (`WsMsgGroupInfo`) | `aiotieba.api.init_websocket` | 生命周期 `IClientModule.InitWebSocketAsync(...)`，加上供 `MessagesProtocol` 游标引导消费的内部 `Api/InitWebSocket/InitWebSocket.cs` / `Models/Messages/WsMsgGroupInfo` | 已实现（历史路径） | `客户端生命周期对齐` | `Client` | `消息/推送/客户端生命周期` | 现有包标识来自历史版本。新版客户端仍有初始化入口，底层改用 `upload_ws_sec` 等支撑包。 |
| `init_z_id` | `aiotieba.api.init_z_id` | `IClientModule.InitZIdAsync(...)` | 已实现（历史路径） | `客户端生命周期对齐` | `Client` | `消息/推送/客户端生命周期` | 现有包标识来自历史版本。新版已改用 `init_zid`。 |
| `push_notify` (`WsNotify`) | `aiotieba.api.push_notify` | `IMessagesModule.ParsePushNotifications(byte[] payload)`，通过 `Api/PushNotify/PushNotify.cs` 与 `Models/Messages/WsNotify.cs` 暴露 | 已实现 | `消息与推送能力对齐` | `Messages` | `消息/推送/客户端生命周期` | 当前对齐让上游语义保持清晰可见：`push_notify` 在 `Messages` 上被暴露为纯解析入口，而不是推测性的事件总线或后台订阅框架。 |
| `send_chatroom_msg` | `aiotieba.api.send_chatroom_msg` | `IMessagesModule.SendChatroomMessageAsync(...)`，通过 `MessagesProtocol` 与内部 `Transport/Chatrooms/BlcpChatroomSender.cs` 暴露 | 已实现 | `消息与推送能力对齐` | `Messages` | `消息/推送/客户端生命周期` | 当前对齐补充冻结了 chatroom mention 解析与 BLCP `at_data` 形状：公开表面仍只接收 `atUserIds`，但内部现在会解析昵称/portrait/position 并生成 richer upstream payload。 |
| `send_msg` | `aiotieba.api.send_msg` | `IMessagesModule.SendMessageAsync(long, ...)` / `SendMessageAsync(string, ...)`，通过 `MessagesProtocol` 与 `Api/SendMsg/SendMsg.cs` 暴露 | 已实现 | `消息与推送能力对齐` | `Messages` | `消息/推送/客户端生命周期` | 数字 ID 重载沿用私信组 `record_id`。[上游](https://github.com/lumina37/aiotieba/blob/02a503f205ab8b982efe4786e13e670cd97e7677/src/aiotieba/client.py#L2933-L2935) 对非数字类型请求 `ReqUInfo.USER_ID`。C# 字符串重载走 `GetUInfoPanel`，现有资料映射留下默认 `UserId=0`。离线样例确认转交数字重载前即抛出 `TiebaProtocolException`。在线场景可因此跳过。另行修复需确认 ID 来源，复测用户名、portrait、无效 ID、取消和只发送一次，再经授权用专用收件人核实回执。 |
| `set_msg_readed` | `aiotieba.api.set_msg_readed` | `IMessagesModule.SetMessageReadAsync(WsMessage, ...)`，通过 `MessagesProtocol` 与 `Api/SetMsgReaded/SetMsgReaded.cs` 暴露 | 已实现 | `消息与推送能力对齐` | `Messages` | `消息/推送/客户端生命周期` | 当前对齐明确收紧为“只允许 private-message websocket item，并且只复用 bootstrap 得到的 private group id”，不再退回消息对象自带的 `GroupId`。 |
| `sync` | `aiotieba.api.sync` | `IClientModule.SyncAsync(...)` | 已实现 | `客户端生命周期对齐` | `Client` | `消息/推送/客户端生命周期` | 客户端标识同步保留在生命周期模块。 |

## 来自上游 API 树的支撑 / 导出族系

| 功能 | 上游模块 | C# 表面 | 状态 | 对齐范围 | 维护责任域 | 功能分组 | 说明 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `_classdef` (`Account`, `TypeMessage`, `Containers`, `Frag*`, `TypeFrag*`, `UserInfo`, `VoteInfo`) | `aiotieba.api._classdef` | 公开支撑模型分布在 `AioTieba4DotNet.Models.*`、`AioTieba4DotNet.Models.Shared`、`AioTieba4DotNet.Models.Messages.MessageEnums.cs` 与 `AioTieba4DotNet.Contracts.Account` 中 | 已实现（原有范围） | `文档与公开表面对齐` | `Docs` | `不适用 - 仅文档对齐` | 本行保留原版导出。新版隐私、WebSocket 用户以及 `Account` 所在路径的变化见上方导出差异。 |

## 影响对齐范围的顶层 `aiotieba` 包导出

| 功能 | 上游模块 | C# 表面 | 状态 | 对齐范围 | 维护责任域 | 功能分组 | 说明 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 顶层 `Client` 门面 | `aiotieba.__init__ -> Client` | `TiebaClient`、`ITiebaClient`、`DependencyInjection.AddAioTiebaClient(...)`、`ITiebaClientFactory` 与 `TiebaClientFactory` | 已实现 | `文档与公开表面对齐` | `Docs` | `不适用 - 仅文档对齐` | [模块参考](../reference/modules.md)和[快速开始](../guide/getting-started.md)介绍现有客户端和模块。 |
| 顶层超时配置 | `aiotieba.__init__ -> TimeoutConfig` | 公开 `TimeoutConfig`，以及 `TiebaOptions.Timeout`、`TiebaOptions.RequestTimeout` 与 `TiebaOptions.MaxReadRetryAttempts` | 已实现 | `文档与公开表面对齐` | `Docs` | `不适用 - 仅文档对齐` | 独立的 timeout 导出现在已经真实存在，并连接到现有 v3 执行策略上，而不是只存在于文档里的别名。 |
| 顶层 `Account` 导出 | `aiotieba.__init__ -> Account` | 公开 `AioTieba4DotNet.Contracts.Account`，以及 `TiebaClient(Account)` 与 `ITiebaClientFactory.CreateClient(Account)` | 已实现 | `文档与公开表面对齐` | `Docs` | `不适用 - 仅文档对齐` | 顶层 account 导出现在可以干净地映射到现有 client/factory 创建路径上，而不是暴露内部会话 account 类型。 |
| 顶层异常族系 | `aiotieba.__init__ -> exception` | 公开根级 `AioTieba4DotNet.*` 异常（`TiebaException`、`TiebaAuthenticationException`、`TieBaServerException` 等） | 已实现 | `文档与公开表面对齐` | `Docs` | `不适用 - 仅文档对齐` | 按 v3 的公开异常与调用方可观察到的失败行为逐项核对。 |
| 顶层通配符枚举导出 | `aiotieba.__init__ -> from .enums import *` | `AioTieba4DotNet.Models*` 下的公开枚举表面，包括 `Gender`、隐私枚举、搜索/排名/管理枚举、`BlacklistType`，以及 websocket `WsStatus` / `GroupType` / `MsgType` | 已实现（原有范围） | `文档与公开表面对齐` | `Docs` | `不适用 - 仅文档对齐` | 本行列出现有 C# 枚举。新版枚举的变化与复核条件见上方导出差异。 |
| 顶层日志辅助项 | `aiotieba.__init__ -> enable_filelog, get_logger, logging` | 根级 `TiebaLogging.EnableFileLog(...)`、`TiebaLogging.GetLogger(...)` 与 `TiebaLogging.Factory` | 已实现 | `文档与公开表面对齐` | `Docs` | `不适用 - 仅文档对齐` | v3 现在保留了一个最小化的根日志辅助层来满足对齐，同时仍然兼容正常的 Microsoft.Extensions.Logging 宿主集成。 |
| 顶层版本导出 | `aiotieba.__init__ -> __version__` | 根级 `VersionInfo.Version` | 已实现 | `文档与公开表面对齐` | `Docs` | `不适用 - 仅文档对齐` | 运行时版本现在从现有程序集信息版本值公开导出，而不是只存在于包元数据和发布文档中。 |
